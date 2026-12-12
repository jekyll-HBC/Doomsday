using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Packages the full SketchUp campus export in the established project metre coordinates.</summary>
public static class FullCampusBaseBuild
{
    public const string AssetFolder = "Assets/CampusFullBase";
    public const string ModelPrefabPath = AssetFolder + "/FullCampusBase.prefab";
    public const string ScenePath = AssetFolder + "/FullCampusBase.unity";
    private const string SourceFolder = AssetFolder + "/Source";
    private const string ReportFolder = "Reconstruction/CampusWorkflow/Base";
    private const string Palette = AssetFolder + "/SketchUpMaterials.asset";
    private static readonly Vector3 OriginOffset = new Vector3(1080f, 0, -2240f);
    private static readonly Vector3 ExpectedMin = new Vector3(-282.48f, -3.47257f, -584.42f);
    private static readonly Vector3 ExpectedMax = new Vector3(869.141f, 48.6038f, 255.48f);

    [MenuItem("Doomsday MUST/Build full campus base")]
    public static void Build()
    {
        Directory.CreateDirectory(ReportFolder);
        var colliderImporter = (ModelImporter)AssetImporter.GetAtPath(SourceFolder + "/Campus_Collider.fbx");
        if (!colliderImporter.isReadable)
        {
            colliderImporter.isReadable = true;
            colliderImporter.SaveAndReimport();
        }
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("Full campus model");
        var visuals = InstantiateModel("Campus_All", "SketchUp visuals", root.transform);
        var bounds = OrientVisuals(visuals);
        var colliders = InstantiateModel("Campus_Collider", "SketchUp collision", root.transform);
        colliders.transform.SetPositionAndRotation(visuals.transform.position, visuals.transform.rotation);
        colliders.transform.localScale = visuals.transform.localScale;
        var colliderBounds = GeometryBounds(colliders);

        var materials = BuildPalette();
        var materialLabels = materials.Keys.OrderByDescending(name => name.Length).ToArray();
        var renderers = visuals.GetComponentsInChildren<MeshRenderer>(true);
        var textures = new HashSet<Texture>();
        var unmatchedMaterials = new HashSet<string>();
        foreach (var renderer in renderers)
        {
            var assigned = renderer.sharedMaterials;
            for (int i = 0; i < assigned.Length; i++)
            {
                string originalName = assigned[i] == null ? "" : assigned[i].name;
                if (!materials.TryGetValue(originalName, out var material))
                {
                    // The FBX exporter labels nodes Group_Material. A few nodes import with a
                    // default material when Unity skips all or part of a source polygon.
                    string sourceName = materialLabels.FirstOrDefault(name => renderer.name.EndsWith("_" + name, StringComparison.Ordinal));
                    if (sourceName == null)
                    {
                        unmatchedMaterials.Add($"{renderer.name} ({originalName})");
                        continue;
                    }
                    material = materials[sourceName];
                }
                assigned[i] = material;
                if (material.mainTexture != null) textures.Add(material.mainTexture);
            }
            renderer.sharedMaterials = assigned;
        }

        int totalColliders = 0;
        foreach (var filter in colliders.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.sharedMesh.vertexCount < 3) continue;
            var mesh = filter.sharedMesh;
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            totalColliders++;
            ObjectDestroy(filter.GetComponent<MeshRenderer>());
            ObjectDestroy(filter);
        }

        int texturesInSource = Directory.EnumerateFiles(Path.Combine(SourceFolder, "Campus_All"))
            .Count(path => new[] { ".jpg", ".png" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));
        if (renderers.Length < 550 || totalColliders != 114 || texturesInSource != 92 ||
            textures.Count != texturesInSource || unmatchedMaterials.Count > 0)
        {
            throw new InvalidOperationException($"Incomplete base. Renderers={renderers.Length}, colliders={totalColliders}, " +
                $"textures={textures.Count}/{texturesInSource}, unmatched materials={string.Join(", ", unmatchedMaterials)}");
        }

        var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(root, ModelPrefabPath, InteractionMode.AutomatedAction);
        if (prefab == null) throw new InvalidOperationException($"Could not save {ModelPrefabPath}.");
        AddSceneReviewCamera(bounds);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException($"Could not save {ScenePath}.");
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        WriteDiagnostics(bounds, colliderBounds, visuals, renderers, totalColliders, textures.Count);
        Debug.Log($"Full campus import verified, see {ReportFolder}/base-verification.txt");
    }

    private static GameObject InstantiateModel(string name, string label, Transform parent)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceFolder}/{name}.fbx");
        if (model == null) throw new FileNotFoundException($"Missing imported model {name}.");
        var node = new GameObject(label);
        node.transform.SetParent(parent, false);
        var placed = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(placed, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        placed.transform.SetParent(node.transform, false);
        return node;
    }

    private static Bounds GeometryBounds(GameObject model)
    {
        var min = Vector3.one * float.PositiveInfinity;
        var max = Vector3.one * float.NegativeInfinity;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || mesh.vertexCount == 0) continue;
            var vertices = mesh.vertices;
            var placement = filter.transform.localToWorldMatrix;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                foreach (int index in mesh.GetIndices(submesh))
                {
                    var point = placement.MultiplyPoint3x4(vertices[index]);
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }
            }
        }
        if (float.IsInfinity(min.x)) throw new InvalidDataException($"Model {model.name} has no placed vertices.");
        var bounds = new Bounds();
        bounds.SetMinMax(min, max);
        return bounds;
    }

    private static Bounds OrientVisuals(GameObject model)
    {
        var best = float.PositiveInfinity;
        Quaternion rotation = Quaternion.identity;
        Vector3 scale = Vector3.one;
        var native = GeometryBounds(model);
        float nativeMax = Mathf.Max(native.size.x, native.size.y, native.size.z);
        if (nativeMax <= 0) throw new InvalidDataException("Imported model has zero extent.");
        float scaleToMetres = (ExpectedMax.x - ExpectedMin.x) / nativeMax;
        float unitScale = new[] { 0.01f, 1f, 100f }.OrderBy(candidate => Mathf.Abs(candidate - scaleToMetres)).First();
        var directions = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        Debug.Log($"Campus FBX raw bounds {native.min:F3} to {native.max:F3}. Proposed unit factor {unitScale}.");
        model.transform.position = OriginOffset;
        foreach (float sign in new[] { 1f, -1f })
        foreach (var up in directions)
        foreach (var forward in directions)
        {
            if (Vector3.Dot(up, forward) != 0) continue;
            model.transform.rotation = Quaternion.LookRotation(forward, up);
            model.transform.localScale = new Vector3(sign, 1, 1) * unitScale;
            Bounds measured = PlacedBounds(native, model.transform.localToWorldMatrix);
            float error = (measured.min - ExpectedMin).magnitude + (measured.max - ExpectedMax).magnitude;
            if (error >= best) continue;
            best = error;
            rotation = model.transform.rotation;
            scale = model.transform.localScale;
        }
        model.transform.rotation = rotation;
        model.transform.localScale = scale;
        var final = PlacedBounds(native, model.transform.localToWorldMatrix);
        if (best > 0.25f) throw new InvalidDataException($"FBX unit or axis check failed. Best bounds error is {best:F3} m for {final.min:F3} to {final.max:F3}.");
        return final;
    }

    private static Bounds PlacedBounds(Bounds native, Matrix4x4 transform)
    {
        var result = new Bounds(transform.MultiplyPoint3x4(native.min), Vector3.zero);
        foreach (float x in new[] { native.min.x, native.max.x })
        foreach (float y in new[] { native.min.y, native.max.y })
        foreach (float z in new[] { native.min.z, native.max.z })
            result.Encapsulate(transform.MultiplyPoint3x4(new Vector3(x, y, z)));
        return result;
    }

    private static Dictionary<string, Material> BuildPalette()
    {
        var shader = Shader.Find("Campus/SketchUp Surface");
        if (shader == null) throw new InvalidOperationException("Missing the project's SketchUp Surface shader.");
        var palette = AssetDatabase.LoadAssetAtPath<Material>(Palette);
        if (palette == null)
        {
            palette = new Material(shader) { name = "SketchUp palette" };
            AssetDatabase.CreateAsset(palette, Palette);
        }
        var materials = AssetDatabase.LoadAllAssetsAtPath(Palette).OfType<Material>()
            .Where(asset => asset != palette).ToDictionary(asset => asset.name, StringComparer.Ordinal);
        Material material = null;
        foreach (var line in File.ReadLines(SourceFolder + "/Campus_All.mtl"))
        {
            if (line.StartsWith("newmtl ", StringComparison.Ordinal))
            {
                string name = line.Substring(7).Trim().Replace('"', '_').Replace('\\', '_');
                if (!materials.TryGetValue(name, out material))
                {
                    material = new Material(shader) { name = name };
                    AssetDatabase.AddObjectToAsset(material, palette);
                    materials.Add(name, material);
                }
                material.shader = shader;
                material.mainTexture = null;
            }
            else if (material != null && line.StartsWith("Kd ", StringComparison.Ordinal))
            {
                var channels = line.Substring(3).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                material.color = new Color(Channel(channels[0]), Channel(channels[1]), Channel(channels[2]));
                EditorUtility.SetDirty(material);
            }
            else if (material != null && line.StartsWith("map_Kd ", StringComparison.Ordinal))
            {
                string path = SourceFolder + "/" + line.Substring(7).Trim().Replace('\\', '/');
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (material.mainTexture == null) throw new FileNotFoundException($"Missing SketchUp texture {path}.");
                EditorUtility.SetDirty(material);
            }
        }
        return materials;
    }

    private static float Channel(string value) => float.Parse(value, CultureInfo.InvariantCulture);
    private static void ObjectDestroy(UnityEngine.Object value) { if (value != null) UnityEngine.Object.DestroyImmediate(value); }

    private static void AddSceneReviewCamera(Bounds bounds)
    {
        var review = new GameObject("Base review objects");
        var camera = new GameObject("Overview camera").AddComponent<Camera>();
        camera.transform.SetParent(review.transform, true);
        camera.transform.position = bounds.center + new Vector3(450, 1080, -760);
        camera.transform.LookAt(bounds.center);
        camera.orthographic = true;
        camera.orthographicSize = 510;
        camera.farClipPlane = 3000;
        var light = new GameObject("Sun").AddComponent<Light>();
        light.transform.SetParent(review.transform, true);
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(51, -30, 0);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.56f, 0.56f, 0.56f);
    }

    private static void WriteDiagnostics(Bounds bounds, Bounds collisions, GameObject visuals,
        MeshRenderer[] renderers, int colliders, int textures)
    {
        string input = "Reconstruction/Runs/Dec11NConnectedWalk/unity-walk-check.txt";
        using (var report = new StreamWriter(Path.Combine(ReportFolder, "base-verification.txt")))
        {
            report.WriteLine($"Unity {Application.unityVersion}");
            report.WriteLine($"Render bounds {bounds.min:F3} to {bounds.max:F3}");
            report.WriteLine($"Collider bounds {collisions.min:F3} to {collisions.max:F3}");
            report.WriteLine($"Placement position {visuals.transform.position:F3} rotation {visuals.transform.rotation:F4} scale {visuals.transform.localScale:F3}");
            report.WriteLine($"{renderers.Length} renderers, {colliders} mesh colliders, {textures} distinct bound textures.");
            if (!File.Exists(input)) return;
            var matches = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(input), @"\((-?\d+\.\d+), (-?\d+\.\d+), (-?\d+\.\d+)\)");
            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                var position = new Vector3(Channel(match.Groups[1].Value), Channel(match.Groups[2].Value), Channel(match.Groups[3].Value));
                if (Physics.Raycast(position + Vector3.up * 2, Vector3.down, out RaycastHit hit, 5))
                    report.WriteLine($"N ground probe at {position:F3} hit {hit.point:F3}, normal {hit.normal:F3}, {hit.collider.name}.");
                else report.WriteLine($"N ground probe at {position:F3} has no ground within five metres.");
            }
        }
    }
}

internal sealed class FullCampusBaseImport : AssetPostprocessor
{
    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(FullCampusBaseBuild.AssetFolder + "/Source/", StringComparison.Ordinal)) return;
        var importer = (ModelImporter)assetImporter;
        importer.globalScale = 1;
        importer.useFileUnits = true;
        importer.addCollider = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.importBlendShapes = false;
        importer.isReadable = assetPath.EndsWith("Campus_Collider.fbx", StringComparison.Ordinal);
        importer.importNormals = assetPath.EndsWith("Campus_All.fbx", StringComparison.Ordinal)
            ? ModelImporterNormals.Import : ModelImporterNormals.None;
        importer.importTangents = ModelImporterTangents.None;
    }
}
