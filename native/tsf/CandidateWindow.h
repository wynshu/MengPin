// 候选窗：自绘 Win32 弹出窗口（不抢焦点、跟随光标位置）。
#pragma once
#include <windows.h>
#include <functional>
#include <string>
#include <vector>
#include "../core/mp_dict.h"

class CandidateWindow
{
public:
    CandidateWindow(HINSTANCE hInst, std::function<void(int)> onPick, std::function<void(int)> onSyllablePick = nullptr);
    ~CandidateWindow();

    void Show(const std::wstring& header, const std::vector<mp::Candidate>& cands, int page, int selected,
              int pageSize, bool assoc, int skinId, POINT anchor,
              const std::vector<std::pair<int, int>>& syllableSpans = {}, int focusSyllable = -1);
    void Hide();
    bool Visible() const { return _hwnd != nullptr && IsWindowVisible(_hwnd) != FALSE; }

private:
    struct Hit
    {
        RECT rect;
        int absIndex;
    };

    HINSTANCE _hInst;
    std::function<void(int)> _onPick;
    std::function<void(int)> _onSyllablePick;
    HWND _hwnd = nullptr;
    std::wstring _header;
    std::vector<mp::Candidate> _cands;
    int _page = 0;
    int _selected = -1;
    int _pageSize = 5;
    int _hover = -1;
    int _hoverSyllable = -1;
    bool _assoc = false;
    int _skinId = 0;
    int _width = 0;
    int _height = 0;
    std::vector<Hit> _hits;
    std::vector<std::pair<int, int>> _syllableSpans;
    std::vector<Hit> _syllableHits;
    int _focusSyllable = -1;

    bool EnsureWindow();
    void Recalc();
    void Paint(HDC hdc, int w, int h);
    static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT msg, WPARAM wParam, LPARAM lParam);
};
