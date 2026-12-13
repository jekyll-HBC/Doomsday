// Run in an isolated, cached project copy. Never save the open scene.
// Unity.exe -batchmode -force-d3d11 -projectPath <copy> -executeMethod TextureScaleReview.Start -daylightStage 3
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class TextureScaleReview
{
    const string Pending = "Doomsday.B.TextureScaleReview";
    const string Output = "Reconstruction/Shots/B-Materials/01-Scale";
    const double Goal = 128;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly HashSet<string> Seeds = new HashSet<string>(StringComparer.Ordinal)
    {
        "_Color_006_2", "___2", "____", "___", "_Color_005_7", "_Color_G10_1",
        "_Color_004_27", "_Color_004_21"
    };

    // Original-material Daylight/03-Sky camera world poses, including ground offsets.
    internal static readonly (string name, Vector3 position, Quaternion rotation)[] Views =
    {
        ("01-campus-center",new Vector3(-24,1.67f,-.5f),new Quaternion(.032619f,-.355307f,.012408f,.934098f)),
        ("02-b-lower",new Vector3(-44,1.67f,81.5f),new Quaternion(.025955f,-.668093f,.02333f,.743259f)),
        ("03-g-back-connection",new Vector3(186.5f,1.67f,-139.5f),new Quaternion(-.006773f,.980391f,-.034236f,-.193946f)),
        ("04-i-fork",new Vector3(-106,1.82f,-187.5f),new Quaternion(-.001845f,.997993f,-.034851f,-.052842f)),
        ("05-jr-link",new Vector3(82.036f,1.6195f,-341.9775f),new Quaternion(.002838f,.996082f,-.034784f,.081261f)),
        ("06-tis-road",new Vector3(-82,1.67f,-245),new Quaternion(.034873f,-.03895f,.00136f,.998632f))
    };

    public static void Start()
    {
        if (!Application.isBatchMode || EditorApplication.isPlaying)
            throw new InvalidOperationException("Use a separate batch session.");
        if (Directory.Exists(Output)) throw new IOException("Output already exists. Use a clean copy.");
        EditorSceneManager.OpenScene("Assets/OutdoorCampus/OutdoorCampus.unity");
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.EraseBool(Pending);
            EditorApplication.delayCall += () =>
            {
                try { Run(); EditorApplication.Exit(0); }
                catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
            };
        };
    }

    struct Sample
    {
        public double density, area;
    }

    // For an axis-aligned (possibly mirrored) source, the world bounds give the
    // physical metres along each local mesh axis. A rotated AABB overestimates
    // length, so use the exact transform in that case.
    static Vector3 Metres(MeshRenderer r, Mesh mesh)
    {
        var m = r.localToWorldMatrix;
        var local = mesh.bounds.size;
        var world = r.bounds.size;
        if (Mathf.Abs(m.m01)+Mathf.Abs(m.m02)+Mathf.Abs(m.m10)+Mathf.Abs(m.m12)+
            Mathf.Abs(m.m20)+Mathf.Abs(m.m21) > .00001f) return Vector3.zero;
        return new Vector3(local.x>0 ? world.x/local.x : 1,
                           local.y>0 ? world.y/local.y : 1,
                           local.z>0 ? world.z/local.z : 1);
    }

    static (double median, double excluded, double low, double high) Measure(
        MeshRenderer r, Mesh mesh, Vector2 st, int width, int height)
    {
        var list = new List<Sample>();
        double total = 0, valid = 0;
        var scale = Metres(r,mesh);
        var matrix = r.localToWorldMatrix;
        using (var snap = MeshUtility.AcquireReadOnlyMeshData(mesh))
        using (var pos = new NativeArray<Vector3>(mesh.vertexCount, Allocator.TempJob))
        using (var uv = new NativeArray<Vector2>(mesh.vertexCount, Allocator.TempJob))
        {
            var data = snap[0];
            if (data.subMeshCount != 1 || !data.HasVertexAttribute(VertexAttribute.TexCoord0))
                throw new InvalidDataException(r.name + " needs a single UV0 submesh");
            data.GetVertices(pos);
            data.GetUVs(0,uv);
            using (var indices = new NativeArray<int>(data.GetSubMesh(0).indexCount,Allocator.TempJob))
            {
                data.GetIndices(indices,0);
                for (int k=0;k<indices.Length;k+=3)
                {
                    int a=indices[k], b=indices[k+1], c=indices[k+2];
                    Vector3 e=pos[b]-pos[a], f=pos[c]-pos[a];
                    if (scale == Vector3.zero) { e=matrix.MultiplyVector(e); f=matrix.MultiplyVector(f); }
                    else { e=Vector3.Scale(scale,e); f=Vector3.Scale(scale,f); }
                    double area2=Vector3.Cross(e,f).magnitude;
                    if (area2<=1e-10) continue;
                    total+=area2;
                    Vector2 u=uv[b]-uv[a], v=uv[c]-uv[a];
                    double pixels2=Math.Abs(((double)u.x*v.y-(double)u.y*v.x)*st.x*st.y*width*height);
                    if (pixels2<=1e-12 || double.IsNaN(pixels2) || double.IsInfinity(pixels2)) continue;
                    list.Add(new Sample{density=Math.Sqrt(pixels2/area2),area=area2});
                    valid+=area2;
                }
            }
        }
        if (valid<=0) throw new InvalidDataException("No measurable UV area on "+r.name);
        list.Sort((a,b)=>a.density.CompareTo(b.density));
        double Quantile(double fraction)
        {
            double area=0;
            foreach (var s in list) {area+=s.area; if (area>=valid*fraction) return s.density;}
            return list[list.Count-1].density;
        }
        return (Quantile(.5),1-valid/total,Quantile(.1),Quantile(.9));
    }

    internal static void Apply(StringBuilder report, List<(MeshRenderer r, Material original, Material copy)> edits)
    {
        var root=GameObject.Find("SketchUp visuals");
        if (!root) throw new InvalidDataException("No visual root");
        var all=root.GetComponentsInChildren<MeshRenderer>(true);
        if (all.Length!=599) throw new InvalidDataException("Renderer count "+all.Length);
        var counts=new Dictionary<string,int>();
        report.AppendLine("\n渲染器\t槽名\t原图宽高\t世界包围盒 XYZ(m)\t原密度 P50\t原平铺 XY\t新平铺 XY\t修后 P10/P50/P90 (px/m)\t排除的无效 UV 面积占比");
        foreach (var r in all.OrderBy(r=>r.name,StringComparer.Ordinal))
        {
            var src=r.sharedMaterial;
            if (!src || !Seeds.Contains(src.name)) continue;
            if (r.sharedMaterials.Length!=1 || !src.mainTexture || src.mainTexture.name!=src.name)
                throw new InvalidDataException("Binding mismatch "+r.name);
            var tex=src.mainTexture;
            if (tex.wrapModeU!=TextureWrapMode.Repeat || tex.wrapModeV!=TextureWrapMode.Repeat)
                throw new InvalidDataException("Non-repeating "+tex.name);
            var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
            importer.GetSourceTextureWidthAndHeight(out int width,out int height);
            var before=src.mainTextureScale;
            var d=Measure(r,r.GetComponent<MeshFilter>().sharedMesh,before,width,height);
            float ratio=(float)(Goal/d.median);
            if (!(ratio>0) || float.IsInfinity(ratio)) throw new InvalidDataException(r.name);
            // One isotropic multiplier preserves orientation, aspect and offset.
            var copy=new Material(src){hideFlags=HideFlags.HideAndDontSave};
            edits.Add((r,src,copy));
            copy.SetTextureScale("_MainTex",before*ratio);
            r.sharedMaterial=copy;
            Vector2 after=copy.GetTextureScale("_MainTex");
            var actual=Math.Sqrt(Math.Abs((double)after.x*after.y/(before.x*before.y)));
            if (Math.Abs(d.median*actual-Goal)>.01 || copy.mainTextureOffset!=src.mainTextureOffset)
                throw new InvalidDataException("Scale verification "+r.name);
            counts.TryGetValue(src.name,out int count);
            counts[src.name]=count+1;
            report.AppendLine(string.Format(Inv,"{0}\t{1}\t{2}x{3}\t{4}\t{5:G8}\t{6}\t{7}\t{8:F3}/{9:F3}/{10:F3}\t{11:P3}",
                r.name,src.name,width,height,r.bounds.size.ToString("F4"),d.median,before.ToString("G9"),
                after.ToString("G9"),d.low*actual,d.median*actual,d.high*actual,d.excluded));
        }
        report.AppendLine("\n平铺槽与渲染器数");
        foreach (var s in Seeds.OrderBy(x=>x,StringComparer.Ordinal)) report.AppendLine(s+"  "+counts[s]);
        if (edits.Count!=101) throw new InvalidDataException("Unexpected seed count "+edits.Count);
        report.AppendLine("合计 "+edits.Count+" 个渲染器。");
    }

    static void Run()
    {
        CultureInfo.CurrentCulture=Inv;
        var camera=Camera.main;
        var sun=GameObject.Find("Sun").GetComponent<Light>();
        if (!camera || !RenderSettings.skybox || RenderSettings.ambientMode!=AmbientMode.Trilight ||
            sun.shadows!=LightShadows.Soft || QualitySettings.activeColorSpace!=ColorSpace.Linear ||
            camera.GetComponent("CampusSSAO")!=null)
            throw new InvalidOperationException("Expected Daylight 3, Linear and no SSAO");
        var apron=GameObject.Find("N photographed apron between corridor and curb");
        if (!apron.GetComponent<MeshFilter>().sharedMesh.name.EndsWith(" + D route"))
            throw new InvalidOperationException("Missing D route surface");
        var report=new StringBuilder();
        report.AppendLine("B 工位 · 01 贴图尺度预览 | OutdoorCampus | Unity "+Application.unityVersion+" | "+SystemInfo.graphicsDeviceType);
        report.AppendLine("Unity.exe -batchmode -force-d3d11 -projectPath <隔离副本> -executeMethod TextureScaleReview.Start -daylightStage 3");
        report.AppendLine("原图尺寸按源文件读取。只在 Play Mode 的独立材质副本调整 _MainTex_ST.xy，偏移、颜色、贴图、UV 与网格保持不变。");
        report.AppendLine("目标 128 px/m。以渲染器世界包围盒与本地网格包围盒换算物理长度，旋转体使用完整变换。");
        report.AppendLine("密度 = √(三角形 UV 面积 × 宽 × 高 × 原平铺面积倍率 / 世界三角形面积)。按有效世界面积加权，统一缩放 XY 至中位数 128。");
        report.AppendLine("单个 ST 无法消除同一网格内部密度差和退化 UV。无效或非有限 UV 面积排除在密度统计外，未修改。");
        report.AppendLine("保留图案槽：Color_003 铺砖板缝，_Color_001_14 饰面分格，zWCtree_dk 和 zWCtree_md 树冠透明轮廓。");
        report.AppendLine("保留纯色槽：Color_A07、_Color_001_1、_Color_000_7、M_0133_Gray、Color_G19、FrontColor、_Fencing_Diamond_Mesh_4、_Color_A02_1。");
        report.AppendLine("Daylight 3，使用原 D 路线铺地。1280×720，58°，裁剪 0.08–150 m，相对眼高 1.63 m，Linear/sRGB，固定曝光，无 HDR/MSAA/SSAO。");
        report.AppendLine($"太阳 {sun.transform.eulerAngles:F2} {sun.color} 强度 {sun.intensity}，阴影 {sun.shadows} {sun.shadowStrength} Bias {sun.shadowBias} NormalBias {sun.shadowNormalBias}，距离 {QualitySettings.shadowDistance} m，{QualitySettings.shadowResolution}，级联 {QualitySettings.shadowCascades}。");
        report.AppendLine($"环境 {RenderSettings.ambientMode} {RenderSettings.ambientSkyColor} / {RenderSettings.ambientEquatorColor} / {RenderSettings.ambientGroundColor}，天空 {RenderSettings.skybox.shader.name}。");
        var edits=new List<(MeshRenderer r, Material original, Material copy)>();
        var previous=RenderTexture.active;
        var oldTarget=camera.targetTexture;
        var position=camera.transform.position;
        var rotation=camera.transform.rotation;
        var oldFov=camera.fieldOfView;
        var oldNear=camera.nearClipPlane;
        var oldFar=camera.farClipPlane;
        bool hdr=camera.allowHDR, msaa=camera.allowMSAA;
        var target=new RenderTexture(1280,720,24);
        var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
        try
        {
            camera.allowHDR=camera.allowMSAA=false;
            camera.fieldOfView=58;
            camera.nearClipPlane=.08f;
            camera.farClipPlane=150;
            camera.targetTexture=target;
            Color32[] Capture(int i)
            {
                camera.transform.SetPositionAndRotation(Views[i].position,Views[i].rotation.normalized);
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,1280,720),0,0,false);
                RenderTexture.active=previous;
                return image.GetPixels32();
            }
            Capture(0);
            var baseline=new Color32[Views.Length][];
            for(int i=0;i<Views.Length;i++) baseline[i]=Capture(i);
            Apply(report,edits);
            report.AppendLine("\n机位沿用 A-Look/Daylight/03-Sky 的实测世界位置与旋转。差异为同次运行中任一 RGB 通道变化超过 2/255 的像素占比。");
            Directory.CreateDirectory(Output);
            for(int i=0;i<Views.Length;i++)
            {
                var pixels=Capture(i);
                int changed=0;
                for(int j=0;j<pixels.Length;j++)
                {
                    var p=pixels[j]; var q=baseline[i][j];
                    if (Math.Abs(p.r-q.r)>2 || Math.Abs(p.g-q.g)>2 || Math.Abs(p.b-q.b)>2) changed++;
                }
                var view=Views[i];
                if(changed==0) throw new InvalidDataException("No change in "+view.name);
                var line=$"{view.name}.png  XYZ {view.position:F4}  XYZW {view.rotation:F6}  {changed/(double)pixels.Length:P3}";
                report.AppendLine(line);
                Debug.Log("Scale review "+line);
                File.WriteAllBytes(Path.Combine(Output,view.name+".png"),image.EncodeToPNG());
            }
            File.WriteAllText(Path.Combine(Output,"settings.txt"),report.ToString(),new UTF8Encoding(false));
            Debug.Log("Scale review done: "+edits.Count);
        }
        finally
        {
            foreach(var e in edits) {e.r.sharedMaterial=e.original; Object.DestroyImmediate(e.copy);}
            camera.targetTexture=oldTarget;
            camera.transform.SetPositionAndRotation(position,rotation);
            camera.fieldOfView=oldFov;
            camera.nearClipPlane=oldNear;
            camera.farClipPlane=oldFar;
            camera.allowHDR=hdr;
            camera.allowMSAA=msaa;
            RenderTexture.active=previous;
            target.Release();
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(image);
        }
    }
}
