#include "mp_settings.h"
#include "mp_string.h"
#include <algorithm>

namespace mp {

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
    out += "skin=" + std::to_string(std::max(0, std::min(5, skinId))) + "\n";
    out += "count=" + std::to_string(std::max(MinCandidates, std::min(MaxCandidates, candidateCount))) + "\n";
    WriteWholeFile(path, out);
}

} // namespace mp
