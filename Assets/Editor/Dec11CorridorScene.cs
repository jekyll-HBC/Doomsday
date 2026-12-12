using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class Dec11CorridorScene
{
    private const string Reference = "Assets/CampusRoute01/CampusENConnectedWalk.unity";
    private const string ScenePath = "Assets/CampusDec11/NCorridorWalk.unity";
    private const string MeshPath = "Assets/CampusDec11/NCorridorSource/NCorridor.obj";
    private const string Run = "Reconstruction/Runs/Dec11NCorridor";
    private const string Route = "N corridor route";
    private const string MeshName = "SketchUp ground and buildings";
    private static readonly int[] Frames = { 16, 21, 26, 31, 36, 41, 46, 51, 56, 61, 66 };

    [Serializable]
    private sealed class Pose
    {
        public string image;
        public float[] position;
    }

    [Serializable]
    private sealed class Alignment
    {
        public float[] splatPosition;
        public float[] splatRotation;
        public float splatScale;
        public Pose[] poses;
        public Edge[] edges;
    }

    [Serializable]
    private sealed class Edge
    {
        public float[] left;
        public float[] right;
    }

    public static void Build()
    {
        var alignment = JsonUtility.FromJson<Alignment>(File.ReadAllText(Run + "/alignment-data.json"));
        var scene = EditorSceneManager.OpenScene(Reference);
        var roots = scene.GetRootGameObjects().ToDictionary(item => item.name);
        var player = roots["Campus player"];
        var camera = player.GetComponentInChildren<Camera>();
        var splat = roots["Aligned campus street view"].GetComponent<GaussianSplatRenderer>();
        UnityEngine.Object.DestroyImmediate(roots["SketchUp route with source materials"]);
        UnityEngine.Object.DestroyImmediate(roots["Original route waypoints"]);
        UnityEngine.Object.DestroyImmediate(roots["Street-view walk waypoints"]);

        var source = AssetDatabase.LoadAssetAtPath<GameObject>(MeshPath);
        var mesh = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
        mesh.name = MeshName;
        PrefabUtility.UnpackPrefabInstance(mesh, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var surfaces = mesh.GetComponentsInChildren<MeshRenderer>();
        foreach (var filter in mesh.GetComponentsInChildren<MeshFilter>())
            filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
        AssignSourceMaterials(surfaces);
        var bounds = surfaces[0].bounds;
        foreach (var surface in surfaces)
            bounds.Encapsulate(surface.bounds);
        if (!bounds.Contains(new Vector3(-70f, 0f, 10f)))
            throw new InvalidOperationException("Unexpected OBJ bounds " + bounds);
        Debug.Log($"OBJ {bounds}, {surfaces.Length} renderers, " +
                  $"{surfaces.SelectMany(item => item.sharedMaterials).Count(item => item.mainTexture != null)} textured slots");
        AddCorridorCollision(alignment.edges);

        var walk = new GameObject(Route).transform;
        foreach (int frame in Frames)
        {
            string image = $"frame_{frame:D4}.jpg";
            var position = Vec(alignment.poses.Single(item => item.image == image).position);
            var waypoint = new GameObject(image).transform;
            waypoint.SetParent(walk);
            waypoint.position = new Vector3(position.x, 0f, position.z);
        }
        Vector3 heading = walk.GetChild(1).position - walk.GetChild(0).position;
        player.transform.SetPositionAndRotation(walk.GetChild(0).position + Vector3.up * 0.05f,
                                                Quaternion.LookRotation(heading));
        camera.transform.localPosition = Vector3.up * 1.63f;
        camera.farClipPlane = 180f;
        camera.fieldOfView = 49.4f;

        splat.gameObject.name = "DJI 0001 capture";
        splat.m_SourcePath = "CampusDec11/NCorridor.ply";
        float[] q = alignment.splatRotation;
        splat.transform.SetPositionAndRotation(Vec(alignment.splatPosition), new Quaternion(q[0], q[1], q[2], q[3]));
        float scale = alignment.splatScale;
        splat.transform.localScale = new Vector3(scale, -scale, scale);
        splat.gameObject.SetActive(true);
        var toggle = new SerializedObject(player.GetComponent<CampusStreetViewToggle>());
        toggle.FindProperty("streetView").objectReferenceValue = splat.gameObject;
        var meshList = toggle.FindProperty("campusSurfaces");
        meshList.arraySize = surfaces.Length;
        for (int i = 0; i < surfaces.Length; ++i)
        {
            surfaces[i].enabled = false;
            meshList.GetArrayElementAtIndex(i).objectReferenceValue = surfaces[i];
        }
        toggle.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("Saved " + ScenePath);
    }

    private static void AssignSourceMaterials(MeshRenderer[] surfaces)
    {
        var definitions = new Dictionary<string, Material>();
        string directory = Path.GetDirectoryName(MeshPath).Replace('\\', '/');
        Material material = null;
        foreach (string record in File.ReadLines(Path.ChangeExtension(MeshPath, ".mtl")))
        {
            if (record.StartsWith("newmtl ", StringComparison.Ordinal))
            {
                string name = record.Substring(7).Trim();
                string assetPath = $"{directory}/{name}.mat";
                material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                if (material == null)
                {
                    material = new Material(Shader.Find("Campus/SketchUp Surface"));
                    AssetDatabase.CreateAsset(material, assetPath);
                }
                definitions.Add(name, material);
            }
            else if (material != null && record.StartsWith("Kd ", StringComparison.Ordinal))
            {
                var rgb = record.Substring(3).Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                material.color = new Color(rgb[0], rgb[1], rgb[2]);
            }
            else if (material != null && record.StartsWith("map_Kd ", StringComparison.Ordinal))
            {
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{directory}/{record.Substring(7).Trim()}");
                material.color = Color.white;
            }
            if (material != null)
                EditorUtility.SetDirty(material);
        }
        foreach (var surface in surfaces)
            surface.sharedMaterials = surface.sharedMaterials.Select(item =>
                definitions.TryGetValue(item.name, out var mapped) ? mapped : item).ToArray();
    }

    private static void AddCorridorCollision(Edge[] edges)
    {
        var left = edges.Select(edge => Vec(edge.left)).ToList();
        var right = edges.Select(edge => Vec(edge.right)).ToList();
        Vector3 backward = (left[0] + right[0] - left[1] - right[1]).normalized * 6f;
        left.Insert(0, left[0] + backward);
        right.Insert(0, right[0] + backward);
        var parent = new GameObject("Paving and planter collision from capture").transform;
        var floor = new Mesh { name = "Measured corridor paving" };
        floor.vertices = left.Zip(right, (l, r) => new[] { l, r }).SelectMany(pair => pair)
            .Select(position => position - Vector3.up * 0.008f).ToArray();
        var triangles = new List<int>();
        for (int i = 0; i < left.Count - 1; ++i)
        {
            int v = 2 * i;
            triangles.AddRange(new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3 });
        }
        Vector3[] vertices = floor.vertices;
        if (Vector3.Cross(vertices[2] - vertices[0], vertices[1] - vertices[0]).y < 0)
            triangles.Reverse();
        floor.triangles = triangles.ToArray();
        floor.RecalculateBounds();
        string path = Path.GetDirectoryName(ScenePath).Replace('\\', '/') + "/NCorridorPaving.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
            AssetDatabase.CreateAsset(floor, path);
        else
        {
            EditorUtility.CopySerialized(floor, existing);
            UnityEngine.Object.DestroyImmediate(floor);
            floor = existing;
        }
        parent.gameObject.AddComponent<MeshCollider>().sharedMesh = floor;
        AddPlanterEdges(parent, left, "Left");
        AddPlanterEdges(parent, right, "Right");
    }

    private static void AddPlanterEdges(Transform parent, List<Vector3> points, string side)
    {
        for (int i = 1; i < points.Count; ++i)
        {
            Vector3 start = points[i - 1];
            Vector3 end = points[i];
            var edge = new GameObject($"{side} paving edge {i}").transform;
            edge.SetParent(parent);
            edge.SetPositionAndRotation((start + end) * 0.5f + Vector3.up * 0.21f,
                                        Quaternion.LookRotation(end - start));
            edge.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.12f, 0.44f, Vector3.Distance(start, end));
        }
    }

    public static void Verify()
    {
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool("Dec11CorridorVerification", true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void AttachVerification()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode ||
                !SessionState.GetBool("Dec11CorridorVerification", false))
                return;
            SessionState.EraseBool("Dec11CorridorVerification");
            double expires = EditorApplication.timeSinceStartup + 30;
            EditorApplication.update += WaitForSplats;

            void WaitForSplats()
            {
                var splat = UnityEngine.Object.FindObjectOfType<GaussianSplatRenderer>();
                if (splat != null && !splat.HasValidRenderSetup && string.IsNullOrEmpty(splat.loadError) &&
                    EditorApplication.timeSinceStartup < expires)
                    return;
                EditorApplication.update -= WaitForSplats;
                try
                {
                    CheckRoute(splat);
                    EditorApplication.Exit(0);
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    EditorApplication.Exit(1);
                }
            }
        };
    }

    private static void CheckRoute(GaussianSplatRenderer splat)
    {
        if (splat == null || !splat.HasValidRenderSetup)
            throw new InvalidOperationException("3DGS did not load: " + splat?.loadError);
        var player = UnityEngine.Object.FindObjectOfType<CampusWalkController>();
        player.enabled = false;
        var capsule = player.GetComponent<CharacterController>();
        var camera = player.GetComponentInChildren<Camera>();
        var waypoints = GameObject.Find(Route).transform.Cast<Transform>().Select(item => item.position).ToArray();
        var surfaces = GameObject.Find(MeshName).GetComponentsInChildren<MeshRenderer>();
        var results = new List<string> {
            $"Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceType}, splats: {splat.splatCount}",
            $"Start {waypoints[0]:F3}; end {waypoints[waypoints.Length - 1]:F3}; eye height {camera.transform.localPosition.y:F2} m"
        };
        int groundHits = 0, groundSamples = 0, reached = 0;
        float distance = 0f;
        float maxGroundError = 0f;
        Render(camera, "start-splat.png");
        for (int i = 1; i < waypoints.Length; ++i)
        {
            Vector3 from = waypoints[i - 1];
            Vector3 to = waypoints[i];
            distance += Vector3.Distance(from, to);
            int steps = Mathf.CeilToInt(Vector3.Distance(from, to) / 0.15f);
            capsule.transform.rotation = Quaternion.LookRotation(to - from);
            for (int step = 1; step <= steps; ++step)
            {
                Vector3 target = Vector3.Lerp(from, to, (float)step / steps);
                if (Physics.Raycast(target + Vector3.up * 0.9f, Vector3.down, out var hit, 1.1f))
                {
                    groundHits++;
                    maxGroundError = Mathf.Max(maxGroundError, Mathf.Abs(hit.point.y));
                }
                groundSamples++;
                var delta = Vector3.ProjectOnPlane(target - capsule.transform.position, Vector3.up);
                capsule.Move(Vector3.ClampMagnitude(delta, 0.24f) + Vector3.down * 0.08f);
            }
            float endpointError = Vector3.Distance(capsule.transform.position, to);
            if (endpointError < 0.2f && capsule.isGrounded)
                reached++;
            results.Add($"Waypoint {i + 1}: error {endpointError:F3} m, grounded {capsule.isGrounded}");
            if (i == waypoints.Length / 2)
                Render(camera, "mid-splat.png");
        }
        Render(camera, "end-splat.png");
        foreach (var surface in surfaces)
            surface.enabled = true;
        splat.gameObject.SetActive(false);
        Render(camera, "end-mesh.png");
        var targetEdge = GameObject.Find("Right paving edge 4").GetComponent<BoxCollider>();
        Vector3 edgePoint = targetEdge.transform.position;
        edgePoint.y = capsule.transform.position.y;
        Vector3 otherSide = targetEdge.transform.right;
        if (Vector3.Dot(otherSide, waypoints[5] - edgePoint) < 0)
            otherSide = -otherSide;
        capsule.enabled = false;
        capsule.transform.position = edgePoint + otherSide * 0.85f;
        capsule.enabled = true;
        Physics.SyncTransforms();
        CollisionFlags contact = CollisionFlags.None;
        for (int i = 0; i < 18; ++i)
            contact |= capsule.Move(-otherSide * 0.12f + Vector3.down * 0.04f);
        bool edgeStopsPlayer = (contact & CollisionFlags.Sides) != 0 &&
                               Vector3.Dot(otherSide, capsule.transform.position - edgePoint) > 0.1f;
        bool wallStopsPlayer = CheckSourceWall(capsule, results);

        results.Add($"Route {distance:F2} m, {groundHits}/{groundSamples} floor hits, surface delta {maxGroundError:F3} m");
        results.Add($"CharacterController at {reached}/{waypoints.Length - 1} waypoints");
        results.Add($"Right planter edge blocked the capsule: {edgeStopsPlayer}");
        File.WriteAllLines(Run + "/unity-walk-check.txt", results);
        Debug.Log(string.Join("\n", results));
        if (groundHits != groundSamples || reached != waypoints.Length - 1 || maxGroundError > 0.15f ||
            !edgeStopsPlayer || !wallStopsPlayer)
            throw new InvalidOperationException("Route needs ground or collision adjustments; see unity-walk-check.txt.");
    }

    private static bool CheckSourceWall(CharacterController capsule, List<string> results)
    {
        var source = GameObject.Find(MeshName).transform;
        Vector3 normal = new Vector3(-0.53f, 0f, 0.85f).normalized;
        Vector3 along = new Vector3(-normal.z, 0f, normal.x);
        for (int offset = -4; offset <= 4; ++offset)
        {
            Vector3 from = new Vector3(-32f, 0.95f, -13.6f) + normal * 7f + along * offset;
            if (!Physics.Raycast(from, -normal, out var hit, 16f) ||
                !hit.transform.IsChildOf(source) || Mathf.Abs(hit.normal.y) > 0.2f)
                continue;
            var outward = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            var start = hit.point + outward * 0.85f;
            start.y = 0.025f;
            capsule.enabled = false;
            capsule.transform.position = start;
            capsule.enabled = true;
            Physics.SyncTransforms();
            CollisionFlags flags = CollisionFlags.None;
            for (int step = 0; step < 16; ++step)
                flags |= capsule.Move(-outward * 0.12f + Vector3.down * 0.015f);
            bool blocked = (flags & CollisionFlags.Sides) != 0 &&
                           Vector3.Dot(outward, capsule.transform.position - hit.point) > 0.1f;
            if (blocked)
            {
                results.Add($"SketchUp N facade wall blocked the capsule at {hit.point:F3}");
                return true;
            }
        }
        results.Add("SketchUp N facade wall block was not confirmed.");
        return false;
    }

    private static Vector3 Vec(float[] values) => new Vector3(values[0], values[1], values[2]);

    private static void Render(Camera camera, string filename)
    {
        var output = new RenderTexture(1200, 675, 24);
        var pixels = new Texture2D(output.width, output.height, TextureFormat.RGB24, false);
        var oldTarget = camera.targetTexture;
        var oldActive = RenderTexture.active;
        try
        {
            camera.targetTexture = output;
            camera.Render();
            RenderTexture.active = output;
            pixels.ReadPixels(new Rect(0, 0, output.width, output.height), 0, 0);
            File.WriteAllBytes(Run + "/" + filename, pixels.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            UnityEngine.Object.DestroyImmediate(pixels);
            UnityEngine.Object.DestroyImmediate(output);
        }
    }
}
