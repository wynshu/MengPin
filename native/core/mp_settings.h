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

    // 双拼方案：空 = 全拼；mengpin = 萌拼双拼（自研方案）
    std::string shuangpin;

    static ImeSettings Load(const std::wstring& path);
    void ResetToDefaults();
    void Save(const std::wstring& path) const;
};

// 解析配置目录：
//   1. 环境变量 LOCALIME_CONFIG 优先；
//   2. 源码/便携目录（<数据目录>/../config 可写）直接使用安装目录下的 config；
//   3. 安装到 Program Files 等只读目录时回退到 %LOCALAPPDATA%\MengPin\config，
//      首次运行会把旧安装目录里的 settings.tsv / user_dict.tsv 迁移过来。
std::wstring ResolveConfigDir(const std::wstring& dataDir);

} // namespace mp
