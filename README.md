# MengPin 萌拼输入法

一款完全在本机运行的 Windows 拼音输入法：全拼 / 简拼 / 混拼 / 双拼（萌拼自研方案）、整句分词、模糊音、拼音纠错、联想、V 模式、繁体输出和外部词库导入，带六套本地皮肤。

以 C++17 原生 TSF 文本服务实现（0.11.1 起默认安装版本），由系统直接加载，不依赖 .NET、键盘钩子或常驻程序。**开源许可：GNU GPL v3**。

## 安装

从 [Releases](../../releases) 下载 `MengPinSetup.exe`（64 位，内嵌 .NET 运行时）双击安装：

- 安装时请求一次管理员权限，静默注册为系统输入法，之后按 `Win+Space` 选「萌拼输入法」即可打字
- 默认安装到 `C:\Program Files\MengPin`；个人配置保存在 `%LOCALAPPDATA%\MengPin\config`，旧版本配置自动迁移
- 安装包不含任何用户数据；未做代码签名，SmartScreen 提示时请核对 Releases 页提供的 SHA-256

各版本变更见 [CHANGELOG.md](CHANGELOG.md)。

## 使用

- **空格**提交首选，**数字键**选词，**回车**上屏拼音原文，**Esc** 取消
- 轻按 **Shift** 切换中 / 英文；任务栏的中/英图标也可点击切换；**Ctrl+Shift 留给 Windows**，萌拼不拦截
- 「萌拼设置」（开始菜单 / 桌面快捷方式）里可改皮肤、双拼、模糊音、词库等，改动即时生效

| 操作 | 按键 |
| --- | --- |
| 翻页 | ↑ / ↓、PageUp / PageDown、- / = |
| 移动高亮 | ← / → |
| 切换中 / 英文 | 轻按 Shift |
| 中文大写 | 中文模式下 Shift+字母 |
| 中英标点切换 | Ctrl+句号（可在设置中关闭） |

## 双拼

内置项目自研的「萌拼双拼」，在「萌拼设置 → 高级 → 双拼输入」开启。每个音节两键，整句、联想、纠错逻辑不变；`v` 兼作声母 zh，`v` 后接数字（如 `v123`）仍进入 V 模式。

- **声母**：`zh→v`、`ch→i`、`sh→u`，其余照字母
- **韵母**：`b→in` `c→ao` `d→ai` `f→en` `g→eng` `h→ang` `j→iao` `k→un` `l→iang/uang` `m→ian` `n→ong/iong` `p→ie` `q→iu` `r→uan` `s→an` `t→ue/ve` `w→ei` `x→ia/ua` `y→ing/uai` `z→ou`；单韵母照原键（`o` 兼 `uo`，`v` 兼 `ui`）
- **零声母**：韵母首字母 + 韵母键，如 `ai→ad`、`ang→ah`；单韵母双写，如 `a→aa`
- **示例**：`nihc`→你好、`wodedmnc`→我的电脑、`vn`→中、`ul`→双

## 从源码构建

环境：Windows 10/11 x64、MinGW-w64 g++（原生部分）、.NET 10 SDK（设置工具）、NSIS 3.11（安装包，脚本可自动下载）。

```powershell
./native/tsf/build.ps1      # 编译原生输入法 -> native/build/MengPinTsf.dll
./installer/build.ps1       # 一键打包 -> release/MengPinSetup.exe + SHA-256
```

原生回归测试（121 项）：

```powershell
g++ -O2 -std=c++17 -finput-charset=UTF-8 -fexec-charset=UTF-8 -fwide-exec-charset=UTF-16LE -municode `
    -I native/core -o native/build/mengpin_tests.exe native/tests/test_core.cpp native/core/*.cpp
./native/build/mengpin_tests.exe data
```

## 词库与隐私

主词库由 **rime-ice（雾凇拼音）** 清洗整合（GPL-3.0，源文件在 `sources/rime-ice/`），另附 293 条自整理动漫词表；不包含任何商业输入法词库，`.scel` 仅作外部导入格式。OpenCC、.NET 等第三方组件见 [THIRD_PARTY_NOTICES.md](licenses/THIRD_PARTY_NOTICES.md)。

输入功能完全离线运行：没有云候选、遥测或自动上传，用户词库和设置只保存在本机。详见 [PRIVACY.md](PRIVACY.md)。

## 项目结构

```text
MengPin/
├─ src/                      .NET 解决方案（设置窗口、词库工具）
├─ native/core/              原生 C++17 拼音引擎、词库、设置、V 模式、双拼
├─ native/tsf/               原生 TSF 文本服务与自绘候选窗
├─ native/cli/               原生调试命令行（query / type / assoc）
├─ native/tests/             原生回归测试（121 项）
├─ data/                     词典与自整理动漫词表
├─ components/skins/         六套 JSON 皮肤
├─ sources/rime-ice/         主词库来源 YAML
├─ installer/                NSIS 脚本与一键打包脚本
├─ tools/                    词库构建脚本
├─ assets/                   图标与截图
└─ licenses/                 第三方许可证说明
```

## 已知限制

- 仅 64 位 Windows；不支持云候选和在线升级
- 双拼只有「萌拼双拼」一套自研方案
- 繁体为逐字映射，个别多音字可能不是最佳写法

## 贡献与许可

欢迎 Issue 和 Pull Request，提交前请阅读 [CONTRIBUTING.md](CONTRIBUTING.md)；不要提交来源不明的词库或真实用户数据。本项目以 [GNU GPL v3](LICENSE) 发布，分发修改版或安装包需同样遵守 GPL 义务。
