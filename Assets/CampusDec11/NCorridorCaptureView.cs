using GaussianSplatting.Runtime;
using UnityEngine;

/// <summary>Displays the capture that covers the player's current part of the N building route.</summary>
[DisallowMultipleComponent]
public sealed class NCorridorCaptureView : MonoBehaviour
{
    [SerializeField] private GaussianSplatRenderer corridor;
    [SerializeField] private GaussianSplatRenderer crossing;
    [SerializeField] private GaussianSplatRenderer exterior;
    [SerializeField] private MeshRenderer[] campusSurfaces;
    [SerializeField] private Camera viewCamera;

    public bool CapturesReady =>
        corridor.HasValidRenderSetup && crossing.HasValidRenderSetup && exterior.HasValidRenderSetup;

    private bool showMesh;
    private bool meshVisible = true;

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.V))
            showMesh = !showMesh;

        Refresh();
    }

    public void Configure(GaussianSplatRenderer first, GaussianSplatRenderer middle,
        GaussianSplatRenderer last, MeshRenderer[] fallback, Camera camera)
    {
        corridor = first;
        crossing = middle;
        exterior = last;
        campusSurfaces = fallback;
        viewCamera = camera;
    }

    public void Refresh()
    {
        float position = transform.position.x;
        // The exterior capture looks back toward N. Use the textured mesh for the uncovered reverse view.
        bool outsideCaptureView = position > -33f && Vector3.Dot(viewCamera.transform.forward,
            new Vector3(-0.68f, 0f, -0.73f)) < 0.10f;
        bool useMesh = showMesh || !CapturesReady || outsideCaptureView;
        if (useMesh != meshVisible)
        {
            foreach (MeshRenderer surface in campusSurfaces)
                surface.enabled = useMesh;
            meshVisible = useMesh;
        }

        float intoCrossing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-59f, -54f, position));
        float intoExterior = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-35f, -29f, position));
        corridor.m_OpacityScale = useMesh ? 0f : 1f - intoCrossing;
        crossing.m_OpacityScale = useMesh ? 0f : intoCrossing * (1f - intoExterior);
        exterior.m_OpacityScale = useMesh ? 0f : intoExterior;
    }
}
