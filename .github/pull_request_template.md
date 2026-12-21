## 改了什么

<!-- 简述改动内容；关联 Issue 时写 Fixes #编号 -->

## 为什么这么改

<!-- 说明要解决的问题，避免只写“优化了一下” -->

## 怎么验证的

- [ ] 已运行引擎测试：`dotnet run --project tests/LocalIME.Tests/LocalIME.Tests.csproj -c Release -- data`
- [ ] 修改键盘行为后运行了 `tests/e2e.ps1`
- [ ] 修改词库构建脚本后重新生成了词典（如有）

## 开源合规检查

- [ ] 没有提交来源不明、不允许再分发的第三方词库或素材
- [ ] 新增第三方代码、数据或素材已在 `licenses/THIRD_PARTY_NOTICES.md` 写明来源和许可证
- [ ] 没有包含真实用户词库、设置、按键日志等隐私数据
- [ ] 同意以项目的 GPL-3.0-only 许可证发布本次贡献
