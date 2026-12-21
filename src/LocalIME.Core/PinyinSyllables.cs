namespace LocalIME.Core;

public static class PinyinSyllables
{
    private static readonly HashSet<string> Valid = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Prefixes = new(StringComparer.Ordinal); // 合法音节的非完整前缀

    static PinyinSyllables()
    {
        const string table =
            "a ai an ang ao e ei en eng er o ou " +
            "ba bai ban bang bao bei ben beng bi bian biao bie bin bing bo bu " +
            "pa pai pan pang pao pei pen peng pi pian piao pie pin ping po pou pu " +
            "ma mai man mang mao me mei men meng mi mian miao mie min ming miu mo mou mu " +
            "fa fan fang fei fen feng fo fou fu " +
            "da dai dan dang dao de dei den deng di dia dian diao die ding diu dong dou du duan dui dun duo " +
            "ta tai tan tang tao te teng ti tian tiao tie ting tong tou tu tuan tui tun tuo " +
            "na nai nan nang nao ne nei nen neng ni nian niang niao nie nin ning niu nong nou nu nuan nue nuo nv " +
            "la lai lan lang lao le lei leng li lia lian liang liao lie lin ling liu lo long lou lu luan lue lun luo lv " +
            "ga gai gan gang gao ge gei gen geng gong gou gu gua guai guan guang gui gun guo " +
            "ka kai kan kang kao ke kei ken keng kong kou ku kua kuai kuan kuang kui kun kuo " +
            "ha hai han hang hao he hei hen heng hong hou hu hua huai huan huang hui hun huo " +
            "ji jia jian jiang jiao jie jin jing jiong jiu ju juan jue jun " +
            "qi qia qian qiang qiao qie qin qing qiong qiu qu quan que qun " +
            "xi xia xian xiang xiao xie xin xing xiong xiu xu xuan xue xun " +
            "zha zhai zhan zhang zhao zhe zhei zhen zheng zhi zhong zhou zhu zhua zhuai zhuan zhuang zhui zhun zhuo " +
            "cha chai chan chang chao che chen cheng chi chong chou chu chua chuai chuan chuang chui chun chuo " +
            "sha shai shan shang shao she shei shen sheng shi shou shu shua shuai shuan shuang shui shun shuo " +
            "re ren reng ri rong rou ru rua ruan rui run ruo " +
            "za zai zan zang zao ze zei zen zeng zi zong zou zu zuan zui zun zuo " +
            "ca cai can cang cao ce cen ceng ci cong cou cu cuan cui cun cuo " +
            "sa sai san sang sao se sen seng si song sou su suan sui sun suo " +
            "ya yan yang yao ye yi yin ying yo yong you yu yuan yue yun " +
            "wa wai wan wang wei wen weng wo wu";
        foreach (var s in table.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            Valid.Add(s);
            for (int len = 1; len < s.Length; len++) Prefixes.Add(s[..len]);
        }
    }

    public static bool IsSyllable(string s) => s.Length >= 2 && Valid.Contains(s);

    public static List<string>? SplitSyllables(string input)
    {
        if (string.IsNullOrEmpty(input) || input.Length < 2) return null;
        for (int i = 0; i < input.Length; i++)
            if (input[i] < 'a' || input[i] > 'z') return null;

        int n = input.Length;
        const int Inf = int.MaxValue / 2;
        var dp = new int[n + 1];
        var prev = new int[n + 1];
        for (int i = 0; i <= n; i++) { dp[i] = Inf; prev[i] = -1; }
        dp[0] = 0;
        for (int i = 0; i < n; i++)
        {
            if (dp[i] >= Inf) continue;
            for (int len = 2; len <= 6 && i + len <= n; len++)
            {
                if (!Valid.Contains(input.Substring(i, len))) continue;
                int cost = dp[i] + 1;
                if (cost < dp[i + len]) { dp[i + len] = cost; prev[i + len] = i; }
            }
        }
        if (dp[n] >= Inf) return null;
        var parts = new List<string>();
        for (int cur = n; cur > 0; cur = prev[cur]) parts.Add(input[prev[cur]..cur]);
        parts.Reverse();
        return parts;
    }

    public static List<string[]> ParseCandidates(string input, bool allowTail, int maxResults = 12)
    {
        var results = new List<string[]>();
        if (string.IsNullOrEmpty(input)) return results;
        foreach (char c in input)
            if (c < 'a' || c > 'z') return results;

        var path = new List<string>();
        void Dfs(int pos)
        {
            if (results.Count >= maxResults) return;
            if (pos == input.Length)
            {
                if (path.Count > 0) results.Add(path.ToArray());
                return;
            }
            int maxLen = Math.Min(6, input.Length - pos);
            for (int len = 2; len <= maxLen; len++)
            {
                string seg = input.Substring(pos, len);
                if (!Valid.Contains(seg)) continue;
                path.Add(seg);
                Dfs(pos + len);
                path.RemoveAt(path.Count - 1);
                if (results.Count >= maxResults) return;
            }
            if (allowTail)
            {
                string tail = input[pos..];
                if (tail.Length >= 1 && tail.Length <= 5 && !Valid.Contains(tail) && Prefixes.Contains(tail))
                {
                    path.Add(tail);
                    results.Add(path.ToArray());
                    path.RemoveAt(path.Count - 1);
                }
            }
        }
        Dfs(0);
        return results;
    }

    public static string Separate(string input)
    {
        if (string.IsNullOrEmpty(input) || input.Length < 2) return input;
        for (int i = 0; i < input.Length; i++)
        {
            if (input[i] < 'a' || input[i] > 'z') return input;
        }

        int n = input.Length;
        const int Inf = int.MaxValue / 2;
        var dp = new int[n + 1];
        var prev = new int[n + 1];
        for (int i = 0; i <= n; i++) { dp[i] = Inf; prev[i] = -1; }
        dp[0] = 0;
        for (int i = 0; i < n; i++)
        {
            if (dp[i] >= Inf) continue;
            for (int len = 1; len <= 6 && i + len <= n; len++)
            {
                string seg = input.Substring(i, len);
                bool ok = len == 1 || Valid.Contains(seg);
                if (!ok) continue;
                int cost = dp[i] + (len == 1 ? 2 : 1);
                if (cost < dp[i + len]) { dp[i + len] = cost; prev[i + len] = i; }
            }
        }
        if (dp[n] >= Inf) return input;

        var parts = new List<string>();
        for (int cur = n; cur > 0; cur = prev[cur]) parts.Add(input[prev[cur]..cur]);
        parts.Reverse();

        int singles = 0;
        foreach (var p in parts) if (p.Length == 1) singles++;
        if (singles > 1) return input;

        return string.Join("'", parts);
    }
}