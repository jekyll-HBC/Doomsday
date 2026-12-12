# 逐栋贴图导入规则

适用 Unity 2022.3.62f3c1、Built-in Render Pipeline、Linear 和 Windows Standalone。源文件保留原尺寸。以下分辨率是 Max Size 上限，实际按镜头中的覆盖和原图细节确定。录制参考图与 3DGS 单独保管。

| 用途 | Texture Type 和颜色空间 | Max Size | Windows Standalone |
|---|---|---:|---|
| 墙、铺装、屋顶、窗框的 Albedo | Default，sRGB 开 | 通用 1024–2048 | BC7 高质量。大批量无 Alpha 的普通材质可用 BC1，先检查墙缝、斜角铺装和色阶。 |
| 近景门牌、细字和专用立面图集 | Default，sRGB 开 | 门牌独立通常 512–1024，立面图集 2048，近景确有细节再到 4096 | BC7，细字或渐变压缩失真时验收用 RGB24/RGBA32。 |
| 法线 Normal | Normal map，由 Unity 线性解码 | 1024–2048，跟随对应细节 | BC5。按源图约定核查绿色通道，台阶和墙缝的凹凸方向要一致。 |
| AO、粗糙度、金属度、Opacity 等数据 | Default，sRGB 关 | 512–2048 | 单通道可用 BC4，多通道打包用 BC7。公共哑光材质读取 AO 的 G，Standard 金属工作流 Metallic 读 R，Smoothness 读 A。粗糙度先转换为 Smoothness = 1 − Roughness。 |
| 带透明边缘的色图 | Default，RGB 按 sRGB，保留源 Alpha | 512–2048 | 带透明边缘的颜色贴图可用 BC7，出现色边后用 RGBA32 复核。仅在 RGB 边缘需要扩色时勾选 Alpha Is Transparency。 |

- 3D 表面保留 Mip Maps，Filter Mode 用 Trilinear。路面和低角度大墙 Aniso Level 8，普通表面 4。可平铺图用 Repeat，图集或标牌用 Clamp 并留足边距。NPOT 用 None，保留原图比例。重视压缩的素材尽量在源文件中做好 4×4 对齐。旧图若尺寸非整块，测试项目保留尺寸并使用 RGBA32，逐栋可根据图集重排与内存预算调整。
- 禁用 Crunch 作为材质验收默认值，保留 Unity 的高质量平台压缩。关闭 Read/Write，只有确实需要 CPU 访问的纹理单独启用。检查最大尺寸、mip 下采样后标识、接缝和远处地面是否还能读清。示例 `_Color_006_2.jpg` 保留了 717×529 原尺寸。
- 导入前将有色素材转到 sRGB，并把真实底色、阴影和反射尽量拆开。已有 Albedo 的模板先用白色乘色，确认原 `Kd` 是必要的色彩设计时再保留。贴图旁记录楼栋、材质槽、来源、色彩空间和 UV 用法。
- 对建筑设明确墙、玻璃、框架和地面槽。透光片仅赋给分离出的真实玻璃面。检查不透明代理玻璃是否有可读的反射与窗墙对比，再核对门窗框、图案比例及实拍中的玻璃显色。

[Unity 色彩工作流](https://docs.unity3d.com/2022.3/Documentation/Manual/LinearRendering-LinearOrGammaWorkflow.html) · [Texture Import Settings](https://docs.unity3d.com/2022.3/Documentation/Manual/class-TextureImporter.html) · [Windows 压缩格式](https://docs.unity3d.com/2022.3/Documentation/Manual/class-TextureImporterOverride.html) · [Standard 渲染模式](https://docs.unity3d.com/2022.3/Documentation/Manual/StandardShaderMaterialParameterRenderingMode.html)
