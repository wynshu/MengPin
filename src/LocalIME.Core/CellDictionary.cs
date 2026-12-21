using System.Text;

namespace LocalIME.Core;

public sealed record CellEntry(string Word, string Pinyin, string Initials, long Weight);

public sealed record CellFileInfo(string FileName, string Name, int Count);

// .scel 布局：0x120 编码数，0x130 名称，0x1540 拼音表，0x2628 词条区
public static class CellDictionary
{
    public const long DefaultWeight = 60_000;

    public static long ScelWeight(int freq) => Math.Clamp(8_000 + (long)Math.Max(0, freq) * 60L, 8_000, 60_000);

    public static string SanitizePinyin(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c0 in s)
        {
            char c = char.ToLowerInvariant(c0);
            if (c >= 'a' && c <= 'z') sb.Append(c);
        }
        return sb.ToString();
    }

    public static string ComputeInitials(string pinyin)
    {
        var parts = PinyinSyllables.SplitSyllables(pinyin);
        if (parts != null && parts.Count > 0)
        {
            var sb = new StringBuilder(parts.Count);
            foreach (var p in parts) if (p.Length > 0) sb.Append(p[0]);
            if (sb.Length > 0) return sb.ToString();
        }
        var sep = PinyinSyllables.Separate(pinyin);
        var segs = sep.Split('\'', StringSplitOptions.RemoveEmptyEntries);
        var sb2 = new StringBuilder();
        foreach (var s in segs) if (s.Length > 0) sb2.Append(s[0]);
        if (sb2.Length > 0) return sb2.ToString();
        return pinyin.Length > 0 ? pinyin[..1] : "";
    }

    public static (string Title, List<CellEntry> Entries) ParseScel(byte[] data)
    {
        if (data.Length < 0x2628 || data[0] != 0x40 || data[1] != 0x15 || data[2] != 0 || data[3] != 0)
            throw new InvalidDataException("不是有效的搜狗细胞词库（.scel）文件");

        string title = Encoding.Unicode.GetString(data, 0x130, 0x338 - 0x130);
        int zero = title.IndexOf('\0');
        if (zero >= 0) title = title[..zero];
        title = title.Trim();

        uint recordCount = BitConverter.ToUInt32(data, 0x120);

        // 拼音表
        int pos = 0x1540;
        int tableLen = BitConverter.ToUInt16(data, pos);
        pos += 4; // 2 字节表长 + 2 字节保留
        var syllables = new string?[tableLen];
        for (int i = 0; i < tableLen; i++)
        {
            if (pos + 4 > data.Length) break;
            int idx = BitConverter.ToUInt16(data, pos);
            int plen = BitConverter.ToUInt16(data, pos + 2);
            pos += 4;
            if (pos + plen > data.Length) break;
            string py = Encoding.Unicode.GetString(data, pos, plen);
            pos += plen;
            if (idx >= 0 && idx < tableLen) syllables[idx] = py;
        }

        var list = new List<CellEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        pos = 0x2628; // 词条区固定偏移
        for (uint rec = 0; rec < recordCount; rec++)
        {
            if (pos + 4 > data.Length) break;
            if (pos + 6 <= data.Length && data[pos] == (byte)'D' && data[pos + 1] == (byte)'E' && data[pos + 2] == (byte)'L'
                && data[pos + 3] == (byte)'T' && data[pos + 4] == (byte)'B' && data[pos + 5] == (byte)'L')
                break; // 末尾黑名单区

            int repeat = BitConverter.ToUInt16(data, pos);
            int psize = BitConverter.ToUInt16(data, pos + 2);
            pos += 4;
            if (repeat <= 0 || psize == 0 || (psize & 1) != 0 || pos + psize > data.Length) break;

            var py = new StringBuilder();
            var ini = new StringBuilder();
            for (int i = 0; i < psize / 2; i++)
            {
                int idx = BitConverter.ToUInt16(data, pos + i * 2);
                string? syl = null;
                if (idx >= 0 && idx < tableLen && !string.IsNullOrEmpty(syllables[idx])) syl = syllables[idx];
                else if (idx >= tableLen && idx - tableLen < 26) syl = ((char)('a' + (idx - tableLen))).ToString();
                if (string.IsNullOrEmpty(syl)) continue;
                py.Append(syl);
                ini.Append(char.ToLowerInvariant(syl[0]));
            }
            pos += psize;

            string pinyin = SanitizePinyin(py.ToString());
            string initials = SanitizePinyin(ini.ToString());
            if (pinyin.Length == 0 || initials.Length == 0) continue;

            for (int r = 0; r < repeat; r++)
            {
                if (pos + 2 > data.Length) { pos = data.Length; break; }
                int wlen = BitConverter.ToUInt16(data, pos);
                pos += 2;
                if (wlen <= 0 || pos + wlen > data.Length) { pos = data.Length; break; }
                string word = Encoding.Unicode.GetString(data, pos, wlen).Trim();
                pos += wlen;

                int elen = 0, freq = 0;
                if (pos + 2 <= data.Length)
                {
                    elen = BitConverter.ToUInt16(data, pos);
                    pos += 2;
                    if (pos + elen > data.Length) elen = Math.Max(0, data.Length - pos);
                    if (elen >= 2) freq = BitConverter.ToUInt16(data, pos);
                    pos += elen;
                }
                if (word.Length == 0) continue;
                if (seen.Add(word + "\u0001" + pinyin))
                    list.Add(new CellEntry(word, pinyin, initials, ScelWeight(freq)));
            }
        }
        return (title, list);
    }

    public static List<CellEntry> ParseText(string content, long defaultWeight = DefaultWeight)
    {
        var list = new List<CellEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in content.Split('\n'))
        {
            string line = raw.Trim().Trim('\uFEFF');
            if (line.Length == 0 || line[0] == '#') continue;

            string[] cols = line.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cols.Length < 2) cols = line.Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cols.Length < 2) cols = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cols.Length < 2) continue;

            string word = "";
            string pinyin = "";
            long weight = defaultWeight;
            foreach (var col in cols)
            {
                if (col.Length == 0) continue;
                if (IsPinyinToken(col))
                {
                    if (pinyin.Length == 0) pinyin = SanitizePinyin(col);
                }
                else if (long.TryParse(col, out long w))
                {
                    if (w > 0) weight = Math.Max(1000, Math.Min(w, 50_000_000));
                }
                else if (word.Length == 0)
                {
                    word = col.Trim();
                }
            }
            if (word.Length == 0 || pinyin.Length == 0) continue;
            string initials = ComputeInitials(pinyin);
            if (initials.Length == 0) continue;
            if (seen.Add(word + "\u0001" + pinyin))
                list.Add(new CellEntry(word, pinyin, initials, weight));
        }
        return list;
    }

    private static bool IsPinyinToken(string s)
    {
        bool hasLetter = false;
        foreach (char c in s)
        {
            if (c >= 'a' && c <= 'z') { hasLetter = true; continue; }
            if (c >= 'A' && c <= 'Z') { hasLetter = true; continue; }
            if (c == '\'') continue;
            return false;
        }
        return hasLetter;
    }
}

public static class CellStore
{
    public static List<CellEntry> LoadAll(string cellsDir)
    {
        var all = new List<CellEntry>();
        if (!Directory.Exists(cellsDir)) return all;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(cellsDir, "*.tsv").OrderBy(x => x, StringComparer.Ordinal).ToList(); }
        catch { return all; }
        foreach (var f in files)
        {
            try
            {
                foreach (var raw in File.ReadLines(f, Encoding.UTF8))
                {
                    var line = raw.TrimEnd('\r');
                    if (line.Length == 0 || line[0] == '#') continue;
                    var parts = line.Split('\t');
                    if (parts.Length < 4) continue;
                    if (!long.TryParse(parts[3], out long w) || w < 1) continue;
                    if (parts[0].Length == 0 || parts[1].Length == 0 || parts[2].Length == 0) continue;
                    all.Add(new CellEntry(parts[0], parts[1], parts[2], w));
                }
            }
            catch
            {
            }
        }
        return all;
    }

    public static List<CellFileInfo> List(string cellsDir)
    {
        var result = new List<CellFileInfo>();
        if (!Directory.Exists(cellsDir)) return result;
        List<string> files;
        try { files = Directory.EnumerateFiles(cellsDir, "*.tsv").OrderBy(x => x, StringComparer.Ordinal).ToList(); }
        catch { return result; }
        foreach (var f in files)
        {
            string name = Path.GetFileNameWithoutExtension(f);
            int count = 0;
            try
            {
                foreach (var raw in File.ReadLines(f, Encoding.UTF8))
                {
                    var line = raw.TrimEnd('\r');
                    if (line.StartsWith("# name=", StringComparison.Ordinal)) { name = line[7..].Trim(); continue; }
                    if (line.Length == 0 || line[0] == '#') continue;
                    count++;
                }
            }
            catch { continue; }
            result.Add(new CellFileInfo(Path.GetFileName(f), name, count));
        }
        return result;
    }

    public static int TotalCount(string cellsDir)
    {
        int n = 0;
        foreach (var info in List(cellsDir)) n += info.Count;
        return n;
    }

    public static string Save(string cellsDir, string name, IReadOnlyList<CellEntry> entries)
    {
        Directory.CreateDirectory(cellsDir);
        string safe = SanitizeFileName(name);
        string path = Path.Combine(cellsDir, safe + ".tsv");
        int n = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(cellsDir, $"{safe}-{n}.tsv");
            n++;
        }
        var sb = new StringBuilder();
        sb.Append("# name=").Append(string.IsNullOrWhiteSpace(name) ? safe : name.Trim()).Append('\n');
        sb.Append("# count=").Append(entries.Count).Append('\n');
        foreach (var e in entries)
            sb.Append(e.Word).Append('\t').Append(e.Pinyin).Append('\t').Append(e.Initials).Append('\t').Append(e.Weight).Append('\n');
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return path;
    }

    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "cell";
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder();
        foreach (char c in name.Trim())
        {
            if (Array.IndexOf(invalid, c) >= 0 || c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|') continue;
            sb.Append(c);
        }
        string s = sb.ToString().Trim().TrimEnd('.');
        if (s.Length == 0) s = "cell";
        if (s.Length > 60) s = s[..60];
        return s;
    }
}