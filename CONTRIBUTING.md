# Contributing to GeminiPet

感谢你对 **GeminiPet** 的关注！无论是修复 Bug、提交新皮肤指南，还是新增实用且克制的功能，都非常欢迎。

## 核心设计原则（请共同守护）
1. **极致轻量与零膨胀**：保持纯 `.NET 8` Windows 原生 WPF，避免引入 WebView2、大型多媒体框架或重型第三方依赖，让单文件体积与待机内存始终克制。
2. **省电优先**：所有视觉效果须配合 `PetWindow` 的自适应帧率（60 / 20 / 0 FPS），静止状态不能强制锁死高帧率。
3. **默认不打扰**：新功能应优先通过用户主动触发或设置开关启用，不弹窗、不强迫养成。
4. **隐私与安全**：切勿提交 `config/ai_config.json`、`config/settings.json` 或任何真实 API Key。

## 本地开发与测试
```powershell
# 运行全部单元测试
dotnet test tests/GeminiPet.Tests/GeminiPet.Tests.csproj

# 编译并发布本地测试版 GeminiPet.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

提交 PR 前请确认：
- 编译做到 `0 Warning, 0 Error`
- 现有全部 `xUnit` 测试通过，且新增核心纯逻辑附带对应单元测试
- 涉及第三方美术素材时请附上明确的来源与许可声明
