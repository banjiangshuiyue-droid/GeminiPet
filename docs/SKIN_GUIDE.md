# 👗 GeminiPet 皮肤与多帧动画制作指南 (Skin Guide v2)

GeminiPet 支持将任意角色皮肤包放入 `skins/<你的皮肤目录>/` 中，无需重新编译，桌宠会自动热扫描并在右键菜单 **👗 切换角色皮肤** 中展示。

---

## 1. 目录结构

```text
skins/
└── my-character/
    ├── skin.json          # 皮肤清单与姿态映射（必填）
    ├── icon.ico           # 托盘与窗口图标（可选）
    ├── idle.png           # 正面待机（推荐 500x580 透明背景 PNG）
    ├── idle_blink.png     # 闭眼眨眼帧（可选，存在时自动每 3~6 秒自然眨眼！）
    ├── happy.png          # 开心/摸头/完成提醒
    ├── drag.png           # 被拎起拖拽
    ├── sleep.png          # 闲置打盹
    ├── sit_edge.png       # 吸附在应用窗口顶边的坐姿
    ├── peek_side.png      # 吸附在屏幕左右边缘的探头姿
    ├── work_hard.png      # CPU 满载/AI 思考姿态
    └── music_vibe.png     # 听歌节拍律动姿态
```

> **规范建议**：所有姿态图保持一致画布比例（默认推荐 `500 × 580`，人物脚底对齐画面底部约 95% 处，透明背景 PNG），切换姿态时就不会出现画面跳动。加载时引擎会自动降采样并冻结位图以节省内存。

---

## 2. `skin.json` v1（静态单图模式，最简入门）

```json
{
  "schemaVersion": 1,
  "id": "my-character",
  "name": "我的原创角色",
  "author": "YourName",
  "icon": "icon.ico",
  "poses": {
    "idle": "idle.png",
    "idle_blink": "idle_blink.png",
    "happy": "happy.png",
    "drag": "drag.png",
    "sleep": "sleep.png",
    "sit_edge": "sit_edge.png",
    "peek_side": "peek_side.png",
    "work_hard": "work_hard.png",
    "music_vibe": "music_vibe.png",
    "think_ai": "work_hard.png"
  }
}
```

未单独配置的姿态会自动优雅回退到 `idle.png`。

---

## 3. `skin.json` v2（多帧序列 & SpriteSheet 图集动画）

v2 完全兼容 v1，你可以只把想动起来的姿态改成动画对象，其余保持静态单图：

### 方式 A：多帧 PNG 文件数组 (`frames`)
```json
{
  "schemaVersion": 2,
  "id": "my-animated-pet",
  "name": "会动的小宠物",
  "author": "YourName",
  "poses": {
    "idle": "idle.png",
    "idle_blink": "idle_blink.png",
    "walk_1": {
      "frames": ["walk_a.png", "walk_b.png", "walk_c.png", "walk_d.png"],
      "fps": 6,
      "loop": true
    },
    "music_vibe": {
      "frames": ["music_1.png", "music_2.png"],
      "fps": 4,
      "loop": true
    }
  }
}
```

### 方式 B：SpriteSheet 网格图集 (`spriteSheet`)
将等宽等高的动作帧拼成一张透明 PNG 图集（按从左到右、从上到下排列），加载时一次性切片缓存、零运行期 GC：

```json
{
  "poses": {
    "happy": {
      "spriteSheet": "happy_sheet.png",
      "cols": 4,
      "rows": 2,
      "frameCount": 6,
      "fps": 8,
      "loop": true
    }
  }
}
```

| 字段 | 说明 | 默认值 |
| :--- | :--- | :--- |
| `frames` | 按顺序播放的 PNG 文件名数组 | — |
| `spriteSheet` | 网格图集 PNG 文件名 | — |
| `cols` / `rows` | 图集列数 / 行数 | `1` / `1` |
| `frameCount` | 实际有效帧数（末行不满时使用，`0` 表示 `cols * rows`） | `0` |
| `fps` | 播放帧率（限制 `0.5 ~ 30`） | `6.0` |
| `loop` | 是否循环播放（`false` 时停在最后一帧） | `true` |

---

## 4. 自动眨眼提示

只要皮肤中存在 `idle_blink.png`（或在 `poses` 中映射了 `idle_blink`），桌宠在 `idle` 和 `sit_edge` 状态下会自动每隔 **3.2 ~ 6.5 秒** 触发一次 125ms 的自然眨眼（含 22% 概率的灵动双眨眼）。无需任何额外代码配置！
