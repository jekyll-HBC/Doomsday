# Doomsday MUST 校园复原流程

以全校公共室外场景为第一阶段。成果按可走路线验收，每条路线记录源模型地标、脚下路面、连接的终点和实拍覆盖。

当前交付和验收范围见[校园步行版](README.md)。

## 并行工作入口

| 工位 | 工作目录 | 交付与合入条件 |
|---|---|---|
| 全校底模 | `Assets/CampusFullBase`、`Reconstruction/CampusWorkflow/Base` | 同一米制坐标的 Prefab，视觉网格和碰撞由独立子对象承载。输出 Unity 导入数据与检查记录。 |
| 实拍对齐 | `Reconstruction/AlignmentReview` | PLY、平移、旋转、统一缩放、原片地标、留出检查与可信范围。总控将确认的局部变换写入 `approved-captures.json`。 |
| 路线与实景验收 | `Reconstruction/CampusWorkflow/Routes` | 来源可追的候选路点、入口位置、问题和补拍点。候选点可单独复跑。 |
| 总控 | `Assets/CampusWorkflow`、`Reconstruction/CampusWorkflow/Verification` | 合成场景，复跑 N 座基准与新路线，读走测报告，按验收范围发布 Windows 预览。 |

在工程根运行以下入口。Unity 导入、合入、验收和构建依次运行，第一阶段控制器继续使用项目原有的 WASD、鼠标和 R。V 切换当前范围内已经合入的实拍视角。

```powershell
pwsh -File Reconstruction/CampusWorkflow/Run-CampusWorkflow.ps1 -Stage Base
pwsh -File Reconstruction/CampusWorkflow/Run-CampusWorkflow.ps1 -Stage AssembleAndVerify
pwsh -File Reconstruction/CampusWorkflow/Run-CampusWorkflow.ps1 -Stage Windows
pwsh -File Reconstruction/CampusWorkflow/Run-CampusWorkflow.ps1 -Stage Smoke
```

更新候选路线后用 `-Stage Verify`。批处理采用 Unity 2022.3.62f3c1，DX12 负责实机验收。原片与重建资料参见[素材库](../MaterialReview/README.md)。

当新路线经过原碰撞导出缺失的路面时，在[源铺装组清单](road-surface-groups.json)登记已识别的 OBJ 组，再用 [Prepare-RoadColliders.py](Prepare-RoadColliders.py) 更新 `Assets/CampusWorkflow/CampusRoadSupport.obj`。用 [Plot-RouteResults.py](Plot-RouteResults.py) 将本轮 Unity 验证结果更新到路线地图。

## 一条路线何时算完成

1. 至少用一个可复核的校园地标确定起点和终点。走道边界、楼脚和路缘在同一比例尺下复核。
2. Unity 中对角点和路面取样，项目的 CharacterController 从起点走到报告所列终点。报告保留足下命中、贴地帧与偏离，发现碰撞阻挡或高差即定位到米制坐标。
3. 实拍可见时核对台阶、坡道与转角。3DGS 层的外观验收依赖原片与同机位对照，底模承担可走面与碰撞。
4. 先确认已通过的线路能在同一个出生点的步行版里复现，再更新区域进度。局部试走、地图候选点、配准候选和已合入走测属于不同证据阶段。

新阶段的优先顺序是 N 座外侧通向 B 座，再到火箭广场、L/TIS、球场与 J/R 路网。屋顶、室内、围挡后的楼脚和看台上下端按地点分别验收。
