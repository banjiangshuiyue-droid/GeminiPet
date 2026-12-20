# ✦ GeminiPet v3.0 — Ultra-Light Native Windows .NET 8 AI Desktop Pet

<p align="center">
  <b>~646 KB Single Exe · Zero Electron Bloat · Adaptive 60/20/0 FPS · Streaming Multimodal AI · Offline TTS · System-Aware</b><br/>
  <a href="./README.md">中文文档</a> ·
  <a href="./docs/SKIN_GUIDE.md">Skin & Animation Guide</a> ·
  <a href="./CONTRIBUTING.md">Contributing</a>
</p>

---

## ✨ Why GeminiPet?

Most open-source AI desktop pets rely on Electron + Python stacks that take hundreds of megabytes on disk and 400+ MB of idle RAM. **GeminiPet** is built in pure native **Windows .NET 8 WPF** with **zero third-party runtime dependencies**, focusing on being a genuinely useful, non-intrusive daily companion that you can leave running 24/7.

### Highlights
- **Ultra-Compact & Battery-Friendly**: ~646 KB framework-dependent single executable; adaptive frame-rate governor drops from **60 FPS** (active interaction) to **20 FPS** (calm idle) and **0 FPS** (auto-hidden during fullscreen games/videos on the same monitor).
- **Streaming Multimodal AI Copilot**:
  - Real-time **SSE streaming** for both **OpenAI-compatible APIs** (DeepSeek, Ollama, OpenRouter, proxies — with reasoning-model support) and **Google Gemini native API**, with instant cancel.
  - Sliding-window **short-term multi-turn memory** + browseable reply history (`◀ / ▶`) and native zero-WebView **Markdown bubble** with per-code-block copy buttons.
  - **Multi-Monitor Snip-to-Ask (`Alt+S`)**: Mixed-DPI virtual screen capture with thumbnail preview — press Enter for instant analysis or type a custom question. Also supports `Ctrl+V` clipboard image paste.
  - **Drag & Drop File Feeding**: Drop images, source code, logs, or markdown files directly onto the pet for one-click summarization, bug analysis, or Q&A.
  - **Zero-API Direct Fallback**: Works out-of-the-box without an API key by copying text/screenshots to clipboard and launching Gemini.
- **System-Aware Companionship**:
  - **Multi-Monitor Window Snapping**: Drag near any window's top edge to sit and follow it; drag to any monitor's left/right edge to peek.
  - **Performance Radar**: Low-overhead CPU/RAM monitoring with automatic celebration alerts when long-running heavy workloads (builds, renders, simulations) finish.
  - **WASAPI Music Visualizer**: Zero-microphone-permission playback peak detection with automatic hot-swapping (`IMMNotificationClient`) when switching headphones or speakers.
- **Expressive & Extensible**:
  - **Skin Engine v2**: Backward-compatible static PNG skins plus multi-frame sequences, SpriteSheet slicing, natural auto-blinking (`idle_blink`), and live hot-reload.
  - **Subtle Look-At Parallax**: Gently tilts toward nearby cursors and relaxes back to 20 FPS idle when you move away.
  - **Dual-Engine TTS**: Native Windows OneCore/SAPI offline voices (zero binary bloat) + optional OpenAI `/v1/audio/speech` compatible endpoint.
  - **4-Tab Settings Center**: One-click AI connection test, TTS voice preview, visual hotkey recorder, visual quick-launcher manager, and flexible 15/25/45-min Pomodoro timer.

---

## 🛠️ Build from Source

Requires Windows 10/11 and [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```powershell
# Run unit tests & build lightweight single-file GeminiPet.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Build standalone (self-contained) release package
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SelfContained
```

On first launch, local config files (`config/ai_config.json`, `config/settings.json`, `config/shortcuts.json`) are automatically initialized from `config/*.example.json` and excluded from Git via `.gitignore` so API keys are never accidentally committed.

---

## 📜 License & Artwork Attribution

- Source code is licensed under the **MIT License** (see [LICENSE](./LICENSE)).
- Bundled fan character sprites under `skins/gemini-zipzippipe/` originate from community artist **ZipZipPipe** (`shuaizenge/ai-girls`) and are subject to non-commercial attribution terms (see [refs/AI-GIRLS-NOTICE.md](./refs/AI-GIRLS-NOTICE.md)).
