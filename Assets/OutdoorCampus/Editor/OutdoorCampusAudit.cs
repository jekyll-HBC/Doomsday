using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

internal static class OutdoorCampusAudit
{
    private const string Session = "Outdoor campus continuous audit";
    private const string Evidence = OutdoorCampusBuild.Evidence;
    private static readonly RaycastHit[] Hits = new RaycastHit[64];
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [Serializable] private sealed class TargetFile { public Target[] targets; }
    [Serializable] private sealed class Target
    {
        public string id;
        public string zone;
        public string label;
        public Vector3 point;
        public Vector3[] route;
        public bool film;
        public bool fieldEvidence;
    }

    [Serializable] private sealed class AuditReport
    {
        public string unity;
        public string graphics;
        public Vector3 spawn;
        public bool groundedSpawn;
        public int collisionObjects;
        public int navSources;
        public float traveledMeters;
        public int movieFrames;
        public Result[] trips;
    }

    [Serializable] private sealed class Result
    {
        public string id;
        public string zone;
        public string label;
        public bool fieldEvidence;
        public bool passed;
        public string status;
        public string issue;
        public Vector3 from;
        public Vector3 requested;
        public Vector3 goal;
        public Vector3 reached;
        public float traveledMeters;
        public int samples;
        public int groundedSamples;
        public int unsupportedSamples;
        public int offCenterSupportSamples;
        public Vector3[] actual;
    }

    public static void Start()
    {
        EditorSceneManager.OpenScene(OutdoorCampusBuild.ScenePath);
        SessionState.SetBool(Session, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Session, false)) return;
            SessionState.EraseBool(Session);
            EditorApplication.delayCall += () =>
            {
                try { Run(); EditorApplication.Exit(0); }
                catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            };
        };
    }

    private static void Run()
    {
        var targets = JsonUtility.FromJson<TargetFile>(File.ReadAllText(Evidence + "/targets.json")).targets;
        var walk = Object.FindObjectOfType<CampusWalkController>();
        walk.enabled = false;
        var capsule = walk.GetComponent<CharacterController>();
        var camera = walk.GetComponentInChildren<Camera>();
        Vector3 spawn = capsule.transform.position;
        Physics.SyncTransforms();
        for (int i = 0; i < 6; i++) capsule.Move(Vector3.down * 0.035f);
        using (var overview = new Frames(2380, 1760))
        {
            var top = new GameObject("Audit overview").AddComponent<Camera>();
            top.CopyFrom(camera);
            top.orthographic = true;
            top.orthographicSize = 440f;
            top.aspect = 2380f / 1760f;
            top.transform.SetPositionAndRotation(new Vector3(295, 190, -160), Quaternion.Euler(90, 0, 0));
            top.backgroundColor = new Color(0.07f, 0.10f, 0.12f);
            overview.Write(top, Evidence + "/unity-overview.png", true);
            Object.DestroyImmediate(top.gameObject);
        }
        using (var still = new Frames(1280, 720))
        {
            still.Write(camera, Evidence + "/unity-spawn.png", true);
            var report = new AuditReport
            {
                unity = Application.unityVersion,
                graphics = SystemInfo.graphicsDeviceType.ToString(),
                spawn = spawn,
                groundedSpawn = capsule.isGrounded,
                collisionObjects = Object.FindObjectsOfType<MeshCollider>().Length,
            };
            if (!report.groundedSpawn)
            {
                report.trips = Array.Empty<Result>();
                Write(report);
                throw new InvalidOperationException("Capsule could not settle at the N corridor spawn.");
            }
            var navigation = Bake(capsule, out report.navSources);
            var instance = NavMesh.AddNavMeshData(navigation);
            try
            {
                string movie = Evidence + "/film-frames";
                bool film = Environment.GetCommandLineArgs().Contains("-outdoorFilm");
                if (film) Directory.CreateDirectory(movie);
                using (var frames = film ? new Frames(1280, 720) : null)
                {
                    var results = new List<Result>();
                    var distanceToFrame = 0f;
                    foreach (var target in targets)
                    {
                        Result trip = Check(capsule, camera, target, frames != null && target.film ? Record : null);
                        report.traveledMeters += trip.traveledMeters;
                        results.Add(trip);
                        report.trips = results.ToArray();
                        Debug.Log($"Outdoor {trip.id}: {trip.status}, {trip.traveledMeters:F1} m, {trip.issue}");
                        still.Write(camera, Path.Combine(Evidence, "check-" + trip.id + ".jpg"), false);
                        Write(report);
                    }

                    void Record(float moved, Vector3 direction)
                    {
                        distanceToFrame -= moved;
                        if (distanceToFrame > 0) return;
                        distanceToFrame += 4f / 15f;
                        Quaternion look = Quaternion.LookRotation(direction);
                        camera.transform.rotation = report.movieFrames == 0
                            ? look : Quaternion.RotateTowards(camera.transform.rotation, look, 12f);
                        frames.Write(camera, Path.Combine(movie, (report.movieFrames++).ToString("D06") + ".jpg"), false);
                    }
                }
            }
            finally
            {
                instance.Remove();
                Object.DestroyImmediate(navigation);
            }
        }
    }

    private static void Write(AuditReport report) =>
        File.WriteAllText(Evidence + "/continuous-walk.json", JsonUtility.ToJson(report, true));

    private static NavMeshData Bake(CharacterController capsule, out int sourceCount)
    {
        var bounds = new Bounds(new Vector3(12, 4, -152), new Vector3(588, 27, 708));
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, Physics.DefaultRaycastLayers, NavMeshCollectGeometry.PhysicsColliders,
            0, new List<NavMeshBuildMarkup>(), sources);
        sources.RemoveAll(source => source.component == capsule);
        sourceCount = sources.Count;
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = capsule.radius + 0.23f;
        settings.agentHeight = capsule.height + 0.04f;
        settings.agentClimb = capsule.stepOffset * 0.84f;
        settings.agentSlope = 43f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.20f;
        settings.overrideTileSize = true;
        settings.tileSize = 128;
        settings.minRegionArea = 2f;
        return NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
    }

    private static Result Check(CharacterController capsule, Camera camera, Target target, Action<float, Vector3> record)
    {
        var result = new Result
        {
            id = target.id, zone = target.zone, label = target.label, from = capsule.transform.position,
            requested = target.point, goal = target.point, reached = capsule.transform.position,
            fieldEvidence = target.fieldEvidence, status = "pending", actual = new[] { capsule.transform.position },
        };
        var path = target.route;
        if (path == null || path.Length < 2)
        {
            if (!TryPath(result.from, target.point, out path, out string issue))
            {
                result.issue = issue;
                return result;
            }
            result.goal = path[path.Length - 1];
        }
        var actual = new List<Vector3> { result.from };
        foreach (var goal in path)
        {
            Vector3 from = capsule.transform.position;
            Vector3 heading = Flat(goal - from);
            if (heading.sqrMagnitude < 0.01f) continue;
            Vector3 direction = heading.normalized;
            capsule.transform.rotation = Quaternion.identity;
            float pitch = 4f;
            if (record == null) camera.transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(pitch, 0, 0);
            int steps = Mathf.CeilToInt(heading.magnitude / 0.115f);
            for (int step = 1; step <= steps; step++)
            {
                Vector3 before = capsule.transform.position;
                Vector3 waypoint = Vector3.Lerp(from, goal, (float)step / steps);
                Vector3 horizontal = Vector3.ClampMagnitude(Flat(waypoint - before), 0.175f);
                // Give the capsule step-down adhesion while leaving the vertical result to PhysX.
                capsule.Move(horizontal + Vector3.down * 0.092f);
                Vector3 after = capsule.transform.position;
                float moved = Flat(after - before).magnitude;
                result.traveledMeters += moved;
                result.samples++;
                if (capsule.isGrounded) result.groundedSamples++;
                if (!NearGround(after, capsule))
                {
                    float offset = capsule.radius * 0.62f;
                    if (NearGround(after + Vector3.right * offset, capsule) || NearGround(after + Vector3.left * offset, capsule) ||
                        NearGround(after + Vector3.forward * offset, capsule) || NearGround(after + Vector3.back * offset, capsule))
                        result.offCenterSupportSamples++;
                    else
                        result.unsupportedSamples++;
                }
                if (result.samples % 4 == 0) actual.Add(after);
                record?.Invoke(moved, direction);
                if (Flat(waypoint - after).magnitude > 0.44f || after.y < waypoint.y - 0.68f || after.y > waypoint.y + 0.78f ||
                    after.y < -6f)
                {
                    result.status = "unity-blocked";
                    result.issue = "Capsule couldn't follow route at X,Y,Z " + OutdoorCampusBuild.Triple(after) +
                                   " to " + OutdoorCampusBuild.Triple(waypoint) + ".";
                    result.reached = after;
                    actual.Add(after);
                    result.actual = actual.ToArray();
                    return result;
                }
            }
        }
        result.reached = capsule.transform.position;
        actual.Add(result.reached);
        result.actual = actual.ToArray();
        result.passed = Flat(result.reached - result.requested).magnitude <= 2.8f &&
            capsule.isGrounded && result.unsupportedSamples == 0 &&
            (result.samples == 0 || (float)result.groundedSamples / result.samples >= 0.96f);
        result.status = result.passed ? "walked" : "unity-blocked";
        if (!result.passed)
            result.issue = $"Grounded {result.groundedSamples}/{result.samples}, unsupported {result.unsupportedSamples}, " +
                           $"finish {OutdoorCampusBuild.Triple(result.reached)}.";
        return result;
    }

    private static bool TryPath(Vector3 current, Vector3 goal, out Vector3[] path, out string issue)
    {
        path = null;
        issue = null;
        if (!NavMesh.SamplePosition(current, out var start, 1.25f, NavMesh.AllAreas) || Mathf.Abs(start.position.y - current.y) > 0.7f)
        {
            issue = "No connected NavMesh planning point near actual walker position.";
            return false;
        }
        if (!NavMesh.SamplePosition(goal, out var finish, 2.75f, NavMesh.AllAreas) || Mathf.Abs(finish.position.y - goal.y) > 1.2f)
        {
            issue = "No model-supported NavMesh nearby at the requested level.";
            return false;
        }
        var candidate = new NavMeshPath();
        if (!NavMesh.CalculatePath(start.position, finish.position, NavMesh.AllAreas, candidate) ||
            candidate.status != NavMeshPathStatus.PathComplete)
        {
            issue = "Planning surfaces disconnected at this level.";
            return false;
        }
        path = candidate.corners;
        return true;
    }

    private static bool NearGround(Vector3 point, CharacterController capsule)
    {
        int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.34f, Vector3.down, Hits, 0.85f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (Hits[i].collider != capsule && Hits[i].normal.y >= 0.57f) return true;
        return false;
    }

    private static Vector3 Flat(Vector3 point) => new Vector3(point.x, 0, point.z);

    private sealed class Frames : IDisposable
    {
        private readonly RenderTexture target;
        private readonly Texture2D image;
        internal Frames(int width, int height)
        {
            target = new RenderTexture(width, height, 24);
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
        }

        internal void Write(Camera camera, string path, bool png)
        {
            RenderTexture last = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0, false);
                File.WriteAllBytes(path, png ? image.EncodeToPNG() : image.EncodeToJPG(84));
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = last;
            }
        }

        public void Dispose()
        {
            target.Release();
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(image);
        }
    }
}
