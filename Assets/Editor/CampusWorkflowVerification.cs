using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

public static class CampusWorkflowVerification
{
    private const string VerifyKey = "Doomsday.VerifyCampusWorkflow";
    private const string CandidatePath = CampusWorkflowBuild.Workflow + "/Routes/unity-route-candidates.json";
    private const string Output = CampusWorkflowBuild.Workflow + "/Verification";
    private const float WalkStep = 0.12f;
    private readonly static RaycastHit[] GroundHits = new RaycastHit[32];

    [Serializable]
    private sealed class Route
    {
        public string id;
        public string label;
        public Vector3[] waypoints;
        public bool useNavigation;
        public string evidence;
    }

    [Serializable]
    private sealed class RouteFile
    {
        public Route[] routes;
    }

    [Serializable]
    private sealed class Result
    {
        public string id;
        public string label;
        public string evidence;
        public bool passed;
        public bool usedNavigation;
        public string issue;
        public float plannedMeters;
        public float traveledMeters;
        public float maxDeviation;
        public int groundSamples;
        public int supportedSamples;
        public int groundedSamples;
        public Vector3 start;
        public Vector3 end;
        public Vector3 reached;
        public Vector3[] path = Array.Empty<Vector3>();
        public string screenshot;
    }

    [Serializable]
    private sealed class CaptureResult
    {
        public string label;
        public bool loaded;
        public bool groundedProbe;
        public bool shown;
        public string screenshot;
    }

    [Serializable]
    private sealed class Report
    {
        public string unity;
        public string graphics;
        public bool nCapturesReady;
        public int modelRenderers;
        public int modelColliders;
        public int navigationSourceCount;
        public Result[] routes;
        public CaptureResult[] captures;
    }

    public static void Start()
    {
        SessionState.SetBool(VerifyKey, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void OnPlayMode()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(VerifyKey, false))
                return;
            SessionState.EraseBool(VerifyKey);
            double deadline = EditorApplication.timeSinceStartup + 25;
            EditorApplication.update += RunWhenReady;

            void RunWhenReady()
            {
                var visual = Object.FindObjectOfType<CampusWorkflowView>();
                if (visual != null && !visual.KnownCapturesReady && EditorApplication.timeSinceStartup < deadline)
                    return;
                EditorApplication.update -= RunWhenReady;
                try
                {
                    bool baselinePassed = Verify(visual);
                    EditorApplication.Exit(baselinePassed ? 0 : 1);
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    EditorApplication.Exit(1);
                }
            }
        };
    }

    private static Route[] LoadRoutes()
    {
        var known = GameObject.Find("N connected route").transform;
        var routes = new List<Route> { new Route
        {
            id = "n-baseline",
            label = "N corridor and exterior crosswalk",
            waypoints = known.Cast<Transform>().Select(point => point.position).ToArray(),
            evidence = "Copied checkpoints of the previously tested NConnectedWalk scene.",
        } };
        if (File.Exists(CandidatePath))
            routes.AddRange(JsonUtility.FromJson<RouteFile>(File.ReadAllText(CandidatePath)).routes);
        if (routes.Any(route => route.waypoints == null || route.waypoints.Length < 2 ||
                      !System.Text.RegularExpressions.Regex.IsMatch(route.id ?? "", @"\A[a-z0-9-]+\z")) ||
            routes.Select(route => route.id).Distinct().Count() != routes.Count)
            throw new InvalidDataException("Invalid or duplicate campus route candidate.");
        return routes.ToArray();
    }

    private static bool Verify(CampusWorkflowView visual)
    {
        Directory.CreateDirectory(Output);
        var baseModel = GameObject.Find("Full campus model");
        var player = visual.GetComponent<CampusWalkController>();
        var capsule = player.GetComponent<CharacterController>();
        var camera = player.GetComponentInChildren<Camera>();
        var routes = LoadRoutes();
        var report = new Report
        {
            unity = Application.unityVersion,
            graphics = SystemInfo.graphicsDeviceType.ToString(),
            nCapturesReady = visual.KnownCapturesReady,
            modelRenderers = baseModel.GetComponentsInChildren<Renderer>().Length,
            modelColliders = baseModel.GetComponentsInChildren<Collider>().Length,
        };

        player.enabled = false;
        visual.SetCaptureMode(false);
        Physics.SyncTransforms();
        SaveFrame(camera, "campus-spawn.png");
        NavMeshData temporaryNavigation = BuildNavigation(routes, capsule, out report.navigationSourceCount);
        NavMeshDataInstance navigation = temporaryNavigation == null ? default : NavMesh.AddNavMeshData(temporaryNavigation);
        try
        {
            report.routes = routes.Select(route => Check(route, capsule, camera, navigation.valid)).ToArray();
            if (report.nCapturesReady)
            {
                var start = routes[0].waypoints;
                Reset(capsule, start[0]);
                capsule.transform.rotation = Quaternion.LookRotation(Horizontal(start[1] - start[0]));
                visual.SetCaptureMode(true);
                SaveFrame(camera, "n-capture.png");
                visual.SetCaptureMode(false);
            }
            report.captures = visual.CapturePatches.Select(patch => ProbeCapture(patch, visual, capsule, camera)).ToArray();
        }
        finally
        {
            if (navigation.valid)
                navigation.Remove();
            if (temporaryNavigation != null)
                Object.DestroyImmediate(temporaryNavigation);
        }
        File.WriteAllText(Output + "/unity-route-report.json", JsonUtility.ToJson(report, true));
        foreach (var result in report.routes)
            Debug.Log($"Campus route {result.id}: {(result.passed ? "PASS" : "BLOCKED")} {result.traveledMeters:F1}m, " +
                      $"ground {result.groundedSamples}/{result.groundSamples}; {result.issue}");
        return report.routes[0].passed;
    }

    private static CaptureResult ProbeCapture(CampusWorkflowView.Capture patch, CampusWorkflowView view,
        CharacterController capsule, Camera camera)
    {
        var result = new CaptureResult
        {
            label = patch.renderer.name,
            loaded = patch.renderer.HasValidRenderSetup,
            groundedProbe = Reset(capsule, patch.probe),
        };
        if (!result.groundedProbe)
            return result;
        capsule.transform.rotation = Quaternion.LookRotation(patch.facing);
        camera.transform.localRotation = Quaternion.identity;
        view.SetCaptureMode(true);
        result.shown = view.VisibleCapture == result.label;
        if (result.shown)
        {
            result.screenshot = "capture-" + Path.GetFileNameWithoutExtension(patch.renderer.m_SourcePath) + ".png";
            SaveFrame(camera, result.screenshot);
        }
        view.SetCaptureMode(false);
        return result;
    }

    private static NavMeshData BuildNavigation(Route[] routes, CharacterController controller, out int sourceCount)
    {
        var points = routes.Where(route => route.useNavigation).SelectMany(route => route.waypoints).ToArray();
        sourceCount = 0;
        if (points.Length == 0)
            return null;
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points)
            bounds.Encapsulate(point);
        bounds.Expand(new Vector3(44f, 65f, 44f));
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, Physics.DefaultRaycastLayers, NavMeshCollectGeometry.PhysicsColliders,
            0, new List<NavMeshBuildMarkup>(), sources);
        sources.RemoveAll(source => source.component == controller);
        sourceCount = sources.Count;
        if (sourceCount == 0 || NavMesh.GetSettingsCount() == 0)
            return null;
        NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = controller.radius + 0.15f;
        settings.agentHeight = controller.height;
        settings.agentClimb = controller.stepOffset * 0.88f;
        settings.agentSlope = controller.slopeLimit - 5f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.15f;
        settings.minRegionArea = 1f;
        return NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
    }

    private static Vector3[] ResolvePath(Route route, bool navigation, out string issue)
    {
        issue = null;
        if (!route.useNavigation)
            return route.waypoints;
        if (!navigation)
        {
            issue = "Physics-collider navigation build unavailable.";
            return Array.Empty<Vector3>();
        }
        var path = new List<Vector3> { route.waypoints[0] };
        bool Sample(Vector3 point, out NavMeshHit hit) =>
            NavMesh.SamplePosition(point, out hit, 2.4f, NavMesh.AllAreas) && Math.Abs(hit.position.y - point.y) <= 0.85f;
        if (!Sample(route.waypoints[0], out NavMeshHit last))
        {
            issue = "No nearby navigation support at route start " + Coordinates(route.waypoints[0]);
            return Array.Empty<Vector3>();
        }
        for (int i = 1; i < route.waypoints.Length; i++)
        {
            Vector3 requested = route.waypoints[i];
            if (!Sample(requested, out NavMeshHit next))
            {
                issue = "No nearby navigation support at checkpoint " + i + " " + Coordinates(requested);
                break;
            }
            var section = new NavMeshPath();
            bool complete = NavMesh.CalculatePath(last.position, next.position, NavMesh.AllAreas, section) &&
                            section.status == NavMeshPathStatus.PathComplete;
            if (section.corners.Length > 0)
                path.AddRange(section.corners);
            if (!complete)
            {
                issue = "Navigation disconnected at checkpoint " + i + " " + Coordinates(requested);
                break;
            }
            last = next;
        }
        return path.Where((point, index) => index == 0 || Vector3.Distance(path[index - 1], point) > 0.04f).ToArray();
    }

    private static Result Check(Route route, CharacterController controller, Camera camera, bool navigation)
    {
        Vector3[] points = ResolvePath(route, navigation, out string unresolved);
        var result = new Result
        {
            id = route.id, label = route.label, evidence = route.evidence, usedNavigation = route.useNavigation,
            start = route.waypoints[0], end = route.waypoints[route.waypoints.Length - 1], path = points,
            reached = route.waypoints[0], issue = unresolved,
        };
        if (points.Length < 2)
            return result;
        for (int i = 1; i < points.Length; i++)
            result.plannedMeters += Vector3.Distance(points[i - 1], points[i]);
        if (!Reset(controller, points[0]))
        {
            result.issue = "CharacterController could not ground at start " + Coordinates(points[0]);
            return result;
        }

        for (int i = 1; i < points.Length; i++)
        {
            Vector3 from = points[i - 1];
            Vector3 to = points[i];
            Vector3 forward = Horizontal(to - from);
            if (forward.sqrMagnitude < 0.0001f)
                continue;
            controller.transform.rotation = Quaternion.LookRotation(forward);
            int count = Mathf.CeilToInt(Vector3.Distance(from, to) / WalkStep);
            for (int step = 1; step <= count; step++)
            {
                Vector3 waypoint = Vector3.Lerp(from, to, (float)step / count);
                Vector3 before = controller.transform.position;
                result.groundSamples++;
                if (GroundAt(waypoint, controller, out _))
                    result.supportedSamples++;
                Vector3 delta = Vector3.ClampMagnitude(Horizontal(waypoint - before), WalkStep * 1.65f);
                controller.Move(delta + Vector3.down * 0.105f);
                if (controller.isGrounded)
                    result.groundedSamples++;
                Vector3 after = controller.transform.position;
                result.traveledMeters += Horizontal(after - before).magnitude;
                result.reached = after;
                float error = Horizontal(after - waypoint).magnitude;
                result.maxDeviation = Mathf.Max(result.maxDeviation, error);
                if (error > 0.34f || after.y < waypoint.y - 0.42f || after.y > waypoint.y + 0.7f)
                {
                    result.issue = $"Controller diverged at checkpoint {i}; wanted {Coordinates(waypoint)}, reached {Coordinates(after)}.";
                    return EndFrame(result, camera);
                }
            }
        }
        result.passed = unresolved == null && result.supportedSamples == result.groundSamples &&
                        result.groundSamples > 0 && (float)result.groundedSamples / result.groundSamples >= 0.985f;
        if (!result.passed && result.issue == null)
            result.issue = "Ground coverage or grounded movement below the route requirement.";
        return EndFrame(result, camera);
    }

    private static Result EndFrame(Result result, Camera camera)
    {
        camera.transform.localRotation = Quaternion.Euler(5f, 0f, 0f);
        result.screenshot = result.id + (result.passed ? "-end.png" : "-blocked.png");
        SaveFrame(camera, result.screenshot);
        return result;
    }

    private static bool Reset(CharacterController controller, Vector3 point)
    {
        if (!GroundAt(point, controller, out RaycastHit support))
            return false;
        controller.enabled = false;
        controller.transform.position = new Vector3(point.x, support.point.y + 0.055f, point.z);
        controller.enabled = true;
        Physics.SyncTransforms();
        for (int i = 0; i < 5; i++)
            controller.Move(Vector3.down * 0.04f);
        return controller.isGrounded;
    }

    private static bool GroundAt(Vector3 point, CharacterController controller, out RaycastHit support)
    {
        support = default;
        float bestDistance = float.PositiveInfinity;
        int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.55f, Vector3.down, GroundHits, 1.14f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = GroundHits[i];
            if (hit.collider != controller && hit.normal.y >= 0.63f && hit.distance < bestDistance)
            {
                support = hit;
                bestDistance = hit.distance;
            }
        }
        return bestDistance < float.PositiveInfinity;
    }

    private static void SaveFrame(Camera camera, string name)
    {
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var target = RenderTexture.GetTemporary(1280, 720, 24);
        var lastTarget = camera.targetTexture;
        var active = RenderTexture.active;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            File.WriteAllBytes(Path.Combine(Output, name), image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = lastTarget;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(image);
        }
    }

    private static Vector3 Horizontal(Vector3 value) => new Vector3(value.x, 0, value.z);
    private static string Coordinates(Vector3 value) => string.Format(CultureInfo.InvariantCulture,
        "({0:F2}, {1:F2}, {2:F2})", value.x, value.y, value.z);
}
