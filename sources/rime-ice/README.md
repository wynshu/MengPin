# rime-ice 对应源文件

这里保存生成 `data/dict.tsv` 所需的原始词库，便于审查、修改和完整重建。

- 上游：https://github.com/iDvel/rime-ice
- 许可证：GNU GPL v3，见 `../../licenses/rime-ice-GPL-3.0.txt`
- 原路径：`cn_dicts/base.dict.yaml`、`cn_dicts/8105.dict.yaml`
- 本仓库取得文件日期：2026-12-20
- 记录的上游 main 提交：`a324536f15d62f0f46315c4ee93f58d01d294342`

注意：日期和提交号用于说明本次整理时的来源快照。若替换为其他版本，请同时更新本文件并重新运行：

```powershell
python tools/build_dict.py
```

原始 YAML 是词库数据的对应源文件；`data/dict.tsv` 是由脚本生成的派生数据，二者和构建脚本应一起保留。
