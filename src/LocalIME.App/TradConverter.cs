using System.Reflection;
using System.Text;

namespace LocalIME.App;

// 简→繁单字映射，数据来自 OpenCC 的 STCharacters.txt（Apache-2.0）。
internal static class TradConverter
{
    private static readonly Lazy<Dictionary<string, string>> Map = new(Load);

    public static bool IsAvailable => Map.Value.Count > 0;

    public static string Convert(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var map = Map.Value;
        if (map.Count == 0) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var r in text.EnumerateRunes())
        {
            string k = r.ToString();
            sb.Append(map.TryGetValue(k, out var t) ? t : k);
        }
        return sb.ToString();
    }

    private static Dictionary<string, string> Load()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("st.txt");
            if (stream == null) return map;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0 || line[0] == '#') continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0 || tab + 1 >= line.Length) continue;
                string from = line[..tab];
                string rest = line[(tab + 1)..].Trim();
                int sp = rest.IndexOf(' ');
                string to = sp < 0 ? rest : rest[..sp];
                if (to.Length > 0) map[from] = to;
            }
        }
        catch
        {
        }
        return map;
    }
}