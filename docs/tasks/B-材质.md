# 工位 B · 材质

## 你负责什么

不再逐张修 92 张贴图。**按建筑类别给全校分配有限几种材质**，让六张验收图里有统一、可读的色块。

## 你拥有

```
Assets/Doomsday/Materials/
```

## 先读

- `docs/02-画风.md` 的色板一节
- `Reconstruction/OutdoorCampus/楼组与位置.csv` —— 599 个节点名和坐标
- `Reconstruction/OutdoorCampus/unity-objects.csv` —— Unity 里每个对象的层级
- `Assets/CampusFullBase/SketchUpMaterials.asset` —— 现有材质槽
- `Reconstruction/PublicRenderBaseline/surface-audit.tsv` —— 已采样过的材质槽

## 任务

### 1. 分类

把 599 个渲染节点分到不超过 **8 类**：

教学楼外墙 / 宿舍外墙 / 体育设施 / 道路铺装 / 广场铺装 / 植被 / 金属构件 / 玻璃

分类依据只有两个：节点组名 + 坐标。**不要按贴图内容分**，贴图本身不可信。

### 2. 建材质

每类一个材质，用 A 工位的 `ToonSurface.shader`：

- 只设 `_BaseColor` / `_ShadowColor` / `_LightColor`。
- 玻璃类例外，用带反射的模板（`Assets/PublicRenderBaseline/` 里有现成的 `Window-Reflection`）。
- 地面类保留原贴图当轻微明暗，墙体类**关掉贴图**纯色。

### 3. 映射表

产出 `Assets/Doomsday/Materials/category-map.json`：每个节点名 → 类别。这份表是唯一的真相来源，之后任何人换材质都查它。

### 4. 应用

写一个 Editor 脚本，读映射表批量赋材质，**不手工拖拽**。脚本要能重复执行且结果一致。

## 验收

六张图 + `category-map.json` + 一张"类别覆盖统计"（每类多少个节点）。

- 六张图里，同一类建筑的颜色必须一致。
- 相邻两栋楼不能是同一个颜色（否则看不出体量）。
- 地面和墙面的明度差 > 15%。

## 禁止

- 不要修改任何 `.ply`、`.fbx`、原贴图文件。
- 不要 uv 重排、不要重新烘焙。
- 不要给单个楼做特例（"这栋楼好看点"）——一旦破例，8 类就守不住了。
- 不要改光照（那是 A 工位的）。

## 卡住了怎么办

分不清类别的节点，归到"未分类"并在表里标出来。宁可留 20 个未分类，不要瞎猜。
