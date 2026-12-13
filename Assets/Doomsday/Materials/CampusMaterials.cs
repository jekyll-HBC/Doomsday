using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The source prefab stays intact. All scale values live in the serialized .mat assets.
public static class CampusMaterials
{
    public const string Campus = "Assets/OutdoorCampus/OutdoorCampus.unity";
    public const string Folder = "CampusB";
    static readonly List<(MeshRenderer renderer, Material original, Material replacement)> bindings =
        new List<(MeshRenderer, Material, Material)>();
    public static bool Enabled { get; private set; }
    public static int BindingCount => bindings.Count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        Release();
        var args = Environment.GetCommandLineArgs();
        Enabled = Array.IndexOf(args, "-clean") < 0 && Array.IndexOf(args, "-materialsOff") < 0 &&
                  Array.IndexOf(args, "TextureScaleReview.Start") < 0 && Array.IndexOf(args, "-lookTrial") < 0;
        SceneManager.activeSceneChanged -= OnScene;
        SceneManager.activeSceneChanged += OnScene;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged -= OnState;
        UnityEditor.EditorApplication.playModeStateChanged += OnState;
#endif
        OnScene(default, SceneManager.GetActiveScene());
    }

#if UNITY_EDITOR
    static void OnState(UnityEditor.PlayModeStateChange s)
    {
        if (s != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
        Release();
        SceneManager.activeSceneChanged -= OnScene;
        UnityEditor.EditorApplication.playModeStateChanged -= OnState;
    }
#endif

    static void Release()
    {
        foreach (var b in bindings)
            if (b.renderer && b.renderer.sharedMaterial == b.replacement)
                b.renderer.sharedMaterial = b.original;
        bindings.Clear();
    }

    static void OnScene(Scene previous, Scene scene)
    {
        Release();
        if (scene.path != Campus) return;
        var assets = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var m in Resources.LoadAll<Material>(Folder)) assets.Add(m.name, m);
        foreach (var root in scene.GetRootGameObjects())
        {
            var visuals = root.transform.Find("SketchUp visuals");
            if (!visuals) continue;
            foreach (var r in visuals.GetComponentsInChildren<MeshRenderer>(true))
            {
                var src = r.sharedMaterial;
                if (!src || (!assets.TryGetValue("R-" + r.name, out var next) &&
                             !assets.TryGetValue("Slot-" + src.name, out next))) continue;
                bindings.Add((r, src, next));
            }
        }
        if (bindings.Count != 137)
            Debug.LogError("CampusMaterials expected 137 renderer bindings, found " + bindings.Count);
        SetEnabled(Enabled);
    }

    // Hook for the shared clean switch. Repeated calls do not create material instances.
    public static void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        foreach (var b in bindings)
            if (b.renderer) b.renderer.sharedMaterial = enabled ? b.replacement : b.original;
    }
}
