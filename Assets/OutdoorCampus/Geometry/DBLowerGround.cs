using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Only the connected opening directly under the b-lower colonnade.
internal static class DBLowerGround
{
    const string Campus = "Assets/OutdoorCampus/OutdoorCampus.unity";
    const string Host = "Collision extracted from visible SketchUp faces";
    const string Paving = "___dwg1_FrontColor";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= Install;
        SceneManager.sceneLoaded += Install;
        // The project can enter Play without reloading the already-open scene.
        for (int i = 0; i < SceneManager.sceneCount; i++)
            Install(SceneManager.GetSceneAt(i), LoadSceneMode.Single);
    }

    static void Install(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != Campus) return;
        GameObject host = null;
        Material material = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == Host) host = root;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name == Paving) material = renderer.sharedMaterial;
        }
        if (!host || !material)
        {
            Debug.LogError("B lower: original paving or collision root not found.");
            return;
        }
        if (host.TryGetComponent<MeshFilter>(out var existing))
        {
            if (!existing.sharedMesh || existing.sharedMesh.name != "B lower paving")
                Debug.LogError("B lower: collision root already has an unrelated mesh.");
            return;
        }
        var mesh = MakeMesh(host.transform.worldToLocalMatrix);
        var filter = host.AddComponent<MeshFilter>();
        var surface = host.AddComponent<MeshRenderer>();
        var collider = host.AddComponent<MeshCollider>();
        filter.sharedMesh = collider.sharedMesh = mesh;
        surface.sharedMaterial = material;
        SceneManager.sceneUnloaded += Release;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged += OnState;
        void OnState(UnityEditor.PlayModeStateChange state)
        {
            if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            if (collider) Object.DestroyImmediate(collider);
            if (surface) Object.DestroyImmediate(surface);
            if (filter) Object.DestroyImmediate(filter);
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
            Object.Destroy(mesh);
        }
    }

    static Mesh MakeMesh(Matrix4x4 local)
    {
        // The opposite FrontColor borders both measure Y=0.0000155 m.
        const float rim = .0000155f;
        const float floor = rim - .03f;
        // Clockwise in XZ. The first five points are offset outward by 10 cm
        // under the existing pavement. The second ring closes the 3 cm reveal.
        var overlap = new[] {
            new Vector2(-62.168249f,94.616118f), new Vector2(-50.483822f,88.058266f),
            new Vector2(-56.558382f,77.242554f), new Vector2(-59.218990f,78.732866f),
            new Vector2(-68.238396f,83.805701f)
        };
        var edge = new[] {
            new Vector2(-62.130005f,94.479980f), new Vector2(-50.619995f,88.020020f),
            new Vector2(-56.596658f,77.378613f), new Vector2(-59.170044f,78.820068f),
            new Vector2(-68.102275f,83.843874f)
        };
        Vector3 Point(Vector2 p, float y) => local.MultiplyPoint3x4(new Vector3(p.x, y, p.y));
        var vertices = new List<Vector3>();
        foreach (var p in overlap) vertices.Add(Point(p, floor));
        var indices = new List<int> { 0,1,2, 0,2,3, 0,3,4 };
        for (int i = 0; i < edge.Length; i++)
        {
            var a = edge[i];
            var b = edge[(i+1)%edge.Length];
            int k = vertices.Count;
            vertices.Add(Point(a, floor));
            vertices.Add(Point(b, floor));
            vertices.Add(Point(a, rim));
            vertices.Add(Point(b, rim));
            indices.AddRange(new[] { k,k+2,k+1, k+1,k+2,k+3 });
        }
        var mesh = new Mesh { name = "B lower paving" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        return mesh;
    }
}
