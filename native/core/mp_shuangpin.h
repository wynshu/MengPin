// 萌拼双拼（MengPin 自研方案）。
// 把双拼按键序列转换为全拼串，再交给现有的全拼引擎处理。
#pragma once
#include <string>

namespace mp {

// 归一化方案名：off / mengpin；未知值返回空串（即关闭）。
std::string NormalizeShuangpinName(const std::string& raw);
bool ShuangpinEnabled(const std::string& schemeName);

// 双拼按键序列 -> 全拼串。允许末尾只有一个按键（未敲完的音节）。
// 未开启双拼或含无法识别的字符时原样返回。
std::string ShuangpinToFull(const std::string& keys, const std::string& schemeName);
// 全拼串 -> 双拼按键序列（用于逐字选词后把剩余全拼还原成按键）。
std::string ShuangpinFromFull(const std::string& full, const std::string& schemeName);

} // namespace mp
