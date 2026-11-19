using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

/// <summary>
/// Both pans under glass (the ceiling variant). Each pan gets a close-up camera
/// into its own texture, shown as a round bubble that sits on the pan itself,
/// so the last metre before the rim is readable however far the game camera
/// has pulled back. A pan that is off screen has its bubble pinned to the
/// nearest edge. Mode Approach shows a bubble only while a dog is about to
/// reach that pan; Always keeps both on. A dog inside a bubble's view loses
/// his own lens meanwhile (MagnifiyingLens.CoveredDogs), the bubble is his
/// close-up now. Sits next to CeilingStages.
/// </summary>
[DefaultExecutionOrder(60)]
public class PanLenses : MonoBehaviour
{
    public enum Mode { Off, Approach, Always }

    [SerializeField] Mode mode = Mode.Always;
    [Tooltip("No bubbles before this stage is reached (1 = after the first breakthrough). Early on the pans are big enough.")]
    [SerializeField] int appearAfterStage = 1;
    [Tooltip("And not before the run's peak has passed this height, metres above the kitchen pan.")]
    [SerializeField] float appearHeightMeters = 100f;
    [Tooltip("A bubble only while its pan is actually in the picture; a glass on a pan that is not there makes no sense.")]
    [SerializeField] bool onlyWhilePanOnScreen = true;
    [Tooltip("Half the height of the world a window shows, in units. The pan is about 8 wide.")]
    [SerializeField] float lensOrtho = 7f;
    [Tooltip("Window width as a fraction of the screen width.")]
    [SerializeField, Range(0.2f, 0.9f)] float sizeFraction = 0.36f;
    [Tooltip("Window height over width. Taller shows more of the approach.")]
    [SerializeField, Range(0.5f, 2f)] float aspect = 1.1f;
    [Tooltip("Where the pan sits in its bubble: 0 = centre, 0.5 = on the far edge (top pan up, kitchen pan down).")]
    [SerializeField, Range(0f, 0.5f)] float panOffsetFraction = 0.22f;
    [Tooltip("Approach: a bubble shows while a dog would reach its pan within this many seconds.")]
    [SerializeField] float approachSeconds = 1.2f;
    [Tooltip("Approach: a bubble stays this long after the last dog stopped qualifying, so it does not flicker.")]
    [SerializeField] float holdSeconds = 0.5f;
    [Tooltip("Gap kept between a pinned window and the screen edge, as a fraction of the screen width.")]
    [SerializeField] float edgeMarginFraction = 0.02f;
    [Tooltip("The top window never rises above this fraction of the screen height: the score card and height stamp live there.")]
    [SerializeField] float topMarginFraction = 0.16f;
    [SerializeField] int textureSize = 512;

    class Lens
    {
        public Camera cam;
        public RenderTexture rt;
        public VisualElement chrome, view;
        public float lastWanted = float.NegativeInfinity;
        public bool visible;
        public Vector2 centre;   // world centre of the view while visible
        public float hideLo, hideHi;   // world Y range the window covers on screen
    }

    /// <summary>Test hook: when not zero, the pan cameras draw only these layers.</summary>
    public static int DebugCullingMask;
    /// <summary>A dog on his way up is inside the top pan's window: CeilingStages slows time on it.</summary>
    public static bool RisingDogInTopWindow;

    Lens _top, _bottom;
    UIDocument _doc;
    CeilingStages _stages;
    // The sticker look of the HUD cards: ink edge, cream paper, a strip of tape.
    static readonly Color Ink = new Color32(59, 33, 96, 255);
    static readonly Color Paper = new Color32(255, 243, 220, 255);
    static readonly Color Tape = new Color32(255, 200, 60, 215);

    void Start()
    {
        _stages = GetComponent<CeilingStages>() ?? CeilingStages.Instance;
        PanelSettings panel = null;
        foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            if (d.visualTreeAsset != null && d.visualTreeAsset.name == "CrazyPanDogUI") { panel = d.panelSettings; break; }
        if (_stages == null || panel == null || Camera.main == null) { enabled = false; return; }

        var ui = new GameObject("Pan Lenses UI");
        ui.transform.SetParent(transform, false);
        _doc = ui.AddComponent<UIDocument>();
        _doc.panelSettings = panel;
        _doc.sortingOrder = 3;
        var root = _doc.rootVisualElement;
        root.pickingMode = PickingMode.Ignore;
        root.style.position = Position.Absolute;
        root.style.left = 0; root.style.top = 0; root.style.right = 0; root.style.bottom = 0;

        _top = Make("Top Pan Lens", root);
        _bottom = Make("Kitchen Pan Lens", root);
    }

    Lens Make(string name, VisualElement root)
    {
        var l = new Lens();
        l.rt = new RenderTexture(textureSize, Mathf.RoundToInt(textureSize * aspect), 0) { name = name + " view" };
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        l.cam = go.AddComponent<Camera>();
        l.cam.CopyFrom(Camera.main);
        l.cam.orthographic = true;
        l.cam.orthographicSize = lensOrtho;
        l.cam.rect = new Rect(0f, 0f, 1f, 1f);
        l.cam.depth = -2f;
        l.cam.targetTexture = l.rt;
        if (DebugCullingMask == 0) DebugCullingMask = PlayerPrefs.GetInt("PanLensesDebugMask", 0);
        l.cam.cullingMask = DebugCullingMask != 0 ? DebugCullingMask : (1 << 0) | (1 << PlayerController.DogRenderLayer);
        l.cam.enabled = false;

        // A window in the HUD's sticker look: cream paper frame with an ink edge,
        // the view set in it, a strip of tape across the top edge.
        l.chrome = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
        var cs = l.chrome.style;
        cs.position = Position.Absolute;
        cs.borderTopWidth = cs.borderBottomWidth = cs.borderLeftWidth = cs.borderRightWidth = 4;
        cs.borderTopColor = cs.borderBottomColor = cs.borderLeftColor = cs.borderRightColor = Ink;
        cs.backgroundColor = Paper;
        cs.paddingTop = cs.paddingBottom = cs.paddingLeft = cs.paddingRight = 6;
        cs.display = DisplayStyle.None;
        Round(l.chrome, 18);

        l.view = new VisualElement { name = name + " view", pickingMode = PickingMode.Ignore };
        l.view.style.flexGrow = 1;
        l.view.style.overflow = Overflow.Hidden;
        l.view.style.borderTopWidth = l.view.style.borderBottomWidth = l.view.style.borderLeftWidth = l.view.style.borderRightWidth = 2;
        l.view.style.borderTopColor = l.view.style.borderBottomColor = l.view.style.borderLeftColor = l.view.style.borderRightColor = Ink;
        l.view.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(l.rt));
        l.view.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
        Round(l.view, 11);
        l.chrome.Add(l.view);

        var tape = new VisualElement { name = name + " tape", pickingMode = PickingMode.Ignore };
        var ts = tape.style;
        ts.position = Position.Absolute;
        ts.left = Length.Percent(34);
        ts.width = Length.Percent(32);
        ts.top = -12;
        ts.height = 18;
        ts.backgroundColor = Tape;
        ts.rotate = new Rotate(new Angle(-3f, AngleUnit.Degree));
        Round(tape, 3);
        l.chrome.Add(tape);
        root.Add(l.chrome);
        return l;
    }

    static void Round(VisualElement e, float px)
    {
        e.style.borderTopLeftRadius = e.style.borderTopRightRadius =
            e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = px;
    }

    // Around each pan camera's render, the painted sky and the parallax decor
    // (UFOs, rockets: sized to stay constant on screen, so twenty units across
    // at altitude) are switched off and restored right after. Magnified five
    // times they were a wall across the window. World-space UI goes with them.
    readonly List<Renderer> _skyRenderers = new List<Renderer>();
    readonly List<Renderer> _hiddenSky = new List<Renderer>();
    float _nextSkyScan;

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        GameplayEventBus.FallenOffSurface += OnRunEnded;
        GameplayEventBus.FlipHoldStarted += OnRunStarted;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        GameplayEventBus.FallenOffSurface -= OnRunEnded;
        GameplayEventBus.FlipHoldStarted -= OnRunStarted;
        OnEndCameraRendering(default, null);
    }

    bool IsPanCamera(Camera cam) => (_top != null && cam == _top.cam) || (_bottom != null && cam == _bottom.cam);

    void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (!IsPanCamera(cam)) return;
        if (Time.time >= _nextSkyScan)
        {
            _nextSkyScan = Time.time + 1f;
            _skyRenderers.Clear();
            foreach (var p in FindObjectsByType<InfiniteParallaxLayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                _skyRenderers.AddRange(p.GetComponentsInChildren<Renderer>(true));
            if (InfiniteSkyBackdrop.Instance != null)
                _skyRenderers.AddRange(InfiniteSkyBackdrop.Instance.GetComponentsInChildren<Renderer>(true));
            _skyRenderers.AddRange(FindObjectsByType<UIRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        }
        foreach (var r in _skyRenderers)
        {
            if (r == null || !r.enabled) continue;
            r.enabled = false;
            _hiddenSky.Add(r);
        }
    }

    void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != null && !IsPanCamera(cam)) return;
        foreach (var r in _hiddenSky) if (r != null) r.enabled = true;
        _hiddenSky.Clear();
    }

    void LateUpdate()
    {
        if (_top == null || _doc == null) return;
        var root = _doc.rootVisualElement;
        var panel = root != null ? root.panel : null;
        MagnifiyingLens.CoveredDogs.Clear();
        if (panel == null) { Show(_top, false); Show(_bottom, false); return; }
        var layout = panel.visualTree.layout;
        if (float.IsNaN(layout.width) || layout.width <= 0f) return;

        bool run = _stages.RunSeen && CrazyPanDogUIController.GameStarted && mode != Mode.Off
            && _stages.StageIndex >= appearAfterStage
            && GameplayEventBus.PeakHeightAbovePlaySurface >= appearHeightMeters;
        run = run && !_runEnded;
        float contact = _stages.ContactY;
        float panTop = _stages.PanTopY;
        float x = _stages.PanX;
        float halfW = layout.width * sizeFraction * 0.5f;
        float halfH = halfW * aspect;
        float margin = layout.width * edgeMarginFraction;

        // Top pan: the dog rises into it. Kitchen pan: he falls onto it.
        bool topOn = run && !float.IsPositiveInfinity(contact) && OnScreen(x, contact) && Wanted(_top, dog => _stages.SecondsToCeiling(dog));
        bool bottomOn = run && OnScreen(x, panTop) && Wanted(_bottom, dog =>
        {
            float vy = dog.VerticalVelocity;
            if (vy >= 0f) return float.PositiveInfinity;
            return Mathf.Max(0f, dog.ReferenceY - panTop) / -vy;
        });

        // Each window sits on its pan, the pan at the same spot inside the glass
        // as outside it; the top one never above the HUD's band.
        float topMin = halfH + Mathf.Max(margin, layout.height * topMarginFraction);
        Place(_top, topOn, x, contact, +1f, halfW, halfH, topMin, margin, panel, layout);
        Place(_bottom, bottomOn, x, panTop, -1f, halfW, halfH, topMin, margin, panel, layout);

        // Dogs behind a window are shown in it; their own lens and edge tab would only double them.
        RisingDogInTopWindow = false;
        foreach (var dog in _stages.Dogs)
        {
            if (dog == null || dog.HasFallen) continue;
            bool inTop = Behind(_top, dog);
            if (inTop && dog.VerticalVelocity > 0f) RisingDogInTopWindow = true;
            if (inTop || Behind(_bottom, dog)) MagnifiyingLens.CoveredDogs.Add(dog);
        }
    }

    bool _runEnded;
    void OnRunEnded() => _runEnded = true;
    void OnRunStarted() => _runEnded = false;

    bool OnScreen(float wx, float wy)
    {
        if (!onlyWhilePanOnScreen) return true;
        var v = Camera.main.WorldToViewportPoint(new Vector3(wx, wy, 0f));
        return v.x > 0.02f && v.x < 0.98f && v.y > 0.02f && v.y < 0.98f;
    }

    bool Wanted(Lens l, System.Func<PlayerController, float> secondsToPan)
    {
        if (mode == Mode.Always) return true;
        foreach (var dog in _stages.Dogs)
            if (dog != null && !dog.HasFallen && secondsToPan(dog) <= approachSeconds) { l.lastWanted = Time.time; break; }
        return Time.time - l.lastWanted <= holdSeconds;
    }

    // The window sits at its fixed place, over the pan's column. Its view keeps
    // the pan at the far edge and shows at least what the window hides of the
    // main picture: while a dog is behind the window the view opens up until he
    // is in it (never below 1x, never smaller than the main picture) and closes
    // in again as he nears the pan, so he is never out of sight.
    void Place(Lens l, bool on, float x, float panY, float panAbove, float halfW, float halfH, float minCy, float margin, IPanel panel, Rect layout)
    {
        Show(l, on);
        if (!on) return;
        var cam = Camera.main;

        Vector3 sp = cam.WorldToScreenPoint(new Vector3(x, panY, 0f));
        Vector2 p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y));
        float cx = Mathf.Clamp(p.x, halfW + margin, layout.width - halfW - margin);
        // the pan sits near the window's far edge: the glass hangs below the top pan, stands on the kitchen pan
        float cy = Mathf.Clamp(p.y + panAbove * halfH * 2f * panOffsetFraction, minCy, layout.height - halfH - margin);
        var s = l.chrome.style;
        s.width = halfW * 2f;
        s.height = halfH * 2f;
        s.left = cx - halfW;
        s.top = cy - halfH;

        // What the window hides, in world Y (panel → screen → world). The panel
        // is the screen scaled uniformly, so the ratio of the two sizes maps it back.
        float toScreenX = Screen.width / layout.width, toScreenY = Screen.height / layout.height;
        float sx = cx * toScreenX;
        l.hideHi = cam.ScreenToWorldPoint(new Vector3(sx, Screen.height - (cy - halfH) * toScreenY, 0f)).y;
        l.hideLo = cam.ScreenToWorldPoint(new Vector3(sx, Screen.height - (cy + halfH) * toScreenY, 0f)).y;
        // The pan's edge of the view: a little room beyond the contact line.
        float room = lensOrtho * (1f - 2f * panOffsetFraction);
        float edge = panY + panAbove * room;
        // The window also answers for the gap between itself and the pan: on a
        // fast climb the game camera lags and a dog there is off the screen top,
        // so the view takes him in rather than leaving him to the edge tab.
        if (panAbove > 0f) l.hideHi = Mathf.Max(l.hideHi, edge); else l.hideLo = Mathf.Min(l.hideLo, edge);
        float maxHalf = Mathf.Max(lensOrtho, (l.hideHi - l.hideLo) * 0.5f);
        float half = lensOrtho;
        foreach (var dog in _stages.Dogs)
        {
            if (!Behind(l, dog)) continue;
            // the view must reach 2 m past him on the far side of the pan
            float need = panAbove > 0f ? (edge - (dog.ReferenceY - 2f)) * 0.5f : ((dog.ReferenceY + 2f) - edge) * 0.5f;
            half = Mathf.Max(half, need);
        }
        half = Mathf.Min(half, maxHalf);
        float centreY = edge - panAbove * half;
        l.centre = new Vector2(x, centreY);
        l.cam.orthographicSize = half;
        l.cam.transform.position = new Vector3(x, centreY, cam.transform.position.z);
    }

    // Behind the window on screen, on the pan's side of it (the top window
    // covers from its lower edge up to the contact, and a little past).
    bool Behind(Lens l, PlayerController dog)
    {
        if (!l.visible || dog == null || dog.HasFallen) return false;
        float y = dog.ReferenceY;
        return y >= l.hideLo - 1f && y <= l.hideHi + 1f;
    }

    static void Show(Lens l, bool on)
    {
        if (l == null || l.visible == on) return;
        l.visible = on;
        l.cam.enabled = on;
        l.chrome.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void OnDestroy()
    {
        MagnifiyingLens.CoveredDogs.Clear();
        if (_top != null && _top.rt != null) _top.rt.Release();
        if (_bottom != null && _bottom.rt != null) _bottom.rt.Release();
    }
}
