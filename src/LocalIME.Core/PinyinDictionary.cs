using System.Text;

namespace LocalIME.Core;

public sealed class PinyinDictionary
{
    public const long UserBoostUnit = 400_000;

    private readonly Dictionary<string, List<DictEntry>> _byPinyin = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<DictEntry>> _byInitials = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DictEntry> _byKey = new(StringComparer.Ordinal);
    // 按词面索引，用于联想
    private readonly Dictionary<string, List<DictEntry>> _byWord = new(StringComparer.Ordinal);
    private string[] _wordKeys = Array.Empty<string>();
    private string[] _pinyinKeys = Array.Empty<string>();
    private string[] _initialsKeys = Array.Empty<string>();
    // 模糊音归一化键 → 原始索引键
    private readonly Dictionary<string, List<string>> _pinyinCanon = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _initialsCanon = new(StringComparer.Ordinal);
    private string[] _pinyinCanonKeys = Array.Empty<string>();
    private string[] _initialsCanonKeys = Array.Empty<string>();
    // 词语搭配表：上一个词 → 下一个词的搭配强度
    private readonly Dictionary<string, int> _pairs = new(StringComparer.Ordinal);
    // 各类前缀/模糊搜索的缓存，相同前缀无需重复扫描
    private readonly Dictionary<string, List<DictEntry>> _searchCache = new(StringComparer.Ordinal);
    private const int SearchCacheMax = 4096;

    public int EntryCount => _byKey.Count;
    public int PairCountTotal => _pairs.Count;

    public static PinyinDictionary Load(string dictPath, UserDictionary? userDict = null, IEnumerable<CellEntry>? cellEntries = null)
    {
        var dict = new PinyinDictionary();
        foreach (var raw in File.ReadLines(dictPath, Encoding.UTF8))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 4) continue;
            string word = parts[0];
            string pinyin = parts[1];
            string initials = parts[2];
            if (word.Length == 0 || pinyin.Length == 0 || initials.Length == 0) continue;
            if (!long.TryParse(parts[3], out long weight)) continue;
            if (weight < 1) weight = 1;
            string key = MakeKey(word, pinyin);
            if (dict._byKey.ContainsKey(key)) continue; // 去重
            dict._byKey[key] = new DictEntry(word, pinyin, initials, weight);
        }

        if (cellEntries != null) dict.MergeCells(cellEntries);
        if (userDict != null) dict.ApplyUserRecords(userDict);
        dict.LoadPairs(dictPath);
        dict.BuildIndexes();
        return dict;
    }

    private static string PairKey(string prev, string next) => prev + "\u0001" + next;

    // 读取与词库同目录的 word_pairs.tsv（格式：前词 \t 后词 \t 次数）
    private void LoadPairs(string dictPath)
    {
        try
        {
            string? dir = Path.GetDirectoryName(dictPath);
            if (string.IsNullOrEmpty(dir)) return;
            string path = Path.Combine(dir, "word_pairs.tsv");
            if (!File.Exists(path)) return;
            foreach (var raw in File.ReadLines(path, Encoding.UTF8))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var parts = line.Split('\t');
                if (parts.Length < 3) continue;
                string prev = parts[0].Trim();
                string next = parts[1].Trim();
                if (prev.Length == 0 || prev.Length > 8 || next.Length == 0 || next.Length > 8) continue;
                if (!int.TryParse(parts[2].Trim(), out int count) || count <= 0) continue;
                _pairs[PairKey(prev, next)] = count;
            }
        }
        catch
        {
        }
    }

    public int PairCount(string prev, string next)
        => string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(next) ? 0 : _pairs.GetValueOrDefault(PairKey(prev, next));

    public int AddEntries(IEnumerable<CellEntry> entries)
    {
        int added = MergeCells(entries);
        if (added > 0)
        {
            _searchCache.Clear();
            BuildIndexes();
        }
        return added;
    }

    private int MergeCells(IEnumerable<CellEntry> entries)
    {
        int added = 0;
        foreach (var c in entries)
        {
            if (string.IsNullOrEmpty(c.Word) || string.IsNullOrEmpty(c.Pinyin) || string.IsNullOrEmpty(c.Initials)) continue;
            string key = MakeKey(c.Word, c.Pinyin);
            if (_byKey.TryGetValue(key, out var existing))
            {
                existing.BoostBaseWeight(Math.Clamp(c.Weight, 1, 50_000_000));
                continue;
            }
            _byKey[key] = new DictEntry(c.Word, c.Pinyin, c.Initials, Math.Clamp(c.Weight, 1, 50_000_000));
            added++;
        }
        return added;
    }

    private static string MakeKey(string word, string pinyin) => word + "\u0001" + pinyin;

    private void ApplyUserRecords(UserDictionary userDict)
    {
        foreach (var rec in userDict.Snapshot())
        {
            if (rec.Word.Length == 0 || rec.Pinyin.Length == 0) continue;
            string key = MakeKey(rec.Word, rec.Pinyin);
            if (_byKey.TryGetValue(key, out var e))
            {
                e.UserCount = Math.Max(e.UserCount, rec.Count);
            }
            else
            {
                string initials = rec.Initials.Length > 0 ? rec.Initials : rec.Pinyin[..1];
                var ne = new DictEntry(rec.Word, rec.Pinyin, initials, 1000, isUserAdded: true) { UserCount = rec.Count };
                _byKey[key] = ne;
            }
        }
    }

    private void BuildIndexes()
    {
        _byPinyin.Clear();
        _byInitials.Clear();
        _byWord.Clear();
        _pinyinCanon.Clear();
        _initialsCanon.Clear();
        foreach (var e in _byKey.Values)
        {
            AddTo(_byPinyin, e.Pinyin, e);
            AddTo(_byInitials, e.Initials, e);
            AddTo(_byWord, e.Word, e);
        }
        foreach (var list in _byPinyin.Values) list.Sort(CompareByWeight);
        foreach (var list in _byInitials.Values) list.Sort(CompareByWeight);
        foreach (var list in _byWord.Values) list.Sort(CompareByWeight);
        _pinyinKeys = _byPinyin.Keys.ToArray();
        Array.Sort(_pinyinKeys, StringComparer.Ordinal);
        _initialsKeys = _byInitials.Keys.ToArray();
        Array.Sort(_initialsKeys, StringComparer.Ordinal);
        _wordKeys = _byWord.Keys.ToArray();
        Array.Sort(_wordKeys, StringComparer.Ordinal);

        foreach (var k in _byPinyin.Keys)
        {
            string raw = FuzzyNormalize(k);
            AddCanon(_pinyinCanon, raw, k);
            // 音节级归一化，处理跨音节情况
            string? syl = SyllableFuzzyKey(k);
            if (syl != null && syl != raw) AddCanon(_pinyinCanon, syl, k);
        }
        foreach (var k in _byInitials.Keys) AddCanon(_initialsCanon, FuzzyNormalize(k), k);
        _pinyinCanonKeys = _pinyinCanon.Keys.ToArray();
        Array.Sort(_pinyinCanonKeys, StringComparer.Ordinal);
        _initialsCanonKeys = _initialsCanon.Keys.ToArray();
        Array.Sort(_initialsCanonKeys, StringComparer.Ordinal);
    }

    private static void AddCanon(Dictionary<string, List<string>> map, string canon, string originalKey)
    {
        if (!map.TryGetValue(canon, out var list))
        {
            list = new List<string>(2);
            map[canon] = list;
        }
        list.Add(originalKey);
    }

    public static string FuzzyNormalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        string r = s.Replace("zh", "z").Replace("ch", "c").Replace("sh", "s");
        r = r.Replace("h", "f");
        r = r.Replace("ang", "an").Replace("eng", "en").Replace("ing", "in");
        r = r.Replace("n", "l");
        return r;
    }

    public static string NormalizeSyllable(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        string ini, fin;
        if (s.StartsWith("zh", StringComparison.Ordinal)) { ini = "z"; fin = s[2..]; }
        else if (s.StartsWith("ch", StringComparison.Ordinal)) { ini = "c"; fin = s[2..]; }
        else if (s.StartsWith("sh", StringComparison.Ordinal)) { ini = "s"; fin = s[2..]; }
        else if ("bpmfdtnlgkhjqxrzcsyw".IndexOf(s[0]) >= 0) { ini = s[..1]; fin = s[1..]; }
        else { ini = ""; fin = s; }

        switch (ini)
        {
            case "n":
            case "r":
                ini = "l";
                break;
            case "h":
                ini = "f";
                if (fin.StartsWith("ua", StringComparison.Ordinal)) fin = fin[1..];
                else if (fin.StartsWith("ui", StringComparison.Ordinal)) fin = "ei";
                else if (fin.StartsWith("un", StringComparison.Ordinal)) fin = "en";
                else if (fin == "ong") fin = "eng";
                break;
        }
        fin = fin.Replace("ang", "an").Replace("eng", "en").Replace("ing", "in");
        return ini + fin;
    }

    public static string? SyllableFuzzyKey(string pinyin)
    {
        var parts = PinyinSyllables.SplitSyllables(pinyin);
        if (parts == null || parts.Count == 0) return null;
        return JoinNormalized(parts);
    }

    private static string JoinNormalized(IReadOnlyList<string> parts)
    {
        var sb = new StringBuilder(parts.Count * 4);
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) sb.Append('\'');
            sb.Append(NormalizeSyllable(parts[i]));
        }
        return sb.ToString();
    }

    private static List<string> BuildQueryKeys(string input, bool allowTail)
    {
        var keys = new List<string>(4) { FuzzyNormalize(input) };
        if (input.Length >= 2)
        {
            foreach (var parts in PinyinSyllables.ParseCandidates(input, allowTail))
            {
                string k = JoinNormalized(parts);
                if (k.Length > 0 && !keys.Contains(k)) keys.Add(k);
            }
        }
        return keys;
    }

    private static void AddTo(Dictionary<string, List<DictEntry>> map, string key, DictEntry e)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<DictEntry>(2);
            map[key] = list;
        }
        list.Add(e);
    }

    private static int CompareByWeight(DictEntry a, DictEntry b)
    {
        int c = b.EffectiveWeight.CompareTo(a.EffectiveWeight);
        if (c != 0) return c;
        return string.CompareOrdinal(a.Word, b.Word);
    }

    public void NotifyWeightChanged(DictEntry e)
    {
        _searchCache.Clear();
        if (_byPinyin.TryGetValue(e.Pinyin, out var l1)) l1.Sort(CompareByWeight);
        if (_byInitials.TryGetValue(e.Initials, out var l2)) l2.Sort(CompareByWeight);
    }

    public void ResetUserCounts()
    {
        _searchCache.Clear();
        foreach (var e in _byKey.Values) e.UserCount = 0;
        foreach (var list in _byPinyin.Values) list.Sort(CompareByWeight);
        foreach (var list in _byInitials.Values) list.Sort(CompareByWeight);
        foreach (var list in _byWord.Values) list.Sort(CompareByWeight);
    }

    public bool TryGetExact(string pinyin, out List<DictEntry> entries) => _byPinyin.TryGetValue(pinyin, out entries!);

    public bool TryGetBestExact(string pinyin, out DictEntry best)
    {
        if (_byPinyin.TryGetValue(pinyin, out var list) && list.Count > 0)
        {
            best = list[0];
            return true;
        }
        best = null!;
        return false;
    }

    public List<DictEntry> PrefixSearchPinyin(string prefix, int limit)
        => CachedSearch($"p|{prefix}|{limit}", () => PrefixSearch(_pinyinKeys, _byPinyin, prefix, limit));

    public List<DictEntry> PrefixSearchInitials(string prefix, int limit)
        => CachedSearch($"i|{prefix}|{limit}", () => PrefixSearch(_initialsKeys, _byInitials, prefix, limit));

    private List<DictEntry> CachedSearch(string key, Func<List<DictEntry>> factory)
    {
        if (_searchCache.TryGetValue(key, out var cached)) return cached;
        var fresh = factory();
        if (_searchCache.Count >= SearchCacheMax) _searchCache.Clear();
        _searchCache[key] = fresh;
        return fresh;
    }

    public bool TryGetWord(string word, out DictEntry entry)
    {
        if (_byWord.TryGetValue(word, out var list) && list.Count > 0)
        {
            entry = list[0];
            return true;
        }
        entry = null!;
        return false;
    }

    public List<DictEntry>? TryGetExactInitials(string initials) => _byInitials.TryGetValue(initials, out var list) ? list : null;

    public List<DictEntry> WordPrefixSearch(string word, int maxFollow, int limit)
    {
        var result = new List<DictEntry>();
        if (word.Length == 0 || limit <= 0 || maxFollow <= 0) return result;
        int lo = LowerBound(_wordKeys, word);
        PriorityQueue<DictEntry, long>? heap = null;
        for (int i = lo; i < _wordKeys.Length; i++)
        {
            string w = _wordKeys[i];
            if (!w.StartsWith(word, StringComparison.Ordinal)) break;
            int extra = w.Length - word.Length;
            if (extra <= 0 || extra > maxFollow) continue;
            var e = _byWord[w][0]; // 取权重最高的读法
            heap ??= new PriorityQueue<DictEntry, long>(limit + 1);
            heap.Enqueue(e, e.EffectiveWeight);
            if (heap.Count > limit) heap.Dequeue();
        }
        if (heap == null) return result;
        while (heap.Count > 0) result.Add(heap.Dequeue());
        result.Reverse();
        return result;
    }

    public List<DictEntry> FuzzySearchPinyinExact(string pinyin, int limit)
    {
        if (pinyin.Length == 0 || limit <= 0) return new List<DictEntry>();
        return CachedSearch($"fe|{pinyin}|{limit}", () => FuzzySearchPinyinExactCore(pinyin, limit));
    }

    private List<DictEntry> FuzzySearchPinyinExactCore(string pinyin, int limit)
    {
        var result = new List<DictEntry>();
        if (pinyin.Length == 0 || limit <= 0) return result;
        var seen = new HashSet<DictEntry>();
        PriorityQueue<DictEntry, long>? heap = null;
        foreach (var canon in BuildQueryKeys(pinyin, allowTail: false))
        {
            if (!_pinyinCanon.TryGetValue(canon, out var keys)) continue;
            foreach (var k in keys)
            {
                foreach (var e in _byPinyin[k])
                {
                    if (!seen.Add(e)) continue;
                    heap ??= new PriorityQueue<DictEntry, long>(limit + 1);
                    heap.Enqueue(e, e.EffectiveWeight);
                    if (heap.Count > limit) heap.Dequeue();
                }
            }
        }
        if (heap == null) return result;
        while (heap.Count > 0) result.Add(heap.Dequeue());
        result.Reverse();
        return result;
    }

    public List<DictEntry> FuzzySearchPinyinPrefix(string prefix, int limit)
        => prefix.Length == 0 || limit <= 0 ? new List<DictEntry>()
           : CachedSearch($"fp|{prefix}|{limit}", () => FuzzyPrefixSearch(_pinyinCanonKeys, _pinyinCanon, _byPinyin, BuildQueryKeys(prefix, allowTail: true), limit));

    public List<DictEntry> FuzzySearchInitialsPrefix(string prefix, int limit)
        => prefix.Length == 0 || limit <= 0 ? new List<DictEntry>()
           : CachedSearch($"fi|{prefix}|{limit}", () => FuzzyPrefixSearch(_initialsCanonKeys, _initialsCanon, _byInitials, new[] { FuzzyNormalize(prefix) }, limit));

    private static List<DictEntry> FuzzyPrefixSearch(string[] canonKeys, Dictionary<string, List<string>> canonMap, Dictionary<string, List<DictEntry>> lists, IEnumerable<string> canonPrefixes, int limit)
    {
        var result = new List<DictEntry>();
        var seen = new HashSet<DictEntry>();
        PriorityQueue<DictEntry, long>? heap = null;
        foreach (var canonPrefix in canonPrefixes)
        {
            if (string.IsNullOrEmpty(canonPrefix)) continue;
            int lo = LowerBound(canonKeys, canonPrefix);
            for (int i = lo; i < canonKeys.Length; i++)
            {
                if (!canonKeys[i].StartsWith(canonPrefix, StringComparison.Ordinal)) break;
                foreach (var k in canonMap[canonKeys[i]])
                {
                    foreach (var e in lists[k])
                    {
                        if (!seen.Add(e)) continue;
                        heap ??= new PriorityQueue<DictEntry, long>(limit + 1);
                        heap.Enqueue(e, e.EffectiveWeight);
                        if (heap.Count > limit) heap.Dequeue();
                    }
                }
            }
        }
        if (heap == null) return result;
        while (heap.Count > 0) result.Add(heap.Dequeue());
        result.Reverse();
        return result;
    }

    private static List<DictEntry> PrefixSearch(string[] keys, Dictionary<string, List<DictEntry>> map, string prefix, int limit)
    {
        var result = new List<DictEntry>();
        if (prefix.Length == 0 || limit <= 0) return result;
        int lo = LowerBound(keys, prefix);
        PriorityQueue<DictEntry, long>? heap = null;
        for (int i = lo; i < keys.Length; i++)
        {
            if (!keys[i].StartsWith(prefix, StringComparison.Ordinal)) break;
            var list = map[keys[i]];
            for (int j = 0; j < list.Count; j++)
            {
                var e = list[j];
                heap ??= new PriorityQueue<DictEntry, long>(limit + 1);
                heap.Enqueue(e, e.EffectiveWeight);
                if (heap.Count > limit) heap.Dequeue();
            }
        }
        if (heap == null) return result;
        while (heap.Count > 0) result.Add(heap.Dequeue());
        result.Reverse();
        return result;
    }

    private static int LowerBound(string[] keys, string value)
    {
        int lo = 0, hi = keys.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (string.CompareOrdinal(keys[mid], value) < 0) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }
}