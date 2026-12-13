using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Only the active OutdoorCampus scene owns the runtime lighting override.
public static class CampusDaylight
{
    const string Campus = "Assets/OutdoorCampus/OutdoorCampus.unity";
    static Action restore;
    static Action<bool> switchLook;
    public static bool Enabled { get; private set; }

    // Same contract as CampusMaterials. The shared clean control can switch each layer independently.
    public static void SetEnabled(bool enabled)
    {
        if (Enabled == enabled) return;
        Enabled = enabled;
        switchLook?.Invoke(enabled);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Start()
    {
        Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-clean") < 0;
        SceneManager.activeSceneChanged -= ChangeScene;
        SceneManager.activeSceneChanged += ChangeScene;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayMode;
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayMode;
#endif
        ChangeScene(default, SceneManager.GetActiveScene());
    }

#if UNITY_EDITOR
    static void OnPlayMode(UnityEditor.PlayModeStateChange state)
    {
        if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayMode;
        SceneManager.activeSceneChanged -= ChangeScene;
        ChangeScene(SceneManager.GetActiveScene(), default);
    }
#endif

    static void ChangeScene(Scene previous, Scene active)
    {
        restore?.Invoke();
        restore = null;
        switchLook = null;
        if (!active.IsValid() || active.path != Campus) return;

        int stage = 4;
#if UNITY_EDITOR
        // Preserve the original Toon evidence runs. Daylight audits reuse their camera settings only.
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-daylightStage");
        if (Array.IndexOf(args, "-lookTrial") >= 0 ||
            (Array.IndexOf(args, "-lookReference") >= 0 && index < 0)) return;
        if (Application.isBatchMode && index >= 0 &&
            (index + 1 >= args.Length || !int.TryParse(args[index + 1], out stage) || stage < 1 || stage > 4))
            throw new ArgumentException("Expected -daylightStage 1, 2, 3 or 4");
#endif
        var sun = GameObject.Find("Sun")?.GetComponent<Light>();
        var camera = Camera.main;
        if (!sun || sun.type != LightType.Directional || sun.gameObject.scene != active ||
            !camera || camera.gameObject.scene != active)
        {
            Debug.LogError("CampusDaylight requires the campus Sun and main camera.");
            return;
        }

        var quality = QualitySettings.shadows;
        var resolution = QualitySettings.shadowResolution;
        float distance = QualitySettings.shadowDistance;
        var shadows = sun.shadows;
        float strength = sun.shadowStrength, bias = sun.shadowBias, normalBias = sun.shadowNormalBias;
        var mode = RenderSettings.ambientMode;
        var sky = RenderSettings.ambientSkyColor;
        var equator = RenderSettings.ambientEquatorColor;
        var ground = RenderSettings.ambientGroundColor;
        var oldSkybox = RenderSettings.skybox;
        var flags = camera.clearFlags;
        Material skybox = null;
        CampusSSAO contact = null;
        MeshRenderer paving = null;
        MaterialPropertyBlock saved = null;
        bool tinted = false;

        // D installs its mesh at runtime. Resolve it on first render, after all load callbacks.
        void TintPaving(Camera current)
        {
            if (current != camera || !Enabled || tinted) return;
            var host = GameObject.Find("Collision extracted from visible SketchUp faces");
            if (!host || !host.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                filter.sharedMesh.name != "B lower paving" || !host.TryGetComponent(out paving)) return;
            saved = new MaterialPropertyBlock();
            paving.GetPropertyBlock(saved);
            var block = new MaterialPropertyBlock();
            paving.GetPropertyBlock(block);
            // Match the lit grey pavers at the edge of the patch. Leave shared FrontColor untouched.
            block.SetColor("_Color", new Color32(165, 163, 161, 255));
            paving.SetPropertyBlock(block);
            tinted = true;
            Camera.onPreCull -= TintPaving;
        }

        void ResetLighting()
        {
            Camera.onPreCull -= TintPaving;
            if (tinted && paving)
            {
                paving.SetPropertyBlock(saved.isEmpty ? null : saved);
                tinted = false;
            }
            if (contact) contact.enabled = false;
            QualitySettings.shadows = quality;
            QualitySettings.shadowResolution = resolution;
            QualitySettings.shadowDistance = distance;
            if (sun)
            {
                sun.shadows = shadows;
                sun.shadowStrength = strength;
                sun.shadowBias = bias;
                sun.shadowNormalBias = normalBias;
            }
            if (camera) camera.clearFlags = flags;
            if (SceneManager.GetActiveScene() == active)
            {
                RenderSettings.ambientMode = mode;
                RenderSettings.ambientSkyColor = sky;
                RenderSettings.ambientEquatorColor = equator;
                RenderSettings.ambientGroundColor = ground;
                RenderSettings.skybox = oldSkybox;
            }
        }

        // A transient sky material keeps the shader in builds without a saved .mat.
        if (stage >= 3)
        {
            var shader = Resources.Load<Shader>("GradientSkybox");
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("CampusDaylight could not load GradientSkybox.");
                return;
            }
            skybox = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        // Attach only to the player camera. Earlier audit stages remain independent.
        if (stage >= 4 && !camera.TryGetComponent<CampusSSAO>(out _))
        {
            contact = camera.gameObject.AddComponent<CampusSSAO>();
            contact.hideFlags = HideFlags.DontSave;
#if UNITY_EDITOR
            if (Application.isBatchMode && Array.IndexOf(args, "-ssaoOff") >= 0)
                contact.active = false;
#endif
        }

        switchLook = enabled =>
        {
            if (!enabled) { ResetLighting(); return; }
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 65f;
            QualitySettings.shadowResolution = ShadowResolution.High;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.68f;
            sun.shadowBias = 0.045f;
            sun.shadowNormalBias = 0.22f;
            if (stage >= 2)
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.62f, 0.62f, 0.62f);
                RenderSettings.ambientEquatorColor = new Color(0.54f, 0.54f, 0.54f);
                RenderSettings.ambientGroundColor = new Color(0.40f, 0.40f, 0.40f);
            }
            if (skybox)
            {
                RenderSettings.skybox = skybox;
                camera.clearFlags = CameraClearFlags.Skybox;
            }
            if (contact) contact.enabled = true;
            if (stage >= 4) Camera.onPreCull += TintPaving;
        };
        restore = () =>
        {
            ResetLighting();
            if (contact) UnityEngine.Object.Destroy(contact);
            if (skybox) UnityEngine.Object.Destroy(skybox);
        };
        switchLook(Enabled);

#if UNITY_EDITOR
        if (index >= 0)
        {
            Debug.Log($"Daylight {stage} {sun.shadows} {sun.shadowStrength} {sun.shadowBias} " +
                $"{sun.shadowNormalBias} {QualitySettings.shadowDistance}m {QualitySettings.shadowResolution} " +
                $"{RenderSettings.ambientMode} {RenderSettings.ambientSkyColor} " +
                $"{RenderSettings.ambientEquatorColor} {RenderSettings.ambientGroundColor} " +
                $"clear={camera.clearFlags} sky={RenderSettings.skybox?.shader.name}");
        }
#endif
    }
}
