// 字串与编码辅助（UTF-8 / UTF-16）。
#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <string>
#include <vector>
#include <algorithm>
#include <cwctype>

namespace mp {

inline std::wstring Utf8ToWide(const std::string& s)
{
    if (s.empty()) return std::wstring();
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    std::wstring out((size_t)(n > 0 ? n : 0), L'\0');
    if (n > 0) MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &out[0], n);
    return out;
}

inline std::string WideToUtf8(const std::wstring& s)
{
    if (s.empty()) return std::string();
    int n = WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0, nullptr, nullptr);
    std::string out((size_t)(n > 0 ? n : 0), '\0');
    if (n > 0) WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), &out[0], n, nullptr, nullptr);
    return out;
}

inline std::string AsciiFromWide(const std::wstring& s)
{
    std::string out;
    out.reserve(s.size());
    for (wchar_t c : s)
        if (c >= 0 && c < 128) out.push_back((char)c);
    return out;
}

inline std::wstring WideFromAscii(const std::string& s)
{
    std::wstring out;
    out.reserve(s.size());
    for (char c : s) out.push_back((wchar_t)(unsigned char)c);
    return out;
}

inline bool StartsWith(const std::string& s, const std::string& p)
{
    return s.size() >= p.size() && s.compare(0, p.size(), p) == 0;
}

inline bool StartsWithW(const std::wstring& s, const std::wstring& p)
{
    return s.size() >= p.size() && s.compare(0, p.size(), p) == 0;
}

inline bool EndsWith(const std::string& s, const std::string& p)
{
    return s.size() >= p.size() && s.compare(s.size() - p.size(), p.size(), p) == 0;
}

inline std::string TrimAscii(const std::string& s)
{
    size_t a = 0, b = s.size();
    while (a < b && (unsigned char)s[a] <= ' ') a++;
    while (b > a && (unsigned char)s[b - 1] <= ' ') b--;
    return s.substr(a, b - a);
}

// 去掉首尾空白（含全角空格 U+3000），用于词条解析。
inline std::wstring TrimW(const std::wstring& s)
{
    size_t a = 0, b = s.size();
    auto isws = [](wchar_t c) { return c <= 0x20 || c == 0x3000 || c == 0xFEFF; };
    while (a < b && isws(s[a])) a++;
    while (b > a && isws(s[b - 1])) b--;
    return s.substr(a, b - a);
}

inline std::string TrimAsciiWs(const std::string& s)
{
    size_t a = 0, b = s.size();
    auto isws = [](unsigned char c) { return c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f' || c == '\v'; };
    while (a < b && isws((unsigned char)s[a])) a++;
    while (b > a && isws((unsigned char)s[b - 1])) b--;
    return s.substr(a, b - a);
}

inline std::vector<std::string> SplitChar(const std::string& s, char sep)
{
    std::vector<std::string> out;
    size_t start = 0;
    while (true)
    {
        size_t pos = s.find(sep, start);
        if (pos == std::string::npos)
        {
            out.push_back(s.substr(start));
            break;
        }
        out.push_back(s.substr(start, pos - start));
        start = pos + 1;
    }
    return out;
}

inline std::vector<std::string> SplitCharSkipEmpty(const std::string& s, char sep)
{
    std::vector<std::string> out;
    size_t start = 0;
    while (start <= s.size())
    {
        size_t pos = s.find(sep, start);
        std::string part = (pos == std::string::npos) ? s.substr(start) : s.substr(start, pos - start);
        if (!part.empty()) out.push_back(part);
        if (pos == std::string::npos) break;
        start = pos + 1;
    }
    return out;
}

inline std::vector<std::wstring> SplitW(const std::wstring& s, wchar_t sep)
{
    std::vector<std::wstring> out;
    size_t start = 0;
    while (true)
    {
        size_t pos = s.find(sep, start);
        if (pos == std::wstring::npos) { out.push_back(s.substr(start)); break; }
        out.push_back(s.substr(start, pos - start));
        start = pos + 1;
    }
    return out;
}

inline std::string ReplaceAll(std::string s, const std::string& from, const std::string& to)
{
    if (from.empty()) return s;
    size_t pos = 0;
    while ((pos = s.find(from, pos)) != std::string::npos)
    {
        s.replace(pos, from.size(), to);
        pos += to.size();
    }
    return s;
}

inline bool ParseLongLong(const std::string& s, long long& out)
{
    if (s.empty()) return false;
    size_t i = 0;
    bool neg = false;
    if (s[0] == '-' || s[0] == '+') { neg = s[0] == '-'; i = 1; if (s.size() == 1) return false; }
    long long v = 0;
    for (; i < s.size(); i++)
    {
        if (s[i] < '0' || s[i] > '9') return false;
        if (v > 922337203685477580LL) return false;
        v = v * 10 + (s[i] - '0');
    }
    out = neg ? -v : v;
    return true;
}

inline bool ParseInt(const std::string& s, int& out)
{
    long long v = 0;
    if (!ParseLongLong(s, v)) return false;
    if (v < -2147483648LL || v > 2147483647LL) return false;
    out = (int)v;
    return true;
}

// 读取整份文件（二进制读入后按需解码）。
inline bool ReadWholeFile(const std::wstring& path, std::string& data)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                           OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    LARGE_INTEGER size;
    if (!GetFileSizeEx(h, &size) || size.QuadPart < 0 || size.QuadPart > (1LL << 31))
    {
        CloseHandle(h);
        return false;
    }
    data.resize((size_t)size.QuadPart);
    DWORD got = 0;
    bool ok = data.empty() || (ReadFile(h, &data[0], (DWORD)data.size(), &got, nullptr) && got == data.size());
    CloseHandle(h);
    return ok;
}

inline bool WriteWholeFile(const std::wstring& path, const std::string& data)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr,
                           CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD wrote = 0;
    bool ok = data.empty() || (WriteFile(h, data.data(), (DWORD)data.size(), &wrote, nullptr) && wrote == data.size());
    CloseHandle(h);
    return ok;
}

inline bool AppendWholeFile(const std::wstring& path, const std::string& data)
{
    HANDLE h = CreateFileW(path.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ, nullptr,
                           OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD wrote = 0;
    bool ok = data.empty() || (WriteFile(h, data.data(), (DWORD)data.size(), &wrote, nullptr) && wrote == data.size());
    CloseHandle(h);
    return ok;
}

inline bool FileExistsW(const std::wstring& path)
{
    DWORD attr = GetFileAttributesW(path.c_str());
    return attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

inline bool DirExistsW(const std::wstring& path)
{
    DWORD attr = GetFileAttributesW(path.c_str());
    return attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_DIRECTORY) != 0;
}

inline bool CreateDirAll(const std::wstring& path)
{
    if (path.empty() || DirExistsW(path)) return true;
    size_t pos = path.find_last_of(L"\\/");
    if (pos != std::wstring::npos && pos > 0)
    {
        std::wstring parent = path.substr(0, pos);
        if (!(parent.size() == 2 && parent[1] == L':')) CreateDirAll(parent);
    }
    return CreateDirectoryW(path.c_str(), nullptr) || GetLastError() == ERROR_ALREADY_EXISTS;
}

inline std::wstring DirName(const std::wstring& path)
{
    size_t pos = path.find_last_of(L"\\/");
    return pos == std::wstring::npos ? std::wstring() : path.substr(0, pos);
}

inline std::wstring BaseName(const std::wstring& path)
{
    size_t pos = path.find_last_of(L"\\/");
    return pos == std::wstring::npos ? path : path.substr(pos + 1);
}

inline std::wstring StripExt(const std::wstring& name)
{
    size_t pos = name.find_last_of(L'.');
    return pos == std::wstring::npos ? name : name.substr(0, pos);
}

inline std::wstring JoinPath(const std::wstring& a, const std::wstring& b)
{
    if (a.empty()) return b;
    if (b.empty()) return a;
    wchar_t last = a.back();
    if (last == L'\\' || last == L'/') return a + b;
    return a + L"\\" + b;
}

// 逐行读取 UTF-8 文件；回调收到去掉行尾 \r 的 UTF-8 行。
template <typename Fn>
inline void ForEachLineUtf8(const std::wstring& path, Fn&& fn)
{
    std::string data;
    if (!ReadWholeFile(path, data)) return;
    size_t start = 0;
    if (data.size() >= 3 && (unsigned char)data[0] == 0xEF && (unsigned char)data[1] == 0xBB && (unsigned char)data[2] == 0xBF)
        start = 3;
    while (start <= data.size())
    {
        size_t pos = data.find('\n', start);
        std::string line = (pos == std::string::npos) ? data.substr(start) : data.substr(start, pos - start);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        fn(line);
        if (pos == std::string::npos) break;
        start = pos + 1;
        if (start == data.size()) break;
    }
}

} // namespace mp
