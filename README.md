# Doomsday MUST

澳门科技大学《计算机图形学》期末项目：把澳科大校园做成第一人称可探索的末日场景。

- **真实层**：DJI 实拍 → COLMAP + Brush → 3D Gaussian Splatting，"切"之前的那 30 秒。
- **末日层**：SketchUp 全校模型 → 实时风格化渲染，"切"之后可以走 4 公里的世界。

---

## 快速上手

| 项 | 值 |
|---|---|
| Unity | **2022.3.62f3c1**，Built-in 渲染管线 |
| 主线场景 | `Assets/OutdoorCampus/OutdoorCampus.unity` |
| 可执行预览 | `Builds/OutdoorCampus/DoomsdayMUST-Outdoor.exe`（**不进仓库**，本地构建） |
| 操作 | 点画面锁定光标，WASD 移动，鼠标转向，R 回出生点，Esc 释放 |
| 出生点 | N 座连廊（Unity 坐标 `-82.77, 0.05, 19.74`） |

首次 clone 需要 **git-lfs**（`git lfs install`），否则 FBX、PLY 和贴图都只是指针文件。

```powershell
git lfs install
git clone https://github.com/jekyll-HBC/Doomsday.git
cd Doomsday
git lfs pull
```

仓库约 **570 MB**，其中约 560 MB 走 LFS。GitHub 免费 LFS 额度是 1 GB 存储 + 1 GB/月下行流量，**一次完整 clone 约消耗 570 MB 流量**，所以一个月内最多两个新人从头拉。组员已有本地工程副本的，直接 `git pull` 代码和文档即可，不要重复 `git lfs pull`。

---

## 目录地图

```
Doomsday/
├── Assets/
│   ├── OutdoorCampus/        ★ 主线：全校室外步行场景 + 碰撞分块
│   ├── CampusFullBase/       全校底模（599 渲染节点 / 92 贴图 / 源 FBX）
│   ├── StreamingAssets/      3DGS 的 .ply（8 个实拍区块）
│   ├── CampusDec11/          实拍查看器与 N 座 3DGS 步行小样
│   ├── PublicRenderBaseline/ 三机位 A/B 材质对照（工具，不是内容）
│   ├── CampusWorkflow/       第一轮全校走测（已被 OutdoorCampus 取代）
│   ├── CampusRoute01/        12-08 的早期样例
│   ├── CampusPreview/        12-08 的 8 区块预览（本地保留，不进仓库）
│   └── Editor/               各场景的构建与复验脚本
├── docs/                     ← 从这里开始看
├── Reconstruction/           重建流水线、证据、日志（大目录不进仓库）
└── Builds/                   构建产物（不进仓库）
```

每个场景处于什么状态、该不该动，见 **[docs/00-索引.md](docs/00-索引.md)**。

---

## 三条硬规则

1. **主线只有一个。** `OutdoorCampus.unity` 是唯一往里加东西的场景。其余场景是历史、工具或对照，除非明确需要，不要改。
2. **一个工位只拥有一个文件夹。** 谁做的视觉改动落在谁自己的目录里，合成时才合并。跨目录改动先问。
3. **同一时刻只有一个 AI / 一个人打开 Unity。** Unity 场景和 `.meta` 同时被两个进程改必然冲突。其他人先在工程外产出资产，排队入场景。

---

## 相关文档

- [场景与目录索引](docs/00-索引.md)
- [项目现状](docs/01-现状.md)
- [画风规范](docs/02-画风.md)
- [演示脚本](docs/03-演示.md)
- [工位任务书](docs/tasks/)

---

## 数据来源

- 实拍原片：`D:/CG/`（11 条 DJI MP4，约 43 分钟，31.6 GB）。**不进仓库。**
- SketchUp 源模型：`D:/DoomsdayMUST/CampusExport-2026-12-10/CampusModel/`。导出件已进 `Assets/CampusFullBase/Source/`。
- 校方校园图：<https://www.must.edu.mo/images/RO/MUST_Campus_Map_v251120.jpg>
