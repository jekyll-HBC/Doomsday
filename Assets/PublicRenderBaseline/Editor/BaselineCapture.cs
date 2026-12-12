using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DoomsdayMUST.PublicRender
{
    internal static class BaselineCapture
    {
        private const string Menu = "Doomsday MUST/Public Render/";
        internal static readonly Color ClearColor = new Color(0.68f, 0.73f, 0.77f);
        private const int Width = 1280;
        private const int Height = 720;

        [MenuItem(Menu + "Show Legacy")]
        private static void ShowLegacy() => Apply(FindComparison(), false);

        [MenuItem(Menu + "Show Baseline")]
        private static void ShowBaseline() => Apply(FindComparison(), true);

        [MenuItem(Menu + "Capture A-B")]
        private static void CaptureFromMenu()
        {
            var comparison = FindComparison();
            var folder = EditorUtility.OpenFolderPanel("Save Unity camera renders", "", "");
            if (!string.IsNullOrEmpty(folder))
                Capture(comparison, folder);
        }

        [MenuItem(Menu + "View N Road")]
        private static void ViewRoad() => View(0);

        [MenuItem(Menu + "View B Covered")]
        private static void ViewCovered() => View(1);

        [MenuItem(Menu + "View Rocket Glass")]
        private static void ViewGlass() => View(2);

        private static void View(int index)
        {
            var cameras = FindComparison().cameras;
            for (int i = 0; i < cameras.Length; i++)
                cameras[i].enabled = i == index;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static BaselineComparison FindComparison()
        {
            var comparison = UnityEngine.Object.FindObjectOfType<BaselineComparison>();
            if (comparison == null)
                throw new InvalidOperationException("Open PublicRenderBaseline.unity first.");
            return comparison;
        }

        internal static void Apply(BaselineComparison comparison, bool baseline)
        {
            foreach (var surface in comparison.surfaces)
                surface.renderer.sharedMaterial = baseline ? surface.baseline : surface.legacy;
            if (comparison.testPavement != null)
                comparison.testPavement.SetActive(baseline);
            var light = comparison.sun;
            light.color = Color.white;
            light.intensity = baseline ? 0.88f : 1.18f;
            light.shadows = baseline ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.68f;
            light.shadowBias = 0.045f;
            light.shadowNormalBias = 0.22f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = baseline ? Neutral(0.62f) : new Color(0.58f, 0.60f, 0.64f);
            RenderSettings.ambientEquatorColor = baseline ? Neutral(0.54f) : new Color(0.40f, 0.42f, 0.46f);
            RenderSettings.ambientGroundColor = baseline ? Neutral(0.40f) : new Color(0.23f, 0.22f, 0.20f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.defaultReflectionMode = baseline ? DefaultReflectionMode.Custom : DefaultReflectionMode.Skybox;
            RenderSettings.customReflection = baseline ? comparison.reflection : null;
            RenderSettings.reflectionIntensity = baseline ? 0.75f : 1f;
            RenderSettings.fog = false;
        }

        internal static void Capture(BaselineComparison comparison, string folder)
        {
            Directory.CreateDirectory(folder);
            var oldShadows = QualitySettings.shadows;
            var oldDistance = QualitySettings.shadowDistance;
            var oldResolution = QualitySettings.shadowResolution;
            try
            {
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowDistance = 65;
                QualitySettings.shadowResolution = ShadowResolution.High;
                foreach (var baseline in new[] { false, true })
                {
                    Apply(comparison, baseline);
                    var suffix = baseline ? "-after.png" : "-before.png";
                    foreach (var camera in comparison.cameras)
                        SaveFrame(camera, Path.Combine(folder, camera.name + suffix));
                }
            }
            finally
            {
                QualitySettings.shadows = oldShadows;
                QualitySettings.shadowDistance = oldDistance;
                QualitySettings.shadowResolution = oldResolution;
                Apply(comparison, true);
            }
        }

        internal static void SaveFrame(Camera camera, string path)
        {
            var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var readback = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                File.WriteAllBytes(path, readback.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(readback);
            }
        }

        private static Color Neutral(float level) => new Color(level, level, level);
    }
}

