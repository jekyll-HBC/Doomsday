using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// One camera, one Play session. Neither navigation nor the campus audit is run.
internal static class DBLowerReview
{
    const string Key = "DBLowerReview.Pending";
    const string Output = "Reconstruction/OutdoorCampus/D-BLower/";

    public static void Start()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only.");
        EditorSceneManager.OpenScene("Assets/OutdoorCampus/OutdoorCampus.unity");
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            SessionState.EraseBool(Key);
            EditorApplication.delayCall += () =>
            {
                try { Capture(); EditorApplication.Exit(0); }
                catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
            };
        };
    }

    static void Capture()
    {
        var root = GameObject.Find("Collision extracted from visible SketchUp faces");
        var mesh = root.GetComponent<MeshFilter>().sharedMesh;
        var surface = root.GetComponent<MeshRenderer>();
        var collider = root.GetComponent<MeshCollider>();
        var adjacent = GameObject.Find("___dwg1_FrontColor").GetComponent<MeshRenderer>();
        if (!Application.isPlaying || !mesh || mesh != collider.sharedMesh ||
            surface.sharedMaterial != adjacent.sharedMaterial || !surface.enabled || !collider.enabled)
            throw new InvalidOperationException("Shared B paving, collider or adjacent material missing.");
        var camera = Camera.main;
        camera.GetComponentInParent<CampusWalkController>().enabled = false;
        // Recorded World pose from A-Look/Daylight/03-Sky/settings.txt, including skin offset.
        camera.transform.SetPositionAndRotation(new Vector3(-44f, 1.6700f, 81.5f),
            new Quaternion(.025955f, -.668093f, .023330f, .743259f).normalized);
        camera.fieldOfView = 58;
        camera.aspect = 16f/9;
        camera.nearClipPlane = .08f;
        camera.farClipPlane = 150;
        camera.allowHDR = camera.allowMSAA = false;
        Directory.CreateDirectory(Output);
        var previous = RenderTexture.active;
        var oldTarget = camera.targetTexture;
        var target = new RenderTexture(1280,720,24);
        var image = new Texture2D(1280,720,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture = target;
            int hits = 0;
            foreach (bool after in new[] { false, true })
            {
                surface.enabled = collider.enabled = after;
                Physics.SyncTransforms();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0,0,1280,720),0,0,false);
                File.WriteAllBytes(Output+(after ? "02-b-lower.png" : "02-b-lower-before.png"),image.EncodeToPNG());
                // Test only the interior of the original opening, at 5 cm spacing.
                int samples = 0, misses = 0;
                var a = new Vector3(-62.130005f,1.63f,94.479980f);
                var u = new Vector3(11.51001f,0,-6.45996f);
                var v = new Vector3(-5.97227f,0,-10.63611f);
                for (int i=1; i<264; i++)
                for (int j=1; j<244; j++)
                {
                    var from = a + u*(i/264f) + v*(j/244f);
                    samples++;
                    if (!Physics.Raycast(from,Vector3.down,out var hit,3f))
                        misses++;
                    else if (hit.collider == collider && Mathf.Abs(hit.point.y + .0299845f)<.0001f)
                        hits++;
                }
                Debug.Log($"B lower Play={Application.isPlaying} after={after} rays={samples} misses={misses} patchHits={hits} material={surface.sharedMaterial.name} camera={camera.transform.position:F5} rotation={camera.transform.rotation:F6}");
                if (after && (misses != 0 || hits == 0)) throw new InvalidOperationException("B lower probe failed.");
            }
        }
        finally
        {
            surface.enabled = collider.enabled = true;
            RenderTexture.active = previous;
            camera.targetTexture = oldTarget;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
