# 工位 D · 地面与缺面修复

## 你负责什么

让玩家在演示路线上走过去时，**不会看到透天的洞，也不会被看不见的坎绊住**。只管这一段，不要修全校。

## 你拥有

```
Assets/OutdoorCampus/Geometry/      （只增不改）
Assets/OutdoorCampus/Editor/OutdoorCampusAudit.cs  （只加修复，不改走测逻辑）
Reconstruction/OutdoorCampus/       （修复证据）
```

**不要修改** `OutdoorCampusBuild.cs` 里已有的碰撞提取逻辑，除非有证据表明它错了。

## 背景

已知问题：
- 源 SketchUp 模型本身地面就有小台阶和高差。
- 碰撞是从可见面提的，所以那些小台阶被带进了碰撞体。
- 部分楼脚和角落缺面，抬头能看到天。

`Reconstruction/OutdoorCampus/验收.md` 里有完整的"尚未通过"清单。

## 任务

### 1. 锁定演示路线

从 `Reconstruction/OutdoorCampus/targets.json` 取这几条：

```
n-corridor → campus-center → rocket → courts-approach
```

这条路约 200 米，是演示第三幕的走线。**只修这条路两侧各 5 米的范围。**

### 2. 补缺面

- 沿路线找出所有能看见天空的地面缺口。
- 用不可见的碰撞面补齐（`MeshCollider` + 关闭渲染，或者放在一个专门层）。
- 补面高度取相邻两侧的高程中值，**不要比周围高**，宁可低 3 cm。

### 3. 压平高差

- 记录路线上每一处单步高差 > 8 cm 的位置。
- 高于 8 cm 的用斜坡过渡（1:6 坡度），不要直接削平。
- 调整 `CharacterController` 的 `stepOffset`（建议 0.35）和 `slopeLimit`（建议 55）。
- 如果改了 `CharacterController` 参数，必须重跑一次走测确认不掉地。

### 4. 复验

用现有的 `OutdoorCampusAudit` 跑一遍，对比 `continuous-walk.json` 里 `n-corridor` 和 `rocket` 两条的结果。

## 验收

`Reconstruction/Shots/D-Ground/` 下交六张图 + 一份 `route-report.md`：

- 六张图里不能有透天的洞。
- 一份路线逐点高差表（每 10 米一个采样）。
- 走测结果：`n-corridor` 和 `rocket` 两条的 `traveledMeters` 不低于改前，`issue` 为空。

## 禁止

- 不要修演示路线以外的区域。**现在的 AI 一定会想把全校修一遍，这是被明确禁止的。**
- 不要动 `FullCampusBase.prefab`。
- 不要重新导出 FBX。
- 不要动 `Assets/CampusDec11/` 和 `Assets/StreamingAssets/CampusDec11/*.ply`。
- 不要做新的走测扩展——现有 13 区 4,177 米已经够了。

## 卡住了怎么办

补不上的缺口，在图上标出来，写清楚坐标和"补不了的物理原因"。不要假装补好了。
