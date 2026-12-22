// 原生核心回归测试：与旧版 .NET 测试套件保持同样的用例。
#include "../core/mp_engine.h"
#include "../core/mp_cell.h"
#include "../core/mp_syllables.h"
#include "../core/mp_string.h"
#include <chrono>
#include <cstdio>
#include <string>
#include <vector>

using namespace mp;

static int gPass = 0, gFail = 0;

static void Out(const std::string& s)
{
    std::fwrite(s.data(), 1, s.size(), stdout);
    std::fputc('\n', stdout);
}

static std::string U(const std::wstring& w) { return WideToUtf8(w); }

static std::string JoinTexts(const std::vector<Candidate>& list, size_t count)
{
    std::string s;
    for (size_t i = 0; i < list.size() && i < count; i++)
    {
        if (i > 0) s += ' ';
        s += U(list[i].text);
    }
    return s;
}

static bool ContainsText(const std::vector<Candidate>& list, const std::wstring& text, size_t limit)
{
    for (size_t i = 0; i < list.size() && i < limit; i++)
        if (list[i].text == text) return true;
    return false;
}

static std::vector<unsigned char> CreateScelSample()
{
    struct Rec { std::vector<std::string> syllables; std::wstring word; unsigned short freq; };
    std::vector<Rec> records = {
        {{"wu", "tiao", "wu"}, L"五条悟", 1},
        {{"tu", "jian", "mai"}, L"土间埋", 2},
    };
    std::vector<std::string> table;
    for (const auto& r : records)
        for (const auto& s : r.syllables)
            if (std::find(table.begin(), table.end(), s) == table.end()) table.push_back(s);

    std::vector<unsigned char> buf(0x2628, 0);
    auto putU16 = [&buf](size_t pos, unsigned v) { buf[pos] = (unsigned char)(v & 0xFF); buf[pos + 1] = (unsigned char)((v >> 8) & 0xFF); };
    auto putU32 = [&buf](size_t pos, unsigned v) {
        for (int i = 0; i < 4; i++) buf[pos + i] = (unsigned char)((v >> (8 * i)) & 0xFF);
    };
    auto putUtf16 = [&buf](size_t pos, const std::wstring& w) {
        for (size_t i = 0; i < w.size(); i++)
        {
            unsigned v = (unsigned)w[i];
            buf[pos + i * 2] = (unsigned char)(v & 0xFF);
            buf[pos + i * 2 + 1] = (unsigned char)((v >> 8) & 0xFF);
        }
    };
    buf[0] = 0x40; buf[1] = 0x15;
    putU32(0x120, (unsigned)records.size());
    putUtf16(0x130, L"MengPin格式测试");

    size_t pos = 0x1540;
    putU16(pos, (unsigned)table.size());
    putU16(pos + 2, 0);
    pos += 4;
    for (size_t i = 0; i < table.size(); i++)
    {
        std::wstring py = WideFromAscii(table[i]);
        putU16(pos, (unsigned)i);
        putU16(pos + 2, (unsigned)(py.size() * 2));
        pos += 4;
        putUtf16(pos, py);
        pos += py.size() * 2;
    }

    pos = 0x2628;
    auto ensure = [&buf](size_t need) { if (buf.size() < need) buf.resize(need, 0); };
    for (const auto& r : records)
    {
        ensure(pos + 4);
        putU16(pos, 1);
        putU16(pos + 2, (unsigned)(r.syllables.size() * 2));
        pos += 4;
        for (const auto& s : r.syllables)
        {
            size_t idx = 0;
            for (size_t i = 0; i < table.size(); i++) if (table[i] == s) { idx = i; break; }
            ensure(pos + 2);
            putU16(pos, (unsigned)idx);
            pos += 2;
        }
        ensure(pos + 2 + r.word.size() * 2 + 4);
        putU16(pos, (unsigned)(r.word.size() * 2));
        pos += 2;
        putUtf16(pos, r.word);
        pos += r.word.size() * 2;
        putU16(pos, 2);
        putU16(pos + 2, r.freq);
        pos += 4;
    }
    buf.resize(pos);
    return buf;
}

int wmain(int argc, wchar_t** argv)
{
    SetConsoleOutputCP(CP_UTF8);
    std::wstring dataDir = argc > 1 ? argv[1] : L"..\\..\\data";
    std::wstring dictPath = JoinPath(dataDir, L"dict.tsv");
    if (!FileExistsW(dictPath))
    {
        Out("找不到词库: " + WideToUtf8(dictPath));
        return 2;
    }

    wchar_t tmpDir[MAX_PATH];
    GetTempPathW(MAX_PATH, tmpDir);
    std::wstring tmpUser = std::wstring(tmpDir) + L"mengpin_native_test_user.tsv";
    DeleteFileW(tmpUser.c_str());

    auto t0 = std::chrono::steady_clock::now();
    UserDictionary user(tmpUser);
    PinyinDictionary dict = PinyinDictionary::Load(dictPath, &user);
    auto t1 = std::chrono::steady_clock::now();
    long long loadMs = std::chrono::duration_cast<std::chrono::milliseconds>(t1 - t0).count();
    Out("加载词库: " + std::to_string(dict.EntryCount()) + " 条, 用时 " + std::to_string(loadMs) + " ms");

    PinyinEngine engine(dict, user);

    auto Check = [&engine](const std::string& input, const wchar_t* top1, std::vector<std::wstring> topN, int n = 10) {
        std::vector<Candidate> list = engine.Query(input);
        std::wstring top = list.empty() ? L"(空)" : list[0].text;
        bool ok = true;
        std::string reasons;
        if (top1 && top != top1) { ok = false; reasons += "top1=" + U(top) + " 期望 " + U(top1); }
        if (!topN.empty())
        {
            bool found = false;
            for (int i = 0; i < (int)list.size() && i < n; i++)
                if (list[i].text == topN[0]) { found = true; break; }
            if (!found) { ok = false; reasons += "前" + std::to_string(n) + "未见 " + U(topN[0]); }
        }
        if (ok)
        {
            gPass++;
            Out("  [OK] " + input + " -> " + JoinTexts(list, 6));
        }
        else
        {
            gFail++;
            Out("  [FAIL] " + input + " -> " + JoinTexts(list, 8) + "  (" + reasons + ")");
        }
    };

    Out("\n== 基础用例 ==");
    Check("nihao", L"你好", {});
    Check("zhongguo", L"中国", {});
    Check("shurufa", L"输入法", {});
    Check("shijiazhuang", L"石家庄", {});
    Check("ni", L"你", {});
    Check("xianzai", L"现在", {});
    Check("zhongguoren", L"中国人", {});
    Check("nih", nullptr, {L"你好"}, 5);
    Check("sjz", nullptr, {L"石家庄"}, 10);
    Check("nh", L"你好", {});
    Check("dy", L"抖音", {});
    Check("dd", L"等等", {});
    Check("ddeng", L"等等", {});
    Check("bj", nullptr, {L"北京"}, 10);
    Check("zg", nullptr, {L"中国"}, 10);
    Check("nv", nullptr, {L"女"}, 10);
    Check("lv", nullptr, {L"绿"}, 10);
    Check("w", nullptr, {L"我"}, 10);

    Out("\n== 长句分词 ==");
    Check("wodediannao", L"我的电脑", {});
    Check("woaibeijing", L"我爱北京", {});
    Check("jintiantianqizhenhao", L"今天天气真好", {});
    Check("woshiyigexuesheng", L"我是一个学生", {});
    Check("wobuzhidao", L"我不知道", {});
    Check("womenyiqiquchifan", L"我们一起去吃饭", {});

    Out("\n== 智能纠错（相邻字母颠倒） ==");
    {
        for (char c : std::string("huanchegn")) engine.Append(c);
        Out("  输入 huanchegn → " + U(engine.DisplayBuffer()) + " | 候选: " + JoinTexts(engine.Candidates(), 5));
        bool ok1 = engine.CorrectedInput() == "huancheng" && !engine.Candidates().empty() && engine.Candidates()[0].text == L"换成";
        Candidate fixedTop;
        bool committed = engine.Commit(0, fixedTop);
        bool ok2 = committed && fixedTop.text == L"换成" && engine.CorrectedInput().empty();
        if (ok1 && ok2) { gPass++; Out("  [OK] huanchegn 自动纠正为 huancheng，首选 换成，提交后状态清空"); }
        else { gFail++; Out("  [FAIL] 纠错结果: CorrectedInput=" + engine.CorrectedInput()); }

        for (char c : std::string("zzzzzz")) engine.Append(c);
        bool ok3 = engine.Candidates().empty() && engine.CorrectedInput().empty();
        engine.Cancel();
        if (ok3) { gPass++; Out("  [OK] zzzzzz 无候选且不误纠错"); }
        else { gFail++; Out("  [FAIL] zzzzzz 误纠错"); }

        for (char c : std::string("huanchegn")) engine.Append(c);
        bool ok4 = !engine.Candidates().empty() && engine.Candidates()[0].text == L"换成";
        engine.Cancel();
        if (ok4) { gPass++; Out("  [OK] 纠错结果与用户词频学习协同正常"); }
        else { gFail++; Out("  [FAIL] 纠错后首选不是已学会的 换成"); }

        for (char c : std::string("dman")) engine.Append(c);
        Out("  输入 dman → " + JoinTexts(engine.Candidates(), 5));
        bool ok5 = engine.CorrectedInput().empty() && !engine.Candidates().empty() && engine.Candidates()[0].text == L"动漫";
        Candidate dmanTop;
        bool dmanCommitted = engine.Commit(0, dmanTop);
        if (ok5 && dmanCommitted && dmanTop.text == L"动漫") { gPass++; Out("  [OK] 混拼 dman → 动漫"); }
        else { gFail++; Out("  [FAIL] dman 首选不是 动漫"); }

        for (char c : std::string("zguo")) engine.Append(c);
        bool ok6 = !engine.Candidates().empty() && engine.Candidates()[0].text == L"中国";
        engine.Cancel();
        if (ok6) { gPass++; Out("  [OK] 混拼 zguo → 中国"); }
        else { gFail++; Out("  [FAIL] zguo 候选: " + JoinTexts(engine.Candidates(), 5)); }

        for (char c : std::string("qwert")) engine.Append(c);
        bool ok7 = engine.CorrectedInput().empty();
        engine.Cancel();
        if (ok7) { gPass++; Out("  [OK] qwert 不被误纠错"); }
        else { gFail++; Out("  [FAIL] qwert 被误纠"); }
    }

    Out("\n== 模糊音（平翘舌 / 前后鼻音 / n-l / f-h） ==");
    {
        auto z = engine.Query("zongguo");
        bool ok = !z.empty() && z[0].text == L"中国" && z[0].source == Source::Fuzzy;
        if (ok) { gPass++; Out("  [OK] zongguo(平舌) → 中国<Fuzzy>"); }
        else { gFail++; Out("  [FAIL] zongguo 首选=" + (z.empty() ? std::string("(空)") : U(z[0].text))); }

        auto s = engine.Query("senme");
        ok = !s.empty() && s[0].text == L"什么";
        if (ok) { gPass++; Out("  [OK] senme(平舌) → 什么"); }
        else { gFail++; Out("  [FAIL] senme 首选不对"); }

        auto l = engine.Query("lanren");
        ok = false;
        for (size_t i = 0; i < l.size() && i < 10; i++)
            if (l[i].text == L"男人" && l[i].source == Source::Fuzzy) ok = true;
        if (ok) { gPass++; Out("  [OK] lanren(n→l) 前 10 内有 男人"); }
        else { gFail++; Out("  [FAIL] lanren 前 10 无 男人<Fuzzy>"); }

        auto l2 = engine.Query("nanren");
        ok = !l2.empty() && l2[0].text == L"男人";
        if (ok) { gPass++; Out("  [OK] nanren 正常首选 男人"); }
        else { gFail++; Out("  [FAIL] nanren 首选不对"); }

        auto sz = engine.Query("zong");
        ok = false;
        for (size_t i = 0; i < sz.size() && i < 12; i++)
            if (sz[i].text == L"中" && sz[i].source == Source::Fuzzy) ok = true;
        if (ok) { gPass++; Out("  [OK] zong 前 12 有 中<Fuzzy>"); }
        else { gFail++; Out("  [FAIL] zong 前 12 无 中<Fuzzy>: " + JoinTexts(sz, 12)); }

        auto szi = engine.Query("zi");
        ok = false;
        for (size_t i = 0; i < szi.size() && i < 12; i++)
            if ((szi[i].text == L"只" || szi[i].text == L"知") && szi[i].source == Source::Fuzzy) ok = true;
        if (ok) { gPass++; Out("  [OK] zi 前 12 有 只/知<Fuzzy>"); }
        else { gFail++; Out("  [FAIL] zi 前 12 无 只/知<Fuzzy>: " + JoinTexts(szi, 12)); }

        auto sh = engine.Query("shi");
        ok = sh.size() >= 5 && sh[0].text == L"是" && sh[1].text == L"时" && sh[4].text == L"十";
        if (ok) { gPass++; Out("  [OK] shi 精确单字顺序不变（是 时 事 实 十 …）"); }
        else { gFail++; Out("  [FAIL] shi 前 5: " + JoinTexts(sh, 5)); }

        auto yl = engine.Query("yangle");
        size_t ps = (size_t)engine.PageSize();
        size_t keep = ps + ps / 2;
        bool headPhrases = yl.size() > keep + 2 && yl.size() <= keep + 36 && yl[0].text == L"养了";
        for (size_t i = 0; headPhrases && i < keep; i++)
            if (yl[i].text.size() < 2) headPhrases = false;
        ok = headPhrases &&
             yl[keep].text == L"养" && yl[keep].text.size() == 1 &&
             yl[keep + 1].text == L"样" && yl[keep + 2].text == L"阳" &&
             yl[keep].source == Source::SingleChar;
        if (ok) { gPass++; Out("  [OK] yangle 词组截到一页半，后面补首音节单字"); }
        else
        {
            gFail++;
            std::wstring detail;
            for (size_t i = 0; i < yl.size() && i < keep + 5; i++)
                detail += yl[i].text + L" ";
            Out("  [FAIL] yangle 单字补充异常: " + U(detail));
        }

        // 点击顶部拼音的音节：候选切到该音节单字，选字后剩余拼音继续组合
        {
            PinyinEngine eSyl(dict, user);
            for (char c : std::string("yangle")) eSyl.Append(c);
            auto spans = eSyl.HeaderSyllables();
            bool spanOk = spans.size() == 2 && spans[0].first == 0 && spans[0].second == 4 &&
                          spans[1].first == 5 && spans[1].second == 2;
            if (spanOk) { gPass++; Out("  [OK] yang'le 顶部音节点选区间"); }
            else { gFail++; Out("  [FAIL] 顶部音节点选区间"); }

            bool focusOk = eSyl.FocusSyllable(0) && eSyl.HasSyllableFocus() && eSyl.FocusedSyllable() == 0 &&
                           eSyl.Candidates().size() >= 3 && eSyl.Candidates()[0].text == L"养" &&
                           eSyl.Candidates()[0].source == Source::SingleChar;
            for (size_t i = 0; focusOk && i < eSyl.Candidates().size(); i++)
                if (eSyl.Candidates()[i].text.size() != 1) focusOk = false;
            if (focusOk) { gPass++; Out("  [OK] 点选 yang 音节显示单字候选"); }
            else { gFail++; Out("  [FAIL] 点选 yang 音节候选异常"); }

            PinyinEngine eLe(dict, user);
            eLe.Append('l'); eLe.Append('e');
            std::wstring topLe = eLe.Candidates().empty() ? L"" : eLe.Candidates()[0].text;
            bool pickOk = false;
            if (focusOk)
            {
                Candidate picked;
                bool full = eSyl.Commit(0, picked);
                bool keep = !full && eSyl.IsComposing() && eSyl.buffer() == "le" && !eSyl.Candidates().empty();
                if (keep)
                {
                    Candidate rest;
                    full = eSyl.Commit(0, rest);
                    pickOk = full && rest.text == L"养" + topLe;
                }
            }
            if (pickOk) { gPass++; Out("  [OK] 点选 yang 的单字后剩余 le 继续组合"); }
            else { gFail++; Out("  [FAIL] 点选音节后提交异常"); }

            PinyinEngine eEsc(dict, user);
            for (char c : std::string("yangle")) eEsc.Append(c);
            bool endOk = eEsc.FocusSyllable(0) && eEsc.HasSyllableFocus();
            if (endOk)
            {
                eEsc.EndSyllableFocus();
                endOk = !eEsc.HasSyllableFocus() && eEsc.FocusedSyllable() == -1 &&
                        !eEsc.Candidates().empty() && eEsc.Candidates()[0].text == L"养了";
            }
            if (endOk) { gPass++; Out("  [OK] Esc 退出音节点选恢复整词候选"); }
            else { gFail++; Out("  [FAIL] 退出音节点选异常"); }

            PinyinEngine eTail(dict, user);
            for (char c : std::string("yangle")) eTail.Append(c);
            Candidate tailOut;
            bool tailOk = eTail.FocusSyllable(1) && !eTail.Candidates().empty() &&
                          eTail.Commit(0, tailOut) && tailOut.text == L"养" + topLe && !eTail.IsComposing();
            if (tailOk) { gPass++; Out("  [OK] 点选末尾音节直接提交 养" + U(topLe)); }
            else { gFail++; Out("  [FAIL] 点选末尾音节提交异常"); }
        }

        {
            ImeSettings navCfg;
            navCfg.candidateCount = 5;
            PinyinEngine eNav(dict, user, navCfg);
            for (char c : std::string("ni")) eNav.Append(c);
            int navPages = eNav.PageCount();
            eNav.MovePage(-1);
            bool navOk = eNav.Page() == 0 && eNav.SelectedIndex() == 0;
            for (int k = 0; k < navPages + 2; k++) eNav.MovePage(+1);
            navOk = navOk && navPages > 1 && eNav.Page() == navPages - 1;
            eNav.MovePage(+1);
            navOk = navOk && eNav.Page() == navPages - 1;
            PinyinEngine eNav2(dict, user, navCfg);
            for (char c : std::string("ni")) eNav2.Append(c);
            int navCount = (int)eNav2.Candidates().size();
            eNav2.MoveSelection(-1);
            navOk = navOk && eNav2.SelectedIndex() == 0;
            for (int k = 0; k < navCount + 2; k++) eNav2.MoveSelection(+1);
            navOk = navOk && eNav2.SelectedIndex() == navCount - 1;
            eNav2.MoveSelection(+1);
            navOk = navOk && eNav2.SelectedIndex() == navCount - 1;
            if (navOk) { gPass++; Out("  [OK] 翻页/移动高亮不循环"); }
            else { gFail++; Out("  [FAIL] 翻页/高亮仍有循环"); }
        }
    }

    Out("\n== 模糊音补全（整词归一） ==");
    {
        auto fuzzyCheck = [&engine](const std::string& input, const wchar_t* expect, bool top1) {
            auto r = engine.Query(input);
            bool ok = top1 ? (!r.empty() && r[0].text == expect && r[0].source == Source::Fuzzy)
                           : ContainsText(r, expect, 10) && [&]() {
                                 for (size_t i = 0; i < r.size() && i < 10; i++)
                                     if (r[i].text == expect && r[i].source == Source::Fuzzy) return true;
                                 return false;
                             }();
            if (ok) { gPass++; Out("  [OK] " + input + " → " + JoinTexts(r, 4)); }
            else { gFail++; Out("  [FAIL] " + input + " 期望 " + U(expect) + "，实际 " + JoinTexts(r, 6)); }
        };
        fuzzyCheck("pinguo", L"苹果", true);
        fuzzyCheck("yingai", L"应该", true);
        fuzzyCheck("longyi", L"容易", true);
        fuzzyCheck("fangse", L"黄色", true);
        fuzzyCheck("zongguo", L"中国", true);
        auto zg = engine.Query("zongguo");
        bool ok2 = zg.size() > 1 && zg[1].text == L"种过";
        if (ok2) { gPass++; Out("  [OK] zongguo 后续模糊音候选仍然保留"); }
        else { gFail++; Out("  [FAIL] zongguo 第 2 名: " + (zg.size() > 1 ? U(zg[1].text) : std::string("(空)"))); }
        auto zz = engine.Query("zong");
        auto sh2 = engine.Query("shi");
        bool ok3 = !zz.empty() && zz[0].text == L"总" && zz[0].source == Source::Exact &&
                   sh2.size() >= 5 && sh2[0].text == L"是" && sh2[1].text == L"时" && sh2[2].text == L"事" &&
                   sh2[3].text == L"实" && sh2[4].text == L"十";
        if (ok3) { gPass++; Out("  [OK] 精确词优先：zong 首选 总<Exact>，shi 前五不变"); }
        else { gFail++; Out("  [FAIL] 精确词优先失败: " + JoinTexts(sh2, 5)); }
    }

    Out("\n== 智能纠错（连续重复字母折叠） ==");
    {
        for (char c : std::string("zhonggguo")) engine.Append(c);
        bool ok1 = engine.CorrectedInput() == "zhongguo" && !engine.Candidates().empty() && engine.Candidates()[0].text == L"中国";
        engine.Cancel();
        if (ok1) { gPass++; Out("  [OK] zhonggguo 折叠为 zhongguo，首选 中国"); }
        else { gFail++; Out("  [FAIL] zhonggguo 纠错失败"); }

        for (char c : std::string("nihhaoo")) engine.Append(c);
        bool ok2 = engine.CorrectedInput() == "nihao" && !engine.Candidates().empty() && engine.Candidates()[0].text == L"你好";
        engine.Cancel();
        if (ok2) { gPass++; Out("  [OK] nihhaoo 折叠为 nihao，首选 你好"); }
        else { gFail++; Out("  [FAIL] nihhaoo 纠错失败"); }

        for (char c : std::string("pinyin")) engine.Append(c);
        bool ok3 = engine.CorrectedInput().empty() && !engine.Candidates().empty() && engine.Candidates()[0].text == L"拼音";
        engine.Cancel();
        if (ok3) { gPass++; Out("  [OK] pinyin 正常输入不触发折叠纠错"); }
        else { gFail++; Out("  [FAIL] pinyin CorrectedInput=" + engine.CorrectedInput()); }

        for (char c : std::string("ddeng")) engine.Append(c);
        bool ok4 = engine.CorrectedInput().empty() && !engine.Candidates().empty() && engine.Candidates()[0].text == L"等等";
        engine.Cancel();
        if (ok4) { gPass++; Out("  [OK] ddeng 混拼首选等等，且不触发误纠错"); }
        else { gFail++; Out("  [FAIL] ddeng 未正确识别等等"); }
    }

    Out("\n== 首字母简拼（整句组合更全） ==");
    {
        auto nhsj = engine.Query("nhsj");
        bool ok1 = ContainsText(nhsj, L"你好世界", 40);
        if (ok1) { gPass++; Out("  [OK] nhsj 前 40 内有 你好世界"); }
        else { gFail++; Out("  [FAIL] nhsj 前 40 无 你好世界: " + JoinTexts(nhsj, 15)); }

        auto wsm = engine.Query("wsmbzd");
        auto bj = engine.Query("bjdx");
        auto zgrm = engine.Query("zgrmdx");
        auto nhya = engine.Query("nhya");
        auto dman2 = engine.Query("dman");
        bool ok2 = !wsm.empty() && wsm[0].text == L"为什么不知道";
        bool ok3 = !bj.empty() && bj[0].text == L"北京大学";
        bool ok4 = !zgrm.empty() && zgrm[0].text == L"中国人民大学";
        bool ok5 = !nhya.empty() && nhya[0].text == L"你好呀";
        bool ok6 = !dman2.empty() && dman2[0].text == L"动漫";
        if (ok2 && ok3 && ok4 && ok5 && ok6) { gPass++; Out("  [OK] wsmbzd/bjdx/zgrmdx/nhya/dman 首选保持不变"); }
        else { gFail++; Out("  [FAIL] 简拼回归失败"); }

        auto xswl = engine.Query("xswl");
        bool ok7 = ContainsText(xswl, L"笑死我了", 10);
        if (ok7) { gPass++; Out("  [OK] xswl 前 10 内有 笑死我了"); }
        else { gFail++; Out("  [FAIL] xswl 前 10 无 笑死我了: " + JoinTexts(xswl, 8)); }
    }

    Out("\n== 细胞词库（.scel 解析 / 文本词表 / 存储 / 并入词库） ==");
    {
        auto scelBytes = CreateScelSample();
        std::string scel((const char*)scelBytes.data(), scelBytes.size());
        std::wstring title;
        auto parsed = cell::ParseScel(scel, title);
        bool ok = title == L"MengPin格式测试" && parsed.size() == 2 &&
                  std::any_of(parsed.begin(), parsed.end(), [](const CellEntry& e) { return e.word == L"五条悟" && e.pinyin == "wutiaowu"; }) &&
                  std::any_of(parsed.begin(), parsed.end(), [](const CellEntry& e) { return e.word == L"土间埋" && e.pinyin == "tujianmai"; });
        if (ok) { gPass++; Out("  [OK] ParseScel: 标题「" + U(title) + "」 " + std::to_string(parsed.size()) + " 条（自生成测试样本）"); }
        else { gFail++; Out("  [FAIL] ParseScel: 标题「" + U(title) + "」 " + std::to_string(parsed.size()) + " 条"); }

        std::string txt2Content =
            "# 注释\n"
            "wutiaowu\t五条悟\t50000\n"
            "tujianmai,土间埋\n"
            "只有词\n";
        auto txt2 = cell::ParseText(txt2Content);
        ok = txt2.size() == 2 &&
             std::any_of(txt2.begin(), txt2.end(), [](const CellEntry& e) { return e.word == L"五条悟" && e.pinyin == "wutiaowu" && e.initials == "wtw" && e.weight == 50000; }) &&
             std::any_of(txt2.begin(), txt2.end(), [](const CellEntry& e) { return e.word == L"土间埋" && e.pinyin == "tujianmai" && e.initials == "tjm" && e.weight == 60000; });
        if (ok) { gPass++; Out("  [OK] ParseText: 列序可换、Tab/逗号分隔、权重列、注释行都解析正确"); }
        else { gFail++; Out("  [FAIL] ParseText 解析异常: count=" + std::to_string(txt2.size())); }

        wchar_t tmpDirW[MAX_PATH];
        GetTempPathW(MAX_PATH, tmpDirW);
        std::wstring tmpCells = std::wstring(tmpDirW) + L"mengpin_cells_test_native";
        {
            // 清理上一次测试留在临时目录里的词库文件，避免重复运行时文件名递增。
            WIN32_FIND_DATAW fd;
            HANDLE hf = FindFirstFileW((tmpCells + L"\\*").c_str(), &fd);
            if (hf != INVALID_HANDLE_VALUE)
            {
                do
                {
                    if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY))
                        DeleteFileW((tmpCells + L"\\" + fd.cFileName).c_str());
                } while (FindNextFileW(hf, &fd));
                FindClose(hf);
            }
        }
        std::wstring p1 = cell::Save(tmpCells, L"测试词库A", txt2);
        auto listed = cell::List(tmpCells);
        auto loaded = cell::LoadAll(tmpCells);
        ok = FileExistsW(p1) && listed.size() == 1 && listed[0].name == L"测试词库A" && listed[0].count == 2 &&
             loaded.size() == 2 && cell::TotalCount(tmpCells) == 2;
        if (ok) { gPass++; Out("  [OK] CellStore.Save/List/LoadAll 往返一致"); }
        else { gFail++; Out("  [FAIL] CellStore 往返: listed=" + std::to_string(listed.size()) + " loaded=" + std::to_string(loaded.size())); }

        std::wstring cellsDir = JoinPath(dataDir, L"cells");
        auto cellInfos = cell::List(cellsDir);
        auto cellEntries = cell::LoadAll(cellsDir);
        ok = cellInfos.size() == 1 && cellEntries.size() == 293 &&
             std::any_of(cellEntries.begin(), cellEntries.end(), [](const CellEntry& e) { return e.word == L"五条悟"; }) &&
             std::any_of(cellEntries.begin(), cellEntries.end(), [](const CellEntry& e) { return e.word == L"土间埋"; });
        if (ok) { gPass++; Out("  [OK] data\\cells: 1 个项目词库、293 条"); }
        else { gFail++; Out("  [FAIL] data\\cells: " + std::to_string(cellInfos.size()) + " 个词库、" + std::to_string(cellEntries.size()) + " 条"); }

        std::wstring udCellPath = std::wstring(tmpDirW) + L"mengpin_cells_user.tsv";
        DeleteFileW(udCellPath.c_str());
        UserDictionary udCell(udCellPath);
        PinyinDictionary dCell = PinyinDictionary::Load(dictPath, &udCell, &cellEntries);
        PinyinEngine eCell(dCell, udCell, ImeSettings{});
        auto qWtw = eCell.Query("wutiaowu");
        auto qTjm = eCell.Query("tujianmai");
        auto qTjm2 = eCell.Query("tjm");
        ok = !qWtw.empty() && qWtw[0].text == L"五条悟" && ContainsText(qTjm, L"土间埋", 10) && ContainsText(qTjm2, L"土间埋", 30);
        if (ok) { gPass++; Out("  [OK] 细胞词库生效：wutiaowu→五条悟，tujianmai 前 10 / tjm 前 30 内有 土间埋"); }
        else { gFail++; Out("  [FAIL] 细胞词库未生效: wutiaowu=" + (qWtw.empty() ? std::string("(空)") : U(qWtw[0].text))); }

        dCell.AddEntries({CellEntry{L"测试新词", "ceshixinci", "csxc", 50000}});
        auto qLs = eCell.Query("ceshixinci");
        auto qLs2 = eCell.Query("csxc");
        ok = !qLs.empty() && qLs[0].text == L"测试新词" && ContainsText(qLs2, L"测试新词", 10);
        if (ok) { gPass++; Out("  [OK] AddEntries 热加载：ceshixinci / csxc 立即出 测试新词"); }
        else { gFail++; Out("  [FAIL] AddEntries 热加载失败"); }
    }

    Out("\n== 拼音音节分隔（候选窗拼音行显示） ==");
    {
        struct Case { const char* in; const char* want; };
        Case cases[] = {
            {"zhongguo", "zhong'guo"},
            {"wobuzhidao", "wo'bu'zhi'dao"},
            {"nihao", "ni'hao"},
            {"zongguo", "zong'guo"},
            {"zguo", "z'guo"},
            {"dman", "d'man"},
        };
        for (const auto& c : cases)
        {
            std::string got = PinyinSyllables::Separate(c.in);
            if (got == c.want) { gPass++; Out(std::string("  [OK] ") + c.in + " → " + got); }
            else { gFail++; Out(std::string("  [FAIL] ") + c.in + " → " + got + "，期望 " + c.want); }
        }
        for (const char* raw : {"wsmbzd", "hfk", "sjz"})
        {
            std::string got = PinyinSyllables::Separate(raw);
            if (got == raw) { gPass++; Out(std::string("  [OK] ") + raw + " 原样 → " + got); }
            else { gFail++; Out(std::string("  [FAIL] ") + raw + " → " + got + "，期望原样"); }
        }
        for (char c : std::string("zhong")) engine.Append(c);
        std::wstring disp = engine.DisplayBuffer();
        engine.Cancel();
        if (disp == L"zhong") { gPass++; Out("  [OK] DisplayBuffer(zhong) = zhong"); }
        else { gFail++; Out("  [FAIL] DisplayBuffer(zhong) = " + U(disp)); }
    }

    Out("\n== 整句分词质量（词频 + 相邻成词加成 + 简拼夹全拼） ==");
    {
        auto a = engine.Query("nishishui");
        bool ok = !a.empty() && a[0].text == L"你是谁";
        if (ok) { gPass++; Out("  [OK] nishishui → 你是谁"); }
        else { gFail++; Out("  [FAIL] nishishui 首选=" + (a.empty() ? std::string("(空)") : U(a[0].text))); }

        auto b = engine.Query("wsmbuzhidao");
        ok = !b.empty() && b[0].text == L"为什么不知道";
        if (ok) { gPass++; Out("  [OK] wsmbuzhidao（简拼+全拼）→ 为什么不知道"); }
        else { gFail++; Out("  [FAIL] wsmbuzhidao 首选=" + (b.empty() ? std::string("(空)") : U(b[0].text))); }

        auto c = engine.Query("tashuodehenyoudaoli");
        ok = !c.empty() && (c[0].text == L"他说得很有道理" || c[0].text == L"她说的很有道理" ||
                            c[0].text == L"他说的很有道理" || c[0].text == L"她说得很有道理");
        if (ok) { gPass++; Out("  [OK] tashuodehenyoudaoli → " + U(c[0].text)); }
        else { gFail++; Out("  [FAIL] tashuodehenyoudaoli 首选不对"); }

        auto d = engine.Query("wozaichifan");
        ok = !d.empty() && d[0].text == L"我在吃饭";
        if (ok) { gPass++; Out("  [OK] wozaichifan → 我在吃饭"); }
        else { gFail++; Out("  [FAIL] wozaichifan 首选不对"); }

        auto e = engine.Query("buzhidaozenmeshuo");
        ok = !e.empty() && e[0].text == L"不知道怎么说";
        if (ok) { gPass++; Out("  [OK] buzhidaozenmeshuo → 不知道怎么说"); }
        else { gFail++; Out("  [FAIL] buzhidaozenmeshuo 首选=" + (e.empty() ? std::string("(空)") : U(e[0].text))); }

        auto f = engine.Query("wodediannao");
        ok = !f.empty() && f[0].text == L"我的电脑" && f[0].source == Source::Exact;
        if (ok) { gPass++; Out("  [OK] wodediannao 仍优先精确词 我的电脑<Exact>"); }
        else { gFail++; Out("  [FAIL] wodediannao 首选不对"); }
    }

    Out("\n== 简拼整句（一长串声母首字母自动切词） ==");
    {
        auto a = engine.Query("wsmbzd");
        bool ok = !a.empty() && a[0].text == L"为什么不知道";
        if (ok) { gPass++; Out("  [OK] wsmbzd → 为什么不知道"); }
        else { gFail++; Out("  [FAIL] wsmbzd 首选=" + (a.empty() ? std::string("(空)") : U(a[0].text))); }

        auto b = engine.Query("qwert");
        ok = b.empty();
        if (ok) { gPass++; Out("  [OK] qwert 不被拆成乱码整句"); }
        else { gFail++; Out("  [FAIL] qwert 候选: " + JoinTexts(b, 5)); }

        auto c = engine.Query("dman");
        ok = !c.empty() && c[0].text == L"动漫";
        if (ok) { gPass++; Out("  [OK] dman 仍首选 动漫（没被简拼整句抢走）"); }
        else { gFail++; Out("  [FAIL] dman 首选=" + (c.empty() ? std::string("(空)") : U(c[0].text))); }

        auto d = engine.Query("nhya");
        ok = !d.empty() && d[0].text == L"你好呀";
        if (ok) { gPass++; Out("  [OK] nhya → 你好呀"); }
        else { gFail++; Out("  [FAIL] nhya 首选=" + (d.empty() ? std::string("(空)") : U(d[0].text))); }
    }

    Out("\n== 联想词（提交后以该词开头的常用后续词） ==");
    {
        auto a = engine.Associate(L"中国", 20);
        bool ok = !a.empty() && [&]() {
            for (const auto& c : a)
                if (!StartsWithW(c.text, L"中国") || c.text.size() <= 2 || c.source != Source::Assoc) return false;
            return true;
        }();
        if (ok) { gPass++; Out("  [OK] 中国 联想正常"); }
        else { gFail++; Out("  [FAIL] 中国 联想异常"); }

        auto b = engine.Associate(L"我", 20);
        ok = !b.empty() && ContainsText(b, L"我们", 20);
        if (ok) { gPass++; Out("  [OK] 我 → 含 我们"); }
        else { gFail++; Out("  [FAIL] 我 联想不含 我们"); }

        auto c = engine.Associate(L"这个界面没有动漫风格", 20);
        ok = c.empty();
        if (ok) { gPass++; Out("  [OK] 很长的词不再联想（返回空）"); }
        else { gFail++; Out("  [FAIL] 长词联想非空"); }
    }

    Out("\n== 用户词频学习 ==");
    {
        auto listBefore = engine.Query("nihao");
        if (listBefore.size() >= 3)
        {
            Candidate target = listBefore[2];
            for (char c : std::string("nihao")) engine.Append(c);
            Candidate chosen;
            engine.Commit(2, chosen);
            engine.Cancel();
            auto after = engine.Query("nihao");
            bool ok = !after.empty() && after[0].text == target.text;
            if (ok) { gPass++; Out("  [OK] 学习后 " + U(target.text) + " 升到第 1 位"); }
            else { gFail++; Out("  [FAIL] 学习后首位是 " + (after.empty() ? std::string("(空)") : U(after[0].text))); }

            UserDictionary user2(tmpUser);
            PinyinDictionary dict2 = PinyinDictionary::Load(dictPath, &user2);
            PinyinEngine engine2(dict2, user2);
            auto reloaded = engine2.Query("nihao");
            if (!reloaded.empty() && reloaded[0].text == target.text) { gPass++; Out("  [OK] 重启后词频仍在: " + U(target.text) + " 仍排第 1"); }
            else { gFail++; Out("  [FAIL] 重启后词频丢失"); }
        }
        else
        {
            gFail++;
            Out("  [FAIL] nihao 候选不足 3 个");
        }
    }

    Out("\n== 功能开关（设置窗口里的开关） ==");
    {
        ImeSettings st;
        st.fuzzy = false; st.assoc = false; st.learning = false; st.correction = false; st.segment = false;
        st.syllableSeparator = false; st.chinesePunct = false; st.showStatusBar = false; st.autoStart = true;
        std::wstring stPath = std::wstring(tmpDir) + L"mengpin_settings_test.tsv";
        st.Save(stPath);
        ImeSettings ld = ImeSettings::Load(stPath);
        bool ok = !ld.fuzzy && !ld.assoc && !ld.learning && !ld.correction && !ld.segment &&
                  !ld.syllableSeparator && !ld.chinesePunct && !ld.showStatusBar && ld.autoStart;
        if (ok) { gPass++; Out("  [OK] 9 个开关保存到 settings.tsv 后读回一致"); }
        else { gFail++; Out("  [FAIL] 设置读回不一致"); }

        std::wstring uPath = std::wstring(tmpDir) + L"mengpin_settings_user.tsv";
        DeleteFileW(uPath.c_str());
        UserDictionary u3(uPath);
        PinyinDictionary d3 = PinyinDictionary::Load(dictPath, &u3);
        PinyinEngine e3(d3, u3, ld);

        auto q1 = e3.Query("zongguo");
        ok = true;
        for (const auto& c : q1) if (c.text == L"中国") ok = false;
        if (ok) { gPass++; Out("  [OK] 模糊音关 → zongguo 不再出 中国"); }
        else { gFail++; Out("  [FAIL] 模糊音关后 zongguo 仍有 中国"); }

        auto q2 = e3.Query("jintiantianqizhenhao");
        ok = true;
        for (const auto& c : q2) if (c.text == L"今天天气真好") ok = false;
        if (ok) { gPass++; Out("  [OK] 自动分词关 → jintiantianqizhenhao 不再拼出 今天天气真好"); }
        else { gFail++; Out("  [FAIL] 分词关后仍出整句"); }

        auto q3 = e3.Query("huanchegn");
        ok = q3.empty();
        if (ok) { gPass++; Out("  [OK] 智能纠错关 → huanchegn 不再自动纠正"); }
        else { gFail++; Out("  [FAIL] 纠错关后候选: " + JoinTexts(q3, 5)); }

        for (char c : std::string("zhongguo")) e3.Append(c);
        ok = e3.DisplayBuffer() == L"zhongguo";
        e3.Cancel();
        if (ok) { gPass++; Out("  [OK] 音节分隔关 → 显示原串 zhongguo"); }
        else { gFail++; Out("  [FAIL] 音节分隔关后显示: " + U(e3.DisplayBuffer())); }

        for (char c : std::string("nihao")) e3.Append(c);
        Candidate picked;
        bool gotPicked = e3.Commit(1, picked);
        ok = gotPicked && u3.Snapshot().empty();
        if (ok) { gPass++; Out("  [OK] 词频学习关 → 选词后不写入用户词库"); }
        else { gFail++; Out("  [FAIL] 学习关后用户词库仍有记录"); }

        std::wstring uPath2 = std::wstring(tmpDir) + L"mengpin_settings_user2.tsv";
        DeleteFileW(uPath2.c_str());
        UserDictionary u4(uPath2);
        PinyinDictionary d4 = PinyinDictionary::Load(dictPath, &u4);
        PinyinEngine e4(d4, u4, ImeSettings{});
        auto q4 = e4.Query("jintiantianqizhenhao");
        auto q5 = e4.Query("zongguo");
        ok = !q4.empty() && q4[0].text == L"今天天气真好" && !q5.empty() && q5[0].text == L"中国";
        if (ok) { gPass++; Out("  [OK] 开关全开时：整句分词、模糊音一切照旧"); }
        else { gFail++; Out("  [FAIL] 默认全开时: " + (q4.empty() ? std::string("(空)") : U(q4[0].text)) + " / " + (q5.empty() ? std::string("(空)") : U(q5[0].text))); }
    }

    Out("\n== 搜狗式设置项（四页设置窗口新增的开关） ==");
    {
        ImeSettings st2;
        st2.traditional = true; st2.startEnglish = true; st2.initials = false; st2.shiftToggle = false;
        st2.commitRawOnToggle = false; st2.ctrlDotPunct = false; st2.punctPair = false; st2.followCaret = false;
        st2.candidateCount = 9;
        std::wstring stPath2 = std::wstring(tmpDir) + L"mengpin_settings_test2.tsv";
        st2.Save(stPath2);
        ImeSettings ld2 = ImeSettings::Load(stPath2);
        bool ok = ld2.traditional && ld2.startEnglish && !ld2.initials && !ld2.shiftToggle &&
                  !ld2.commitRawOnToggle && !ld2.ctrlDotPunct && !ld2.punctPair && !ld2.followCaret &&
                  ld2.candidateCount == 9 && ld2.fuzzy && ld2.assoc && ld2.segment && ld2.chinesePunct;
        if (ok) { gPass++; Out("  [OK] 新增 10 项设置保存后读回一致（候选项数 9）"); }
        else { gFail++; Out("  [FAIL] 新增设置读回不一致 count=" + std::to_string(ld2.candidateCount)); }

        ImeSettings afterReset = ImeSettings::Load(stPath2);
        afterReset.ResetToDefaults();
        ok = afterReset.fuzzy && afterReset.assoc && !afterReset.traditional && afterReset.candidateCount == 5 &&
             afterReset.initials && afterReset.punctPair;
        if (ok) { gPass++; Out("  [OK] 「恢复默认」把全部开关还原（简体 / 中文 / 5 候选 / 全开）"); }
        else { gFail++; Out("  [FAIL] 恢复默认后仍有项不对"); }

        std::wstring uPath3 = std::wstring(tmpDir) + L"mengpin_settings_user3.tsv";
        DeleteFileW(uPath3.c_str());
        ImeSettings noInit;
        noInit.initials = false;
        UserDictionary udNoInit(uPath3);
        PinyinDictionary d5 = PinyinDictionary::Load(dictPath, &udNoInit);
        PinyinEngine e5(d5, udNoInit, noInit);
        auto qn1 = e5.Query("nh");
        auto qn2 = e5.Query("wsmbzd");
        auto qn3 = e5.Query("dman");
        auto qn4 = e5.Query("nihao");
        bool noInitOk = true;
        for (const auto& c : qn1) if (c.source == Source::Initials) noInitOk = false;
        for (const auto& c : qn2) if (c.text == L"为什么不知道") noInitOk = false;
        for (const auto& c : qn3) if (c.text == L"动漫") noInitOk = false;
        ok = noInitOk && !qn4.empty() && qn4[0].text == L"你好";
        if (ok) { gPass++; Out("  [OK] 首字母简拼关 → nh / wsmbzd / dman 不出简拼混拼，nihao 仍是 你好"); }
        else { gFail++; Out("  [FAIL] 首字母简拼关后行为不对"); }

        ImeSettings pageCfg;
        pageCfg.candidateCount = 8;
        PinyinEngine ePage(d5, udNoInit, pageCfg);
        for (char c : std::string("ni")) ePage.Append(c);
        int pageSize8 = ePage.PageSize(), candCount = (int)ePage.Candidates().size(), pageCount8 = ePage.PageCount();
        ePage.Cancel();
        ok = pageSize8 == 8 && candCount >= 9 && pageCount8 == (candCount + 7) / 8;
        if (ok) { gPass++; Out("  [OK] 候选项数 8 → PageSize=8，共 " + std::to_string(candCount) + " 个候选分 " + std::to_string(pageCount8) + " 页"); }
        else { gFail++; Out("  [FAIL] 候选项数 8 时 PageSize=" + std::to_string(pageSize8)); }

        ImeSettings hiCfg;
        hiCfg.candidateCount = 99;
        ImeSettings loCfg;
        loCfg.candidateCount = 1;
        PinyinEngine eClampHi(d5, udNoInit, hiCfg);
        PinyinEngine eClampLo(d5, udNoInit, loCfg);
        ok = eClampHi.PageSize() == 9 && eClampLo.PageSize() == 5;
        if (ok) { gPass++; Out("  [OK] 候选项数越界夹回 5~9（99→9，1→5）"); }
        else { gFail++; Out("  [FAIL] 夹回失败"); }

        std::wstring uPath4 = std::wstring(tmpDir) + L"mengpin_clear_user.tsv";
        DeleteFileW(uPath4.c_str());
        UserDictionary ud4(uPath4);
        PinyinDictionary d6 = PinyinDictionary::Load(dictPath, &ud4);
        PinyinEngine e6(d6, ud4, ImeSettings{});
        std::wstring baseFirst = e6.Query("nihao")[0].text;
        for (char c : std::string("nihao")) e6.Append(c);
        Candidate pickedClear;
        e6.Commit(2, pickedClear);
        bool learned = !pickedClear.text.empty() && !ud4.Snapshot().empty() && e6.Query("nihao")[0].text == pickedClear.text;
        e6.ClearUserLearning();
        std::wstring topAfterClear = e6.Query("nihao")[0].text;
        ok = learned && ud4.Snapshot().empty() && topAfterClear == baseFirst;
        if (ok) { gPass++; Out("  [OK] 清空用户词库 → 学习记录清零，首位回到 " + U(baseFirst)); }
        else { gFail++; Out("  [FAIL] 清空用户词库后 learned=" + std::to_string(learned) + " 剩余=" + std::to_string(ud4.Snapshot().size())); }
    }

    Out("\n== 萌拼双拼（自研方案） ==");
    {
        std::wstring spUserPath = std::wstring(tmpDir) + L"mengpin_shuangpin_user.tsv";
        DeleteFileW(spUserPath.c_str());
        UserDictionary spUser(spUserPath);
        PinyinDictionary spDict = PinyinDictionary::Load(dictPath, &spUser);
        ImeSettings spCfg;
        spCfg.shuangpin = "mengpin";
        spCfg.learning = false;
        PinyinEngine sp(spDict, spUser, spCfg);
        auto feed = [](PinyinEngine& e, const std::string& keys) {
            e.Cancel();
            for (char c : keys) e.Append(c);
        };
        auto topOf = [](PinyinEngine& e) -> std::wstring {
            return e.Candidates().empty() ? L"(空)" : e.Candidates()[0].text;
        };
        auto fullTop = [&sp](const std::string& full) -> std::wstring {
            std::vector<Candidate> list = sp.Query(full);
            return list.empty() ? L"(空)" : list[0].text;
        };
        auto findCandidate = [](PinyinEngine& e, const std::wstring& text) -> int {
            for (int i = 0; i < (int)e.Candidates().size(); i++)
                if (e.Candidates()[i].text == text) return i;
            return -1;
        };

        feed(sp, "nihc");
        bool ok = topOf(sp) == L"你好" && sp.DisplayBuffer() == L"ni'hao";
        if (ok) { gPass++; Out("  [OK] nihc → 你好（显示 ni'hao）"); }
        else { gFail++; Out("  [FAIL] nihc → " + U(topOf(sp)) + " 显示 " + U(sp.DisplayBuffer())); }

        feed(sp, "vn");
        std::wstring vn = topOf(sp);
        feed(sp, "ul");
        std::wstring ul = topOf(sp);
        feed(sp, "wodedmnc");
        std::wstring sentence = topOf(sp);
        ok = vn == L"中" && ul == L"双" && sentence == L"我的电脑";
        if (ok) { gPass++; Out("  [OK] vn → 中、ul → 双、wodedmnc → 我的电脑"); }
        else { gFail++; Out("  [FAIL] vn=" + U(vn) + " ul=" + U(ul) + " wodedmnc=" + U(sentence)); }

        // 零声母：首字母 + 韵母键，单韵母双写
        feed(sp, "ad");
        std::wstring spAi = topOf(sp);
        feed(sp, "aa");
        std::wstring spAa = topOf(sp);
        feed(sp, "ah");
        std::wstring spAng = topOf(sp);
        feed(sp, "oz");
        std::wstring spOu = topOf(sp);
        feed(sp, "er");
        std::wstring spEr = topOf(sp);
        ok = spAi == fullTop("ai") && spAa == L"啊" && spAng == fullTop("ang") &&
             spOu == fullTop("ou") && spEr == fullTop("er");
        if (ok) { gPass++; Out("  [OK] 零声母 ad/aa/ah/oz/er → " + U(spAi) + "/" + U(spAa) + "/" + U(spAng) + "/" + U(spOu) + "/" + U(spEr)); }
        else { gFail++; Out("  [FAIL] 零声母 ad=" + U(spAi) + " aa=" + U(spAa) + " ah=" + U(spAng) + " oz=" + U(spOu) + " er=" + U(spEr)); }

        // 互斥韵母共用按键：y(ing/uai)、x(ia/ua)、n(ong/iong)、l(iang/uang)
        feed(sp, "my");
        std::wstring my = topOf(sp);
        feed(sp, "ky");
        std::wstring ky = topOf(sp);
        feed(sp, "hx");
        std::wstring hx = topOf(sp);
        feed(sp, "qx");
        std::wstring qx = topOf(sp);
        feed(sp, "vn");
        std::wstring vn2 = topOf(sp);
        feed(sp, "xn");
        std::wstring xn = topOf(sp);
        feed(sp, "gl");
        std::wstring gl = topOf(sp);
        feed(sp, "ll");
        std::wstring ll = topOf(sp);
        ok = my == fullTop("ming") && ky == L"快" && hx == fullTop("hua") && qx == fullTop("qia") &&
             vn2 == fullTop("zhong") && xn == fullTop("xiong") && gl == fullTop("guang") && ll == fullTop("liang");
        if (ok) { gPass++; Out("  [OK] 共用键 my/ky/hx/qx/xn/gl/ll → " + U(my) + "/" + U(ky) + "/" + U(hx) + "/" + U(qx) + "/" + U(xn) + "/" + U(gl) + "/" + U(ll)); }
        else { gFail++; Out("  [FAIL] 共用键 my=" + U(my) + " ky=" + U(ky) + " hx=" + U(hx) + " qx=" + U(qx) + " xn=" + U(xn) + " gl=" + U(gl) + " ll=" + U(ll)); }

        // ü 相关：v 键在 j/q/x/y 后写作 u，在 n/l 后写作 v
        feed(sp, "jv");
        std::wstring jv = topOf(sp);
        feed(sp, "nv");
        std::wstring nv = topOf(sp);
        feed(sp, "xt");
        std::wstring xt = topOf(sp);
        feed(sp, "lt");
        std::wstring lt = topOf(sp);
        ok = jv == fullTop("ju") && nv == L"女" && xt == fullTop("xue") && lt == fullTop("lve");
        if (ok) { gPass++; Out("  [OK] ü 韵 jv/nv/xt/lt → " + U(jv) + "/" + U(nv) + "/" + U(xt) + "/" + U(lt)); }
        else { gFail++; Out("  [FAIL] ü 韵 jv=" + U(jv) + " nv=" + U(nv) + " xt=" + U(xt) + " lt=" + U(lt)); }

        // 双拼下 v 同时是声母 zh：v+字母按双拼，v+数字仍进 V 模式
        feed(sp, "vi");
        std::wstring spVi = topOf(sp);
        feed(sp, "v123");
        std::wstring spVmode = topOf(sp);
        ok = spVi == fullTop("zhi") && spVmode == L"一百二十三";
        if (ok) { gPass++; Out("  [OK] vi → " + U(spVi) + "，v123 → 一百二十三"); }
        else { gFail++; Out("  [FAIL] vi=" + U(spVi) + " v123=" + U(spVmode)); }

        // 双拼逐字选词：选“你”后保留第二音节按键 hc
        feed(sp, "nihc");
        int niIdx = -1;
        for (int i = 0; i < (int)sp.Candidates().size(); i++)
            if (sp.Candidates()[i].text == L"你" && sp.Candidates()[i].source == Source::SingleChar) { niIdx = i; break; }
        Candidate part;
        bool partDone = niIdx >= 0 ? sp.Commit(niIdx, part) : false;
        bool previewOk = niIdx >= 0 && !partDone && sp.IsComposing() &&
                         sp.DisplayBuffer().find(L'你') != std::wstring::npos &&
                         sp.DisplayBuffer().find(L"hao") != std::wstring::npos;
        int haoIdx = findCandidate(sp, L"好");
        Candidate done;
        bool doneOk = haoIdx >= 0 ? sp.Commit(haoIdx, done) : false;
        ok = previewOk && doneOk && done.text == L"你好" && !sp.IsComposing();
        if (ok) { gPass++; Out("  [OK] 逐字选词：nihc 选“你”后保留 hao，再选“好”上屏 你好"); }
        else { gFail++; Out("  [FAIL] 逐字选词 preview=" + std::to_string(previewOk) + " done=" + U(done.text)); }

        // 双拼音节点选：点选“电”后把剩余全拼 nao 还原成按键 nc
        feed(sp, "wodedmnc");
        bool focusOk = sp.FocusSyllable(2);
        int dianIdx = focusOk ? findCandidate(sp, L"电") : -1;
        Candidate dianPick;
        bool dianDone = dianIdx >= 0 ? sp.Commit(dianIdx, dianPick) : false;
        int naoIdx = findCandidate(sp, L"脑");
        Candidate naoPick;
        bool naoDone = naoIdx >= 0 ? sp.Commit(naoIdx, naoPick) : false;
        ok = focusOk && !dianDone && naoDone && naoPick.text == L"我的电脑";
        if (ok) { gPass++; Out("  [OK] 音节点选：wodedmnc 选“电”后剩余按键还原为 nc，完成 我的电脑"); }
        else { gFail++; Out("  [FAIL] 音节点选 focus=" + std::to_string(focusOk) + " dianIdx=" + std::to_string(dianIdx) + " naoIdx=" + std::to_string(naoIdx) + " text=" + U(naoPick.text)); }

        // 退格只删一个按键
        feed(sp, "nihc");
        sp.Backspace();
        ok = sp.IsComposing() && sp.DisplayBuffer() == L"ni'h" && !sp.Candidates().empty();
        if (ok) { gPass++; Out("  [OK] 退格 nihc → ni'h，候选仍可用"); }
        else { gFail++; Out("  [FAIL] 退格后显示 " + U(sp.DisplayBuffer())); }

        // 设置读写：shuangpin 字段可保存、可重新读取；非本方案名称回退为全拼
        std::wstring spCfgPath = std::wstring(tmpDir) + L"mengpin_sp_settings.tsv";
        spCfg.Save(spCfgPath);
        ImeSettings reloaded = ImeSettings::Load(spCfgPath);
        ok = reloaded.shuangpin == "mengpin";
        if (ok) { gPass++; Out("  [OK] 设置保存并重读后 shuangpin=mengpin"); }
        else { gFail++; Out("  [FAIL] 设置重读后 shuangpin=" + reloaded.shuangpin); }

        std::wstring badCfgPath = std::wstring(tmpDir) + L"mengpin_sp_bad_settings.tsv";
        WriteWholeFile(badCfgPath, std::string("shuangpin=unknown\nfuzzy=1\n"));
        ImeSettings badCfg = ImeSettings::Load(badCfgPath);
        ok = badCfg.shuangpin.empty();
        if (ok) { gPass++; Out("  [OK] 未知方案名被忽略，保持全拼"); }
        else { gFail++; Out("  [FAIL] 非本方案名称未被忽略: " + badCfg.shuangpin); }
    }

    Out("\n== V 模式 ==");
    Check("v123", L"一百二十三", {});
    Check("v123", nullptr, {L"壹佰贰拾叁"}, 3);
    Check("v2026.12.20", L"2026年12月20日", {});
    Check("v2026.12.20", nullptr, {L"二〇二六年十二月二十日"}, 2);
    Check("v1+2*3", L"7", {});
    Check("vhello", L"hello", {});

    Out("\n== 简拼逐字选择 ==");
    {
        std::wstring seqUserPath = std::wstring(tmpDir) + L"mengpin_seq_user.tsv";
        DeleteFileW(seqUserPath.c_str());
        UserDictionary seqUser(seqUserPath);
        PinyinDictionary seqDict = PinyinDictionary::Load(dictPath, &seqUser);
        PinyinEngine seq(seqDict, seqUser, ImeSettings{});
        for (char c : std::string("nh")) seq.Append(c);
        int niIndex = -1;
        for (int i = 0; i < (int)seq.Candidates().size(); i++)
            if (seq.Candidates()[i].text == L"你" && seq.Candidates()[i].source == Source::SingleChar) { niIndex = i; break; }
        Candidate partial;
        bool partialCommitted = niIndex >= 0 ? seq.Commit(niIndex, partial) : false;
        bool preview = niIndex >= 10 && !partialCommitted && seq.IsComposing() &&
                       seq.DisplayBuffer().find(L'你') != std::wstring::npos &&
                       seq.DisplayBuffer().find(L'h') != std::wstring::npos;
        if (preview) { gPass++; Out("  [OK] nh 词语后提供逐字候选，选“你”后保留 h：" + U(seq.DisplayBuffer())); }
        else { gFail++; Out("  [FAIL] 逐字预选 index=" + std::to_string(niIndex) + " Display=" + U(seq.DisplayBuffer())); }

        int haoIndex = -1;
        for (int i = 0; i < (int)seq.Candidates().size(); i++)
            if (seq.Candidates()[i].text == L"好") { haoIndex = i; break; }
        Candidate completed;
        bool completedOk = haoIndex >= 0 ? seq.Commit(haoIndex, completed) : false;
        if (completedOk && completed.text == L"你好" && !seq.IsComposing()) { gPass++; Out("  [OK] 再选“好”后一次上屏“你好”并结束组合"); }
        else { gFail++; Out("  [FAIL] 逐字完成失败"); }
    }

    Out("\n== 性能 ==");
    {
        const char* inputs[] = {"n", "ni", "nih", "niha", "nihao", "zhongguo", "wodediannao", "sjz", "nh", "jintiantianqizhenhao"};
        for (const char* s : inputs)
        {
            auto p0 = std::chrono::steady_clock::now();
            size_t count = 0;
            for (int i = 0; i < 50; i++) count = engine.Query(s).size();
            auto p1 = std::chrono::steady_clock::now();
            double avg = std::chrono::duration<double, std::milli>(p1 - p0).count() / 50.0;
            char buf[160];
            std::snprintf(buf, sizeof buf, "  %-22s %4zu 个候选, 平均 %.2f ms/次", s, count, avg);
            Out(buf);
        }
    }

    char summary[128];
    std::snprintf(summary, sizeof summary, "\n结果: %d 通过, %d 失败", gPass, gFail);
    Out(summary);
    return gFail == 0 ? 0 : 1;
}
