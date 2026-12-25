# 宠物素材目录

把新的桌宠素材包放到 `Assets\Pets\<文件夹名>\`，程序里就能在「外观 → 桌宠素材」中选用；无需改代码或重新编译。

## 素材包结构

```text
Assets\Pets\
  mochi\
    pet.json
    idle.png
    pet.png
    eat_01.png
    eat_02.png
```

`pet.json` 示例：

```json
{
  "id": "mochi",
  "name": "糯米",
  "description": "一只爱打盹的糯米团子",
  "displayScale": 1.0,
  "offsetX": 0,
  "offsetY": 0,
  "animations": {
    "idle":  { "frames": ["idle.png"],                "frameDurationMs": 220, "loop": true },
    "pet":   { "frames": ["pet.png"],                 "frameDurationMs": 120, "loop": false },
    "eat":   { "frames": ["eat_01.png", "eat_02.png"], "frameDurationMs": 140, "loop": false },
    "play":  { "frames": ["play.png"],                "frameDurationMs": 100, "loop": false },
    "sleep": { "frames": ["sleep.png"],               "frameDurationMs": 260, "loop": true },
    "drag":  { "frames": ["drag.png"],                "frameDurationMs": 120, "loop": true },
    "walk":  { "frames": ["walk_01.png", "walk_02.png"], "frameDurationMs": 110, "loop": true }
  }
}
```

## 字段说明

| 字段 | 必填 | 说明 |
| --- | --- | --- |
| `id` | 否 | 素材包唯一标识，默认用文件夹名；不能是保留值 `builtin` |
| `name` | 否 | 界面显示名称，默认用文件夹名 |
| `description` | 否 | 在下拉列表中展示的一句话说明 |
| `displayScale` | 否 | 整体放大倍率，范围 0.3–3.0，默认 1 |
| `offsetX` / `offsetY` | 否 | 以脚底中心为原点的像素偏移，可负可正 |
| `animations` | 是 | 动作名 → 动画。动作名使用 `idle` `pet` `eat` `play` `sleep` `drag` `walk` |
| `frames` | 是 | 帧文件路径数组，相对于 `pet.json` 所在目录；支持 PNG / JPG / GIF |
| `frameDurationMs` | 否 | 每帧时长（毫秒），默认 160 |
| `loop` | 否 | 是否循环播放，默认 true |
| `fallback` | 否 | 预留字段。当前缺失动作会自动回退到 `idle`，再回退到第一个可用动画 |

## 说明与限制

- 建议使用透明底 PNG；不透明的 JPG/GIF 会带着背景一起显示。
- 单张 GIF 会被展开成逐帧动画，但所有帧共用 `frameDurationMs`，不读取 GIF 自带帧间隔。
- 动作缺失时不会报错：例如只提供 `idle`，喂食、玩耍等动作都会播放 `idle`。
- 画面按约 222×212 的设计像素等比缩放并对齐脚底中心；如果素材留白较多，用 `displayScale` 或 `offsetX`/`offsetY` 微调。
- 以 `_` 或 `.` 开头的文件夹会被忽略，可用来放草稿。格式不对的素材包会被跳过，并在「外观 → 桌宠素材」的提示里说明原因。
- 这里的说明文件由构建脚本刷新；你新增的素材包文件夹不会被 `build.ps1` 删除。
