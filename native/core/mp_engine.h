// 拼音输入引擎：候选查询、纠错、整句分词、简拼、联想与用户学习。
#pragma once
#include "mp_dict.h"
#include "mp_userdict.h"
#include "mp_settings.h"
#include <string>
#include <vector>
#include <unordered_set>
#include <utility>

namespace mp {

class PinyinEngine
{
public:
    static constexpr int MinPageSize = 5;
    static constexpr int MaxPageSize = 9;
    static constexpr int MaxBufferLength = 40;

    PinyinEngine(PinyinDictionary& dict, UserDictionary& user, const ImeSettings& settings = ImeSettings());

    ImeSettings settings;

    const std::string& buffer() const { return _buffer; }
    const std::wstring& context() const { return _context; }

    void NoteCommitted(const std::wstring& text);
    std::wstring DisplayBuffer() const;
    const std::string& CorrectedInput() const { return _corrected; }
    bool IsComposing() const { return !_buffer.empty(); }
    bool IsVMode() const;
    bool ShuangpinActive() const { return !settings.shuangpin.empty(); }
    const std::vector<Candidate>& Candidates() const { return _candidates; }
    int SelectedIndex() const { return _selectedIndex; }
    int PageSize() const;
    int PageCount() const;
    int Page() const;
    int PageStart() const;

    // 顶部拼音音节点选：返回 DisplayBuffer 中可点击的音节区间 (start, len)
    std::vector<std::pair<int, int>> HeaderSyllables() const;
    bool HasSyllableFocus() const { return _syllableFocus; }
    int FocusedSyllable() const { return _syllableFocus ? _focusSyllable : -1; }
    bool FocusSyllable(int index);
    void EndSyllableFocus();

    bool Append(char ch);
    void Backspace();
    void Cancel();
    void MoveSelection(int delta);
    void MovePage(int delta);
    bool Commit(int index, Candidate& out); // selected / committed candidate
    bool CommitSelected(Candidate& out);
    std::wstring CommitRaw();
    void Learn(const Candidate& c);
    void ClearUserLearning();

    std::vector<Candidate> Query(const std::string& input);
    std::vector<Candidate> Associate(const std::wstring& text, int limit = 20);

private:
    struct CutPath
    {
        double score = 0;
        std::vector<std::pair<int, int>> cuts;
    };

    PinyinDictionary& _dict;
    UserDictionary& _user;
    std::vector<Candidate> _candidates;
    std::string _buffer;   // 原始按键（双拼时为双拼按键序列）
    std::string _full;     // 实际用于查询的拼音（双拼时由 _buffer 转换而来）
    std::wstring _pendingText;
    std::string _corrected;
    int _selectedIndex = -1;
    std::wstring _context;
    std::wstring _lastCommitted;
    bool _syllableFocus = false;
    int _focusSyllable = -1;
    std::wstring _focusPrefix;
    std::string _focusSuffix;

    void ClearSyllableFocus();

    void Refresh();
    bool HasObviousRepeatedTypo(const std::string& input) const;
    void ApplyContextRank(std::vector<Candidate>& results, const std::string& input);
    double ContextScore(const std::wstring& text);
    void AddSingleCharFallback(const std::string& input, std::vector<Candidate>& results, std::unordered_set<std::wstring>& seen);
    void AddFirstSyllableSingleChars(const std::string& input, std::vector<Candidate>& results, std::unordered_set<std::wstring>& seen);
    std::vector<DictEntry*> QueryMixed(const std::string& input);
    bool MatchesMixed(DictEntry* e, const std::vector<std::string>& pieces, int k);

    std::vector<std::wstring> SegmentCombine(const std::string& input, int maxResults);
    std::vector<std::wstring> SegmentLattice(const std::string& input, bool allowInitials, int maxResults);
    std::vector<std::wstring> SegmentCombineInitials(const std::string& input, int maxResults);
    double InitialsSegmentScore(const std::string& seg, int len);
    void CollectInitialsPaths(const std::string& input, int pos, double score, const std::vector<double>& dp,
                              double threshold, bool allowSingle, std::vector<std::pair<int, int>>& cuts,
                              std::vector<CutPath>& paths);
    std::vector<std::wstring> ExpandInitialsPath(const std::string& input, const std::vector<std::pair<int, int>>& cuts, int beamLimit);
};

// V 模式（v 开头：数字转汉字/大写/金额、日期、简单计算、英文）
std::vector<Candidate> QueryVMode(const std::string& input);

} // namespace mp
