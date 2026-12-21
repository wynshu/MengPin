// MengPin TSF 外壳：仅用于让“萌拼输入法”出现在 Windows 输入法列表中。
// 不处理任何按键（全部放行），实际输入仍由托盘程序与引擎完成。
#include <windows.h>
#include <ole2.h>
#include <msctf.h>
#include <strsafe.h>

static HINSTANCE g_hInst = nullptr;
static LONG g_cRef = 0;

// 外壳 COM 类与语言配置的唯一标识。
static const CLSID CLSID_MengPinTsf =
    {0x6d3c9a51, 0x7b2e, 0x4f0a, {0x9c, 0x5d, 0x2e, 0x8b, 0x1a, 0x4f, 0x7c, 0x31}};
static const GUID GUID_MengPinProfile =
    {0xb4e92c77, 0x3a1d, 0x4e58, {0x9f, 0x60, 0x7c, 0x2d, 0x8a, 0x5b, 0x1e, 0x93}};
static const wchar_t kWzClsid[] = L"{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}";

class CMengPinTsf : public ITfTextInputProcessor,
                    public ITfThreadMgrEventSink,
                    public ITfKeyEventSink
{
    LONG _cRef;
    ITfThreadMgr* _ptim;
    TfClientId _tid;
    DWORD _dwThreadMgrEventSinkCookie;
    bool _fKeyAdvised;

public:
    CMengPinTsf()
        : _cRef(1), _ptim(nullptr), _tid(0),
          _dwThreadMgrEventSinkCookie(TF_INVALID_COOKIE), _fKeyAdvised(false) {}

    STDMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (IsEqualIID(riid, IID_IUnknown))
            *ppv = static_cast<ITfTextInputProcessor*>(this);
        else if (IsEqualIID(riid, IID_ITfTextInputProcessor))
            *ppv = static_cast<ITfTextInputProcessor*>(this);
        else if (IsEqualIID(riid, IID_ITfThreadMgrEventSink))
            *ppv = static_cast<ITfThreadMgrEventSink*>(this);
        else if (IsEqualIID(riid, IID_ITfKeyEventSink))
            *ppv = static_cast<ITfKeyEventSink*>(this);
        else
            return E_NOINTERFACE;
        static_cast<IUnknown*>(*ppv)->AddRef();
        return S_OK;
    }

    STDMETHODIMP_(ULONG) AddRef() override { return (ULONG)InterlockedIncrement(&_cRef); }

    STDMETHODIMP_(ULONG) Release() override
    {
        LONG c = InterlockedDecrement(&_cRef);
        if (c == 0) delete this;
        return (ULONG)c;
    }

    STDMETHODIMP Activate(ITfThreadMgr* ptim, TfClientId tid) override
    {
        if (!ptim) return E_INVALIDARG;
        _ptim = ptim;
        _ptim->AddRef();
        _tid = tid;
        ITfSource* psrc = nullptr;
        if (SUCCEEDED(_ptim->QueryInterface(IID_ITfSource, (void**)&psrc)) && psrc)
        {
            psrc->AdviseSink(IID_ITfThreadMgrEventSink,
                             static_cast<ITfThreadMgrEventSink*>(this),
                             &_dwThreadMgrEventSinkCookie);
            psrc->Release();
        }
        ITfKeystrokeMgr* pkm = nullptr;
        if (SUCCEEDED(_ptim->QueryInterface(IID_ITfKeystrokeMgr, (void**)&pkm)) && pkm)
        {
            _fKeyAdvised = SUCCEEDED(pkm->AdviseKeyEventSink(tid, static_cast<ITfKeyEventSink*>(this), TRUE));
            pkm->Release();
        }
        return S_OK;
    }

    STDMETHODIMP Deactivate() override
    {
        if (_ptim)
        {
            if (_fKeyAdvised)
            {
                ITfKeystrokeMgr* pkm = nullptr;
                if (SUCCEEDED(_ptim->QueryInterface(IID_ITfKeystrokeMgr, (void**)&pkm)) && pkm)
                {
                    pkm->UnadviseKeyEventSink(_tid);
                    pkm->Release();
                }
                _fKeyAdvised = false;
            }
            if (_dwThreadMgrEventSinkCookie != TF_INVALID_COOKIE)
            {
                ITfSource* psrc = nullptr;
                if (SUCCEEDED(_ptim->QueryInterface(IID_ITfSource, (void**)&psrc)) && psrc)
                {
                    psrc->UnadviseSink(_dwThreadMgrEventSinkCookie);
                    psrc->Release();
                }
                _dwThreadMgrEventSinkCookie = TF_INVALID_COOKIE;
            }
            _ptim->Release();
            _ptim = nullptr;
        }
        _tid = 0;
        return S_OK;
    }

    // ITfThreadMgrEventSink：不跟踪文档与焦点。
    STDMETHODIMP OnInitDocumentMgr(ITfDocumentMgr*) override { return S_OK; }
    STDMETHODIMP OnUninitDocumentMgr(ITfDocumentMgr*) override { return S_OK; }
    STDMETHODIMP OnSetFocus(ITfDocumentMgr*, ITfDocumentMgr*) override { return S_OK; }
    STDMETHODIMP OnPushContext(ITfContext*) override { return S_OK; }
    STDMETHODIMP OnPopContext(ITfContext*) override { return S_OK; }

    // ITfKeyEventSink：所有按键都不拦截。
    STDMETHODIMP OnSetFocus(BOOL) override { return S_OK; }

    STDMETHODIMP OnTestKeyDown(ITfContext*, WPARAM, LPARAM, BOOL* pfEaten) override
    {
        if (pfEaten) *pfEaten = FALSE;
        return S_OK;
    }

    STDMETHODIMP OnKeyDown(ITfContext*, WPARAM, LPARAM, BOOL* pfEaten) override
    {
        if (pfEaten) *pfEaten = FALSE;
        return S_OK;
    }

    STDMETHODIMP OnTestKeyUp(ITfContext*, WPARAM, LPARAM, BOOL* pfEaten) override
    {
        if (pfEaten) *pfEaten = FALSE;
        return S_OK;
    }

    STDMETHODIMP OnKeyUp(ITfContext*, WPARAM, LPARAM, BOOL* pfEaten) override
    {
        if (pfEaten) *pfEaten = FALSE;
        return S_OK;
    }

    STDMETHODIMP OnPreservedKey(ITfContext*, REFGUID, BOOL* pfEaten) override
    {
        if (pfEaten) *pfEaten = FALSE;
        return S_OK;
    }
};

class CClassFactory : public IClassFactory
{
    LONG _cRef;

public:
    CClassFactory() : _cRef(1) {}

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
    RegSetValueExW(hKey, name, 0, REG_SZ, (const BYTE*)val,
                   (DWORD)((wcslen(val) + 1) * sizeof(wchar_t)));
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
    if (!IsEqualCLSID(rclsid, CLSID_MengPinTsf))
        return CLASS_E_CLASSNOTAVAILABLE;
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
    wchar_t szDir[MAX_PATH] = {0};
    StringCchCopyW(szDir, MAX_PATH, szPath);
    wchar_t* pSlash = wcsrchr(szDir, L'\\');
    if (pSlash) *pSlash = 0;

    wchar_t szKey[MAX_PATH] = {0};
    StringCchPrintfW(szKey, MAX_PATH, L"SOFTWARE\\Classes\\CLSID\\%s", kWzClsid);
    WriteKeyStr(HKEY_LOCAL_MACHINE, szKey, nullptr, L"MengPin TSF Shell");

    wchar_t szInproc[MAX_PATH] = {0};
    StringCchPrintfW(szInproc, MAX_PATH, L"SOFTWARE\\Classes\\CLSID\\%s\\InprocServer32", kWzClsid);
    WriteKeyStr(HKEY_LOCAL_MACHINE, szInproc, nullptr, szPath);
    WriteKeyStr(HKEY_LOCAL_MACHINE, szInproc, L"ThreadingModel", L"Apartment");

    wchar_t szIcon[MAX_PATH] = {0};
    StringCchPrintfW(szIcon, MAX_PATH, L"%s\\MengPinTsf.ico", szDir);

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
                                           szIcon, (ULONG)wcslen(szIcon),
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
        pip->Unregister(CLSID_MengPinTsf);
        pip->Release();
    }

    wchar_t szKey[MAX_PATH] = {0};
    StringCchPrintfW(szKey, MAX_PATH, L"SOFTWARE\\Classes\\CLSID\\%s", kWzClsid);
    RegDeleteTreeW(HKEY_LOCAL_MACHINE, szKey);

    if (SUCCEEDED(hrCo)) CoUninitialize();
    return S_OK;
}
