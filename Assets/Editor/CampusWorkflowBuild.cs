using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CampusWorkflowBuild
{
    public const string Workflow = "Reconstruction/CampusWorkflow";
    public const string ScenePath = "Assets/CampusWorkflow/CampusWalk.unity";
    public const string PlayerPath = "Builds/CampusWorkflow/DoomsdayCampus.exe";
    private const string NScene = "Assets/CampusDec11/NConnectedWalk.unity";
    private const string BasePrefab = "Assets/CampusFullBase/FullCampusBase.prefab";
    private const string BaseRoot = "Full campus model";
    private const string SupplementalRoad = "Assets/CampusWorkflow/CampusRoadSupport.obj";
    private const string UnderlayPath = "Assets/CampusWorkflow/PavementUnderlay.mat";

    [Serializable]
    private sealed class Placement
    {
        public string label;
        public string assetId;
        public string plyPath;
        public Vector3 position;
        public Quaternion rotation;
        public float scale;
        public Vector3 walkingCenter;
        public Vector3 walkingSize;
        public Vector3 visualCenter;
        public Vector3 visualSize;
        public Vector3 facing;
        public Vector3 probe;
    }

    [Serializable]
    private sealed class Placements
    {
        public Placement[] captures;
    }

    public static void BuildAndVerify()
    {
        CreateScene();
        CampusWorkflowVerification.Start();
    }

    public static void VerifySavedScene()
    {
        EditorSceneManager.OpenScene(ScenePath);
        CampusWorkflowVerification.Start();
    }

    public static void CreateScene()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefab);
        if (prefab == null)
            throw new FileNotFoundException("Generate the staged campus base prefab first", BasePrefab);
        Scene scene = EditorSceneManager.OpenScene(NScene);
        var baseSource = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        baseSource.name = BaseRoot;
        var roots = scene.GetRootGameObjects().ToDictionary(root => root.name);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/CampusWorkflow/CampusMaskedSurface.shader");
        if (shader == null || ShaderUtil.ShaderHasError(shader))
            throw new InvalidDataException("Campus surface shader did not import cleanly.");
        Material underlay = PavementMaterial();
        AddRoadSupport(scene, baseSource.transform, underlay);
        AddUnderlay(baseSource.transform, roots["Paving and planter collision from capture"].GetComponent<MeshCollider>(), underlay);
        AddUnderlay(baseSource.transform, roots["N crossing local pavement support"].GetComponent<MeshCollider>(), underlay);
        GameObject player = roots["Campus player"];
        var camera = player.GetComponentInChildren<Camera>();
        camera.farClipPlane = 950f;
        camera.nearClipPlane = 0.08f;

        var nView = player.GetComponent<NCorridorCaptureView>();
        nView.enabled = false;
        var corridor = roots["DJI 0001 capture"].GetComponent<GaussianSplatRenderer>();
        var crossing = roots["N crossing capture"].GetComponent<GaussianSplatRenderer>();
        var exterior = roots["N exterior capture"].GetComponent<GaussianSplatRenderer>();
        var nCaptures = new[] { corridor, crossing, exterior };
        foreach (var capture in nCaptures)
            capture.m_OpacityScale = 0;
        foreach (var renderer in roots["SketchUp ground and buildings"].GetComponentsInChildren<Renderer>(true))
            renderer.enabled = false;
        nView.Configure(corridor, crossing, exterior, Array.Empty<MeshRenderer>(), camera);

        var renderers = baseSource.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0 || baseSource.GetComponentsInChildren<Collider>().Length == 0)
            throw new InvalidOperationException("The staged base needs visible models and physics colliders.");
        var captureView = player.AddComponent<CampusWorkflowView>();
        captureView.Configure(camera, nView, nCaptures, renderers, shader, ImportPlacements(corridor));

        SceneManager.SetActiveScene(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException("Could not save " + ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"Saved {ScenePath}; staged campus renderers {renderers.Length}");
    }

    private static Material PavementMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(UnderlayPath);
        if (material == null)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/CampusDec11/SketchUpSurface.shader");
            material = new Material(shader) { color = new Color(0.41f, 0.42f, 0.42f) };
            AssetDatabase.CreateAsset(material, UnderlayPath);
        }
        return material;
    }

    private static void AddUnderlay(Transform parent, MeshCollider support, Material material)
    {
        var gameObject = new GameObject(support.name + " visual underlay");
        var transform = gameObject.transform;
        transform.SetParent(parent);
        transform.SetPositionAndRotation(support.transform.position - Vector3.up * 0.035f, support.transform.rotation);
        transform.localScale = support.transform.lossyScale;
        gameObject.AddComponent<MeshFilter>().sharedMesh = support.sharedMesh;
        gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static void AddRoadSupport(Scene scene, Transform baseRoot, Material underlay)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(SupplementalRoad);
        if (model == null)
            throw new FileNotFoundException("Prepare the road support extracted from the source OBJ", SupplementalRoad);
        var road = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
        PrefabUtility.UnpackPrefabInstance(road, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        road.name = "Measured SketchUp road support";
        road.transform.SetParent(baseRoot, true);
        foreach (var filter in road.GetComponentsInChildren<MeshFilter>())
        {
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            AddUnderlay(baseRoot, collider, underlay);
            UnityEngine.Object.DestroyImmediate(filter.GetComponent<MeshRenderer>());
            UnityEngine.Object.DestroyImmediate(filter);
        }
    }

    private static CampusWorkflowView.Capture[] ImportPlacements(GaussianSplatRenderer source)
    {
        string manifest = Workflow + "/approved-captures.json";
        if (!File.Exists(manifest))
            return Array.Empty<CampusWorkflowView.Capture>();
        var settings = JsonUtility.FromJson<Placements>(File.ReadAllText(manifest));
        var captures = new List<CampusWorkflowView.Capture>();
        foreach (var placement in settings.captures)
        {
            if (string.IsNullOrWhiteSpace(placement.label) || placement.scale <= 0 ||
                !System.Text.RegularExpressions.Regex.IsMatch(placement.assetId ?? "", @"\A[A-Za-z0-9_-]+\z") ||
                placement.walkingSize.x <= 0 || placement.visualSize.x <= 0 ||
                placement.facing.sqrMagnitude <= 0 || !File.Exists(placement.plyPath))
                throw new InvalidDataException("Invalid capture placement for " + placement.label);
            string relative = "CampusWorkflow/" + placement.assetId + ".ply";
            string target = Path.Combine(Application.streamingAssetsPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(placement.plyPath, target, true);
            var capture = UnityEngine.Object.Instantiate(source);
            capture.name = placement.label;
            capture.m_SourcePath = relative;
            capture.m_OpacityScale = 0;
            capture.transform.SetPositionAndRotation(placement.position, placement.rotation);
            capture.transform.localScale = new Vector3(placement.scale, -placement.scale, placement.scale);
            captures.Add(new CampusWorkflowView.Capture
            {
                renderer = capture,
                walkingBounds = new Bounds(placement.walkingCenter, placement.walkingSize),
                visualBounds = new Bounds(placement.visualCenter, placement.visualSize),
                facing = placement.facing.normalized,
                probe = placement.probe,
            });
        }
        if (captures.Count > 0)
            AssetDatabase.Refresh();
        return captures.ToArray();
    }

    public static void BuildWindowsPlayer()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            throw new FileNotFoundException("Build the campus scene first", ScenePath);
        Directory.CreateDirectory(Path.GetDirectoryName(PlayerPath));
        var fullScreen = PlayerSettings.fullScreenMode;
        int width = PlayerSettings.defaultScreenWidth;
        int height = PlayerSettings.defaultScreenHeight;
        try
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 800;
            BuildReport report = BuildPipeline.BuildPlayer(new[] { ScenePath }, PlayerPath,
                BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            File.WriteAllText(Workflow + "/windows-build.txt",
                $"{PlayerPath}\nUnity {Application.unityVersion}\n{report.summary.totalSize} bytes\n{report.summary.totalTime}\n");
        }
        finally
        {
            PlayerSettings.fullScreenMode = fullScreen;
            PlayerSettings.defaultScreenWidth = width;
            PlayerSettings.defaultScreenHeight = height;
        }
    }
}

internal sealed class CampusWorkflowRoadImport : AssetPostprocessor
{
    private void OnPreprocessModel()
    {
        if (assetPath != "Assets/CampusWorkflow/CampusRoadSupport.obj")
            return;
        var importer = (ModelImporter)assetImporter;
        importer.isReadable = true;
        importer.importNormals = ModelImporterNormals.Calculate;
        importer.importTangents = ModelImporterTangents.None;
        importer.addCollider = false;
    }
}
