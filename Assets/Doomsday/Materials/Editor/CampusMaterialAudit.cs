// Run after CampusMaterialBake.Generate in another batch session to test disk persistence.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class CampusMaterialAudit
{
    const string RunKey = "B.CampusMaterialAudit";
    const string Output = "Reconstruction/Shots/B-Materials/";
    static readonly string[] Stages = {"00-Original", "01-Persisted", "02-Neutral", "03-Surfaces", "04-Off"};
    static readonly string[] WallSlots =
        {"___","___2","_Color_001_1","_Color_001_14","_Color_000_7","M_0133_Gray","Color_G19","_Color_003_25"};
    static readonly string[] Notes =
    {
        "关闭 B 材质，原始校园与当前 A 光照、D 地面。",
        "读取 101 个 .mat 上的平铺值，保留原贴图和乘色。原图像素口径，以有效世界表面积加权的渲染器中位数为 128 px/m。",
        "沿用 101 组平铺。___、___2 共 77 个节点使用中性副本，按通道均值白平衡，保留 5% 色度，同时中和原乘色。",
        "默认运行效果。另补 Color_A07（1 × 0.5 m 错缝铺装）和 _Color_001_1（2 × 2 m 混凝土分格）。均为 1024²，世界投射周期 8 m，128 px/m。",
        "调用 CampusMaterials.SetEnabled(false)，核对与 00-Original 的像素及原材质引用。"
    };
    public static void Start()
    {
        if (!Application.isBatchMode || EditorApplication.isPlaying) throw new InvalidOperationException();
        EditorSceneManager.OpenScene(CampusMaterials.Campus);
        SessionState.SetBool(RunKey,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if(s!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RunKey,false)) return;
            SessionState.EraseBool(RunKey);
            EditorApplication.delayCall += () =>
            {
                try { Run(); EditorApplication.Exit(0); }
                catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
            };
        };
    }

    static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var camera=Camera.main;
        var sun=GameObject.Find("Sun").GetComponent<Light>();
        var ao=camera.GetComponent<CampusSSAO>();
        if (!ao || !ao.active || !ao.enabled || !RenderSettings.skybox ||
            RenderSettings.ambientMode!=AmbientMode.Trilight || QualitySettings.activeColorSpace!=ColorSpace.Linear)
            throw new InvalidDataException("Daylight 4 expected");
        if (!GameObject.Find("N photographed apron between corridor and curb").GetComponent<MeshFilter>().sharedMesh.name.EndsWith(" + D route") ||
            GameObject.Find("Collision extracted from visible SketchUp faces").GetComponent<MeshFilter>().sharedMesh.name!="B lower paving")
            throw new InvalidDataException("D paving missing");
        var all=GameObject.Find("SketchUp visuals").GetComponentsInChildren<MeshRenderer>(true);
        if (!CampusMaterials.Enabled || CampusMaterials.BindingCount!=137 || all.Length!=599)
            throw new InvalidDataException("Runtime bindings");
        var applied=all.ToDictionary(r=>r,r=>r.sharedMaterial);
        CampusMaterials.SetEnabled(false);
        var original=all.ToDictionary(r=>r,r=>r.sharedMaterial);
        var scaled=new Dictionary<MeshRenderer,Material>();
        var walls=all.Where(r=>WallSlots.Contains(original[r].name)).ToArray();
        var mask=new Material(AssetDatabase.LoadAssetAtPath<Shader>(CampusMaterialBake.Root+"Editor/WallMask.shader"));
        foreach(var r in all)
        {
            if (applied[r].name=="R-"+r.name)
            {
                var m=new Material(original[r]) {hideFlags=HideFlags.HideAndDontSave};
                m.mainTextureScale=applied[r].mainTextureScale;
                scaled.Add(r,m);
            }
        }
        if (scaled.Count!=101 || applied.Count(x=>x.Value!=original[x.Key])!=137)
            throw new InvalidDataException("Persisted material count");
        var target=new RenderTexture(1280,720,24);
        var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
        var prev=RenderTexture.active;
        var old=camera.targetTexture;
        var baseline=new Color32[6][];
        var logs=Stages.Select(s=>new StringBuilder()).ToArray();
        try
        {
            camera.targetTexture=target;
            camera.allowMSAA=camera.allowHDR=false;
            camera.fieldOfView=58;
            camera.nearClipPlane=.08f;
            camera.farClipPlane=150;
            void Render(int i)
            {
                var v=TextureScaleReview.Views[i];
                camera.transform.SetPositionAndRotation(v.position,v.rotation.normalized);
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,1280,720),0,0,false);
                RenderTexture.active=prev;
            }
            for(int stage=0;stage<Stages.Length;stage++)
            {
                var dir=Output+Stages[stage];
                Directory.CreateDirectory(dir);
                if(stage==1) foreach(var pair in scaled) pair.Key.sharedMaterial=pair.Value;
                if(stage==2) foreach(var r in scaled.Keys) r.sharedMaterial=applied[r];
                if(stage==3) CampusMaterials.SetEnabled(true);
                if(stage==4) CampusMaterials.SetEnabled(false);
                if(stage==3 && all.Any(r=>r.sharedMaterial!=applied[r])) throw new InvalidDataException("On mismatch");
                if(stage==4 && all.Any(r=>r.sharedMaterial!=original[r])) throw new InvalidDataException("Off mismatch");
                var log=logs[stage];
                log.AppendLine("B 材质 / "+Stages[stage]+" / "+Notes[stage]);
                log.AppendLine("Unity "+Application.unityVersion+" Built-in "+SystemInfo.graphicsDeviceType+" Linear / sRGB，固定曝光，1280×720，58°，裁剪 0.08–150 m，眼高 1.63 m 计入地形与贴地偏移，HDR/MSAA 关。");
                log.AppendLine("命令 Unity.exe -batchmode -force-d3d11 -projectPath <隔离工程> -executeMethod CampusMaterialAudit.Start -daylightStage 4");
                log.AppendLine($"Sun {sun.transform.eulerAngles:F2} {sun.color} 强度 {sun.intensity}，{sun.shadows} {sun.shadowStrength} Bias {sun.shadowBias} NormalBias {sun.shadowNormalBias} {QualitySettings.shadowDistance} m，{QualitySettings.shadowResolution} 级联 {QualitySettings.shadowCascades}。");
                log.AppendLine($"Trilight {RenderSettings.ambientSkyColor} / {RenderSettings.ambientEquatorColor} / {RenderSettings.ambientGroundColor}，{RenderSettings.skybox.shader.name}，SSAO {ao.radius} m 强度 {ao.intensity}。D 路线与 B 柱廊补面已加载。");
                log.AppendLine("完整参数见 ../tiling.txt。各相机沿用 A-Look 实测世界位置 XYZ 和旋转 XYZW。");
                Render(0);
                for (int i=0;i<6;i++)
                {
                    Render(i);
                    var view=TextureScaleReview.Views[i];
                    File.WriteAllBytes(dir+"/"+view.name+".png",image.EncodeToPNG());
                    log.AppendLine($"{view.name}.png   {view.position:F4}   {view.rotation:F6}");
                    if(stage==0) baseline[i]=image.GetPixels32();
                    if(stage==4 && !baseline[i].SequenceEqual(image.GetPixels32()))
                        throw new InvalidDataException("Pixel round trip failed "+view.name);
                }
                File.WriteAllText(dir+"/settings.txt",log.ToString());
                Debug.Log("B audit "+Stages[stage]+" complete");
            }
            // Mask keeps every foreground occluder. The RGB test reads the exported image, never this pass.
            foreach(var r in walls) r.sharedMaterial=mask;
            ao.active=false;
            const string masks=Output+"WallMasks";
            Directory.CreateDirectory(masks);
            for(int i=0;i<6;i++)
            {
                Render(i);
                var pixels=image.GetPixels32();
                for(int j=0;j<pixels.Length;j++)
                {
                    var p=pixels[j];
                    pixels[j]=p.r>248 && p.b>248 && p.g<8 ? Color.white : Color.black;
                }
                image.SetPixels32(pixels);
                File.WriteAllBytes(masks+"/"+TextureScaleReview.Views[i].name+".png",image.EncodeToPNG());
            }
            File.WriteAllText(masks+"/settings.txt","与各阶段同机位，同一深度遮挡。审计专用白色掩膜取绝对法线 Y < 0.45 的可见墙面，不含玻璃、地面和植被。仅掩膜关闭 SSAO。槽名 "+string.Join(", ",WallSlots));
            Debug.Log("B audit complete: same references, same pixels, six cameras");
        }
        finally
        {
            ao.active=true;
            foreach(var p in original) p.Key.sharedMaterial=p.Value;
            foreach(var m in scaled.Values) Object.DestroyImmediate(m);
            Object.DestroyImmediate(mask);
            camera.targetTexture=old;
            RenderTexture.active=prev;
            target.Release();
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(image);
        }
    }
}
