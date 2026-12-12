using System;
using System.Collections;
using System.IO;
using GaussianSplatting.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CampusReview : MonoBehaviour
{
    public const string WalkScene = "Assets/CampusDec11/NCorridorWalk.unity";

    [Serializable]
    public sealed class Viewpoint
    {
        public Vector3 position;
        public Quaternion rotation;
        public float verticalFov;
        public string photograph;
    }

    [Serializable]
    public sealed class Area
    {
        public string name;
        public string source;
        public string splat;
        public Viewpoint[] viewpoints;
    }

    [SerializeField] private Camera backdrop;
    [SerializeField] private Camera view;
    [SerializeField] private GaussianSplatRenderer splats;
    [SerializeField] private Area[] areas;

    private static readonly Color Background = new Color32(12, 19, 24, 255);
    private static readonly Color Sidebar = new Color32(21, 31, 37, 255);
    private static readonly Color Panel = new Color32(28, 43, 49, 255);
    private static readonly Color Text = new Color32(241, 245, 242, 255);
    private static readonly Color Muted = new Color32(164, 184, 183, 255);
    private static readonly Color Accent = new Color32(135, 227, 201, 255);

    private RenderTexture renderTarget;
    private Texture2D photograph;
    private Font font;
    private GUIStyle label;
    private GUIStyle button;
    private int areaIndex;
    private int viewpointIndex;
    private bool showOriginal;
    private string photoError;
    private bool changingScene;
    private Scene walkScene;
    private Rect previewRect;
    private Vector2 lookOffset;
    private Vector2 lastMouse;
    private bool looking;
    private bool renderDirty;

#if UNITY_EDITOR
    public void SetSceneAssets(Camera backgroundCamera, Camera previewCamera, GaussianSplatRenderer renderer, Area[] catalog)
    {
        backdrop = backgroundCamera;
        view = previewCamera;
        splats = renderer;
        areas = catalog;
    }
#endif

    private void Start()
    {
        renderTarget = new RenderTexture(1280, 720, 24) { name = "Campus review camera" };
        renderTarget.Create();
        view.targetTexture = renderTarget;
        view.aspect = 16f / 9f;
        view.enabled = false;
        SelectArea(0);
        string[] args = Environment.GetCommandLineArgs();
        int check = Array.IndexOf(args, "-campus-review-check");
        if (check >= 0 && check + 1 < args.Length)
            StartCoroutine(CheckViewer(args[check + 1]));
    }

    private void LateUpdate()
    {
        if (!renderDirty || showOriginal || changingScene || walkScene.isLoaded || !splats.HasValidRenderSetup)
            return;
        view.Render();
        renderDirty = false;
    }

    private void Update()
    {
        if (walkScene.IsValid() && walkScene.isLoaded)
        {
            if (Input.GetKeyDown(KeyCode.F1) && !changingScene)
                StartCoroutine(ReturnFromWalk());
            return;
        }
        if (changingScene)
            return;
        if (Input.GetKeyDown(KeyCode.LeftArrow))
            StepView(-1);
        if (Input.GetKeyDown(KeyCode.RightArrow))
            StepView(1);
        if (Input.GetKeyDown(KeyCode.Tab))
            SelectOriginal(!showOriginal);

        Vector3 mouse = Input.mousePosition;
        var position = new Vector2(mouse.x, Screen.height - mouse.y);
        if (Input.GetMouseButtonDown(0) && previewRect.Contains(position) && !showOriginal)
        {
            looking = true;
            lastMouse = position;
        }
        if (!Input.GetMouseButton(0))
            looking = false;
        if (!looking)
            return;
        lookOffset += (position - lastMouse) * 0.12f;
        lookOffset.x = Mathf.Clamp(lookOffset.x, -25f, 25f);
        lookOffset.y = Mathf.Clamp(lookOffset.y, -15f, 15f);
        lastMouse = position;
        UpdateCamera();
    }

    private void SelectArea(int index)
    {
        areaIndex = index;
        viewpointIndex = 0;
        showOriginal = false;
        looking = false;
        splats.m_SourcePath = areas[index].splat;
        splats.Reload();
        SetViewpoint(0);
    }

    private void StepView(int step)
    {
        int count = areas[areaIndex].viewpoints.Length;
        SetViewpoint((viewpointIndex + step + count) % count);
    }

    private void SetViewpoint(int index)
    {
        viewpointIndex = index;
        lookOffset = Vector2.zero;
        UpdateCamera();
        if (showOriginal)
            LoadPhotograph();
    }

    private void UpdateCamera()
    {
        var pose = areas[areaIndex].viewpoints[viewpointIndex];
        view.fieldOfView = pose.verticalFov;
        view.transform.SetPositionAndRotation(pose.position, pose.rotation * Quaternion.Euler(lookOffset.y, lookOffset.x, 0));
        renderDirty = true;
    }

    private void SelectOriginal(bool original)
    {
        showOriginal = original;
        looking = false;
        lookOffset = Vector2.zero;
        UpdateCamera();
        if (original)
            LoadPhotograph();
    }

    private void LoadPhotograph()
    {
        if (photograph != null)
            Destroy(photograph);
        photograph = new Texture2D(2, 2, TextureFormat.RGB24, false);
        photoError = null;
        try
        {
            var source = areas[areaIndex].viewpoints[viewpointIndex].photograph;
            if (!photograph.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, source))))
                throw new InvalidDataException(source);
        }
        catch (Exception error)
        {
            photoError = "原片读取失败";
            Debug.LogError(error.Message);
        }
    }

    private IEnumerator EnterWalk()
    {
        changingScene = true;
        backdrop.enabled = false;
        splats.gameObject.SetActive(false);
#if UNITY_EDITOR
        if (Application.isEditor)
        {
            walkScene = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                WalkScene, new LoadSceneParameters(LoadSceneMode.Additive));
        }
        else
#endif
        {
            yield return SceneManager.LoadSceneAsync(WalkScene, LoadSceneMode.Additive);
            walkScene = SceneManager.GetSceneByPath(WalkScene);
        }
        SceneManager.SetActiveScene(walkScene);
        changingScene = false;
    }

    private IEnumerator ReturnFromWalk()
    {
        changingScene = true;
        Cursor.lockState = CursorLockMode.None;
        SceneManager.SetActiveScene(gameObject.scene);
        yield return SceneManager.UnloadSceneAsync(walkScene);
        walkScene = default;
        backdrop.enabled = true;
        renderDirty = true;
        splats.gameObject.SetActive(true);
        changingScene = false;
    }

    private void OnGUI()
    {
        EnsureStyles();
        if (changingScene)
            return;
        if (walkScene.IsValid() && walkScene.isLoaded)
        {
            Fill(new Rect(12, 12, 490, 55), Background);
            DrawLabel(new Rect(22, 18, 466, 19), "点击画面后用 WASD 和鼠标移动 · V 切换底模 · R 回起点", 14, Text);
            DrawLabel(new Rect(22, 40, 465, 17), "F1 返回总览 · Esc 释放鼠标", 13, Muted);
            return;
        }
        if (areas == null || areas.Length == 0)
            return;

        float rail = Mathf.Clamp(Screen.width * 0.22f, 188f, 292f);
        const float margin = 24f;
        Fill(new Rect(0, 0, Screen.width, Screen.height), Background);
        Fill(new Rect(0, 0, rail, Screen.height), Sidebar);
        DrawLabel(new Rect(margin, 23, rail - 2 * margin, 35), "校园实拍预览", 26, Text, true);
        DrawLabel(new Rect(margin, 61, rail - 2 * margin, 21), "Doomsday MUST", 14, Muted);
        float row = Mathf.Clamp((Screen.height - 155f) / areas.Length, 50f, 67f);
        for (int i = 0; i < areas.Length; i++)
        {
            var card = new Rect(14, 105 + i * row, rail - 28, row - 6);
            bool selected = areaIndex == i;
            Fill(card, selected ? Panel : Sidebar);
            if (selected)
                Fill(new Rect(card.x, card.y, 3, card.height), Accent);
            DrawLabel(new Rect(card.x + 13, card.y + 5, card.width - 22, 23), areas[i].name, 17, selected ? Accent : Text, selected);
            DrawLabel(new Rect(card.x + 13, card.y + 28, card.width - 22, 18), i == 0 ? "定点预览 · 可步行" : "定点预览", 13, Muted);
            if (GUI.Button(card, GUIContent.none, GUIStyle.none) && !selected)
                SelectArea(i);
        }

        float x = rail + margin;
        float width = Screen.width - x - margin;
        DrawLabel(new Rect(x, 22, width, 38), areas[areaIndex].name, 28, Text, true);
        DrawLabel(new Rect(x, 63, width, 20), areas[areaIndex].source, 14, Muted);
        if (areaIndex == 0 && DrawButton(new Rect(Screen.width - margin - 170, 37, 170, 39), "进入 N 座步行", true))
            StartCoroutine(EnterWalk());
        float imageHeight = Mathf.Min(width * 9f / 16f, Mathf.Max(140f, Screen.height - 205f));
        float imageWidth = imageHeight * 16f / 9f;
        previewRect = new Rect(x + (width - imageWidth) * 0.5f, 105, imageWidth, imageHeight);
        Fill(previewRect, Sidebar);
        Texture image = showOriginal ? photograph : renderTarget;
        bool ready = showOriginal ? photograph != null && photoError == null : splats.HasValidRenderSetup;
        if (image != null && ready)
            GUI.DrawTexture(previewRect, image, ScaleMode.ScaleToFit, false);
        else
        {
            string message = showOriginal ? photoError : string.IsNullOrEmpty(splats.loadError) ? "正在加载 3DGS…" : "3DGS 加载失败";
            DrawLabel(new Rect(previewRect.x + 20, previewRect.center.y - 12, previewRect.width - 40, 24), message, 17, Text);
        }

        float y = previewRect.yMax + 14;
        if (DrawButton(new Rect(x, y, 86, 35), "← 上一机位", false))
            StepView(-1);
        DrawLabel(new Rect(x + 98, y + 7, 99, 22), $"机位 {viewpointIndex + 1} / {areas[areaIndex].viewpoints.Length}", 15, Text);
        if (DrawButton(new Rect(x + 194, y, 86, 35), "下一机位 →", false))
            StepView(1);
        if (DrawButton(new Rect(x + width - 133, y, 133, 35), showOriginal ? "切回 3DGS" : "查看同机位原片", true))
            SelectOriginal(!showOriginal);
        DrawLabel(new Rect(x, y + 46, width, 20),
            showOriginal ? "去畸变原片 · Tab 切回 3DGS" : "3DGS · 拖动环视 · ← → 切换机位 · Tab 对照原片", 14, Muted);
    }

    private void EnsureStyles()
    {
        if (label != null)
            return;
        font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Arial" }, 18);
        label = new GUIStyle(GUI.skin.label) { font = font, padding = new RectOffset(), clipping = TextClipping.Clip };
        button = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold };
    }

    private static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    private void DrawLabel(Rect rect, string text, int size, Color color, bool bold = false)
    {
        label.fontSize = size;
        label.normal.textColor = color;
        label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        GUI.Label(rect, text, label);
    }

    private bool DrawButton(Rect rect, string text, bool primary)
    {
        bool hover = rect.Contains(Event.current.mousePosition);
        Fill(rect, primary ? Accent : hover ? new Color32(43, 65, 68, 255) : Panel);
        button.normal.textColor = primary ? Background : Text;
        button.hover.textColor = button.active.textColor = button.normal.textColor;
        return GUI.Button(rect, text, button);
    }

    private void OnDestroy()
    {
        if (renderTarget != null)
        {
            renderTarget.Release();
            Destroy(renderTarget);
        }
        if (photograph != null)
            Destroy(photograph);
        if (font != null)
            Destroy(font);
    }

    private IEnumerator CheckViewer(string output)
    {
        Directory.CreateDirectory(output);
        using (var report = new StreamWriter(Path.Combine(output, "viewer-check.txt")))
        {
            report.WriteLine($"Unity {Application.unityVersion} · {SystemInfo.graphicsDeviceType}");
            for (int i = 0; i < areas.Length; i++)
            {
                SelectArea(i);
                float deadline = Time.realtimeSinceStartup + 12f;
                while (!splats.HasValidRenderSetup && string.IsNullOrEmpty(splats.loadError) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (!splats.HasValidRenderSetup)
                {
                    report.WriteLine($"{areas[i].name} failed: {splats.loadError}");
                    Application.Quit(1);
                    yield break;
                }
                for (int index = 0; index < areas[i].viewpoints.Length; index++)
                {
                    SetViewpoint(index);
                    SelectOriginal(true);
                    if (photoError != null || photograph.width < 500)
                    {
                        report.WriteLine($"{areas[i].name} photograph {index + 1} failed");
                        Application.Quit(1);
                        yield break;
                    }
                    SelectOriginal(false);
                }
                SetViewpoint(1);
                view.Render();
                yield return new WaitForEndOfFrame();
                var buffer = new Texture2D(renderTarget.width, renderTarget.height, TextureFormat.RGB24, false);
                var old = RenderTexture.active;
                RenderTexture.active = renderTarget;
                buffer.ReadPixels(new Rect(0, 0, buffer.width, buffer.height), 0, 0);
                RenderTexture.active = old;
                var pixels = buffer.GetPixels32();
                Color32 first = pixels[0];
                int variedPixels = 0;
                foreach (var pixel in pixels)
                    if (Mathf.Abs(pixel.r - first.r) + Mathf.Abs(pixel.g - first.g) + Mathf.Abs(pixel.b - first.b) > 24)
                        variedPixels++;
                File.WriteAllBytes(Path.Combine(output, $"area-{i + 1}.png"), buffer.EncodeToPNG());
                Destroy(buffer);
                report.WriteLine($"{areas[i].name} · {splats.splatCount:N0} splats · {areas[i].viewpoints.Length} originals · {variedPixels:N0} varied pixels");
                if (variedPixels < 10000)
                {
                    Application.Quit(1);
                    yield break;
                }
            }
            SelectArea(0);
            yield return EnterWalk();
            var player = FindObjectOfType<CampusWalkController>();
            var walkSplats = FindObjectOfType<GaussianSplatRenderer>();
            float walkDeadline = Time.realtimeSinceStartup + 12f;
            while (walkSplats != null && walkSplats.isLoading && Time.realtimeSinceStartup < walkDeadline)
                yield return null;
            if (player == null || !walkScene.isLoaded || walkSplats == null || !walkSplats.HasValidRenderSetup)
            {
                report.WriteLine("Walking scene failed");
                Application.Quit(1);
                yield break;
            }
            yield return ReturnFromWalk();
            report.WriteLine($"Walking scene and return · active scene {SceneManager.GetActiveScene().name}");
        }
        Application.Quit(0);
    }
}
