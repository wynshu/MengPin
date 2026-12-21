#include "mp_cell.h"
#include "mp_syllables.h"
#include "mp_string.h"
#include <algorithm>
#include <unordered_set>

namespace mp {
namespace cell {

namespace {

bool IsPinyinToken(const std::string& s)
{
    bool hasLetter = false;
    for (unsigned char c : s)
    {
        if (c >= 'a' && c <= 'z') { hasLetter = true; continue; }
        if (c >= 'A' && c <= 'Z') { hasLetter = true; continue; }
        if (c == '\'') continue;
        return false;
    }
    return hasLetter;
}

std::vector<std::wstring> EnumerateTsv(const std::wstring& cellsDir)
{
    std::vector<std::wstring> names;
    if (cellsDir.empty() || !DirExistsW(cellsDir)) return names;
    std::wstring pattern = JoinPath(cellsDir, L"*.tsv");
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return names;
    do
    {
        if ((fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0) names.push_back(fd.cFileName);
    } while (FindNextFileW(h, &fd));
    FindClose(h);
    std::sort(names.begin(), names.end());
    return names;
}

std::string StripBom(const std::string& s)
{
    if (s.size() >= 3 && (unsigned char)s[0] == 0xEF && (unsigned char)s[1] == 0xBB && (unsigned char)s[2] == 0xBF)
        return s.substr(3);
    return s;
}

} // namespace

std::string SanitizePinyin(const std::string& s)
{
    std::string out;
    out.reserve(s.size());
    for (unsigned char c0 : s)
    {
        unsigned char c = (c0 >= 'A' && c0 <= 'Z') ? (unsigned char)(c0 - 'A' + 'a') : c0;
        if (c >= 'a' && c <= 'z') out.push_back((char)c);
    }
    return out;
}

std::wstring ComputeInitials(const std::string& pinyin)
{
    std::vector<std::string> parts = PinyinSyllables::SplitSyllables(pinyin);
    if (!parts.empty())
    {
        std::wstring sb;
        for (const auto& p : parts)
            if (!p.empty()) sb.push_back((wchar_t)(unsigned char)p[0]);
        if (!sb.empty()) return sb;
    }
    std::string sep = PinyinSyllables::Separate(pinyin);
    std::wstring sb2;
    for (const auto& s : SplitCharSkipEmpty(sep, '\''))
        if (!s.empty()) sb2.push_back((wchar_t)(unsigned char)s[0]);
    if (!sb2.empty()) return sb2;
    return pinyin.empty() ? std::wstring() : std::wstring(1, (wchar_t)(unsigned char)pinyin[0]);
}

std::vector<CellEntry> ParseText(const std::string& rawContent)
{
    std::vector<CellEntry> list;
    std::unordered_set<std::wstring> seen;
    std::string content = StripBom(rawContent);

    size_t pos = 0;
    while (pos <= content.size())
    {
        size_t nl = content.find('\n', pos);
        std::string line = (nl == std::string::npos) ? content.substr(pos) : content.substr(pos, nl - pos);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (pos == 0) line = StripBom(line);
        pos = (nl == std::string::npos) ? content.size() + 1 : nl + 1;

        std::string t = TrimAsciiWs(line);
        if (t.empty() || t[0] == '#') continue;

        std::vector<std::string> cols;
        for (const auto& c : SplitCharSkipEmpty(t, '\t'))
        {
            std::string cc = TrimAsciiWs(c);
            if (!cc.empty()) cols.push_back(cc);
        }
        if (cols.size() < 2)
        {
            cols.clear();
            std::string comma = ReplaceAll(t, "\xEF\xBC\x8C", ","); // 全角逗号
            for (const auto& c : SplitCharSkipEmpty(comma, ','))
            {
                std::string cc = TrimAsciiWs(c);
                if (!cc.empty()) cols.push_back(cc);
            }
        }
        if (cols.size() < 2)
        {
            cols.clear();
            for (const auto& c : SplitCharSkipEmpty(t, ' '))
            {
                std::string cc = TrimAsciiWs(c);
                if (!cc.empty()) cols.push_back(cc);
            }
        }
        if (cols.size() < 2) continue;

        std::wstring word;
        std::string pinyin;
        long long weight = DefaultWeight;
        for (const std::string& col : cols)
        {
            if (col.empty()) continue;
            if (IsPinyinToken(col))
            {
                if (pinyin.empty()) pinyin = SanitizePinyin(col);
            }
            else
            {
                long long w = 0;
                if (ParseLongLong(col, w))
                {
                    if (w > 0) weight = std::max<long long>(1000, std::min<long long>(w, 50000000LL));
                }
                else if (word.empty())
                {
                    word = Utf8ToWide(col);
                }
            }
        }
        if (word.empty() || pinyin.empty()) continue;
        std::wstring initials = ComputeInitials(pinyin);
        if (initials.empty()) continue;
        if (seen.insert(word + L'\x01' + WideFromAscii(pinyin)).second)
            list.push_back(CellEntry{word, pinyin, AsciiFromWide(initials), weight});
    }
    return list;
}

namespace {

std::wstring DecodeUtf16Le(const std::string& data, size_t offset, size_t byteLen)
{
    std::wstring out;
    if (offset > data.size()) return out;
    if (offset + byteLen > data.size()) byteLen = data.size() - offset;
    out.reserve(byteLen / 2);
    for (size_t i = 0; i + 1 < byteLen; i += 2)
    {
        unsigned lo = (unsigned char)data[offset + i];
        unsigned hi = (unsigned char)data[offset + i + 1];
        out.push_back((wchar_t)(lo | (hi << 8)));
    }
    return out;
}

unsigned ReadU16(const std::string& data, size_t pos)
{
    if (pos + 2 > data.size()) return 0;
    return (unsigned char)data[pos] | ((unsigned)(unsigned char)data[pos + 1] << 8);
}

unsigned ReadU32(const std::string& data, size_t pos)
{
    if (pos + 4 > data.size()) return 0;
    return (unsigned)(unsigned char)data[pos] | ((unsigned)(unsigned char)data[pos + 1] << 8) |
           ((unsigned)(unsigned char)data[pos + 2] << 16) | ((unsigned)(unsigned char)data[pos + 3] << 24);
}

} // namespace

std::vector<CellEntry> ParseScel(const std::string& data, std::wstring& title)
{
    std::vector<CellEntry> list;
    if (data.size() < 0x2628 || (unsigned char)data[0] != 0x40 || (unsigned char)data[1] != 0x15 ||
        (unsigned char)data[2] != 0 || (unsigned char)data[3] != 0)
        return list;

    title = DecodeUtf16Le(data, 0x130, 0x338 - 0x130);
    size_t zero = title.find(L'\0');
    if (zero != std::wstring::npos) title = title.substr(0, zero);
    title = TrimW(title);

    unsigned recordCount = ReadU32(data, 0x120);

    size_t pos = 0x1540;
    int tableLen = (int)ReadU16(data, pos);
    pos += 4;
    std::vector<std::string> syllables((size_t)tableLen);
    for (int i = 0; i < tableLen; i++)
    {
        if (pos + 4 > data.size()) break;
        int idx = (int)ReadU16(data, pos);
        int plen = (int)ReadU16(data, pos + 2);
        pos += 4;
        if (pos + plen > data.size()) break;
        std::string py = AsciiFromWide(DecodeUtf16Le(data, pos, (size_t)plen));
        pos += plen;
        if (idx >= 0 && idx < tableLen) syllables[(size_t)idx] = py;
    }

    std::unordered_set<std::wstring> seen;
    pos = 0x2628;
    for (unsigned rec = 0; rec < recordCount; rec++)
    {
        if (pos + 4 > data.size()) break;
        if (pos + 6 <= data.size() && data.compare(pos, 6, "DELTBL") == 0) break;

        int repeat = (int)ReadU16(data, pos);
        int psize = (int)ReadU16(data, pos + 2);
        pos += 4;
        if (repeat <= 0 || psize == 0 || (psize & 1) != 0 || pos + psize > data.size()) break;

        std::string py, ini;
        for (int i = 0; i < psize / 2; i++)
        {
            int idx = (int)ReadU16(data, pos + (size_t)i * 2);
            std::string syl;
            if (idx >= 0 && idx < tableLen && !syllables[(size_t)idx].empty()) syl = syllables[(size_t)idx];
            else if (idx >= tableLen && idx - tableLen < 26) syl = std::string(1, (char)('a' + (idx - tableLen)));
            if (syl.empty()) continue;
            py += syl;
            ini.push_back((char)tolower((unsigned char)syl[0]));
        }
        pos += psize;

        std::string pinyin = SanitizePinyin(py);
        std::string initials = SanitizePinyin(ini);
        if (pinyin.empty() || initials.empty()) continue;

        for (int r = 0; r < repeat; r++)
        {
            if (pos + 2 > data.size()) { pos = data.size(); break; }
            int wlen = (int)ReadU16(data, pos);
            pos += 2;
            if (wlen <= 0 || pos + wlen > data.size()) { pos = data.size(); break; }
            std::wstring word = TrimW(DecodeUtf16Le(data, pos, (size_t)wlen));
            pos += wlen;

            int elen = 0, freq = 0;
            if (pos + 2 <= data.size())
            {
                elen = (int)ReadU16(data, pos);
                pos += 2;
                if (pos + elen > data.size()) elen = (int)(data.size() - pos);
                if (elen >= 2) freq = (int)ReadU16(data, pos);
                pos += elen;
            }
            if (word.empty()) continue;
            long long weight = 8000 + (long long)(freq > 0 ? freq : 0) * 60LL;
            if (weight < 8000) weight = 8000;
            if (weight > 60000) weight = 60000;
            if (seen.insert(word + L'\x01' + WideFromAscii(pinyin)).second)
                list.push_back(CellEntry{word, pinyin, initials, weight});
        }
    }
    return list;
}

std::vector<CellEntry> LoadAll(const std::wstring& cellsDir)
{
    std::vector<CellEntry> all;
    for (const std::wstring& file : EnumerateTsv(cellsDir))
    {
        std::wstring full = JoinPath(cellsDir, file);
        ForEachLineUtf8(full, [&all](const std::string& line) {
            if (line.empty() || line[0] == '#') return;
            std::vector<std::string> parts = SplitChar(line, '\t');
            if (parts.size() < 4) return;
            long long w = 0;
            if (!ParseLongLong(parts[3], w) || w < 1) return;
            if (parts[0].empty() || parts[1].empty() || parts[2].empty()) return;
            all.push_back(CellEntry{Utf8ToWide(parts[0]), parts[1], parts[2], w});
        });
    }
    return all;
}

std::vector<CellFileInfo> List(const std::wstring& cellsDir)
{
    std::vector<CellFileInfo> result;
    for (const std::wstring& file : EnumerateTsv(cellsDir))
    {
        CellFileInfo info;
        info.fileName = file;
        info.name = StripExt(file);
        ForEachLineUtf8(JoinPath(cellsDir, file), [&info](const std::string& line) {
            if (line.compare(0, 7, "# name=") == 0)
            {
                info.name = TrimW(Utf8ToWide(line.substr(7)));
                return;
            }
            if (line.empty() || line[0] == '#') return;
            info.count++;
        });
        result.push_back(info);
    }
    return result;
}

int TotalCount(const std::wstring& cellsDir)
{
    int n = 0;
    for (const auto& info : List(cellsDir)) n += info.count;
    return n;
}

std::wstring SanitizeFileName(const std::wstring& rawName)
{
    std::wstring name = TrimW(rawName);
    if (name.empty()) return L"cell";
    std::wstring sb;
    const std::wstring bad = L"\\/:*?\"<>|";
    for (wchar_t c : name)
    {
        if (bad.find(c) != std::wstring::npos) continue;
        sb.push_back(c);
    }
    while (!sb.empty() && (sb.back() == L' ' || sb.back() == L'.')) sb.pop_back();
    if (sb.empty()) sb = L"cell";
    if (sb.size() > 60) sb = sb.substr(0, 60);
    return sb;
}

std::wstring Save(const std::wstring& cellsDir, const std::wstring& name, const std::vector<CellEntry>& entries)
{
    CreateDirAll(cellsDir);
    std::wstring safe = SanitizeFileName(name);
    std::wstring path = JoinPath(cellsDir, safe + L".tsv");
    int n = 2;
    while (FileExistsW(path))
        path = JoinPath(cellsDir, safe + L"-" + std::to_wstring(n++) + L".tsv");

    std::string out = "# name=" + WideToUtf8(name.empty() || TrimW(name).empty() ? safe : TrimW(name)) + "\n";
    out += "# count=" + std::to_string(entries.size()) + "\n";
    for (const auto& e : entries)
    {
        out += WideToUtf8(e.word);
        out += '\t';
        out += e.pinyin;
        out += '\t';
        out += e.initials;
        out += '\t';
        out += std::to_string(e.weight);
        out += '\n';
    }
    WriteWholeFile(path, out);
    return path;
}

} // namespace cell
} // namespace mp
