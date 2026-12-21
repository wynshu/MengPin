using System.Diagnostics;
using System.Text;
using LocalIME.Core;

namespace LocalIME.Tests;

internal static class Evaluation
{
    private static string TempUser(string tag)
    {
        string path = Path.Combine(Path.GetTempPath(), $"mengpin_eval_{tag}_user.tsv");
        try { if (File.Exists(path)) File.Delete(path); } catch { /* 忽略 */ }
        return path;
    }

    private static int Rank(IReadOnlyList<Candidate> list, string want)
    {
        for (int i = 0; i < list.Count; i++) if (list[i].Text == want) return i;
        return -1;
    }

    public static int Run(string dataDir)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string dictPath = Path.Combine(dataDir, "dict.tsv");
        if (!File.Exists(dictPath))
        {
            Console.WriteLine("找不到词库: " + dictPath);
            return 2;
        }

        var user = new UserDictionary(TempUser("main"));
        var dict = PinyinDictionary.Load(dictPath, user);
        var engine = new PinyinEngine(dict, user);
        int failures = 0;

        void Gate(string name, double actual, double required, string detail)
        {
            bool ok = actual >= required;
            if (!ok) failures++;
            Console.WriteLine($"  [{(ok ? "OK" : "FAIL")}] {name}: {detail}（阈值 {required:0.##}）");
        }

        // 1. 词典高频词 top3000（无上下文）
        var entries = new List<(string Word, string Pinyin, long Weight)>();
        foreach (var raw in File.ReadLines(dictPath, Encoding.UTF8))
        {
            if (raw.Length == 0 || raw[0] == '#') continue;
            var parts = raw.Split('\t');
            if (parts.Length < 4 || parts[0].Length < 2) continue;
            if (!long.TryParse(parts[3], out long weight)) continue;
            entries.Add((parts[0], parts[1], weight));
        }
        var test = entries.OrderByDescending(x => x.Weight).Take(3000).ToList();
        int hit1 = 0, hit3 = 0;
        foreach (var (word, py, _) in test)
        {
            engine.NoteCommitted("");
            var list = engine.Query(py);
            int idx = Rank(list, word);
            if (idx == 0) hit1++;
            if (idx >= 0 && idx < 3) hit3++;
        }
        Console.WriteLine("【1】词典高频词 top3000（无上下文）");
        Gate("top3000 top1", hit1 * 100.0 / test.Count, 95.0, $"{hit1}/{test.Count} = {hit1 * 100.0 / test.Count:F2}%");
        Gate("top3000 top3", hit3 * 100.0 / test.Count, 99.0, $"{hit3}/{test.Count} = {hit3 * 100.0 / test.Count:F2}%");

        // 2. 上下文歧义
        var cases = new (string Ctx, string Py, string Want)[]
        {
            ("我", "men", "们"), ("输入", "fa", "法"), ("上", "ban", "班"), ("写", "zuo", "作"),
            ("中", "guo", "国"), ("美", "guo", "国"), ("对", "yu", "于"), ("关", "yu", "于"),
            ("做", "shi", "事"), ("领", "dao", "导"), ("知", "dao", "道"), ("味", "dao", "道"),
            ("等", "dai", "待"), ("热", "ai", "爱"), ("可", "ai", "爱"), ("或", "zhe", "者"),
            ("记", "zhe", "者"), ("时", "hou", "候"), ("以", "hou", "后"), ("最", "hou", "后"),
            ("然", "hou", "后"), ("因", "wei", "为"), ("认", "wei", "为"), ("成", "wei", "为"),
            ("因", "ci", "此"), ("如", "ci", "此"), ("这", "yang", "样"), ("什", "me", "么"),
            ("怎", "me", "么"), ("但", "shi", "是"), ("主", "yao", "要"), ("需", "yao", "要"),
            ("重", "yao", "要"), ("没", "you", "有"), ("所", "you", "有"), ("朋", "you", "友"),
            ("认", "shi", "识"), ("老", "shi", "师"), ("教", "shi", "师"), ("因", "er", "而"),
            ("然", "er", "而"), ("的", "shi", "是")
        };
        int ctxHit = 0, ctxBefore = 0;
        foreach (var (ctx, py, want) in cases)
        {
            engine.NoteCommitted("");
            if (Rank(engine.Query(py), want) == 0) ctxBefore++;
            engine.NoteCommitted(ctx);
            if (Rank(engine.Query(py), want) == 0) ctxHit++;
        }
        Console.WriteLine("【2】上下文歧义 42 例");
        Gate("上下文 top1", ctxHit * 100.0 / cases.Length, 90.0, $"无上文 {ctxBefore}/{cases.Length}，有上文 {ctxHit}/{cases.Length}");

        // 3. 整句逐词输入（按实际上屏结果更新上文）
        var sentences = new (string Name, (string Py, string Want)[] Words)[]
        {
            ("他正在写作业", new[] { ("ta", "他"), ("zhengzai", "正在"), ("xie", "写"), ("zuo", "作"), ("ye", "业") }),
            ("我明天去上班", new[] { ("wo", "我"), ("mingtian", "明天"), ("qu", "去"), ("shang", "上"), ("ban", "班") }),
            ("我明天去学校上课", new[] { ("wo", "我"), ("mingtian", "明天"), ("qu", "去"), ("xuexiao", "学校"), ("shangke", "上课") }),
            ("我们晚上一起吃饭吧", new[] { ("women", "我们"), ("wanshang", "晚上"), ("yiqi", "一起"), ("chifan", "吃饭"), ("ba", "吧") }),
            ("这个功能很好用", new[] { ("zhege", "这个"), ("gongneng", "功能"), ("hen", "很"), ("haoyong", "好用") }),
            ("输入法的词库需要更新", new[] { ("shurufa", "输入法"), ("de", "的"), ("ciku", "词库"), ("xuyao", "需要"), ("gengxin", "更新") }),
            ("请告诉我你的电话号码", new[] { ("qing", "请"), ("gaosu", "告诉"), ("wo", "我"), ("nide", "你的"), ("dianhua", "电话"), ("haoma", "号码") }),
            ("你为什么不来参加", new[] { ("ni", "你"), ("weishenme", "为什么"), ("bu", "不"), ("lai", "来"), ("canjia", "参加") }),
            ("今天的天气真不错", new[] { ("jintian", "今天"), ("de", "的"), ("tianqi", "天气"), ("zhen", "真"), ("bucuo", "不错") }),
            ("我想买一台新电脑", new[] { ("wo", "我"), ("xiang", "想"), ("mai", "买"), ("yitai", "一台"), ("xin", "新"), ("diannao", "电脑") }),
            ("你先回家吃饭", new[] { ("ni", "你"), ("xian", "先"), ("hui", "回"), ("jia", "家"), ("chifan", "吃饭") }),
            ("老师让我们写作业", new[] { ("laoshi", "老师"), ("rang", "让"), ("women", "我们"), ("xie", "写"), ("zuo", "作"), ("ye", "业") }),
            ("他的工作很认真", new[] { ("ta", "他"), ("de", "的"), ("gongzuo", "工作"), ("hen", "很"), ("renzhen", "认真") }),
            ("请把门关上", new[] { ("qing", "请"), ("ba", "把"), ("men", "门"), ("guan", "关"), ("shang", "上") }),
            ("你说的话有道理", new[] { ("ni", "你"), ("shuode", "说的"), ("hua", "话"), ("you", "有"), ("daoli", "道理") })
        };
        int wordHit = 0, wordTotal = 0;
        foreach (var (_, words) in sentences)
        {
            engine.NoteCommitted("");
            foreach (var (py, want) in words)
            {
                var list = engine.Query(py);
                string chosen = list.Count > 0 ? list[0].Text : "";
                wordTotal++;
                if (chosen == want) wordHit++;
                engine.NoteCommitted(chosen);
            }
        }
        Console.WriteLine("【3】整句逐词输入");
        Gate("整句逐词 top1", wordHit * 100.0 / wordTotal, 90.0, $"{wordHit}/{wordTotal} = {wordHit * 100.0 / wordTotal:F1}%");

        // 4. 整句直接连拼
        var whole = new (string Py, string Want)[]
        {
            ("wozaichifan", "我在吃饭"), ("jintiantianqizhenhao", "今天天气真好"),
            ("xianhuijia", "先回家"), ("chifanba", "吃饭吧"), ("xiezuoye", "写作业"),
            ("zuozuoye", "做作业"), ("haoma", "号码"), ("nishishui", "你是谁")
        };
        int wholeHit = 0;
        engine.NoteCommitted("");
        foreach (var (py, want) in whole)
        {
            var list = engine.Query(py);
            if (list.Count > 0 && list[0].Text == want) wholeHit++;
            else Console.WriteLine($"    未命中 {py}: 期望 {want}，实际 {(list.Count > 0 ? list[0].Text : "(空)")}");
        }
        Console.WriteLine("【4】整句直接连拼");
        Gate("连拼首选", wholeHit * 100.0 / whole.Length, 87.5, $"{wholeHit}/{whole.Length}");

        // 5. 性能摘要（不设硬门槛，只打印）
        Console.WriteLine("【5】性能摘要（50 次平均，含缓存）");
        foreach (string input in new[] { "ni", "nihao", "zhongguo", "sjz", "nh", "jintiantianqizhenhao" })
        {
            engine.NoteCommitted("");
            var sw = Stopwatch.StartNew();
            int count = 0;
            for (int i = 0; i < 50; i++) count = engine.Query(input).Count;
            sw.Stop();
            Console.WriteLine($"  {input,-22} {count,4} 候选, {sw.Elapsed.TotalMilliseconds / 50.0:F2} ms/次");
        }

        Console.WriteLine($"评测失败项: {failures}");
        return failures == 0 ? 0 : 1;
    }
}
