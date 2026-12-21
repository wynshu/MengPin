using System.Diagnostics;
using System.Text;
using LocalIME.Core;

Console.OutputEncoding = Encoding.UTF8;

if (args.Length >= 2 && args[0] == "assoc")
{
    // 调试用：dotnet run --project tests/LocalIME.Tests -- assoc 中国 我
    string da = Path.Combine(FindProjectRoot(), "MengPin", "data");
    var ua = new UserDictionary(Path.Combine(Path.GetTempPath(), "localime_query_user.tsv"));
    var dda = PinyinDictionary.Load(Path.Combine(da, "dict.tsv"), ua);
    var ea = new PinyinEngine(dda, ua);
    foreach (var q in args.Skip(1))
    {
        var l = ea.Associate(q);
        Console.WriteLine($"[{q}] → ({l.Count}) " + string.Join(" ", l.Take(20).Select(c => c.Text)));
    }
    return 0;
}

if (args.Length >= 3 && args[0] == "import")
{
    // 调试用：LocalIME.Tests import <dataDir> <a.scel | b.txt> ...
    // 把 .scel / 文本词表解析后存进 <dataDir>\cells\*.tsv（和设置窗口「导入细胞词库…」走同一套解析）
    string dd = args[1];
    string cdir = Path.Combine(dd, "cells");
    foreach (var path in args.Skip(2))
    {
        try
        {
            string title;
            List<CellEntry> entries;
            if (path.EndsWith(".scel", StringComparison.OrdinalIgnoreCase))
            {
                (title, entries) = CellDictionary.ParseScel(File.ReadAllBytes(path));
            }
            else
            {
                using var sr = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                entries = CellDictionary.ParseText(sr.ReadToEnd());
                title = Path.GetFileNameWithoutExtension(path);
            }
            if (entries.Count == 0) { Console.WriteLine($"[跳过] {path}: 0 条"); continue; }
            string saved = CellStore.Save(cdir, title, entries);
            Console.WriteLine($"[导入] {title}: {entries.Count} 条 → {Path.GetFileName(saved)}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[失败] {path}: {ex.Message}");
        }
    }
    return 0;
}

if (args.Length >= 2 && args[0] == "type")
{
    // 调试用：模拟逐键输入（走 Refresh 纠错流程）：LocalIME.Tests type zhonggguo nihhaoo
    string dt = Path.Combine(FindProjectRoot(), "MengPin", "data");
    var ut = new UserDictionary(Path.Combine(Path.GetTempPath(), "localime_query_user.tsv"));
    var dt2 = PinyinDictionary.Load(Path.Combine(dt, "dict.tsv"), ut);
    var et = new PinyinEngine(dt2, ut);
    foreach (var q in args.Skip(1))
    {
        et.Cancel();
        foreach (char ch in q) et.Append(ch);
        Console.WriteLine($"[type {q}] Display={et.DisplayBuffer} Corrected={et.CorrectedInput ?? "(无)"} Count={et.Candidates.Count} Top={string.Join(" ", et.Candidates.Take(5).Select(c => $"{c.Text}<{c.Source}>"))}");
        et.Cancel();
    }
    return 0;
}

if (args.Length >= 2 && args[0] == "seginit")
{
    // 调试用：LocalIME.Tests seginit nhsj wsmbzd
    string ds = Path.Combine(FindProjectRoot(), "MengPin", "data");
    var us = new UserDictionary(Path.Combine(Path.GetTempPath(), "localime_query_user.tsv"));
    var dseg = PinyinDictionary.Load(Path.Combine(ds, "dict.tsv"), us);
    var eseg = new PinyinEngine(dseg, us);
    var mi = typeof(PinyinEngine).GetMethod("SegmentCombineInitials", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    foreach (var q in args.Skip(1))
    {
        var r = (List<string>)mi.Invoke(eseg, new object[] { q, 40 })!;
        Console.WriteLine($"[seginit {q}] ({r.Count}) {string.Join(" ", r)}");
    }
    return 0;
}

if (args.Length >= 2 && args[0] == "query")
{
    // 调试用：dotnet run --project tests/LocalIME.Tests -- query nihao zhongguo ...（会带上 data\cells 里已导入的细胞词库）
    string dq = Path.Combine(FindProjectRoot(), "MengPin", "data");
    var uq = new UserDictionary(Path.Combine(Path.GetTempPath(), "localime_query_user.tsv"));
    var d = PinyinDictionary.Load(Path.Combine(dq, "dict.tsv"), uq, CellStore.LoadAll(Path.Combine(dq, "cells")));
    var eq = new PinyinEngine(d, uq);
    foreach (var q in args.Skip(1))
    {
        var l = eq.Query(q);
        Console.WriteLine($"[{q}] ({l.Count}) " + string.Join(" ", l.Take(60).Select((c, i) => $"{i + 1}.{c.Text}<{c.Source}>")));
    }
    return 0;
}

if (args.Length >= 2 && args[0] == "eval")
{
    return LocalIME.Tests.Evaluation.Run(args[1]);
}

string dataDir = args.Length > 0 ? args[0] : Path.Combine(FindProjectRoot(), "MengPin", "data");
string dictPath = Path.Combine(dataDir, "dict.tsv");
if (!File.Exists(dictPath))
{
    Console.WriteLine("找不到词库: " + dictPath);
    return 2;
}

string tmpUser = Path.Combine(Path.GetTempPath(), "localime_test_user_dict.tsv");
if (File.Exists(tmpUser)) File.Delete(tmpUser);

var sw = Stopwatch.StartNew();
var user = new UserDictionary(tmpUser);
var dict = PinyinDictionary.Load(dictPath, user);
sw.Stop();
Console.WriteLine($"加载词库: {dict.EntryCount} 条, 用时 {sw.ElapsedMilliseconds} ms");

var engine = new PinyinEngine(dict, user);
int pass = 0, fail = 0;

void Check(string input, string? top1 = null, string[]? topN = null, int n = 10)
{
    var list = engine.Query(input);
    string top = list.Count > 0 ? list[0].Text : "(空)";
    bool ok = true;
    var reasons = new List<string>();
    if (top1 != null && top != top1) { ok = false; reasons.Add($"top1={top} 期望 {top1}"); }
    if (topN != null)
    {
        bool found = false;
        for (int i = 0; i < Math.Min(n, list.Count); i++) if (list[i].Text == topN[0]) { found = true; break; }
        if (!found) { ok = false; reasons.Add($"前{n}未见 {topN[0]}"); }
    }
    if (ok) { pass++; Console.WriteLine($"  [OK] {input,-24} -> {string.Join(" ", list.Take(6).Select(c => c.Text))}"); }
    else { fail++; Console.WriteLine($"  [FAIL] {input,-24} -> {string.Join(" ", list.Take(8).Select(c => c.Text))}  ({string.Join("; ", reasons)})"); }
}

Console.WriteLine("\n== 基础用例 ==");
Check("nihao", top1: "你好");
Check("zhongguo", top1: "中国");
Check("shurufa", top1: "输入法");
Check("shijiazhuang", top1: "石家庄");
Check("ni", top1: "你");
Check("xianzai", top1: "现在");
Check("zhongguoren", top1: "中国人");
Check("nih", topN: new[] { "你好" }, n: 5);
Check("sjz", topN: new[] { "石家庄" }, n: 10);
Check("nh", top1: "你好");
Check("dy", top1: "抖音");
Check("dd", top1: "等等");
Check("ddeng", top1: "等等");
Check("bj", topN: new[] { "北京" }, n: 10);
Check("zg", topN: new[] { "中国" }, n: 10);
Check("nv", topN: new[] { "女" }, n: 10);
Check("lv", topN: new[] { "绿" }, n: 10);
Check("w", topN: new[] { "我" }, n: 10);
Check("xie", top1: "写");
Check("haoma", top1: "号码");

Console.WriteLine("\n== 长句分词 ==");
Check("wodediannao", top1: "我的电脑");
Check("woaibeijing", top1: "我爱北京");
Check("jintiantianqizhenhao", top1: "今天天气真好");
Check("woshiyigexuesheng", top1: "我是一个学生");
Check("wobuzhidao", top1: "我不知道");
Check("womenyiqiquchifan", top1: "我们一起去吃饭");

Console.WriteLine("\n== 智能纠错（相邻字母颠倒） ==");
{
    foreach (char c in "huanchegn") engine.Append(c);
    Console.WriteLine($"  输入 huanchegn → {engine.DisplayBuffer} | 候选: {string.Join(" ", engine.Candidates.Take(5).Select(c => c.Text))}");
    bool ok1 = engine.CorrectedInput == "huancheng" && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "换成";
    var fixedTop = engine.Commit(0);
    bool ok2 = fixedTop != null && fixedTop.Text == "换成" && engine.CorrectedInput == null;
    if (ok1 && ok2) { pass++; Console.WriteLine("  [OK] huanchegn 自动纠正为 huancheng，首选 换成，提交后状态清空"); }
    else { fail++; Console.WriteLine($"  [FAIL] 纠错结果: CorrectedInput={engine.CorrectedInput} 首选={fixedTop?.Text}"); }

    foreach (char c in "zzzzzz") engine.Append(c);
    bool ok3 = engine.Candidates.Count == 0 && engine.CorrectedInput == null;
    engine.Cancel();
    if (ok3) { pass++; Console.WriteLine("  [OK] zzzzzz 无候选且不误纠错"); }
    else { fail++; Console.WriteLine($"  [FAIL] zzzzzz 候选={engine.Candidates.Count} 纠错={engine.CorrectedInput}"); }

    // 学会“换成”后，再输 huanchegn（纠错）时它仍应排最前
    foreach (char c in "huanchegn") engine.Append(c);
    bool ok4 = engine.Candidates.Count > 0 && engine.Candidates[0].Text == "换成";
    engine.Cancel();
    if (ok4) { pass++; Console.WriteLine("  [OK] 纠错结果与用户词频学习协同正常"); }
    else { fail++; Console.WriteLine("  [FAIL] 纠错后首选不是已学会的 换成"); }

    // 混拼：首字母 + 全拼 → 动漫（且不再被“相邻对调”误纠成 mdan → 马蒂奥尼）
    foreach (char c in "dman") engine.Append(c);
    Console.WriteLine($"  输入 dman → {string.Join(" ", engine.Candidates.Take(5).Select(c => c.Text))}");
    bool ok5 = engine.CorrectedInput == null && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "动漫";
    var dmanTop = engine.Commit(0);
    if (ok5 && dmanTop?.Text == "动漫") { pass++; Console.WriteLine("  [OK] 混拼 dman → 动漫"); }
    else { fail++; Console.WriteLine($"  [FAIL] dman 首选={dmanTop?.Text} 纠错={engine.CorrectedInput}"); }

    foreach (char c in "zguo") engine.Append(c);
    bool ok6 = engine.Candidates.Count > 0 && engine.Candidates[0].Text == "中国";
    engine.Cancel();
    if (ok6) { pass++; Console.WriteLine("  [OK] 混拼 zguo → 中国"); }
    else { fail++; Console.WriteLine($"  [FAIL] zguo 候选: {string.Join(" ", engine.Candidates.Take(5).Select(c => c.Text))}"); }

    // 低质量“纠正”不再顶替：一个普通但错误的串不应被纠成生僻怪词
    foreach (char c in "qwert") engine.Append(c);
    bool ok7 = engine.CorrectedInput == null;
    engine.Cancel();
    if (ok7) { pass++; Console.WriteLine("  [OK] qwert 不被误纠错"); }
    else { fail++; Console.WriteLine($"  [FAIL] qwert 被纠成了 {engine.CorrectedInput}"); }
}

Console.WriteLine("\n== 模糊音（平翘舌 / 前后鼻音 / n-l / f-h） ==");
{
    var z = engine.Query("zongguo");
    bool ok = z.Count > 0 && z[0].Text == "中国" && z[0].Source == CandidateSource.Fuzzy;
    if (ok) { pass++; Console.WriteLine($"  [OK] zongguo(平舌) → {z[0].Text}<{z[0].Source}>"); }
    else { fail++; Console.WriteLine($"  [FAIL] zongguo 首选={z.FirstOrDefault()?.Text}<{z.FirstOrDefault()?.Source}>"); }

    var s = engine.Query("senme");
    ok = s.Count > 0 && s[0].Text == "什么";
    if (ok) { pass++; Console.WriteLine($"  [OK] senme(平舌) → {s[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] senme 首选={s.FirstOrDefault()?.Text}"); }

    var l = engine.Query("lanren");
    ok = l.Take(10).Any(c => c.Text == "男人" && c.Source == CandidateSource.Fuzzy);
    if (ok) { pass++; Console.WriteLine("  [OK] lanren(n→l) 前 10 内有 男人"); }
    else { fail++; Console.WriteLine($"  [FAIL] lanren 前 10: {string.Join(" ", l.Take(10).Select(c => c.Text))}"); }

    var l2 = engine.Query("nanren");
    ok = l2.Count > 0 && l2[0].Text == "男人";
    if (ok) { pass++; Console.WriteLine($"  [OK] nanren 正常首选 {l2[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] nanren 首选={l2.FirstOrDefault()?.Text}"); }

    // 短音节（单字）也要能摸到模糊音：zong → 总 宗 纵 踪 中 种 重 …  zi → 子 自 字 资 紫 只 知 …
    var sz = engine.Query("zong");
    ok = sz.Take(12).Any(c => c.Text == "中" && c.Source == CandidateSource.Fuzzy);
    if (ok) { pass++; Console.WriteLine($"  [OK] zong → {string.Join(" ", sz.Take(10).Select(c => c.Text))}"); }
    else { fail++; Console.WriteLine($"  [FAIL] zong 前 12 无 中<Fuzzy>: {string.Join(" ", sz.Take(12).Select(c => c.Text))}"); }

    var szi = engine.Query("zi");
    ok = szi.Take(12).Any(c => (c.Text == "只" || c.Text == "知") && c.Source == CandidateSource.Fuzzy);
    if (ok) { pass++; Console.WriteLine($"  [OK] zi → {string.Join(" ", szi.Take(10).Select(c => c.Text))}"); }
    else { fail++; Console.WriteLine($"  [FAIL] zi 前 12 无 只/知<Fuzzy>: {string.Join(" ", szi.Take(12).Select(c => c.Text))}"); }

    var sh = engine.Query("shi");
    ok = sh.Count >= 5 && sh[0].Text == "是" && sh[1].Text == "时" && sh[4].Text == "十";
    if (ok) { pass++; Console.WriteLine("  [OK] shi 精确单字顺序不变（是 时 事 实 十 …）"); }
    else { fail++; Console.WriteLine($"  [FAIL] shi 前 5: {string.Join(" ", sh.Take(5).Select(c => c.Text))}"); }

    var yl = engine.Query("yangle");
    int ps = engine.PageSize, keep = ps + ps / 2;
    ok = yl.Count > keep + 2 && yl.Count <= keep + 36 && yl[0].Text == "养了" &&
         yl.Take(keep).All(c => c.Text.Length != 1) &&
         yl[keep].Text == "养" && yl[keep + 1].Text == "样" && yl[keep + 2].Text == "阳" &&
         yl[keep].Source == CandidateSource.SingleChar;
    if (ok) { pass++; Console.WriteLine($"  [OK] yangle 词组截到一页半，后面补首音节单字：{string.Join(" ", yl.Skip(keep).Take(5).Select(c => c.Text))}"); }
    else { fail++; Console.WriteLine($"  [FAIL] yangle 单字补充异常：{string.Join(" ", yl.Take(keep + 5).Select(c => $"{c.Text}<{c.Source}>"))}"); }

    // 点击顶部拼音的音节：候选切到该音节单字，选字后剩余拼音继续组合
    {
        var eSyl = new PinyinEngine(dict, user);
        foreach (char c in "yangle") eSyl.Append(c);
        var spans = eSyl.HeaderSyllables();
        bool spanOk = spans.Count == 2 && spans[0] == (0, 4) && spans[1] == (5, 2);
        if (spanOk) { pass++; Console.WriteLine("  [OK] yang'le 顶部音节点选区间"); }
        else { fail++; Console.WriteLine($"  [FAIL] 顶部音节点选区间：{string.Join(" ", spans.Select(s => s.ToString()))}"); }

        bool focusOk = eSyl.FocusSyllable(0) && eSyl.HasSyllableFocus && eSyl.FocusedSyllable == 0 &&
                       eSyl.Candidates.Count >= 3 && eSyl.Candidates[0].Text == "养" &&
                       eSyl.Candidates[0].Source == CandidateSource.SingleChar &&
                       eSyl.Candidates.All(c => c.Text.Length == 1);
        if (focusOk) { pass++; Console.WriteLine("  [OK] 点选 yang 音节显示单字候选"); }
        else { fail++; Console.WriteLine("  [FAIL] 点选 yang 音节候选异常"); }

        var eLe = new PinyinEngine(dict, user);
        eLe.Append('l'); eLe.Append('e');
        string topLe = eLe.Candidates.Count > 0 ? eLe.Candidates[0].Text : "";
        bool pickOk = false;
        if (focusOk)
        {
            bool full = eSyl.Commit(0) != null;
            bool kept = !full && eSyl.IsComposing && eSyl.Buffer == "le" && eSyl.Candidates.Count > 0;
            if (kept)
            {
                var rest = eSyl.Commit(0);
                pickOk = rest != null && rest.Text == "养" + topLe;
            }
        }
        if (pickOk) { pass++; Console.WriteLine("  [OK] 点选 yang 的单字后剩余 le 继续组合"); }
        else { fail++; Console.WriteLine("  [FAIL] 点选音节后提交异常"); }

        var eEsc = new PinyinEngine(dict, user);
        foreach (char c in "yangle") eEsc.Append(c);
        bool endOk = eEsc.FocusSyllable(0) && eEsc.HasSyllableFocus;
        if (endOk)
        {
            eEsc.EndSyllableFocus();
            endOk = !eEsc.HasSyllableFocus && eEsc.FocusedSyllable == -1 &&
                    eEsc.Candidates.Count > 0 && eEsc.Candidates[0].Text == "养了";
        }
        if (endOk) { pass++; Console.WriteLine("  [OK] Esc 退出音节点选恢复整词候选"); }
        else { fail++; Console.WriteLine("  [FAIL] 退出音节点选异常"); }

        var eTail = new PinyinEngine(dict, user);
        foreach (char c in "yangle") eTail.Append(c);
        var tailOut = eTail.FocusSyllable(1) && eTail.Candidates.Count > 0 ? eTail.Commit(0) : null;
        bool tailOk = tailOut != null && tailOut.Text == "养" + topLe && !eTail.IsComposing;
        if (tailOk) { pass++; Console.WriteLine($"  [OK] 点选末尾音节直接提交 {tailOut!.Text}"); }
        else { fail++; Console.WriteLine("  [FAIL] 点选末尾音节提交异常"); }
    }

    // 翻页和移动高亮不循环：第一页向前仍停第一页，末页向后仍停末页
    var eNav = new PinyinEngine(dict, user, new ImeSettings { CandidateCount = 5 });
    foreach (char c in "ni") eNav.Append(c);
    int navPages = eNav.PageCount;
    eNav.MovePage(-1);
    bool navOk = eNav.Page == 0 && eNav.SelectedIndex == 0;
    for (int k = 0; k < navPages + 2; k++) eNav.MovePage(+1);
    navOk = navOk && navPages > 1 && eNav.Page == navPages - 1;
    eNav.MovePage(+1);
    navOk = navOk && eNav.Page == navPages - 1;
    var eNav2 = new PinyinEngine(dict, user, new ImeSettings { CandidateCount = 5 });
    foreach (char c in "ni") eNav2.Append(c);
    int navCount = eNav2.Candidates.Count;
    eNav2.MoveSelection(-1);
    navOk = navOk && eNav2.SelectedIndex == 0;
    for (int k = 0; k < navCount + 2; k++) eNav2.MoveSelection(+1);
    navOk = navOk && eNav2.SelectedIndex == navCount - 1;
    eNav2.MoveSelection(+1);
    navOk = navOk && eNav2.SelectedIndex == navCount - 1;
    if (navOk) { pass++; Console.WriteLine($"  [OK] 翻页/移动高亮不循环（{navPages} 页，{navCount} 个候选）"); }
    else { fail++; Console.WriteLine($"  [FAIL] 翻页/高亮仍有循环：page={eNav.Page}/{navPages - 1} sel={eNav2.SelectedIndex}/{navCount - 1}"); }
}

Console.WriteLine("\n== 模糊音补全（整词归一：平翘舌 / 前后鼻音 / n-l / f-h） ==");
{
    void Fuzzy(string input, string expect, bool top1)
    {
        var r = engine.Query(input);
        bool ok = top1 ? (r.Count > 0 && r[0].Text == expect && r[0].Source == CandidateSource.Fuzzy)
                       : r.Take(10).Any(c => c.Text == expect && c.Source == CandidateSource.Fuzzy);
        if (ok) { pass++; Console.WriteLine($"  [OK] {input} → {string.Join(" ", r.Take(4).Select(c => $"{c.Text}<{c.Source}>"))}"); }
        else { fail++; Console.WriteLine($"  [FAIL] {input} 期望{(top1 ? "首选" : "前10")} {expect}<Fuzzy>，实际 {string.Join(" ", r.Take(6).Select(c => $"{c.Text}<{c.Source}>"))}"); }
    }
    Fuzzy("pinguo", "苹果", true);   // f? 不，pinyin 精确 ping guo，模糊音 en/eng、in/ing
    Fuzzy("yingai", "应该", true);   // ying gai → yin gai（后鼻音）
    Fuzzy("longyi", "容易", true);   // rong yi（n/r → l 反过来：l → r/n）
    Fuzzy("fangse", "黄色", true);   // huang se → fang se（h ↔ f）
    Fuzzy("zongguo", "中国", true);
    var zg = engine.Query("zongguo");
    bool ok2 = zg.Count > 1 && zg[1].Text == "种过";
    if (ok2) { pass++; Console.WriteLine("  [OK] zongguo 后续模糊音候选仍然保留"); }
    else { fail++; Console.WriteLine($"  [FAIL] zongguo 第 2 名: {zg.Skip(1).FirstOrDefault()?.Text}"); }
    // 精确词不该被模糊音随便顶掉：zong 首选仍是 总<Exact>，shi 前五是 是 时 事 实 十
    var zz = engine.Query("zong");
    var sh2 = engine.Query("shi");
    bool ok3 = zz.Count > 0 && zz[0].Text == "总" && zz[0].Source == CandidateSource.Exact
               && sh2.Count >= 5 && sh2[0].Text == "是" && sh2[1].Text == "时" && sh2[2].Text == "事" && sh2[3].Text == "实" && sh2[4].Text == "十";
    if (ok3) { pass++; Console.WriteLine("  [OK] 精确词优先：zong 首选 总<Exact>，shi 前五不变"); }
    else { fail++; Console.WriteLine($"  [FAIL] zong 首选={zz.FirstOrDefault()?.Text}<{zz.FirstOrDefault()?.Source}> shi={string.Join(" ", sh2.Take(5).Select(c => c.Text))}"); }
}

Console.WriteLine("\n== 智能纠错（连续重复字母折叠） ==");
{
    foreach (char c in "zhonggguo") engine.Append(c);
    bool ok1 = engine.CorrectedInput == "zhongguo" && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "中国";
    Console.WriteLine($"  zhonggguo → {engine.DisplayBuffer} | 候选: {string.Join(" ", engine.Candidates.Take(3).Select(c => c.Text))}");
    engine.Cancel();
    if (ok1) { pass++; Console.WriteLine("  [OK] zhonggguo 折叠为 zhongguo，首选 中国"); }
    else { fail++; Console.WriteLine("  [FAIL] zhonggguo 折叠纠错失败"); }

    foreach (char c in "nihhaoo") engine.Append(c);
    bool ok2 = engine.CorrectedInput == "nihao" && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "你好";
    Console.WriteLine($"  nihhaoo → {engine.DisplayBuffer} | 候选: {string.Join(" ", engine.Candidates.Take(3).Select(c => c.Text))}");
    engine.Cancel();
    if (ok2) { pass++; Console.WriteLine("  [OK] nihhaoo 折叠为 nihao，首选 你好"); }
    else { fail++; Console.WriteLine("  [FAIL] nihhaoo 折叠纠错失败"); }

    // 双字母本来正确的词（如“拼音”pinyin 里的两个相邻 i 不算重复多按）不被误折叠
    foreach (char c in "pinyin") engine.Append(c);
    bool ok3 = engine.CorrectedInput == null && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "拼音";
    engine.Cancel();
    if (ok3) { pass++; Console.WriteLine("  [OK] pinyin 正常输入不触发折叠纠错"); }
    else { fail++; Console.WriteLine($"  [FAIL] pinyin CorrectedInput={engine.CorrectedInput} 首选={engine.Candidates.FirstOrDefault()?.Text}"); }

    foreach (char c in "ddeng") engine.Append(c);
    bool ok4 = engine.CorrectedInput == null && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "等等";
    Console.WriteLine($"  ddeng → {engine.DisplayBuffer} | 候选: {string.Join(" ", engine.Candidates.Take(3).Select(c => c.Text))}");
    engine.Cancel();
    if (ok4) { pass++; Console.WriteLine("  [OK] ddeng 混拼首选等等，且不触发误纠错"); }
    else { fail++; Console.WriteLine("  [FAIL] ddeng 未正确识别等等"); }
}

Console.WriteLine("\n== 智能纠错（漏字 / 多字 / 重复字母写错） ==");
{
    engine.NoteCommitted("");
    foreach (char c in "zhonguo") engine.Append(c);
    bool ok1 = engine.CorrectedInput == "zhongguo" && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "中国";
    engine.Cancel();
    if (ok1) { pass++; Console.WriteLine("  [OK] zhonguo 漏打 g → 纠正为 zhongguo，首选 中国"); }
    else { fail++; Console.WriteLine($"  [FAIL] zhonguo 纠错={engine.CorrectedInput}"); }

    foreach (char c in "zhonnguo") engine.Append(c);
    bool ok2 = engine.CorrectedInput == "zhongguo" && engine.Candidates.Count > 0 && engine.Candidates[0].Text == "中国";
    Console.WriteLine($"  zhonnguo → {engine.DisplayBuffer} | 候选: {string.Join(" ", engine.Candidates.Take(3).Select(c => c.Text))}");
    engine.Cancel();
    if (ok2) { pass++; Console.WriteLine("  [OK] zhonnguo 重复字母写错 → 纠正为 zhongguo，首选 中国"); }
    else { fail++; Console.WriteLine($"  [FAIL] zhonnguo 纠错={engine.CorrectedInput}"); }

    foreach (char c in "qwert") engine.Append(c);
    bool ok3 = engine.CorrectedInput == null && engine.Candidates.Count == 0;
    engine.Cancel();
    if (ok3) { pass++; Console.WriteLine("  [OK] qwert 仍不被漏字/多字纠错误伤"); }
    else { fail++; Console.WriteLine($"  [FAIL] qwert 被纠成 {engine.CorrectedInput}"); }
}

Console.WriteLine("\n== 首字母简拼（整句组合更全） ==");
{
    var nhsj = engine.Query("nhsj");
    bool ok1 = nhsj.Take(40).Any(c => c.Text == "你好世界");
    if (ok1) { pass++; Console.WriteLine($"  [OK] nhsj 前 40 内有 你好世界（第 {nhsj.FindIndex(c => c.Text == "你好世界") + 1} 位）"); }
    else { fail++; Console.WriteLine($"  [FAIL] nhsj 前 40 无 你好世界: {string.Join(" ", nhsj.Take(15).Select(c => c.Text))}"); }

    var wsm = engine.Query("wsmbzd");
    bool ok2 = wsm.Count > 0 && wsm[0].Text == "为什么不知道";
    var bj = engine.Query("bjdx");
    bool ok3 = bj.Count > 0 && bj[0].Text == "北京大学";
    var zgrm = engine.Query("zgrmdx");
    bool ok4 = zgrm.Count > 0 && zgrm[0].Text == "中国人民大学";
    var nhya = engine.Query("nhya");
    bool ok5 = nhya.Count > 0 && nhya[0].Text == "你好呀";
    var dman2 = engine.Query("dman");
    bool ok6 = dman2.Count > 0 && dman2[0].Text == "动漫";
    if (ok2 && ok3 && ok4 && ok5 && ok6) { pass++; Console.WriteLine("  [OK] wsmbzd→为什么不知道 / bjdx→北京大学 / zgrmdx→中国人民大学 / nhya→你好呀 / dman→动漫 保持不变"); }
    else { fail++; Console.WriteLine($"  [FAIL] 简拼回归: wsmbzd={wsm.FirstOrDefault()?.Text} bjdx={bj.FirstOrDefault()?.Text} zgrmdx={zgrm.FirstOrDefault()?.Text} nhya={nhya.FirstOrDefault()?.Text} dman={dman2.FirstOrDefault()?.Text}"); }

    var xswl = engine.Query("xswl");
    bool ok7 = xswl.Take(10).Any(c => c.Text == "笑死我了");
    if (ok7) { pass++; Console.WriteLine($"  [OK] xswl 前 10 内有 笑死我了（{string.Join(" ", xswl.Take(4).Select(c => c.Text))}）"); }
    else { fail++; Console.WriteLine($"  [FAIL] xswl 前 10 无 笑死我了: {string.Join(" ", xswl.Take(8).Select(c => c.Text))}"); }
}

Console.WriteLine("\n== 细胞词库（.scel 解析 / 文本词表 / 存储 / 并入词库） ==");
{
    string projRoot = FindProjectRoot();
    // 测试用 .scel 由 CreateScelSample() 现场生成，只含两个测试词，不分发任何第三方词库文件
    var parsed = CellDictionary.ParseScel(CreateScelSample());
    bool ok = parsed.Title == "MengPin格式测试" && parsed.Entries.Count == 2
              && parsed.Entries.Any(e => e.Word == "五条悟" && e.Pinyin == "wutiaowu")
              && parsed.Entries.Any(e => e.Word == "土间埋" && e.Pinyin == "tujianmai");
    if (ok) { pass++; Console.WriteLine($"  [OK] ParseScel: 标题「{parsed.Title}」 {parsed.Entries.Count} 条（自生成测试样本）"); }
    else { fail++; Console.WriteLine($"  [FAIL] ParseScel: 标题「{parsed.Title}」 {parsed.Entries.Count} 条"); }

    // ParseText：注释/无拼音行跳过，Tab 与逗号分隔、列顺序可换（词在前或拼音在前）、可选权重列
    var txt2 = CellDictionary.ParseText("# 注释\nwutiaowu\t五条悟\t50000\ntujianmai,土间埋\n只有词\n");
    ok = txt2.Count == 2
         && txt2.Any(e => e.Word == "五条悟" && e.Pinyin == "wutiaowu" && e.Initials == "wtw" && e.Weight == 50000)
         && txt2.Any(e => e.Word == "土间埋" && e.Pinyin == "tujianmai" && e.Initials == "tjm" && e.Weight == CellDictionary.DefaultWeight);
    if (ok) { pass++; Console.WriteLine("  [OK] ParseText: 列序可换、Tab/逗号分隔、权重列、注释行都解析正确"); }
    else { fail++; Console.WriteLine($"  [FAIL] ParseText 解析异常: {string.Join(" | ", txt2.Select(e => $"{e.Word}/{e.Pinyin}/{e.Initials}/{e.Weight}"))}"); }

    // CellStore.Save / List / LoadAll roundtrip（用临时目录，不动正式 data\cells）
    string tmpCells = Path.Combine(Path.GetTempPath(), "mengpin_cells_test_" + Environment.ProcessId);
    try { if (Directory.Exists(tmpCells)) Directory.Delete(tmpCells, true); } catch { /* 忽略 */ }
    string p1 = CellStore.Save(tmpCells, "测试词库A", txt2);
    var listed = CellStore.List(tmpCells);
    var loaded = CellStore.LoadAll(tmpCells);
    ok = File.Exists(p1) && listed.Count == 1 && listed[0].Name == "测试词库A" && listed[0].Count == 2 && loaded.Count == 2 && CellStore.TotalCount(tmpCells) == 2;
    if (ok) { pass++; Console.WriteLine("  [OK] CellStore.Save/List/LoadAll 往返一致"); }
    else { fail++; Console.WriteLine($"  [FAIL] CellStore 往返: listed={listed.Count} loaded={loaded.Count}"); }
    try { Directory.Delete(tmpCells, true); } catch { /* 忽略 */ }

    // 正式 data\cells：项目自行整理的动漫词表，不含第三方商业输入法词库
    string cellsDir = Path.Combine(projRoot, "MengPin", "data", "cells");
    var cellInfos = CellStore.List(cellsDir);
    var cellEntries = CellStore.LoadAll(cellsDir);
    ok = cellInfos.Count == 1 && cellEntries.Count == 293
         && cellEntries.Any(e => e.Word == "五条悟") && cellEntries.Any(e => e.Word == "土间埋");
    if (ok) { pass++; Console.WriteLine($"  [OK] data\\cells: {cellInfos.Count} 个项目词库、{cellEntries.Count} 条"); }
    else { fail++; Console.WriteLine($"  [FAIL] data\\cells: {cellInfos.Count} 个词库、{cellEntries.Count} 条（期望 1 个、293 条）"); }

    // 并入词库：动漫词能查到；AddEntries 新增词条后声母/全拼立即可查
    var udCell = new UserDictionary(Path.Combine(Path.GetTempPath(), "mengpin_cells_user.tsv"));
    try { File.Delete(udCell.FilePath); } catch { /* 忽略 */ }
    var dCell = PinyinDictionary.Load(dictPath, udCell, cellEntries);
    var eCell = new PinyinEngine(dCell, udCell, new ImeSettings());
    var qWtw = eCell.Query("wutiaowu");
    var qTjm = eCell.Query("tujianmai");
    var qTjm2 = eCell.Query("tjm");
    ok = qWtw.Count > 0 && qWtw[0].Text == "五条悟"
         && qTjm.Take(10).Any(c => c.Text == "土间埋")
         && qTjm2.Take(30).Any(c => c.Text == "土间埋");
    if (ok) { pass++; Console.WriteLine($"  [OK] 细胞词库生效：wutiaowu→{qWtw[0].Text}，tujianmai 前 10 / tjm 前 30 内有 土间埋"); }
    else { fail++; Console.WriteLine($"  [FAIL] 细胞词库未生效: wutiaowu={qWtw.FirstOrDefault()?.Text} tujianmai={(qTjm.Count > 0 ? qTjm[0].Text : "(空)")} tjm={(qTjm2.Count > 0 ? string.Join(" ", qTjm2.Take(6).Select(c => c.Text)) : "(空)")}"); }

    // 热加载：AddEntries 新加一个词，全拼和声母都能立刻查到
    dCell.AddEntries(new[] { new CellEntry("测试新词", "ceshixinci", "csxc", 50_000) });
    var qLs = eCell.Query("ceshixinci");
    var qLs2 = eCell.Query("csxc");
    ok = qLs.Count > 0 && qLs[0].Text == "测试新词" && qLs2.Take(10).Any(c => c.Text == "测试新词");
    if (ok) { pass++; Console.WriteLine("  [OK] AddEntries 热加载：ceshixinci / csxc 立即出 测试新词"); }
    else { fail++; Console.WriteLine($"  [FAIL] AddEntries 热加载失败: ceshixinci={qLs.FirstOrDefault()?.Text} csxc={(qLs2.Count > 0 ? string.Join(" ", qLs2.Take(5).Select(c => c.Text)) : "(空)")}"); }
}

Console.WriteLine("\n== 拼音音节分隔（候选窗拼音行显示） ==");
{
    var cases = new (string In, string Want)[]
    {
        ("zhongguo", "zhong'guo"),
        ("wobuzhidao", "wo'bu'zhi'dao"),
        ("nihao", "ni'hao"),
        ("zongguo", "zong'guo"),
        ("zguo", "z'guo"),
        ("dman", "d'man"),
    };
    foreach (var (inp, want) in cases)
    {
        var got = LocalIME.Core.PinyinSyllables.Separate(inp);
        if (got == want) { pass++; Console.WriteLine($"  [OK] {inp} → {got}"); }
        else { fail++; Console.WriteLine($"  [FAIL] {inp} → {got}，期望 {want}"); }
    }
    // 整串全是单个声母（简拼输入 hfk / wsmbzd）不动，免得满屏撇号反而看不懂
    foreach (var raw in new[] { "wsmbzd", "hfk", "sjz" })
    {
        var got = LocalIME.Core.PinyinSyllables.Separate(raw);
        if (got == raw) { pass++; Console.WriteLine($"  [OK] {raw} 原样 → {got}"); }
        else { fail++; Console.WriteLine($"  [FAIL] {raw} → {got}，期望原样"); }
    }

    // 引擎的显示串应带音节分隔
    engine.Append('z'); engine.Append('h'); engine.Append('o'); engine.Append('n'); engine.Append('g');
    var disp = engine.DisplayBuffer;
    engine.Cancel();
    if (disp == "zhong") { pass++; Console.WriteLine($"  [OK] DisplayBuffer(zhong) = {disp}"); }
    else { fail++; Console.WriteLine($"  [FAIL] DisplayBuffer(zhong) = {disp}，期望 zhong"); }
}

Console.WriteLine("\n== 整句分词质量（词频 + 相邻成词加成 + 简拼夹全拼） ==");
{
    var a = engine.Query("nishishui");
    bool ok = a.Count > 0 && a[0].Text == "你是谁";
    if (ok) { pass++; Console.WriteLine($"  [OK] nishishui → {a[0].Text}（旧版会错成“你是水”）"); }
    else { fail++; Console.WriteLine($"  [FAIL] nishishui 首选={a.FirstOrDefault()?.Text}，期望 你是谁"); }

    var b = engine.Query("wsmbuzhidao");
    ok = b.Count > 0 && b[0].Text == "为什么不知道";
    if (ok) { pass++; Console.WriteLine($"  [OK] wsmbuzhidao（简拼+全拼）→ {b[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] wsmbuzhidao 首选={b.FirstOrDefault()?.Text}，期望 为什么不知道"); }

    var c = engine.Query("tashuodehenyoudaoli");
    ok = c.Count > 0 && c[0].Text is "他说得很有道理" or "她说的很有道理" or "他说的很有道理" or "她说得很有道理";
    if (ok) { pass++; Console.WriteLine($"  [OK] tashuodehenyoudaoli → {c[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] tashuodehenyoudaoli 首选={c.FirstOrDefault()?.Text}"); }

    var d = engine.Query("wozaichifan");
    ok = d.Count > 0 && d[0].Text == "我在吃饭";
    if (ok) { pass++; Console.WriteLine($"  [OK] wozaichifan → {d[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] wozaichifan 首选={d.FirstOrDefault()?.Text}"); }

    var e = engine.Query("buzhidaozenmeshuo");
    ok = e.Count > 0 && e[0].Text == "不知道怎么说";
    if (ok) { pass++; Console.WriteLine($"  [OK] buzhidaozenmeshuo → {e[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] buzhidaozenmeshuo 首选={e.FirstOrDefault()?.Text}"); }

    var f = engine.Query("wodediannao");
    ok = f.Count > 0 && f[0].Text == "我的电脑" && f[0].Source == CandidateSource.Exact;
    if (ok) { pass++; Console.WriteLine($"  [OK] wodediannao 仍优先精确词 {f[0].Text}<{f[0].Source}>"); }
    else { fail++; Console.WriteLine($"  [FAIL] wodediannao 首选={f.FirstOrDefault()?.Text}<{f.FirstOrDefault()?.Source}>"); }
}

Console.WriteLine("\n== 简拼整句（一长串声母首字母自动切词） ==");
{
    var a = engine.Query("wsmbzd");
    bool ok = a.Count > 0 && a[0].Text == "为什么不知道";
    if (ok) { pass++; Console.WriteLine($"  [OK] wsmbzd → {a[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] wsmbzd 首选={a.FirstOrDefault()?.Text} 候选: {string.Join(" ", a.Take(5).Select(c => c.Text))}"); }

    var b = engine.Query("qwert");
    ok = b.Count == 0;
    if (ok) { pass++; Console.WriteLine("  [OK] qwert 不被拆成乱码整句"); }
    else { fail++; Console.WriteLine($"  [FAIL] qwert 候选: {string.Join(" ", b.Take(5).Select(c => c.Text))}"); }

    var c = engine.Query("dman");
    ok = c.Count > 0 && c[0].Text == "动漫";
    if (ok) { pass++; Console.WriteLine("  [OK] dman 仍首选 动漫（没被简拼整句抢走）"); }
    else { fail++; Console.WriteLine($"  [FAIL] dman 首选={c.FirstOrDefault()?.Text}"); }

    var d = engine.Query("nhya");
    ok = d.Count > 0 && d[0].Text == "你好呀";
    if (ok) { pass++; Console.WriteLine($"  [OK] nhya → {d[0].Text}"); }
    else { fail++; Console.WriteLine($"  [FAIL] nhya 首选={d.FirstOrDefault()?.Text}"); }
}

Console.WriteLine("\n== 联想词（提交后以该词开头的常用后续词） ==");
{
    var a = engine.Associate("中国", 20);
    bool ok = a.Count > 0 && a.All(c => c.Text.StartsWith("中国") && c.Text.Length > 2 && c.Source == CandidateSource.Assoc);
    if (ok) { pass++; Console.WriteLine($"  [OK] 中国 → {string.Join(" ", a.Take(5).Select(c => c.Text))}"); }
    else { fail++; Console.WriteLine($"  [FAIL] 中国 联想: {string.Join(" ", a.Take(5).Select(c => c.Text))}"); }

    var b = engine.Associate("我", 20);
    ok = b.Count > 0 && b.Any(c => c.Text == "我们");
    if (ok) { pass++; Console.WriteLine($"  [OK] 我 → {string.Join(" ", b.Take(6).Select(c => c.Text))}"); }
    else { fail++; Console.WriteLine($"  [FAIL] 我 联想: {string.Join(" ", b.Take(6).Select(c => c.Text))}"); }

    var c = engine.Associate("这个界面没有动漫风格", 20);
    ok = c.Count == 0;
    if (ok) { pass++; Console.WriteLine("  [OK] 很长的词不再联想（返回空）"); }
    else { fail++; Console.WriteLine($"  [FAIL] 长词联想: {string.Join(" ", c.Take(5).Select(x => x.Text))}"); }
}

Console.WriteLine("\n== 用户词频学习 ==");
var listBefore = engine.Query("nihao");
if (listBefore.Count >= 3)
{
    var target = listBefore[2];
    engine.Append('n'); engine.Append('i'); engine.Append('h'); engine.Append('a'); engine.Append('o');
    var chosen = engine.Commit(2);
    Console.WriteLine($"  本次选词: {chosen?.Text} (原第3候选)");
    engine.Cancel();
    var after = engine.Query("nihao");
    bool ok = after.Count > 0 && after[0].Text == target.Text;
    if (ok) { pass++; Console.WriteLine($"  [OK] 学习后 {target.Text} 升到第 1 位"); }
    else { fail++; Console.WriteLine($"  [FAIL] 学习后首位是 {after[0].Text}, 期望 {target.Text}"); }

    // 重新加载用户词库，验证持久化
    var user2 = new UserDictionary(tmpUser);
    var dict2 = PinyinDictionary.Load(dictPath, user2);
    var engine2 = new PinyinEngine(dict2, user2);
    var reloaded = engine2.Query("nihao");
    if (reloaded.Count > 0 && reloaded[0].Text == target.Text) { pass++; Console.WriteLine($"  [OK] 重启后词频仍在: {target.Text} 仍排第 1"); }
    else { fail++; Console.WriteLine($"  [FAIL] 重启后首位是 {reloaded[0].Text}"); }
}
else
{
    fail++;
    Console.WriteLine("  [FAIL] nihao 候选不足 3 个");
}

Console.WriteLine("\n== 上下文选字 / 最近上屏词 / 词库增量保存 ==");
{
    string ctxUserPath = Path.Combine(Path.GetTempPath(), "mengpin_ctx_user.tsv");
    if (File.Exists(ctxUserPath)) File.Delete(ctxUserPath);
    var ctxUser = new UserDictionary(ctxUserPath);
    var ctxDict = PinyinDictionary.Load(dictPath, ctxUser);
    var ctxEngine = new PinyinEngine(ctxDict, ctxUser);

    // 搭配表随词库加载
    if (ctxDict.PairCount("吃饭", "吧") > 0 && ctxDict.PairCountTotal > 50)
    { pass++; Console.WriteLine($"  [OK] 词语搭配表已加载：{ctxDict.PairCountTotal} 条（吃饭→吧={ctxDict.PairCount("吃饭", "吧")}）"); }
    else { fail++; Console.WriteLine($"  [FAIL] 搭配表未加载：总数 {ctxDict.PairCountTotal}"); }

    // 在“今天”之后输入 de，手动选“地”：记为上下文选择，不改全局首选
    ctxEngine.NoteCommitted("今天");
    foreach (char c in "de") ctxEngine.Append(c);
    int di = ctxEngine.Candidates.ToList().FindIndex(c => c.Text == "地");
    var pickedDi = di >= 0 ? ctxEngine.Commit(di) : null;
    bool ok1 = pickedDi?.Text == "地" && ctxUser.Choice("今天", "de") == "地" && ctxUser.ChoiceCount == 1;
    string freshUserPath = Path.Combine(Path.GetTempPath(), "mengpin_ctx_fresh.tsv");
    if (File.Exists(freshUserPath)) File.Delete(freshUserPath);
    var freshEngine = new PinyinEngine(ctxDict, new UserDictionary(freshUserPath));
    bool ok2 = ctxDict.TryGetWord("地", out var diEntry) && diEntry.UserCount == 0
               && freshEngine.Query("de")[0].Text == "的";
    ctxEngine.NoteCommitted("今天");
    bool ok3 = ctxEngine.Query("de")[0].Text == "地";
    var ctxUserReload = new UserDictionary(ctxUserPath);
    var ctxEngineReload = new PinyinEngine(ctxDict, ctxUserReload);
    ctxEngineReload.NoteCommitted("今天");
    bool ok4 = ctxEngineReload.Query("de")[0].Text == "地";
    if (ok1 && ok2 && ok3 && ok4)
    { pass++; Console.WriteLine("  [OK] “今天+de”选“地”后同上下文首选“地”，无上下文仍“的”，重启后上下文选择仍在"); }
    else { fail++; Console.WriteLine($"  [FAIL] 上下文选字: ok1={ok1} ok2={ok2} ok3={ok3} ok4={ok4}"); }

    // 同一上下文改选“的”，旧选择被覆盖
    ctxEngine.NoteCommitted("");
    ctxEngine.NoteCommitted("今天");
    foreach (char c in "de") ctxEngine.Append(c);
    int deIdx = ctxEngine.Candidates.ToList().FindIndex(c => c.Text == "的");
    var pickedDe = deIdx >= 0 ? ctxEngine.Commit(deIdx) : null;
    ctxEngine.NoteCommitted("");
    ctxEngine.NoteCommitted("今天");
    bool ok5 = pickedDe?.Text == "的" && ctxEngine.Query("de")[0].Text == "的" && ctxUser.Choice("今天", "de") == "的";
    if (ok5) { pass++; Console.WriteLine("  [OK] 同上下文改选“的”后，旧选择被覆盖"); }
    else { fail++; Console.WriteLine($"  [FAIL] 上下文选择覆盖失败: {ctxUser.Choice("今天", "de")}"); }

    // 最近上屏词短期置顶（关闭学习也应生效，且不写用户词库）
    ctxEngine.Settings.Learning = false;
    ctxEngine.NoteCommitted("");
    var beforeRecent = ctxEngine.Query("nihao");
    string targetWord = beforeRecent[2].Text;
    foreach (char c in "nihao") ctxEngine.Append(c);
    var recentPick = ctxEngine.Commit(2);
    ctxEngine.NoteCommitted("");
    bool ok6 = recentPick?.Text == targetWord && ctxEngine.Query("nihao")[0].Text == targetWord && ctxUser.Snapshot().Count == 0;
    if (ok6) { pass++; Console.WriteLine($"  [OK] 最近上屏词“{targetWord}”再次输入时置顶（学习关闭不写库）"); }
    else { fail++; Console.WriteLine($"  [FAIL] 最近上屏词: pick={recentPick?.Text} top={ctxEngine.Query("nihao")[0].Text} 记录={ctxUser.Snapshot().Count}"); }
    ctxEngine.Settings.Learning = true;

    // 用户词库采用追加写入，文件里应留下 @choice 行
    string rawFile = File.Exists(ctxUserPath) ? File.ReadAllText(ctxUserPath, Encoding.UTF8) : "";
    if (rawFile.Contains("@choice") && rawFile.Contains("@pair"))
    { pass++; Console.WriteLine("  [OK] 用户词库增量追加保存：含 @pair / @choice 记录"); }
    else { fail++; Console.WriteLine("  [FAIL] 用户词库未写入搭配/上下文记录"); }
}

Console.WriteLine("\n== 功能开关（设置窗口里的开关） ==");
{
    var st = new ImeSettings
    {
        Fuzzy = false, Assoc = false, Learning = false, Correction = false, Segment = false,
        SyllableSeparator = false, ChinesePunct = false, ShowStatusBar = false, AutoStart = true,
    };
    string stPath = Path.Combine(Path.GetTempPath(), "mengpin_settings_test.tsv");
    st.Save(stPath);
    var ld = ImeSettings.Load(stPath);
    bool ok = !ld.Fuzzy && !ld.Assoc && !ld.Learning && !ld.Correction && !ld.Segment
              && !ld.SyllableSeparator && !ld.ChinesePunct && !ld.ShowStatusBar && ld.AutoStart;
    if (ok) { pass++; Console.WriteLine("  [OK] 9 个开关保存到 settings.tsv 后读回一致"); }
    else { fail++; Console.WriteLine("  [FAIL] 设置读回不一致"); }

    string uPath = Path.Combine(Path.GetTempPath(), "mengpin_settings_user.tsv");
    try { File.Delete(uPath); } catch { /* 忽略 */ }
    var u3 = new UserDictionary(uPath);
    var d3 = PinyinDictionary.Load(dictPath, u3);
    var e3 = new PinyinEngine(d3, u3, ld);

    var q1 = e3.Query("zongguo");   // 关掉模糊音：不再出 中国
    ok = q1.All(c => c.Text != "中国");
    if (ok) { pass++; Console.WriteLine("  [OK] 模糊音关 → zongguo 不再出 中国"); }
    else { fail++; Console.WriteLine($"  [FAIL] 模糊音关后 zongguo 仍有 中国: {string.Join(" ", q1.Take(5).Select(c => c.Text))}"); }

    var q2 = e3.Query("jintiantianqizhenhao");   // 关掉分词：整句不再出现
    ok = q2.All(c => c.Text != "今天天气真好");
    if (ok) { pass++; Console.WriteLine("  [OK] 自动分词关 → jintiantianqizhenhao 不再拼出 今天天气真好"); }
    else { fail++; Console.WriteLine("  [FAIL] 分词关后仍出整句"); }

    var q3 = e3.Query("huanchegn");   // 关掉纠错
    ok = q3.Count == 0;
    if (ok) { pass++; Console.WriteLine("  [OK] 智能纠错关 → huanchegn 不再自动纠正"); }
    else { fail++; Console.WriteLine($"  [FAIL] 纠错关后候选: {string.Join(" ", q3.Take(5).Select(c => c.Text))}"); }

    foreach (char c in "zhongguo") e3.Append(c);
    ok = e3.DisplayBuffer == "zhongguo";
    e3.Cancel();
    if (ok) { pass++; Console.WriteLine("  [OK] 音节分隔关 → 显示原串 zhongguo"); }
    else { fail++; Console.WriteLine("  [FAIL] 音节分隔关后显示: " + e3.DisplayBuffer); }

    foreach (char c in "nihao") e3.Append(c);
    var picked = e3.Commit(1);
    ok = picked != null && u3.Snapshot().Count == 0;
    if (ok) { pass++; Console.WriteLine("  [OK] 词频学习关 → 选词后不写入用户词库"); }
    else { fail++; Console.WriteLine("  [FAIL] 学习关后用户词库仍有记录"); }

    // 同样的开关全开时，上述功能应当恢复
    var e4 = new PinyinEngine(d3, new UserDictionary(Path.Combine(Path.GetTempPath(), "mengpin_settings_user2.tsv")));
    var q4 = e4.Query("jintiantianqizhenhao");
    var q5 = e4.Query("zongguo");
    ok = q4.Count > 0 && q4[0].Text == "今天天气真好" && q5.Count > 0 && q5[0].Text == "中国";
    if (ok) { pass++; Console.WriteLine("  [OK] 开关全开时：整句分词、模糊音一切照旧"); }
    else { fail++; Console.WriteLine($"  [FAIL] 默认全开时: {q4.FirstOrDefault()?.Text} / {q5.FirstOrDefault()?.Text}"); }
}

Console.WriteLine("\n== 搜狗式设置项（四页设置窗口新增的开关） ==");
{
    var st2 = new ImeSettings
    {
        Traditional = true, StartEnglish = true, Initials = false, ShiftToggle = false,
        CommitRawOnToggle = false, CtrlDotPunct = false, PunctPair = false, FollowCaret = false,
        CandidateCount = 9,
    };
    string stPath2 = Path.Combine(Path.GetTempPath(), "mengpin_settings_test2.tsv");
    st2.Save(stPath2);
    var ld2 = ImeSettings.Load(stPath2);
    bool ok = ld2.Traditional && ld2.StartEnglish && !ld2.Initials && !ld2.ShiftToggle
              && !ld2.CommitRawOnToggle && !ld2.CtrlDotPunct && !ld2.PunctPair && !ld2.FollowCaret
              && ld2.CandidateCount == 9 && ld2.Fuzzy && ld2.Assoc && ld2.Segment && ld2.ChinesePunct;
    if (ok) { pass++; Console.WriteLine("  [OK] 新增 10 项设置保存后读回一致（候选项数 9）"); }
    else { fail++; Console.WriteLine($"  [FAIL] 新增设置读回不一致 count={ld2.CandidateCount} trad={ld2.Traditional} initials={ld2.Initials}"); }

    var afterReset = ImeSettings.Load(stPath2);
    afterReset.ResetToDefaults();
    ok = afterReset.Fuzzy && afterReset.Assoc && !afterReset.Traditional && afterReset.CandidateCount == 5 && afterReset.Initials && afterReset.PunctPair;
    if (ok) { pass++; Console.WriteLine("  [OK] 「恢复默认」把全部开关还原（简体 / 中文 / 5 候选 / 全开）"); }
    else { fail++; Console.WriteLine("  [FAIL] 恢复默认后仍有项不对"); }

    // 首字母简拼关：简拼和混拼候选都不再出现，全拼照常
    string uPath2 = Path.Combine(Path.GetTempPath(), "mengpin_settings_user3.tsv");
    try { File.Delete(uPath2); } catch { /* 忽略 */ }
    var noInit = new ImeSettings { Initials = false };
    var udNoInit = new UserDictionary(uPath2);
    var d5 = PinyinDictionary.Load(dictPath, udNoInit);
    var e5 = new PinyinEngine(d5, udNoInit, noInit);
    var qn1 = e5.Query("nh");
    var qn2 = e5.Query("wsmbzd");
    var qn3 = e5.Query("dman");
    var qn4 = e5.Query("nihao");
    ok = qn1.All(c => c.Source != CandidateSource.Initials) && qn2.All(c => c.Text != "为什么不知道")
         && qn3.All(c => c.Text != "动漫") && qn4.Count > 0 && qn4[0].Text == "你好";
    if (ok) { pass++; Console.WriteLine("  [OK] 首字母简拼关 → nh / wsmbzd / dman 不出简拼混拼，nihao 仍是 你好"); }
    else { fail++; Console.WriteLine($"  [FAIL] 首字母简拼关后 nh={qn1.Count} wsmbzd={qn2.Count} dman={qn3.Count} nihao={qn4.FirstOrDefault()?.Text}"); }

    // 候选项数：5~9 可调，越界自动夹回
    var ePage = new PinyinEngine(d5, udNoInit, new ImeSettings { CandidateCount = 8 });
    foreach (char c in "ni") ePage.Append(c);
    int pageSize8 = ePage.PageSize, candCount = ePage.Candidates.Count, pageCount8 = ePage.PageCount;
    ePage.Cancel();
    ok = pageSize8 == 8 && candCount >= 9 && pageCount8 == (candCount + 7) / 8;
    if (ok) { pass++; Console.WriteLine($"  [OK] 候选项数 8 → PageSize=8，共 {candCount} 个候选分 {pageCount8} 页"); }
    else { fail++; Console.WriteLine($"  [FAIL] 候选项数 8 时 PageSize={pageSize8} 候选={candCount} PageCount={pageCount8}"); }
    var eClampHi = new PinyinEngine(d5, udNoInit, new ImeSettings { CandidateCount = 99 });
    var eClampLo = new PinyinEngine(d5, udNoInit, new ImeSettings { CandidateCount = 1 });
    ok = eClampHi.PageSize == 9 && eClampLo.PageSize == 5;
    if (ok) { pass++; Console.WriteLine("  [OK] 候选项数越界夹回 5~9（99→9，1→5）"); }
    else { fail++; Console.WriteLine($"  [FAIL] 夹回失败 hi={eClampHi.PageSize} lo={eClampLo.PageSize}"); }

    // 清空用户词库：学习记录归零，候选恢复基础顺序
    string uPath4 = Path.Combine(Path.GetTempPath(), "mengpin_clear_user.tsv");
    try { File.Delete(uPath4); } catch { /* 忽略 */ }
    var ud4 = new UserDictionary(uPath4);
    var d6 = PinyinDictionary.Load(dictPath, ud4);
    var e6 = new PinyinEngine(d6, ud4);
    var baseFirst = e6.Query("nihao")[0].Text;
    foreach (char c in "nihao") e6.Append(c);
    var pickedClear = e6.Commit(2);
    bool learned = pickedClear != null && ud4.Snapshot().Count > 0 && e6.Query("nihao")[0].Text == pickedClear.Text;
    e6.ClearUserLearning();
    string topAfterClear = e6.Query("nihao")[0].Text;
    ok = learned && ud4.Snapshot().Count == 0 && topAfterClear == baseFirst;
    if (ok) { pass++; Console.WriteLine($"  [OK] 清空用户词库 → 学习记录清零，{pickedClear!.Text} 让位，首位回到 {baseFirst}"); }
    else { fail++; Console.WriteLine($"  [FAIL] 清空用户词库后 learned={learned} 剩余={ud4.Snapshot().Count} 首位={topAfterClear}"); }
}

Console.WriteLine("\n== V 模式 ==");
Check("v123", top1: "一百二十三");
Check("v123", topN: new[] { "壹佰贰拾叁" }, n: 3);
Check("v2026.12.20", top1: "2026年12月20日");
Check("v2026.12.20", topN: new[] { "二〇二六年十二月二十日" }, n: 2);
Check("v1+2*3", top1: "7");
Check("vhello", top1: "hello");
Check("v50%", top1: "百分之五十");
Check("v-12.5", topN: new[] { "负十二点五" }, n: 3);
Check("v2026.12.20-2026.12.25", top1: "2026年12月20日至2026年12月25日");
Check("vuser@example.com", top1: "user@example.com");
Check("vwww.example.com", top1: "www.example.com");

Console.WriteLine("\n== 简拼逐字选择 ==");
{
    string seqUserPath = Path.Combine(Path.GetTempPath(), "mengpin_seq_user.tsv");
    if (File.Exists(seqUserPath)) File.Delete(seqUserPath);
    var seqUser = new UserDictionary(seqUserPath);
    var seqDict = PinyinDictionary.Load(dictPath, seqUser);
    var seq = new PinyinEngine(seqDict, seqUser);
    foreach (char c in "nh") seq.Append(c);
    int niIndex = seq.Candidates.ToList().FindIndex(c => c.Text == "你" && c.Source == CandidateSource.SingleChar);
    var partial = niIndex >= 0 ? seq.Commit(niIndex) : null;
    bool preview = niIndex >= 10 && partial == null && seq.IsComposing && seq.DisplayBuffer.Contains('你') && seq.DisplayBuffer.Contains('h');
    if (preview) { pass++; Console.WriteLine($"  [OK] nh 词语后提供逐字候选，选“你”后保留 h：{seq.DisplayBuffer}"); }
    else { fail++; Console.WriteLine($"  [FAIL] 逐字预选 index={niIndex} Display={seq.DisplayBuffer}"); }

    int haoIndex = seq.Candidates.ToList().FindIndex(c => c.Text == "好");
    var completed = haoIndex >= 0 ? seq.Commit(haoIndex) : null;
    if (completed?.Text == "你好" && !seq.IsComposing) { pass++; Console.WriteLine("  [OK] 再选“好”后一次上屏“你好”并结束组合"); }
    else { fail++; Console.WriteLine($"  [FAIL] 逐字完成={completed?.Text ?? "(空)"} 候选数={seq.Candidates.Count}"); }
}

Console.WriteLine("\n== 性能 ==");
var inputs = new[] { "n", "ni", "nih", "niha", "nihao", "zhongguo", "wodediannao", "sjz", "nh", "jintiantianqizhenhao" };
foreach (var s in inputs)
{
    var t = Stopwatch.StartNew();
    int count = 0;
    for (int i = 0; i < 50; i++) count = engine.Query(s).Count;
    t.Stop();
    Console.WriteLine($"  {s,-22} {count,4} 个候选, 平均 {t.Elapsed.TotalMilliseconds / 50.0:F2} ms/次");
}

Console.WriteLine($"\n结果: {pass} 通过, {fail} 失败");
return fail == 0 ? 0 : 1;

static byte[] CreateScelSample()
{
    // 生成一个最小的 .scel 兼容格式样本，仅用于验证解析器；不包含任何外部词库内容。
    var records = new[]
    {
        (Syllables: new[] { "wu", "tiao", "wu" }, Word: "五条悟", Freq: (ushort)1),
        (Syllables: new[] { "tu", "jian", "mai" }, Word: "土间埋", Freq: (ushort)2),
    };
    var table = records.SelectMany(r => r.Syllables).Distinct(StringComparer.Ordinal).ToList();
    using var ms = new MemoryStream();
    ms.SetLength(0x2628);
    using var bw = new BinaryWriter(ms, Encoding.Unicode, leaveOpen: true);

    ms.Position = 0;
    bw.Write(new byte[] { 0x40, 0x15, 0, 0 });
    ms.Position = 0x120;
    bw.Write((uint)records.Length);
    ms.Position = 0x130;
    bw.Write(Encoding.Unicode.GetBytes("MengPin格式测试"));

    ms.Position = 0x1540;
    bw.Write((ushort)table.Count);
    bw.Write((ushort)0);
    for (int i = 0; i < table.Count; i++)
    {
        byte[] py = Encoding.Unicode.GetBytes(table[i]);
        bw.Write((ushort)i);
        bw.Write((ushort)py.Length);
        bw.Write(py);
    }

    ms.Position = 0x2628;
    foreach (var record in records)
    {
        bw.Write((ushort)1); // 同音词数量
        bw.Write((ushort)(record.Syllables.Length * 2));
        foreach (string syllable in record.Syllables)
            bw.Write((ushort)table.IndexOf(syllable));
        byte[] word = Encoding.Unicode.GetBytes(record.Word);
        bw.Write((ushort)word.Length);
        bw.Write(word);
        bw.Write((ushort)2); // 扩展区长度，仅放词频序号
        bw.Write(record.Freq);
    }
    bw.Flush();
    return ms.ToArray();
}

static string FindProjectRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "MengPin", "data"))) return dir.FullName;
        dir = dir.Parent;
    }
    return Directory.GetCurrentDirectory();
}