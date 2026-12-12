# 澳科大实拍素材库

这批素材来自 `D:/CG` 的 11 条 DJI 原片，总计 **43 分 01.54 秒**。已整理成 **10 个区域、69 个片段、3,878 张 1600×900 JPG**，另有 13 张外部参考照片。源文件名、大小及修改时间已核对，原片仍在 `D:/CG`。

| 要找什么 | 从这里打开 |
|---|---|
| 按楼栋和路线看素材 | [按区域查素材](按区域查素材.md) · [覆盖表](coverage.csv) |
| 找台阶、路缘及其他固定点 | [重点机位与缺口](重点机位与缺口.md) · [21 个机位原图索引](selected-viewpoints.csv) |
| 查原片名称、设备及精确时间 | [原片清单](sources.csv) · [逐帧时间码](frames.csv) · [FFmpeg 提取记录](extraction-metadata.json) |
| 查宿舍、教学楼、医院方向和早期鸟瞰参考 | [参考照片总览](ReferencePhotos/overview.jpg) · [照片清单](reference-photos.csv) |
| 查新配准和 3DGS 结果 | [试配准与训练记录](Validation/README.md) |

## 如何选素材

- 每段都带 `preview.jpg` 和 `frame-times.csv`。区域表里有视角方向、可见地标、遮挡和时间范围。时间窗使用左闭右开，逐帧表的时间来自原片视频轨 PTS，文件名显示到毫秒。
- `Frames` 收录 **2,789 张**匹配输入候选帧。已有重建区块附项目 PLY 链接，原有训练的精确时间窗、相机记录和验证见[现有重建进度](../Dec11-Campus-Progress.md)。新抽帧以相同时间范围组织，原训练数据由各自的既有运行目录保存。
- `ReferenceFrames` 收录 **1,084 张**待筛或参考帧，常见情况包括原地、近距离仰拍、积水、工地围挡和跨片转向。`ReviewFrames` 收录 **5 张**单列的近重复或遮挡帧，其中 4 张来自 `0542 04:21.344–04:23.346` 球场外道的近处人物。分类根据抽查画面与质量检测，剩余人车、玻璃反光和施工临设需按用途复核。
- 外部参考照片单独存放。照片表保留 CG 中的文件名和可推断的来源入口，13 张副本与原件的 SHA-256 内容一致。外部原照用于本机位置和外观参考。

## 接到现有重建流程

将同一连续片段的 `Frames` 指给 [COLMAP 配准入口](Register-FrameSection.py)。从 `Sparse/<模型编号>` 与对应帧目录交给项目现有的 [Brush 训练入口](../Train-ExistingModel.ps1)。按段核对注册数量、有效点、重投影误差和轨迹，跨 DJI 机身组合时分别建相机 ID。新 PLY 带有原始模型坐标，进入全校场景前需对齐 SketchUp 底模并验证路面、墙脚和碰撞。

提取和归档的入口为 [Extract-CampusFrames.py](Extract-CampusFrames.py) 与 [Organize-CampusFrames.py](Organize-CampusFrames.py)，人工分段和暂缓帧分别在 [sections.tsv](sections.tsv) 与 [frame-holds.tsv](frame-holds.tsv)。原片时间码和帧分组用[归档完整性检查](catalog-verification.json)复核过。
