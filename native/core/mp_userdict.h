// 用户词库：学习记录、词对搭配与上下文选择。
#pragma once
#include <string>
#include <vector>
#include <unordered_map>

namespace mp {

struct UserRecord
{
    std::wstring word;
    std::string pinyin;
    std::string initials;
    int count = 0;
};

class UserDictionary
{
public:
    explicit UserDictionary(std::wstring path);

    const std::wstring& FilePath() const { return _path; }

    std::vector<UserRecord> Snapshot() const;
    int ChoiceCount() const { return (int)_choices.size(); }

    void Increment(const std::wstring& word, const std::string& pinyin, const std::string& initials);
    void IncrementPair(const std::wstring& prev, const std::wstring& next);
    int PairCount(const std::wstring& prev, const std::wstring& next) const;
    void IncrementChoice(const std::wstring& prev, const std::string& pinyin, const std::wstring& word);
    const std::wstring* Choice(const std::wstring& prev, const std::string& pinyin) const;
    int ChoiceCount(const std::wstring& prev, const std::string& pinyin) const;
    void Clear();
    void Save();
    bool IsDirty() const { return _dirty; }

private:
    struct ChoiceRecord
    {
        std::wstring prev;
        std::string pinyin;
        std::wstring word;
        int count = 0;
    };

    std::wstring _path;
    std::unordered_map<std::wstring, UserRecord> _records;
    std::unordered_map<std::wstring, int> _pairs;
    std::unordered_map<std::wstring, ChoiceRecord> _choices;
    bool _dirty = false;
    int _appended = 0;
    int _ops = 0;

    void Load();
    void AppendLine(const std::string& line);
    void WriteAll();
    void MaybeDecay();
    void EvictSmallestPair();
    void EvictSmallestChoice();
};

} // namespace mp
