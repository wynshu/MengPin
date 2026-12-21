# MengPin 萌拼输入法

一款完全在本机运行的 Windows 拼音输入法：六套可切换皮肤、全拼 / 简拼 / 混拼、整句分词、模糊音、拼音纠错、联想、繁体输出和外部词库导入。

**开源许可：GNU GPL v3**。源码、构建脚本和词库对应源文件均在本仓库中；不会上传用户的输入内容。

## 下载与安装

普通用户请从本项目的 **GitHub Releases** 下载：

- `MengPinSetup.exe`：64 位 Windows 图形安装程序，内嵌 .NET 运行时，目标电脑不需要另装 .NET。
- 双击后按向导操作，可自行选择安装位置，并选择是否创建桌面快捷方式。
- 安装结束时会请求一次管理员权限（UAC），把萌拼注册成 Windows 的 TSF 文字服务；完成后按 `Win+Space` 即可在输入法列表里选「萌拼输入法」，任务栏日期旁也会出现输入法指示器。
- 输入法由系统加载，登录 Windows 后直接可用，不需要双击任何 exe。
- 安装包不包含个人配置、学习记录或日志，首次使用为全新默认设置。

默认安装到当前用户的 `LocalAppData\Programs\MengPin`，安装文件本身无需管理员权限，仅注册系统输入法时需要一次 UAC 提权；也可以在向导里改成其他你有写入权限的目录。主程序 `MengPin.exe`、词典和 `Uninstall.exe` 直接位于安装根目录，不创建版本号子目录。卸载时可以选择保留或删除 `config` 中的个人配置。

> 安装包目前未购买商业代码签名证书。如果 Windows SmartScreen 提示“未知发布者”，请核对文件来自本项目 Releases，并校验发布页提供的 SHA-256。不要运行聊天群或第三方下载站转发的版本。

各版本变更见 [CHANGELOG.md](CHANGELOG.md)。

## 使用

1. 安装后按 `Win+Space` 选择「萌拼输入法」（或点任务栏日期旁的输入法指示器切换）。
2. 选中后在任意文本框输入拼音即可；首次加载词库约需 1～2 秒。托盘版设置工具是可选的，与 TSF 输入法二选一，日常使用不要启动它。
3. **空格**提交首选，**数字键**选词，**回车**把拼音原文作为英文上屏。
4. 轻按 **Shift** 切换中 / 英文；使用托盘版时也可点击桌面悬浮条。
5. **Ctrl+Shift 完全留给 Windows** 切换系统输入法，MengPin 不拦截。
6. 需要改设置时，可临时打开开始菜单里的「萌拼设置（可选）」；原生 TSF 版读取同一份 `config/settings.tsv`，改完请退出托盘工具再继续用 TSF 打字。

### 常用按键

| 操作 | 按键 |
| --- | --- |
| 提交首选 | 空格 |
| 数字选词 | 1～9（实际数量由设置决定） |
| 拼音原文上屏 | 组词时按回车 |
| 移动高亮 | ← / → |
| 翻页 | ↑ / ↓、PageUp / PageDown、- / = |
| 取消组合 | Esc |
| 删除拼音 | Backspace |
| 切换中 / 英文 | 轻按 Shift、点击悬浮条 |
| 中文大写 | 中文模式下 Shift+字母 |
| 中英标点切换 | Ctrl+句号（可在设置中关闭） |

### 原生 C++/TSF 输入法（0.11.0 起）

`native/` 下是 C++17 编写的原生实现，不再依赖 .NET、全局键盘钩子或托盘程序；**从 0.11.1 起，安装包默认安装并注册的就是这一版**：

- `native/core/`：拼音引擎、词库/用户词频/细胞词库、设置、V 模式（与旧 C# 引擎逐项对齐）
- `native/tsf/`：标准 TSF 文本服务（`ITfTextInputProcessor` / `ITfKeyEventSink` / `ITfCompositionSink`）和自绘候选窗
- 浏览器、聊天工具、记事本等普通输入框里由 TSF 直接把按键交给本输入法，不再受“管理员窗口收不到按键”的钩子限制（管理员窗口是否可输入仍取决于 Windows UIPI 规则）

构建并注册（需要管理员权限写入 HKLM，脚本会弹出 UAC）：

```powershell
./native/tsf/build.ps1
./native/tsf/install.cmd
```

`build.ps1` 用 MinGW g++ 编译 `native/core` 与 `native/tsf`，输出 `native/build/MengPinTsf.dll` 和 `MengPinTsf.ico`；`install.cmd` 会请求管理员权限调用 `regsvr32` 注册并加入输入法列表。安装后在 Win+Space 选择「萌拼输入法」即可打字，卸载运行 `native/tsf/uninstall.cmd`。原生版与托盘版共用安装目录的 `config/` 设置和用户词库。

### 旧版 TSF 外壳（可选，仅让托盘版显示在 Win+Space 列表）

Windows 的输入法切换列表只显示注册过的 TSF 文字服务，普通 `.exe` 不在其中。`tsf/` 里附带一个只做“挂名”的 TSF 外壳（配合托盘版使用；它与原生 TSF 共用同一 CLSID，两者只能装其一）：

1. 双击 `tsf\install.cmd`，在 UAC 提示中允许管理员权限（注册组件需写入 HKLM）。
2. 按 Win+Space，列表中会出现「萌拼输入法」；选中后打字仍由托盘里的 MengPin 处理。
3. 卸载时双击 `tsf\uninstall.cmd`，随后注销或重启资源管理器。

该外壳不处理按键，不替代全局键盘钩子。

## 输入能力

- **全拼与前缀**：`nihao` → 你好，`zhongguo` → 中国，`nih` → 你好。
- **声母简拼与混拼**：`dy` → 抖音、`nh` → 你好、`dd` → 等等、`sjz` → 石家庄、`dman` → 动漫、`zguo` → 中国。简拼词语之后提供逐字候选，选第一个字后保留剩余字母继续选字。
- **整句分词**：`wodediannao` → 我的电脑，`jintiantianqizhenhao` → 今天天气真好。
- **简拼整句**：`wsmbzd` → 为什么不知道；多种组合按首词分组展示，避免同一组词霸屏。
- **模糊音**：平翘舌、前后鼻音、n/r 与 l、h 与 f；`pinguo` → 苹果、`yingai` → 应该、`longyi` → 容易、`fangse` → 黄色。
- **拼音纠错**：相邻字母对调 `huanchegn` → 换成；重复字母折叠 `zhonggguo` → 中国、`nihhaoo` → 你好。
- **音节分隔**：候选窗显示 `wo'bu'zhi'dao`。
- **V 模式**：`v123` 转中文数字/大写金额，`v2026.12.20` 转日期格式，`v1+2*3` 计算为 `7`，`vhello` 英文直出。
- **候选窗交互**：头像下方显示「萌拼」；跟随光标，点击候选窗以外会取消未上屏的拼音；按住候选窗空白处可拖动，右键托盘菜单跟随当前皮肤配色。
- **联想与学习**：选词后显示后续联想；不需要时可在「设置 → 常用 → 词语联想」关闭。常用选择会优先显示，可随时清空。
- **简繁输出**：内嵌 OpenCC 字表，纯本地转换。
- **外部词库**：支持 `.scel` 兼容格式及 `词 + 拼音 + 可选权重` 的文本词表，在「设置 → 词库」导入后立即生效；也可点「新建词库…」直接录入「词语 拼音」创建自己的细胞词库。

## 词库与版权说明

- 主词典 `MengPin.dict.tsv` 由 **rime-ice（雾凇拼音）** 原始 YAML 清洗，并与项目动漫词表去重整合，许可证为 GPL-3.0；对应源文件在 `sources/rime-ice/`，重建脚本为 `tools/build_dict.py`。
- 自带 `MengPin.Anime.tsv` 是项目人工整理的 **293 条**动漫常用作品名和角色名，生成脚本为 `tools/build_anime_cell.py`。
- **安装包和源码仓库不包含商业输入法的细胞词库**，只分发项目自制词表和 rime-ice 开源词库。
- `.scel` 仅作为外部文件兼容格式。用户应只导入自己制作、已获授权或允许再分发的词库。
- OpenCC、.NET 等第三方组件的来源和许可证见 [THIRD_PARTY_NOTICES.md](licenses/THIRD_PARTY_NOTICES.md)。

## 隐私

输入功能离线运行，没有云候选、遥测或自动上传。用户词库、设置只保存在本机。只有主动设置 `LOCALIME_DEBUG=1` 时才会记录按键调试日志。详见 [PRIVACY.md](PRIVACY.md)。

## 从源码构建

### 环境

- Windows 10/11 x64
- .NET 10 SDK（仅旧版托盘程序）
- MinGW-w64 g++（仅原生 C++ 核心与 TSF 服务）
- Python 3（仅重建词库时需要）
- NSIS 3.11（仅制作安装包时需要；构建脚本可自动下载便携版并校验 SHA-256）

### 运行测试

原生引擎的回归测试（与旧 .NET 测试保持相同的 103 项断言）：

```powershell
g++ -O2 -std=c++17 -finput-charset=UTF-8 -fexec-charset=UTF-8 -fwide-exec-charset=UTF-16LE -municode `
    -I native/core -o native/build/mengpin_tests.exe native/tests/test_core.cpp native/core/*.cpp
./native/build/mengpin_tests.exe data
```

旧 .NET 测试：

```powershell
dotnet build tests/LocalIME.Tests/LocalIME.Tests.csproj -c Release
& tests/LocalIME.Tests/bin/Release/net10.0/LocalIME.Tests.exe "$PWD/data"
```

修改键盘行为后可运行端到端测试。它会模拟真实按键并关闭正在运行的萌拼，请先保存工作：

```powershell
Copy-Item dist "$env:TEMP/mengpin-e2e" -Recurse
./tests/e2e.ps1 -ExeDir "$env:TEMP/mengpin-e2e"
```

### 发布程序

```powershell
dotnet publish src/LocalIME.App/LocalIME.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:DebugType=none -o dist
```

发布输出包含 `MengPin.exe`、整合词典和项目动漫词表。自包含 exe 可直接运行；普通用户使用安装程序即可。

### 原生 C++/TSF 版本

```powershell
./native/tsf/build.ps1      # 输出 native/build/MengPinTsf.dll
./native/tsf/install.cmd    # 管理员注册并加入输入法列表
```

只需要 MinGW-w64 g++；不依赖 .NET。词库与配置路径和托盘版共用，可在安装目录或源码目录（`data/`）下运行。

### 制作安装包

运行以下命令即可（首次构建会下载官方 NSIS 便携编译器）：

```powershell
./installer/build.ps1
```

输出：`release/MengPinSetup.exe` 和对应的 SHA-256 文件。脚本会先编译 `native/build/MengPinTsf.dll`，再发布托盘版设置工具，最后一起打进安装包。

## 项目结构

```text
MengPin/
├─ MengPin.sln               解决方案：引擎、应用、测试与测试宿主
├─ README.md                 项目说明、安装与构建指南
├─ CONTRIBUTING.md           贡献指南
├─ CHANGELOG.md              版本变更记录
├─ SECURITY.md               安全问题报告方式
├─ PRIVACY.md                隐私说明
├─ CODE_OF_CONDUCT.md        行为准则
├─ LICENSE                   GPL-3.0-only 许可证
├─ src/LocalIME.Core/        拼音引擎、词库、纠错、模糊音、设置
├─ src/LocalIME.App/         WinForms、键盘钩子、候选窗、托盘和设置窗口
├─ data/MengPin.dict.tsv     去重整合后的萌拼词典
├─ data/cells/               项目自整理动漫词表（用户导入文件不入库）
├─ components/skins/         六套可扩展 JSON 皮肤组件
├─ sources/rime-ice/         主词库的对应源 YAML 与来源说明
├─ assets/                   原创图标与界面截图
├─ tools/                    词库和图标构建脚本
├─ tests/                    引擎测试、文本宿主与端到端测试
├─ installer/                NSIS 脚本和一键打包脚本
├─ native/core/              原生 C++17 拼音引擎、词库、设置、V 模式
├─ native/tsf/               原生 TSF 文本服务与自绘候选窗（MengPinTsf.dll）
├─ native/cli/               原生调试命令行（query / type / assoc）
├─ native/tests/             原生回归测试（103 项）
├─ tsf/                      旧版托盘程序的 TSF 外壳（仅挂名，不处理按键）
├─ licenses/                 第三方许可证与来源总说明
└─ .github/                  CI 工作流、Issue 模板与 PR 模板
```

## 已知限制

- 默认安装的原生 C++/TSF 版本由系统 TSF 直接接管输入，不再使用键盘钩子；设置界面目前仍只在旧版托盘程序中提供，原生版读取同一份 `config/settings.tsv`。
- 旧版托盘程序采用「托盘程序 + 全局键盘钩子」，以管理员身份运行的窗口可能因 UIPI 隔离收不到按键；`tsf/` 的旧外壳仅挂名，与原生 TSF 共用 CLSID，只能装其一。两者不要同时运行，否则一次按键会被处理两次。
- 目前仅提供 64 位 Windows 版本。
- 提供六套本地皮肤；不支持双拼、云候选和在线升级。
- 繁体为逐字映射，个别多音字可能不是最佳写法。

## 贡献与许可

欢迎提交 Issue 和 Pull Request。提交前请阅读 [CONTRIBUTING.md](CONTRIBUTING.md)，并遵守 [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)；不要提交来源不明的词库、真实用户词库或按键日志。变更记录见 [CHANGELOG.md](CHANGELOG.md)。

本项目以 [GNU GPL v3](LICENSE) 发布。分发修改版或安装包时，需要同样提供 GPL 权利、许可证及对应源代码；第三方组件仍需同时遵守各自许可证。
