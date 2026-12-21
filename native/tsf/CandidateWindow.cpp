#include "CandidateWindow.h"
#include "../core/mp_string.h"
#include <windowsx.h>
#include <algorithm>
#include <cstring>

namespace {

struct SkinColors
{
    unsigned bgFrom, bgTo, border, composition, text, number, hint, page, hover, selFrom, selTo;
};

const SkinColors kSkins[6] = {
    {0xFFF3F9, 0xF0ECFF, 0xFF9AC6, 0x7C3AED, 0x4A2E63, 0xE0459B, 0x9678AA, 0xB07CD8, 0xFFE1EF, 0xFF82B8, 0x9B7BF0},
    {0xFFF7F9, 0xFFEAF1, 0xF7A8B8, 0xC84C6D, 0x6E3040, 0xE35D83, 0xA67985, 0xC9768D, 0xFFE3EA, 0xF48CA8, 0xE783B5},
    {0xF3FAFF, 0xE8F0FF, 0x8FC7F0, 0x2563EB, 0x27476A, 0x2589D8, 0x7390A9, 0x6699CC, 0xDDEFFF, 0x64B5F6, 0x818CF8},
    {0xF3FFF9, 0xE9F8F1, 0x86D3B0, 0x168566, 0x275B49, 0x1B9C78, 0x72998A, 0x62A98E, 0xDDF5E9, 0x5BC99E, 0x68B7A0},
    {0x2E263D, 0x221D31, 0x8D70B8, 0xD8B4FE, 0xF4EEFF, 0xF0A6D2, 0xB7A6C8, 0xC1A3DE, 0x453655, 0x9A6AC3, 0x7456B5},
    {0xFFF9F0, 0xFFF0E2, 0xF2B279, 0xD96A23, 0x6F4228, 0xE27B36, 0xAD8B73, 0xC48B5C, 0xFFE6CC, 0xF2A65A, 0xE8896A},
};

COLORREF Hex(unsigned rgb)
{
    return RGB((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
}

HFONT MakeUiFont(HDC dc, int pt10, bool bold)
{
    int dpi = GetDeviceCaps(dc, LOGPIXELSY);
    LOGFONTW lf;
    std::memset(&lf, 0, sizeof(lf));
    lf.lfHeight = -MulDiv(pt10, dpi, 720);
    lf.lfWeight = bold ? FW_BOLD : FW_NORMAL;
    lf.lfCharSet = DEFAULT_CHARSET;
    lf.lfQuality = CLEARTYPE_QUALITY;
    lstrcpynW(lf.lfFaceName, L"Microsoft YaHei UI", 31);
    return CreateFontIndirectW(&lf);
}

SIZE TextSize(HDC dc, HFONT font, const std::wstring& s)
{
    SIZE sz = {0, 0};
    HGDIOBJ old = SelectObject(dc, font);
    if (!s.empty()) GetTextExtentPoint32W(dc, s.c_str(), (int)s.size(), &sz);
    SelectObject(dc, old);
    return sz;
}

void DrawTextAt(HDC dc, HFONT font, const std::wstring& s, int x, int y, COLORREF color)
{
    if (s.empty()) return;
    HGDIOBJ oldFont = SelectObject(dc, font);
    SetTextColor(dc, color);
    TextOutW(dc, x, y, s.c_str(), (int)s.size());
    SelectObject(dc, oldFont);
}

int ItemWidth(HDC dc, HFONT candFont, HFONT numFont, const mp::Candidate& c, int number)
{
    SIZE ns = TextSize(dc, numFont, std::to_wstring(number));
    SIZE ws = TextSize(dc, candFont, c.text);
    return 10 + ns.cx + 4 + ws.cx + 10;
}

} // namespace

CandidateWindow::CandidateWindow(HINSTANCE hInst, std::function<void(int)> onPick,
                                 std::function<void(int)> onSyllablePick)
    : _hInst(hInst), _onPick(std::move(onPick)), _onSyllablePick(std::move(onSyllablePick))
{
}

CandidateWindow::~CandidateWindow()
{
    if (_hwnd)
    {
        DestroyWindow(_hwnd);
        _hwnd = nullptr;
    }
}

bool CandidateWindow::EnsureWindow()
{
    if (_hwnd) return true;
    static bool registered = false;
    const wchar_t* kClass = L"MengPinCandidateWnd";
    if (!registered)
    {
        WNDCLASSEXW wc;
        std::memset(&wc, 0, sizeof(wc));
        wc.cbSize = sizeof(wc);
        wc.style = CS_DROPSHADOW;
        wc.lpfnWndProc = &CandidateWindow::WndProc;
        wc.hInstance = _hInst;
        wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        wc.lpszClassName = kClass;
        if (!RegisterClassExW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return false;
        registered = true;
    }
    _hwnd = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST, kClass, L"", WS_POPUP,
                            0, 0, 10, 10, nullptr, nullptr, _hInst, this);
    return _hwnd != nullptr;
}

LRESULT CALLBACK CandidateWindow::WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam)
{
    if (msg == WM_NCCREATE)
    {
        CREATESTRUCTW* cs = (CREATESTRUCTW*)lParam;
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, (LONG_PTR)cs->lpCreateParams);
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
    CandidateWindow* self = (CandidateWindow*)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    if (self) return self->HandleMessage(msg, wParam, lParam);
    return DefWindowProcW(hwnd, msg, wParam, lParam);
}

LRESULT CandidateWindow::HandleMessage(UINT msg, WPARAM wParam, LPARAM lParam)
{
    switch (msg)
    {
    case WM_ERASEBKGND:
        return 1;
    case WM_MOUSEACTIVATE:
        return MA_NOACTIVATE;
    case WM_PAINT:
    {
        PAINTSTRUCT ps;
        HDC hdc = BeginPaint(_hwnd, &ps);
        if (hdc && _width > 0 && _height > 0) Paint(hdc, _width, _height);
        EndPaint(_hwnd, &ps);
        return 0;
    }
    case WM_LBUTTONDOWN:
    {
        POINT pt = {GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        int syl = -1;
        for (const Hit& h : _syllableHits)
        {
            if (PtInRect(&h.rect, pt)) { syl = h.absIndex; break; }
        }
        if (syl >= 0 && _onSyllablePick)
        {
            _onSyllablePick(syl);
            return 0;
        }
        int pick = -1;
        for (const Hit& h : _hits)
        {
            if (PtInRect(&h.rect, pt)) { pick = h.absIndex; break; }
        }
        if (pick >= 0 && _onPick) _onPick(pick);
        return 0;
    }
    case WM_MOUSEMOVE:
    {
        POINT pt = {GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        int syl = -1;
        for (const Hit& h : _syllableHits)
        {
            if (PtInRect(&h.rect, pt)) { syl = h.absIndex; break; }
        }
        int hit = -1;
        for (const Hit& h : _hits)
        {
            if (PtInRect(&h.rect, pt)) { hit = h.absIndex; break; }
        }
        if (hit != _hover || syl != _hoverSyllable)
        {
            _hover = hit;
            _hoverSyllable = syl;
            InvalidateRect(_hwnd, nullptr, FALSE);
        }
        return 0;
    }
    default:
        return DefWindowProcW(_hwnd, msg, wParam, lParam);
    }
}

void CandidateWindow::Recalc()
{
    HDC dc = GetDC(_hwnd);
    HFONT fComp = MakeUiFont(dc, 125, true);
    HFONT fCand = MakeUiFont(dc, 125, true);
    HFONT fNum = MakeUiFont(dc, 95, true);
    HFONT fHint = MakeUiFont(dc, 95, false);
    HFONT fPage = MakeUiFont(dc, 85, true);

    int start = _page * _pageSize;
    int count = std::min(_pageSize, std::max(0, (int)_cands.size() - start));
    int rowW;
    if (count == 0)
    {
        rowW = TextSize(dc, fHint, L"无候选 · Enter 输出原文 · Esc 取消").cx;
    }
    else
    {
        rowW = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) rowW += 2;
            rowW += ItemWidth(dc, fCand, fNum, _cands[start + i], i + 1);
        }
        if ((int)_cands.size() > _pageSize) rowW += 10 + TextSize(dc, fPage, L"99/99").cx;
    }
    int headerW = TextSize(dc, fComp, _header.empty() ? std::wstring(L" ") : _header).cx + 6;
    int contentW = std::max(std::max(headerW, rowW), 140);
    _width = 14 + contentW + 12;
    _height = 84;

    DeleteObject(fComp);
    DeleteObject(fCand);
    DeleteObject(fNum);
    DeleteObject(fHint);
    DeleteObject(fPage);
    ReleaseDC(_hwnd, dc);

    HRGN rgn = CreateRoundRectRgn(0, 0, _width + 1, _height + 1, 26, 26);
    SetWindowRgn(_hwnd, rgn, TRUE);
}

void CandidateWindow::Show(const std::wstring& header, const std::vector<mp::Candidate>& cands, int page,
                           int selected, int pageSize, bool assoc, int skinId, POINT anchor,
                           const std::vector<std::pair<int, int>>& syllableSpans, int focusSyllable)
{
    if (!EnsureWindow()) return;
    _header = header;
    _cands = cands;
    _pageSize = std::max(1, pageSize);
    int pages = _cands.empty() ? 0 : ((int)_cands.size() + _pageSize - 1) / _pageSize;
    _page = pages > 0 ? std::max(0, std::min(page, pages - 1)) : 0;
    _selected = selected;
    _assoc = assoc;
    _skinId = std::max(0, std::min(5, skinId));
    _hover = -1;
    _hoverSyllable = -1;
    _syllableSpans = syllableSpans;
    _focusSyllable = focusSyllable;

    Recalc();

    POINT pt = anchor;
    MONITORINFO mi;
    std::memset(&mi, 0, sizeof(mi));
    mi.cbSize = sizeof(mi);
    HMONITOR hm = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
    RECT work = {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
    if (hm && GetMonitorInfoW(hm, &mi)) work = mi.rcWork;

    int x = anchor.x - 6;
    int y = anchor.y + 12;
    if (y + _height > work.bottom) y = anchor.y - _height - 22;
    if (x + _width > work.right) x = work.right - _width;
    if (x < work.left) x = work.left;
    if (y < work.top) y = work.top;

    SetWindowPos(_hwnd, HWND_TOPMOST, x, y, _width, _height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    InvalidateRect(_hwnd, nullptr, FALSE);
}

void CandidateWindow::Hide()
{
    if (_hwnd && IsWindowVisible(_hwnd)) ShowWindow(_hwnd, SW_HIDE);
    _hits.clear();
    _syllableHits.clear();
}

void CandidateWindow::Paint(HDC target, int w, int h)
{
    HDC mem = CreateCompatibleDC(target);
    HBITMAP bmp = CreateCompatibleBitmap(target, w, h);
    HGDIOBJ oldBmp = SelectObject(mem, bmp);

    const SkinColors& sk = kSkins[_skinId];
    COLORREF bgFrom = Hex(sk.bgFrom), bgTo = Hex(sk.bgTo), border = Hex(sk.border);

    // 背景横向渐变
    TRIVERTEX verts[2];
    verts[0].x = 0; verts[0].y = 0;
    verts[0].Red = (COLORREF)((GetRValue(bgFrom) << 8) | GetRValue(bgFrom));
    verts[0].Green = (COLORREF)((GetGValue(bgFrom) << 8) | GetGValue(bgFrom));
    verts[0].Blue = (COLORREF)((GetBValue(bgFrom) << 8) | GetBValue(bgFrom));
    verts[0].Alpha = 0;
    verts[1].x = w; verts[1].y = h;
    verts[1].Red = (COLORREF)((GetRValue(bgTo) << 8) | GetRValue(bgTo));
    verts[1].Green = (COLORREF)((GetGValue(bgTo) << 8) | GetGValue(bgTo));
    verts[1].Blue = (COLORREF)((GetBValue(bgTo) << 8) | GetBValue(bgTo));
    verts[1].Alpha = 0;
    GRADIENT_RECT grect = {0, 1};
    GradientFill(mem, verts, 2, &grect, 1, GRADIENT_FILL_RECT_H);

    // 边框
    HPEN hPen = CreatePen(PS_SOLID, 2, border);
    HGDIOBJ oldPen = SelectObject(mem, hPen);
    HGDIOBJ oldBrush = SelectObject(mem, GetStockObject(NULL_BRUSH));
    RoundRect(mem, 1, 1, w - 2, h - 2, 26, 26);
    SelectObject(mem, oldBrush);
    SelectObject(mem, oldPen);
    DeleteObject(hPen);

    SetBkMode(mem, TRANSPARENT);

    HFONT fComp = MakeUiFont(mem, 125, true);
    HFONT fCand = MakeUiFont(mem, 125, true);
    HFONT fNum = MakeUiFont(mem, 95, true);
    HFONT fHint = MakeUiFont(mem, 95, false);
    HFONT fPage = MakeUiFont(mem, 85, true);

    const int contentX = 14;
    const int headerTop = 9;
    const int headerH = 24;
    const int dividerY = 38;
    const int rowTop = 45;
    const int rowH = 31;
    const int itemGap = 2;

    // 拼音/组合串：按音节划分点击区域
    SIZE cs = TextSize(mem, fComp, _header);
    _syllableHits.clear();
    for (size_t si = 0; si < _syllableSpans.size(); si++)
    {
        int st = _syllableSpans[si].first, len = _syllableSpans[si].second;
        if (st < 0 || len <= 0 || st + len > (int)_header.size()) continue;
        SIZE pre = TextSize(mem, fComp, _header.substr(0, (size_t)st));
        SIZE seg = TextSize(mem, fComp, _header.substr((size_t)st, (size_t)len));
        RECT r = {contentX + pre.cx - 2, headerTop + 2, contentX + pre.cx + seg.cx + 2, headerTop + headerH - 2};
        bool focused = (int)si == _focusSyllable;
        bool hovered = (int)si == _hoverSyllable;
        if (focused || hovered)
        {
            HBRUSH hb = CreateSolidBrush(Hex(sk.hover));
            HRGN pill = CreateRoundRectRgn(r.left, r.top, r.right + 1, r.bottom + 1, 12, 12);
            FillRgn(mem, pill, hb);
            DeleteObject(pill);
            DeleteObject(hb);
            if (focused)
            {
                HPEN up = CreatePen(PS_SOLID, 2, Hex(sk.selTo));
                HGDIOBJ op = SelectObject(mem, up);
                MoveToEx(mem, r.left + 3, r.bottom + 2, nullptr);
                LineTo(mem, r.right - 3, r.bottom + 2);
                SelectObject(mem, op);
                DeleteObject(up);
            }
        }
        _syllableHits.push_back(Hit{r, (int)si});
    }
    DrawTextAt(mem, fComp, _header, contentX, headerTop + (headerH - cs.cy) / 2, Hex(sk.composition));

    // 分隔线
    HPEN divPen = CreatePen(PS_SOLID, 1, border);
    HGDIOBJ oldPen2 = SelectObject(mem, divPen);
    MoveToEx(mem, contentX, dividerY, nullptr);
    LineTo(mem, w - 14, dividerY);
    SelectObject(mem, oldPen2);
    DeleteObject(divPen);

    _hits.clear();
    int start = _page * _pageSize;
    int count = std::min(_pageSize, std::max(0, (int)_cands.size() - start));
    if (count == 0)
    {
        const std::wstring hint = L"无候选 · Enter 输出原文 · Esc 取消";
        SIZE hs = TextSize(mem, fHint, hint);
        DrawTextAt(mem, fHint, hint, contentX, rowTop + (rowH - hs.cy) / 2, Hex(sk.hint));
    }
    else
    {
        int x = contentX;
        for (int i = 0; i < count; i++)
        {
            int abs = start + i;
            const mp::Candidate& c = _cands[abs];
            int itemW = ItemWidth(mem, fCand, fNum, c, i + 1);
            RECT rect = {x, rowTop, x + itemW, rowTop + rowH};
            bool selected = abs == _selected;
            bool hovered = abs == _hover;

            if (selected)
            {
                HRGN itemRgn = CreateRoundRectRgn(rect.left, rect.top, rect.right + 1, rect.bottom + 1, 14, 14);
                int saved = SaveDC(mem);
                SelectClipRgn(mem, itemRgn);
                COLORREF sf = Hex(sk.selFrom), st = Hex(sk.selTo);
                TRIVERTEX iv[2];
                iv[0].x = rect.left; iv[0].y = rect.top;
                iv[0].Red = (COLORREF)((GetRValue(sf) << 8) | GetRValue(sf));
                iv[0].Green = (COLORREF)((GetGValue(sf) << 8) | GetGValue(sf));
                iv[0].Blue = (COLORREF)((GetBValue(sf) << 8) | GetBValue(sf));
                iv[0].Alpha = 0;
                iv[1].x = rect.right; iv[1].y = rect.bottom;
                iv[1].Red = (COLORREF)((GetRValue(st) << 8) | GetRValue(st));
                iv[1].Green = (COLORREF)((GetGValue(st) << 8) | GetGValue(st));
                iv[1].Blue = (COLORREF)((GetBValue(st) << 8) | GetBValue(st));
                iv[1].Alpha = 0;
                GRADIENT_RECT ir = {0, 1};
                GradientFill(mem, iv, 2, &ir, 1, GRADIENT_FILL_RECT_H);
                RestoreDC(mem, saved);
                DeleteObject(itemRgn);
            }
            else if (hovered)
            {
                HBRUSH hb = CreateSolidBrush(Hex(sk.hover));
                HRGN itemRgn = CreateRoundRectRgn(rect.left, rect.top, rect.right + 1, rect.bottom + 1, 14, 14);
                FillRgn(mem, itemRgn, hb);
                DeleteObject(itemRgn);
                DeleteObject(hb);
            }

            std::wstring num = std::to_wstring(i + 1);
            SIZE ns = TextSize(mem, fNum, num);
            SIZE ws = TextSize(mem, fCand, c.text);
            int numX = x + 10;
            int numY = rowTop + (rowH - ns.cy) / 2;
            int wordX = numX + ns.cx + 4;
            int wordY = rowTop + (rowH - ws.cy) / 2;
            DrawTextAt(mem, fNum, num, numX, numY, selected ? RGB(255, 255, 255) : Hex(sk.number));
            DrawTextAt(mem, fCand, c.text, wordX, wordY, selected ? RGB(255, 255, 255) : Hex(sk.text));

            _hits.push_back(Hit{rect, abs});
            x += itemW + itemGap;
        }

        if ((int)_cands.size() > _pageSize)
        {
            int pageCount = ((int)_cands.size() + _pageSize - 1) / _pageSize;
            std::wstring pg = std::to_wstring(_page + 1) + L"/" + std::to_wstring(pageCount);
            SIZE ps = TextSize(mem, fPage, pg);
            DrawTextAt(mem, fPage, pg, w - 12 - ps.cx, rowTop + (rowH - ps.cy) / 2, Hex(sk.page));
        }
    }

    DeleteObject(fComp);
    DeleteObject(fCand);
    DeleteObject(fNum);
    DeleteObject(fHint);
    DeleteObject(fPage);

    BitBlt(target, 0, 0, w, h, mem, 0, 0, SRCCOPY);
    SelectObject(mem, oldBmp);
    DeleteObject(bmp);
    DeleteDC(mem);
}
