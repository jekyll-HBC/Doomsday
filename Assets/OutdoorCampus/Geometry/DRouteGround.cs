using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Append only to private, play-time copies. No scene nodes or asset writes.
internal static class DRouteGround
{
    [Serializable] sealed class Patch
    {
        public string label = null;
        public Vector3[] vertices = null;
    }

    [Serializable] sealed class Layout
    {
        public Patch[] paving = null;
        public Patch[] ramps = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnLoad;
#if UNITY_EDITOR
        if (Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(), "-dBefore") >= 0) return;
#endif
        SceneManager.sceneLoaded += OnLoad;
        // Play Mode here skips scene reload, so the initial scene may already be open.
        for (int i = 0; i < SceneManager.sceneCount; i++)
            OnLoad(SceneManager.GetSceneAt(i), LoadSceneMode.Single);
    }

    static void OnLoad(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OutdoorCampus/OutdoorCampus.unity") return;
        MeshCollider apron = null, tile = null;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var c in root.GetComponentsInChildren<MeshCollider>(true))
        {
            if (c.name == "N photographed apron between corridor and curb") apron = c;
            if (c.name == "Source faces 0 -1") tile = c;
        }
        var data = Resources.Load<TextAsset>("DRouteGround");
        if (!apron || !tile || !data || !apron.TryGetComponent(out MeshFilter filter)
            || filter.sharedMesh != apron.sharedMesh)
        {
            Debug.LogError("D route: verify the surveyed apron, source tile and DRouteGround layout.");
            return;
        }
        var originalApron = apron.sharedMesh;
        var originalTile = tile.sharedMesh;
        var layout = JsonUtility.FromJson<Layout>(data.text);
        var paved = Extend(apron, layout.paving, true);
        var ramps = Extend(tile, layout.ramps, false);
        // Preserve the existing renderer and its Surveyed paving material.
        apron.sharedMesh = filter.sharedMesh = paved;
        tile.sharedMesh = ramps;
        SceneManager.sceneUnloaded += Release;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged += OnState;
        void OnState(UnityEditor.PlayModeStateChange state)
        {
            if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            if (apron && filter) apron.sharedMesh = filter.sharedMesh = originalApron;
            if (tile) tile.sharedMesh = originalTile;
            Release(scene);
        }
#endif

        void Release(Scene unloaded)
        {
            if (unloaded != scene) return;
            SceneManager.sceneUnloaded -= Release;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnState;
#endif
            UnityEngine.Object.Destroy(paved);
            UnityEngine.Object.Destroy(ramps);
        }
    }

    static Mesh Extend(MeshCollider owner, Patch[] patches, bool visible)
    {
        var source = owner.sharedMesh;
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        source.GetVertices(vertices);
        source.GetTriangles(indices, 0);
        var local = owner.transform.worldToLocalMatrix;
        foreach (var patch in patches)
        {
            if (patch.vertices.Length % 3 != 0) throw new InvalidOperationException(patch.label);
            foreach (var world in patch.vertices)
            {
                indices.Add(vertices.Count);
                vertices.Add(local.MultiplyPoint3x4(world));
            }
        }
        var mesh = new Mesh { name = source.name + " + D route", indexFormat = source.indexFormat };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
        if (visible) mesh.RecalculateNormals();
        return mesh;
    }
}
