#include "mp_userdict.h"
#include "mp_string.h"
#include <algorithm>

namespace mp {

namespace {
constexpr int MaxPairs = 400;
constexpr int MaxChoices = 240;
constexpr int CompactAfter = 400;
constexpr int DecayEvery = 128;
const wchar_t* const PairMark = L"@pair";
const wchar_t* const ChoiceMark = L"@choice";

std::wstring KeyOf(const std::wstring& word, const std::string& pinyin)
{
    return word + L"\x01" + WideFromAscii(pinyin);
}

std::wstring PairKeyOf(const std::wstring& prev, const std::wstring& next)
{
    return prev + L"\x01" + next;
}

std::wstring ChoiceKeyOf(const std::wstring& prev, const std::string& pinyin)
{
    return prev + L"\x01" + WideFromAscii(pinyin);
}
} // namespace

UserDictionary::UserDictionary(std::wstring path) : _path(std::move(path))
{
    Load();
}

void UserDictionary::Load()
{
    if (!FileExistsW(_path)) return;
    ForEachLineUtf8(_path, [this](const std::string& line) {
        if (line.empty() || line[0] == '#') return;
        std::vector<std::string> parts = SplitChar(line, '\t');
        if (parts.empty()) return;
        std::wstring p0 = Utf8ToWide(parts[0]);
        if (p0 == PairMark)
        {
            if (parts.size() >= 4)
            {
                int pc = 0;
                if (ParseInt(parts[3], pc) && pc > 0)
                    _pairs[PairKeyOf(Utf8ToWide(parts[1]), Utf8ToWide(parts[2]))] = pc;
            }
            return;
        }
        if (p0 == ChoiceMark)
        {
            if (parts.size() >= 5)
            {
                int cc = 0;
                if (ParseInt(parts[4], cc) && cc > 0)
                {
                    std::wstring prev = Utf8ToWide(parts[1]);
                    std::string py = parts[2];
                    ChoiceRecord rec{prev, py, Utf8ToWide(parts[3]), cc};
                    _choices[ChoiceKeyOf(prev, py)] = rec;
                }
            }
            return;
        }
        if (parts.size() < 4) return;
        int count = 0;
        if (!ParseInt(parts[3], count) || count <= 0) return;
        UserRecord rec{Utf8ToWide(parts[0]), parts[1], parts[2], count};
        _records[KeyOf(rec.word, rec.pinyin)] = rec;
    });
}

std::vector<UserRecord> UserDictionary::Snapshot() const
{
    std::vector<UserRecord> out;
    out.reserve(_records.size());
    for (const auto& kv : _records) out.push_back(kv.second);
    return out;
}

void UserDictionary::Increment(const std::wstring& word, const std::string& pinyin, const std::string& initials)
{
    std::wstring key = KeyOf(word, pinyin);
    UserRecord rec;
    auto it = _records.find(key);
    if (it != _records.end())
    {
        rec = it->second;
        rec.count += 1;
    }
    else
    {
        rec = UserRecord{word, pinyin, initials, 1};
    }
    _records[key] = rec;
    _dirty = true;
    std::string line = WideToUtf8(rec.word) + "\t" + rec.pinyin + "\t" + rec.initials + "\t" + std::to_string(rec.count);
    AppendLine(line);
}

void UserDictionary::EvictSmallestPair()
{
    auto it = _pairs.end();
    int minCount = 0;
    std::wstring victim;
    bool hasVictim = false;
    for (auto cur = _pairs.begin(); cur != _pairs.end(); ++cur)
    {
        if (!hasVictim || cur->second < minCount || (cur->second == minCount && cur->first < victim))
        {
            minCount = cur->second;
            victim = cur->first;
            hasVictim = true;
        }
    }
    if (hasVictim) _pairs.erase(victim);
}

void UserDictionary::IncrementPair(const std::wstring& prev, const std::wstring& next)
{
    if (prev.empty() || next.empty() || prev.size() > 8 || next.size() > 8) return;
    std::wstring key = PairKeyOf(prev, next);
    auto it = _pairs.find(key);
    if (it != _pairs.end())
    {
        it->second += 1;
    }
    else
    {
        if ((int)_pairs.size() >= MaxPairs) EvictSmallestPair();
        _pairs[key] = 1;
    }
    _dirty = true;
    AppendLine("@pair\t" + WideToUtf8(prev) + "\t" + WideToUtf8(next) + "\t" + std::to_string(_pairs[key]));
    MaybeDecay();
}

int UserDictionary::PairCount(const std::wstring& prev, const std::wstring& next) const
{
    if (prev.empty() || next.empty()) return 0;
    auto it = _pairs.find(PairKeyOf(prev, next));
    return it == _pairs.end() ? 0 : it->second;
}

void UserDictionary::EvictSmallestChoice()
{
    bool hasVictim = false;
    int minCount = 0;
    std::wstring victim;
    for (const auto& kv : _choices)
    {
        if (!hasVictim || kv.second.count < minCount || (kv.second.count == minCount && kv.first < victim))
        {
            minCount = kv.second.count;
            victim = kv.first;
            hasVictim = true;
        }
    }
    if (hasVictim) _choices.erase(victim);
}

void UserDictionary::IncrementChoice(const std::wstring& prev, const std::string& pinyin, const std::wstring& word)
{
    if (prev.empty() || pinyin.empty() || word.empty()) return;
    if (prev.size() > 8 || pinyin.size() > 40 || word.size() > 8) return;
    std::wstring key = ChoiceKeyOf(prev, pinyin);
    int count = 1;
    auto it = _choices.find(key);
    if (it != _choices.end() && it->second.word == word)
    {
        count = it->second.count + 1;
    }
    else if ((int)_choices.size() >= MaxChoices && it == _choices.end())
    {
        EvictSmallestChoice();
    }
    _choices[key] = ChoiceRecord{prev, pinyin, word, count};
    _dirty = true;
    AppendLine("@choice\t" + WideToUtf8(prev) + "\t" + pinyin + "\t" + WideToUtf8(word) + "\t" + std::to_string(count));
    MaybeDecay();
}

const std::wstring* UserDictionary::Choice(const std::wstring& prev, const std::string& pinyin) const
{
    if (prev.empty() || pinyin.empty()) return nullptr;
    auto it = _choices.find(ChoiceKeyOf(prev, pinyin));
    return it == _choices.end() ? nullptr : &it->second.word;
}

int UserDictionary::ChoiceCount(const std::wstring& prev, const std::string& pinyin) const
{
    if (prev.empty() || pinyin.empty()) return 0;
    auto it = _choices.find(ChoiceKeyOf(prev, pinyin));
    return it == _choices.end() ? 0 : it->second.count;
}

void UserDictionary::Clear()
{
    _records.clear();
    _pairs.clear();
    _choices.clear();
    _dirty = true;
    WriteAll();
}

void UserDictionary::MaybeDecay()
{
    if (++_ops < DecayEvery) return;
    _ops = 0;
    for (auto it = _pairs.begin(); it != _pairs.end();)
    {
        int next = (int)(it->second * 9 / 10);
        if (next <= 0) it = _pairs.erase(it);
        else { it->second = next; ++it; }
    }
    for (auto it = _choices.begin(); it != _choices.end();)
    {
        int next = (int)(it->second.count * 9 / 10);
        if (next <= 0) it = _choices.erase(it);
        else { it->second.count = next; ++it; }
    }
    WriteAll();
}

void UserDictionary::AppendLine(const std::string& line)
{
    if (_appended >= CompactAfter)
    {
        WriteAll();
        return;
    }
    std::wstring dir = DirName(_path);
    if (!dir.empty()) CreateDirAll(dir);
    AppendWholeFile(_path, line + "\n");
    _appended++;
}

void UserDictionary::Save()
{
    if (_dirty) WriteAll();
}

void UserDictionary::WriteAll()
{
    std::wstring dir = DirName(_path);
    if (!dir.empty()) CreateDirAll(dir);

    std::string out;
    std::vector<const UserRecord*> recs;
    recs.reserve(_records.size());
    for (const auto& kv : _records) recs.push_back(&kv.second);
    std::stable_sort(recs.begin(), recs.end(), [](const UserRecord* a, const UserRecord* b) {
        if (a->count != b->count) return a->count > b->count;
        return a->word < b->word;
    });
    for (const UserRecord* r : recs)
    {
        out += WideToUtf8(r->word);
        out += '\t';
        out += r->pinyin;
        out += '\t';
        out += r->initials;
        out += '\t';
        out += std::to_string(r->count);
        out += '\n';
    }

    std::vector<std::pair<std::wstring, int>> pairs(_pairs.begin(), _pairs.end());
    std::stable_sort(pairs.begin(), pairs.end(), [](const auto& a, const auto& b) { return a.second > b.second; });
    for (const auto& kv : pairs)
    {
        size_t sep = kv.first.find(L'\x01');
        out += "@pair\t";
        out += WideToUtf8(kv.first.substr(0, sep));
        out += '\t';
        out += WideToUtf8(kv.first.substr(sep + 1));
        out += '\t';
        out += std::to_string(kv.second);
        out += '\n';
    }

    std::vector<const ChoiceRecord*> choices;
    choices.reserve(_choices.size());
    for (const auto& kv : _choices) choices.push_back(&kv.second);
    std::stable_sort(choices.begin(), choices.end(), [](const ChoiceRecord* a, const ChoiceRecord* b) {
        return a->count > b->count;
    });
    for (const ChoiceRecord* c : choices)
    {
        out += "@choice\t";
        out += WideToUtf8(c->prev);
        out += '\t';
        out += c->pinyin;
        out += '\t';
        out += WideToUtf8(c->word);
        out += '\t';
        out += std::to_string(c->count);
        out += '\n';
    }

    WriteWholeFile(_path, out);
    _appended = 0;
    _dirty = false;
}

} // namespace mp
