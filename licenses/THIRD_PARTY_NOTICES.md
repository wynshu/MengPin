# 第三方组件与许可说明

MengPin（萌拼输入法）整体以 **GNU GPL v3** 发布，见仓库根目录 `LICENSE`。本文件记录随源码或安装包分发的第三方内容。保留这些说明是开源再分发条件的一部分，请勿删除。

## 1. 雾凇拼音 rime-ice 词库

- 上游项目：https://github.com/iDvel/rime-ice
- 许可证：GNU GPL v3，全文见 `licenses/rime-ice-GPL-3.0.txt`
- 使用的原始数据：`cn_dicts/base.dict.yaml`、`cn_dicts/8105.dict.yaml`
- 对应源文件：仓库 `sources/rime-ice/`
- 修改方式：`tools/build_dict.py` 对词条进行过滤、去重、拼音合并、声母生成及权重整理，输出 `data/dict.tsv`
- 来源版本记录见 `sources/rime-ice/README.md`

原始词库文件还保留了其文件头中列出的上游数据出处。重新构建词库必须使用仓库内的对应源文件，不应只保留生成后的 TSV。

## 2. OpenCC 简繁字表

- 上游项目：https://github.com/BYVoid/OpenCC
- 使用内容：`STCharacters.txt`（本项目文件 `src/LocalIME.App/Assets/st.txt`）
- 许可证：Apache License 2.0，全文见 `licenses/OpenCC-Apache-2.0.txt`
- 用途：本地简体到繁体的逐字转换

原数据文件中的来源和许可头均已保留。

## 3. .NET 运行时（仅自包含安装包）

- 项目：https://github.com/dotnet/runtime
- 许可证：MIT，全文见 `licenses/dotnet-LICENSE.txt`
- 第三方声明：`licenses/dotnet-THIRD-PARTY-NOTICES.txt`

发布安装包采用 .NET 自包含发布，以便目标电脑无需另行安装 .NET 桌面运行时。这些组件归各自权利人所有。

## 4. MengPin 动漫词汇

- 文件：`data/cells/MengPin.Anime.tsv`
- 来源：MengPin 项目按常见动漫作品名、角色名人工整理并逐词标注拼音
- 可重建脚本：`tools/build_anime_cell.py`
- 许可证：GPL-3.0-only，与项目一致

**本项目不分发从搜狗或其他商业输入法网站下载的细胞词库，也不把这类词库改名后纳入安装包。** 程序仅保留对 `.scel` 兼容格式和文本词表的导入能力；用户应只导入自己制作、已获授权或许可允许再分发的词库。格式兼容不代表与任何商业厂商存在合作或背书。

动漫作品名、角色名仅作为文字输入词条，相关名称及作品权利归各自权利人；项目没有捆绑这些作品的图片、音乐、视频或官方素材。

## 5. 程序代码与界面素材

- MengPin 的 C# 代码、安装脚本、构建脚本由项目贡献者编写，以 GPL-3.0-only 发布。
- 应用图标和候选窗头像为项目生成的原创粉发少女形象，并非现有动漫角色或第三方软件图标；随项目以 GPL-3.0-only 发布。
- 中文输入法中“细胞词库”“简拼”“模糊音”等属于功能或格式称谓，不代表使用其他厂商的程序代码。

## 格式参考

`.scel` 解析器为项目独立实现，格式字段参考公开技术资料：https://nopdan.com/2022/05/02-sogou-scel/ 。该参考用于实现文件格式兼容，不表示项目中包含该网站或任何输入法的词库数据。
