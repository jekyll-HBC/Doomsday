using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class Dec11CampusReviewBuild
{
    public const string ScenePath = "Assets/CampusDec11/CampusReview.unity";
    private const string Streaming = "Assets/StreamingAssets";
    private const string AssetFolder = "CampusDec11";
    private const string Runs = "Reconstruction/Runs";
    private const string Output = "Builds/Dec11CampusPreview/DoomsdayCampusPreview.exe";

    public static void CreateScene()
    {
        string corridorOriginals = CorridorFrames();
        var catalog = new[]
        {
            CreateArea("N 座连廊", "0001 · 06:18–07:02", "NCorridor", "Dec11NCorridor",
                Frames(16, 31, 46, 61), corridorOriginals),
            CreateArea("B 座入口", "0001 · 00:42–01:20", "BEntrance", "Dec11BEntrance", Frames(11, 31, 51, 57)),
            CreateArea("N 座外侧", "0002 · 00:22–01:10", "NExterior", "Dec11NExterior/Brush1800", Frames(11, 31, 51, 71)),
            CreateArea("J / R 通道", "0540 · 04:50–05:32", "JRPassage", "Dec11JRPassage/Brush1800", Frames(11, 31, 51, 61)),
            CreateArea("R 座黄边台阶", "0541 · 06:28–06:47", "RSteps", "Dec11RStepsApproach/Brush1800", Frames(1, 11, 21, 28)),
            CreateArea("火箭广场", "0006 · 00:01–00:49  /  0542 · 04:43–05:28", "RocketPlaza", "Dec11RocketPlaza",
                new[] { "Pocket4P_0006/frame_0002.jpg", "Pocket3_0542/frame_0011.jpg",
                        "Pocket4P_0006/frame_0012.jpg", "Pocket4P_0006/frame_0022.jpg" }),
            CreateArea("TIS 外侧", "0003 · 01:21–02:07", "TISExterior", "Dec11TISExterior/Brush1800", Frames(11, 31, 51, 61)),
            CreateArea("球场围栏外道", "0004 · 01:08–01:52", "CourtPath", "Dec11CourtPath/Brush1800", Frames(11, 31, 51, 61))
        };

        AssetDatabase.Refresh();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("Campus review");
        var controller = root.AddComponent<CampusReview>();

        var backdrop = new GameObject("Interface background").AddComponent<Camera>();
        backdrop.transform.SetParent(root.transform);
        backdrop.clearFlags = CameraClearFlags.SolidColor;
        backdrop.backgroundColor = new Color32(12, 19, 24, 255);
        backdrop.cullingMask = 0;
        backdrop.depth = -10f;

        var camera = new GameObject("Recorded viewpoints").AddComponent<Camera>();
        camera.transform.SetParent(root.transform);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(81, 100, 111, 255);
        camera.nearClipPlane = 0.025f;
        camera.farClipPlane = 512f;

        var splats = new GameObject("Selected 3DGS").AddComponent<GaussianSplatRenderer>();
        splats.transform.SetParent(root.transform);
        splats.transform.localScale = new Vector3(1f, -1f, 1f);
        new GameObject("Gaussian rendering options").AddComponent<GaussianSplatRenderingOptions>().transform.SetParent(root.transform);

        controller.SetSceneAssets(backdrop, camera, splats, catalog);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException("Failed to save campus review scene.");
        Debug.Log($"Saved {ScenePath} with {catalog.Length} reconstructed areas.");
    }

    public static void CreatePlayer()
    {
        CreateScene();
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        var defaults = PlayerSettings.fullScreenMode;
        var defaultWidth = PlayerSettings.defaultScreenWidth;
        var defaultHeight = PlayerSettings.defaultScreenHeight;
        BuildReport report;
        try
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 800;
            report = BuildPipeline.BuildPlayer(new[] { ScenePath, CampusReview.WalkScene },
                Output, BuildTarget.StandaloneWindows64, BuildOptions.None);
        }
        finally
        {
            PlayerSettings.fullScreenMode = defaults;
            PlayerSettings.defaultScreenWidth = defaultWidth;
            PlayerSettings.defaultScreenHeight = defaultHeight;
        }
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Windows viewer build failed: " + report.summary.result);
        Debug.Log($"Windows viewer saved at {Output} ({report.summary.totalSize:N0} bytes)");
    }

    private static CampusReview.Area CreateArea(string name, string source, string assetName, string run,
                                                string[] frames, string originals = null)
    {
        string folder = Path.Combine(Runs, run);
        string cameraText = Path.Combine(folder, "CameraText");
        var cameraFovs = new Dictionary<string, float>();
        foreach (string line in File.ReadLines(Path.Combine(cameraText, "cameras.txt")))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal))
                continue;
            var fields = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (fields[1] != "PINHOLE")
                throw new InvalidDataException("Preview expects a COLMAP undistorted PINHOLE model.");
            cameraFovs.Add(fields[0], 2f * Mathf.Atan(Value(fields[3]) / (2f * Value(fields[5]))) * Mathf.Rad2Deg);
        }

        string path = $"{AssetFolder}/{assetName}.ply";
        if (originals == null)
            File.Copy(Path.Combine(folder, "Export", "scene.ply"), Path.Combine(Streaming, path), true);
        originals ??= Path.Combine(folder, "TrainingData", "images");
        string photos = $"{AssetFolder}/ReviewFrames/{assetName}";
        Directory.CreateDirectory(Path.Combine(Streaming, photos));
        var selected = new Dictionary<string, CampusReview.Viewpoint>();
        using (var images = File.OpenText(Path.Combine(cameraText, "images.txt")))
        {
            string line;
            while ((line = images.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                var fields = line.Split((char[])null, 10, StringSplitOptions.RemoveEmptyEntries);
                images.ReadLine(); // COLMAP's observations follow every pose, even when empty.
                string frame = fields[9].Replace('\\', '/').Trim();
                int index = Array.IndexOf(frames, frame);
                if (index < 0)
                    continue;
                var rotation = Quaternion.Inverse(new Quaternion(Value(fields[2]), Value(fields[3]),
                                                                  Value(fields[4]), Value(fields[1])));
                var center = rotation * new Vector3(-Value(fields[5]), -Value(fields[6]), -Value(fields[7]));
                string photo = $"{photos}/view-{index + 1}.jpg";
                File.Copy(Path.Combine(originals, frame), Path.Combine(Streaming, photo), true);
                selected.Add(frame, new CampusReview.Viewpoint
                {
                    position = MirrorY(center),
                    rotation = Quaternion.LookRotation(MirrorY(rotation * Vector3.forward), MirrorY(rotation * Vector3.down)),
                    verticalFov = cameraFovs[fields[8]],
                    photograph = photo
                });
            }
        }
        return new CampusReview.Area
        {
            name = name,
            source = source,
            splat = path,
            viewpoints = Array.ConvertAll(frames, frame => selected[frame])
        };
    }

    private static string CorridorFrames()
    {
        string[] args = Environment.GetCommandLineArgs();
        int offset = Array.IndexOf(args, "-corridor-images");
        if (offset >= 0 && offset + 1 < args.Length)
            return args[offset + 1];
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(profile, ".codex/visualizations/2026/12/10/01a2601f-a453-7163-bf40-cd202c47da29",
            "dec11-video-review/probe-Corridor-0618/TrainingData/images");
    }

    private static string[] Frames(params int[] indexes) => Array.ConvertAll(indexes, index => $"frame_{index:D4}.jpg");

    private static float Value(string value) => float.Parse(value, CultureInfo.InvariantCulture);

    private static Vector3 MirrorY(Vector3 value) => new Vector3(value.x, -value.y, value.z);
}
