using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Only the active OutdoorCampus scene owns the runtime lighting override.
internal static class CampusDaylight
{
    const string Campus = "Assets/OutdoorCampus/OutdoorCampus.unity";
    static Action restore;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Start()
    {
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
        restore = () =>
        {
            if (contact)
            {
                contact.enabled = false;
                UnityEngine.Object.Destroy(contact);
            }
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
            if (skybox) UnityEngine.Object.Destroy(skybox);
        };

        // 1. ReferenceDaylight shadow settings. Keep the original sun direction, tint and intensity.
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = 65f;
        QualitySettings.shadowResolution = ShadowResolution.High;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.68f;
        sun.shadowBias = 0.045f;
        sun.shadowNormalBias = 0.22f;

        // 2. Match BaselineCapture.Neutral without changing the reflection or fog settings.
        if (stage >= 2)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.62f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.54f, 0.54f, 0.54f);
            RenderSettings.ambientGroundColor = new Color(0.40f, 0.40f, 0.40f);
        }

        // 3. A transient sky material keeps the shader in builds without a saved .mat.
        if (stage >= 3)
        {
            var shader = Resources.Load<Shader>("GradientSkybox");
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("CampusDaylight could not load GradientSkybox.");
                return;
            }
            skybox = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            RenderSettings.skybox = skybox;
            camera.clearFlags = CameraClearFlags.Skybox;
        }

        // 4. Attach only to the player camera. Earlier audit stages remain independent.
        if (stage >= 4 && !camera.TryGetComponent<CampusSSAO>(out _))
        {
            contact = camera.gameObject.AddComponent<CampusSSAO>();
            contact.hideFlags = HideFlags.DontSave;
#if UNITY_EDITOR
            if (Application.isBatchMode && Array.IndexOf(args, "-ssaoOff") >= 0)
                contact.active = false;
#endif
        }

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
