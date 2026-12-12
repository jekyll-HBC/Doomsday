# 12 月 11 日校园实拍重建与覆盖记录

CG 全批原片的分类抽帧、逐帧时间码、重点机位与新增小样见[澳科大实拍素材库](MaterialReview/README.md)。

全校底模合入后，N 座、B 座、火箭广场、运动场、宿舍、TIS 与 J/R 室外路线的 Unity 走测见[校园复原首轮交付](CampusWorkflow/README.md)。

## 打开校园预览

双击 [DoomsdayCampusPreview.exe](../Builds/Dec11CampusPreview/DoomsdayCampusPreview.exe)。程序使用同目录的 Data 文件夹和 Unity 运行库，移动时保留整个 Dec11CampusPreview 文件夹。也可以在 Unity 打开 [CampusReview.unity](../Assets/CampusDec11/CampusReview.unity) 后点 Play。

左栏切换 8 个区块，每块有 4 个实拍机位。画面内拖动可转头，左右方向键切换机位，Tab 在 3DGS 和同机位去畸变原片之间切换。选中 N 座连廊后，右上角可进入步行，F1 回总览。已验证 8 块均能在 Windows DX12 中渲染，32 张机位原片均可载入。见[八区块实机画面](Runs/Dec11CampusReview/eight-areas.jpg)和[预览验证记录](Runs/Dec11CampusReview/viewer-check.txt)。

## 步行验收范围

[N 座连廊 Unity 小样](../Assets/CampusDec11/NCorridorWalk.unity)已在 DX12 Play 模式从蓝墙通道走到朝 N 座的廊道开口前。路线长 30.95 米，眼高 1.63 米，10 个检查点全部通过，211 个地面采样全部命中。右侧花箱边缘和 N 座底模墙体均通过角色阻挡测试。见[操作与校验记录](Runs/Dec11NCorridor/verification.md)、[第一人称截图](Runs/Dec11NCorridor/unity-walk-comparison.jpg)及[实际日志](Runs/Dec11NCorridor/unity-walk-check.txt)。

## 训练选用版本

| 区块和实拍时间 | COLMAP 注册、点数、均值误差 | Brush 1800 步留出 PSNR / SSIM | 证据 |
|---|---|---|---|
| N 座连廊 · 0001 06:18–07:02 | 66/66，15,880 点，0.456 px | 21.16 dB / 0.647 | [Unity PLY](../Assets/StreamingAssets/CampusDec11/NCorridor.ply) · [相机与日志](Runs/Dec11NCorridor/) |
| B 座入口 · 0001 00:42–01:20 | 57/57，14,787 点，0.727 px | 20.98 dB / 0.655 | [PLY](Runs/Dec11BEntrance/Export/scene.ply) · [留出对照](Runs/Dec11BEntrance/heldout-comparison.jpg) |
| N 座外侧 · 0002 00:22–01:10 | 72/72，19,070 点，0.592 px | 21.31 dB / 0.618 | [PLY](Runs/Dec11NExterior/Brush1800/Export/scene.ply) · [留出对照](Runs/Dec11NExterior/Brush1800/heldout-comparison.jpg) |
| J/R 通道 · 0540 04:50–05:32 | 63/63，12,290 点，0.629 px | 23.79 dB / 0.718 | [PLY](Runs/Dec11JRPassage/Brush1800/Export/scene.ply) · [留出对照](Runs/Dec11JRPassage/Brush1800/heldout-comparison.jpg) |
| R 座黄边台阶前段 · 0541 06:28–06:47 | 29/29，5,959 点，0.760 px | 20.37 dB / 0.788 | [短段 PLY](Runs/Dec11RStepsApproach/Brush1800/Export/scene.ply) · [留出对照](Runs/Dec11RStepsApproach/Brush1800/heldout-comparison.jpg) |
| 火箭广场 · 0006 00:01–00:49 ＋ 0542 04:43–05:28 | 60/60，12,192 点，0.752 px，两机共视 3,730 点 | 20.66 dB / 0.713，两台各留三张 | [PLY](Runs/Dec11RocketPlaza/Export/scene.ply) · [留出对照](Runs/Dec11RocketPlaza/heldout-comparison.jpg) |
| TIS 外侧 · 0003 01:21–02:07 | 69/69，16,596 点，0.695 px | 19.59 dB / 0.650 | [PLY](Runs/Dec11TISExterior/Brush1800/Export/scene.ply) · [留出对照](Runs/Dec11TISExterior/Brush1800/heldout-comparison.jpg) |
| 球场围栏外道 · 0004 01:08–01:52 | 66/66，13,184 点，0.632 px | 20.44 dB / 0.719 | [PLY](Runs/Dec11CourtPath/Brush1800/Export/scene.ply) · [留出对照](Runs/Dec11CourtPath/Brush1800/heldout-comparison.jpg) |

J/R 通道可辨 R 座玻璃门、J 座外楼梯和天桥，白栏杆和近绿植仍有拉丝。B 座入口的立柱和校徽墙可辨，转角远处和树冠出现拉丝。火箭广场可辨主楼和基座，火箭顶和车棚边较软。TIS 侧面和校徽可辨，近处停放车辆与地面仍有拖影。球场外道可看围栏走向，细栏网与灯杆仍有拖影。七个区块已可在 Unity 按实拍机位检查。它们的底模对齐和走测按区块推进，N 座外侧已有初步坐标变换。

## 接缝和轨迹问题

- N 连廊第一次联合配准使用 0001 样本后 40 帧及 0002 00:00–00:36 的 54 帧。两段各自完整入模，跨片共同三维点为零。第二轮把 0001 延长到 06:51–07:33，并选用 0002 00:34–01:10 朝同一立面和楼脚转角的视角。78/78 帧进入同一个稀疏模型，26,469 点，0.862 px，跨片共享 846 点。延伸样本用铺装、短窗和立面转角建立视觉接缝。见[两条轨迹与共视点](Runs/Dec11NSeamWide/shared-tracks.png)、[第一轮](Runs/Dec11NSeam/)和[第二轮](Runs/Dec11NSeamWide/)。
- 用原片时间对齐 0001 的 11 个机位，将联合模型接回连廊 Unity 坐标。3 个留出机位最大相对位置差 0.133 米、方向差 0.384°。再用 0002 的相同帧把 N 座外侧独立模型接回联合模型，8 个留出机位最大相对位置差 0.046 米、方向差 0.350°。两组数字衡量相对接续，绝对误差仍继承连廊底模对齐。见[坐标迁移脚本](Align-CampusContinuation.py)、[接缝坐标](Runs/Dec11NSeamWide/alignment-provisional.json)和[外侧坐标](Runs/Dec11NExterior/alignment-provisional.json)。
- 联合训练试跑 1800 步得到 18.60 dB / 0.522，近墙和转角仍模糊。接缝采用稀疏 model 0 作为定位中介，Unity 后续继续使用分别训练的 PLY。联合试跑保留为[诊断 PLY](Runs/Dec11NSeamWide/Brush1800/Export/scene.ply)和[留出对照](Runs/Dec11NSeamWide/Brush1800/heldout-comparison.jpg)。下一次 Unity 走测应从已验证终点延伸到横过 N 座廊口的路缘和斑马线，并复核转头和脚下高差。
- R 座黄边台阶长试跑使用 0541 06:28–07:12，66/66 张注册，14,436 点，0.840 px。1800 步的 [PLY](Runs/Dec11RSteps/Brush1800/Export/scene.ply)用于诊断。06:48 附近单步相机间距约为该段中值 13 倍。重新拆取 06:28–06:47 后，最大相邻间距为中值的 1.17 倍，选用前段 PLY。后续坡道、墙脚和路缘需要继续拆块和走测。见[六个原始样本轨迹](Runs/Dec11NCorridor/registered-trajectories.png)、[长段画面](Runs/Dec11RSteps/Brush1800/heldout-comparison.jpg)和[重跑数据](Runs/Dec11RStepsApproach/Brush1800/trajectory-stats.json)。

N 座连廊沿用交接时的 PLY，Unity 中的副本与原导出 SHA-256 一致。B 座使用 wide-building/sparse/0，火箭广场使用 rocket-dual-camera/sparse/0。两台相机各自保留 camera ID，广场内参初值为 SIMPLE_RADIAL 675,600,337.5,0。后续单机试跑以每秒 1.5 帧抽取、1600×900，初值为 SIMPLE_RADIAL 900,800,450,0，测试固定焦距与畸变。各运行留存选帧时间码、模型统计、相机姿态与训练日志，TrainingData 是 Brush 输入。验证帧用于 COLMAP 注册，从 Brush 训练中留出。分块之间的画面与划分不同。

入口脚本为 [Register-CampusClip.ps1](Register-CampusClip.ps1)、[Train-ExistingModel.ps1](Train-ExistingModel.ps1)和[旧帧时间码反查](Map-CampusFrameTimes.py)。原片留在 D:/CG，派生数据保存在项目 Reconstruction/Runs，Unity 仅引入 N 座局部。现有街景和原模型对照场景保留。11 条原片的精确文件名、时长、设备和抽样解码记录见[批次抽查清单](<C:/Users/hemik/.codex/visualizations/2026/12/10/01a2601f-a453-7163-bf40-cd202c47da29/dec11-batch-audit/inventory.json>)。

## 11 条原片覆盖

**可做**表示连续素材候选。**需调整**表示需要重新切段、筛帧或验证共视。**参考**用于查地标。**待补拍**针对已发现的视角缺口。表中时间用于定位画面。

| 原片 | 起终点、覆盖和当前状态 | 共视参照与待核边界 |
|---|---|---|
| 0001 · Pocket 4P · 7:42 | 00:00–00:32 岗亭至斑马线可做；00:32–02:38 B 座校徽墙至入口与风雨廊，已有入口 PLY；02:38–04:06 白围挡转角需调整；04:06–06:18 从快递柜经楼间空地到蓝墙可做；06:18–07:02 蓝墙内通道朝 N 座，已走测；07:02 后为近墙和侧步道。 | B 座门洞、立柱用于接续。N 座短横窗与 0002 共视候选。B 台阶侧面、N 廊口路缘和侧步道待核。 |
| 0002 · Pocket 4P · 4:56 | 00:00–01:40 经风雨廊、斑马线和 N 外墙到蓝玻璃楼，00:22–01:10 已训练；01:45–02:35 玻璃雨棚店面及台阶可做；02:40–03:20 楼外转角；03:23–04:56 从店铺侧路和围挡到楼间连廊口。 | 正面窗、墙角与路缘用于核接缝，Morpheus 只作参考。店面台阶下缘和两个连廊口的对应关系待核。 |
| 0539 · Pocket 3 · 0:02 | 树、施工隔栏和长楼外路，镜头基本原地，参考。 | 和 0540 起段核位置。路口转弯及长楼沿线由 0540 提供。 |
| 0003 · Pocket 4P · 2:45 | 00:00–01:10 宿舍街道和 L 座牌；01:10–02:45 TIS 外侧、停车位、球场围栏。01:21–02:07 TIS 外侧已训练并进入预览，宿舍另行分段。 | L 牌、固定门框和围栏端点。车后楼脚、窄支路、球场围栏端头待核。 |
| 0540 · Pocket 3 · 6:30 | 00:00–02:10 医院/TIS 指示牌沿长楼外道；02:28–03:30 从体育馆外侧到 R 角；03:40–06:30 J/R 步道、R 座门面、天桥、台阶和校名。04:50–05:32 进入重建。 | R 角、玻璃门柱、J 外楼梯与 0541 查共视。04:30 附近贴墙仰拍需调整。医院室内、楼梯上端及天桥端点待核。 |
| 0004 · Pocket 4P · 3:17 | 00:00–01:05 绿网楼与车棚；01:05–01:57 沿球场围栏外走，其中 01:08–01:52 已训练并进入预览；02:00 后进入篮球场，积水和运动人员需筛。 | 门框和围栏角与 0542 核对。场门门槛、看台上下端待核。 |
| 0541 · Pocket 3 · 7:59 | 00:00–02:25 R 穿孔墙、玻璃角；02:25–03:20 后车道和门口；03:28–05:50 另一外角和停车区；05:54 后经 R 铺装、黄边台阶与坡道朝 J。 | R 门洞、楼脚与 0540 对看。玻璃、重复孔洞和人车遮挡需调整。坡道与台阶碰撞待测。 |
| 0005 · Pocket 4P · 1:05 | 食店前柱廊经车位至路口可做。 | 柱脚、固定店门和路缘，楼号待核。车后地面和路口侧枝待核。 |
| 0006 · Pocket 4P · 1:37 | 00:00–00:40 火箭、绿网楼和斑马线；00:40–01:37 广场玻璃立面和入口。00:01–00:49 已双机训练，入口余段可做。 | 火箭底座、铺装接缝、门柱与 0542 共视。入口高差和火箭背后绕行待测。 |
| 0007 · Pocket 4P · 1:40 | 00:00–00:45 校名墙、入口台阶和带顶步道；00:45 后蓝玻璃楼正面和车棚。两段分别可做。 | 校名墙角、柱脚、台阶边。台阶侧立面、扶手端、车棚背面待核。 |
| 0542 · Pocket 3 · 5:30 | 00:00–02:05 医院方向牌、岗亭到停车通道；02:08–03:00 岔路到栏杆；03:00–04:38 球场外侧；04:43 后火箭和玻璃入口，已参加双机训练。 | 球场门框与 0004 候选共视，火箭底座与 0006 已共视。停车道坡脚、场门台阶和广场入口外侧待测。 |

## 定点补拍与走测清单

| 现有时间码 | 固定点、方向和镜头目的 |
|---|---|
| 0001 06:38–07:05 ／ 0002 00:00–00:24 | 从蓝墙通道末段沿廊柱外侧斜走，经最后一个花箱转向 N 座墙角，再朝斑马线回看。连续带到至少两根柱脚、地面接缝和路缘拐点，补连廊末端与外侧路线的横向视角。 |
| 0001 00:42–01:20 | 从 B 座外路缘横移经校徽墙，在台阶底沿侧面进雨廊。门洞、第一阶和柱脚同框，走过台阶两端以覆盖侧面。 |
| 0540 04:50–05:32 ／ 0541 06:28–07:12 | 从 R 正面路缘到黄边台阶底，将坡道入口、平台和扶手收口同框。再从平台转向 J 对侧和天桥脚，检查楼梯立面和上端落脚。 |
| 0004 01:05–02:20 ／ 0542 03:00–04:38 | 贴球场外缘走到固定门柱，从场门侧面横移到看台底，再沿可进入的步梯走向上端。拍门槛和围栏两侧，让上下端与阶梯边连续共视。 |
| 0003 00:48–02:30 | 从 L 座牌下沿外道走到 TIS 停车侧门洞，待车位空出后斜走到围栏角。画面包含车后楼脚、门口高差与窄路拐点。 |
| 0006 00:38–01:17 ／ 0542 04:43–05:28 | 从火箭底座侧后沿斑马线和固定铺装到玻璃楼门前，再从坡脚回看火箭底座。保留火箭和门柱同框并补门台阶两侧。 |
| 0002 04:12–04:56 ／ 0007 00:22–01:12 | 从围挡端点或校名墙转入各自小道，沿地缝走至首个门洞或车棚柱脚后回拍，记录支路宽度、入口高差和转角。 |

屋顶、室内、部分楼背面与窄支路目前无足够覆盖。指示牌和远景用于地标定位，楼座可结合同批门牌画面与[校方地图](https://www.must.edu.mo/images/RO/MUST_Campus_Map_v251120.jpg)核对。


## N 座连续步行验收

新增 [NConnectedWalk.unity](../Assets/CampusDec11/NConnectedWalk.unity)。在 Unity 2022.3.62f3c1 打开后点 Play，点击 Game 画面；WASD 移动、鼠标转头、V 切换带贴图底模、R 返回起点。出生在蓝墙通道内，经连廊和廊口走过斑马线，再到 N 座外侧路缘一带。现场新采集数据仍按区块继续接入。

DX12 Play 模式用同一个 CharacterController 连续自动走测了 76.83 米。17/17 个检查点通过，705/705 次地面采样命中，705/705 个移动帧处于着地状态，穿越斑马线有 72 个着地帧，连廊花箱侧向阻挡通过。见[走测视频](Runs/Dec11NConnectedWalk/NConnectedWalk.mp4)与[走测日志](Runs/Dec11NConnectedWalk/unity-walk-check.txt)。大约在视频 0:17–0:20 经过斑马线，后半段边往外走边回望 N 座。

场景复用 NCorridor、NExterior 与已对齐的 NSeamWide 3DGS。斑马线绘制参考原片 0001 的对齐帧 0001_0019，投影到局部地平面后近似补画，并为路面缺口加了局部碰撞。现有近处拖影仍然可见，外侧转向到缺少实拍覆盖的方向时会显示带材质底模。底模、实拍的路缘与标线位置仍有待实地核对。原 30.95 米单区样板和 8 区块预览程序可继续单独使用。生成与复验入口为 [Dec11NConnectedWalk.BuildAndVerify](../Assets/Editor/Dec11NConnectedWalk.cs)。

后续并行任务见[素材审核提示词](Prompt-Campus-Material-Review.md)和 [3DGS 对齐提示词](Prompt-Campus-3DGS-Alignment.md)。

