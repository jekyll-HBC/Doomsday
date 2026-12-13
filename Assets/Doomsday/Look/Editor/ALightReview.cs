using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-only. Hold one Play scene and the same six camera poses for all variants.
public static class ALightReview
{
    const string Key = "A.LightReview.Run";
    const string ScenePath = "Assets/OutdoorCampus/OutdoorCampus.unity";
    const string Output = "Reconstruction/Shots/A-Look/Daylight/Check/";
    // World poses recorded by OutdoorCampusAudit, including controller offsets.
    static readonly (string name, Vector3 position, Quaternion rotation)[] Views =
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
            throw new InvalidOperationException("Run as a separate batch audit.");
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged -= OnState;
        EditorApplication.playModeStateChanged += OnState;
    }

    static void OnState(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
        SessionState.EraseBool(Key);
        EditorApplication.delayCall += () =>
        {
            try { Capture(); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        };
    }

    static void Capture()
    {
        var camera = Camera.main;
        var patch = GameObject.Find("Collision extracted from visible SketchUp faces").GetComponent<MeshRenderer>();
        var mesh = patch.GetComponent<MeshFilter>().sharedMesh;
        var apron = GameObject.Find("N photographed apron between corridor and curb").GetComponent<MeshFilter>();
        if (!Application.isPlaying || !patch.enabled || mesh.name != "B lower paving" ||
            mesh != patch.GetComponent<MeshCollider>().sharedMesh || !apron.sharedMesh.name.EndsWith(" + D route"))
            throw new InvalidOperationException("D runtime patches missing");
        camera.GetComponentInParent<CampusWalkController>().enabled = false;
        camera.fieldOfView = 58;
        camera.nearClipPlane = .08f;
        camera.farClipPlane = 150;
        camera.allowHDR = camera.allowMSAA = false;
        var ao = camera.GetComponent<CampusSSAO>();
        var source = patch.sharedMaterial;
        var target = new RenderTexture(1280, 720, 24);
        var previous = RenderTexture.active;
        var originalTarget = camera.targetTexture;
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
        var image = new Texture2D(1280,720,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture = target;
            ShaderUtil.allowAsyncCompilation = false;
            Debug.Log($"A-Light Play={Application.isPlaying} ground={mesh.name} material={source.name} GPU={SystemInfo.graphicsDeviceType}");
            if (CampusMaterials.BindingCount != 137)
                throw new InvalidOperationException("Expected 137 B material bindings.");
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-lookReference") >= 0)
            {
                // No -daylightStage: bypass CampusDaylight entirely for an independent reference.
                if (ao || patch.HasPropertyBlock()) throw new InvalidOperationException("A is still active.");
                Series(CampusMaterials.Enabled ? "ReferenceB" : "ReferenceClean");
            }
            else if (Array.IndexOf(args, "-clean") >= 0)
            {
                if (CampusDaylight.Enabled || CampusMaterials.Enabled || !ao || ao.enabled)
                    throw new InvalidOperationException("Clean launch failed.");
                Series("CleanLaunch");
            }
            else
            {
                if (!CampusDaylight.Enabled || !CampusMaterials.Enabled || !ao || !ao.enabled || !ao.active)
                    throw new InvalidOperationException("Missing daylight or material overrides.");
                Series("Final");
                ao.active = false;
                Series("NoContact");
                ao.active = true;
                CampusDaylight.SetEnabled(false);
                if (patch.HasPropertyBlock() || ao.enabled)
                    throw new InvalidOperationException("Residual A override.");
                Series("LightOff");
                CampusMaterials.SetEnabled(false);
                Series("Clean");
                CampusMaterials.SetEnabled(true);
                CampusDaylight.SetEnabled(true);
                Series("Restored");
            }
            if (source != patch.sharedMaterial || mesh != patch.GetComponent<MeshFilter>().sharedMesh)
                throw new InvalidOperationException("Paving material binding or geometry changed.");
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            camera.targetTexture = originalTarget;
            RenderTexture.active = previous;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(image);
        }

        void Series(string name)
        {
            var folder = Path.Combine(Output, name);
            if (Directory.Exists(folder)) throw new IOException("Existing series " + folder);
            Directory.CreateDirectory(folder);
            foreach (var pose in Views)
            {
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation.normalized);
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0, false);
                File.WriteAllBytes(Path.Combine(folder, pose.name + ".png"), image.EncodeToPNG());
            }
            var block = new MaterialPropertyBlock();
            patch.GetPropertyBlock(block);
            Debug.Log($"A-Light {name} SSAO={ao && ao.enabled && ao.active} strength={ao?.intensity} floor={block.GetColor("_Color")} ambient={RenderSettings.ambientMode} sky={camera.clearFlags}");
        }
    }
}
