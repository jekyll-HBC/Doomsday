# Doomsday MUST 公共渲染基准

使用 Unity **2022.3.62f3c1**、Built-in Render Pipeline、Linear，在 Windows DX12 的 RTX 4060 Laptop GPU 实际渲染。场景仅含 N 座道路、B 座有顶柱廊、火箭广场玻璃入口附近的底模节选。交付目录约 31 MiB，已在只装此目录的干净 Unity 副本中重开并导出三组对照，没有目录外的场景资产依赖。主工程中的交付目录为 [Assets/PublicRenderBaseline](../../Assets/PublicRenderBaseline)。实测使用隔离项目。

[Unity 三组对照与对应实拍](comparison.jpg) · [N 座 3DGS 叠加对照](overlap.jpg) · [原尺寸图](Frames/) · [相机及渲染记录](settings.txt) · [独立导入验证](portable-check.txt) · [取样材质槽](surface-audit.tsv) · [贴图导入规则](TextureImport.md)

## 在 Unity 打开

打开 [PublicRenderBaseline.unity](../../Assets/PublicRenderBaseline/PublicRenderBaseline.unity)。Game 窗口默认看 N 座道路。用菜单 **Doomsday MUST → Public Render** 选择其余两台相机，切换 **Show Legacy / Show Baseline**，或用 **Capture A-B** 导出 6 张原始 PNG。保存场景时应使用 **Show Baseline**。对照用同一段底模、相机变换、58° 垂直视角、16:9、0.08–150 米裁剪、1280×720 sRGB 输出、Forward 和固定曝光。HDR、MSAA、后处理及自动曝光关闭。A 复用了原材质槽、乘色、旧 Lambert 着色器、旧灯光参数和当时已有的铺装衬底。两边清屏色相同。B 增加材质与光照改动以及两块局部试验铺装。

| 范围 | 实拍与定位 | 实测结果 |
|---|---|---|
| N 座室外道路 | DJI 0001 约 **07:08.4**，联合配准帧 0001_0018。渲染使用其原有配准姿态。 | 近景铺装的缺口在旧材质和双面材质下都存在。加入试验铺装后，画面底部 24% 的清屏色像素从 **49,706** 降到 **0**。斑马线和路缘的实拍位置仍需复核。 |
| B 座带顶柱廊 | DJI 0001 **02:10.013**。索引中的 B 座雨棚街边视角，Unity 使用柱廊内侧的测试机位。 | 混凝土纹理可辨，柱面、地面与顶板亮度分开。画面底部 30% 的清屏色像素从 **165,720** 降到 **0**。更远处的窄缺边与现有雨棚形制差异仍可见。 |
| 火箭广场玻璃立面 | DJI 0542 **05:14.681**。拍到玻璃入口、实墙与门柱。Unity 为同一门面附近的近似构图。 | 分别赋予玻璃和墙面材质后，窗带能与墙分辨。玻璃使用有深度的反射代理，原模型仍缺实拍中的部分框格、入口细节和前景地标。 |

实拍仅用于核对区域外观、地标和明暗关系。道路的配准帧仍带有旧底模的绝对对齐误差，B 座与玻璃测试位未做像素级重投影和相机标定。原片清单和时间码见[实拍索引](../MaterialReview/README.md)。道路配准记录见 [NSeamWide](../Runs/Dec11NSeamWide/alignment-provisional.json)。

## 上一版问题和交接

| 现象 | 已核对的原因 | 并入或交接 |
|---|---|---|
| B 座柱廊鲜绿、阴影冷 | B 座可见槽位 `___` 的源贴图 `___.jpg` 已偏绿，RGB 均值约 175/225/185。旧着色器再乘 `Kd=(0.682,0.886,0.722)`。旧半球环境的天光、水平光偏蓝。 | 公共层可合入中性光和白色默认乘色。场景里的中性副本由源图按线性亮度去色，演示保留明暗纹理。B 座贴图负责人按实拍重做材质颜色、分区与 UV。 |
| 贴图看似丢失、旧截图有品红 | 核对源 FBX、MTL、92 张原始贴图，工程内副本均与 D 盘导出 SHA-256 一致。全校底模此前记录 92 张绑定。可见测试槽中有意为纯色的槽，例如 `_Color_001_1`。旧 `n-to-rocket-blocked.png` 有整片品红，属于历史着色器异常的画面症状，缺少对应失败日志，当前固定机位未复现。 | 公共层合入导入与验收规则。逐栋补齐空白槽、烘焙偏色、低分辨率图和 UV。N 座短窗与墙共用槽，换光后更难分辨，交底模拆槽后交贴图工位。见[既有底模导入记录](../CampusWorkflow/Base/base-verification.txt)和[历史品红帧](../CampusWorkflow/Verification/n-to-rocket-blocked.png)。 |
| 铺装露底、局部条纹 | 旧 Lambert 已双面。实测近景色块与清屏色完全一致，支持缺覆盖的判断。局部条纹与铺装边缘相邻，涉及重叠面或高度问题，尚未逐面确认。 | 交底模与步行工位重建真实铺装边界、接缝、高差和碰撞，再核对面朝向与重叠。场景里的两块 `Paving samples` 是根据当前渲染缺口推得的临时面，Y = −0.08 m，仅用于视觉验证。原有步行衬底在 A/B 均启用。 |
| 玻璃与实墙没区分 | 旧 `SketchUp Surface` 为不透明 Lambert，并把输出 alpha 写成 1。火箭广场的窗带与相邻实体墙能在材质编号图中分开。 | 有大厅或可见室内的明确玻璃槽用 `Window-Transparent`。无室内可用 `Window-Reflection`。只对核实是窗的槽赋材质，例如取样中的 `Color_006`、`Color_H05`。具体栋的框格、玻璃分区、室内遮挡由底模与贴图工位核对。 |
| 底模与 3DGS 叠加双影 | 同一镜头渲染了底模、直接叠加和仅 3DGS。直接叠加时，左侧墙/檐和前方楼角可见底模串入。关闭底模视觉后，仍有部分重建模糊及拉丝。 | 公共层可合入渲染所有权控制。实际切块边界、相邻 splat 重叠、变换和覆盖由室外步行与实拍层负责人复核。 |

## 可合入资产

- [Materials](../../Assets/PublicRenderBaseline/Materials) 提供 `Matte-Wall`、`Paving`、`Metal-Trim`、`Window-Reflection`、`Window-Transparent`。墙和铺装使用 [MatteSurface.shader](../../Assets/PublicRenderBaseline/MatteSurface.shader)，默认背面剔除。单层构件经核实后可设为 Cull Off。金属使用 Standard，玻璃用 Standard Specular。透明玻璃模板是预乘 alpha、ZWrite Off、Transparent 队列，适用于有背后场景的独立窗面，逐栋检查排序与投影。三组渲染主要覆盖哑光、铺装和反射玻璃。
- [ReferenceDaylight.prefab](../../Assets/PublicRenderBaseline/ReferenceDaylight.prefab) 为白色平行光，强度 0.88，软阴影强度 0.68，Bias 0.045，Normal Bias 0.22。场景 Lighting 采用 Trilight，天光 / 水平 / 地面分别为中性 0.62 / 0.54 / 0.40。反射模式 Custom，指定 [ReferenceOvercast.cubemap](../../Assets/PublicRenderBaseline/ReferenceOvercast.cubemap)，强度 0.75。这张天空盒反射贴图是中性环境样本。合入时由合入者按主场景选择唯一主光并复用 Lighting 参数。对照工具临时启用软阴影，距离 65 m、High，导出后恢复编辑器之前的 Quality 值。
- [CaptureVisualOwner.cs](../../Assets/PublicRenderBaseline/CaptureVisualOwner.cs) 供步行/实拍层负责人挂在已切好的实拍区域。配置覆盖区专属 Renderer，底模未被覆盖的部分继续显示。选择器应在同一次更新里，根据用户选择、可用性和镜头覆盖设置 splat 可见性，并调用 `SetReplacementVisible`。加载失败或出区时传 false，恢复该区域原有渲染状态。Collider 和导航仍由步行场景管理。已有 `CampusWorkflowView` 的遮罩只替换旧材质着色器，换成模板后应先接好显隐逻辑再启用实拍。单个 Renderer 由单一区域接管，跨区网格先拆分。实拍不进入材质评审通道。
- `TestAssets`、旧着色器和对照组件服务于测试场景。两块临时铺装没有碰撞体，B 座中性图也只是参考样本。主场景资产、全局设置和其他工位输出由合入者管理。

操作参考为 Unity CLI 技能的 `editors-install.md`、`build-run-test.md`。交付图使用 [Camera.Render](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Camera.Render.html) 直接导出。

