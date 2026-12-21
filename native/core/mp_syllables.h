// 拼音音节表、切分与音节分隔。
#pragma once
#include <string>
#include <vector>

namespace mp {

class PinyinSyllables
{
public:
    static bool IsSyllable(const std::string& s);
    static std::vector<std::string> SplitSyllables(const std::string& input); // 空表示无法切分
    static std::vector<std::vector<std::string>> ParseCandidates(const std::string& input, bool allowTail, int maxResults = 12);
    static std::string Separate(const std::string& input);
};

} // namespace mp
