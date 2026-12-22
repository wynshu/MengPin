#include "mp_engine.h"
#include "mp_shuangpin.h"
#include "mp_syllables.h"
#include "mp_string.h"
#include <algorithm>
#include <cmath>
#include <functional>
#include <unordered_map>
#include <unordered_set>
#include <limits>

namespace mp {

namespace {

constexpr double SegmentPenalty = 25.0;
constexpr double JoinBonusScale = 0.55;
constexpr long long JoinMinWeight = 50000;
constexpr double InitialsSegPenalty = 6.0;
constexpr double SentenceSegPenalty = 15.0;
constexpr double SingleInitialPenalty = 4.0;
constexpr double InitialsPathMargin = 10.0;
constexpr int MaxInitialsPaths = 6;
constexpr int SingleInitialTake = 15;
constexpr long long MinCorrectionWeight = 1000;

constexpr int ContextMaxLength = 8;
constexpr long long ContextMinJointWeight = 20000;
constexpr double ContextPromoteMargin = 2.0;

bool IsSingleCharWord(const std::wstring& word)
{
    if (word.size() == 1) return true;
    if (word.size() == 2)
    {
        wchar_t a = word[0], b = word[1];
        return a >= 0xD800 && a <= 0xDBFF && b >= 0xDC00 && b <= 0xDFFF;
    }
    return false;
}

bool IsContextChar(wchar_t ch)
{
    return (ch >= 0x4E00 && ch <= 0x9FFF) || (ch >= 0x3400 && ch <= 0x4DBF);
}

struct CollapseCandidate
{
    std::string text;
    int deleted = 0;
    int runs = 0;
};

std::vector<std::string> CollapseCandidates(const std::string& s)
{
    struct Run { int start; int len; };
    std::vector<Run> runs;
    for (int i = 0; i < (int)s.size();)
    {
        int j = i + 1;
        while (j < (int)s.size() && s[j] == s[i]) j++;
        if (j - i >= 2) runs.push_back({i, j - i});
        i = j;
    }
    std::vector<std::string> out;
    if (runs.empty()) return out;

    auto buildText = [&s, &runs](const std::vector<int>& picks, const std::vector<bool>& active) {
        std::string sb;
        for (int i = 0; i < (int)s.size();)
        {
            int ri = -1;
            for (int r = 0; r < (int)runs.size(); r++)
                if (runs[r].start == i) { ri = r; break; }
            if (ri < 0) { sb.push_back(s[i]); i++; continue; }
            const Run& run = runs[ri];
            int count = active[ri] ? std::min(run.len, picks[ri]) : run.len;
            sb.append((size_t)count, s[i]);
            i += run.len;
        }
        return sb;
    };

    std::vector<std::vector<int>> keepOptions;
    for (const Run& r : runs)
    {
        if (r.len >= 3) keepOptions.push_back({2, 1});
        else keepOptions.push_back({1});
    }
    std::vector<CollapseCandidate> cands;
    std::unordered_set<std::string> seen;
    auto tryAdd = [&](const std::string& t, int deleted, int nruns) {
        if (t == s || t.size() < 3 || deleted < 1 || deleted > 4) return;
        if (seen.insert(t).second) cands.push_back({t, deleted, nruns});
    };

    // 折叠全部重复段
    std::vector<int> picks((size_t)runs.size(), 0);
    std::vector<bool> activeAll((size_t)runs.size(), true);
    std::function<void(int)> rec = [&](int idx) {
        if (idx == (int)runs.size())
        {
            int deleted = 0;
            for (int i = 0; i < (int)runs.size(); i++) deleted += runs[i].len - std::min(runs[i].len, picks[i]);
            tryAdd(buildText(picks, activeAll), deleted, (int)runs.size());
            return;
        }
        for (int k : keepOptions[idx])
        {
            picks[idx] = k;
            rec(idx + 1);
        }
    };
    rec(0);

    // 只折叠其中一段
    if (runs.size() > 1)
    {
        for (int ri = 0; ri < (int)runs.size(); ri++)
        {
            for (int k : keepOptions[ri])
            {
                std::vector<int> one((size_t)runs.size());
                for (int i = 0; i < (int)runs.size(); i++) one[i] = (i == ri) ? k : runs[i].len;
                std::vector<bool> act(runs.size(), false);
                act[ri] = true;
                tryAdd(buildText(one, act), runs[ri].len - std::min(runs[ri].len, k), 1);
            }
        }
    }

    std::stable_sort(cands.begin(), cands.end(), [](const CollapseCandidate& a, const CollapseCandidate& b) {
        if (a.deleted != b.deleted) return a.deleted < b.deleted;
        return a.runs > b.runs;
    });
    out.reserve(cands.size());
    for (const auto& c : cands) out.push_back(c.text);
    return out;
}

std::vector<DictEntry*> TopByWeight(std::vector<DictEntry*> all, int limit)
{
    std::stable_sort(all.begin(), all.end(), [](const DictEntry* a, const DictEntry* b) {
        return a->effectiveWeight() > b->effectiveWeight();
    });
    if ((int)all.size() > limit) all.resize((size_t)limit);
    return all;
}

} // namespace

PinyinEngine::PinyinEngine(PinyinDictionary& dict, UserDictionary& user, const ImeSettings& settings)
    : settings(settings), _dict(dict), _user(user)
{
}

void PinyinEngine::NoteCommitted(const std::wstring& text)
{
    if (text.empty())
    {
        _context.clear();
        _lastCommitted.clear();
        return;
    }
    for (wchar_t ch : text)
    {
        if (!IsContextChar(ch))
        {
            _context.clear();
            _lastCommitted.clear();
            return;
        }
    }
    if (!_lastCommitted.empty()) _user.IncrementPair(_lastCommitted, text);
    _lastCommitted = text;
    std::wstring joined = _context + text;
    _context = joined.size() > (size_t)ContextMaxLength ? joined.substr(joined.size() - ContextMaxLength) : joined;
}

bool PinyinEngine::IsVMode() const
{
    if (_buffer.empty() || _buffer[0] != 'v') return false;
    if (!ShuangpinActive()) return true;
    // 双拼里 v 同时是声母 zh：只有 v 后跟非字母（数字、运算符）才进入 V 模式。
    if (_buffer.size() == 1) return false;
    char c = _buffer[1];
    bool syllableKey = (c >= 'a' && c <= 'z');
    return !syllableKey;
}

std::wstring PinyinEngine::DisplayBuffer() const
{
    auto show = [this](const std::string& s) -> std::wstring {
        return WideFromAscii(settings.syllableSeparator ? PinyinSyllables::Separate(s) : s);
    };
    std::wstring shown = _corrected.empty() ? show(_full) : show(_full) + L" → " + show(_corrected);
    if (_pendingText.empty()) return shown;
    return _pendingText + L" · " + shown;
}

int PinyinEngine::PageSize() const
{
    return std::max(MinPageSize, std::min(MaxPageSize, settings.candidateCount));
}

int PinyinEngine::PageCount() const
{
    int ps = PageSize();
    return _candidates.empty() ? 0 : ((int)_candidates.size() + ps - 1) / ps;
}

int PinyinEngine::Page() const
{
    return _selectedIndex < 0 ? 0 : _selectedIndex / PageSize();
}

int PinyinEngine::PageStart() const
{
    return Page() * PageSize();
}

void PinyinEngine::ClearSyllableFocus()
{
    _syllableFocus = false;
    _focusSyllable = -1;
    _focusPrefix.clear();
    _focusSuffix.clear();
}

std::vector<std::pair<int, int>> PinyinEngine::HeaderSyllables() const
{
    std::vector<std::pair<int, int>> spans;
    if (!_pendingText.empty() || !_corrected.empty() || IsVMode()) return spans;
    std::vector<std::string> parts = PinyinSyllables::SplitSyllables(_full);
    if (parts.size() < 2) return spans;
    std::string shown = settings.syllableSeparator ? PinyinSyllables::Separate(_full) : _full;
    bool quoted = shown.size() != _full.size();
    int pos = 0;
    for (size_t i = 0; i < parts.size(); i++)
    {
        if (i > 0 && quoted) pos++;
        spans.emplace_back(pos, (int)parts[i].size());
        pos += (int)parts[i].size();
    }
    return spans;
}

bool PinyinEngine::FocusSyllable(int index)
{
    if (!_pendingText.empty() || !_corrected.empty() || IsVMode()) return false;
    std::vector<std::string> parts = PinyinSyllables::SplitSyllables(_full);
    if (parts.size() < 2 || index < 0 || index >= (int)parts.size()) return false;

    const std::vector<DictEntry*>* entries = nullptr;
    if (!_dict.TryGetExact(parts[index], entries) || !entries) return false;
    std::vector<Candidate> list;
    for (DictEntry* e : *entries)
        if (IsSingleCharWord(e->word))
            list.push_back(Candidate{e->word, e->pinyin, e->effectiveWeight(), Source::SingleChar, e});
    if (list.empty()) return false;
    std::stable_sort(list.begin(), list.end(), [](const Candidate& a, const Candidate& b) { return a.weight > b.weight; });
    if (list.size() > 60) list.resize(60);

    std::wstring prefix;
    for (int i = 0; i < index; i++)
    {
        const std::vector<DictEntry*>* pre = nullptr;
        DictEntry* best = nullptr;
        if (_dict.TryGetExact(parts[i], pre) && pre && !pre->empty())
        {
            for (DictEntry* e : *pre)
                if (IsSingleCharWord(e->word) && (!best || e->effectiveWeight() > best->effectiveWeight())) best = e;
            if (!best) best = (*pre)[0];
        }
        prefix += best ? best->word : WideFromAscii(parts[i]);
    }
    std::string suffix;
    for (size_t i = (size_t)index + 1; i < parts.size(); i++) suffix += parts[i];

    _syllableFocus = true;
    _focusSyllable = index;
    _focusPrefix = prefix;
    _focusSuffix = suffix;
    _candidates = std::move(list);
    _selectedIndex = 0;
    return true;
}

void PinyinEngine::EndSyllableFocus()
{
    if (!_syllableFocus) return;
    ClearSyllableFocus();
    Refresh();
}

bool PinyinEngine::Append(char ch)
{
    if ((int)_buffer.size() >= MaxBufferLength) return false;
    ClearSyllableFocus();
    _buffer.push_back(ch);
    Refresh();
    return true;
}

void PinyinEngine::Backspace()
{
    if (_buffer.empty()) return;
    ClearSyllableFocus();
    _buffer.pop_back();
    Refresh();
}

void PinyinEngine::Cancel()
{
    ClearSyllableFocus();
    _buffer.clear();
    _full.clear();
    _pendingText.clear();
    _corrected.clear();
    _candidates.clear();
    _selectedIndex = -1;
}

void PinyinEngine::MoveSelection(int delta)
{
    if (_candidates.empty()) return;
    int i = _selectedIndex + delta;
    if (i < 0) i = 0;
    if (i >= (int)_candidates.size()) i = (int)_candidates.size() - 1;
    _selectedIndex = i;
}

void PinyinEngine::MovePage(int delta)
{
    if (_candidates.empty()) return;
    int p = Page() + delta;
    int pc = PageCount();
    if (p < 0) p = 0;
    if (p >= pc) p = pc - 1;
    _selectedIndex = p * PageSize();
}

bool PinyinEngine::Commit(int index, Candidate& out)
{
    if (index < 0 || index >= (int)_candidates.size())
    {
        Cancel();
        return false;
    }
    Candidate c = _candidates[index];
    Learn(c);
    if (_syllableFocus)
    {
        std::wstring pending = _focusPrefix + c.text;
        std::string rest = _focusSuffix;
        ClearSyllableFocus();
        _pendingText += pending;
        _buffer = ShuangpinActive() ? ShuangpinFromFull(rest, settings.shuangpin) : rest;
        if (_buffer.empty())
        {
            std::wstring text = _pendingText;
            Cancel();
            NoteCommitted(text);
            out = Candidate{text, c.pinyin, c.weight, c.source, nullptr};
            return true;
        }
        Refresh();
        return false;
    }
    // 双拼每个音节固定占两个按键；全拼一个音节可能占多个字符。
    size_t minKeys = ShuangpinActive() ? 3 : 2;
    if (c.source == Source::SingleChar && _buffer.size() >= minKeys)
    {
        _pendingText += c.text;
        _buffer = _buffer.substr(ShuangpinActive() ? 2 : 1);
        Refresh();
        return false;
    }
    std::wstring pending = _pendingText;
    Cancel();
    NoteCommitted(pending + c.text);
    if (pending.empty())
    {
        out = c;
        return true;
    }
    out.text = pending + c.text;
    out.pinyin = c.pinyin;
    out.weight = c.weight;
    out.source = c.source;
    out.entry = nullptr;
    return true;
}

bool PinyinEngine::CommitSelected(Candidate& out)
{
    return _selectedIndex >= 0 ? Commit(_selectedIndex, out) : false;
}

std::wstring PinyinEngine::CommitRaw()
{
    std::wstring raw;
    if (_pendingText.empty())
    {
        raw = WideFromAscii(_buffer);
        if (IsVMode() && raw.size() > 1) raw = raw.substr(1);
    }
    else
    {
        raw = _pendingText + WideFromAscii(_buffer);
    }
    Cancel();
    _context.clear();
    _lastCommitted.clear();
    return raw;
}

void PinyinEngine::Learn(const Candidate& c)
{
    if (!c.entry || !settings.learning) return;
    c.entry->userCount++;
    _dict.NotifyWeightChanged(c.entry);
    _user.Increment(c.entry->word, c.entry->pinyin, c.entry->initials);
}

void PinyinEngine::ClearUserLearning()
{
    _dict.ResetUserCounts();
    _user.Clear();
    _context.clear();
    _lastCommitted.clear();
}

bool PinyinEngine::HasObviousRepeatedTypo(const std::string& input) const
{
    int groups = 0, run = 1, maxRun = 1;
    for (size_t i = 1; i < input.size(); i++)
    {
        if (input[i] == input[i - 1])
        {
            run++;
            if (run > maxRun) maxRun = run;
        }
        else
        {
            if (run >= 2) groups++;
            run = 1;
        }
    }
    if (run >= 2) groups++;
    return groups >= 2 || maxRun >= 3;
}

void PinyinEngine::Refresh()
{
    _candidates.clear();
    _corrected.clear();
    if (_buffer.empty())
    {
        _full.clear();
        _selectedIndex = -1;
        return;
    }

    // V 模式直接用原始按键；双拼把按键序列转成全拼后再查询。
    if (IsVMode()) _full = _buffer;
    else if (ShuangpinActive()) _full = ShuangpinToFull(_buffer, settings.shuangpin);
    else _full = _buffer;

    std::vector<Candidate> list = Query(_full);
    bool weak = list.empty() || list[0].weight < MinCorrectionWeight;
    bool obviousTypo = HasObviousRepeatedTypo(_full);
    bool mixedTop = !list.empty() && (list[0].source == Source::Mixed || list[0].source == Source::Segmented);
    bool worthTrying = weak || (obviousTypo && mixedTop);

    if (settings.correction && worthTrying && _full[0] != 'v' && _full.size() >= 3 && _full.size() <= 12)
    {
        bool fixedOk = false;
        if (PinyinSyllables::SplitSyllables(_full).empty())
        {
            for (size_t i = 0; i + 1 < _full.size() && !fixedOk; i++)
            {
                if (_full[i] == _full[i + 1]) continue;
                std::string swapped = _full;
                std::swap(swapped[i], swapped[i + 1]);
                std::vector<Candidate> fixedList = Query(swapped);
                if (!fixedList.empty() && fixedList[0].weight >= MinCorrectionWeight)
                {
                    list = std::move(fixedList);
                    _corrected = swapped;
                    fixedOk = true;
                }
            }
        }
        if (!fixedOk)
        {
            std::vector<Candidate> bestCollapsed;
            std::string bestInput;
            long long bestWeight = MinCorrectionWeight - 1;
            for (const std::string& collapsed : CollapseCandidates(_full))
            {
                std::vector<Candidate> fixedList = Query(collapsed);
                if (!fixedList.empty() && fixedList[0].weight > bestWeight)
                {
                    bestWeight = fixedList[0].weight;
                    bestCollapsed = std::move(fixedList);
                    bestInput = collapsed;
                }
            }
            if (!bestCollapsed.empty())
            {
                list = std::move(bestCollapsed);
                _corrected = bestInput;
            }
        }
    }

    _candidates = std::move(list);
    _selectedIndex = _candidates.empty() ? -1 : 0;
}

std::vector<Candidate> PinyinEngine::Query(const std::string& input)
{
    if (!input.empty() && input[0] == 'v') return QueryVMode(input);
    std::vector<Candidate> results;
    results.reserve(160);
    std::unordered_set<std::wstring> seen;

    auto addEntry = [&results, &seen](DictEntry* e, Source src) {
        if (seen.insert(e->word).second)
            results.push_back(Candidate{e->word, e->pinyin, e->effectiveWeight(), src, e});
    };

    // 1. 全拼精确匹配
    struct HeadItem { DictEntry* e; Source src; };
    std::vector<HeadItem> head;
    const std::vector<DictEntry*>* exact = nullptr;
    if (_dict.TryGetExact(input, exact) && exact)
    {
        for (size_t i = 0; i < exact->size() && i < 100; i++)
        {
            DictEntry* e = (*exact)[i];
            bool singleChar = IsSingleCharWord(e->word);
            if (singleChar && e->baseWeight < 50000) continue;
            head.push_back({e, Source::Exact});
        }
    }
    if (settings.fuzzy && input.size() >= 2)
    {
        for (DictEntry* e : _dict.FuzzySearchPinyinExact(input, 40)) head.push_back({e, Source::Fuzzy});
    }
    std::stable_sort(head.begin(), head.end(), [](const HeadItem& a, const HeadItem& b) {
        double ka = a.src == Source::Exact ? (double)a.e->effectiveWeight() : (double)a.e->effectiveWeight() / 8.0;
        double kb = b.src == Source::Exact ? (double)b.e->effectiveWeight() : (double)b.e->effectiveWeight() / 8.0;
        if (ka != kb) return ka > kb;
        return (a.src == Source::Exact ? 0 : 1) < (b.src == Source::Exact ? 0 : 1);
    });
    for (const HeadItem& h : head) addEntry(h.e, h.src);

    // 2. 全拼前缀补全
    for (DictEntry* e : _dict.PrefixSearchPinyin(input, 80)) addEntry(e, Source::Prefix);

    // 3. 声母简拼
    if (settings.initials && input.size() >= 2)
    {
        for (DictEntry* e : _dict.PrefixSearchInitials(input, 60)) addEntry(e, Source::Initials);
    }

    // 3.5 混拼
    if (settings.initials && results.size() < 80 && input.size() >= 2 && input.size() <= 16 &&
        (input.size() <= 10 || results.empty()))
    {
        for (DictEntry* e : QueryMixed(input)) addEntry(e, Source::Mixed);
    }

    // 3.6 模糊音
    if (settings.fuzzy && input.size() >= 2 && results.size() < 80)
    {
        for (DictEntry* e : _dict.FuzzySearchPinyinPrefix(input, 40)) addEntry(e, Source::Fuzzy);
        if (settings.initials && results.size() < 80)
        {
            for (DictEntry* e : _dict.FuzzySearchInitialsPrefix(input, 30)) addEntry(e, Source::Fuzzy);
        }
    }

    // 4. 分词组合
    if (settings.segment && input.size() >= 2 && results.size() < 200)
    {
        for (const std::wstring& text : SegmentCombine(input, 20))
        {
            if (seen.insert(text).second)
                results.push_back(Candidate{text, std::string(), 0, Source::Segmented, nullptr});
        }
    }

    if (results.size() > 150) results.resize(150);

    // 5. 简拼整句
    if (settings.segment && settings.initials && input.size() >= 4 && input.size() <= 30 && results.size() < 16)
    {
        std::vector<std::wstring> segs = SegmentCombineInitials(input, 40);
        if (!segs.empty())
        {
            bool topIsRare = !results.empty() &&
                             (results[0].source == Source::Initials || results[0].source == Source::Fuzzy) &&
                             results[0].weight < 50000;
            int insertAt = (topIsRare || results.empty()) ? 0 : (int)results.size();
            for (const std::wstring& s : segs)
            {
                if (!seen.insert(s).second) continue;
                results.insert(results.begin() + insertAt, Candidate{s, std::string(), 0, Source::Segmented, nullptr});
                insertAt++;
            }
        }
    }

    // 已学词靠前（单音节时：单字在前、短语排在单字之后）
    if (input.size() >= 2)
    {
        bool singleSyllable = PinyinSyllables::IsSyllable(input);
        std::vector<Candidate> learned;
        for (const Candidate& c : results)
            if (c.entry && c.entry->userCount > 0) learned.push_back(c);
        if (!learned.empty())
        {
            results.erase(std::remove_if(results.begin(), results.end(),
                                         [](const Candidate& c) { return c.entry && c.entry->userCount > 0; }),
                          results.end());
            if (singleSyllable)
            {
                std::vector<Candidate> singleLearned, phraseLearned;
                for (const Candidate& c : learned)
                    (IsSingleCharWord(c.text) ? singleLearned : phraseLearned).push_back(c);
                auto weightDesc = [](const Candidate& a, const Candidate& b) { return a.weight > b.weight; };
                std::stable_sort(singleLearned.begin(), singleLearned.end(), weightDesc);
                std::stable_sort(phraseLearned.begin(), phraseLearned.end(), weightDesc);
                size_t insertAt = 0;
                while (insertAt < results.size() && IsSingleCharWord(results[insertAt].text)) insertAt++;
                results.insert(results.begin() + (ptrdiff_t)insertAt, phraseLearned.begin(), phraseLearned.end());
                results.insert(results.begin(), singleLearned.begin(), singleLearned.end());
            }
            else
            {
                std::stable_sort(learned.begin(), learned.end(),
                                 [](const Candidate& a, const Candidate& b) { return a.weight > b.weight; });
                results.insert(results.begin(), learned.begin(), learned.end());
            }
        }
    }

    ApplyContextRank(results, input);
    AddSingleCharFallback(input, results, seen);
    AddFirstSyllableSingleChars(input, results, seen);
    return results;
}

void PinyinEngine::ApplyContextRank(std::vector<Candidate>& results, const std::string& input)
{
    if (_context.empty() || results.size() < 2) return;
    if (results[0].entry && results[0].entry->userCount > 0) return;
    int scan = (int)std::min<size_t>(results.size(), 48);
    int bestIndex = -1;
    double bestScore = 0;
    for (int i = 0; i < scan; i++)
    {
        if (results[i].source == Source::Prefix && results[i].pinyin.size() > input.size()) continue;
        double score = ContextScore(results[i].text);
        if (score > bestScore)
        {
            bestScore = score;
            bestIndex = i;
        }
    }
    if (bestIndex <= 0) return;
    if (bestScore < ContextScore(results[0].text) + ContextPromoteMargin) return;
    Candidate hit = results[bestIndex];
    results.erase(results.begin() + bestIndex);
    results.insert(results.begin(), hit);
}

double PinyinEngine::ContextScore(const std::wstring& text)
{
    if (text.empty() || text.size() > 4) return 0;
    double best = 0;
    int pair = _user.PairCount(_lastCommitted, text);
    if (pair > 0) best = 14.0 + 2.0 * std::log(1.0 + pair);
    if (!_lastCommitted.empty() && _lastCommitted.size() <= 4)
    {
        std::wstring joint = _lastCommitted + text;
        DictEntry* je = nullptr;
        if (joint.size() <= 8 && _dict.TryGetWord(joint, je) && je->baseWeight >= ContextMinJointWeight)
            best = std::max(best, std::log((double)je->baseWeight));
    }
    return best;
}

void PinyinEngine::AddSingleCharFallback(const std::string& input, std::vector<Candidate>& results,
                                         std::unordered_set<std::wstring>& seen)
{
    if (!settings.initials || input.size() < 2 || input.size() > 6) return;
    for (char c : input)
        if (c < 'a' || c > 'z') return;
    if (_dict.TryGetExactInitials(input) == nullptr) return;

    int insertAt = (int)std::min<size_t>(results.size(), (size_t)(PageSize() * 2));
    int added = 0;
    for (DictEntry* e : _dict.PrefixSearchPinyin(input.substr(0, 1), 500))
    {
        if (!IsSingleCharWord(e->word) || !seen.insert(e->word).second) continue;
        results.insert(results.begin() + insertAt,
                       Candidate{e->word, e->pinyin, e->effectiveWeight(), Source::SingleChar, e});
        insertAt++;
        if (++added >= 36) break;
    }
}

// 全拼多音节时，词组最多保留一页半，后面补首音节单字。
void PinyinEngine::AddFirstSyllableSingleChars(const std::string& input, std::vector<Candidate>& results,
                                               std::unordered_set<std::wstring>& seen)
{
    if (input.size() < 4) return;
    for (char c : input)
        if (c < 'a' || c > 'z') return;
    std::vector<std::string> syllables = PinyinSyllables::SplitSyllables(input);
    if (syllables.size() < 2) return;
    const std::vector<DictEntry*>* entries = nullptr;
    if (!_dict.TryGetExact(syllables[0], entries) || !entries) return;

    int keepPhrases = PageSize() + PageSize() / 2;
    if ((int)results.size() > keepPhrases) results.resize((size_t)keepPhrases);

    int insertAt = (int)results.size();
    int added = 0;
    for (DictEntry* e : *entries)
    {
        if (!IsSingleCharWord(e->word) || !seen.insert(e->word).second) continue;
        results.insert(results.begin() + insertAt,
                       Candidate{e->word, e->pinyin, e->effectiveWeight(), Source::SingleChar, e});
        insertAt++;
        if (++added >= 36) break;
    }
}

std::vector<DictEntry*> PinyinEngine::QueryMixed(const std::string& input)
{
    std::unordered_map<std::wstring, DictEntry*> found;
    int n = (int)input.size();
    int maxK = std::min(6, n);
    std::vector<std::string> pieces((size_t)maxK);

    auto tryPieces = [&](int k) {
        std::string keyChars;
        keyChars.reserve((size_t)k);
        for (int i = 0; i < k; i++) keyChars.push_back(pieces[i][0]);
        const std::vector<DictEntry*>* list = _dict.TryGetExactInitials(keyChars);
        if (!list) return;
        for (DictEntry* e : *list)
        {
            if (!MatchesMixed(e, pieces, k)) continue;
            auto it = found.find(e->word);
            if (it == found.end() || e->effectiveWeight() > it->second->effectiveWeight()) found[e->word] = e;
        }
    };

    std::function<void(int, int, int)> split = [&](int idx, int start, int k) {
        if (idx == k - 1)
        {
            pieces[idx] = input.substr((size_t)start);
            tryPieces(k);
            return;
        }
        int maxEnd = n - (k - 1 - idx);
        for (int end = start + 1; end <= maxEnd; end++)
        {
            pieces[idx] = input.substr((size_t)start, (size_t)(end - start));
            split(idx + 1, end, k);
        }
    };
    for (int k = 2; k <= maxK; k++) split(0, 0, k);

    std::vector<DictEntry*> result;
    result.reserve(found.size());
    for (const auto& kv : found) result.push_back(kv.second);
    std::stable_sort(result.begin(), result.end(), [](const DictEntry* a, const DictEntry* b) {
        return a->effectiveWeight() > b->effectiveWeight();
    });
    if (result.size() > 30) result.resize(30);
    return result;
}

bool PinyinEngine::MatchesMixed(DictEntry* e, const std::vector<std::string>& pieces, int k)
{
    const std::string& py = e->pinyin;
    if ((int)e->initials.size() != k) return false;
    for (int i = 0; i < k; i++)
        if (pieces[i][0] != e->initials[i]) return false;

    int pyLen = (int)py.size();
    std::vector<signed char> memo((size_t)(k + 1) * (pyLen + 1), 0); // 0 未算，1 可行，-1 不可行
    std::function<bool(int, int)> match = [&](int pi, int pos) -> bool {
        if (pi == k) return pos == pyLen;
        signed char& m = memo[(size_t)pi * (pyLen + 1) + pos];
        if (m != 0) return m == 1;
        const std::string& p = pieces[pi];
        bool ok = false;
        if (p.size() == 1)
        {
            if (pi == k - 1)
            {
                ok = pos < pyLen && py[pos] == p[0];
            }
            else if (pos < pyLen && py[pos] == p[0])
            {
                for (int end = pos + 1; end < pyLen && !ok; end++) ok = match(pi + 1, end);
            }
        }
        else
        {
            ok = pos + (int)p.size() <= pyLen && py.compare((size_t)pos, p.size(), p) == 0 &&
                 match(pi + 1, pos + (int)p.size());
        }
        m = ok ? 1 : -1;
        return ok;
    };
    return match(0, 0);
}

std::vector<Candidate> PinyinEngine::Associate(const std::wstring& text, int limit)
{
    std::vector<Candidate> result;
    if (text.empty() || limit <= 0 || text.size() > 8) return result;
    for (DictEntry* e : _dict.WordPrefixSearch(text, 3, limit))
        result.push_back(Candidate{e->word, e->pinyin, e->effectiveWeight(), Source::Assoc, e});
    return result;
}

// ---------------- 整句分词 ----------------

std::vector<std::wstring> PinyinEngine::SegmentCombine(const std::string& input, int maxResults)
{
    for (size_t i = 2; i < input.size(); i++)
        if (input[i] == input[i - 1] && input[i] == input[i - 2]) return {};
    std::vector<std::wstring> pure = SegmentLattice(input, false, maxResults);
    if (!pure.empty() || !settings.initials) return pure;
    if (input.size() < 6) return pure;
    return SegmentLattice(input, true, maxResults);
}

std::vector<std::wstring> PinyinEngine::SegmentLattice(const std::string& input, bool allowInitials, int maxResults)
{
    const int BeamWidth = 10;
    struct Hyp
    {
        std::wstring text;
        double score = 0;
        wchar_t lastChar = 0;
        int segments = 0;
    };
    auto trimBeam = [](std::vector<Hyp>& list, int width) {
        if (list.empty()) return;
        std::stable_sort(list.begin(), list.end(), [](const Hyp& a, const Hyp& b) { return a.score > b.score; });
        std::vector<Hyp> kept;
        kept.reserve((size_t)width);
        for (const Hyp& h : list)
        {
            if ((int)kept.size() >= width) break;
            bool dup = false;
            for (const Hyp& k : kept)
                if (k.text == h.text) { dup = true; break; }
            if (!dup) kept.push_back(h);
        }
        list.swap(kept);
    };

    int n = (int)input.size();
    std::vector<std::vector<Hyp>> beams((size_t)n + 1);
    wchar_t contextLast = _context.empty() ? 0 : _context.back();
    beams[0].push_back(Hyp{L"", 0.0, contextLast, 0});
    std::unordered_map<int, double> joinCache;

    auto join = [&](wchar_t prevLast, wchar_t nextFirst) -> double {
        if (prevLast == 0) return 0;
        int key = ((int)prevLast << 16) | (int)nextFirst;
        auto it = joinCache.find(key);
        if (it != joinCache.end()) return it->second;
        double bonus = 0;
        std::wstring pair;
        pair.push_back(prevLast);
        pair.push_back(nextFirst);
        DictEntry* je = nullptr;
        if (_dict.TryGetWord(pair, je) && je->baseWeight >= JoinMinWeight)
            bonus = JoinBonusScale * std::log((double)je->effectiveWeight());
        joinCache[key] = bonus;
        return bonus;
    };

    for (int i = 0; i < n; i++)
    {
        if (beams[i].empty()) continue;
        int maxLen = std::min(14, n - i);
        for (int len = 1; len <= maxLen; len++)
        {
            int j = i + len;
            std::string sub = input.substr((size_t)i, (size_t)len);
            const std::vector<DictEntry*>* list = nullptr;
            if (_dict.TryGetExact(sub, list) && list && !list->empty())
            {
                int take = std::min(4, (int)list->size());
                size_t beamCount = beams[i].size();
                for (int t = 0; t < take; t++)
                {
                    DictEntry* e = (*list)[t];
                    double w = std::log((double)e->effectiveWeight()) - SegmentPenalty;
                    wchar_t first = e->word[0];
                    wchar_t last = e->word.back();
                    for (size_t b = 0; b < beamCount; b++)
                    {
                        const Hyp& h = beams[i][b];
                        beams[j].push_back(Hyp{h.text + e->word, h.score + w + join(h.lastChar, first), last, h.segments + 1});
                    }
                }
            }
            if (allowInitials && len >= 3 && len <= 6)
            {
                const std::vector<DictEntry*>* ilist = _dict.TryGetExactInitials(sub);
                if (ilist && !ilist->empty())
                {
                    int take = std::min(3, (int)ilist->size());
                    size_t beamCount = beams[i].size();
                    for (int t = 0; t < take; t++)
                    {
                        DictEntry* e = (*ilist)[t];
                        double w = std::log((double)e->effectiveWeight()) - SegmentPenalty - InitialsSegPenalty;
                        wchar_t first = e->word[0];
                        wchar_t last = e->word.back();
                        for (size_t b = 0; b < beamCount; b++)
                        {
                            const Hyp& h = beams[i][b];
                            beams[j].push_back(Hyp{h.text + e->word, h.score + w + join(h.lastChar, first), last, h.segments + 1});
                        }
                    }
                }
            }
        }
        trimBeam(beams[i + 1], BeamWidth);
    }

    std::vector<std::wstring> texts;
    std::vector<Hyp>& finalBeam = beams[n];
    if (finalBeam.empty()) return texts;
    std::stable_sort(finalBeam.begin(), finalBeam.end(), [](const Hyp& a, const Hyp& b) { return a.score > b.score; });
    for (const Hyp& h : finalBeam)
    {
        if (h.segments < 2) continue;
        if (std::find(texts.begin(), texts.end(), h.text) != texts.end()) continue;
        texts.push_back(h.text);
        if ((int)texts.size() >= maxResults) break;
    }
    return texts;
}

std::vector<std::wstring> PinyinEngine::SegmentCombineInitials(const std::string& input, int maxResults)
{
    const double NEG_INF = -std::numeric_limits<double>::infinity();
    std::vector<std::wstring> texts;
    int n = (int)input.size();
    for (int i = 2; i < n; i++)
        if (input[i] == input[i - 1] && input[i] == input[i - 2]) return texts;

    // 先按原规则（至少两段、每段 2 个字母以上）确认整串能拼通
    std::vector<double> multiDp((size_t)n + 1, NEG_INF);
    std::vector<int> multiPrev((size_t)n + 1, -1);
    multiDp[0] = 0;
    for (int i = 0; i < n; i++)
    {
        if (std::isinf(multiDp[i])) continue;
        int maxLen = std::min(6, n - i);
        for (int len = 2; len <= maxLen; len++)
        {
            double seg = InitialsSegmentScore(input.substr((size_t)i, (size_t)len), len);
            if (std::isinf(seg)) continue;
            int j = i + len;
            if (multiDp[i] + seg > multiDp[j])
            {
                multiDp[j] = multiDp[i] + seg;
                multiPrev[j] = i;
            }
        }
    }
    if (std::isinf(multiDp[n])) return texts;
    std::vector<std::pair<int, int>> anchorCuts;
    for (int cur = n; cur > 0;)
    {
        int p = multiPrev[cur];
        if (p < 0) break;
        anchorCuts.emplace_back(p, cur - p);
        cur = p;
    }
    std::reverse(anchorCuts.begin(), anchorCuts.end());
    if (anchorCuts.size() <= 1) return texts;
    double anchorScore = multiDp[n];

    // 整串本身不是合法全拼时，才允许单字母单独成段
    bool allowSingle = PinyinSyllables::SplitSyllables(input).empty();

    std::vector<double> dp((size_t)n + 1, NEG_INF);
    dp[n] = 0;
    for (int i = n - 1; i >= 0; i--)
    {
        int maxLen = std::min(6, n - i);
        for (int len = allowSingle ? 1 : 2; len <= maxLen; len++)
        {
            if (std::isinf(dp[i + len])) continue;
            double seg = InitialsSegmentScore(input.substr((size_t)i, (size_t)len), len);
            if (std::isinf(seg)) continue;
            double sc = seg + dp[i + len];
            if (sc > dp[i]) dp[i] = sc;
        }
    }
    if (std::isinf(dp[0])) return texts;

    // 收集与主路径分差在容差内的多条切分（单字母切段只是补充）
    std::vector<CutPath> paths;
    std::vector<std::pair<int, int>> cuts;
    CollectInitialsPaths(input, 0, 0, dp, anchorScore - InitialsPathMargin, allowSingle, cuts, paths);
    if (paths.empty()) return texts;
    std::stable_sort(paths.begin(), paths.end(), [](const CutPath& a, const CutPath& b) { return a.score > b.score; });

    auto sameCuts = [](const std::vector<std::pair<int, int>>& a, const std::vector<std::pair<int, int>>& b) {
        return a == b;
    };
    int anchorIndex = -1;
    for (int i = 0; i < (int)paths.size(); i++)
        if (sameCuts(paths[i].cuts, anchorCuts)) { anchorIndex = i; break; }
    if (anchorIndex < 0)
    {
        CutPath anchor;
        anchor.score = anchorScore;
        anchor.cuts = anchorCuts;
        paths.insert(paths.begin(), anchor);
    }
    else if (anchorIndex > 0)
    {
        CutPath anchor = paths[anchorIndex];
        paths.erase(paths.begin() + anchorIndex);
        paths.insert(paths.begin(), anchor);
    }

    // 每条路径分别展开，最优路径占大头，其余路径按份额补充
    std::vector<std::vector<std::wstring>> expanded;
    for (const CutPath& p : paths)
    {
        if ((int)expanded.size() >= MaxInitialsPaths) break;
        std::vector<std::wstring> list = ExpandInitialsPath(input, p.cuts, 120);
        if (!list.empty()) expanded.push_back(std::move(list));
    }
    if (expanded.empty()) return texts;

    auto addInitialsResults = [&texts](const std::vector<std::wstring>& items, int limit) {
        int added = 0;
        for (const std::wstring& t : items)
        {
            if (added >= limit) break;
            if (std::find(texts.begin(), texts.end(), t) != texts.end()) continue;
            texts.push_back(t);
            added++;
        }
    };

    int others = (int)expanded.size() - 1;
    int firstQuota = others == 0 ? maxResults : maxResults - std::min(others * 5, maxResults / 2);
    addInitialsResults(expanded[0], firstQuota);
    int perOther = others == 0 ? 0 : std::max(1, (maxResults - (int)texts.size()) / others);
    for (int p = 1; p < (int)expanded.size() && (int)texts.size() < maxResults; p++)
        addInitialsResults(expanded[p], perOther);
    return texts;
}

double PinyinEngine::InitialsSegmentScore(const std::string& seg, int len)
{
    const std::vector<DictEntry*>* list = _dict.TryGetExactInitials(seg);
    if (!list || list->empty()) return -std::numeric_limits<double>::infinity();
    double penalty = SentenceSegPenalty + (len >= 4 ? 5.0 : 0.0);
    if (len == 1) penalty += SingleInitialPenalty;
    return std::log((double)std::max<long long>(1, (*list)[0]->effectiveWeight())) - penalty;
}

void PinyinEngine::CollectInitialsPaths(const std::string& input, int pos, double score, const std::vector<double>& dp,
                                        double threshold, bool allowSingle, std::vector<std::pair<int, int>>& cuts,
                                        std::vector<CutPath>& paths)
{
    if (paths.size() >= 64) return;
    int n = (int)input.size();
    if (pos == n)
    {
        if (cuts.size() >= 2)
        {
            CutPath p;
            p.score = score;
            p.cuts = cuts;
            paths.push_back(std::move(p));
        }
        return;
    }
    if (std::isinf(dp[pos])) return;

    int maxLen = std::min(6, n - pos);
    struct Option { int len; double seg; double total; };
    std::vector<Option> options;
    for (int len = allowSingle ? 1 : 2; len <= maxLen; len++)
    {
        if (std::isinf(dp[pos + len])) continue;
        double seg = InitialsSegmentScore(input.substr((size_t)pos, (size_t)len), len);
        if (std::isinf(seg)) continue;
        double total = seg + dp[pos + len];
        if (score + total < threshold) continue;
        options.push_back({len, seg, total});
    }
    std::stable_sort(options.begin(), options.end(), [](const Option& a, const Option& b) { return a.total > b.total; });
    for (const Option& o : options)
    {
        cuts.emplace_back(pos, o.len);
        CollectInitialsPaths(input, pos + o.len, score + o.seg, dp, threshold, allowSingle, cuts, paths);
        cuts.pop_back();
        if (paths.size() >= 64) return;
    }
}

std::vector<std::wstring> PinyinEngine::ExpandInitialsPath(const std::string& input, const std::vector<std::pair<int, int>>& cuts, int beamLimit)
{
    struct BeamItem
    {
        std::wstring text;
        double score = 0;
        std::wstring firstWord;
    };
    std::vector<std::wstring> result;
    std::vector<BeamItem> beam;
    beam.push_back(BeamItem{L"", 0.0, L""});
    for (const auto& cut : cuts)
    {
        int start = cut.first, len = cut.second;
        const std::vector<DictEntry*>* list = _dict.TryGetExactInitials(input.substr((size_t)start, (size_t)len));
        if (!list || list->empty()) return result;
        int take = std::min(len == 1 ? SingleInitialTake : 10, (int)list->size());
        std::vector<DictEntry*> picked;
        for (size_t k = 0; k < list->size() && (int)picked.size() < take; k++)
        {
            bool dup = false;
            for (DictEntry* p : picked)
                if (p->word == (*list)[k]->word) { dup = true; break; }
            if (!dup) picked.push_back((*list)[k]);
        }
        std::vector<BeamItem> next;
        next.reserve(beam.size() * picked.size());
        for (const BeamItem& h : beam)
        {
            for (DictEntry* e : picked)
            {
                BeamItem item;
                item.text = h.text + e->word;
                item.score = h.score + std::log((double)std::max<long long>(1, e->effectiveWeight()));
                item.firstWord = h.firstWord.empty() ? e->word : h.firstWord;
                next.push_back(std::move(item));
            }
        }
        std::stable_sort(next.begin(), next.end(), [](const BeamItem& a, const BeamItem& b) { return a.score > b.score; });
        if ((int)next.size() > beamLimit) next.resize((size_t)beamLimit);
        beam.swap(next);
    }

    std::vector<std::wstring> groupOrder;
    std::unordered_map<std::wstring, std::vector<std::wstring>> groups;
    for (const BeamItem& h : beam)
    {
        auto it = groups.find(h.firstWord);
        if (it == groups.end())
        {
            groupOrder.push_back(h.firstWord);
            it = groups.emplace(h.firstWord, std::vector<std::wstring>()).first;
        }
        if (!h.text.empty() && std::find(it->second.begin(), it->second.end(), h.text) == it->second.end())
            it->second.push_back(h.text);
    }
    size_t maxGroup = 0;
    for (const auto& fw : groupOrder) maxGroup = std::max(maxGroup, groups[fw].size());
    for (size_t round = 0; round < maxGroup; round++)
    {
        for (const auto& fw : groupOrder)
        {
            const std::vector<std::wstring>& g = groups[fw];
            if (round >= g.size()) continue;
            const std::wstring& t = g[round];
            if (std::find(result.begin(), result.end(), t) == result.end()) result.push_back(t);
        }
    }
    return result;
}

} // namespace mp
