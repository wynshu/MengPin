// 输入法设置（与 config/settings.tsv 兼容）。
#pragma once
#include <string>

namespace mp {

struct ImeSettings
{
    static constexpr int MinCandidates = 5;
    static constexpr int MaxCandidates = 9;

    bool traditional = false;
    bool startEnglish = false;
    bool showStatusBar = true;
    bool autoStart = false;
    bool initials = true;
    bool correction = true;
    bool fuzzy = true;
    bool chinesePunct = true;
    bool punctPair = true;

    int candidateCount = 5;
    bool followCaret = true;
    bool syllableSeparator = true;
    int skinId = 0;

    bool learning = true;

    bool shiftToggle = true;
    bool commitRawOnToggle = true;
    bool ctrlDotPunct = true;
    bool segment = true;
    bool assoc = true;

    static ImeSettings Load(const std::wstring& path);
    void ResetToDefaults();
    void Save(const std::wstring& path) const;
};

} // namespace mp
