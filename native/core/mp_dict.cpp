#include "mp_dict.h"
#include "mp_userdict.h"
#include "mp_syllables.h"
#include "mp_string.h"
#include <algorithm>
#include <unordered_set>
#include <climits>
#include <cmath>

namespace mp {

long long DictEntry::effectiveWeight() const
{
    if (userCount <= 0) return baseWeight;
    long long boostUnit = std::max<long long>(PinyinDictionary::UserBoostUnit, baseWeight);
    long long w = baseWeight + (long long)userCount * boostUnit;
    return w < 1 ? 1 : w;
}

const wchar_t* SourceName(Source s)
{
    switch (s)
    {
    case Source::Exact: return L"Exact";
    case Source::Prefix: return L"Prefix";
    case Source::Initials: return L"Initials";
    case Source::Segmented: return L"Segmented";
    case Source::Mixed: return L"Mixed";
    case Source::Fuzzy: return L"Fuzzy";
    case Source::Assoc: return L"Assoc";
    case Source::SingleChar: return L"SingleChar";
    case Source::VMode: return L"VMode";
    }
    return L"?";
}

namespace {

std::wstring MakeKey(const std::wstring& word, const std::string& pinyin)
{
    return word + L'\x01' + WideFromAscii(pinyin);
}

bool WeightGreater(const DictEntry* a, const DictEntry* b)
{
    return a->effectiveWeight() > b->effectiveWeight();
}

void SortByWeight(std::vector<DictEntry*>& list)
{
    std::stable_sort(list.begin(), list.end(), WeightGreater);
}

const long long ClampWeightMax = 50000000LL;

void AddTo(std::unordered_map<std::string, std::vector<DictEntry*>>& map, const std::string& key, DictEntry* e)
{
    map[key].push_back(e);
}

void AddCanon(std::unordered_map<std::string, std::vector<std::string>>& map, const std::string& canon, const std::string& originalKey)
{
    map[canon].push_back(originalKey);
}

std::string JoinNormalized(const std::vector<std::string>& parts)
{
    std::string sb;
    sb.reserve(parts.size() * 4);
    for (size_t i = 0; i < parts.size(); i++)
    {
        if (i > 0) sb.push_back('\'');
        sb += PinyinDictionary::NormalizeSyllable(parts[i]);
    }
    return sb;
}

std::vector<std::string> BuildQueryKeys(const std::string& input, bool allowTail)
{
    std::vector<std::string> keys;
    keys.push_back(PinyinDictionary::FuzzyNormalize(input));
    if (input.size() >= 2)
    {
        for (const auto& parts : PinyinSyllables::ParseCandidates(input, allowTail))
        {
            std::string k = JoinNormalized(parts);
            if (!k.empty() && std::find(keys.begin(), keys.end(), k) == keys.end()) keys.push_back(k);
        }
    }
    return keys;
}

int LowerBound(const std::vector<std::string>& keys, const std::string& value)
{
    int lo = 0, hi = (int)keys.size();
    while (lo < hi)
    {
        int mid = (lo + hi) >> 1;
        if (keys[mid] < value) lo = mid + 1;
        else hi = mid;
    }
    return lo;
}

std::vector<DictEntry*> PrefixSearch(const std::vector<std::string>& keys,
                                     const std::unordered_map<std::string, std::vector<DictEntry*>>& map,
                                     const std::string& prefix, int limit)
{
    std::vector<DictEntry*> all;
    if (prefix.empty() || limit <= 0) return all;
    int lo = LowerBound(keys, prefix);
    for (int i = lo; i < (int)keys.size(); i++)
    {
        if (keys[i].compare(0, prefix.size(), prefix) != 0) break;
        auto it = map.find(keys[i]);
        if (it == map.end()) continue;
        for (DictEntry* e : it->second) all.push_back(e);
    }
    SortByWeight(all);
    if ((int)all.size() > limit) all.resize((size_t)limit);
    return all;
}

std::vector<DictEntry*> FuzzyPrefixSearch(const std::vector<std::string>& canonKeys,
                                          const std::unordered_map<std::string, std::vector<std::string>>& canonMap,
                                          const std::unordered_map<std::string, std::vector<DictEntry*>>& lists,
                                          const std::vector<std::string>& canonPrefixes, int limit)
{
    std::vector<DictEntry*> all;
    std::unordered_set<DictEntry*> seen;
    for (const std::string& canonPrefix : canonPrefixes)
    {
        if (canonPrefix.empty()) continue;
        int lo = LowerBound(canonKeys, canonPrefix);
        for (int i = lo; i < (int)canonKeys.size(); i++)
        {
            if (canonKeys[i].compare(0, canonPrefix.size(), canonPrefix) != 0) break;
            auto cit = canonMap.find(canonKeys[i]);
            if (cit == canonMap.end()) continue;
            for (const std::string& k : cit->second)
            {
                auto lit = lists.find(k);
                if (lit == lists.end()) continue;
                for (DictEntry* e : lit->second)
                {
                    if (seen.insert(e).second) all.push_back(e);
                }
            }
        }
    }
    SortByWeight(all);
    if ((int)all.size() > limit) all.resize((size_t)limit);
    return all;
}

} // namespace

std::string PinyinDictionary::FuzzyNormalize(const std::string& s)
{
    if (s.empty()) return s;
    std::string r = s;
    r = ReplaceAll(r, "zh", "z");
    r = ReplaceAll(r, "ch", "c");
    r = ReplaceAll(r, "sh", "s");
    r = ReplaceAll(r, "h", "f");
    r = ReplaceAll(r, "ang", "an");
    r = ReplaceAll(r, "eng", "en");
    r = ReplaceAll(r, "ing", "in");
    r = ReplaceAll(r, "n", "l");
    return r;
}

std::string PinyinDictionary::NormalizeSyllable(const std::string& s)
{
    if (s.empty()) return s;
    std::string ini, fin;
    if (StartsWith(s, "zh")) { ini = "z"; fin = s.substr(2); }
    else if (StartsWith(s, "ch")) { ini = "c"; fin = s.substr(2); }
    else if (StartsWith(s, "sh")) { ini = "s"; fin = s.substr(2); }
    else if (std::string("bpmfdtnlgkhjqxrzcsyw").find(s[0]) != std::string::npos) { ini = s.substr(0, 1); fin = s.substr(1); }
    else { ini = ""; fin = s; }

    if (ini == "n" || ini == "r")
    {
        ini = "l";
    }
    else if (ini == "h")
    {
        ini = "f";
        if (StartsWith(fin, "ua")) fin = fin.substr(1);
        else if (StartsWith(fin, "ui")) fin = "ei";
        else if (StartsWith(fin, "un")) fin = "en";
        else if (fin == "ong") fin = "eng";
    }
    fin = ReplaceAll(fin, "ang", "an");
    fin = ReplaceAll(fin, "eng", "en");
    fin = ReplaceAll(fin, "ing", "in");
    return ini + fin;
}

std::string PinyinDictionary::SyllableFuzzyKey(const std::string& pinyin)
{
    std::vector<std::string> parts = PinyinSyllables::SplitSyllables(pinyin);
    if (parts.empty()) return std::string();
    return JoinNormalized(parts);
}

PinyinDictionary PinyinDictionary::Load(const std::wstring& dictPath, UserDictionary* userDict,
                                        const std::vector<CellEntry>* cellEntries)
{
    PinyinDictionary dict;
    ForEachLineUtf8(dictPath, [&dict](const std::string& line) {
        if (line.empty() || line[0] == '#') return;
        std::vector<std::string> parts = SplitChar(line, '\t');
        if (parts.size() < 4) return;
        if (parts[0].empty() || parts[1].empty() || parts[2].empty()) return;
        long long weight = 0;
        if (!ParseLongLong(parts[3], weight)) return;
        if (weight < 1) weight = 1;
        std::wstring word = Utf8ToWide(parts[0]);
        if (word.empty()) return;
        std::wstring key = MakeKey(word, parts[1]);
        if (dict._byKey.find(key) != dict._byKey.end()) return;
        auto e = std::make_unique<DictEntry>(word, parts[1], parts[2], weight);
        DictEntry* raw = e.get();
        dict._arena.push_back(std::move(e));
        dict._byKey[key] = raw;
    });

    if (cellEntries) dict.MergeCells(*cellEntries);
    if (userDict) dict.ApplyUserRecords(*userDict);
    dict.LoadPairs(dictPath);
    dict.BuildIndexes();
    return dict;
}

void PinyinDictionary::LoadPairs(const std::wstring& dictPath)
{
    std::wstring dir = DirName(dictPath);
    if (dir.empty()) return;
    std::wstring path = JoinPath(dir, L"word_pairs.tsv");
    if (!FileExistsW(path)) return;
    ForEachLineUtf8(path, [this](const std::string& line) {
        if (line.empty() || line[0] == '#') return;
        std::vector<std::string> parts = SplitChar(line, '\t');
        if (parts.size() < 3) return;
        std::string prev = TrimAscii(parts[0]);
        std::string next = TrimAscii(parts[1]);
        if (prev.empty() || prev.size() > 8 || next.empty() || next.size() > 8) return;
        int count = 0;
        if (!ParseInt(TrimAscii(parts[2]), count) || count <= 0) return;
        _pairs[Utf8ToWide(prev) + L'\x01' + Utf8ToWide(next)] = count;
    });
}

int PinyinDictionary::PairCount(const std::wstring& prev, const std::wstring& next) const
{
    if (prev.empty() || next.empty()) return 0;
    auto it = _pairs.find(prev + L'\x01' + next);
    return it == _pairs.end() ? 0 : it->second;
}

int PinyinDictionary::MergeCells(const std::vector<CellEntry>& entries)
{
    int added = 0;
    for (const CellEntry& c : entries)
    {
        if (c.word.empty() || c.pinyin.empty() || c.initials.empty()) continue;
        std::wstring key = MakeKey(c.word, c.pinyin);
        long long w = std::max<long long>(1, std::min<long long>(c.weight, ClampWeightMax));
        auto it = _byKey.find(key);
        if (it != _byKey.end())
        {
            it->second->boostBaseWeight(w);
            continue;
        }
        auto e = std::make_unique<DictEntry>(c.word, c.pinyin, c.initials, w);
        DictEntry* raw = e.get();
        _arena.push_back(std::move(e));
        _byKey[key] = raw;
        added++;
    }
    return added;
}

void PinyinDictionary::ApplyUserRecords(UserDictionary& userDict)
{
    for (const UserRecord& rec : userDict.Snapshot())
    {
        if (rec.word.empty() || rec.pinyin.empty()) continue;
        std::wstring key = MakeKey(rec.word, rec.pinyin);
        auto it = _byKey.find(key);
        if (it != _byKey.end())
        {
            if (rec.count > it->second->userCount) it->second->userCount = rec.count;
        }
        else
        {
            std::string initials = !rec.initials.empty() ? rec.initials : rec.pinyin.substr(0, 1);
            auto e = std::make_unique<DictEntry>(rec.word, rec.pinyin, initials, 1000, true);
            e->userCount = rec.count;
            DictEntry* raw = e.get();
            _arena.push_back(std::move(e));
            _byKey[key] = raw;
        }
    }
}

int PinyinDictionary::AddEntries(const std::vector<CellEntry>& entries)
{
    int added = MergeCells(entries);
    if (added > 0)
    {
        _searchCache.clear();
        BuildIndexes();
    }
    return added;
}

void PinyinDictionary::BuildIndexes()
{
    _byPinyin.clear();
    _byInitials.clear();
    _pinyinCanon.clear();
    _initialsCanon.clear();
    _searchCache.clear();

    std::unordered_map<std::wstring, DictEntry*> bestByWord;
    bestByWord.reserve(_arena.size());
    for (const auto& up : _arena)
    {
        DictEntry* e = up.get();
        AddTo(_byPinyin, e->pinyin, e);
        AddTo(_byInitials, e->initials, e);
        auto it = bestByWord.find(e->word);
        if (it == bestByWord.end() || e->effectiveWeight() > it->second->effectiveWeight())
            bestByWord[e->word] = e;
    }
    for (auto& kv : _byPinyin) SortByWeight(kv.second);
    for (auto& kv : _byInitials) SortByWeight(kv.second);

    _wordIndex.clear();
    _wordIndex.reserve(bestByWord.size());
    for (const auto& kv : bestByWord) _wordIndex.emplace_back(kv.first, kv.second);
    std::sort(_wordIndex.begin(), _wordIndex.end(), [](const auto& a, const auto& b) { return a.first < b.first; });

    _pinyinKeys.clear();
    _pinyinKeys.reserve(_byPinyin.size());
    for (const auto& kv : _byPinyin) _pinyinKeys.push_back(kv.first);
    std::sort(_pinyinKeys.begin(), _pinyinKeys.end());

    _initialsKeys.clear();
    _initialsKeys.reserve(_byInitials.size());
    for (const auto& kv : _byInitials) _initialsKeys.push_back(kv.first);
    std::sort(_initialsKeys.begin(), _initialsKeys.end());

    for (const auto& kv : _byPinyin)
    {
        const std::string& k = kv.first;
        std::string raw = FuzzyNormalize(k);
        AddCanon(_pinyinCanon, raw, k);
        std::string syl = SyllableFuzzyKey(k);
        if (!syl.empty() && syl != raw) AddCanon(_pinyinCanon, syl, k);
    }
    for (const auto& kv : _byInitials)
        AddCanon(_initialsCanon, FuzzyNormalize(kv.first), kv.first);

    _pinyinCanonKeys.clear();
    _pinyinCanonKeys.reserve(_pinyinCanon.size());
    for (const auto& kv : _pinyinCanon) _pinyinCanonKeys.push_back(kv.first);
    std::sort(_pinyinCanonKeys.begin(), _pinyinCanonKeys.end());

    _initialsCanonKeys.clear();
    _initialsCanonKeys.reserve(_initialsCanon.size());
    for (const auto& kv : _initialsCanon) _initialsCanonKeys.push_back(kv.first);
    std::sort(_initialsCanonKeys.begin(), _initialsCanonKeys.end());
}

void PinyinDictionary::NotifyWeightChanged(DictEntry* e)
{
    _searchCache.clear();
    auto pit = _byPinyin.find(e->pinyin);
    if (pit != _byPinyin.end()) SortByWeight(pit->second);
    auto iit = _byInitials.find(e->initials);
    if (iit != _byInitials.end()) SortByWeight(iit->second);
}

void PinyinDictionary::ResetUserCounts()
{
    _searchCache.clear();
    for (const auto& up : _arena) up->userCount = 0;
    for (auto& kv : _byPinyin) SortByWeight(kv.second);
    for (auto& kv : _byInitials) SortByWeight(kv.second);
}

bool PinyinDictionary::TryGetExact(const std::string& pinyin, const std::vector<DictEntry*>*& entries) const
{
    auto it = _byPinyin.find(pinyin);
    if (it == _byPinyin.end()) { entries = nullptr; return false; }
    entries = &it->second;
    return true;
}

bool PinyinDictionary::TryGetBestExact(const std::string& pinyin, DictEntry*& best) const
{
    auto it = _byPinyin.find(pinyin);
    if (it != _byPinyin.end() && !it->second.empty())
    {
        best = it->second[0];
        return true;
    }
    best = nullptr;
    return false;
}

const std::vector<DictEntry*>* PinyinDictionary::TryGetExactInitials(const std::string& initials) const
{
    auto it = _byInitials.find(initials);
    return it == _byInitials.end() ? nullptr : &it->second;
}

std::vector<DictEntry*> PinyinDictionary::PrefixSearchPinyin(const std::string& prefix, int limit)
{
    std::string key = "p|" + prefix + "|" + std::to_string(limit);
    auto it = _searchCache.find(key);
    if (it != _searchCache.end()) return it->second;
    auto fresh = PrefixSearch(_pinyinKeys, _byPinyin, prefix, limit);
    if (_searchCache.size() >= 4096) _searchCache.clear();
    _searchCache[key] = fresh;
    return fresh;
}

std::vector<DictEntry*> PinyinDictionary::PrefixSearchInitials(const std::string& prefix, int limit)
{
    std::string key = "i|" + prefix + "|" + std::to_string(limit);
    auto it = _searchCache.find(key);
    if (it != _searchCache.end()) return it->second;
    auto fresh = PrefixSearch(_initialsKeys, _byInitials, prefix, limit);
    if (_searchCache.size() >= 4096) _searchCache.clear();
    _searchCache[key] = fresh;
    return fresh;
}

bool PinyinDictionary::TryGetWord(const std::wstring& word, DictEntry*& entry) const
{
    if (word.empty()) { entry = nullptr; return false; }
    auto it = std::lower_bound(_wordIndex.begin(), _wordIndex.end(), word,
                               [](const std::pair<std::wstring, DictEntry*>& p, const std::wstring& w) { return p.first < w; });
    if (it != _wordIndex.end() && it->first == word)
    {
        entry = it->second;
        return true;
    }
    entry = nullptr;
    return false;
}

std::vector<DictEntry*> PinyinDictionary::WordPrefixSearch(const std::wstring& word, int maxFollow, int limit)
{
    std::vector<DictEntry*> result;
    if (word.empty() || limit <= 0 || maxFollow <= 0) return result;
    auto it = std::lower_bound(_wordIndex.begin(), _wordIndex.end(), word,
                               [](const std::pair<std::wstring, DictEntry*>& p, const std::wstring& w) { return p.first < w; });
    std::vector<DictEntry*> heap;
    for (; it != _wordIndex.end(); ++it)
    {
        const std::wstring& w = it->first;
        if (w.compare(0, word.size(), word) != 0) break;
        int extra = (int)w.size() - (int)word.size();
        if (extra <= 0 || extra > maxFollow) continue;
        heap.push_back(it->second);
    }
    std::stable_sort(heap.begin(), heap.end(), WeightGreater);
    if ((int)heap.size() > limit) heap.resize((size_t)limit);
    return heap;
}

std::vector<DictEntry*> PinyinDictionary::FuzzySearchPinyinExact(const std::string& pinyin, int limit)
{
    std::vector<DictEntry*> result;
    if (pinyin.empty() || limit <= 0) return result;
    std::string key = "fe|" + pinyin + "|" + std::to_string(limit);
    auto cit = _searchCache.find(key);
    if (cit != _searchCache.end()) return cit->second;

    std::unordered_set<DictEntry*> seen;
    for (const std::string& canon : BuildQueryKeys(pinyin, false))
    {
        auto kit = _pinyinCanon.find(canon);
        if (kit == _pinyinCanon.end()) continue;
        for (const std::string& k : kit->second)
        {
            auto lit = _byPinyin.find(k);
            if (lit == _byPinyin.end()) continue;
            for (DictEntry* e : lit->second)
                if (seen.insert(e).second) result.push_back(e);
        }
    }
    std::stable_sort(result.begin(), result.end(), WeightGreater);
    if ((int)result.size() > limit) result.resize((size_t)limit);
    if (_searchCache.size() >= 4096) _searchCache.clear();
    _searchCache[key] = result;
    return result;
}

std::vector<DictEntry*> PinyinDictionary::FuzzySearchPinyinPrefix(const std::string& prefix, int limit)
{
    std::vector<DictEntry*> result;
    if (prefix.empty() || limit <= 0) return result;
    std::string key = "fp|" + prefix + "|" + std::to_string(limit);
    auto cit = _searchCache.find(key);
    if (cit != _searchCache.end()) return cit->second;
    result = FuzzyPrefixSearch(_pinyinCanonKeys, _pinyinCanon, _byPinyin, BuildQueryKeys(prefix, true), limit);
    if (_searchCache.size() >= 4096) _searchCache.clear();
    _searchCache[key] = result;
    return result;
}

std::vector<DictEntry*> PinyinDictionary::FuzzySearchInitialsPrefix(const std::string& prefix, int limit)
{
    std::vector<DictEntry*> result;
    if (prefix.empty() || limit <= 0) return result;
    std::string key = "fi|" + prefix + "|" + std::to_string(limit);
    auto cit = _searchCache.find(key);
    if (cit != _searchCache.end()) return cit->second;
    std::vector<std::string> prefixes{FuzzyNormalize(prefix)};
    result = FuzzyPrefixSearch(_initialsCanonKeys, _initialsCanon, _byInitials, prefixes, limit);
    if (_searchCache.size() >= 4096) _searchCache.clear();
    _searchCache[key] = result;
    return result;
}

} // namespace mp
