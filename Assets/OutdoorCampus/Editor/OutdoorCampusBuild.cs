using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class OutdoorCampusBuild
{
    internal const string Folder = "Assets/OutdoorCampus";
    internal const string ScenePath = Folder + "/OutdoorCampus.unity";
    internal const string Evidence = "Reconstruction/OutdoorCampus";
    private const string PrefabPath = "Assets/CampusFullBase/FullCampusBase.prefab";
    private const string Repairs = Folder + "/Geometry";
    private const string Preview = "Builds/OutdoorCampus/DoomsdayMUST-Outdoor.exe";
    private static readonly Vector3 Spawn = new Vector3(-82.76558f, 0.05f, 19.740826f);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    [Serializable] private sealed class PavingFragment { public Vector3[] vertices; }
    private static readonly HashSet<string> CutoutTextures = new HashSet<string>(StringComparer.Ordinal)
    {
        "b999a9014c086e06e6a22e5d02087bf40ad1cb9a", "California_Palm_Tree",
        "Codiaeum_Variegatum_Cultivars_Green_Yellow_Red_Long_Leaf__copy",
        "Jasmine_Flower_SU", "logo", "M_114451_c_pia", "M_6a600c338744ebf8eae6059bdef9d72a6159a7fb",
        "Tom_shadow_z", "zWCtree_dk", "zWCtree_lt", "zWCtree_md", "_35", "____1",
    };

    [MenuItem("Doomsday MUST/Outdoor campus/Create independent scene")]
    public static void Create()
    {
        Directory.CreateDirectory(Evidence);
        Directory.CreateDirectory(Repairs);
        AssetDatabase.Refresh();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var campus = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        var source = campus.transform.Find("SketchUp visuals");
        var supplement = new GameObject("Collision extracted from visible SketchUp faces");
        ExtractSourceGeometry(source, supplement.transform);
        AddTrackPaving(source, supplement.transform);
        AddDocumentedNRepairs(scene);
        AddWalker();
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.65f, 0.67f, 0.69f);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.97f, 0.90f);
        sun.intensity = 0.9f;
        sun.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException($"Could not save {ScenePath}.");
        AssetDatabase.SaveAssets();
        Debug.Log($"Outdoor campus scene saved in Unity {Application.unityVersion}.");
    }

    private static void ExtractSourceGeometry(Transform source, Transform parent)
    {
        const int tileSize = 40;
        var tiles = new Dictionary<Vector2Int, List<Vector3>>();
        int renderedTriangles = 0;
        int floorTriangles = 0;
        int wallTriangles = 0;
        int cutoutSlots = 0;
        var usedTextures = new HashSet<Texture>();
        var renderers = source.GetComponentsInChildren<MeshRenderer>();
        var fallbackPath = Repairs + "/Unbound source material.mat";
        var fallback = AssetDatabase.LoadAssetAtPath<Material>(fallbackPath);
        if (fallback == null)
        {
            fallback = new Material(Shader.Find("Campus/SketchUp Surface")) { color = new Color(0.63f, 0.61f, 0.56f) };
            AssetDatabase.CreateAsset(fallback, fallbackPath);
        }
        using (var report = new StreamWriter(Path.Combine(Evidence, "unity-objects.csv")))
        {
            report.WriteLine("FBX renderer,triangles,min X,min Y,min Z,max X,max Y,max Z,material slots,temporary material slots,UV0,texture paths");
            foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                Material[] materials = renderer.sharedMaterials;
                var missedMaterials = new List<string>();
                var cutout = new bool[materials.Length];
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var material = materials[slot];
                    if (material == null || material.shader == null || !material.shader.isSupported ||
                        material.shader.name == "Hidden/InternalErrorShader")
                    {
                        missedMaterials.Add(material == null ? "(empty)" : material.name);
                        materials[slot] = fallback;
                    }
                    else if (material.mainTexture != null)
                    {
                        usedTextures.Add(material.mainTexture);
                        if (CutoutTextures.Contains(material.mainTexture.name))
                        {
                            materials[slot] = Cutout(material);
                            cutout[slot] = true;
                            cutoutSlots++;
                        }
                    }
                }
                if (missedMaterials.Count > 0 || cutout.Any(value => value)) renderer.sharedMaterials = materials;
                string materialNames = Quote(string.Join(" | ", materials.Select(material => material.name)));
                string textures = Quote(string.Join(" | ", materials.Select(material =>
                    material.mainTexture == null ? "" : AssetDatabase.GetAssetPath(material.mainTexture))));
                if (mesh == null || mesh.vertexCount == 0)
                {
                    report.WriteLine(string.Join(",", Quote(renderer.name), "0,,,,,,", materialNames, "", "False", textures));
                    continue;
                }
                var min = Vector3.one * float.PositiveInfinity;
                var max = Vector3.one * float.NegativeInfinity;
                int triangles = 0;
                using (var snapshot = MeshUtility.AcquireReadOnlyMeshData(mesh))
                using (var vertices = new NativeArray<Vector3>(mesh.vertexCount, Allocator.TempJob))
                {
                    var data = snapshot[0];
                    data.GetVertices(vertices);
                    Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                    var world = new Vector3[vertices.Length];
                    for (int i = 0; i < vertices.Length; i++)
                        world[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    for (int slot = 0; slot < data.subMeshCount; slot++)
                    {
                        var sub = data.GetSubMesh(slot);
                        if (sub.topology != MeshTopology.Triangles) continue;
                        bool noSolidSurface = slot < cutout.Length && cutout[slot];
                        triangles += sub.indexCount / 3;
                        using (var indices = new NativeArray<int>(sub.indexCount, Allocator.TempJob))
                        {
                            data.GetIndices(indices, slot);
                            for (int i = 0; i < indices.Length; i += 3)
                            {
                                Vector3 a = world[indices[i]], b = world[indices[i + 1]], c = world[indices[i + 2]];
                                min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
                                max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
                                float bottom = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                                float top = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                                Vector3 center = (a + b + c) / 3;
                                if (noSolidSurface || bottom > 8f || top < -4f || center.x > 315f || center.x < -285f ||
                                    center.z < -510f || center.z > 205f) continue;
                                Vector3 normal = Vector3.Cross(b - a, c - a);
                                float area = normal.magnitude;
                                if (area < 0.0005f) continue;
                                bool floor = Mathf.Abs(normal.y) >= area * 0.64f;
                                if (floor)
                                {
                                    if (top > 8f || area < 0.004f) continue;
                                    if (normal.y < 0) (b, c) = (c, b);
                                    floorTriangles++;
                                }
                                else
                                {
                                    // Small opaque detail and cut-out foliage do not form pedestrian barriers.
                                    if (top - bottom < 0.16f || area < 0.025f) continue;
                                    wallTriangles++;
                                }
                                var tile = new Vector2Int(Mathf.FloorToInt(center.x / tileSize), Mathf.FloorToInt(center.z / tileSize));
                                if (!tiles.TryGetValue(tile, out var faces))
                                    tiles.Add(tile, faces = new List<Vector3>());
                                faces.Add(a);
                                faces.Add(b);
                                faces.Add(c);
                                if (!floor)
                                {
                                    faces.Add(a);
                                    faces.Add(c);
                                    faces.Add(b);
                                }
                            }
                        }
                    }
                }
                renderedTriangles += triangles;
                report.WriteLine(string.Join(",", Quote(renderer.name), triangles.ToString(Invariant),
                    triangles == 0 ? ",,,,," : Triple(min) + "," + Triple(max), materialNames,
                    Quote(string.Join(" | ", missedMaterials)), mesh.HasVertexAttribute(VertexAttribute.TexCoord0), textures));
            }
        }
        foreach (var tile in tiles.OrderBy(row => row.Key.x).ThenBy(row => row.Key.y))
        {
            string name = $"Source faces {tile.Key.x} {tile.Key.y}";
            string path = $"{Repairs}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh { name = name };
            else mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(tile.Value);
            mesh.SetTriangles(Enumerable.Range(0, tile.Value.Count).ToArray(), 0);
            if (create) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            CreateCollision(name, parent, mesh);
        }
        File.WriteAllText(Path.Combine(Evidence, "unity-import.txt"),
            $"Unity {Application.unityVersion}\n{renderers.Length} renderers, {renderedTriangles} triangles, {usedTextures.Count} source textures.\n" +
            $"{floorTriangles} floor triangles and {wallTriangles} barrier triangles from source in {tiles.Count} collision meshes.\n" +
            $"{cutoutSlots} renderer material slots use source texture alpha.\n");
    }

    private static Material Cutout(Material original)
    {
        string name = string.Concat(original.name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        string path = $"{Repairs}/Cutout {name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Campus/Outdoor SketchUp Cutout"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.name = original.name;
        material.mainTexture = original.mainTexture;
        material.mainTextureScale = original.mainTextureScale;
        material.mainTextureOffset = original.mainTextureOffset;
        material.color = original.color;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void AddTrackPaving(Transform source, Transform parent)
    {
        var fragment = JsonUtility.FromJson<PavingFragment>(File.ReadAllText(Evidence + "/track-paving.json"));
        if (fragment?.vertices == null || fragment.vertices.Length == 0 || fragment.vertices.Length % 3 != 0)
            throw new InvalidDataException("Invalid repaired I track paving.");
        var original = source.GetComponentsInChildren<MeshRenderer>()
            .Single(render => render.name == "Group12462__WhiteSmoke_");
        const string path = Repairs + "/I track Mesh22220.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = mesh == null;
        if (create) mesh = new Mesh { name = "I track repaired source face Mesh22220" };
        else mesh.Clear();
        mesh.vertices = fragment.vertices;
        mesh.triangles = Enumerable.Range(0, fragment.vertices.Length).ToArray();
        mesh.RecalculateNormals();
        if (create) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        var item = CreateCollision(mesh.name, parent, mesh).gameObject;
        item.AddComponent<MeshFilter>().sharedMesh = mesh;
        item.AddComponent<MeshRenderer>().sharedMaterial = original.sharedMaterial;
    }

    private static MeshCollider CreateCollision(string label, Transform parent, Mesh mesh)
    {
        var item = new GameObject(label);
        item.transform.SetParent(parent, false);
        var collider = item.AddComponent<MeshCollider>();
        collider.sharedMesh = mesh;
        return collider;
    }

    private static void AddDocumentedNRepairs(Scene destination)
    {
        const string origin = "Assets/CampusDec11/NConnectedWalk.unity";
        Scene reference = EditorSceneManager.OpenScene(origin, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(destination);
        var repairs = new GameObject("N crossing and corridor, surveyed local paving");
        var materialPath = Repairs + "/Surveyed paving.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Campus/SketchUp Surface")) { color = new Color(0.42f, 0.42f, 0.40f) };
            AssetDatabase.CreateAsset(material, materialPath);
        }
        string[] names = { "Paving and planter collision from capture", "N crossing local pavement support" };
        foreach (string name in names)
        {
            var source = reference.GetRootGameObjects().Single(root => root.name == name).GetComponent<MeshCollider>();
            var local = CreateCollision(name, repairs.transform, source.sharedMesh);
            local.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            local.transform.localScale = source.transform.lossyScale;
            var display = new GameObject("Visible paving beneath source at gaps");
            display.transform.SetParent(local.transform, false);
            display.transform.position -= Vector3.up * 0.025f;
            display.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            display.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
        var markings = reference.GetRootGameObjects().Single(root => root.name == "Crosswalk markings (estimated from DJI 0001)");
        var paint = new GameObject(markings.name);
        paint.transform.SetParent(repairs.transform, false);
        paint.AddComponent<MeshFilter>().sharedMesh = markings.GetComponent<MeshFilter>().sharedMesh;
        paint.AddComponent<MeshRenderer>().sharedMaterial = markings.GetComponent<MeshRenderer>().sharedMaterial;
        AddNApron(repairs.transform, material);
        EditorSceneManager.CloseScene(reference, true);
    }

    private static void AddNApron(Transform parent, Material material)
    {
        // See Reconstruction/OutdoorCampus/验收.md for the alignment and curb control points.
        // The apron follows the surveyed corridor and the projected edge of the adjacent paving.
        Vector2[] corridor = { new Vector2(-90, 22.8f), new Vector2(-84, 23.4f), new Vector2(-77, 18.2f),
            new Vector2(-66, 11.6f), new Vector2(-55, 4.8f), new Vector2(-47, -0.8f) };
        Vector2[] curb = { new Vector2(-91, 17.4f), new Vector2(-85, 14f), new Vector2(-79, 10.8f),
            new Vector2(-72, 7f), new Vector2(-61, 0.8f), new Vector2(-49, -5.6f) };
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int i = 0; i < corridor.Length; i++)
        {
            vertices.Add(new Vector3(corridor[i].x, -0.065f, corridor[i].y));
            // End beneath the existing curb face so its diagonal edge cannot leave a sky seam.
            vertices.Add(new Vector3(curb[i].x - 0.8f, -0.065f, curb[i].y - 1.35f));
            if (i == 0) continue;
            int v = i * 2;
            triangles.AddRange(new[] { v - 2, v, v - 1, v - 1, v, v + 1 });
        }
        if (Vector3.Cross(vertices[triangles[1]] - vertices[0], vertices[triangles[2]] - vertices[0]).y < 0)
            triangles.Reverse();
        const string path = Repairs + "/N surveyed apron.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = mesh == null;
        if (create) mesh = new Mesh { name = "N surveyed apron" };
        else mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        if (create) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        var ground = CreateCollision("N photographed apron between corridor and curb", parent, mesh).gameObject;
        ground.AddComponent<MeshFilter>().sharedMesh = mesh;
        ground.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static void AddWalker()
    {
        var player = new GameObject("Outdoor walk – N corridor spawn");
        player.transform.SetPositionAndRotation(Spawn, Quaternion.Euler(0, 127.47f, 0));
        var capsule = player.AddComponent<CharacterController>();
        capsule.height = 1.76f;
        capsule.radius = 0.28f;
        capsule.center = Vector3.up * (capsule.height / 2);
        capsule.stepOffset = 0.31f;
        capsule.skinWidth = 0.04f;
        capsule.slopeLimit = 50f;
        capsule.minMoveDistance = 0;
        var view = new GameObject("Eye-level camera");
        view.transform.SetParent(player.transform, false);
        view.transform.localPosition = Vector3.up * 1.66f;
        view.tag = "MainCamera";
        var camera = view.AddComponent<Camera>();
        camera.nearClipPlane = 0.06f;
        camera.farClipPlane = 1350;
        camera.fieldOfView = 68f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.66f, 0.79f, 0.89f);
        view.AddComponent<AudioListener>();
        var walk = new SerializedObject(player.AddComponent<CampusWalkController>());
        walk.FindProperty("view").objectReferenceValue = camera;
        walk.FindProperty("fallResetY").floatValue = -9f;
        walk.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void Windows()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Preview));
        var mode = PlayerSettings.fullScreenMode;
        int width = PlayerSettings.defaultScreenWidth;
        int height = PlayerSettings.defaultScreenHeight;
        try
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            BuildReport report = BuildPipeline.BuildPlayer(new[] { ScenePath }, Preview,
                BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows campus build failed: " + report.summary.result);
            File.WriteAllText(Path.Combine(Evidence, "windows-build.txt"),
                $"{Preview}\nUnity {Application.unityVersion}\n{report.summary.totalSize} bytes\n{report.summary.totalTime}\n");
        }
        finally
        {
            PlayerSettings.fullScreenMode = mode;
            PlayerSettings.defaultScreenWidth = width;
            PlayerSettings.defaultScreenHeight = height;
        }
    }

    internal static string Triple(Vector3 p) => string.Format(Invariant, "{0:F4},{1:F4},{2:F4}", p.x, p.y, p.z);
    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
