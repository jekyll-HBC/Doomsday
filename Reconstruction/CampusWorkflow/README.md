# 澳科大校园复原 · 第一轮交付

双击 [DoomsdayCampus.exe](../../Builds/CampusWorkflow/DoomsdayCampus.exe)，移动预览时保留整个 `Builds/CampusWorkflow` 文件夹。也可以在 Unity 打开 [CampusWalk.unity](../../Assets/CampusWorkflow/CampusWalk.unity) 后点 Play。点击画面后用 WASD 行走、鼠标转头，`R` 回到 N 座出生点，`V` 切换当前位置和朝向对应的实拍层，`Esc` 释放鼠标。默认显示全校底模。

## 已验收的室外路线

全校底模已合入，导入核对了 599 个渲染网格、92 张贴图和 114 个原底模碰撞网格。由于原碰撞导出排除了路面标签，本轮从源 OBJ 的 11 组铺装提取了按原模型比例的碰撞面，保留已有 N 座局部碰撞。部分路线底模的地面缺面使用相同铺装几何作视觉衬底。DX12 Play 模式使用同一个 CharacterController 按表逐步移动。新增路线都从 N 座基准路线的终点接出，室外球场外路从火箭广场继续接出。

| Unity 走测 | 距离 | 落脚样本 |
|---|---:|---:|
| N 座连廊、斑马线至外侧终点 | 76.83 m | 649 / 649 |
| N 座外侧至 B 座校徽墙前外路 | 123.94 m | 1,038 / 1,038 |
| N 座外侧至火箭广场外侧 | 94.04 m | 786 / 786 |
| N 座外侧至 I 座运动场外围 | 176.36 m | 1,474 / 1,474 |
| N 座外侧至 L 座宿舍外路 | 197.14 m | 1,653 / 1,653 |
| N 座外侧至 TIS 外路 | 312.49 m | 2,613 / 2,613 |
| N 座外侧至 J/R 室外通道 | 468.93 m | 3,923 / 3,923 |
| 火箭广场外侧至室外球场外路 | 31.42 m | 263 / 263 |

[走测地图](Verification/campus-route-results.png) · [逐段实测报告](Verification/unity-route-report.json) · [底模导入记录](Base/base-verification.txt)

## 实拍层与复原范围

N 座已有的三个实拍区块通过同场景加载。B 座入口和雨棚侧的新对齐结果合入为 `V` 键预览，已在 DX12 模式从路面机位切换并截图。B 座部分独立立面点与旧底模有 **0.91–1.56 米**差异，视角边缘仍有接缝与拖影；走路使用底模和铺装碰撞。[B 座入口截图](Verification/capture-B-Entrance.png) · [B 座雨棚截图](Verification/capture-B-Canopy.png) · [入口对齐](../AlignmentReview/B-Entrance/transform.json) · [雨棚相对对齐](../AlignmentReview/B-Canopy/transform.json)

本轮验收到这些室外路线的记录终点。场门、B 座台阶两端、R 座坡道、J 座楼梯上平台及室内、屋顶仍应单独检查。远处部分楼体和铺装沿用旧底模外观。火箭广场玻璃入口、R 座后车道和校名墙仍可打开各自的重建小样检查。[重点机位与缺口](../MaterialReview/重点机位与缺口.md) · [已有 3DGS 小样](../MaterialReview/Validation/README.md)

[并行工位分工与复跑入口](WORKFLOW.md) · [路线候选和地标来源](Routes/route-targets.json)
