using System.Text;

namespace LocalIME.Core;

public sealed record UserRecord(string Word, string Pinyin, string Initials, int Count);

public sealed class UserDictionary
{
    private const int MaxPairs = 400; // 最多记住的搭配条数
    private const int MaxChoices = 240; // 最多记住的上下文选词条数
    private const int CompactAfter = 400; // 追加多少行后整体压缩一次
    private const int DecayEvery = 128; // 每多少次搭配记录衰减一次旧计数
    private const string PairMark = "@pair";
    private const string ChoiceMark = "@choice";

    private readonly string _path;
    private readonly Dictionary<string, UserRecord> _records = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _pairs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChoiceRecord> _choices = new(StringComparer.Ordinal);
    private bool _dirty;
    private int _appended;
    private int _ops;

    private sealed record ChoiceRecord(string Prev, string Pinyin, string Word, int Count);

    public UserDictionary(string path)
    {
        _path = path;
        Load();
    }

    public string FilePath => _path;

    public IReadOnlyList<UserRecord> Snapshot() => _records.Values.ToList();

    public int ChoiceCount => _choices.Count;

    private static string Key(string word, string pinyin) => word + "\u0001" + pinyin;

    private static string PairKey(string prev, string next) => prev + "\u0001" + next;

    private static string ChoiceKey(string prev, string pinyin) => prev + "\u0001" + pinyin;

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            foreach (var raw in File.ReadLines(_path, Encoding.UTF8))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var parts = line.Split('\t');
                if (parts[0] == PairMark)
                {
                    if (parts.Length >= 4 && int.TryParse(parts[3], out int pc) && pc > 0)
                        _pairs[PairKey(parts[1], parts[2])] = pc;
                    continue;
                }
                if (parts[0] == ChoiceMark)
                {
                    if (parts.Length >= 5 && int.TryParse(parts[4], out int cc) && cc > 0)
                        _choices[ChoiceKey(parts[1], parts[2])] = new ChoiceRecord(parts[1], parts[2], parts[3], cc);
                    continue;
                }
                if (parts.Length < 4) continue;
                if (!int.TryParse(parts[3], out int count) || count <= 0) continue;
                var rec = new UserRecord(parts[0], parts[1], parts[2], count);
                _records[Key(rec.Word, rec.Pinyin)] = rec;
            }
        }
        catch
        {
        }
    }

    public void Increment(string word, string pinyin, string initials)
    {
        string key = Key(word, pinyin);
        UserRecord rec;
        if (_records.TryGetValue(key, out var old))
            rec = old with { Count = old.Count + 1 };
        else
            rec = new UserRecord(word, pinyin, initials, 1);
        _records[key] = rec;
        _dirty = true;
        AppendLine($"{rec.Word}\t{rec.Pinyin}\t{rec.Initials}\t{rec.Count}");
    }

    // 记录一次连续上屏的词对（上一个词 → 当前词）
    public void IncrementPair(string prev, string next)
    {
        if (string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(next) || prev.Length > 8 || next.Length > 8) return;
        string key = PairKey(prev, next);
        if (_pairs.TryGetValue(key, out int c))
        {
            _pairs[key] = c + 1;
        }
        else
        {
            if (_pairs.Count >= MaxPairs) EvictSmallest(_pairs, MaxPairs);
            _pairs[key] = 1;
        }
        _dirty = true;
        AppendLine($"{PairMark}\t{prev}\t{next}\t{_pairs[key]}");
        MaybeDecay();
    }

    public int PairCount(string prev, string next)
        => string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(next) ? 0 : _pairs.GetValueOrDefault(PairKey(prev, next));

    // 记录「上一个词 + 当前拼音 → 本次选中的词」，用于同类上下文消歧
    public void IncrementChoice(string prev, string pinyin, string word)
    {
        if (string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(pinyin) || string.IsNullOrEmpty(word)) return;
        if (prev.Length > 8 || pinyin.Length > 40 || word.Length > 8) return;
        string key = ChoiceKey(prev, pinyin);
        int count = 1;
        if (_choices.TryGetValue(key, out var old) && old.Word == word) count = old.Count + 1;
        else if (_choices.Count >= MaxChoices && !_choices.ContainsKey(key)) EvictSmallestChoice();
        _choices[key] = new ChoiceRecord(prev, pinyin, word, count);
        _dirty = true;
        AppendLine($"{ChoiceMark}\t{prev}\t{pinyin}\t{word}\t{count}");
        MaybeDecay();
    }

    public string? Choice(string prev, string pinyin)
    {
        if (string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(pinyin)) return null;
        return _choices.TryGetValue(ChoiceKey(prev, pinyin), out var c) ? c.Word : null;
    }

    public int ChoiceTimes(string prev, string pinyin)
    {
        if (string.IsNullOrEmpty(prev) || string.IsNullOrEmpty(pinyin)) return 0;
        return _choices.TryGetValue(ChoiceKey(prev, pinyin), out var c) ? c.Count : 0;
    }

    public void Clear()
    {
        _records.Clear();
        _pairs.Clear();
        _choices.Clear();
        _dirty = true;
        WriteAll();
    }

    private void EvictSmallest(Dictionary<string, int> map, int max)
    {
        string? victim = null;
        int min = int.MaxValue;
        foreach (var kv in map)
        {
            if (kv.Value < min || (kv.Value == min && string.CompareOrdinal(kv.Key, victim) < 0))
            {
                min = kv.Value;
                victim = kv.Key;
            }
        }
        if (victim != null) map.Remove(victim);
    }

    private void EvictSmallestChoice()
    {
        string? victim = null;
        int min = int.MaxValue;
        foreach (var kv in _choices)
        {
            if (kv.Value.Count < min || (kv.Value.Count == min && string.CompareOrdinal(kv.Key, victim) < 0))
            {
                min = kv.Value.Count;
                victim = kv.Key;
            }
        }
        if (victim != null) _choices.Remove(victim);
    }

    // 长期使用后按比例衰减搭配与上下文选择计数，避免旧记录一直压过新习惯
    private void MaybeDecay()
    {
        if (++_ops < DecayEvery) return;
        _ops = 0;
        DecayMap(_pairs);
        foreach (var key in _choices.Keys.ToList())
        {
            var c = _choices[key];
            int next = (int)Math.Floor(c.Count * 0.9);
            if (next <= 0) _choices.Remove(key);
            else _choices[key] = c with { Count = next };
        }
        WriteAll();
    }

    private static void DecayMap(Dictionary<string, int> map)
    {
        foreach (var key in map.Keys.ToList())
        {
            int next = (int)Math.Floor(map[key] * 0.9);
            if (next <= 0) map.Remove(key);
            else map[key] = next;
        }
    }

    private void AppendLine(string line)
    {
        try
        {
            if (_appended >= CompactAfter)
            {
                WriteAll();
                return;
            }
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(_path, line + "\n", new UTF8Encoding(false));
            _appended++;
        }
        catch
        {
        }
    }

    public void Save()
    {
        if (_dirty) WriteAll();
    }

    private void WriteAll()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            foreach (var r in _records.Values.OrderByDescending(r => r.Count).ThenBy(r => r.Word, StringComparer.Ordinal))
                sb.Append(r.Word).Append('\t').Append(r.Pinyin).Append('\t').Append(r.Initials).Append('\t').Append(r.Count).Append('\n');
            foreach (var kv in _pairs.OrderByDescending(kv => kv.Value))
            {
                int sep = kv.Key.IndexOf('\u0001');
                sb.Append(PairMark).Append('\t')
                  .Append(kv.Key, 0, sep).Append('\t')
                  .Append(kv.Key, sep + 1, kv.Key.Length - sep - 1).Append('\t')
                  .Append(kv.Value).Append('\n');
            }
            foreach (var c in _choices.Values.OrderByDescending(c => c.Count))
                sb.Append(ChoiceMark).Append('\t').Append(c.Prev).Append('\t').Append(c.Pinyin).Append('\t').Append(c.Word).Append('\t').Append(c.Count).Append('\n');
            File.WriteAllText(_path, sb.ToString(), new UTF8Encoding(false));
            _appended = 0;
            _dirty = false;
        }
        catch
        {
        }
    }
}
