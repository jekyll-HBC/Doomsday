# 工位 A · 画风（渲染管线）

## 你负责什么

把 `Assets/OutdoorCampus/OutdoorCampus.unity` 里的校园，从"干净的建筑模型"变成"末日漫画"。你只写渲染，不碰内容和玩法。

## 你拥有

```
Assets/Doomsday/Look/
```
里面目前是空的，所有东西你自己建。**不要修改这个目录以外的任何文件。**

## 先读

1. `docs/02-画风.md` —— 画风定稿（颜色、光照、拆解表）
2. `docs/04-验收机位.md` —— 六台固定相机和规格
3. `Reconstruction/PublicRenderBaseline/settings.txt` —— 已经调好的相机参数，照抄

## 环境

- Unity **2022.3.62f3c1**，**Built-in 渲染管线**。
- 工程**没有装任何渲染包**：没有 URP/HDRP，没有 Post Processing Stack。所有后处理必须用 `OnRenderImage` + `Graphics.Blit` 手写。
- 场景里已有一个 Directional Light 和 `RenderSettings.ambientMode = Flat`。

## 任务，按顺序

### 1. `ToonSurface.shader`

替换现有的 `SketchUpSurface` / `MatteSurface`。

- 输入 `_MainTex`（保留原 UV）、`_BaseColor`、`_ShadowColor`、`_LightColor`。
- `NdotL` 量化成 **3 档**，边界要硬，不要 smoothstep 过渡。
- 加衰减：`_ShadeThreshold`、`_RimPower` 可选。
- 支持 `_Cutout`（用 alpha 裁切，处理树木和标志）。
- 天空盒不要接这个着色器。

### 2. `InkOutline.cs` + `InkOutline.shader`

全屏后处理描边，**不要用反向外壳**（599 个网格会翻倍 draw call）。

- 用 `Camera.depthTextureMode |= DepthTextureMode.Depth | DepthTextureMode.DepthNormals`。
- 深度差 + 法线夹角双阈值检测边缘。
- 线宽 1–2 px 可调，颜色取画风规范里的阴影色。
- 远景线要淡出，否则 150 米外的楼会糊成黑块。

### 3. `GradeRain.cs` + `GradeRain.shader`

一个后处理里做完：调色、雾、暗角、颗粒、雨。

- 调色：压饱和，暗部偏冷、亮部偏暖，按 `docs/02-画风.md` 的色板。
- 雾：线性，近 15 m 到远 180 m，`#8E979C`。
- 雨：屏幕空间斜线，速度可调，**静止时也要看得出在下雨**。
- 全部参数要有默认值，且能一键归零（关掉后回到原画面）。

### 4. `LookToggle.cs`

挂在场景根节点上，一个 bool `doomsdayOn`。关掉时六张验收图必须和改动前一模一样。

## 验收

`Reconstruction/Shots/A-Look/` 下交六张 1280×720 PNG + `settings.txt`，命名见 `docs/04-验收机位.md`。

判定标准：
- 六张里的建筑都有明显三档明暗。
- 六张里的建筑轮廓都有连续墨线。
- 六张的整体色调一致。
- 能看出在下雨。
- 关掉开关后，六张回到改动前的样子。

**只交 N 座那一张 = 不通过。**

## 禁止

- 不要改 `Assets/CampusFullBase/`、`Assets/StreamingAssets/`、`Assets/OutdoorCampus/Geometry/`。
- 不要改 `Assets/Doomsday/Materials/`（那是 B 工位的）。
- 不要在场景里增删物体。
- 不要为了画面好看去调相机位置——六台相机是锁死的。
- 不要引入任何 Unity 包。

## 卡住了怎么办

两天内做不完就交半成品：哪一层能用、哪一层没做完、六张图里哪张最差，写清楚。**不要为了让指标好看去改验收机位。**
