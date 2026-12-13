using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch-only replay. No scene writes. Reuses the three existing film paths.
internal static class DRouteReview
{
    const string Evidence = "Reconstruction/OutdoorCampus/";
    const string Session = "DRouteReview.Play";
    const string ScenePath = "Assets/OutdoorCampus/OutdoorCampus.unity";
    [Serializable] sealed class FileData { public Target[] targets = null; }
    [Serializable] sealed class Target { public bool film = false; public Vector3[] route = null; }

    public static void Start()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(Session, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Session, false)) return;
            SessionState.EraseBool(Session);
            EditorApplication.delayCall += () =>
            {
                try { Replay(); EditorApplication.Exit(0); }
                catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
            };
        };
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

    static void Replay()
    {
        var args = Environment.GetCommandLineArgs();
        bool before = args.Contains("-dBefore");
        string output = Evidence + (before ? "D-before" : "D-after");
        Directory.CreateDirectory(output);
        var walk = UnityEngine.Object.FindObjectOfType<CampusWalkController>();
        walk.enabled = false;
        var cc = walk.GetComponent<CharacterController>();
        var camera = walk.GetComponentInChildren<Camera>();
        Physics.SyncTransforms();
        for (int i = 0; i < 6; i++) cc.Move(Vector3.down * .035f);
        var path = new List<Vector3> { Flat(cc.transform.position) };
        var lengths = new List<float> { 0f };
        foreach (var t in JsonUtility.FromJson<FileData>(File.ReadAllText(Evidence+"targets.json")).targets.Where(t => t.film))
        foreach (var node in t.route)
        {
            float len = Vector3.Distance(path.Last(), Flat(node));
            if (len < .1f) continue;
            lengths.Add(lengths.Last() + len);
            path.Add(Flat(node));
        }
        float total = lengths.Last();
        if (Mathf.Abs(total - 202.3f) > .2f) throw new InvalidDataException("Unexpected film route");
        Vector3 At(float s)
        {
            s = Mathf.Clamp(s, 0, total);
            int i = lengths.FindIndex(1, l => l >= s);
            return Vector3.Lerp(path[i-1], path[i], Mathf.InverseLerp(lengths[i-1], lengths[i], s));
        }
        float Blend(float s, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a,b,s));
        Quaternion Aim(float s)
        {
            var forward = At(s+2.4f) - At(s-2.4f);
            float yaw = Mathf.Atan2(forward.x, forward.z)*Mathf.Rad2Deg;
            float start = Blend(s, 0, 6);
            float left = Blend(s, 10, 18)*(1-Blend(s, 18, 23));
            float crossing = Blend(s, 32, 40)*(1-Blend(s, 41, 46));
            float rocket = Blend(s, 117, 128)*(1-Blend(s, 136, 144));
            return Quaternion.Euler(14+14*(1-start)+11*left+15*crossing+10*rocket,
                Mathf.LerpAngle(43, yaw, start)-30*left, 0);
        }
        float Ground(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, 1.63f, p.z), Vector3.down, 5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return hits.Where(h => h.collider != cc).Select(h => h.point.y).DefaultIfEmpty(-99f).Max();
        }
        foreach (var p in new [] { new Vector3(-80.48719f,0,22.4936f), new Vector3(-63.14544f,0,11.39421f),
            new Vector3(-47.65184f,0,-5.68071f), new Vector3(-43.31985f,0,-1.13447f) })
            Debug.Log($"D probe {p:F4} hit Y={Ground(p):F6}");
        var target = new RenderTexture(1280,720,24);
        var pixels = new Texture2D(1280,720,TextureFormat.RGB24,false);
        var previous = RenderTexture.active;
        var oldTarget = camera.targetTexture;
        try
        {
            camera.targetTexture = target;
            camera.transform.localPosition = Vector3.up * 1.63f;
            const float dt = 1f/60f;
            int steps = Mathf.CeilToInt(total/(4*dt));
            float speedY = 0;
            int frame = 0;
            using var csv = new StreamWriter(output+"/walk.csv");
            csv.WriteLine("step,s,x,y,z,groundY,grounded,trackingError,frame,qx,qy,qz,qw");
            for (int i = 0; i <= steps; i++)
            {
                float s = Mathf.Min(total, 4*dt*i);
                var delta = At(s) - Flat(cc.transform.position);
                if (i > 0)
                {
                    speedY = cc.isGrounded && speedY < 0 ? -2f : speedY-20f*dt;
                    cc.Move(Vector3.ClampMagnitude(delta, 4*dt) + Vector3.up*(speedY*dt));
                }
                var p = cc.transform.position;
                var q = Aim(s);
                int capture = -1;
                if (frame < 900 && i == Mathf.RoundToInt(frame*steps/899f))
                {
                    capture = frame++;
                    camera.transform.rotation = q;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0,0,1280,720),0,0,false);
                    File.WriteAllBytes(output+"/"+capture.ToString("D04")+".jpg",pixels.EncodeToJPG(96));
                }
                csv.WriteLine(FormattableString.Invariant($"{i},{s:R},{p.x:R},{p.y:R},{p.z:R},{Ground(p):R},{(cc.isGrounded?1:0)},{(At(s)-Flat(p)).magnitude:R},{capture},{q.x:R},{q.y:R},{q.z:R},{q.w:R}"));
            }
            Debug.Log($"D replay complete: {total:F4} m, {steps} steps, {frame} frames, FOV {camera.fieldOfView}");
            if (frame != 900) throw new InvalidDataException("Incomplete capture");
        }
        finally
        {
            camera.targetTexture = oldTarget;
            RenderTexture.active = previous;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }
}
