// 词典条目、候选与词典索引。
#pragma once
#include <string>
#include <vector>
#include <unordered_map>
#include <memory>

namespace mp {

class UserDictionary;

struct DictEntry
{
    std::wstring word;
    std::string pinyin;
    std::string initials;
    long long baseWeight = 1;
    bool isUserAdded = false;
    int userCount = 0;

    DictEntry(std::wstring w, std::string py, std::string ini, long long weight, bool userAdded = false)
        : word(std::move(w)), pinyin(std::move(py)), initials(std::move(ini)), baseWeight(weight), isUserAdded(userAdded) {}

    void boostBaseWeight(long long w) { if (w > baseWeight) baseWeight = w; }
    long long effectiveWeight() const;
};

enum class Source
{
    Exact,
    Prefix,
    Initials,
    Segmented,
    Mixed,
    Fuzzy,
    Assoc,
    SingleChar,
    VMode,
};

const wchar_t* SourceName(Source s);

struct Candidate
{
    std::wstring text;
    std::string pinyin;
    long long weight = 0;
    Source source = Source::Exact;
    DictEntry* entry = nullptr;
};

struct CellEntry
{
    std::wstring word;
    std::string pinyin;
    std::string initials;
    long long weight = 60000;
};

class PinyinDictionary
{
public:
    static constexpr long long UserBoostUnit = 400000;

    static PinyinDictionary Load(const std::wstring& dictPath, UserDictionary* userDict = nullptr,
                                 const std::vector<CellEntry>* cellEntries = nullptr);

    int EntryCount() const { return (int)_byKey.size(); }
    int PairCountTotal() const { return (int)_pairs.size(); }

    int PairCount(const std::wstring& prev, const std::wstring& next) const;
    int AddEntries(const std::vector<CellEntry>& entries);

    void NotifyWeightChanged(DictEntry* e);
    void ResetUserCounts();

    bool TryGetExact(const std::string& pinyin, const std::vector<DictEntry*>*& entries) const;
    bool TryGetBestExact(const std::string& pinyin, DictEntry*& best) const;
    std::vector<DictEntry*> PrefixSearchPinyin(const std::string& prefix, int limit);
    std::vector<DictEntry*> PrefixSearchInitials(const std::string& prefix, int limit);
    bool TryGetWord(const std::wstring& word, DictEntry*& entry) const;
    const std::vector<DictEntry*>* TryGetExactInitials(const std::string& initials) const;
    std::vector<DictEntry*> WordPrefixSearch(const std::wstring& word, int maxFollow, int limit);
    std::vector<DictEntry*> FuzzySearchPinyinExact(const std::string& pinyin, int limit);
    std::vector<DictEntry*> FuzzySearchPinyinPrefix(const std::string& prefix, int limit);
    std::vector<DictEntry*> FuzzySearchInitialsPrefix(const std::string& prefix, int limit);

    static std::string FuzzyNormalize(const std::string& s);
    static std::string NormalizeSyllable(const std::string& s);
    static std::string SyllableFuzzyKey(const std::string& pinyin); // 空表示无法切分

private:
    std::vector<std::unique_ptr<DictEntry>> _arena;
    std::unordered_map<std::wstring, DictEntry*> _byKey;
    std::unordered_map<std::string, std::vector<DictEntry*>> _byPinyin;
    std::unordered_map<std::string, std::vector<DictEntry*>> _byInitials;
    // 按词面排序的索引：每个词保留权重最高的读法
    std::vector<std::pair<std::wstring, DictEntry*>> _wordIndex;
    std::vector<std::string> _pinyinKeys;
    std::vector<std::string> _initialsKeys;

    std::unordered_map<std::string, std::vector<std::string>> _pinyinCanon;
    std::unordered_map<std::string, std::vector<std::string>> _initialsCanon;
    std::vector<std::string> _pinyinCanonKeys;
    std::vector<std::string> _initialsCanonKeys;

    std::unordered_map<std::wstring, int> _pairs;
    std::unordered_map<std::string, std::vector<DictEntry*>> _searchCache;

    void LoadPairs(const std::wstring& dictPath);
    int MergeCells(const std::vector<CellEntry>& entries);
    void ApplyUserRecords(UserDictionary& userDict);
    void BuildIndexes();
    std::vector<DictEntry*> CachedSearch(const std::string& key, const std::vector<DictEntry*>& fresh);
};

} // namespace mp
