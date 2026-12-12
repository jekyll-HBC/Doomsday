using System;
using System.Collections.Generic;
using GaussianSplatting.Runtime;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampusWorkflowView : MonoBehaviour
{
    [Serializable]
    public sealed class Capture
    {
        public GaussianSplatRenderer renderer;
        public Bounds walkingBounds;
        public Bounds visualBounds;
        public Vector3 facing;
        public Vector3 probe;
    }

    private static readonly int MaskCenter = Shader.PropertyToID("_CampusWorkflowMaskCenter");
    private static readonly int MaskExtent = Shader.PropertyToID("_CampusWorkflowMaskExtent");
    [SerializeField] private Camera view;
    [SerializeField] private NCorridorCaptureView nView;
    [SerializeField] private GaussianSplatRenderer[] nCaptures;
    [SerializeField] private Renderer[] campusRenderers;
    [SerializeField] private Shader campusMaskedSurface;
    [SerializeField] private Capture[] otherCaptures;

    private readonly Dictionary<Material, Material> maskedMaterials = new Dictionary<Material, Material>();
    private bool showCaptures;
    private string visibleCapture;

    public bool KnownCapturesReady => nView != null && nView.CapturesReady;
    public IReadOnlyList<Capture> CapturePatches => otherCaptures;
    public string VisibleCapture => visibleCapture;

    public void Configure(Camera camera, NCorridorCaptureView corridorView, GaussianSplatRenderer[] corridorCaptures,
        Renderer[] modelSurfaces, Shader maskShader, Capture[] additions)
    {
        view = camera;
        nView = corridorView;
        nCaptures = corridorCaptures;
        campusRenderers = modelSurfaces;
        campusMaskedSurface = maskShader;
        otherCaptures = additions;
    }

    private void Start()
    {
        foreach (var renderer in campusRenderers)
        {
            var materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (campusMaskedSurface == null || !campusMaskedSurface.isSupported || material == null ||
                    material.shader.name != "Campus/SketchUp Surface")
                    continue;
                if (!maskedMaterials.TryGetValue(material, out var variant))
                {
                    variant = new Material(material) { shader = campusMaskedSurface };
                    maskedMaterials.Add(material, variant);
                }
                materials[i] = variant;
                changed = true;
            }
            if (changed)
                renderer.sharedMaterials = materials;
        }
        Refresh();
    }

    private void LateUpdate()
    {
        if (Input.GetKeyDown(KeyCode.V))
            showCaptures = !showCaptures;
        Refresh();
    }

    public void SetCaptureMode(bool state)
    {
        showCaptures = state;
        Refresh();
    }

    private void Refresh()
    {
        Vector3 position = transform.position;
        bool withinN = position.x >= -87f && position.x <= -18f && position.z >= -12f && position.z <= 23f;
        bool showN = showCaptures && withinN && nView.CapturesReady;
        if (showN)
        {
            nView.Refresh();
            showN = Array.Exists(nCaptures, capture => capture.m_OpacityScale > 0.005f);
        }
        if (!showN)
            foreach (var capture in nCaptures)
                capture.m_OpacityScale = 0;

        var nBounds = new Bounds(position + Vector3.up * 8f, new Vector3(33f, 26f, 33f));
        bool showAny = showN;
        Bounds mask = nBounds;
        visibleCapture = showN ? "N Building" : null;
        Vector3 facing = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        foreach (var patch in otherCaptures)
        {
            bool visible = showCaptures && !showAny && patch.renderer.HasValidRenderSetup &&
                           patch.walkingBounds.Contains(position) && Vector3.Dot(patch.facing, facing) > 0.25f;
            patch.renderer.m_OpacityScale = visible ? 1 : 0;
            if (!visible)
                continue;
            showAny = true;
            mask = patch.visualBounds;
            visibleCapture = patch.renderer.name;
        }

        Shader.SetGlobalVector(MaskCenter, mask.center);
        Shader.SetGlobalVector(MaskExtent, showAny ? mask.extents : Vector3.zero);
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(12, 12, 327, 46), GUIContent.none);
        GUI.Label(new Rect(22, 16, 310, 20), "Click to look  |  WASD to walk  |  R to restart");
        string mode = visibleCapture ?? (showCaptures ? "Campus mesh (no capture here)" : "Campus mesh");
        GUI.Label(new Rect(22, 35, 310, 20), "V  " + mode);
    }

    private void OnDisable() => Shader.SetGlobalVector(MaskExtent, Vector3.zero);

    private void OnDestroy()
    {
        foreach (var material in maskedMaterials.Values)
            Destroy(material);
    }
}
