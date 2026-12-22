using System.Text;

namespace LocalIME.Core;

public sealed class ImeSettings
{
    public const int MinCandidates = 5;
    public const int MaxCandidates = 9;

    // ---- 常用 ----
    public bool Traditional { get; set; } = false;      // 繁体输出
    public bool StartEnglish { get; set; } = false;     // 启动时默认英文
    public bool ShowStatusBar { get; set; } = true;     // 桌面悬浮状态栏
    public bool AutoStart { get; set; } = false;        // 开机自启动
    public bool Initials { get; set; } = true;          // 首字母简拼
    public bool Correction { get; set; } = true;        // 拼音纠错
    public bool Fuzzy { get; set; } = true;             // 模糊音
    public bool ChinesePunct { get; set; } = true;      // 中文标点
    public bool PunctPair { get; set; } = true;         // 标点自动配对

    // ---- 外观 ----
    public int CandidateCount { get; set; } = 5;        // 候选项数 5..9
    public bool FollowCaret { get; set; } = true;       // 候选窗跟随光标
    public bool SyllableSeparator { get; set; } = true; // 拼音按音节分隔
    public int SkinId { get; set; } = 0;                // 皮肤：0 粉紫、1 樱花、2 天蓝、3 薄荷、4 暗夜、5 橘橙

    // ---- 词库 ----
    public bool Learning { get; set; } = true;          // 用户词频学习

    // ---- 高级 ----
    public bool ShiftToggle { get; set; } = true;        // 轻按 Shift 切换中 / 英文
    public bool CommitRawOnToggle { get; set; } = true;  // 切换到英文时上屏已输入字符
    public bool CtrlDotPunct { get; set; } = true;       // Ctrl+句号 切换中英标点
    public bool Segment { get; set; } = true;            // 动态组词
    public bool Assoc { get; set; } = true;              // 词语联想
    public string Shuangpin { get; set; } = "";          // 双拼方案："" 全拼、mengpin 萌拼双拼（原生 TSF 版生效）

    public static ImeSettings Load(string path)
    {
        var s = new ImeSettings();
        try
        {
            if (!File.Exists(path)) return s;
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line[..eq].Trim().ToLowerInvariant();
                string rawVal = line[(eq + 1)..].Trim();
                bool val = rawVal is "1" or "true" or "on" or "yes";
                switch (key)
                {
                    case "fuzzy": s.Fuzzy = val; break;
                    case "assoc": s.Assoc = val; break;
                    case "segment": s.Segment = val; break;
                    case "correction": s.Correction = val; break;
                    case "syllable": s.SyllableSeparator = val; break;
                    case "punct": s.ChinesePunct = val; break;
                    case "learning": s.Learning = val; break;
                    case "statusbar": s.ShowStatusBar = val; break;
                    case "autostart": s.AutoStart = val; break;
                    case "traditional": s.Traditional = val; break;
                    case "startenglish": s.StartEnglish = val; break;
                    case "initials": s.Initials = val; break;
                    case "shifttoggle": s.ShiftToggle = val; break;
                    case "commitraw": s.CommitRawOnToggle = val; break;
                    case "ctrldot": s.CtrlDotPunct = val; break;
                    case "punctpair": s.PunctPair = val; break;
                    case "followcaret": s.FollowCaret = val; break;
                    case "shuangpin": s.Shuangpin = NormalizeShuangpin(rawVal); break;
                    case "skin":
                        if (int.TryParse(rawVal, out int skin)) s.SkinId = Math.Clamp(skin, 0, 5);
                        break;
                    case "count":
                        if (int.TryParse(rawVal, out int n)) s.CandidateCount = Math.Clamp(n, MinCandidates, MaxCandidates);
                        break;
                }
            }
        }
        catch
        {
        }
        return s;
    }

    public void ResetToDefaults()
    {
        var d = new ImeSettings();
        Fuzzy = d.Fuzzy;
        Assoc = d.Assoc;
        Segment = d.Segment;
        Correction = d.Correction;
        SyllableSeparator = d.SyllableSeparator;
        ChinesePunct = d.ChinesePunct;
        Learning = d.Learning;
        ShowStatusBar = d.ShowStatusBar;
        AutoStart = false;
        Traditional = d.Traditional;
        StartEnglish = d.StartEnglish;
        Initials = d.Initials;
        ShiftToggle = d.ShiftToggle;
        CommitRawOnToggle = d.CommitRawOnToggle;
        CtrlDotPunct = d.CtrlDotPunct;
        PunctPair = d.PunctPair;
        FollowCaret = d.FollowCaret;
        CandidateCount = d.CandidateCount;
        SkinId = d.SkinId;
        Shuangpin = d.Shuangpin;
    }

    private static string NormalizeShuangpin(string raw)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "mengpin":
            case "mp":
            case "meng":
                return "mengpin";
            default:
                return "";
        }
    }

    public void Save(string path)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 萌拼输入法设置（1 = 开，0 = 关；count = 候选项数 5~9）");
            sb.AppendLine($"fuzzy={(Fuzzy ? 1 : 0)}");
            sb.AppendLine($"assoc={(Assoc ? 1 : 0)}");
            sb.AppendLine($"segment={(Segment ? 1 : 0)}");
            sb.AppendLine($"correction={(Correction ? 1 : 0)}");
            sb.AppendLine($"syllable={(SyllableSeparator ? 1 : 0)}");
            sb.AppendLine($"punct={(ChinesePunct ? 1 : 0)}");
            sb.AppendLine($"learning={(Learning ? 1 : 0)}");
            sb.AppendLine($"statusbar={(ShowStatusBar ? 1 : 0)}");
            sb.AppendLine($"autostart={(AutoStart ? 1 : 0)}");
            sb.AppendLine($"traditional={(Traditional ? 1 : 0)}");
            sb.AppendLine($"startenglish={(StartEnglish ? 1 : 0)}");
            sb.AppendLine($"initials={(Initials ? 1 : 0)}");
            sb.AppendLine($"shifttoggle={(ShiftToggle ? 1 : 0)}");
            sb.AppendLine($"commitraw={(CommitRawOnToggle ? 1 : 0)}");
            sb.AppendLine($"ctrldot={(CtrlDotPunct ? 1 : 0)}");
            sb.AppendLine($"punctpair={(PunctPair ? 1 : 0)}");
            sb.AppendLine($"followcaret={(FollowCaret ? 1 : 0)}");
            sb.AppendLine($"shuangpin={(string.IsNullOrEmpty(Shuangpin) ? "off" : Shuangpin)}");
            sb.AppendLine($"skin={Math.Clamp(SkinId, 0, 5)}");
            sb.AppendLine($"count={Math.Clamp(CandidateCount, MinCandidates, MaxCandidates)}");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
        catch
        {
        }
    }
}