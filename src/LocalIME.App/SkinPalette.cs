using System.Text.Json;

namespace LocalIME.App;

internal sealed record SkinPalette(
    int Id, string Name, Color BgFrom, Color BgTo, Color Border, Color Composition,
    Color Text, Color Number, Color Hint, Color Page, Color Hover,
    Color SelectionFrom, Color SelectionTo, Color PillFrom, Color PillTo)
{
    private static readonly SkinPalette[] Items = CreateDefaults();

    static SkinPalette()
    {
        LoadComponentOverrides();
    }

    public static IReadOnlyList<SkinPalette> All => Items;
    public static SkinPalette Get(int id) => Items[Math.Clamp(id, 0, Items.Length - 1)];

    private static Color C(string hex) => ColorTranslator.FromHtml(hex);

    private static SkinPalette[] CreateDefaults() =>
    [
        new(0, "动漫粉紫", C("#FFF3F9"), C("#F0ECFF"), C("#FF9AC6"), C("#7C3AED"),
            C("#4A2E63"), C("#E0459B"), C("#9678AA"), C("#B07CD8"), C("#FFE1EF"),
            C("#FF82B8"), C("#9B7BF0"), C("#FF7EB6"), C("#A78BFA")),
        new(1, "樱花粉", C("#FFF7F9"), C("#FFEAF1"), C("#F7A8B8"), C("#C84C6D"),
            C("#6E3040"), C("#E35D83"), C("#A67985"), C("#C9768D"), C("#FFE3EA"),
            C("#F48CA8"), C("#E783B5"), C("#F48CA8"), C("#E783B5")),
        new(2, "天空蓝", C("#F3FAFF"), C("#E8F0FF"), C("#8FC7F0"), C("#2563EB"),
            C("#27476A"), C("#2589D8"), C("#7390A9"), C("#6699CC"), C("#DDEFFF"),
            C("#64B5F6"), C("#818CF8"), C("#64B5F6"), C("#818CF8")),
        new(3, "薄荷绿", C("#F3FFF9"), C("#E9F8F1"), C("#86D3B0"), C("#168566"),
            C("#275B49"), C("#1B9C78"), C("#72998A"), C("#62A98E"), C("#DDF5E9"),
            C("#5BC99E"), C("#68B7A0"), C("#5BC99E"), C("#68B7A0")),
        new(4, "暗夜紫", C("#2E263D"), C("#221D31"), C("#8D70B8"), C("#D8B4FE"),
            C("#F4EEFF"), C("#F0A6D2"), C("#B7A6C8"), C("#C1A3DE"), C("#453655"),
            C("#9A6AC3"), C("#7456B5"), C("#B275CF"), C("#8064C5")),
        new(5, "橘子汽水", C("#FFF9F0"), C("#FFF0E2"), C("#F2B279"), C("#D96A23"),
            C("#6F4228"), C("#E27B36"), C("#AD8B73"), C("#C48B5C"), C("#FFE6CC"),
            C("#F2A65A"), C("#E8896A"), C("#F2A65A"), C("#E8896A")),
    ];

    private static void LoadComponentOverrides()
    {
        try
        {
            string dir = Path.Combine(AppPaths.FindComponentsDir(), "skins");
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.EnumerateFiles(dir, "*.json"))
            {
                var def = JsonSerializer.Deserialize<SkinDefinition>(File.ReadAllText(file));
                if (def == null || def.Id < 0 || def.Id >= Items.Length) continue;
                var old = Items[def.Id];
                var colors = def.Colors ?? new Dictionary<string, string>();
                Items[def.Id] = old with
                {
                    Name = string.IsNullOrWhiteSpace(def.Name) ? old.Name : def.Name,
                    BgFrom = ReadColor(colors, nameof(BgFrom), old.BgFrom),
                    BgTo = ReadColor(colors, nameof(BgTo), old.BgTo),
                    Border = ReadColor(colors, nameof(Border), old.Border),
                    Composition = ReadColor(colors, nameof(Composition), old.Composition),
                    Text = ReadColor(colors, nameof(Text), old.Text),
                    Number = ReadColor(colors, nameof(Number), old.Number),
                    Hint = ReadColor(colors, nameof(Hint), old.Hint),
                    Page = ReadColor(colors, nameof(Page), old.Page),
                    Hover = ReadColor(colors, nameof(Hover), old.Hover),
                    SelectionFrom = ReadColor(colors, nameof(SelectionFrom), old.SelectionFrom),
                    SelectionTo = ReadColor(colors, nameof(SelectionTo), old.SelectionTo),
                    PillFrom = ReadColor(colors, nameof(PillFrom), old.PillFrom),
                    PillTo = ReadColor(colors, nameof(PillTo), old.PillTo),
                };
            }
        }
        catch
        {
        }
    }

    private static Color ReadColor(Dictionary<string, string> colors, string key, Color fallback)
    {
        try { return colors.TryGetValue(key, out string? hex) ? C(hex) : fallback; }
        catch { return fallback; }
    }

    private sealed class SkinDefinition
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public Dictionary<string, string>? Colors { get; set; }
    }
}
