namespace LocalIME.Core;

public sealed class PinyinEngine
{
    public const int MinPageSize = 5;
    public const int MaxPageSize = 9;
    public const int MaxBufferLength = 40;
    private const double SegmentPenalty = 25.0; // 每多分一段的罚分
    private const double JoinBonusScale = 0.55; // 相邻两词成词时的加分系数
    private const long JoinMinWeight = 50_000; // 成词加分的最低词频
    private const double InitialsSegPenalty = 6.0; // 声母当词用的额外罚分
    private const double SentenceSegPenalty = 15.0; // 简拼整句每段的罚分
    private const double SingleInitialPenalty = 4.0; // 简拼整句里单字母切段的额外罚分
    private const double InitialsPathMargin = 10.0; // 简拼整句保留次优切分的分差
    private const int MaxInitialsPaths = 6; // 简拼整句最多展开的切分路径数
    private const int SingleInitialTake = 15; // 单字母切段展开时取的字数
    private const long MinCorrectionWeight = 1000; // 纠错结果的最低首选权重

    private const int ContextMaxLength = 8; // 上文最多保留的已上屏字数
    private const long ContextMinJointWeight = 20_000; // 上文与候选拼成词的最低词频
    private const double ContextPromoteMargin = 2.0; // 首选也能接上文时，候选需要超出的对数优势
    private const long MinEditCorrectionWeight = 50_000; // 漏字/多字纠错的最低首选权重
    private const int RecentWordLimit = 8; // 最近上屏词短期置顶的条数

    private readonly PinyinDictionary _dict;
    private readonly UserDictionary _user;
    private readonly List<Candidate> _candidates = new();
    private readonly List<string> _recentWords = new();
    private readonly Dictionary<string, List<Candidate>> _queryCache = new(StringComparer.Ordinal);
    private string _buffer = "";
    private string _pendingText = "";
    private string? _corrected;
    private int _selectedIndex = -1;
    private string _context = "";
    private string _lastCommitted = "";
    private bool _syllableFocus;
    private int _focusSyllable = -1;
    private string _focusPrefix = "";
    private string _focusSuffix = "";

    public ImeSettings Settings { get; }

    public PinyinEngine(PinyinDictionary dict, UserDictionary user, ImeSettings? settings = null)
    {
        _dict = dict;
        _user = user;
        Settings = settings ?? new ImeSettings();
    }

    public string Buffer => _buffer;
    public string Context => _context;

    // 记录刚上屏的文本，作为下一次选词的上文；英文、标点等非汉字会清空上文
    public void NoteCommitted(string text)
    {
        _queryCache.Clear();
        if (string.IsNullOrEmpty(text)) { _context = ""; _lastCommitted = ""; return; }
        for (int i = 0; i < text.Length; i++)
        {
            if (!IsContextChar(text[i])) { _context = ""; _lastCommitted = ""; return; }
        }
        if (_lastCommitted.Length > 0) _user.IncrementPair(_lastCommitted, text);
        _lastCommitted = text;
        if (text.Length <= 4)
        {
            _recentWords.Remove(text);
            _recentWords.Insert(0, text);
            if (_recentWords.Count > RecentWordLimit) _recentWords.RemoveAt(_recentWords.Count - 1);
        }
        string joined = _context + text;
        _context = joined.Length > ContextMaxLength ? joined[^ContextMaxLength..] : joined;
    }

    private static bool IsContextChar(char ch)
        => (ch >= 0x4E00 && ch <= 0x9FFF) || (ch >= 0x3400 && ch <= 0x4DBF);

    public string DisplayBuffer
    {
        get
        {
            string Show(string s) => Settings.SyllableSeparator ? PinyinSyllables.Separate(s) : s;
            string shown = _corrected == null ? Show(_buffer) : $"{Show(_buffer)} → {Show(_corrected)}";
            return _pendingText.Length == 0 ? shown : $"{_pendingText} · {shown}";
        }
    }
    public string? CorrectedInput => _corrected;
    public bool IsComposing => _buffer.Length > 0;
    public bool IsVMode => _buffer.Length > 0 && _buffer[0] == 'v';
    public IReadOnlyList<Candidate> Candidates => _candidates;
    public int SelectedIndex => _selectedIndex;
    public int PageSize => Math.Clamp(Settings.CandidateCount, MinPageSize, MaxPageSize);
    public int PageCount => _candidates.Count == 0 ? 0 : (_candidates.Count + PageSize - 1) / PageSize;
    public int Page => _selectedIndex < 0 ? 0 : _selectedIndex / PageSize;
    public int PageStart => Page * PageSize;

    public bool Append(char ch)
    {
        if (_buffer.Length >= MaxBufferLength) return false;
        ClearSyllableFocus();
        _buffer += ch;
        Refresh();
        return true;
    }

    public void Backspace()
    {
        if (_buffer.Length == 0) return;
        ClearSyllableFocus();
        _buffer = _buffer[..^1];
        Refresh();
    }

    public void Cancel()
    {
        ClearSyllableFocus();
        _buffer = "";
        _pendingText = "";
        _corrected = null;
        _candidates.Clear();
        _selectedIndex = -1;
    }

    private void ClearSyllableFocus()
    {
        _syllableFocus = false;
        _focusSyllable = -1;
        _focusPrefix = "";
        _focusSuffix = "";
    }

    public bool HasSyllableFocus => _syllableFocus;
    public int FocusedSyllable => _syllableFocus ? _focusSyllable : -1;

    // 候选窗顶部拼音里各音节在 DisplayBuffer 中的字符区间
    public List<(int Start, int Length)> HeaderSyllables()
    {
        var spans = new List<(int, int)>();
        if (_pendingText.Length > 0 || _corrected != null || IsVMode) return spans;
        var parts = PinyinSyllables.SplitSyllables(_buffer);
        if (parts == null || parts.Count < 2) return spans;
        string shown = Settings.SyllableSeparator ? PinyinSyllables.Separate(_buffer) : _buffer;
        bool quoted = shown.Length != _buffer.Length;
        int pos = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0 && quoted) pos++;
            spans.Add((pos, parts[i].Length));
            pos += parts[i].Length;
        }
        return spans;
    }

    // 点击某个音节：候选改为该音节的单字，其余音节在其后继续组合
    public bool FocusSyllable(int index)
    {
        if (_pendingText.Length > 0 || _corrected != null || IsVMode) return false;
        var parts = PinyinSyllables.SplitSyllables(_buffer);
        if (parts == null || parts.Count < 2 || index < 0 || index >= parts.Count) return false;

        var list = SingleCharCandidates(parts[index]);
        if (list.Count == 0) return false;

        var prefix = new System.Text.StringBuilder();
        for (int i = 0; i < index; i++)
        {
            string text = DefaultSyllableText(parts[i]);
            prefix.Append(text);
        }
        _syllableFocus = true;
        _focusSyllable = index;
        _focusPrefix = prefix.ToString();
        _focusSuffix = string.Concat(parts.Skip(index + 1));
        _candidates.Clear();
        _candidates.AddRange(list);
        _selectedIndex = 0;
        return true;
    }

    public void EndSyllableFocus()
    {
        if (!_syllableFocus) return;
        ClearSyllableFocus();
        Refresh();
    }

    private List<Candidate> SingleCharCandidates(string syllable)
    {
        var list = new List<Candidate>();
        if (!_dict.TryGetExact(syllable, out var entries) || entries == null) return list;
        foreach (var e in entries)
        {
            if (!IsSingleCharWord(e.Word)) continue;
            list.Add(new Candidate { Text = e.Word, Pinyin = e.Pinyin, Weight = e.EffectiveWeight, Source = CandidateSource.SingleChar, Entry = e });
        }
        list.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        if (list.Count > 60) list.RemoveRange(60, list.Count - 60);
        return list;
    }

    private string DefaultSyllableText(string syllable)
    {
        if (_dict.TryGetExact(syllable, out var entries) && entries != null && entries.Count > 0)
        {
            DictEntry? best = null;
            foreach (var e in entries)
                if (IsSingleCharWord(e.Word) && (best == null || e.EffectiveWeight > best.EffectiveWeight)) best = e;
            return (best ?? entries[0]).Word;
        }
        return syllable;
    }

    public void MoveSelection(int delta)
    {
        if (_candidates.Count == 0) return;
        int i = _selectedIndex + delta;
        if (i < 0) i = 0;
        if (i >= _candidates.Count) i = _candidates.Count - 1;
        _selectedIndex = i;
    }

    public void MovePage(int delta)
    {
        if (_candidates.Count == 0) return;
        int p = Page + delta;
        int pc = PageCount;
        if (p < 0) p = 0;
        if (p >= pc) p = pc - 1;
        _selectedIndex = p * PageSize;
    }

    public Candidate? Commit(int index)
    {
        if (index < 0 || index >= _candidates.Count)
        {
            Cancel();
            return null;
        }
        var c = _candidates[index];
        if (_syllableFocus)
        {
            Learn(c);
            string focusPending = _focusPrefix + c.Text;
            string rest = _focusSuffix;
            ClearSyllableFocus();
            _pendingText += focusPending;
            _buffer = rest;
            if (_buffer.Length == 0)
            {
                string text = _pendingText;
                Cancel();
                NoteCommitted(text);
                _queryCache.Clear();
                return new Candidate { Text = text, Pinyin = c.Pinyin, Weight = c.Weight, Source = c.Source };
            }
            Refresh();
            return null;
        }
        bool partialSingle = c.Source == CandidateSource.SingleChar && _buffer.Length > 1;
        if (partialSingle)
        {
            Learn(c);
            _pendingText += c.Text;
            _buffer = _buffer[1..];
            Refresh();
            return null;
        }

        string input = _corrected ?? _buffer;
        string pending = _pendingText;
        bool hasContext = _lastCommitted.Length > 0;
        bool singleChar = IsSingleCharWord(c.Text);
        if (c.Entry != null && Settings.Learning && hasContext)
        {
            // 单字在上下文里的选择只记成“上文 → 选字”，不把全局词频永久改掉
            _user.IncrementChoice(_lastCommitted, input, c.Text);
            if (!singleChar) Learn(c);
        }
        else
        {
            Learn(c);
        }
        Cancel();
        NoteCommitted(pending + c.Text);
        _queryCache.Clear();
        if (pending.Length == 0) return c;
        return new Candidate { Text = pending + c.Text, Pinyin = c.Pinyin, Weight = c.Weight, Source = c.Source };
    }

    public Candidate? CommitSelected() => _selectedIndex >= 0 ? Commit(_selectedIndex) : null;

    public string CommitRaw()
    {
        var raw = _pendingText.Length == 0 ? _buffer : _pendingText + _buffer;
        if (_pendingText.Length == 0 && IsVMode) raw = raw[1..];
        Cancel();
        _context = "";
        _lastCommitted = "";
        _queryCache.Clear();
        return raw;
    }

    public void Learn(Candidate c)
    {
        if (c.Entry == null || !Settings.Learning) return;
        c.Entry.UserCount++;
        _dict.NotifyWeightChanged(c.Entry);
        _user.Increment(c.Entry.Word, c.Entry.Pinyin, c.Entry.Initials);
        _queryCache.Clear();
    }

    public void ClearUserLearning()
    {
        _dict.ResetUserCounts();
        _user.Clear();
        _context = "";
        _lastCommitted = "";
        _recentWords.Clear();
        _queryCache.Clear();
    }

    private void Refresh()
    {
        _candidates.Clear();
        _corrected = null;
        if (_buffer.Length == 0)
        {
            _selectedIndex = -1;
            return;
        }
        var list = Query(_buffer);
        bool weak = list.Count == 0 || list[0].Weight < MinCorrectionWeight;
        bool obviousTypo = HasObviousRepeatedTypo(_buffer);
        bool mixedTop = list.Count > 0 && (list[0].Source == CandidateSource.Mixed || list[0].Source == CandidateSource.Segmented);
        bool worthTrying = weak || (obviousTypo && mixedTop);
        if (Settings.Correction && worthTrying && !_buffer.StartsWith('v') && _buffer.Length >= 3 && _buffer.Length <= 12)
        {
            List<Candidate>? bestList = null;
            string? bestInput = null;
            long bestWeight = 0;
            void Consider(string cand, long minWeight)
            {
                if (cand == _buffer) return;
                var fixedList = Query(cand);
                if (fixedList.Count == 0) return;
                long w = fixedList[0].Weight;
                if (w < minWeight || w <= bestWeight) return;
                bestWeight = w;
                bestList = fixedList;
                bestInput = cand;
            }

            bool invalidSplit = PinyinSyllables.SplitSyllables(_buffer) == null;
            // 1) 相邻字母对调（原输入本身能切成合法音节时不做）
            if (invalidSplit)
            {
                for (int i = 0; i + 1 < _buffer.Length; i++)
                {
                    if (_buffer[i] == _buffer[i + 1]) continue;
                    var arr = _buffer.ToCharArray();
                    (arr[i], arr[i + 1]) = (arr[i + 1], arr[i]);
                    Consider(new string(arr), MinCorrectionWeight);
                }
            }
            // 2) 连续重复字母折叠
            foreach (string collapsed in CollapseCandidates(_buffer)) Consider(collapsed, MinCorrectionWeight);
            // 3) 漏打/多打一个字母
            if (invalidSplit) ConsiderEditCorrections(_buffer, (cand, minWeight) => Consider(cand, minWeight));
            if (bestInput != null && bestList != null)
            {
                list = bestList;
                _corrected = bestInput;
            }
        }
        _candidates.AddRange(list);
        _selectedIndex = _candidates.Count > 0 ? 0 : -1;
    }

    // 漏打或多打一个字母的容错：只尝试能切成合法音节的候选，按词库首选权重择优
    private void ConsiderEditCorrections(string input, Action<string, long> consider)
    {
        const string InsertLetters = "aeiounghr";
        if (input.Length < 3 || input.Length > 12) return;
        if (PinyinSyllables.SplitSyllables(input) != null) return;

        // 多打了一个字母：删掉某个字符
        for (int i = 0; i < input.Length; i++)
        {
            string cand = input.Remove(i, 1);
            if (cand.Length < 2 || PinyinSyllables.SplitSyllables(cand) == null) continue;
            consider(cand, MinEditCorrectionWeight);
        }
        // 少打了一个字母：补入常见的韵母/鼻音/声母字母，以及重复字母处写错一个字母
        for (int i = 0; i <= input.Length; i++)
        {
            foreach (char ch in InsertLetters)
            {
                if (i > 0 && input[i - 1] == ch) continue;
                string cand = input.Insert(i, ch.ToString());
                if (PinyinSyllables.SplitSyllables(cand) == null) continue;
                consider(cand, MinEditCorrectionWeight);
            }
        }
        for (int i = 0; i < input.Length; i++)
        {
            bool repeated = (i > 0 && input[i] == input[i - 1]) || (i + 1 < input.Length && input[i] == input[i + 1]);
            if (!repeated) continue;
            foreach (char ch in "abcdefghijklmnopqrstuvwxyz")
            {
                if (ch == input[i]) continue;
                string cand = input[..i] + ch + input[(i + 1)..];
                if (PinyinSyllables.SplitSyllables(cand) == null) continue;
                consider(cand, MinEditCorrectionWeight);
            }
        }
    }

    private static bool HasObviousRepeatedTypo(string input)
    {
        int groups = 0, run = 1, maxRun = 1;
        for (int i = 1; i < input.Length; i++)
        {
            if (input[i] == input[i - 1]) { run++; maxRun = Math.Max(maxRun, run); }
            else { if (run >= 2) groups++; run = 1; }
        }
        if (run >= 2) groups++;
        return groups >= 2 || maxRun >= 3;
    }

    private static IEnumerable<string> CollapseCandidates(string s)
    {
        var runs = new List<(int Start, int Len)>();
        for (int i = 0; i < s.Length;)
        {
            int j = i + 1;
            while (j < s.Length && s[j] == s[i]) j++;
            if (j - i >= 2) runs.Add((i, j - i));
            i = j;
        }
        if (runs.Count == 0) yield break;

        string Apply(List<(int Start, int Len, int Keep)> picks, bool[] active)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length;)
            {
                int ri = runs.FindIndex(r => r.Start == i);
                if (ri < 0) { sb.Append(s[i]); i++; continue; }
                var r = runs[ri];
                if (active[ri]) sb.Append(s[i], Math.Min(r.Len, picks[ri].Keep));
                else sb.Append(s[i], r.Len);
                i += r.Len;
            }
            return sb.ToString();
        }

        // 每段可保留的字符数
        var keepOptions = runs.Select(r => r.Len >= 3 ? new[] { 2, 1 } : new[] { 1 }).ToArray();
        var cands = new List<(string Text, int Deleted, int Runs)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void TryAdd(string t, int deleted, int nruns)
        {
            if (t == s || t.Length < 3 || deleted < 1 || deleted > 4) return;
            if (seen.Add(t)) cands.Add((t, deleted, nruns));
        }

        // 折叠全部重复段
        var picks = new List<(int Start, int Len, int Keep)>();
        var activeAll = Enumerable.Repeat(true, runs.Count).ToArray();
        void Rec(int idx)
        {
            if (idx == runs.Count)
            {
                int deleted = 0;
                for (int i = 0; i < runs.Count; i++) deleted += runs[i].Len - Math.Min(runs[i].Len, picks[i].Keep);
                TryAdd(Apply(picks, activeAll), deleted, runs.Count);
                return;
            }
            foreach (int k in keepOptions[idx])
            {
                picks.Add((runs[idx].Start, runs[idx].Len, k));
                Rec(idx + 1);
                picks.RemoveAt(picks.Count - 1);
            }
        }
        Rec(0);

        // 只折叠其中一段
        if (runs.Count > 1)
        {
            for (int ri = 0; ri < runs.Count; ri++)
            {
                foreach (int k in keepOptions[ri])
                {
                    var one = new List<(int Start, int Len, int Keep)>();
                    for (int i = 0; i < runs.Count; i++)
                        one.Add((runs[i].Start, runs[i].Len, i == ri ? k : runs[i].Len));
                    var act = new bool[runs.Count];
                    act[ri] = true;
                    TryAdd(Apply(one, act), runs[ri].Len - Math.Min(runs[ri].Len, k), 1);
                }
            }
        }

        // 改动少的优先
        cands.Sort((a, b) => a.Deleted != b.Deleted ? a.Deleted.CompareTo(b.Deleted) : b.Runs.CompareTo(a.Runs));
        foreach (var c in cands) yield return c.Text;
    }

    public List<Candidate> Query(string input)
    {
        if (input.StartsWith('v')) return VMode.Query(input);
        string cacheKey = input + "|" + string.Join(',', Settings.Fuzzy, Settings.Initials, Settings.Segment);
        if (_queryCache.TryGetValue(cacheKey, out var cached)) return new List<Candidate>(cached);
        var results = BuildQuery(input);
        if (_queryCache.Count >= 512) _queryCache.Clear();
        _queryCache[cacheKey] = new List<Candidate>(results);
        return results;
    }

    private List<Candidate> BuildQuery(string input)
    {
        var results = new List<Candidate>(160);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void AddEntry(DictEntry e, CandidateSource src)
        {
            if (seen.Add(e.Word))
            {
                results.Add(new Candidate
                {
                    Text = e.Word,
                    Pinyin = e.Pinyin,
                    Weight = e.EffectiveWeight,
                    Source = src,
                    Entry = e,
                });
            }
        }

        // 1. 全拼精确匹配
        var head = new List<(DictEntry Entry, CandidateSource Src)>();
        if (_dict.TryGetExact(input, out var exact))
        {
            for (int i = 0; i < exact.Count && i < 100; i++)
            {
                var e = exact[i];
                bool singleChar = e.Word.Length == 1 || (e.Word.Length == 2 && char.IsSurrogatePair(e.Word[0], e.Word[1]));
                if (singleChar && e.BaseWeight < 50_000) continue;
                head.Add((e, CandidateSource.Exact));
            }
        }
        if (Settings.Fuzzy && input.Length >= 2)
        {
            foreach (var e in _dict.FuzzySearchPinyinExact(input, 40)) head.Add((e, CandidateSource.Fuzzy));
        }
        foreach (var (e, src) in head
                     .OrderByDescending(x => x.Src == CandidateSource.Exact
                         ? (double)x.Entry.EffectiveWeight
                         : x.Entry.EffectiveWeight / 8.0)
                     .ThenBy(x => x.Src == CandidateSource.Exact ? 0 : 1))
            AddEntry(e, src);

        // 2. 全拼前缀补全
        foreach (var e in _dict.PrefixSearchPinyin(input, 80)) AddEntry(e, CandidateSource.Prefix);

        // 3. 声母简拼
        if (Settings.Initials && input.Length >= 2)
        {
            foreach (var e in _dict.PrefixSearchInitials(input, 60)) AddEntry(e, CandidateSource.Initials);
        }

        // 3.5 混拼
        if (Settings.Initials && results.Count < 80 && input.Length >= 2 && input.Length <= 16 && (input.Length <= 10 || results.Count == 0))
        {
            foreach (var e in QueryMixed(input)) AddEntry(e, CandidateSource.Mixed);
        }

        // 3.6 模糊音（已有强精确候选时跳过最耗时的模糊前缀扫描）
        if (Settings.Fuzzy && input.Length >= 2 && results.Count < 80 && (results.Count == 0 || results[0].Weight < 50_000))
        {
            foreach (var e in _dict.FuzzySearchPinyinPrefix(input, 40)) AddEntry(e, CandidateSource.Fuzzy);
            if (Settings.Initials && results.Count < 80)
            {
                foreach (var e in _dict.FuzzySearchInitialsPrefix(input, 30)) AddEntry(e, CandidateSource.Fuzzy);
            }
        }

        // 4. 分词组合
        if (Settings.Segment && input.Length >= 2 && results.Count < 200)
        {
            foreach (var text in SegmentCombine(input, 20))
            {
                if (seen.Add(text))
                {
                    results.Add(new Candidate { Text = text, Source = CandidateSource.Segmented });
                }
            }
        }

        if (results.Count > 150) results.RemoveRange(150, results.Count - 150);

        // 5. 简拼整句
        if (Settings.Segment && Settings.Initials && input.Length >= 4 && input.Length <= 30 && results.Count < 16)
        {
            var segs = SegmentCombineInitials(input, 40);
            if (segs.Count > 0)
            {
                bool topIsRare = results.Count > 0
                    && (results[0].Source == CandidateSource.Initials || results[0].Source == CandidateSource.Fuzzy)
                    && results[0].Weight < 50_000;
                int insertAt = topIsRare || results.Count == 0 ? 0 : results.Count;
                for (int k = 0; k < segs.Count; k++)
                {
                    if (!seen.Add(segs[k])) continue;
                    results.Insert(insertAt++, new Candidate { Text = segs[k], Source = CandidateSource.Segmented });
                }
            }
        }

        if (input.Length >= 2)
        {
            bool singleSyllable = PinyinSyllables.IsSyllable(input);
            List<Candidate>? learned = null;
            for (int i = 0; i < results.Count; i++)
            {
                var e = results[i].Entry;
                if (e != null && e.UserCount > 0)
                {
                    learned ??= new List<Candidate>();
                    learned.Add(results[i]);
                }
            }
            if (learned != null)
            {
                results.RemoveAll(c => c.Entry != null && c.Entry.UserCount > 0);
                if (singleSyllable)
                {
                    var singleLearned = learned.Where(c => IsSingleCharWord(c.Text)).OrderByDescending(c => c.Weight).ToList();
                    var phraseLearned = learned.Where(c => !IsSingleCharWord(c.Text)).OrderByDescending(c => c.Weight).ToList();
                    int insertAt = 0;
                    while (insertAt < results.Count && IsSingleCharWord(results[insertAt].Text)) insertAt++;
                    results.InsertRange(insertAt, phraseLearned);
                    results.InsertRange(0, singleLearned);
                }
                else
                {
                    learned.Sort((a, b) => b.Weight.CompareTo(a.Weight));
                    results.InsertRange(0, learned);
                }
            }
        }
        ApplyRecentRank(results, input);
        ApplyContextRank(results, input);
        AddSingleCharFallback(input, results, seen);
        AddFirstSyllableSingleChars(input, results, seen);
        return results;
    }

    // 最近上屏过的同音词短期优先，方便连续输入同一个词
    private void ApplyRecentRank(List<Candidate> results, string input)
    {
        if (_recentWords.Count == 0 || results.Count < 2) return;
        int scan = Math.Min(results.Count, 60);
        for (int r = 0; r < _recentWords.Count; r++)
        {
            string word = _recentWords[r];
            int idx = -1;
            for (int i = 0; i < scan; i++)
            {
                var c = results[i];
                if (c.Text == word && c.Entry != null && c.Entry.Pinyin == input) { idx = i; break; }
            }
            if (idx == 0) return;
            if (idx > 0)
            {
                var hit = results[idx];
                results.RemoveAt(idx);
                results.Insert(0, hit);
                return;
            }
        }
    }

    // 结合实际上文重排：能与上文拼成词典里常见词的候选提到首位
    private void ApplyContextRank(List<Candidate> results, string input)
    {
        if (_context.Length == 0 || results.Count < 2) return;
        // 同一上文 + 同一拼音下用户选过某个词，优先尊重上一次的选择
        string? learnedChoice = _user.Choice(_lastCommitted, input);
        if (learnedChoice != null)
        {
            int ci = -1;
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i].Text == learnedChoice) { ci = i; break; }
            }
            if (ci == 0) return;
            if (ci > 0)
            {
                var chosen = results[ci];
                results.RemoveAt(ci);
                results.Insert(0, chosen);
                return;
            }
        }
        if (results[0].Entry is { UserCount: > 0 }) return;
        int scan = Math.Min(results.Count, 48);
        int bestIndex = -1;
        double bestScore = 0;
        for (int i = 0; i < scan; i++)
        {
            // 前缀补全出来的长词不参与上文重排，避免“重 + yao”被“要的”抢走
            if (results[i].Source == CandidateSource.Prefix && results[i].Pinyin.Length > input.Length) continue;
            double score = ContextScore(results[i].Text);
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }
        if (bestIndex <= 0) return;
        // 首选本身也能接上文时保留原位，除非候选的优势足够大
        if (bestScore < ContextScore(results[0].Text) + ContextPromoteMargin) return;
        var hit = results[bestIndex];
        results.RemoveAt(bestIndex);
        results.Insert(0, hit);
    }

    private double ContextScore(string text)
    {
        if (text.Length == 0 || text.Length > 4) return 0;
        double best = 0;
        int pair = _user.PairCount(_lastCommitted, text);
        if (pair > 0) best = 14.0 + 2.0 * Math.Log(1 + pair);
        else
        {
            int dictPair = _dict.PairCount(_lastCommitted, text);
            if (dictPair > 0) best = 10.0 + Math.Min(2.0, 0.4 * Math.Log(1 + dictPair));
        }
        if (_lastCommitted.Length > 0 && _lastCommitted.Length <= 4)
        {
            string joint = _lastCommitted + text;
            if (joint.Length <= 8 && _dict.TryGetWord(joint, out var e) && e.BaseWeight >= ContextMinJointWeight)
                best = Math.Max(best, Math.Log(e.BaseWeight));
        }
        return best;
    }

    private static bool IsSingleCharWord(string word)
        => word.Length == 1 || (word.Length == 2 && char.IsSurrogatePair(word[0], word[1]));

    private void AddSingleCharFallback(string input, List<Candidate> results, HashSet<string> seen)
    {
        if (!Settings.Initials || input.Length < 2 || input.Length > 6 || !input.All(c => c is >= 'a' and <= 'z')) return;
        if (_dict.TryGetExactInitials(input) == null) return;

        int insertAt = Math.Min(results.Count, PageSize * 2);
        int added = 0;
        foreach (var e in _dict.PrefixSearchPinyin(input[..1], 500))
        {
            bool single = e.Word.Length == 1 || (e.Word.Length == 2 && char.IsSurrogatePair(e.Word[0], e.Word[1]));
            if (!single || !seen.Add(e.Word)) continue;
            results.Insert(insertAt++, new Candidate
            {
                Text = e.Word,
                Pinyin = e.Pinyin,
                Weight = e.EffectiveWeight,
                Source = CandidateSource.SingleChar,
                Entry = e,
            });
            if (++added >= 36) break;
        }
    }

    // 全拼多音节时，词组最多保留一页半，后面补首音节单字。
    private void AddFirstSyllableSingleChars(string input, List<Candidate> results, HashSet<string> seen)
    {
        if (input.Length < 4 || !input.All(c => c is >= 'a' and <= 'z')) return;
        var syllables = PinyinSyllables.SplitSyllables(input);
        if (syllables == null || syllables.Count < 2) return;
        if (!_dict.TryGetExact(syllables[0], out var entries)) return;

        int keepPhrases = PageSize + PageSize / 2;
        if (results.Count > keepPhrases) results.RemoveRange(keepPhrases, results.Count - keepPhrases);

        int insertAt = results.Count;
        int added = 0;
        foreach (var e in entries)
        {
            if (!IsSingleCharWord(e.Word) || !seen.Add(e.Word)) continue;
            results.Insert(insertAt++, new Candidate
            {
                Text = e.Word,
                Pinyin = e.Pinyin,
                Weight = e.EffectiveWeight,
                Source = CandidateSource.SingleChar,
                Entry = e,
            });
            if (++added >= 36) break;
        }
    }
    private List<DictEntry> QueryMixed(string input)
    {
        var found = new Dictionary<string, DictEntry>(StringComparer.Ordinal);
        int n = input.Length;
        int maxK = Math.Min(6, n);
        var pieces = new string[maxK];

        void TryPieces(int k)
        {
            var keyChars = new char[k];
            for (int i = 0; i < k; i++) keyChars[i] = pieces[i][0];
            var list = _dict.TryGetExactInitials(new string(keyChars));
            if (list == null) return;
            foreach (var e in list)
            {
                if (!MatchesMixed(e, pieces, k)) continue;
                if (!found.TryGetValue(e.Word, out var prev) || e.EffectiveWeight > prev.EffectiveWeight) found[e.Word] = e;
            }
        }

        void Split(int idx, int start, int k)
        {
            if (idx == k - 1)
            {
                pieces[idx] = input[start..];
                TryPieces(k);
                return;
            }
            int maxEnd = n - (k - 1 - idx);
            for (int end = start + 1; end <= maxEnd; end++)
            {
                pieces[idx] = input[start..end];
                Split(idx + 1, end, k);
            }
        }

        for (int k = 2; k <= maxK; k++) Split(0, 0, k);

        var result = new List<DictEntry>(found.Values);
        result.Sort((a, b) => b.EffectiveWeight.CompareTo(a.EffectiveWeight));
        if (result.Count > 30) result.RemoveRange(30, result.Count - 30);
        return result;
    }

    private static bool MatchesMixed(DictEntry e, string[] pieces, int k)
    {
        string py = e.Pinyin;
        if (e.Initials.Length != k) return false;
        for (int i = 0; i < k; i++)
            if (pieces[i][0] != e.Initials[i]) return false;

        var memo = new sbyte[k + 1, py.Length + 1]; // 0 未算，1 可行，-1 不可行
        bool Match(int pi, int pos)
        {
            if (pi == k) return pos == py.Length;
            sbyte m = memo[pi, pos];
            if (m != 0) return m == 1;
            string p = pieces[pi];
            bool ok = false;
            if (p.Length == 1)
            {
                if (pi == k - 1)
                {
                    ok = pos < py.Length && py[pos] == p[0];
                }
                else if (pos < py.Length && py[pos] == p[0])
                {
                    for (int end = pos + 1; end < py.Length && !ok; end++) ok = Match(pi + 1, end);
                }
            }
            else
            {
                ok = pos + p.Length <= py.Length
                     && string.CompareOrdinal(py, pos, p, 0, p.Length) == 0
                     && Match(pi + 1, pos + p.Length);
            }
            memo[pi, pos] = ok ? (sbyte)1 : (sbyte)-1;
            return ok;
        }
        return Match(0, 0);
    }

    public List<Candidate> Associate(string text, int limit = 20)
    {
        var result = new List<Candidate>();
        if (string.IsNullOrEmpty(text) || limit <= 0 || text.Length > 8) return result;
        foreach (var e in _dict.WordPrefixSearch(text, 3, limit))
        {
            result.Add(new Candidate
            {
                Text = e.Word,
                Pinyin = e.Pinyin,
                Weight = e.EffectiveWeight,
                Source = CandidateSource.Assoc,
                Entry = e,
            });
        }
        return result;
    }

    private List<string> SegmentCombine(string input, int maxResults)
    {
        for (int i = 2; i < input.Length; i++)
        {
            if (input[i] == input[i - 1] && input[i] == input[i - 2]) return new List<string>();
        }
        var pure = SegmentLattice(input, allowInitials: false, maxResults);
        if (pure.Count > 0 || !Settings.Initials) return pure;
        if (input.Length < 6) return pure;
        return SegmentLattice(input, allowInitials: true, maxResults);
    }

    private sealed class Hyp
    {
        public required string Text;
        public double Score;
        public char LastChar;
        public string LastWord = "";
        public int Segments;
    }

    private List<string> SegmentLattice(string input, bool allowInitials, int maxResults)
    {
        const int BeamWidth = 10;
        int n = input.Length;
        var beams = new List<Hyp>?[n + 1];
        // 上文末字作为起点，让整句里第一个词也能接上文加分
        char contextLast = _context.Length > 0 ? _context[^1] : '\0';
        string contextWord = _lastCommitted;
        beams[0] = new List<Hyp> { new Hyp { Text = "", Score = 0, LastChar = contextLast, LastWord = contextWord, Segments = 0 } };
        var joinCache = new Dictionary<int, double>();
        var wordJoinCache = new Dictionary<string, double>(StringComparer.Ordinal);

        double JoinChar(char prevLast, char nextFirst)
        {
            if (prevLast == '\0') return 0;
            int key = (prevLast << 16) | nextFirst;
            if (joinCache.TryGetValue(key, out double cached)) return cached;
            double bonus = 0;
            if (_dict.TryGetWord(new string(new[] { prevLast, nextFirst }), out var je) && je.BaseWeight >= JoinMinWeight)
                bonus = JoinBonusScale * Math.Log(je.EffectiveWeight);
            joinCache[key] = bonus;
            return bonus;
        }

        // 词级二元搭配：上一个词 + 当前词能组成常见词，或出现在搭配表里
        double Join(Hyp h, string nextWord)
        {
            double bonus = JoinChar(h.LastChar, nextWord[0]);
            if (h.LastWord.Length == 0 || h.LastWord.Length > 4 || nextWord.Length > 4) return bonus;
            string joint = h.LastWord + nextWord;
            if (joint.Length <= 8)
            {
                string jk = "w|" + joint;
                if (!wordJoinCache.TryGetValue(jk, out double wb))
                {
                    wb = 0;
                    if (_dict.TryGetWord(joint, out var je) && je.BaseWeight >= JoinMinWeight)
                        wb = JoinBonusScale * 1.2 * Math.Log(je.EffectiveWeight);
                    wordJoinCache[jk] = wb;
                }
                if (wb > bonus) bonus = wb;
            }
            int pairCount = _dict.PairCount(h.LastWord, nextWord);
            if (pairCount > 0)
            {
                double pb = 3.0 + 1.4 * Math.Min(6.0, Math.Log(1 + pairCount));
                if (pb > bonus) bonus = pb;
            }
            return bonus;
        }

        for (int i = 0; i < n; i++)
        {
            var beam = beams[i];
            if (beam == null || beam.Count == 0) continue;
            int maxLen = Math.Min(14, n - i);
            for (int len = 1; len <= maxLen; len++)
            {
                int j = i + len;
                string sub = input.Substring(i, len);
                if (_dict.TryGetExact(sub, out var list) && list.Count > 0)
                {
                    var dst = beams[j] ??= new List<Hyp>();
                    int take = Math.Min(4, list.Count);
                    for (int t = 0; t < take; t++)
                    {
                        var e = list[t];
                        double w = Math.Log(e.EffectiveWeight) - SegmentPenalty;
                        char last = e.Word[^1];
                        string word = e.Word;
                        for (int b = 0; b < beam.Count; b++)
                        {
                            var h = beam[b];
                            dst.Add(new Hyp
                            {
                                Text = h.Text + word,
                                Score = h.Score + w + Join(h, word),
                                LastChar = last,
                                LastWord = word,
                                Segments = h.Segments + 1,
                            });
                        }
                    }
                }
                if (allowInitials && len >= 3 && len <= 6)
                {
                    var ilist = _dict.TryGetExactInitials(sub);
                    if (ilist != null && ilist.Count > 0)
                    {
                        var dst = beams[j] ??= new List<Hyp>();
                        int take = Math.Min(3, ilist.Count);
                        for (int t = 0; t < take; t++)
                        {
                            var e = ilist[t];
                            double w = Math.Log(e.EffectiveWeight) - SegmentPenalty - InitialsSegPenalty;
                            char last = e.Word[^1];
                            string word = e.Word;
                            for (int b = 0; b < beam.Count; b++)
                            {
                                var h = beam[b];
                                dst.Add(new Hyp
                                {
                                    Text = h.Text + word,
                                    Score = h.Score + w + Join(h, word),
                                    LastChar = last,
                                    LastWord = word,
                                    Segments = h.Segments + 1,
                                });
                            }
                        }
                    }
                }
            }
            TrimBeam(beams[i + 1], BeamWidth);
        }

        var texts = new List<string>();
        var final = beams[n];
        if (final == null) return texts;
        final.Sort((a, b) => b.Score.CompareTo(a.Score));
        foreach (var h in final)
        {
            if (h.Segments < 2) continue;
            if (texts.Contains(h.Text)) continue;
            texts.Add(h.Text);
            if (texts.Count >= maxResults) break;
        }
        return texts;
    }

    private static void TrimBeam(List<Hyp>? list, int width)
    {
        if (list == null || list.Count == 0) return;
        list.Sort((a, b) => b.Score.CompareTo(a.Score));
        var kept = new List<Hyp>(width);
        for (int i = 0; i < list.Count && kept.Count < width; i++)
        {
            bool dup = false;
            for (int k = 0; k < kept.Count; k++)
            {
                if (kept[k].Text == list[i].Text) { dup = true; break; }
            }
            if (!dup) kept.Add(list[i]);
        }
        list.Clear();
        list.AddRange(kept);
    }

    private List<string> SegmentCombineInitials(string input, int maxResults)
    {
        int n = input.Length;
        var texts = new List<string>();
        for (int i = 2; i < n; i++)
        {
            if (input[i] == input[i - 1] && input[i] == input[i - 2]) return texts;
        }

        // 先按原规则（至少两段、每段 2 个字母以上）确认整串能拼通
        var multiDp = new double[n + 1];
        var multiPrev = new int[n + 1];
        for (int i = 0; i <= n; i++) { multiDp[i] = double.NegativeInfinity; multiPrev[i] = -1; }
        multiDp[0] = 0;
        for (int i = 0; i < n; i++)
        {
            if (double.IsNegativeInfinity(multiDp[i])) continue;
            int maxLen = Math.Min(6, n - i);
            for (int len = 2; len <= maxLen; len++)
            {
                double seg = InitialsSegmentScore(input.Substring(i, len), len);
                if (double.IsNegativeInfinity(seg)) continue;
                int j = i + len;
                if (multiDp[i] + seg > multiDp[j])
                {
                    multiDp[j] = multiDp[i] + seg;
                    multiPrev[j] = i;
                }
            }
        }
        if (double.IsNegativeInfinity(multiDp[n])) return texts;
        var anchorCuts = new List<(int Start, int Len)>();
        for (int cur = n; cur > 0; )
        {
            int p = multiPrev[cur];
            if (p < 0) break;
            anchorCuts.Add((p, cur - p));
            cur = p;
        }
        anchorCuts.Reverse();
        if (anchorCuts.Count <= 1) return texts;
        double anchorScore = multiDp[n];

        // 整串本身不是合法全拼时，才允许单字母单独成段
        bool allowSingle = PinyinSyllables.SplitSyllables(input) == null;

        var dp = new double[n + 1];
        for (int i = 0; i <= n; i++) dp[i] = double.NegativeInfinity;
        dp[n] = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            int maxLen = Math.Min(6, n - i);
            for (int len = allowSingle ? 1 : 2; len <= maxLen; len++)
            {
                if (double.IsNegativeInfinity(dp[i + len])) continue;
                double seg = InitialsSegmentScore(input.Substring(i, len), len);
                if (double.IsNegativeInfinity(seg)) continue;
                double sc = seg + dp[i + len];
                if (sc > dp[i]) dp[i] = sc;
            }
        }
        if (double.IsNegativeInfinity(dp[0])) return texts;

        // 收集与主路径分差在容差内的多条切分（单字母切段只是补充）
        var paths = new List<(double Score, List<(int Start, int Len)> Cuts)>();
        var cuts = new List<(int Start, int Len)>();
        CollectInitialsPaths(input, 0, 0, dp, anchorScore - InitialsPathMargin, allowSingle, cuts, paths);
        if (paths.Count == 0) return texts;
        paths.Sort((a, b) => b.Score.CompareTo(a.Score));
        int anchorIndex = paths.FindIndex(p => SameInitialsCuts(p.Cuts, anchorCuts));
        if (anchorIndex < 0)
        {
            paths.Insert(0, (anchorScore, anchorCuts));
        }
        else if (anchorIndex > 0)
        {
            var anchor = paths[anchorIndex];
            paths.RemoveAt(anchorIndex);
            paths.Insert(0, anchor);
        }

        // 每条路径分别展开，最优路径占大头，其余路径按份额补充
        var expanded = new List<List<string>>();
        foreach (var (_, path) in paths)
        {
            if (expanded.Count >= MaxInitialsPaths) break;
            var list = ExpandInitialsPath(input, path, 120);
            if (list.Count > 0) expanded.Add(list);
        }
        if (expanded.Count == 0) return texts;

        int others = expanded.Count - 1;
        int firstQuota = others == 0 ? maxResults : maxResults - Math.Min(others * 5, maxResults / 2);
        AddInitialsResults(texts, expanded[0], firstQuota);
        int perOther = others == 0 ? 0 : Math.Max(1, (maxResults - texts.Count) / others);
        for (int p = 1; p < expanded.Count && texts.Count < maxResults; p++)
        {
            AddInitialsResults(texts, expanded[p], perOther);
        }
        return texts;
    }

    // 简拼整句里一段的得分：词频取对数，减去段罚分（单字母段再额外罚分）
    private double InitialsSegmentScore(string seg, int len)
    {
        var list = _dict.TryGetExactInitials(seg);
        if (list == null || list.Count == 0) return double.NegativeInfinity;
        double penalty = SentenceSegPenalty + (len >= 4 ? 5.0 : 0.0);
        if (len == 1) penalty += SingleInitialPenalty;
        return Math.Log(Math.Max(1, list[0].EffectiveWeight)) - penalty;
    }

    // 枚举总分不低于 threshold 的所有切分路径，优先走分数高的段
    private void CollectInitialsPaths(string input, int pos, double score, double[] dp, double threshold,
        bool allowSingle, List<(int Start, int Len)> cuts, List<(double Score, List<(int Start, int Len)> Cuts)> paths)
    {
        if (paths.Count >= 64) return;
        if (pos == input.Length)
        {
            if (cuts.Count >= 2) paths.Add((score, new List<(int Start, int Len)>(cuts)));
            return;
        }
        if (double.IsNegativeInfinity(dp[pos])) return;

        int maxLen = Math.Min(6, input.Length - pos);
        var options = new List<(int Len, double Seg, double Total)>();
        for (int len = allowSingle ? 1 : 2; len <= maxLen; len++)
        {
            if (double.IsNegativeInfinity(dp[pos + len])) continue;
            double seg = InitialsSegmentScore(input.Substring(pos, len), len);
            if (double.IsNegativeInfinity(seg)) continue;
            double total = seg + dp[pos + len];
            if (score + total < threshold) continue;
            options.Add((len, seg, total));
        }
        options.Sort((a, b) => b.Total.CompareTo(a.Total));
        foreach (var (len, seg, _) in options)
        {
            cuts.Add((pos, len));
            CollectInitialsPaths(input, pos + len, score + seg, dp, threshold, allowSingle, cuts, paths);
            cuts.RemoveAt(cuts.Count - 1);
            if (paths.Count >= 64) return;
        }
    }

    // 判断两条切分路径是否完全相同
    private static bool SameInitialsCuts(List<(int Start, int Len)> a, List<(int Start, int Len)> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    // 把一条切分路径展开成候选文本，按第一段分组轮流取，避免清一色同一个词开头
    private List<string> ExpandInitialsPath(string input, List<(int Start, int Len)> cuts, int beamLimit)
    {
        var result = new List<string>();
        var beam = new List<(string Text, double Score, string FirstWord)> { ("", 0, "") };
        foreach (var (start, len) in cuts)
        {
            var list = _dict.TryGetExactInitials(input.Substring(start, len));
            if (list == null || list.Count == 0) return result;
            int take = Math.Min(len == 1 ? SingleInitialTake : 10, list.Count);
            var picked = new List<DictEntry>(take);
            for (int k = 0; k < list.Count && picked.Count < take; k++)
            {
                bool dup = false;
                for (int m = 0; m < picked.Count; m++)
                {
                    if (picked[m].Word == list[k].Word) { dup = true; break; }
                }
                if (!dup) picked.Add(list[k]);
            }
            var next = new List<(string Text, double Score, string FirstWord)>(beam.Count * picked.Count);
            foreach (var (t, s0, fw) in beam)
            {
                foreach (var e in picked)
                {
                    next.Add((t + e.Word, s0 + Math.Log(Math.Max(1, e.EffectiveWeight)), fw.Length == 0 ? e.Word : fw));
                }
            }
            next.Sort((a, b) => b.Score.CompareTo(a.Score));
            if (next.Count > beamLimit) next.RemoveRange(beamLimit, next.Count - beamLimit);
            beam = next;
        }

        var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var groupOrder = new List<string>();
        foreach (var (t, _, fw) in beam)
        {
            if (!groups.TryGetValue(fw, out var g)) { g = new List<string>(); groups[fw] = g; groupOrder.Add(fw); }
            if (t.Length > 0 && !g.Contains(t)) g.Add(t);
        }
        int maxGroup = 0;
        foreach (var g in groups.Values) if (g.Count > maxGroup) maxGroup = g.Count;
        for (int round = 0; round < maxGroup; round++)
        {
            foreach (var fw in groupOrder)
            {
                var g = groups[fw];
                if (round >= g.Count) continue;
                var t = g[round];
                if (!result.Contains(t)) result.Add(t);
            }
        }
        return result;
    }

    private static void AddInitialsResults(List<string> texts, List<string> items, int limit)
    {
        int added = 0;
        foreach (var t in items)
        {
            if (added >= limit) break;
            if (texts.Contains(t)) continue;
            texts.Add(t);
            added++;
        }
    }
}