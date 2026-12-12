using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class Dec11NConnectedWalk
{
    private const string SourceScene = "Assets/CampusDec11/NCorridorWalk.unity";
    private const string ScenePath = "Assets/CampusDec11/NConnectedWalk.unity";
    private const string AssetsPath = "Assets/CampusDec11";
    private const string Run = "Reconstruction/Runs/Dec11NConnectedWalk";
    private const string RouteName = "N connected route";
    private static readonly Vector3 CrosswalkStart = new Vector3(-45.5f, 0f, -3.3f);
    private static readonly Vector3 CrosswalkEnd = new Vector3(-39.7f, 0f, -8.7f);
    private const string VerifyKey = "Doomsday.VerifyNConnectedWalk";
    private const int FramesPerSecond = 24;
    private const int Width = 960;
    private const int Height = 540;

    [Serializable]
    private sealed class Alignment
    {
        public float[] splatPosition;
        public float[] splatRotation;
        public float splatScale;
        public Pose[] poses;
    }

    [Serializable]
    private sealed class Pose
    {
        public string image;
        public float[] position;
    }

    public static void BuildAndVerify()
    {
        var bridge = LoadAlignment("Dec11NSeamWide");
        var outside = LoadAlignment("Dec11NExterior");
        var scene = EditorSceneManager.OpenScene(SourceScene);
        var player = GameObject.Find("Campus player");
        var corridor = GameObject.Find("DJI 0001 capture").GetComponent<GaussianSplatRenderer>();
        var crossing = AddCapture(corridor, bridge, "N crossing capture", "NSeamWalk.ply");
        var exterior = AddCapture(corridor, outside, "N exterior capture", "NExterior.ply");
        var view = player.AddComponent<NCorridorCaptureView>();
        var surfaces = GameObject.Find("SketchUp ground and buildings").GetComponentsInChildren<MeshRenderer>(true);
        view.Configure(corridor, crossing, exterior, surfaces, player.GetComponentInChildren<Camera>());
        UnityEngine.Object.DestroyImmediate(player.GetComponent<CampusStreetViewToggle>());
        foreach (var surface in surfaces)
            surface.enabled = true;

        Transform priorRoute = GameObject.Find("N corridor route").transform;
        var route = new GameObject(RouteName).transform;
        for (int i = 0; i < priorRoute.childCount; i++)
            AddWaypoint(route, $"Corridor {i + 1:00}", priorRoute.GetChild(i).position);
        UnityEngine.Object.DestroyImmediate(priorRoute.gameObject);

        AddWaypoint(route, "Corridor exit", OnGround(bridge, "0001_0018.jpg"));
        AddWaypoint(route, "Crosswalk near edge", CrosswalkStart);
        AddWaypoint(route, "Crosswalk far edge", CrosswalkEnd);
        AddWaypoint(route, "N exterior road", new Vector3(-34.5f, 0f, -8f));
        AddWaypoint(route, "N exterior near corner", OnGround(outside, "frame_0072.jpg"));
        AddWaypoint(route, "N exterior south edge", OnGround(outside, "frame_0066.jpg"));
        AddWaypoint(route, "N exterior walk end", OnGround(outside, "frame_0057.jpg"));
        AddRoadSupport(route, 10);
        AddCrosswalk(scene);

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new InvalidOperationException($"Could not save {ScenePath}.");

        SessionState.SetBool(VerifyKey, true);
        EditorApplication.EnterPlaymode();
    }

    private static Alignment LoadAlignment(string name) => JsonUtility.FromJson<Alignment>(
        File.ReadAllText($"Reconstruction/Runs/{name}/alignment-provisional.json"));

    private static GaussianSplatRenderer AddCapture(GaussianSplatRenderer source, Alignment alignment,
        string label, string ply)
    {
        var capture = UnityEngine.Object.Instantiate(source);
        capture.name = label;
        capture.m_SourcePath = "CampusDec11/" + ply;
        capture.m_OpacityScale = 0f;
        float[] q = alignment.splatRotation;
        capture.transform.SetPositionAndRotation(Vector(alignment.splatPosition), new Quaternion(q[0], q[1], q[2], q[3]));
        float scale = alignment.splatScale;
        capture.transform.localScale = new Vector3(scale, -scale, scale);
        return capture;
    }

    private static Vector3 Vector(float[] values) => new Vector3(values[0], values[1], values[2]);

    private static Vector3 OnGround(Alignment alignment, string image)
    {
        Vector3 point = Vector(alignment.poses.Single(pose => pose.image == image).position);
        point.y = 0;
        return point;
    }

    private static void AddWaypoint(Transform route, string label, Vector3 position)
    {
        var marker = new GameObject(label).transform;
        marker.SetParent(route);
        marker.position = position;
    }

    private static void AddRoadSupport(Transform route, int first)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int i = first; i < route.childCount; i++)
        {
            Vector3 center = route.GetChild(i).position;
            Vector3 before = route.GetChild(i - 1).position;
            Vector3 after = i < route.childCount - 1 ? route.GetChild(i + 1).position : center;
            Vector3 tangent = (after - before).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, tangent);
            center += (i == route.childCount - 1 ? tangent * 1.5f : Vector3.zero) + Vector3.down * 0.025f;
            vertices.Add(center - across * 1.25f);
            vertices.Add(center + across * 1.25f);
            int n = vertices.Count - 2;
            if (n >= 2)
                triangles.AddRange(new[] { n - 2, n, n - 1, n - 1, n, n + 1 });
        }

        var support = new Mesh { name = "N route local pavement support" };
        support.SetVertices(vertices);
        support.SetTriangles(triangles, 0);
        support.RecalculateBounds();
        string path = $"{AssetsPath}/NConnectedPaving.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(support, path);
        }
        else
        {
            EditorUtility.CopySerialized(support, existing);
            UnityEngine.Object.DestroyImmediate(support);
            support = existing;
        }
        new GameObject("N crossing local pavement support").AddComponent<MeshCollider>().sharedMesh = support;
    }

    private static void AddCrosswalk(UnityEngine.SceneManagement.Scene scene)
    {
        // Estimated from the visible bars in the aligned 0001_0019 frame projected onto its ground plane.
        Vector3 axis = (CrosswalkEnd - CrosswalkStart).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, axis);
        float distance = Vector3.Distance(CrosswalkStart, CrosswalkEnd);
        var positions = new List<Vector3>();
        var triangles = new List<int>();
        const int stripes = 10;
        for (int i = 0; i < stripes; i++)
        {
            Vector3 center = CrosswalkStart + axis * (i + 0.5f) * (distance / stripes) + Vector3.up * 0.018f;
            int n = positions.Count;
            positions.Add(center - across * 1.35f - axis * 0.18f);
            positions.Add(center + across * 1.35f - axis * 0.18f);
            positions.Add(center - across * 1.35f + axis * 0.18f);
            positions.Add(center + across * 1.35f + axis * 0.18f);
            triangles.AddRange(new[] { n, n + 2, n + 1, n + 1, n + 2, n + 3 });
        }
        var mesh = new Mesh { name = "N crossing markings from capture" };
        mesh.SetVertices(positions);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        string meshPath = $"{AssetsPath}/NConnectedCrosswalk.asset";
        var previous = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (previous == null)
        {
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        else
        {
            EditorUtility.CopySerialized(mesh, previous);
            UnityEngine.Object.DestroyImmediate(mesh);
            mesh = previous;
        }
        string materialPath = $"{AssetsPath}/NConnectedCrosswalk.mat";
        var paint = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (paint == null)
        {
            paint = new Material(Shader.Find("Campus/SketchUp Surface")) { color = new Color(0.70f, 0.71f, 0.68f) };
            AssetDatabase.CreateAsset(paint, materialPath);
        }
        var marks = new GameObject("Crosswalk markings (estimated from DJI 0001)");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(marks, scene);
        marks.AddComponent<MeshFilter>().sharedMesh = mesh;
        marks.AddComponent<MeshRenderer>().sharedMaterial = paint;
    }

    [InitializeOnLoadMethod]
    private static void RegisterVerification()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(VerifyKey, false))
                return;
            SessionState.EraseBool(VerifyKey);
            double expiry = EditorApplication.timeSinceStartup + 30;
            EditorApplication.update += WaitForCaptures;

            void WaitForCaptures()
            {
                var view = UnityEngine.Object.FindObjectOfType<NCorridorCaptureView>();
                if (view != null && !view.CapturesReady && EditorApplication.timeSinceStartup < expiry)
                    return;
                EditorApplication.update -= WaitForCaptures;
                try
                {
                    if (view == null || !view.CapturesReady)
                        throw new InvalidOperationException("The three capture assets did not all render.");
                    CheckAndRecord(view);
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

    private static void CheckExistingRailEdge(CharacterController capsule, List<string> report)
    {
        var edge = GameObject.Find("Right paving edge 4").GetComponent<BoxCollider>();
        Vector3 inside = edge.transform.right;
        Vector3 span = GameObject.Find(RouteName).transform.GetChild(5).position - edge.transform.position;
        if (Vector3.Dot(inside, span) < 0f)
            inside = -inside;

        Vector3 start = edge.transform.position + inside * 0.85f;
        capsule.enabled = false;
        capsule.transform.position = new Vector3(start.x, 0.04f, start.z);
        capsule.enabled = true;
        Physics.SyncTransforms();
        CollisionFlags flags = CollisionFlags.None;
        for (int step = 0; step < 18; step++)
            flags |= capsule.Move(-inside * 0.12f + Vector3.down * 0.04f);

        bool blocked = (flags & CollisionFlags.Sides) != 0 &&
                       Vector3.Dot(inside, capsule.transform.position - edge.transform.position) > 0.1f;
        report.Add($"Corridor planter barrier blocked a lateral walk: {blocked}.");
        if (!blocked)
            throw new InvalidOperationException("Corridor planter barrier did not stop the player.");
    }

    private static void CheckAndRecord(NCorridorCaptureView view)
    {
        Directory.CreateDirectory(Run);
        string frames = $"{Run}/FinalVideoFrames";
        Directory.CreateDirectory(frames);
        var player = view.GetComponent<CampusWalkController>();
        var capsule = player.GetComponent<CharacterController>();
        var camera = player.GetComponentInChildren<Camera>();
        var points = GameObject.Find(RouteName).transform.Cast<Transform>().ToArray();
        var report = new List<string> {
            $"Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceType}, recording {Width}×{Height} at {FramesPerSecond} fps",
            $"Start: {points[0].position:F3}; end: {points[points.Length - 1].position:F3}; eye height: {camera.transform.localPosition.y:F2} m"
        };
        player.enabled = false;
        var target = new RenderTexture(Width, Height, 24);
        var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        int frame = 0;
        int groundHits = 0;
        int groundedFrames = 0;
        int samples = 0;
        int reached = 0;
        float length = 0;
        float lastHeading = capsule.transform.eulerAngles.y;
        float farthest = 0;
        float minFoot = float.PositiveInfinity;
        float maxFoot = float.NegativeInfinity;
        int groundedOnCrosswalk = 0;

        void Capture()
        {
            view.Refresh();
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            File.WriteAllBytes($"{frames}/walk_{++frame:D05}.jpg", image.EncodeToJPG(90));
        }

        try
        {
            for (int i = 0; i < 12; i++)
            {
                capsule.Move(Vector3.down * 0.035f);
                Capture();
            }
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 from = points[i - 1].position;
                Vector3 to = points[i].position;
                float segment = Vector3.Distance(from, to);
                length += segment;
                int steps = Mathf.CeilToInt(segment * FramesPerSecond / 2.65f);
                int segmentHits = 0;
                for (int step = 1; step <= steps; step++)
                {
                    Vector3 waypoint = Vector3.Lerp(from, to, (float)step / steps);
                    bool hitGround = Physics.Raycast(waypoint + Vector3.up * 0.9f, Vector3.down, 1.25f);
                    if (hitGround)
                    {
                        groundHits++;
                        segmentHits++;
                    }
                    samples++;
                    Vector3 ahead = Vector3.Lerp(from, to, Mathf.Clamp01((step + 18f) / steps));
                    if (i + 1 < points.Length && step + 18 > steps)
                        ahead = Vector3.MoveTowards(to, points[i + 1].position, (step + 18 - steps) * segment / steps);
                    Vector3 direction = ahead - waypoint;
                    if (direction.sqrMagnitude < 0.01f)
                        direction = to - from;
                    float heading = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                    // Demonstrate the captured side of N while continuing along the outside road.
                    if (i >= points.Length - 4)
                        heading = 224f;
                    lastHeading = Mathf.MoveTowardsAngle(lastHeading, heading, 3.2f);
                    capsule.transform.rotation = Quaternion.Euler(0f, lastHeading, 0f);
                    Vector3 delta = Vector3.ProjectOnPlane(waypoint - capsule.transform.position, Vector3.up);
                    capsule.Move(Vector3.ClampMagnitude(delta, 0.17f) + Vector3.down * 0.065f);
                    if (capsule.isGrounded)
                    {
                        groundedFrames++;
                        if (points[i].name == "Crosswalk far edge")
                            groundedOnCrosswalk++;
                    }
                    float lookingDown = points[i].name == "Crosswalk far edge" ? 16f : 0f;
                    float pitch = Mathf.MoveTowardsAngle(camera.transform.localEulerAngles.x, lookingDown, 1.2f);
                    camera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                    Vector3 error = capsule.transform.position - waypoint;
                    minFoot = Mathf.Min(minFoot, capsule.transform.position.y);
                    maxFoot = Mathf.Max(maxFoot, capsule.transform.position.y);
                    farthest = Mathf.Max(farthest, new Vector2(error.x, error.z).magnitude);
                    Capture();
                }

                float endpoint = Vector3.ProjectOnPlane(capsule.transform.position - to, Vector3.up).magnitude;
                if (endpoint <= 0.22f && capsule.isGrounded)
                    reached++;
                report.Add($"{points[i].name}: XZ error {endpoint:F3} m, foot Y {capsule.transform.position.y:F3} m, grounded {capsule.isGrounded}, support {segmentHits}/{steps}, video {frame / (float)FramesPerSecond:F2} s");
            }

            // At the destination, look back toward N from the angles covered by its exterior capture.
            for (int i = 0; i < 72; i++)
            {
                lastHeading = Mathf.MoveTowardsAngle(lastHeading, 224f, 3.2f);
                capsule.transform.rotation = Quaternion.Euler(0f, lastHeading, 0f);
                Capture();
            }

            report.Add($"Route: {length:F2} m; checkpoints {reached}/{points.Length - 1}; ground samples {groundHits}/{samples}; grounded movement frames {groundedFrames}/{samples}.");
            report.Add($"Grounded frames across marked crossing: {groundedOnCrosswalk}.");

            report.Add($"Largest horizontal deviation {farthest:F3} m; foot height {minFoot:F3} to {maxFoot:F3} m; {frame} video frames.");
            try
            {
                CheckExistingRailEdge(capsule, report);
            }
            finally
            {
                File.WriteAllLines($"{Run}/unity-walk-check.txt", report);
            }
            if (reached != points.Length - 1 || groundHits != samples || groundedOnCrosswalk == 0 || farthest > 0.30f || minFoot < -0.20f)
                throw new InvalidOperationException("Walk verification missed a route criterion; see unity-walk-check.txt.");
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
