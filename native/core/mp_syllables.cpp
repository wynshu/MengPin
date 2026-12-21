#include "mp_syllables.h"
#include <unordered_set>
#include <algorithm>
#include <climits>

namespace mp {

namespace {

struct SyllableTable
{
    std::unordered_set<std::string> valid;
    std::unordered_set<std::string> prefixes;

    SyllableTable()
    {
        static const char* kTable =
            "a ai an ang ao e ei en eng er o ou "
            "ba bai ban bang bao bei ben beng bi bian biao bie bin bing bo bu "
            "pa pai pan pang pao pei pen peng pi pian piao pie pin ping po pou pu "
            "ma mai man mang mao me mei men meng mi mian miao mie min ming miu mo mou mu "
            "fa fan fang fei fen feng fo fou fu "
            "da dai dan dang dao de dei den deng di dia dian diao die ding diu dong dou du duan dui dun duo "
            "ta tai tan tang tao te teng ti tian tiao tie ting tong tou tu tuan tui tun tuo "
            "na nai nan nang nao ne nei nen neng ni nian niang niao nie nin ning niu nong nou nu nuan nue nuo nv "
            "la lai lan lang lao le lei leng li lia lian liang liao lie lin ling liu lo long lou lu luan lue lun luo lv "
            "ga gai gan gang gao ge gei gen geng gong gou gu gua guai guan guang gui gun guo "
            "ka kai kan kang kao ke kei ken keng kong kou ku kua kuai kuan kuang kui kun kuo "
            "ha hai han hang hao he hei hen heng hong hou hu hua huai huan huang hui hun huo "
            "ji jia jian jiang jiao jie jin jing jiong jiu ju juan jue jun "
            "qi qia qian qiang qiao qie qin qing qiong qiu qu quan que qun "
            "xi xia xian xiang xiao xie xin xing xiong xiu xu xuan xue xun "
            "zha zhai zhan zhang zhao zhe zhei zhen zheng zhi zhong zhou zhu zhua zhuai zhuan zhuang zhui zhun zhuo "
            "cha chai chan chang chao che chen cheng chi chong chou chu chua chuai chuan chuang chui chun chuo "
            "sha shai shan shang shao she shei shen sheng shi shou shu shua shuai shuan shuang shui shun shuo "
            "re ren reng ri rong rou ru rua ruan rui run ruo "
            "za zai zan zang zao ze zei zen zeng zi zong zou zu zuan zui zun zuo "
            "ca cai can cang cao ce cen ceng ci cong cou cu cuan cui cun cuo "
            "sa sai san sang sao se sen seng si song sou su suan sui sun suo "
            "ya yan yang yao ye yi yin ying yo yong you yu yuan yue yun "
            "wa wai wan wang wei wen weng wo wu";
        std::string cur;
        for (const char* p = kTable;; ++p)
        {
            if (*p == ' ' || *p == '\0')
            {
                if (!cur.empty())
                {
                    valid.insert(cur);
                    for (size_t len = 1; len < cur.size(); len++) prefixes.insert(cur.substr(0, len));
                    cur.clear();
                }
                if (*p == '\0') break;
            }
            else
            {
                cur.push_back(*p);
            }
        }
    }
};

const SyllableTable& Table()
{
    static const SyllableTable t;
    return t;
}

} // namespace

bool PinyinSyllables::IsSyllable(const std::string& s)
{
    if (s.size() < 2) return false;
    return Table().valid.count(s) > 0;
}

std::vector<std::string> PinyinSyllables::SplitSyllables(const std::string& input)
{
    std::vector<std::string> parts;
    if (input.size() < 2) return parts;
    for (char c : input)
        if (c < 'a' || c > 'z') return parts;

    int n = (int)input.size();
    const int Inf = INT_MAX / 2;
    std::vector<int> dp(n + 1, Inf), prev(n + 1, -1);
    dp[0] = 0;
    for (int i = 0; i < n; i++)
    {
        if (dp[i] >= Inf) continue;
        for (int len = 2; len <= 6 && i + len <= n; len++)
        {
            if (!IsSyllable(input.substr((size_t)i, (size_t)len))) continue;
            int cost = dp[i] + 1;
            if (cost < dp[i + len]) { dp[i + len] = cost; prev[i + len] = i; }
        }
    }
    if (dp[n] >= Inf) return parts;
    for (int cur = n; cur > 0; cur = prev[cur]) parts.push_back(input.substr((size_t)prev[cur], (size_t)(cur - prev[cur])));
    std::reverse(parts.begin(), parts.end());
    return parts;
}

std::vector<std::vector<std::string>> PinyinSyllables::ParseCandidates(const std::string& input, bool allowTail, int maxResults)
{
    std::vector<std::vector<std::string>> results;
    if (input.empty()) return results;
    for (char c : input)
        if (c < 'a' || c > 'z') return results;

    const auto& tbl = Table();
    std::vector<std::string> path;

    struct Helper
    {
        const std::string& input;
        const SyllableTable& tbl;
        bool allowTail;
        int maxResults;
        std::vector<std::vector<std::string>>& results;
        std::vector<std::string>& path;

        void Dfs(int pos)
        {
            if ((int)results.size() >= maxResults) return;
            int n = (int)input.size();
            if (pos == n)
            {
                if (!path.empty()) results.push_back(path);
                return;
            }
            int maxLen = std::min(6, n - pos);
            for (int len = 2; len <= maxLen; len++)
            {
                std::string seg = input.substr((size_t)pos, (size_t)len);
                if (tbl.valid.count(seg) == 0) continue;
                path.push_back(seg);
                Dfs(pos + len);
                path.pop_back();
                if ((int)results.size() >= maxResults) return;
            }
            if (allowTail)
            {
                std::string tail = input.substr((size_t)pos);
                if (tail.size() >= 1 && tail.size() <= 5 && tbl.valid.count(tail) == 0 && tbl.prefixes.count(tail) > 0)
                {
                    path.push_back(tail);
                    results.push_back(path);
                    path.pop_back();
                }
            }
        }
    };
    Helper h{input, tbl, allowTail, maxResults, results, path};
    h.Dfs(0);
    return results;
}

std::string PinyinSyllables::Separate(const std::string& input)
{
    if (input.size() < 2) return input;
    for (char c : input)
        if (c < 'a' || c > 'z') return input;

    int n = (int)input.size();
    const int Inf = INT_MAX / 2;
    std::vector<int> dp(n + 1, Inf), prev(n + 1, -1);
    dp[0] = 0;
    for (int i = 0; i < n; i++)
    {
        if (dp[i] >= Inf) continue;
        for (int len = 1; len <= 6 && i + len <= n; len++)
        {
            std::string seg = input.substr((size_t)i, (size_t)len);
            bool ok = len == 1 || IsSyllable(seg);
            if (!ok) continue;
            int cost = dp[i] + (len == 1 ? 2 : 1);
            if (cost < dp[i + len]) { dp[i + len] = cost; prev[i + len] = i; }
        }
    }
    if (dp[n] >= Inf) return input;

    std::vector<std::string> parts;
    for (int cur = n; cur > 0; cur = prev[cur]) parts.push_back(input.substr((size_t)prev[cur], (size_t)(cur - prev[cur])));
    std::reverse(parts.begin(), parts.end());

    int singles = 0;
    for (const auto& p : parts)
        if (p.size() == 1) singles++;
    if (singles > 1) return input;

    std::string joined;
    for (size_t i = 0; i < parts.size(); i++)
    {
        if (i > 0) joined.push_back('\'');
        joined += parts[i];
    }
    return joined;
}

} // namespace mp
