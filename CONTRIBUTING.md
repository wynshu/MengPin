# 参与贡献

感谢你对 MengPin（萌拼输入法）的关注。

## 开发环境

- Windows 10/11 x64
- .NET 10 SDK
- Python 3（仅重建词库或图标时需要）

## 提交前检查

```powershell
dotnet build tests/LocalIME.Tests/LocalIME.Tests.csproj -c Release
& tests/LocalIME.Tests/bin/Release/net10.0/LocalIME.Tests.exe "$PWD/data"
```

修改键盘行为后，还应运行 `tests/e2e.ps1`。该测试会模拟真实按键并关闭正在运行的萌拼进程，请先保存工作。

## 词库与版权

- 不要提交从商业输入法网站下载、来源不明或不允许多次分发的词库。
- 不要通过删除来源、改名或去除文件头的方式掩盖第三方内容。
- 新增第三方代码、数据或素材时，必须在 `THIRD_PARTY_NOTICES.md` 写明来源和许可证，并附上许可全文。
- 用户词库、设置和日志属于本机隐私数据，已被 `.gitignore` 排除，不要强制提交。

提交即表示你同意以仓库的 GPL-3.0-only 许可证发布你的贡献，并确认你有权提交这些内容。
