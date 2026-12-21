using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalIME.Core;

internal static class VMode
{
    private const string Digits = "零一二三四五六七八九";
    private const string UpperDigits = "零壹贰叁肆伍陆柒捌玖";
    private static readonly string[] SmallUnits = ["", "十", "百", "千"];
    private static readonly string[] GroupUnits = ["", "万", "亿", "兆", "京"];
    private static readonly Regex EmailPattern = new(@"^[a-z0-9._%+\-]+@[a-z0-9.\-]+\.[a-z]{2,}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UrlPattern = new(@"^(https?://)?([a-z0-9\-]+\.)+[a-z]{2,}([/:?#@!$&'()*+,;=%.\-_~]*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<Candidate> Query(string input)
    {
        var results = new List<Candidate>();
        if (input.Length <= 1 || input[0] != 'v') return results;
        string body = input[1..];

        void Add(string text, string hint)
        {
            if (text.Length == 0 || results.Any(c => c.Text == text)) return;
            results.Add(new Candidate { Text = text, Pinyin = hint, Weight = long.MaxValue - results.Count, Source = CandidateSource.VMode });
        }

        if (TryDateRange(body, out string dateRange, out string compactRange))
        {
            Add(dateRange, "V 日期区间");
            if (compactRange != dateRange) Add(compactRange, "V 日期区间");
            return results;
        }

        if (TryDate(body, out int year, out int month, out int day))
        {
            string chineseYear = string.Concat(year.ToString("D4").Select(c => c == '0' ? '〇' : Digits[c - '0']));
            Add($"{year}年{month}月{day}日", "V 日期");
            Add($"{chineseYear}年{Integer(month)}月{Integer(day)}日", "V 日期");
            Add($"{year:D4}-{month:D2}-{day:D2}", "V 日期");
            return results;
        }

        if (TryPercent(body, out string percentText))
        {
            Add(percentText, "V 百分比");
            Add(body, "V 原样");
            return results;
        }

        if (Regex.IsMatch(body, @"^-?\d+(\.\d+)?$"))
        {
            string unsigned = body.StartsWith('-') ? body[1..] : body;
            string[] parts = unsigned.Split('.');
            if (long.TryParse(parts[0], out long integer))
            {
                bool negative = body.StartsWith('-');
                string lower = Integer(integer);
                if (negative) lower = "负" + lower;
                if (parts.Length == 2)
                    lower += "点" + string.Concat(parts[1].Select(c => Digits[c - '0']));
                Add(lower, "V 数字");
                Add(Upper(lower), "V 大写数字");
                if (!body.StartsWith('-') && (parts.Length == 1 || parts[1].Length <= 2))
                    Add(Money(parts), "V 大写金额");
                Add(body, "V 原样");
            }
            return results;
        }

        if (body.Any(c => "+-*/%()".Contains(c)) &&
            body.All(c => char.IsDigit(c) || "+-*/%().".Contains(c)) &&
            ExpressionParser.TryEvaluate(body, out double value))
        {
            string result = Format(value);
            Add(result, "V 计算");
            Add($"{body}={result}", "V 计算");
            return results;
        }

        if (EmailPattern.IsMatch(body))
        {
            Add(body, "V 邮箱");
            return results;
        }
        if (UrlPattern.IsMatch(body))
        {
            Add(body, "V 网址");
            return results;
        }
        if (body.All(c => c is >= 'a' and <= 'z')) Add(body, "V 英文");
        return results;
    }

    private static bool TryPercent(string body, out string chinese)
    {
        chinese = "";
        var match = Regex.Match(body, @"^(-?)(\d+(?:\.\d+)?)%$");
        if (!match.Success) return false;
        string number = match.Groups[2].Value;
        string[] parts = number.Split('.');
        if (!long.TryParse(parts[0], out long integer)) return false;
        string text = Integer(integer);
        if (parts.Length == 2) text += "点" + string.Concat(parts[1].Select(c => Digits[c - '0']));
        chinese = (match.Groups[1].Value == "-" ? "负百分之" : "百分之") + text;
        return true;
    }

    private static bool TryDateRange(string body, out string full, out string compact)
    {
        full = compact = "";
        var match = Regex.Match(body, @"^(\d{4})[.\-/](\d{1,2})[.\-/](\d{1,2})-(\d{4})[.\-/](\d{1,2})[.\-/](\d{1,2})$");
        if (!match.Success) return false;
        int y1 = 0, m1 = 0, d1 = 0, y2 = 0, m2 = 0, d2 = 0;
        bool ok = int.TryParse(match.Groups[1].Value, out y1) && int.TryParse(match.Groups[2].Value, out m1)
                  && int.TryParse(match.Groups[3].Value, out d1) && int.TryParse(match.Groups[4].Value, out y2)
                  && int.TryParse(match.Groups[5].Value, out m2) && int.TryParse(match.Groups[6].Value, out d2)
                  && ValidDate(y1, m1, d1) && ValidDate(y2, m2, d2);
        if (!ok) return false;
        full = $"{y1}年{m1}月{d1}日至{y2}年{m2}月{d2}日";
        if (y1 != y2) compact = full;
        else if (m1 != m2) compact = $"{y1}年{m1}月{d1}日至{m2}月{d2}日";
        else compact = $"{y1}年{m1}月{d1}日至{d2}日";
        return true;
    }

    private static bool ValidDate(int year, int month, int day)
        => year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month);

    private static bool TryDate(string body, out int year, out int month, out int day)
    {
        var match = Regex.Match(body, @"^(\d{4})[.\-/](\d{1,2})[.\-/](\d{1,2})$");
        year = month = day = 0;
        bool ok = match.Success &&
                  int.TryParse(match.Groups[1].Value, out year) &&
                  int.TryParse(match.Groups[2].Value, out month) &&
                  int.TryParse(match.Groups[3].Value, out day) &&
                  ValidDate(year, month, day);
        if (!ok) year = month = day = 0;
        return ok;
    }

    private static string Integer(long value)
    {
        if (value == 0) return "零";
        if (value >= 10 && value < 20) return "十" + (value % 10 == 0 ? "" : Digits[(int)(value % 10)].ToString());
        bool negative = value < 0;
        ulong number = negative ? (ulong)(-(value + 1)) + 1UL : (ulong)value;
        var groups = new List<int>();
        while (number > 0)
        {
            groups.Add((int)(number % 10000));
            number /= 10000;
        }
        if (groups.Count > GroupUnits.Length) return string.Concat(value.ToString().Select(c => c == '-' ? '负' : Digits[c - '0']));

        var sb = new StringBuilder();
        bool zeroGroup = false;
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            int group = groups[i];
            if (group == 0) { zeroGroup = sb.Length > 0; continue; }
            if (sb.Length > 0 && (zeroGroup || group < 1000)) sb.Append('零');
            sb.Append(Group(group)).Append(GroupUnits[i]);
            zeroGroup = false;
        }
        return (negative ? "负" : "") + sb;
    }

    private static string Group(int value)
    {
        var sb = new StringBuilder();
        bool started = false, zero = false;
        for (int place = 3; place >= 0; place--)
        {
            int divisor = (int)Math.Pow(10, place);
            int digit = value / divisor % 10;
            if (digit == 0)
            {
                if (started && value % divisor != 0) zero = true;
                continue;
            }
            if (zero) { sb.Append('零'); zero = false; }
            sb.Append(Digits[digit]).Append(SmallUnits[place]);
            started = true;
        }
        return sb.ToString();
    }

    private static string Upper(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            int digit = Digits.IndexOf(c);
            if (digit >= 0) sb.Append(UpperDigits[digit]);
            else sb.Append(c switch { '十' => '拾', '百' => '佰', '千' => '仟', _ => c });
        }
        return sb.ToString();
    }

    private static string Money(string[] parts)
    {
        long integer = long.Parse(parts[0], CultureInfo.InvariantCulture);
        string fraction = parts.Length == 2 ? parts[1].PadRight(2, '0') : "00";
        int jiao = fraction[0] - '0', fen = fraction[1] - '0';
        var sb = new StringBuilder("人民币").Append(Upper(Integer(integer))).Append('元');
        if (jiao == 0 && fen == 0) sb.Append('整');
        else
        {
            if (jiao > 0) sb.Append(UpperDigits[jiao]).Append('角');
            else if (fen > 0) sb.Append('零');
            if (fen > 0) sb.Append(UpperDigits[fen]).Append('分');
        }
        return sb.ToString();
    }

    private static string Format(double value)
    {
        if (Math.Abs(value) < 0.000000000001) value = 0;
        return value.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private sealed class ExpressionParser
    {
        private readonly string _text;
        private int _pos;
        private ExpressionParser(string text) => _text = text;

        public static bool TryEvaluate(string text, out double value)
        {
            value = 0;
            try
            {
                var parser = new ExpressionParser(text);
                value = parser.Expression();
                return parser._pos == text.Length && double.IsFinite(value);
            }
            catch { value = 0; return false; }
        }

        private double Expression()
        {
            double value = Term();
            while (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
            {
                char op = _text[_pos++];
                double right = Term();
                value = op == '+' ? value + right : value - right;
            }
            return value;
        }

        private double Term()
        {
            double value = Factor();
            while (_pos < _text.Length && (_text[_pos] == '*' || _text[_pos] == '/' || _text[_pos] == '%'))
            {
                char op = _text[_pos++];
                double right = Factor();
                if ((op == '/' || op == '%') && right == 0) throw new DivideByZeroException();
                value = op == '*' ? value * right : op == '/' ? value / right : value % right;
            }
            return value;
        }

        private double Factor()
        {
            if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
            {
                char op = _text[_pos++];
                double value = Factor();
                return op == '-' ? -value : value;
            }
            if (_pos < _text.Length && _text[_pos] == '(')
            {
                _pos++;
                double value = Expression();
                if (_pos >= _text.Length || _text[_pos++] != ')') throw new FormatException();
                return value;
            }
            int start = _pos;
            while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.')) _pos++;
            if (start == _pos || !double.TryParse(_text[start.._pos], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number))
                throw new FormatException();
            return number;
        }
    }
}
