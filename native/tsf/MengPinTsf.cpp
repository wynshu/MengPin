// 萌拼输入法 TSF 文本服务（C++ / Win32 / COM）
// 负责：按键处理（ITfKeyEventSink）、组合串编辑（ITfComposition + ITfEditSession）、
// 候选窗显示（自绘 Win32 弹出窗）以及拼音引擎调用。
#include <windows.h>
#include <ole2.h>
#include <msctf.h>
#include <strsafe.h>
#include <memory>
#include <mutex>
#include <thread>
#include <functional>
#include <string>
#include <vector>
#include <cstdio>

#include "../core/mp_engine.h"
#include "../core/mp_cell.h"
#include "../core/mp_dict.h"
#include "../core/mp_settings.h"
#include "../core/mp_string.h"
#include "CandidateWindow.h"

using namespace mp;

// 外壳沿用的 CLSID / 语言配置 GUID（与早期薄外壳一致，便于覆盖安装）。
static const CLSID CLSID_MengPinTsf =
    {0x6d3c9a51, 0x7b2e, 0x4f0a, {0x9c, 0x5d, 0x2e, 0x8b, 0x1a, 0x4f, 0x7c, 0x31}};
static const GUID GUID_MengPinProfile =
    {0xb4e92c77, 0x3a1d, 0x4e58, {0x9f, 0x60, 0x7c, 0x2d, 0x8a, 0x5b, 0x1e, 0x93}};
static const wchar_t* const kWzClsid = L"{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}";

static HINSTANCE g_hInst = nullptr;
static LONG g_cRef = 0;
static std::wstring g_moduleDir;

// ---------------- 调试日志 ----------------

static bool DebugEnabled()
{
    static int enabled = -1;
    if (enabled < 0)
    {
        wchar_t buf[16];
        enabled = (GetEnvironmentVariableW(L"MENGPPIN_DEBUG", buf, 16) > 0 || GetEnvironmentVariableW(L"LOCALIME_DEBUG", buf, 16) > 0) ? 1 : 0;
    }
    return enabled == 1;
}

static void TsfLog(const wchar_t* fmt, ...)
{
    if (!DebugEnabled()) return;
    wchar_t buf[1024];
    va_list ap;
    va_start(ap, fmt);
    StringCchVPrintfW(buf, 1024, fmt, ap);
    va_end(ap);
    wchar_t tmp[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp);
    std::wstring path = std::wstring(tmp) + L"mengpin_tsf.log";
    std::string line = WideToUtf8(buf) + "\n";
    AppendWholeFile(path, line);
}

static std::wstring ModuleDir()
{
    if (g_moduleDir.empty())
    {
        wchar_t path[MAX_PATH];
        DWORD n = GetModuleFileNameW(g_hInst, path, MAX_PATH);
        g_moduleDir = DirName(std::wstring(path, n));
    }
    return g_moduleDir;
}

// ---------------- 进程内共享的词库与配置 ----------------

struct EngineHost
{
    std::mutex mtx;
    bool pathsReady = false;
    bool settingsLoaded = false;
    bool dictLoaded = false;
    bool loadingStarted = false;
    std::wstring dataDir;
    std::wstring dictPath;
    std::wstring configDir;
    std::unique_ptr<PinyinDictionary> dict;
    std::unique_ptr<UserDictionary> user;
    ImeSettings settings;

    static EngineHost& Get()
    {
        static EngineHost host;
        return host;
    }

    void InitPathsLocked()
    {
        if (pathsReady) return;
        pathsReady = true;
        std::wstring dir = ModuleDir();
        const wchar_t* tryDict[] = {
            L"\\data\\dict.tsv", L"\\data\\MengPin.dict.tsv",
            L"\\..\\..\\data\\dict.tsv", L"\\..\\..\\data\\MengPin.dict.tsv",
            L"\\..\\data\\dict.tsv", L"\\..\\..\\..\\data\\dict.tsv",
        };
        for (const wchar_t* rel : tryDict)
        {
            std::wstring p = dir + rel;
            if (FileExistsW(p)) { dictPath = p; break; }
        }
        if (!dictPath.empty()) dataDir = DirName(dictPath);
        wchar_t envCfg[MAX_PATH] = {0};
        wchar_t local[MAX_PATH] = {0};
        if (GetEnvironmentVariableW(L"LOCALIME_CONFIG", envCfg, MAX_PATH) > 0)
            configDir = envCfg;
        else if (!dataDir.empty())
            configDir = JoinPath(DirName(dataDir), L"config"); // 与托盘程序的 <安装目录>\config 共用配置
        else if (GetEnvironmentVariableW(L"LOCALAPPDATA", local, MAX_PATH) > 0)
            configDir = std::wstring(local) + L"\\MengPin\\config";
        else
            configDir = dir + L"\\config";
        CreateDirAll(configDir);
    }

    void EnsureSettingsLocked()
    {
        if (settingsLoaded) return;
        InitPathsLocked();
        settingsLoaded = true;
        settings = ImeSettings::Load(JoinPath(configDir, L"settings.tsv"));
    }

    void SaveSettingsLocked()
    {
        InitPathsLocked();
        settings.Save(JoinPath(configDir, L"settings.tsv"));
    }

    void LoadDictLocked()
    {
        if (dictLoaded) return;
        EnsureSettingsLocked();
        const wchar_t* dictName = dictPath.empty() ? L"" : dictPath.c_str();
        TsfLog(L"[host] load dict start path=%ls", dictName);
        DWORD t0 = GetTickCount();
        std::vector<CellEntry> cells;
        if (!dataDir.empty()) cells = cell::LoadAll(JoinPath(dataDir, L"cells"));
        user.reset(new UserDictionary(JoinPath(configDir, L"user_dict.tsv")));
        if (!dictPath.empty())
            dict.reset(new PinyinDictionary(PinyinDictionary::Load(dictPath, user.get(), &cells)));
        else
            dict.reset(new PinyinDictionary());
        dictLoaded = true;
        TsfLog(L"[host] load dict done entries=%d cost=%lu ms", dict ? dict->EntryCount() : 0, GetTickCount() - t0);
    }

    // 后台预载词库，避免第一次按键卡顿（若尚未完成，首次按键会等待）。
    void StartAsyncLoad()
    {
        std::lock_guard<std::mutex> lk(mtx);
        if (dictLoaded || loadingStarted) return;
        loadingStarted = true;
        std::thread([this]() {
            std::lock_guard<std::mutex> lk2(mtx);
            LoadDictLocked();
        }).detach();
    }

    // 调用方需持有 mtx。
    void EnsureDictLocked()
    {
        if (dictLoaded) return;
        LoadDictLocked();
    }
};

// ---------------- 同步编辑会话 ----------------

class CEditSession : public ITfEditSession
{
    LONG _cRef = 1;
    std::function<HRESULT(TfEditCookie)> _fn;

public:
    explicit CEditSession(std::function<HRESULT(TfEditCookie)> fn) : _fn(std::move(fn)) {}

    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_ITfEditSession))
        {
            *ppv = static_cast<ITfEditSession*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return (ULONG)InterlockedIncrement(&_cRef); }
    STDMETHODIMP_(ULONG) Release() override
    {
        ULONG c = (ULONG)InterlockedDecrement(&_cRef);
        if (c == 0) delete this;
        return c;
    }
    STDMETHODIMP DoEditSession(TfEditCookie ec) override
    {
        return _fn ? _fn(ec) : S_OK;
    }
};

// ---------------- 文本服务 ----------------

class CMengPinTsf : public ITfTextInputProcessor,
                    public ITfThreadMgrEventSink,
                    public ITfKeyEventSink,
                    public ITfCompositionSink
{
public:
    CMengPinTsf();
    ~CMengPinTsf();

    // IUnknown
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    STDMETHODIMP_(ULONG) AddRef() override { return (ULONG)InterlockedIncrement(&_cRef); }
    STDMETHODIMP_(ULONG) Release() override
    {
        LONG c = InterlockedDecrement(&_cRef);
        if (c == 0) delete this;
        return (ULONG)c;
    }

    // ITfTextInputProcessor
    STDMETHODIMP Activate(ITfThreadMgr* ptim, TfClientId tid) override;
    STDMETHODIMP Deactivate() override;

    // ITfThreadMgrEventSink
    STDMETHODIMP OnInitDocumentMgr(ITfDocumentMgr*) override { return S_OK; }
    STDMETHODIMP OnUninitDocumentMgr(ITfDocumentMgr*) override { return S_OK; }
    STDMETHODIMP OnSetFocus(ITfDocumentMgr* pdimFocus, ITfDocumentMgr* pdimPrevFocus) override;
    STDMETHODIMP OnPushContext(ITfContext*) override { return S_OK; }
    STDMETHODIMP OnPopContext(ITfContext*) override { return S_OK; }

    // ITfKeyEventSink
    STDMETHODIMP OnSetFocus(BOOL fForeground) override;
    STDMETHODIMP OnTestKeyDown(ITfContext* pic, WPARAM wParam, LPARAM lParam, BOOL* pfEaten) override;
    STDMETHODIMP OnTestKeyUp(ITfContext* pic, WPARAM wParam, LPARAM lParam, BOOL* pfEaten) override;
    STDMETHODIMP OnKeyDown(ITfContext* pic, WPARAM wParam, LPARAM lParam, BOOL* pfEaten) override;
    STDMETHODIMP OnKeyUp(ITfContext* pic, WPARAM wParam, LPARAM lParam, BOOL* pfEaten) override;
    STDMETHODIMP OnPreservedKey(ITfContext*, REFGUID, BOOL* pfEaten) override
    {
        if (pfEaten) *pfEaten = FALSE;
        return S_OK;
    }

    // ITfCompositionSink
    STDMETHODIMP OnCompositionTerminated(TfEditCookie ec, ITfComposition* pComposition) override;

private:
    LONG _cRef = 1;
    ITfThreadMgr* _ptim = nullptr;
    TfClientId _tid = 0;
    DWORD _threadMgrCookie = (DWORD)-1;
    bool _keyAdvised = false;

    ITfContext* _pContext = nullptr;
    ITfComposition* _pComposition = nullptr;
    std::unique_ptr<PinyinEngine> _engine;
    ImeSettings _cfg;

    bool _chineseMode = true;
    bool _shiftDown = false;
    bool _shiftTapPossible = false;
    POINT _anchor = {0, 0};
    bool _hasAnchor = false;

    CandidateWindow _window;

    void SetContext(ITfContext* ctx);
    PinyinEngine* EnsureEngine();
    void SaveConfig();

    HRESULT RequestEdit(const std::function<HRESULT(TfEditCookie)>& fn);
    HRESULT EnsureComposition(TfEditCookie ec);
    void RefreshComposition();
    void ShowCandidateWindowForCurrent();
    void FinishComposition(const std::wstring& finalText, bool cancel);
    HRESULT InsertTextAtSelection(const std::wstring& text, int caretBack);

    void ComposeChar(char ch);
    void CommitIndex(int abs);
    void CommitSelectedOrRaw();
    void CommitRawInput();
    void CancelComposition();
    void ToggleMode();
    void ToggleChinesePunct();
    void InsertPunctuation(const std::wstring& open, const std::wstring& close);
    void OnWindowPick(int abs);
    void OnSyllablePick(int index);

    bool ShouldEatKey(UINT vk);
    bool HandleCompositionKey(UINT vk, bool shift, bool caps);
    void HandleKeyDown(UINT vk, BOOL* pfEaten);
};

// ---------------- 工具函数 ----------------

static bool IsShiftVk(UINT vk) { return vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT; }
static bool IsLetterVk(UINT vk) { return vk >= 0x41 && vk <= 0x5A; }
static bool IsDown(int vk) { return (GetKeyState(vk) & 0x8000) != 0; }
static bool CapsOn() { return (GetKeyState(VK_CAPITAL) & 1) != 0; }

static int VkToNumber(UINT vk)
{
    if (vk >= 0x31 && vk <= 0x39) return (int)(vk - 0x30);
    if (vk == 0x30) return 0;
    if (vk >= 0x61 && vk <= 0x69) return (int)(vk - 0x60);
    if (vk == 0x60) return 0;
    return -1;
}

static bool TryMapPunctuation(UINT vk, bool shift, wchar_t& ch)
{
    switch (vk)
    {
    case 0xBC: ch = shift ? L'《' : L'，'; return true;
    case 0xBE: ch = shift ? L'》' : L'。'; return true;
    case 0xBF: ch = shift ? L'？' : L'、'; return true;
    case 0xBA: ch = shift ? L'：' : L'；'; return true;
    case 0xDB: if (shift) return false; ch = L'【'; return true;
    case 0xDD: if (shift) return false; ch = L'】'; return true;
    case 0xDC: if (shift) return false; ch = L'、'; return true;
    default: ch = 0; return false;
    }
}

static bool TryVModeChar(UINT vk, bool shift, char& ch)
{
    ch = 0;
    if (vk >= 0x30 && vk <= 0x39)
    {
        if (!shift) { ch = (char)vk; return true; }
        if (vk == 0x39) { ch = '('; return true; }
        if (vk == 0x30) { ch = ')'; return true; }
        if (vk == 0x35) { ch = '%'; return true; }
        if (vk == 0x38) { ch = '*'; return true; }
        return false;
    }
    if (vk >= 0x60 && vk <= 0x69) { ch = (char)('0' + vk - 0x60); return true; }
    switch (vk)
    {
    case 0x6A: ch = '*'; return true;
    case 0x6B: ch = '+'; return true;
    case 0x6D: ch = '-'; return true;
    case 0x6E: ch = '.'; return true;
    case 0x6F: ch = '/'; return true;
    case 0xBB: if (shift) { ch = '+'; return true; } return false;
    case 0xBD: if (!shift) { ch = '-'; return true; } return false;
    case 0xBE: if (!shift) { ch = '.'; return true; } return false;
    case 0xBF: if (!shift) { ch = '/'; return true; } return false;
    default: return false;
    }
}

// ---------------- CMengPinTsf ----------------

CMengPinTsf::CMengPinTsf()
    : _window(g_hInst, [this](int abs) { OnWindowPick(abs); }, [this](int index) { OnSyllablePick(index); })
{
    _cfg = ImeSettings();
}

CMengPinTsf::~CMengPinTsf()
{
    if (_pComposition) { _pComposition->Release(); _pComposition = nullptr; }
    if (_pContext) { _pContext->Release(); _pContext = nullptr; }
    if (_ptim) { _ptim->Release(); _ptim = nullptr; }
}

STDMETHODIMP CMengPinTsf::QueryInterface(REFIID riid, void** ppv)
{
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_ITfTextInputProcessor))
        *ppv = static_cast<ITfTextInputProcessor*>(this);
    else if (IsEqualIID(riid, IID_ITfThreadMgrEventSink))
        *ppv = static_cast<ITfThreadMgrEventSink*>(this);
    else if (IsEqualIID(riid, IID_ITfKeyEventSink))
        *ppv = static_cast<ITfKeyEventSink*>(this);
    else if (IsEqualIID(riid, IID_ITfCompositionSink))
        *ppv = static_cast<ITfCompositionSink*>(this);
    else
        return E_NOINTERFACE;
    AddRef();
    return S_OK;
}

STDMETHODIMP CMengPinTsf::Activate(ITfThreadMgr* ptim, TfClientId tid)
{
    if (!ptim) return E_INVALIDARG;
    _ptim = ptim;
    _ptim->AddRef();
    _tid = tid;

    EngineHost& host = EngineHost::Get();
    {
        std::lock_guard<std::mutex> lk(host.mtx);
        host.InitPathsLocked();
        host.EnsureSettingsLocked();
        _cfg = host.settings;
    }
    _chineseMode = !_cfg.startEnglish;

    ITfSource* src = nullptr;
    if (SUCCEEDED(_ptim->QueryInterface(IID_ITfSource, (void**)&src)) && src)
    {
        src->AdviseSink(IID_ITfThreadMgrEventSink, static_cast<ITfThreadMgrEventSink*>(this), &_threadMgrCookie);
        src->Release();
    }
    ITfKeystrokeMgr* km = nullptr;
    if (SUCCEEDED(_ptim->QueryInterface(IID_ITfKeystrokeMgr, (void**)&km)) && km)
    {
        _keyAdvised = SUCCEEDED(km->AdviseKeyEventSink(_tid, static_cast<ITfKeyEventSink*>(this), TRUE));
        km->Release();
    }

    ITfDocumentMgr* focus = nullptr;
    if (SUCCEEDED(_ptim->GetFocus(&focus)) && focus)
    {
        ITfContext* top = nullptr;
        if (SUCCEEDED(focus->GetTop(&top)) && top)
        {
            SetContext(top);
            top->Release();
        }
        focus->Release();
    }

    TsfLog(L"[tsf] Activate tid=%u dict=%ls cfgDir=%ls", (unsigned)tid, host.dictPath.c_str(), host.configDir.c_str());
    host.StartAsyncLoad();
    return S_OK;
}

STDMETHODIMP CMengPinTsf::Deactivate()
{
    if (_engine && _engine->IsComposing()) CancelComposition();
    _window.Hide();
    if (_ptim)
    {
        if (_keyAdvised)
        {
            ITfKeystrokeMgr* km = nullptr;
            if (SUCCEEDED(_ptim->QueryInterface(IID_ITfKeystrokeMgr, (void**)&km)) && km)
            {
                km->UnadviseKeyEventSink(_tid);
                km->Release();
            }
            _keyAdvised = false;
        }
        if (_threadMgrCookie != (DWORD)-1)
        {
            ITfSource* src = nullptr;
            if (SUCCEEDED(_ptim->QueryInterface(IID_ITfSource, (void**)&src)) && src)
            {
                src->UnadviseSink(_threadMgrCookie);
                src->Release();
            }
            _threadMgrCookie = (DWORD)-1;
        }
    }
    if (_pComposition) { _pComposition->Release(); _pComposition = nullptr; }
    if (_pContext) { _pContext->Release(); _pContext = nullptr; }
    if (_ptim) { _ptim->Release(); _ptim = nullptr; }
    _engine.reset();
    _tid = 0;
    return S_OK;
}

void CMengPinTsf::SetContext(ITfContext* ctx)
{
    if (ctx == _pContext) return;
    if (_pContext) { _pContext->Release(); _pContext = nullptr; }
    _pContext = ctx;
    if (_pContext) _pContext->AddRef();
    _hasAnchor = false;
}

PinyinEngine* CMengPinTsf::EnsureEngine()
{
    if (_engine) return _engine.get();
    EngineHost& host = EngineHost::Get();
    std::lock_guard<std::mutex> lk(host.mtx);
    host.EnsureDictLocked();
    if (!host.dict || !host.user) return nullptr;
    _engine.reset(new PinyinEngine(*host.dict, *host.user, _cfg));
    return _engine.get();
}

void CMengPinTsf::SaveConfig()
{
    EngineHost& host = EngineHost::Get();
    std::lock_guard<std::mutex> lk(host.mtx);
    host.EnsureSettingsLocked();
    host.settings = _cfg;
    host.SaveSettingsLocked();
}

HRESULT CMengPinTsf::RequestEdit(const std::function<HRESULT(TfEditCookie)>& fn)
{
    if (!_pContext) return E_FAIL;
    HRESULT hrSession = S_OK;
    CEditSession* ses = new CEditSession(fn);
    HRESULT hr = _pContext->RequestEditSession(_tid, ses, TF_ES_SYNC | TF_ES_READWRITE, &hrSession);
    ses->Release();
    if (FAILED(hr)) return hr;
    return hrSession;
}

HRESULT CMengPinTsf::EnsureComposition(TfEditCookie ec)
{
    if (_pComposition) return S_OK;
    if (!_pContext) return E_FAIL;
    TF_SELECTION sel;
    ZeroMemory(&sel, sizeof(sel));
    ULONG fetched = 0;
    HRESULT hr = _pContext->GetSelection(ec, TF_DEFAULT_SELECTION, 1, &sel, &fetched);
    if (FAILED(hr) || fetched == 0 || !sel.range) return FAILED(hr) ? hr : E_FAIL;
    ITfRange* pRange = nullptr;
    hr = sel.range->Clone(&pRange);
    sel.range->Release();
    if (FAILED(hr) || !pRange) return FAILED(hr) ? hr : E_FAIL;

    ITfContextComposition* pComp = nullptr;
    hr = _pContext->QueryInterface(IID_ITfContextComposition, (void**)&pComp);
    if (SUCCEEDED(hr) && pComp)
    {
        ITfComposition* pComposition = nullptr;
        hr = pComp->StartComposition(ec, pRange, static_cast<ITfCompositionSink*>(this), &pComposition);
        pComp->Release();
        if (SUCCEEDED(hr) && pComposition) _pComposition = pComposition;
    }
    pRange->Release();
    if (FAILED(hr)) TsfLog(L"[tsf] StartComposition failed hr=0x%08X", (unsigned)hr);
    return _pComposition ? S_OK : (FAILED(hr) ? hr : E_FAIL);
}

void CMengPinTsf::RefreshComposition()
{
    if (!_engine || !_pContext) return;
    if (!_engine->IsComposing()) { FinishComposition(L"", true); return; }

    std::wstring text = _engine->DisplayBuffer();
    bool gotAnchor = false;
    POINT anchor = {0, 0};
    HRESULT hr = RequestEdit([this, &text, &gotAnchor, &anchor](TfEditCookie ec) -> HRESULT {
        HRESULT h = EnsureComposition(ec);
        if (FAILED(h)) return h;
        ITfRange* range = nullptr;
        h = _pComposition->GetRange(&range);
        if (FAILED(h) || !range) return FAILED(h) ? h : E_FAIL;
        h = range->SetText(ec, 0, text.c_str(), (LONG)text.size());
        if (SUCCEEDED(h))
        {
            ITfRange* endRange = nullptr;
            if (SUCCEEDED(range->Clone(&endRange)) && endRange)
            {
                endRange->Collapse(ec, TF_ANCHOR_END);
                TF_SELECTION ts;
                ts.range = endRange;
                ts.style.ase = TF_AE_NONE;
                ts.style.fInterimChar = FALSE;
                _pContext->SetSelection(ec, 1, &ts);
                endRange->Release();
            }
            ITfContextView* view = nullptr;
            if (SUCCEEDED(_pContext->GetActiveView(&view)) && view)
            {
                RECT rc = {0, 0, 0, 0};
                BOOL clipped = FALSE;
                if (SUCCEEDED(view->GetTextExt(ec, range, &rc, &clipped)))
                {
                    anchor.x = rc.right;
                    anchor.y = rc.bottom;
                    gotAnchor = true;
                }
                view->Release();
            }
        }
        range->Release();
        return h;
    });
    TsfLog(L"[tsf] RefreshComposition text=%ls hr=0x%08X anchor=%d,%d",
           text.c_str(), (unsigned)hr, anchor.x, anchor.y);
    if (FAILED(hr)) return;
    if (gotAnchor) { _anchor = anchor; _hasAnchor = true; }
    ShowCandidateWindowForCurrent();
}

void CMengPinTsf::ShowCandidateWindowForCurrent()
{
    if (!_engine || !_engine->IsComposing() || !_hasAnchor)
    {
        _window.Hide();
        return;
    }
    _window.Show(_engine->DisplayBuffer(), _engine->Candidates(), _engine->Page(), _engine->SelectedIndex(),
                 _engine->PageSize(), false, _cfg.skinId, _anchor,
                 _engine->HeaderSyllables(), _engine->FocusedSyllable());
}

void CMengPinTsf::FinishComposition(const std::wstring& finalText, bool cancel)
{
    _window.Hide();
    if (!_pContext || !_pComposition) return;
    ITfComposition* comp = _pComposition;
    _pComposition = nullptr;

    HRESULT hr = RequestEdit([this, comp, &finalText, cancel](TfEditCookie ec) -> HRESULT {
        ITfRange* range = nullptr;
        if (SUCCEEDED(comp->GetRange(&range)) && range)
        {
            if (cancel)
            {
                range->SetText(ec, 0, L"", 0);
            }
            else
            {
                range->SetText(ec, 0, finalText.c_str(), (LONG)finalText.size());
                ITfRange* endRange = nullptr;
                if (SUCCEEDED(range->Clone(&endRange)) && endRange)
                {
                    endRange->Collapse(ec, TF_ANCHOR_END);
                    TF_SELECTION ts;
                    ts.range = endRange;
                    ts.style.ase = TF_AE_NONE;
                    ts.style.fInterimChar = FALSE;
                    _pContext->SetSelection(ec, 1, &ts);
                    endRange->Release();
                }
            }
            range->Release();
        }
        HRESULT h = comp->EndComposition(ec);
        return h;
    });
    comp->Release();
    TsfLog(L"[tsf] FinishComposition text=%ls cancel=%d hr=0x%08X", finalText.c_str(), (int)cancel, (unsigned)hr);
    _hasAnchor = false;
}

HRESULT CMengPinTsf::InsertTextAtSelection(const std::wstring& text, int caretBack)
{
    return RequestEdit([this, &text, caretBack](TfEditCookie ec) -> HRESULT {
        TF_SELECTION sel;
        ZeroMemory(&sel, sizeof(sel));
        ULONG fetched = 0;
        HRESULT hr = _pContext->GetSelection(ec, TF_DEFAULT_SELECTION, 1, &sel, &fetched);
        if (FAILED(hr) || fetched == 0 || !sel.range) return FAILED(hr) ? hr : E_FAIL;
        ITfRange* range = nullptr;
        hr = sel.range->Clone(&range);
        sel.range->Release();
        if (FAILED(hr) || !range) return FAILED(hr) ? hr : E_FAIL;
        hr = range->SetText(ec, 0, text.c_str(), (LONG)text.size());
        if (SUCCEEDED(hr))
        {
            range->Collapse(ec, TF_ANCHOR_END);
            if (caretBack > 0)
            {
                range->ShiftStart(ec, -caretBack, nullptr, nullptr);
                range->Collapse(ec, TF_ANCHOR_START);
            }
            TF_SELECTION ts;
            ts.range = range;
            ts.style.ase = TF_AE_NONE;
            ts.style.fInterimChar = FALSE;
            _pContext->SetSelection(ec, 1, &ts);
        }
        range->Release();
        return hr;
    });
}

void CMengPinTsf::ComposeChar(char ch)
{
    PinyinEngine* e = EnsureEngine();
    if (!e) return;
    e->Append(ch);
    RefreshComposition();
}

void CMengPinTsf::CommitIndex(int abs)
{
    PinyinEngine* e = _engine.get();
    if (!e) return;
    Candidate c;
    bool committed = e->Commit(abs, c);
    if (committed)
    {
        FinishComposition(c.text, false);
        return;
    }
    if (e->IsComposing())
    {
        RefreshComposition();
        return;
    }
    e->Cancel();
    FinishComposition(L"", true);
}

void CMengPinTsf::CommitSelectedOrRaw()
{
    PinyinEngine* e = _engine.get();
    if (!e) return;
    if (!e->Candidates().empty() && e->SelectedIndex() >= 0)
    {
        Candidate c;
        bool committed = e->CommitSelected(c);
        if (committed)
        {
            FinishComposition(c.text, false);
            return;
        }
        if (e->IsComposing())
        {
            RefreshComposition();
            return;
        }
    }
    CommitRawInput();
}

void CMengPinTsf::CommitRawInput()
{
    PinyinEngine* e = _engine.get();
    if (!e) return;
    std::wstring raw = e->CommitRaw();
    if (raw.empty())
        FinishComposition(L"", true);
    else
        FinishComposition(raw, false);
}

void CMengPinTsf::CancelComposition()
{
    if (_engine) _engine->Cancel();
    FinishComposition(L"", true);
}

void CMengPinTsf::ToggleMode()
{
    if (_engine && _engine->IsComposing())
    {
        if (_cfg.commitRawOnToggle) CommitRawInput();
        else CancelComposition();
    }
    _chineseMode = !_chineseMode;
    _window.Hide();
    TsfLog(L"[tsf] mode chinese=%d", (int)_chineseMode);
}

void CMengPinTsf::ToggleChinesePunct()
{
    _cfg.chinesePunct = !_cfg.chinesePunct;
    if (_engine) _engine->settings = _cfg;
    SaveConfig();
    TsfLog(L"[tsf] chinesePunct=%d", (int)_cfg.chinesePunct);
}

void CMengPinTsf::InsertPunctuation(const std::wstring& open, const std::wstring& close)
{
    if (_engine) _engine->NoteCommitted(open);
    if (close.empty())
        InsertTextAtSelection(open, 0);
    else
        InsertTextAtSelection(open + close, 1);
}

void CMengPinTsf::OnWindowPick(int abs)
{
    TsfLog(L"[tsf] window pick %d", abs);
    CommitIndex(abs);
}

void CMengPinTsf::OnSyllablePick(int index)
{
    if (!_engine) return;
    if (_engine->FocusSyllable(index)) ShowCandidateWindowForCurrent();
}

STDMETHODIMP CMengPinTsf::OnSetFocus(ITfDocumentMgr* pdimFocus, ITfDocumentMgr* pdimPrevFocus)
{
    ITfContext* top = nullptr;
    if (pdimFocus)
    {
        if (SUCCEEDED(pdimFocus->GetTop(&top)) && top == nullptr) top = nullptr;
    }
    if (top != _pContext)
    {
        if (_engine && _engine->IsComposing()) _engine->Cancel();
        _window.Hide();
        _hasAnchor = false;
    }
    SetContext(top);
    if (top) top->Release();
    return S_OK;
}

STDMETHODIMP CMengPinTsf::OnSetFocus(BOOL fForeground)
{
    if (!fForeground)
    {
        _window.Hide();
        _shiftTapPossible = false;
        _shiftDown = false;
    }
    return S_OK;
}

STDMETHODIMP CMengPinTsf::OnCompositionTerminated(TfEditCookie ec, ITfComposition* pComposition)
{
    if (_pComposition == pComposition)
    {
        _pComposition->Release();
        _pComposition = nullptr;
    }
    if (_engine) _engine->Cancel();
    _window.Hide();
    _hasAnchor = false;
    return S_OK;
}

bool CMengPinTsf::ShouldEatKey(UINT vk)
{
    if (IsShiftVk(vk)) return false;
    bool ctrl = IsDown(VK_CONTROL), alt = IsDown(VK_MENU);
    if (ctrl)
    {
        if (!alt && vk == 0xBE && _chineseMode && _cfg.ctrlDotPunct) return true;
        return false;
    }
    if (alt) return false;
    if (IsDown(VK_LWIN) || IsDown(VK_RWIN)) return false;
    if (!_chineseMode) return false;

    bool shift = IsDown(VK_SHIFT);
    bool composing = _engine && _engine->IsComposing();
    if (composing)
    {
        if (IsLetterVk(vk))
        {
            if (shift || CapsOn()) return true; // 取消组合并输出大写字母
            return true;
        }
        switch (vk)
        {
        case 0x08: case 0x1B: case 0x20: case 0x0D: case 0x25: case 0x26: case 0x27: case 0x28:
        case 0x21: case 0x22: case 0xBD: case 0xBB: case 0xDE:
            return true;
        case 0x09:
            return false; // Tab：先提交组合，但按键继续交给应用
        default:
            break;
        }
        if (_engine && _engine->IsVMode())
        {
            char vc;
            if (TryVModeChar(vk, shift, vc)) return true;
        }
        if (VkToNumber(vk) >= 0) return true;
        if (_cfg.chinesePunct)
        {
            if (_cfg.punctPair && ((vk == 0xDB && !shift) || (vk == 0x39 && shift) || (vk == 0xDE && shift))) return true;
            wchar_t p;
            if (TryMapPunctuation(vk, shift, p)) return true;
        }
        return false;
    }

    if (IsLetterVk(vk))
    {
        if (shift) return false;
        if (CapsOn()) return false;
        return true;
    }
    if (_cfg.chinesePunct)
    {
        if (_cfg.punctPair && ((vk == 0xDB && !shift) || (vk == 0x39 && shift) || (vk == 0xDE && shift))) return true;
        wchar_t p;
        if (TryMapPunctuation(vk, shift, p)) return true;
    }
    return false;
}

bool CMengPinTsf::HandleCompositionKey(UINT vk, bool shift, bool caps)
{
    PinyinEngine* e = _engine.get();
    if (!e) return false;

    if (IsLetterVk(vk))
    {
        if (shift || caps)
        {
            CancelComposition();
            wchar_t ch = (wchar_t)('A' + (vk - 'A'));
            e->NoteCommitted(std::wstring(1, ch));
            InsertTextAtSelection(std::wstring(1, ch), 0);
            return true;
        }
        ComposeChar((char)('a' + (vk - 'A')));
        return true;
    }

    switch (vk)
    {
    case 0x08: // Backspace
        e->Backspace();
        if (e->IsComposing())
        {
            RefreshComposition();
        }
        else
        {
            e->Cancel();
            FinishComposition(L"", true);
        }
        return true;
    case 0x1B: // Esc：点选了音节时先退出音节点选
        if (e->HasSyllableFocus())
        {
            e->EndSyllableFocus();
            ShowCandidateWindowForCurrent();
        }
        else
        {
            CancelComposition();
        }
        return true;
    case 0x09: // Tab：先提交，按键本身不拦截
        CommitSelectedOrRaw();
        return false;
    case 0x0D: // Enter：点选音节时提交该字，否则原文上屏
        if (e->HasSyllableFocus()) CommitSelectedOrRaw();
        else CommitRawInput();
        return true;
    case 0x20: // 空格：提交选中/首选
        CommitSelectedOrRaw();
        return true;
    case 0x25: // ←
        e->MoveSelection(-1);
        ShowCandidateWindowForCurrent();
        return true;
    case 0x27: // →
        e->MoveSelection(+1);
        ShowCandidateWindowForCurrent();
        return true;
    case 0x26: // ↑
    case 0x21: // PageUp
    case 0xBD: // -
        e->MovePage(-1);
        ShowCandidateWindowForCurrent();
        return true;
    case 0x28: // ↓
    case 0x22: // PageDown
    case 0xBB: // =
        e->MovePage(+1);
        ShowCandidateWindowForCurrent();
        return true;
    case 0xDE: // ' 分隔符：忽略
        return true;
    default:
        break;
    }

    int num = VkToNumber(vk);
    if (num >= 0)
    {
        int ps = e->PageSize();
        if (num >= 1 && num <= ps)
        {
            int abs = e->PageStart() + (num - 1);
            if (abs < (int)e->Candidates().size()) CommitIndex(abs);
        }
        return true;
    }

    if (_cfg.chinesePunct)
    {
        if (_cfg.punctPair)
        {
            if (vk == 0xDB && !shift) { CommitSelectedOrRaw(); InsertPunctuation(L"【", L"】"); return true; }
            if (vk == 0x39 && shift) { CommitSelectedOrRaw(); InsertPunctuation(L"（", L"）"); return true; }
            if (vk == 0xDE && shift) { CommitSelectedOrRaw(); InsertPunctuation(L"“", L"”"); return true; }
        }
        wchar_t p = 0;
        if (TryMapPunctuation(vk, shift, p))
        {
            CommitSelectedOrRaw();
            InsertPunctuation(std::wstring(1, p), std::wstring());
            return true;
        }
    }
    return false;
}

void CMengPinTsf::HandleKeyDown(UINT vk, BOOL* pfEaten)
{
    *pfEaten = FALSE;

    if (IsShiftVk(vk))
    {
        _shiftDown = true;
        bool clean = !(IsDown(VK_CONTROL) || IsDown(VK_MENU) || IsDown(VK_LWIN) || IsDown(VK_RWIN));
        _shiftTapPossible = clean && _cfg.shiftToggle;
        return;
    }
    _shiftTapPossible = false;

    bool ctrl = IsDown(VK_CONTROL), alt = IsDown(VK_MENU);
    if (ctrl && !alt && vk == 0xBE)
    {
        if (_chineseMode && _cfg.ctrlDotPunct)
        {
            ToggleChinesePunct();
            *pfEaten = TRUE;
        }
        return;
    }
    if (ctrl || alt) return;
    if (IsDown(VK_LWIN) || IsDown(VK_RWIN)) return;
    if (!_chineseMode) return;

    bool shift = IsDown(VK_SHIFT);
    bool caps = CapsOn();

    if (EnsureEngine() == nullptr)
    {
        // 词库缺失：不处理按键，交给应用。
        return;
    }

    if (_engine->IsComposing() && _engine->IsVMode())
    {
        char vc = 0;
        if (TryVModeChar(vk, shift, vc))
        {
            ComposeChar(vc);
            *pfEaten = TRUE;
            return;
        }
    }
    if (_engine->IsComposing())
    {
        *pfEaten = HandleCompositionKey(vk, shift, caps) ? TRUE : FALSE;
        return;
    }

    if (IsLetterVk(vk))
    {
        if (shift || caps) return;
        ComposeChar((char)('a' + (vk - 'A')));
        *pfEaten = TRUE;
        return;
    }

    if (_cfg.chinesePunct)
    {
        if (_cfg.punctPair)
        {
            if (vk == 0xDB && !shift) { InsertPunctuation(L"【", L"】"); *pfEaten = TRUE; return; }
            if (vk == 0x39 && shift) { InsertPunctuation(L"（", L"）"); *pfEaten = TRUE; return; }
            if (vk == 0xDE && shift) { InsertPunctuation(L"“", L"”"); *pfEaten = TRUE; return; }
        }
        wchar_t p = 0;
        if (TryMapPunctuation(vk, shift, p))
        {
            InsertPunctuation(std::wstring(1, p), std::wstring());
            *pfEaten = TRUE;
            return;
        }
    }
}

STDMETHODIMP CMengPinTsf::OnTestKeyDown(ITfContext* pic, WPARAM wParam, LPARAM lParam, BOOL* pfEaten)
{
    if (!pfEaten) return E_POINTER;
    *pfEaten = ShouldEatKey((UINT)wParam) ? TRUE : FALSE;
    return S_OK;
}

STDMETHODIMP CMengPinTsf::OnKeyDown(ITfContext* pic, WPARAM wParam, LPARAM lParam, BOOL* pfEaten)
{
    if (!pfEaten) return E_POINTER;
    *pfEaten = FALSE;
    if (pic) SetContext(pic);
    HandleKeyDown((UINT)wParam, pfEaten);
    return S_OK;
}

STDMETHODIMP CMengPinTsf::OnTestKeyUp(ITfContext*, WPARAM, LPARAM, BOOL* pfEaten)
{
    if (pfEaten) *pfEaten = FALSE;
    return S_OK;
}

STDMETHODIMP CMengPinTsf::OnKeyUp(ITfContext*, WPARAM wParam, LPARAM, BOOL* pfEaten)
{
    if (pfEaten) *pfEaten = FALSE;
    UINT vk = (UINT)wParam;
    if (IsShiftVk(vk))
    {
        if (_shiftTapPossible && _shiftDown)
        {
            bool mouseDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0 ||
                             (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
            if (!mouseDown) ToggleMode();
        }
        _shiftTapPossible = false;
        _shiftDown = false;
    }
    return S_OK;
}

// ---------------- COM 类厂与注册 ----------------

class CClassFactory : public IClassFactory
{
    LONG _cRef = 1;

public:
    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IClassFactory))
        {
            *ppv = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return (ULONG)InterlockedIncrement(&_cRef); }
    STDMETHODIMP_(ULONG) Release() override
    {
        LONG c = InterlockedDecrement(&_cRef);
        if (c == 0) delete this;
        return (ULONG)c;
    }
    STDMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override
    {
        if (pUnkOuter) return CLASS_E_NOAGGREGATION;
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        CMengPinTsf* p = new CMengPinTsf();
        if (!p) return E_OUTOFMEMORY;
        HRESULT hr = p->QueryInterface(riid, ppv);
        p->Release();
        return hr;
    }
    STDMETHODIMP LockServer(BOOL fLock) override
    {
        if (fLock) InterlockedIncrement(&g_cRef);
        else InterlockedDecrement(&g_cRef);
        return S_OK;
    }
};

static void WriteKeyStr(HKEY hRoot, const wchar_t* sub, const wchar_t* name, const wchar_t* val)
{
    HKEY hKey = nullptr;
    if (RegCreateKeyExW(hRoot, sub, 0, nullptr, 0, KEY_SET_VALUE, nullptr, &hKey, nullptr) != ERROR_SUCCESS)
        return;
    RegSetValueExW(hKey, name, 0, REG_SZ, (const BYTE*)val, (DWORD)((wcslen(val) + 1) * sizeof(wchar_t)));
    RegCloseKey(hKey);
}

extern "C" BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_hInst = hinst;
        DisableThreadLibraryCalls(hinst);
    }
    return TRUE;
}

extern "C" HRESULT WINAPI DllCanUnloadNow()
{
    return g_cRef == 0 ? S_OK : S_FALSE;
}

extern "C" HRESULT WINAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv)
{
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (!IsEqualCLSID(rclsid, CLSID_MengPinTsf)) return CLASS_E_CLASSNOTAVAILABLE;
    CClassFactory* cf = new CClassFactory();
    if (!cf) return E_OUTOFMEMORY;
    HRESULT hr = cf->QueryInterface(riid, ppv);
    cf->Release();
    return hr;
}

extern "C" HRESULT WINAPI DllRegisterServer()
{
    HRESULT hrCo = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);

    wchar_t szPath[MAX_PATH] = {0};
    GetModuleFileNameW(g_hInst, szPath, MAX_PATH);
    std::wstring dir = DirName(szPath);

    wchar_t szKey[MAX_PATH] = {0};
    StringCchPrintfW(szKey, MAX_PATH, L"SOFTWARE\\Classes\\CLSID\\%s", kWzClsid);
    WriteKeyStr(HKEY_LOCAL_MACHINE, szKey, nullptr, L"萌拼输入法 TSF 文本服务");

    wchar_t szInproc[MAX_PATH] = {0};
    StringCchPrintfW(szInproc, MAX_PATH, L"SOFTWARE\\Classes\\CLSID\\%s\\InprocServer32", kWzClsid);
    WriteKeyStr(HKEY_LOCAL_MACHINE, szInproc, nullptr, szPath);
    WriteKeyStr(HKEY_LOCAL_MACHINE, szInproc, L"ThreadingModel", L"Apartment");

    std::wstring icon = JoinPath(dir, L"MengPinTsf.ico");

    HRESULT hr = E_FAIL;
    ITfInputProcessorProfiles* pip = nullptr;
    if (SUCCEEDED(CoCreateInstance(CLSID_TF_InputProcessorProfiles, nullptr, CLSCTX_INPROC_SERVER,
                                   IID_ITfInputProcessorProfiles, (void**)&pip)) && pip)
    {
        hr = pip->Register(CLSID_MengPinTsf);
        if (SUCCEEDED(hr))
        {
            ITfCategoryMgr* pcat = nullptr;
            if (SUCCEEDED(CoCreateInstance(CLSID_TF_CategoryMgr, nullptr, CLSCTX_INPROC_SERVER,
                                           IID_ITfCategoryMgr, (void**)&pcat)) && pcat)
            {
                pcat->RegisterCategory(CLSID_MengPinTsf, GUID_TFCAT_TIP_KEYBOARD, CLSID_MengPinTsf);
                pcat->Release();
            }
            ITfInputProcessorProfileMgr* pmgr = nullptr;
            if (SUCCEEDED(pip->QueryInterface(IID_ITfInputProcessorProfileMgr, (void**)&pmgr)) && pmgr)
            {
                const wchar_t* desc = L"萌拼输入法";
                hr = pmgr->RegisterProfile(CLSID_MengPinTsf, 0x0804, GUID_MengPinProfile,
                                           desc, (ULONG)wcslen(desc),
                                           icon.c_str(), (ULONG)icon.size(),
                                           0, nullptr, 0, TRUE, 0);
                pmgr->Release();
            }
        }
        pip->Release();
    }
    if (SUCCEEDED(hrCo)) CoUninitialize();
    return hr;
}

extern "C" HRESULT WINAPI DllUnregisterServer()
{
    HRESULT hrCo = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);

    ITfInputProcessorProfiles* pip = nullptr;
    if (SUCCEEDED(CoCreateInstance(CLSID_TF_InputProcessorProfiles, nullptr, CLSCTX_INPROC_SERVER,
                                   IID_ITfInputProcessorProfiles, (void**)&pip)) && pip)
    {
        ITfInputProcessorProfileMgr* pmgr = nullptr;
        if (SUCCEEDED(pip->QueryInterface(IID_ITfInputProcessorProfileMgr, (void**)&pmgr)) && pmgr)
        {
            pmgr->UnregisterProfile(CLSID_MengPinTsf, 0x0804, GUID_MengPinProfile, 0);
            pmgr->Release();
        }
        ITfCategoryMgr* pcat = nullptr;
        if (SUCCEEDED(CoCreateInstance(CLSID_TF_CategoryMgr, nullptr, CLSCTX_INPROC_SERVER,
                                       IID_ITfCategoryMgr, (void**)&pcat)) && pcat)
        {
            pcat->UnregisterCategory(CLSID_MengPinTsf, GUID_TFCAT_TIP_KEYBOARD, CLSID_MengPinTsf);
            pcat->Release();
        }
        pip->Unregister(CLSID_MengPinTsf);
        pip->Release();
    }

    wchar_t szKey[MAX_PATH] = {0};
    StringCchPrintfW(szKey, MAX_PATH, L"SOFTWARE\\Classes\\CLSID\\%s", kWzClsid);
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, szKey);

    if (SUCCEEDED(hrCo)) CoUninitialize();
    return S_OK;
}
