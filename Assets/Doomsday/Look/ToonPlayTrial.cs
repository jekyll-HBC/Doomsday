#if UNITY_EDITOR
// Temporary, opt-in Play Mode trial for OutdoorCampusAudit.Start. Never save the scene.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class ToonPlayTrial
{
    static readonly string[] Walls = {
        "Group59874____", "Group810__Color_001_1", "Group59268__Color_001_14",
        "___155_1____2", "___155_2____2"
    };
    static readonly string[] Trees = { "Group12465_California_Palm_Tree", "Group12465_zWCtree_md" };

    [InitializeOnLoadMethod]
    static void Register()
    {
        var args = Environment.GetCommandLineArgs();
        if (!Application.isBatchMode || !args.Contains("OutdoorCampusAudit.Start") ||
            !(args.Contains("-lookTrial") || args.Contains("-lookReference"))) return;
        EditorApplication.playModeStateChanged -= OnState;
        EditorApplication.playModeStateChanged += OnState;
    }

    static void OnState(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !Application.isPlaying ||
            SceneManager.GetActiveScene().path != "Assets/OutdoorCampus/OutdoorCampus.unity") return;
        try { SetUp(); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void SetUp()
    {
        var apron = GameObject.Find("N photographed apron between corridor and curb");
        var tile = GameObject.Find("Source faces 0 -1");
        if (!apron.GetComponent<MeshFilter>().sharedMesh.name.EndsWith(" + D route") ||
            !tile.GetComponent<MeshCollider>().sharedMesh.name.EndsWith(" + D route"))
            throw new InvalidOperationException("D route ground missing");

        var camera = Object.FindObjectOfType<CampusWalkController>().GetComponentInChildren<Camera>();
        camera.fieldOfView = 58f;
        camera.nearClipPlane = 0.08f;
        camera.farClipPlane = 150f;
        camera.allowHDR = camera.allowMSAA = false;
        camera.transform.localPosition = Vector3.up * 1.63f;
        var light = Object.FindObjectsOfType<Light>().Single(l => l.type == LightType.Directional);
        Debug.Log($"Look Play={Application.isPlaying} D ground=OK FOV={camera.fieldOfView} " +
                  $"colorSpace={QualitySettings.activeColorSpace} path={camera.actualRenderingPath} " +
                  $"light={light.color} intensity={light.intensity} rotation={light.transform.eulerAngles} " +
                  $"shadows={light.shadows} ambient={RenderSettings.ambientMode} {RenderSettings.ambientLight}");
        Camera.onPreRender += LogPose;
        if (Environment.GetCommandLineArgs().Contains("-lookReference")) return;

        var shader = Shader.Find("Doomsday MUST/Toon Surface");
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Unsupported Toon shader");
        var replacements = new List<(MeshRenderer renderer, Material original, Material trial)>();
        EditorApplication.playModeStateChanged += Restore;
        foreach (var name in Walls.Concat(Trees))
        {
            var renderer = GameObject.Find(name).GetComponent<MeshRenderer>();
            var source = renderer.sharedMaterial;
            bool tree = Trees.Contains(name);
            if (renderer.sharedMaterials.Length != 1 ||
                source.shader.name != (tree ? "Campus/Outdoor SketchUp Cutout" : "Campus/SketchUp Surface"))
                throw new InvalidOperationException("Unexpected source material on " + name);
            var trial = new Material(shader) {
                hideFlags = HideFlags.HideAndDontSave,
                mainTexture = source.mainTexture,
                mainTextureScale = source.mainTextureScale,
                mainTextureOffset = source.mainTextureOffset,
                color = tree ? new Color32(61, 74, 50, 255) : new Color32(74, 78, 85, 255)
            };
            trial.SetFloat("_Cutout", tree ? 1 : 0);
            if (tree) trial.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
            replacements.Add((renderer, source, trial));
            if (replacements.Count == 1) CheckPasses(trial);
            renderer.sharedMaterial = trial;
            Debug.Log($"Look {name} source={source.name} texture={trial.mainTexture} " +
                      $"cutout={tree} cutoff={trial.GetFloat("_Cutoff")} queue={trial.renderQueue}");
        }

        void LogPose(Camera c)
        {
            if (c == camera && c.targetTexture && c.targetTexture.width == 1280)
                Debug.Log($"Look pose {c.transform.position.ToString("F4")} {c.transform.rotation.ToString("F6")}");
        }

        void Restore(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode) return;
            EditorApplication.playModeStateChanged -= Restore;
            Camera.onPreRender -= LogPose;
            foreach (var entry in replacements)
            {
                if (entry.renderer) entry.renderer.sharedMaterial = entry.original;
                Object.DestroyImmediate(entry.trial);
            }
        }
    }

    static void CheckPasses(Material material)
    {
        foreach (string name in new[] { "ForwardBase", "ShadowCaster", "DepthNormals" })
        {
            int index = material.FindPass(name);
            if (index < 0) throw new InvalidOperationException("Missing pass " + name);
            ShaderUtil.CompilePass(material, index, true);
            bool compiled = ShaderUtil.IsPassCompiled(material, index);
            Debug.Log($"Look pass={name} compiled={compiled}");
            if (!compiled || ShaderUtil.ShaderHasError(material.shader))
                throw new InvalidOperationException(name + " " + string.Join("\n",
                    ShaderUtil.GetShaderMessages(material.shader).Select(m => m.message)));
        }
    }
}
#endif
