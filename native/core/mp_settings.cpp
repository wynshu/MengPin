#include "mp_settings.h"
#include "mp_shuangpin.h"
#include "mp_string.h"
#include <algorithm>

namespace mp {

namespace {

bool DirWritableW(const std::wstring& dir)
{
    if (dir.empty()) return false;
    if (!CreateDirAll(dir)) return false;
    std::wstring probe = JoinPath(dir, L".mp_write_test.tmp");
    HANDLE h = CreateFileW(probe.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                           FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    CloseHandle(h);
    return true;
}

} // namespace

std::wstring ResolveConfigDir(const std::wstring& dataDir)
{
    wchar_t envCfg[MAX_PATH] = {0};
    if (GetEnvironmentVariableW(L"LOCALIME_CONFIG", envCfg, MAX_PATH) > 0)
    {
        std::wstring c = envCfg;
        CreateDirAll(c);
        return c;
    }

    std::wstring installDir = dataDir.empty() ? std::wstring() : DirName(dataDir);
    std::wstring installCfg = installDir.empty() ? std::wstring() : JoinPath(installDir, L"config");
    if (!installCfg.empty() && DirWritableW(installCfg)) return installCfg;

    wchar_t local[MAX_PATH] = {0};
    std::wstring perUser;
    if (GetEnvironmentVariableW(L"LOCALAPPDATA", local, MAX_PATH) > 0)
        perUser = std::wstring(local) + L"\\MengPin\\config";
    else
        perUser = installCfg.empty() ? JoinPath(DirName(dataDir), L"config") : installCfg;
    CreateDirAll(perUser);

    // 从旧安装目录（<安装目录>\config、%LOCALAPPDATA%\Programs\MengPin\config）迁移个人配置。
    std::wstring legacyOld;
    if (local[0]) legacyOld = std::wstring(local) + L"\\Programs\\MengPin\\config";
    const wchar_t* names[] = {L"settings.tsv", L"user_dict.tsv"};
    for (const wchar_t* name : names)
    {
        std::wstring target = JoinPath(perUser, name);
        if (FileExistsW(target)) continue;
        std::wstring sources[2] = {installCfg, legacyOld};
        for (const std::wstring& src : sources)
        {
            if (src.empty()) continue;
            std::wstring sp = JoinPath(src, name);
            if (FileExistsW(sp))
            {
                CopyFileW(sp.c_str(), target.c_str(), FALSE);
                break;
            }
        }
    }
    return perUser;
}

ImeSettings ImeSettings::Load(const std::wstring& path)
{
    ImeSettings s;
    if (!FileExistsW(path)) return s;
    ForEachLineUtf8(path, [&s](const std::string& raw) {
        std::string line = TrimAscii(raw);
        if (line.empty() || line[0] == '#') return;
        size_t eq = line.find('=');
        if (eq == std::string::npos || eq == 0) return;
        std::string key = TrimAscii(line.substr(0, eq));
        std::transform(key.begin(), key.end(), key.begin(), [](unsigned char c) { return (char)(c >= 'A' && c <= 'Z' ? c - 'A' + 'a' : c); });
        std::string rawVal = TrimAscii(line.substr(eq + 1));
        bool val = rawVal == "1" || rawVal == "true" || rawVal == "on" || rawVal == "yes";
        if (key == "fuzzy") s.fuzzy = val;
        else if (key == "assoc") s.assoc = val;
        else if (key == "segment") s.segment = val;
        else if (key == "correction") s.correction = val;
        else if (key == "syllable") s.syllableSeparator = val;
        else if (key == "punct") s.chinesePunct = val;
        else if (key == "learning") s.learning = val;
        else if (key == "statusbar") s.showStatusBar = val;
        else if (key == "autostart") s.autoStart = val;
        else if (key == "traditional") s.traditional = val;
        else if (key == "startenglish") s.startEnglish = val;
        else if (key == "initials") s.initials = val;
        else if (key == "shifttoggle") s.shiftToggle = val;
        else if (key == "commitraw") s.commitRawOnToggle = val;
        else if (key == "ctrldot") s.ctrlDotPunct = val;
        else if (key == "punctpair") s.punctPair = val;
        else if (key == "followcaret") s.followCaret = val;
        else if (key == "shuangpin") s.shuangpin = NormalizeShuangpinName(rawVal);
        else if (key == "skin")
        {
            int skin = 0;
            if (ParseInt(rawVal, skin)) s.skinId = std::max(0, std::min(5, skin));
        }
        else if (key == "count")
        {
            int n = 0;
            if (ParseInt(rawVal, n)) s.candidateCount = std::max(MinCandidates, std::min(MaxCandidates, n));
        }
    });
    return s;
}

void ImeSettings::ResetToDefaults()
{
    ImeSettings d;
    *this = d;
    autoStart = false;
}

void ImeSettings::Save(const std::wstring& path) const
{
    std::string out;
    out += "# 萌拼输入法设置（1 = 开，0 = 关；count = 候选项数 5~9）\n";
    auto line = [&out](const char* key, bool v) {
        out += key;
        out += '=';
        out += v ? '1' : '0';
        out += '\n';
    };
    line("fuzzy", fuzzy);
    line("assoc", assoc);
    line("segment", segment);
    line("correction", correction);
    line("syllable", syllableSeparator);
    line("punct", chinesePunct);
    line("learning", learning);
    line("statusbar", showStatusBar);
    line("autostart", autoStart);
    line("traditional", traditional);
    line("startenglish", startEnglish);
    line("initials", initials);
    line("shifttoggle", shiftToggle);
    line("commitraw", commitRawOnToggle);
    line("ctrldot", ctrlDotPunct);
    line("punctpair", punctPair);
    line("followcaret", followCaret);
    out += "shuangpin=" + (shuangpin.empty() ? std::string("off") : shuangpin) + "\n";
    out += "skin=" + std::to_string(std::max(0, std::min(5, skinId))) + "\n";
    out += "count=" + std::to_string(std::max(MinCandidates, std::min(MaxCandidates, candidateCount))) + "\n";
    WriteWholeFile(path, out);
}

} // namespace mp
