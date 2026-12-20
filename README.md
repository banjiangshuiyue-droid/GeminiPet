# ✦ GeminiPet v3.0 — Windows 极简原生 .NET 8 AI 效率桌宠

<p align="center">
  <b>不到 650 KB 单文件 · 零 Electron 内存黑洞 · 自适应 60/20/0 FPS 省电 · 流式多模态 AI · 离线语音 · 系统感知</b><br/>
  <a href="./README_EN.md">English Documentation</a> ·
  <a href="./docs/SKIN_GUIDE.md">皮肤与多帧动画制作指南</a> ·
  <a href="./CONTRIBUTING.md">参与贡献</a>
</p>

---

## ✨ 为什么做 GeminiPet？

市面上大多数 AI 桌宠基于 Electron / Python 全家桶，动辄几百 MB 体积与 400+ MB 常驻内存，适合尝鲜却很难 24 小时留在工作桌面上。

**GeminiPet** 坚持**纯 Windows 原生 .NET 8 WPF + 零第三方运行库依赖**，把「桌面陪伴感」和「高频日常效率」克制地融合进一个不到 **650 KB** 的单文件可执行程序中：

| 对比维度 | GeminiPet v3.0 | 传统 Electron / Python AI 桌宠 |
| :--- | :--- | :--- |
| **核心体积（轻量版）** | **~646 KB** 单 exe（依赖本机 .NET 8 Desktop） | 150 MB – 2 GB+ |
| **省电与帧率调度** | **60 FPS 互动 → 20 FPS 静置 → 0 FPS 全屏休眠** | 常驻浏览器渲染循环 |
| **AI 门槛** | 支持 **OpenAI 兼容 / Gemini 原生** + **免 API 直达兜底** | 通常需要复杂环境配置 |
| **日常效率联动** | 多屏截屏带文字提问、拖放文件分析、CPU 大任务完结提醒、WASAPI 听歌律动 | 偏聊天/直播展示 |

---

## 🚀 核心功能一览

### 1. 真正顺手的桌面 AI 副驾驶
- **双协议 SSE 流式打字机**：原生支持 **OpenAI 兼容接口**（DeepSeek / 中转站 / 本地 Ollama）与 **Google Gemini 原生 API**，实时吐字、自动识别 DeepSeek `reasoning_content` 推理态，支持随时 **⏹ 停止生成**。
- **短期多轮记忆 & 历史回看**：滑动窗口记住最近 N 轮上下文（闲置超时自动开新话题，图片不重复上传省 Token），气泡顶栏支持 `◀ / ▶` 翻看历史回答、`🧹` 一键清记忆。
- **多屏框选截屏 + 自定义提问 (`Alt+S`)**：支持跨多显示器（含不同 DPI 缩放与负坐标副屏）冻结框选，截完图在输入条显示缩略图——直接回车走默认识别/解报错，也可顺手补一句具体问题；平时输入框内直接 `Ctrl+V` 即可粘图提问。
- **桌面文件直接拖放“投喂”**：把图片、代码（`.cs/.py/.ts/.json` 等）、文档或 `.log` 直接拖到桌宠身上，松手即弹出「📝 总结要点 / 🐛 分析报错 / 🔍 通俗解释」快捷提问。
- **免 API 零配置兜底**：不填 API Key 也能用，问题或截图自动复制到剪贴板并一键拉起 Gemini 网页/桌面端。
- **原生轻量 Markdown 气泡**：零 WebView 渲染 `**粗体**`、`` `行内代码` ``、列表与深色代码块卡片（每个代码块带独立一键复制按钮）。

### 2. 克制而聪明的系统感知
- **多屏窗口趴顶吸附 & 边缘探头**：拖到任意应用窗口顶边自动吸附为悬腿坐姿跟随移动；拖到主/副屏左右边缘自动缩进探头偷看。
- **同屏全屏自动 0 FPS 隐身**：在桌宠所在显示器全屏看视频、打游戏或放 PPT 时自动隐藏并停掉渲染循环，退出全屏无缝恢复（副屏全屏不误伤主屏桌宠）。
- **电脑性能雷达 & 大任务完结提醒**：极低开销监测 CPU/RAM；持续高负载（如编译、仿真、渲染）跑完回落后自动气泡欢呼提醒。
- **WASAPI 听歌节拍律动（支持耳机热切换）**：无需麦克风权限直接监听系统播放峰值，插拔蓝牙耳机/切换默认声卡自动重绑不断联。
- **电量与深夜关怀**：低电量 (<20%) 提醒、接入电源充电欢呼、深夜护眼提示。

### 3. 活人感表现、离线语音与效率工具箱
- **v2 多帧序列 & SpriteSheet 动画引擎**：向后兼容静态 PNG 皮肤，支持多帧数组、网格图集切片、`idle_blink` 自然自动眨眼、`skins/` 目录热重载。
- **微交互细节**：鼠标靠近时柔和微倾注视（远离回正省电）、连续摸头 5 下触发超载星芒彩蛋。
- **零膨胀双引擎语音朗读 (TTS)**：
  - 默认原生调用 Windows 本机 **OneCore / SAPI 离线语音**（如 `Microsoft Yaoyao` 女声，零费用零延迟）；
  - 可选对接 **OpenAI 兼容 `/v1/audio/speech`**（兼容本地 GPT-SoVITS / CosyVoice / Edge-TTS 网关）。
- **4 标签页深紫星夜设置中心**：支持 **⚡ 一键测试 AI 连接**、**🔊 音色试听**、**键盘直接录入自定义全局热键**、**可视化管理快捷启动菜单**与 **15/25/45 分钟番茄专注钟**。

---

## 📦 快速开始

### 方式一：直接下载 Release（推荐）
1. 前往 [Releases](../../releases) 下载：
   - **`GeminiPet-win-x64-lite.zip`**（约 2 MB 含默认皮肤，需 Windows 已安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)）
   - **`GeminiPet-win-x64-standalone.zip`**（独立免运行库版，解压双击即用）
2. 解压后双击 `GeminiPet.exe` 启动；首次运行会自动从 `config/*.example.json` 生成本地配置。
3. 右键桌宠或悬停点击 **⚙ 设置中心** 即可配置 AI 接口、音色与热键。

### 方式二：从源码编译（需 .NET 8 SDK）
```powershell
# 运行全部单元测试并编译单文件 GeminiPet.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 构建精简发布包（dist/GeminiPet-win-x64-lite）
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Release

# 构建独立免运行库发布包（dist/GeminiPet-win-x64-standalone）
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SelfContained
```

---

## 🏗️ 项目架构

```text
GeminiPet/
├── GeminiPet.sln
├── build.ps1                          # 一键测试 + 单文件发布脚本
├── config/                            # 配置模板（运行期本地配置已被 .gitignore 保护）
│   ├── ai_config.example.json
│   ├── settings.example.json
│   ├── shortcuts.example.json
│   └── dialogues.json                 # 可热加载的自定义台词库
├── skins/                             # 角色皮肤包目录（支持 v1 静态图与 v2 多帧/图集）
│   └── gemini-zipzippipe/
├── src/GeminiPet/
│   ├── Core/                          # 纯领域层：ConfigModels / PetStateMachine / PetPhysicsEngine
│   ├── AI/                            # AiChatClient (SSE 流式) / ConversationMemory
│   ├── Platform/                      # WindowSnapper / AudioReactor / PerfMonitor / HotkeyManager / FileDropHandler
│   ├── Skins/                         # SkinManager (v1+v2 切片与眨眼调度)
│   ├── Speech/                        # SpeechService (OneCore COM + OpenAI TTS)
│   └── UI/                            # PetWindow / BubbleView / AiInputDrawer / ScreenSnipper / SettingsDialog / TrayManager
├── tests/GeminiPet.Tests/             # xUnit 自动化单元测试
└── docs/SKIN_GUIDE.md                 # 自定义皮肤与多帧动画制作指南
```

---

## 🎨 版权与素材署名声明

- 本项目**源代码与脚本**采用 [MIT License](./LICENSE) 开源。
- 默认角色皮肤 `skins/gemini-zipzippipe/` 基于社区画师 **ZipZipPipe**（[shuaizenge/ai-girls](https://github.com/shuaizenge/ai-girls)）创作的 Gemini 娘二次元形象制作，仅限学习与非商业同人分享，请遵守原作者署名与非商用条款，详见 [refs/AI-GIRLS-NOTICE.md](./refs/AI-GIRLS-NOTICE.md)。
- 欢迎参照 [docs/SKIN_GUIDE.md](./docs/SKIN_GUIDE.md) 制作并分享你自己的角色皮肤包！
