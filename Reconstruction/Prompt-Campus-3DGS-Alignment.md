# 给 3DGS 对齐 AI｜N 座接缝、B 座入口、J/R 通道

我在做澳科大校园第一人称项目 Doomsday MUST。Unity 整合另有人负责。你的任务是把已有区块可靠地放到同一套米制坐标，交出可在 Unity 里直接复核的变换和证据。先利用现有稀疏结果，出现具体问题再重选帧或重训。

## 输入和坐标

- 工程根 `C:/Users/hemik/Documents/Codex/2026-12-08/doomsday-must-0-ai-2026-12/outputs/DoomsdayMUST/`，原片 `D:/CG/`。现状、选用的 PLY、时间码与日志见 `Reconstruction/Dec11-Campus-Progress.md`，完整原片名单见 `Reconstruction/Dec11-Full-Campus-Reconstruction-Handoff.md`。
- 全校 SketchUp 导出 `D:/DoomsdayMUST/CampusExport-2026-12-10/CampusModel/`。以 `Campus_All.obj`（米，Z 向上）或已核对的模型几何作地标基准。现有 Unity 局部世界坐标为 `(X+1080, Z, Y-2240)`，输入是 SketchUp 米制坐标；详见 `Assets/CampusRoute01/Reference.txt`。
- N 座已有基准 `Reconstruction/Runs/Dec11NCorridor/alignment-data.json`。Unity PLY 变换和坐标手性以 `Assets/Editor/Dec11CorridorScene.cs` 为准，原文件用 `(s,-s,s)` 映射 PLY 轴。先验证导入到 Unity 的标记点位置再确认坐标契约。
- N 座外侧初值 `Reconstruction/Runs/Dec11NExterior/alignment-provisional.json`；接缝初值 `Reconstruction/Runs/Dec11NSeamWide/alignment-provisional.json`。后者用 0001、0002 共享的 846 个三维点建立相对关系。纯相机留出指标无法替代对真实路缘的验收。

## 执行顺序

1. **N 座接缝**。利用 `0001 06:51–07:33` 与 `0002 00:34–01:10`，查 N 座楼角、斑马线两端、路缘和柱脚。原 N 座窗角独立三角化的世界坐标差约 1.1–2.8 米，优先验证地面附近和异向视角。对比已有变换和你修订的变换，说明沿路影响。统一坐标前保留现有可走的 N 连廊作为基准。
2. **B 座入口**。`0001 00:42–01:20` 已训练，目录 `Reconstruction/Runs/Dec11BEntrance/`。拟合校徽楼外角、门柱、台阶平台与固定路缘。给出能测量的楼脚、台阶和过渡信息。
3. **J/R 通道和 R 座台阶**。使用 `Reconstruction/Runs/Dec11JRPassage/Brush1800/` 和 `Reconstruction/Runs/Dec11RStepsApproach/Brush1800/`。先找 R 外角、J 外梯和共视的平台/扶手。0541 长段 06:48 的相机跳变已知，台阶短段作为主版本。若两块无足够共视，可分别对到底模并把间距、置信度和缺失证据写明。
4. 其余区块按同样约定继续。Pocket 3 与 4P 混用时有独立 camera ID，借共视点连接。现有项目有 `Align-CampusCapture.py`、`Align-CampusContinuation.py`、`Register-CampusClip.ps1` 和 `Train-ExistingModel.ps1` 可参考。

## 交付

把候选成果放到 `Reconstruction/AlignmentReview/<区块>/`，每区一份变换 JSON（PLY 路径、平移向量、四元数 xyzw、缩放、轴/手性、坐标单位、状态），配上控制点表、至少三个分散且非共线的固定点、独立留出点的误差与示意截图。在廊口、转角和台阶，用接近眼高的视角记录接缝，并区分 PLY 间相对误差与底模绝对误差。待核的地方记具体地标和复拍建议。Unity 主场景和已有 PLY 由整合者管理，交付候选变换及证据即可。
