using UnityEngine;

// Built-in perspective camera. F8 switches between the source and the composited image.
[RequireComponent(typeof(Camera)), DisallowMultipleComponent]
public sealed class CampusSSAO : MonoBehaviour
{
    public bool active = true;
    [Range(0.5f, 1f)] public float radius = 0.75f;
    [Range(0f, 3f)] public float intensity = 1.25f;
    const float Bias = 0.012f;
    Camera view;
    Material effect;
    bool addedDepth;
    RenderTextureFormat format;

    void OnEnable()
    {
        view = GetComponent<Camera>();
        var shader = Resources.Load<Shader>("CampusSSAO");
        if (!shader || !shader.isSupported || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth))
        {
            Debug.LogWarning("CampusSSAO disabled: shader or camera depth unsupported.");
            enabled = false;
            return;
        }
        format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf)
            ? RenderTextureFormat.RGHalf : RenderTextureFormat.ARGBHalf;
        effect = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        addedDepth = (view.depthTextureMode & DepthTextureMode.Depth) == 0;
        view.depthTextureMode |= DepthTextureMode.Depth;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F8)) active = !active;
    }

    void OnDisable()
    {
        if (view && addedDepth) view.depthTextureMode &= ~DepthTextureMode.Depth;
        addedDepth = false;
        if (effect) Destroy(effect);
        effect = null;
    }

#if UNITY_EDITOR
    bool reported;
#endif
    void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
#if UNITY_EDITOR
        if (Application.isBatchMode && !reported)
        {
            reported = true;
            Debug.Log($"CampusSSAO active={active} radius={radius} strength={intensity} bias={Bias} " +
                      $"depth={view.depthTextureMode} size={source.width}x{source.height} format={format}");
        }
#endif
        if (!effect || !active || intensity <= 0f || view.orthographic)
        {
            Graphics.Blit(source, destination);
            return;
        }

        // Pass the camera projection explicitly: a fullscreen blit uses an orthographic projection.
        var p = view.projectionMatrix;
        effect.SetVector("_Focal", new Vector4(p.m00, p.m11, 1f / p.m00, 1f / p.m11));
        effect.SetVector("_Pixel", new Vector4(1f / source.width, 1f / source.height, source.width, source.height));
        effect.SetFloat("_Radius", Mathf.Clamp(radius, 0.5f, 1f));
        effect.SetFloat("_Strength", intensity);
        effect.SetFloat("_Bias", Bias);

        RenderTexture a = null, b = null;
        try
        {
            a = RenderTexture.GetTemporary(source.width, source.height, 0, format, RenderTextureReadWrite.Linear);
            b = RenderTexture.GetTemporary(source.width, source.height, 0, format, RenderTextureReadWrite.Linear);
            a.filterMode = b.filterMode = FilterMode.Point;
            a.wrapMode = b.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(source, a, effect, 0);
            Graphics.Blit(a, b, effect, 1);
            effect.SetTexture("_Occlusion", b);
            Graphics.Blit(source, destination, effect, 2);
        }
        finally
        {
            effect.SetTexture("_Occlusion", null);
            if (b) RenderTexture.ReleaseTemporary(b);
            if (a) RenderTexture.ReleaseTemporary(a);
        }
    }
}
