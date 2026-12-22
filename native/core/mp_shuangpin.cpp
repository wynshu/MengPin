#include "mp_shuangpin.h"
#include "mp_syllables.h"
#include <vector>

// ---------------------------------------------------------------------------
// 萌拼双拼（MengPin 自研方案，v1）
//
// 设计原则：
//   1. 单韵母与单字母声母保持原键：a/o/e/i/u/ü 各归其键，zh/ch/sh 放在空出来的 v/i/u。
//   2. 复韵母按“声母 + 韵母键正好拼出一个常用音节”就近摆放：
//        b→in(bin)  c→ao(cao)  d→ai(dai)  f→en(fen)  g→eng(geng)  h→ang(hang)
//        j→iao(jiao) k→un(kun)  m→ian(mian) n→ong(nong) p→ie(pie)  q→iu(qiu)
//        s→an(san)   t→ue(yue)  w→ei(wei)  x→ia(xia)   y→ing(ying) z→ou(zou)
//        r→uan(ruan，兼零声母 er)  l→iang/uang(liang/huang)  v→ui/ü
//   3. 零声母规则统一为“首字母 + 韵母键”，单韵母双写：
//        a→aa  ai→ad  an→as  ang→ah  ao→ac
//        e→ee  ei→ew  en→ef  eng→eg  er→er
//        o→oo  ou→oz
//   4. 互斥韵母共用按键（按声母区分）：
//        y: ing / uai（g k h zh ch sh 后为 uai，其余为 ing）
//        l: iang / uang、x: ia / ua（g k h zh ch sh 后为 uang/ua，其余为 iang/ia）
//        n: ong / iong（j q x 后为 iong）
//        o: o / uo（b p m f 与 w y 后为 o）
//        v: ui / ü（j q x y 后写作 u，n l 后写作 v）
//        t: ue / ve（n l 后写作 ve）
// ---------------------------------------------------------------------------

namespace mp {

namespace {

struct ZeroInit
{
    const char* code;
    const char* syllable;
};

// 零声母编码表：首字母 + 韵母键，单韵母双写。
const ZeroInit kZeroTable[] = {
    {"aa", "a"}, {"ad", "ai"}, {"as", "an"}, {"ah", "ang"}, {"ac", "ao"},
    {"ee", "e"}, {"ew", "ei"}, {"ef", "en"}, {"eg", "eng"}, {"er", "er"},
    {"oo", "o"}, {"oz", "ou"},
};

bool IsMengpin(const std::string& name) { return name == "mengpin"; }

bool IsZeroInitialKey(char k) { return k == 'a' || k == 'e' || k == 'o'; }
bool IsRetroflexGroup(char k) { return k == 'g' || k == 'k' || k == 'h' || k == 'v' || k == 'i' || k == 'u'; }
bool IsJqxy(char k) { return k == 'j' || k == 'q' || k == 'x' || k == 'y'; }
bool IsJqx(char k) { return k == 'j' || k == 'q' || k == 'x'; }
bool IsNl(char k) { return k == 'n' || k == 'l'; }
bool IsBpmf(char k) { return k == 'b' || k == 'p' || k == 'm' || k == 'f'; }

std::string InitialFromKey(char k)
{
    if (k == 'v') return "zh";
    if (k == 'i') return "ch";
    if (k == 'u') return "sh";
    return std::string(1, k);
}

char KeyFromInitial(const std::string& init)
{
    if (init == "zh") return 'v';
    if (init == "ch") return 'i';
    if (init == "sh") return 'u';
    return init.empty() ? 0 : init[0];
}

// 第二键（韵母键）在给定声母键下的完整韵母拼写；无法识别返回空串。
const char* FinalForKey(char k1, char k2)
{
    switch (k2)
    {
    case 'a': return "a";
    case 'b': return "in";
    case 'c': return "ao";
    case 'd': return "ai";
    case 'e': return "e";
    case 'f': return "en";
    case 'g': return "eng";
    case 'h': return "ang";
    case 'i': return "i";
    case 'j': return "iao";
    case 'k': return "un";
    case 'l': return IsRetroflexGroup(k1) ? "uang" : "iang";
    case 'm': return "ian";
    case 'n': return IsJqx(k1) ? "iong" : "ong";
    case 'o': return (IsBpmf(k1) || k1 == 'w' || k1 == 'y') ? "o" : "uo";
    case 'p': return "ie";
    case 'q': return "iu";
    case 'r': return "uan";
    case 's': return "an";
    case 't': return IsNl(k1) ? "ve" : "ue";
    case 'u': return "u";
    case 'v':
        if (IsJqxy(k1)) return "u";
        if (IsNl(k1)) return "v";
        return "ui";
    case 'w': return "ei";
    case 'x': return IsRetroflexGroup(k1) ? "ua" : "ia";
    case 'y': return IsRetroflexGroup(k1) ? "uai" : "ing";
    case 'z': return "ou";
    default: return "";
    }
}

bool LookupZeroInitial(char k1, char k2, std::string& out)
{
    if (!IsZeroInitialKey(k1)) return false;
    for (const ZeroInit& z : kZeroTable)
    {
        if (z.code[0] == k1 && z.code[1] == k2)
        {
            out = z.syllable;
            return true;
        }
    }
    out.assign(1, k1);
    return true;
}

std::string DecodePair(char k1, char k2)
{
    std::string zero;
    if (LookupZeroInitial(k1, k2, zero)) return zero;
    return InitialFromKey(k1) + FinalForKey(k1, k2);
}

// 单个按键（未敲完的音节）对应的全拼前缀。
std::string DecodePartial(char k1)
{
    if (IsZeroInitialKey(k1)) return std::string(1, k1);
    return InitialFromKey(k1);
}

const char* KeyForFinal(const std::string& fin)
{
    struct Pair { const char* fin; char key; };
    static const Pair kMap[] = {
        {"a", 'a'}, {"o", 'o'}, {"e", 'e'}, {"i", 'i'}, {"u", 'u'}, {"v", 'v'},
        {"ai", 'd'}, {"ei", 'w'}, {"ui", 'v'}, {"ao", 'c'}, {"ou", 'z'}, {"iu", 'q'},
        {"ie", 'p'}, {"ue", 't'}, {"ve", 't'}, {"an", 's'}, {"en", 'f'}, {"in", 'b'},
        {"un", 'k'}, {"ang", 'h'}, {"eng", 'g'}, {"ing", 'y'}, {"ong", 'n'},
        {"ia", 'x'}, {"ian", 'm'}, {"iang", 'l'}, {"iao", 'j'}, {"iong", 'n'},
        {"ua", 'x'}, {"uai", 'y'}, {"uan", 'r'}, {"uang", 'l'}, {"uo", 'o'},
    };
    for (const Pair& p : kMap)
        if (fin == p.fin) return &p.key;
    return nullptr;
}

std::string EncodeSyllable(const std::string& syl)
{
    if (syl.empty()) return "";
    // 零声母音节直接查表
    if (IsZeroInitialKey(syl[0]))
    {
        for (const ZeroInit& z : kZeroTable)
            if (syl == z.syllable) return std::string(z.code, 2);
    }
    std::string init, fin;
    if (syl.rfind("zh", 0) == 0) { init = "zh"; fin = syl.substr(2); }
    else if (syl.rfind("ch", 0) == 0) { init = "ch"; fin = syl.substr(2); }
    else if (syl.rfind("sh", 0) == 0) { init = "sh"; fin = syl.substr(2); }
    else { init = syl.substr(0, 1); fin = syl.substr(1); }
    // j/q/x/y 后的 u、ue 实际是 ü、üe
    if (IsJqxy(init[0]))
    {
        if (fin == "u") fin = "v";
        else if (fin == "ue") fin = "ve";
    }
    const char* fk = KeyForFinal(fin);
    char ik = KeyFromInitial(init);
    if (!fk || !ik) return syl;
    std::string out;
    out.push_back(ik);
    out.push_back(*fk);
    return out;
}

} // namespace

std::string NormalizeShuangpinName(const std::string& raw)
{
    std::string s;
    for (char c : raw)
    {
        if (c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
        if (c >= 'A' && c <= 'Z') c = (char)(c - 'A' + 'a');
        s.push_back(c);
    }
    if (s.empty() || s == "off" || s == "0" || s == "none" || s == "no" || s == "false") return "";
    if (s == "mengpin" || s == "mp" || s == "meng") return "mengpin";
    return "";
}

bool ShuangpinEnabled(const std::string& schemeName)
{
    return IsMengpin(schemeName);
}

std::string ShuangpinToFull(const std::string& keys, const std::string& schemeName)
{
    if (!IsMengpin(schemeName)) return keys;
    std::string out;
    size_t i = 0, n = keys.size();
    while (i < n)
    {
        char k1 = keys[i];
        if (k1 < 'a' || k1 > 'z') { out.push_back(k1); i++; continue; }
        if (i + 1 >= n)
        {
            out += DecodePartial(k1);
            i += 1;
            continue;
        }
        char k2 = keys[i + 1];
        if (k2 < 'a' || k2 > 'z')
        {
            out += DecodePartial(k1);
            i += 1;
            continue;
        }
        out += DecodePair(k1, k2);
        i += 2;
    }
    return out;
}

std::string ShuangpinFromFull(const std::string& full, const std::string& schemeName)
{
    if (!IsMengpin(schemeName)) return full;
    std::vector<std::string> parts = PinyinSyllables::SplitSyllables(full);
    if (parts.empty()) return full;
    std::string out;
    for (const std::string& p : parts) out += EncodeSyllable(p);
    return out;
}

} // namespace mp
