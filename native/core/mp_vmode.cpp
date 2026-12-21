#include "mp_engine.h"
#include "mp_string.h"
#include <algorithm>
#include <cmath>
#include <climits>
#include <cstdio>
#include <cstdlib>
#include <string>
#include <vector>

namespace mp {

namespace {

const wchar_t* const kDigits = L"零一二三四五六七八九";
const wchar_t* const kUpperDigits = L"零壹贰叁肆伍陆柒捌玖";
const wchar_t* const kSmallUnits[4] = {L"", L"十", L"百", L"千"};
const wchar_t* const kGroupUnits[5] = {L"", L"万", L"亿", L"兆", L"京"};

std::wstring GroupToChinese(int value)
{
    std::wstring sb;
    bool started = false, zero = false;
    const int divisors[4] = {1000, 100, 10, 1};
    for (int place = 3; place >= 0; place--)
    {
        int divisor = divisors[3 - place];
        int digit = value / divisor % 10;
        if (digit == 0)
        {
            if (started && value % divisor != 0) zero = true;
            continue;
        }
        if (zero) { sb.push_back(L'零'); zero = false; }
        sb.push_back(kDigits[digit]);
        sb += kSmallUnits[place];
        started = true;
    }
    return sb;
}

std::wstring IntegerToChinese(long long value)
{
    if (value == 0) return L"零";
    if (value >= 10 && value < 20)
    {
        std::wstring s = L"十";
        if (value % 10 != 0) s.push_back(kDigits[value % 10]);
        return s;
    }
    bool negative = value < 0;
    unsigned long long number = negative ? (unsigned long long)(-(value + 1)) + 1ULL : (unsigned long long)value;
    std::vector<int> groups;
    while (number > 0)
    {
        groups.push_back((int)(number % 10000ULL));
        number /= 10000ULL;
    }
    if (groups.size() > 5)
    {
        std::wstring s = std::to_wstring(value);
        std::wstring out;
        for (wchar_t c : s)
        {
            if (c == L'-') out.push_back(L'负');
            else if (c >= L'0' && c <= L'9') out.push_back(kDigits[c - L'0']);
            else out.push_back(c);
        }
        return out;
    }

    std::wstring sb;
    bool zeroGroup = false;
    for (int i = (int)groups.size() - 1; i >= 0; i--)
    {
        int group = groups[i];
        if (group == 0)
        {
            zeroGroup = !sb.empty();
            continue;
        }
        if (!sb.empty() && (zeroGroup || group < 1000)) sb.push_back(L'零');
        sb += GroupToChinese(group);
        sb += kGroupUnits[i];
        zeroGroup = false;
    }
    return (negative ? L"负" : L"") + sb;
}

std::wstring UpperNumber(const std::wstring& text)
{
    std::wstring sb;
    sb.reserve(text.size());
    for (wchar_t c : text)
    {
        size_t d = wcschr(kDigits, c) ? (size_t)(wcschr(kDigits, c) - kDigits) : (size_t)-1;
        if (d <= 9) sb.push_back(kUpperDigits[d]);
        else if (c == L'十') sb.push_back(L'拾');
        else if (c == L'百') sb.push_back(L'佰');
        else if (c == L'千') sb.push_back(L'仟');
        else sb.push_back(c);
    }
    return sb;
}

std::wstring MoneyText(const std::vector<std::string>& parts)
{
    long long integer = 0;
    ParseLongLong(parts[0], integer);
    std::string fraction = parts.size() == 2 ? parts[1] : "";
    while (fraction.size() < 2) fraction.push_back('0');
    int jiao = fraction[0] - '0', fen = fraction[1] - '0';
    std::wstring sb = L"人民币" + UpperNumber(IntegerToChinese(integer)) + L"元";
    if (jiao == 0 && fen == 0)
    {
        sb += L"整";
    }
    else
    {
        if (jiao > 0) { sb.push_back(kUpperDigits[jiao]); sb.push_back(L'角'); }
        else if (fen > 0) sb.push_back(L'零');
        if (fen > 0) { sb.push_back(kUpperDigits[fen]); sb.push_back(L'分'); }
    }
    return sb;
}

std::wstring FormatDouble(double value)
{
    if (std::fabs(value) < 0.000000000001) value = 0;
    char buf[64];
    std::snprintf(buf, sizeof buf, "%.10f", value);
    std::string s = buf;
    size_t dot = s.find('.');
    if (dot != std::string::npos)
    {
        while (!s.empty() && s.back() == '0') s.pop_back();
        if (!s.empty() && s.back() == '.') s.pop_back();
    }
    if (s == "-0") s = "0";
    return WideFromAscii(s);
}

bool IsLeap(int y)
{
    return (y % 4 == 0 && y % 100 != 0) || y % 400 == 0;
}

int DaysInMonth(int y, int m)
{
    static const int days[12] = {31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31};
    if (m == 2 && IsLeap(y)) return 29;
    return (m >= 1 && m <= 12) ? days[m - 1] : 0;
}

bool ParseDigitsRange(const std::string& s, size_t& pos, size_t minLen, size_t maxLen, int& out)
{
    size_t start = pos;
    int v = 0;
    while (pos < s.size() && s[pos] >= '0' && s[pos] <= '9' && pos - start < maxLen)
    {
        v = v * 10 + (s[pos] - '0');
        pos++;
    }
    if (pos - start < minLen) return false;
    out = v;
    return true;
}

bool TryDate(const std::string& body, int& year, int& month, int& day)
{
    year = month = day = 0;
    size_t pos = 0;
    if (!ParseDigitsRange(body, pos, 4, 4, year)) return false;
    if (pos >= body.size() || (body[pos] != '.' && body[pos] != '-' && body[pos] != '/')) return false;
    pos++;
    if (!ParseDigitsRange(body, pos, 1, 2, month)) return false;
    if (pos >= body.size() || (body[pos] != '.' && body[pos] != '-' && body[pos] != '/')) return false;
    pos++;
    if (!ParseDigitsRange(body, pos, 1, 2, day)) return false;
    if (pos != body.size()) return false;
    if (year < 1 || year > 9999 || month < 1 || month > 12 || day < 1) return false;
    return day <= DaysInMonth(year, month);
}

bool IsNumberPattern(const std::string& body, std::string& unsignedBody)
{
    if (body.empty()) return false;
    size_t i = 0;
    if (body[0] == '-') i = 1;
    size_t digits = 0;
    while (i < body.size() && body[i] >= '0' && body[i] <= '9') { i++; digits++; }
    if (digits == 0) return false;
    if (i < body.size() && body[i] == '.')
    {
        i++;
        size_t frac = 0;
        while (i < body.size() && body[i] >= '0' && body[i] <= '9') { i++; frac++; }
        if (frac == 0) return false;
    }
    if (i != body.size()) return false;
    unsignedBody = body[0] == '-' ? body.substr(1) : body;
    return true;
}

struct ExprParser
{
    const std::string& t;
    size_t pos = 0;
    bool err = false;

    double parseExpression()
    {
        double v = parseTerm();
        while (!err && pos < t.size() && (t[pos] == '+' || t[pos] == '-'))
        {
            char op = t[pos++];
            double r = parseTerm();
            v = op == '+' ? v + r : v - r;
        }
        return v;
    }

    double parseTerm()
    {
        double v = parseFactor();
        while (!err && pos < t.size() && (t[pos] == '*' || t[pos] == '/' || t[pos] == '%'))
        {
            char op = t[pos++];
            double r = parseFactor();
            if ((op == '/' || op == '%') && r == 0) { err = true; return 0; }
            v = op == '*' ? v * r : op == '/' ? v / r : std::fmod(v, r);
        }
        return v;
    }

    double parseFactor()
    {
        if (err) return 0;
        if (pos < t.size() && (t[pos] == '+' || t[pos] == '-'))
        {
            char op = t[pos++];
            double v = parseFactor();
            return op == '-' ? -v : v;
        }
        if (pos < t.size() && t[pos] == '(')
        {
            pos++;
            double v = parseExpression();
            if (err || pos >= t.size() || t[pos] != ')') { err = true; return 0; }
            pos++;
            return v;
        }
        size_t start = pos;
        while (pos < t.size() && ((t[pos] >= '0' && t[pos] <= '9') || t[pos] == '.')) pos++;
        if (start == pos) { err = true; return 0; }
        std::string num = t.substr(start, pos - start);
        if (num == "." || num[0] == '.') { err = true; return 0; }
        char* endp = nullptr;
        double v = std::strtod(num.c_str(), &endp);
        if (endp != num.c_str() + num.size()) { err = true; return 0; }
        return v;
    }
};

bool TryEvaluate(const std::string& text, double& value)
{
    ExprParser p{text};
    double v = p.parseExpression();
    value = v;
    return !p.err && p.pos == text.size() && std::isfinite(v);
}

} // namespace

std::vector<Candidate> QueryVMode(const std::string& input)
{
    std::vector<Candidate> results;
    if (input.size() <= 1 || input[0] != 'v') return results;
    std::string body = input.substr(1);

    auto add = [&results](const std::wstring& text, const std::wstring&) {
        if (text.empty()) return;
        for (const Candidate& c : results)
            if (c.text == text) return;
        results.push_back(Candidate{text, std::string(), LLONG_MAX - (long long)results.size(), Source::VMode, nullptr});
    };

    int year = 0, month = 0, day = 0;
    if (TryDate(body, year, month, day))
    {
        char buf[64];
        std::snprintf(buf, sizeof buf, "%04d-%02d-%02d", year, month, day);
        std::string chineseYear;
        for (int i = 3; i >= 0; i--)
        {
            int d = (year / (i == 0 ? 1 : i == 1 ? 10 : i == 2 ? 100 : 1000)) % 10;
            if (d == 0) chineseYear += WideToUtf8(L"〇");
            else chineseYear += WideToUtf8(std::wstring(1, kDigits[d]));
        }
        add(std::to_wstring(year) + L"年" + std::to_wstring(month) + L"月" + std::to_wstring(day) + L"日", L"V 日期");
        add(Utf8ToWide(chineseYear) + L"年" + IntegerToChinese(month) + L"月" + IntegerToChinese(day) + L"日", L"V 日期");
        add(WideFromAscii(buf), L"V 日期");
        return results;
    }

    std::string unsignedBody;
    if (IsNumberPattern(body, unsignedBody))
    {
        std::vector<std::string> parts = SplitChar(unsignedBody, '.');
        unsigned long long acc = 0;
        bool overflow = false;
        for (char c : parts[0])
        {
            unsigned long long next = acc * 10ULL + (unsigned long long)(c - '0');
            if (acc > (unsigned long long)LLONG_MAX / 10ULL || next > (unsigned long long)LLONG_MAX) { overflow = true; break; }
            acc = next;
        }
        if (!overflow)
        {
            long long integer = (long long)acc;
            if (body[0] == '-') integer = -integer;
            std::wstring lower = IntegerToChinese(integer);
            if (parts.size() == 2)
            {
                lower.push_back(L'点');
                for (char c : parts[1]) lower.push_back(kDigits[c - '0']);
            }
            add(lower, L"V 数字");
            add(UpperNumber(lower), L"V 大写数字");
            if (body[0] != '-' && (parts.size() == 1 || parts[1].size() <= 2))
                add(MoneyText(parts), L"V 大写金额");
            add(WideFromAscii(body), L"V 原样");
        }
        return results;
    }

    bool hasOp = false, allAllowed = body.size() > 0;
    for (char c : body)
    {
        if (std::string("+-*/%()").find(c) != std::string::npos) hasOp = true;
        if (!((c >= '0' && c <= '9') || std::string("+-*/%().").find(c) != std::string::npos)) allAllowed = false;
    }
    double value = 0;
    if (hasOp && allAllowed && TryEvaluate(body, value))
    {
        std::wstring result = FormatDouble(value);
        add(result, L"V 计算");
        add(WideFromAscii(body) + L"=" + result, L"V 计算");
        return results;
    }

    bool allAlpha = body.size() > 0;
    for (char c : body)
        if (c < 'a' || c > 'z') allAlpha = false;
    if (allAlpha) add(WideFromAscii(body), L"V 英文");
    return results;
}

} // namespace mp
