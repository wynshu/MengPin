// 细胞词库（TSV 词表）解析与存取。
#pragma once
#include "mp_dict.h"
#include <string>
#include <vector>

namespace mp {

struct CellFileInfo
{
    std::wstring fileName;
    std::wstring name;
    int count = 0;
};

namespace cell {

constexpr long long DefaultWeight = 60000;

std::string SanitizePinyin(const std::string& s);
std::wstring ComputeInitials(const std::string& pinyin);
std::vector<CellEntry> ParseText(const std::string& content);
std::vector<CellEntry> ParseScel(const std::string& data, std::wstring& title); // 搜狗 .scel 二进制词库
std::vector<CellEntry> LoadAll(const std::wstring& cellsDir);
std::vector<CellFileInfo> List(const std::wstring& cellsDir);
int TotalCount(const std::wstring& cellsDir);
std::wstring Save(const std::wstring& cellsDir, const std::wstring& name, const std::vector<CellEntry>& entries);
std::wstring SanitizeFileName(const std::wstring& name);

} // namespace cell
} // namespace mp
