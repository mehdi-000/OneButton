using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

/// <summary>
/// Two stages (the ceiling variant, phase 2, mode SplitStages): while
/// CeilingStages wants it, the screen is split in two. The lower half is the
/// game camera, held so that its lower half is the kitchen pan's landing frame;
/// the upper half is a second camera on the ceiling pan, drawn into a texture
/// and laid over the top half of the screen (the way the pan windows were:
/// a camera with its own viewport rect does not render under URP here). Both
/// pans and every dog near one of them are always in view at landing size, and
/// a dog on his way between them is a dot on a rail at the right edge. The
/// split opens and closes over a short blend; while it is open the dogs' own
/// lenses and edge markers are off, the halves do their job. Added by CeilingStages.
/// </summary>
[DefaultExecutionOrder(70)]
public class SplitStages : MonoBehaviour
{
    [Tooltip("Seconds the split takes to open and to close.")]
    [SerializeField] float blendSeconds = 0.4f;
    [Tooltip("Each pan sits this fraction of its half's height from the far edge (ceiling pan from the top, kitchen pan from the bottom).")]
    [SerializeField, Range(0.05f, 0.5f)] float panFraction = 0.15f;
    [Tooltip("The ceiling pan's distance below the top edge of the upper half, as a fraction of its height; deeper than the kitchen pan's, because the score card covers the top of the screen.")]
    [SerializeField, Range(0.05f, 0.6f)] float topPanFraction = 0.25f;
    [Tooltip("Half the height of the world each half shows, in units. 20 = 40 m per half: the incoming dog is in view long enough to react.")]
    [SerializeField] float ortho = 60f;
    [Tooltip("Sky behind the upper half (the painted sky and the parallax decor follow the game camera and are not up there).")]
    [SerializeField] Color topSky = new Color(0.42f, 0.71f, 0.93f);
    [SerializeField] int textureWidth = 1080;
    [Tooltip("Also show the game's edge tabs at the seam for a dog in neither stage. Off: the rail's lenses do that job.")]
    [SerializeField] bool seamTabs = false;

    static readonly Color Ink = new Color32(59, 33, 96, 255);
    static readonly Color Paper = new Color32(255, 243, 220, 255);
    static readonly Color Dog = new Color32(242, 155, 58, 255);

    CeilingStages _stages;
    Camera _main, _top;
    RenderTexture _rt;
    OffscreenDogIndicators _markers;
    UIDocument _doc;
    VisualElement _view, _divider, _rail;
    readonly List<VisualElement> _dots = new List<VisualElement>();
    readonly List<float> _railY = new List<float>();
    readonly List<PlayerController> _railDogs = new List<PlayerController>();
    readonly List<Color> _railTint = new List<Color>();
    readonly Dictionary<PlayerController, Vector2> _dotShown = new Dictionary<PlayerController, Vector2>();
    readonly List<RenderTexture> _railFeed = new List<RenderTexture>();
    readonly List<Label> _dotLabels = new List<Label>();
    readonly List<Label> _tabs = new List<Label>();
    float _blend;
    bool _splitShown;
    float _topLo, _topHi, _botLo, _botHi;

    // The game's own edge tabs, moved to the seam: a dog between the stages
    // gets his tab there, on the side he will come in from, with the metres
    // still to go until he is in the picture.
    bool SeamMarker(PlayerController dog, out bool show, out bool above, out float edgeY, out float gap)
    {
        show = false; above = false; edgeY = Screen.height * 0.5f; gap = 0f;
        if (!_splitShown || dog == null) return false;
        // The rail's little lenses show every dog's place and spin; no tabs on top of that.
        if (!seamTabs) return true;
        float y = dog.ReferenceY;
        if ((y >= _botLo && y <= _botHi) || (y >= _topLo && y <= _topHi)) return true;
        show = true;
        if (y > _topHi) { above = true; edgeY = Screen.height; gap = y - _topHi; return true; }
        if (y < _botLo) { above = false; edgeY = 0f; gap = _botLo - y; return true; }
        // In the gap between the stages: the falling ones hang under the seam
        // above the kitchen, the rising ones stand on it under the ceiling.
        bool rising = dog.VerticalVelocity > 0f;
        above = !rising;
        gap = rising ? _topLo - y : y - _botHi;
        return true;
    }
    bool _on, _runEnded, _overrideOn;
    float _startCentre, _startOrtho;

    void Start()
    {
        _stages = GetComponent<CeilingStages>();
        _main = Camera.main;
        _markers = FindAnyObjectByType<OffscreenDogIndicators>();
        PanelSettings panel = null;
        foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            if (d.visualTreeAsset != null && d.visualTreeAsset.name == "CrazyPanDogUI") { panel = d.panelSettings; break; }
        if (_stages == null || _main == null || panel == null) { enabled = false; return; }

        var go = new GameObject("Split Top Camera");
        go.transform.SetParent(transform, false);
        _top = go.AddComponent<Camera>();
        _top.enabled = false;

        var ui = new GameObject("Split Stages UI");
        ui.transform.SetParent(transform, false);
        _doc = ui.AddComponent<UIDocument>();
        _doc.panelSettings = panel;
        _doc.sortingOrder = -1;   // under the HUD: the score card stays on top of the upper stage
        var root = _doc.rootVisualElement;
        root.pickingMode = PickingMode.Ignore;
        root.style.position = Position.Absolute;
        root.style.left = 0; root.style.top = 0; root.style.right = 0; root.style.bottom = 0;

        _view = new VisualElement { name = "Split Top View", pickingMode = PickingMode.Ignore };
        var vs = _view.style;
        vs.position = Position.Absolute; vs.left = 0; vs.right = 0; vs.top = 0; vs.height = 0;
        vs.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
        vs.display = DisplayStyle.None;
        root.Add(_view);

        // The seam between the stages: an ink bar with a paper line through it.
        _divider = new VisualElement { name = "Split Divider", pickingMode = PickingMode.Ignore };
        var ds = _divider.style;
        ds.position = Position.Absolute; ds.left = 0; ds.right = 0; ds.height = 8;
        ds.backgroundColor = Ink;
        ds.borderTopWidth = ds.borderBottomWidth = 2;
        ds.borderTopColor = ds.borderBottomColor = Paper;
        ds.display = DisplayStyle.None;
        root.Add(_divider);

        // The rail: where the dogs are between the pans, bottom = kitchen, top = ceiling.
        _rail = new VisualElement { name = "Split Rail", pickingMode = PickingMode.Ignore };
        var rs = _rail.style;
        rs.position = Position.Absolute; rs.right = RailRight; rs.top = Length.Percent(RailTop * 100f); rs.bottom = Length.Percent((1f - RailBottom) * 100f); rs.width = 12;
        rs.backgroundColor = Paper;
        rs.borderTopWidth = rs.borderBottomWidth = rs.borderLeftWidth = rs.borderRightWidth = 3;
        rs.borderTopColor = rs.borderBottomColor = rs.borderLeftColor = rs.borderRightColor = Ink;
        rs.borderTopLeftRadius = rs.borderTopRightRadius = rs.borderBottomLeftRadius = rs.borderBottomRightRadius = 6;
        rs.display = DisplayStyle.None;
        root.Add(_rail);
        // a pan at each end of the rail: what the dots travel between
        _rail.Add(PanCap(true));
        _rail.Add(PanCap(false));
    }

    const float RailTop = 0.12f, RailBottom = 0.88f;
    const float DotSize = 78f;
    const float FusedGrow = 18f;   // a fused dot is a little bigger: room for every dog's colour in its ring
    const float PassStep = 0.18f;  // how far each crossing dot slides aside, in dot sizes
    const float RailRight = 50f;   // far enough in that the rail's little lenses are never cut by the screen edge

    static VisualElement PanCap(bool top)
    {
        var cap = new VisualElement { pickingMode = PickingMode.Ignore };
        var s = cap.style;
        s.position = Position.Absolute; s.left = -16; s.width = 38; s.height = 12;
        if (top) s.top = -14; else s.bottom = -14;
        s.backgroundColor = (Color)new Color32(40, 40, 48, 255);
        s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 2;
        s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = (Color)new Color32(120, 80, 170, 255);
        s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 6;
        return cap;
    }

    static Label Pill(string name, int fontSize)
    {
        var l = new Label { name = name, pickingMode = PickingMode.Ignore };
        var s = l.style;
        s.position = Position.Absolute;
        s.fontSize = fontSize;
        s.unityFontStyleAndWeight = FontStyle.Bold;
        s.color = Ink;
        s.backgroundColor = Paper;
        s.paddingLeft = s.paddingRight = 10; s.paddingTop = 2; s.paddingBottom = 2;
        s.marginLeft = s.marginRight = s.marginTop = s.marginBottom = 0;
        s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 3;
        s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Ink;
        s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 12;
        s.display = DisplayStyle.None;
        return l;
    }

    // The painted sky, the parallax decor and world-space UI follow the game
    // camera; seen from the top camera they are nowhere or in the wrong place,
    // so they sit out its render.
    readonly List<Renderer> _skyRenderers = new List<Renderer>();
    readonly List<Renderer> _hidden = new List<Renderer>();
    float _nextSkyScan;

    void OnEnable()
    {
        OffscreenDogIndicators.Override = SeamMarker;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        GameplayEventBus.FallenOffSurface += OnRunEnded;
        GameplayEventBus.FlipHoldStarted += OnRunStarted;
    }

    void OnDisable()
    {
        if (OffscreenDogIndicators.Override == (OffscreenDogIndicators.EdgeOverride)SeamMarker) OffscreenDogIndicators.Override = null;
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        GameplayEventBus.FallenOffSurface -= OnRunEnded;
        GameplayEventBus.FlipHoldStarted -= OnRunStarted;
        OnEndCameraRendering(default, null);
        Close();
    }

    void OnRunEnded() => _runEnded = true;
    void OnRunStarted() => _runEnded = false;

    void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (_top == null || cam != _top) return;
        if (Time.unscaledTime >= _nextSkyScan)
        {
            _nextSkyScan = Time.unscaledTime + 1f;
            _skyRenderers.Clear();
            foreach (var p in FindObjectsByType<InfiniteParallaxLayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                _skyRenderers.AddRange(p.GetComponentsInChildren<Renderer>(true));
            if (InfiniteSkyBackdrop.Instance != null)
                _skyRenderers.AddRange(InfiniteSkyBackdrop.Instance.GetComponentsInChildren<Renderer>(true));
        }
        foreach (var r in _skyRenderers)
        {
            if (r == null || !r.enabled) continue;
            r.enabled = false;
            _hidden.Add(r);
        }
    }

    void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != null && cam != _top) return;
        foreach (var r in _hidden) if (r != null) r.enabled = true;
        _hidden.Clear();
    }

    void LateUpdate()
    {
        // Landing camera close on a pan: a dog in the picture is already big,
        // and his lens (sized for the far view) sat on him with the body
        // sticking out of it. Runs after PanLenses, which clears this set.
        if (_stages != null && _stages.LandingCamEngaged && _main != null)
            foreach (var dog in _stages.Dogs)
            {
                if (dog == null || dog.HasFallen) continue;
                var v = _main.WorldToViewportPoint(new Vector3(dog.transform.position.x, dog.ReferenceY, 0f));
                if (v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f) MagnifiyingLens.CoveredDogs.Add(dog);
            }
        if (_top == null || _doc == null) return;
        bool want = _stages.SplitWanted && CrazyPanDogUIController.GameStarted && !_runEnded;
        _blend = Mathf.MoveTowards(_blend, want ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(0.01f, blendSeconds));
        if (!want && _overrideOn) { CameraHeightZoom.OverrideActive = false; _overrideOn = false; }
        if (_blend <= 0f) { if (_on) Close(); return; }
        if (!_on) Open();

        var root = _doc.rootVisualElement;
        var layout = root.layout;
        if (float.IsNaN(layout.height) || layout.height <= 0f) return;
        float k = Mathf.SmoothStep(0f, 1f, _blend);
        float o = ortho;
        float panTop = _stages.PanTopY;
        float contact = _stages.ContactY;

        // The game camera: a full-screen frame twice as tall as a half, placed so
        // that its lower half is the kitchen pan's landing frame; the upper half
        // is covered by the top stage.
        if (want)
        {
            float bottom = panTop - 2f * o * panFraction;
            CameraHeightZoom.OverrideActive = true;
            CameraHeightZoom.OverrideCentreY = Mathf.Lerp(_startCentre, bottom + 2f * o, k);
            CameraHeightZoom.OverrideOrtho = Mathf.Lerp(_startOrtho, 2f * o, k);
            _overrideOn = true;
        }

        // The top stage: the ceiling pan near the top edge, the dog rising into it.
        float topEdge = float.IsPositiveInfinity(contact) ? _main.transform.position.y + o : contact + 2f * o * topPanFraction;
        _top.orthographicSize = o;
        _top.transform.position = new Vector3(_stages.PanX, topEdge - o, _main.transform.position.z);
        _top.enabled = true;

        _view.style.display = DisplayStyle.Flex;
        _view.style.height = layout.height * 0.5f * k;

        // The halves show the dogs near a pan; the rail shows them all, lens and markers rest.
        bool full = _blend >= 1f;
        _divider.style.display = full ? DisplayStyle.Flex : DisplayStyle.None;
        _rail.style.display = DisplayStyle.None;
        _divider.style.top = layout.height * 0.5f - 4f;
        // What each half shows, world Y, for the edge markers and the lenses.
        _topLo = topEdge - 2f * o; _topHi = topEdge;
        _botLo = panTop - 2f * o * panFraction; _botHi = _botLo + 2f * o;
        _splitShown = full;
        // The rail: where each dog is between the two pans (the edge tabs carry the metres).
        _rail.style.display = full ? DisplayStyle.Flex : DisplayStyle.None;
        int i = 0;
        if (full)
        {
            float railTop = layout.height * RailTop, railBottom = layout.height * RailBottom;
            float span = Mathf.Max(1f, contact - panTop);
            _railY.Clear();
            _railDogs.Clear();
            _railTint.Clear();
            _railFeed.Clear();
            foreach (var dog in _stages.Dogs)
            {
                if (dog == null || dog.HasFallen) continue;
                var dot = Dot(i);
                float f = float.IsPositiveInfinity(contact) ? 0f : Mathf.Clamp01((dog.ReferenceY - panTop) / span);
                _railY.Add(Mathf.Lerp(railBottom, railTop, f));
                var tint = OffscreenDogIndicators.TintOf(dog);
                _railDogs.Add(dog);
                _railTint.Add(tint);
                dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = tint;
                // Whatever the dog's lens camera renders into right now: its own
                // close view, or, while its lens is fused, the shared picture of
                // the whole group. Dots with the same picture are one lens.
                var feed = OffscreenDogIndicators.CloseViewOf(dog);
                _railFeed.Add(feed);
                if (feed != null) dot.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(feed));
                dot.style.display = DisplayStyle.Flex;
                i++;
            }
            LayoutRail(i);
        }
        for (int j = i; j < _dots.Count; j++) _dots[j].style.display = DisplayStyle.None;
        foreach (var l in _dotLabels) l.style.display = DisplayStyle.None;
        foreach (var t in _tabs) t.style.display = DisplayStyle.None;
    }

    // The dots on the rail. Two dogs crossing: both slide a little aside, one to
    // the left and one to the right, and pass each other at full size. Dogs whose
    // lenses are fused in the game: their dots run into one, showing the fused
    // lens's picture and ringed in all their colours, and split when the lens does.
    void LayoutRail(int n)
    {
        float dt = Time.unscaledDeltaTime;
        var leader = new int[n];
        for (int q = 0; q < n; q++) leader[q] = q;
        for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
            {
                if (_railFeed[a] == null || _railFeed[a] != _railFeed[b]) continue;
                int ra = Leader(leader, a), rb = Leader(leader, b);
                leader[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb);
            }

        float k = 1f - Mathf.Exp(-16f * dt);
        for (int q = 0; q < n; q++)
        {
            int root = Leader(leader, q);
            int members = 0;
            float meanY = 0f;
            for (int j = 0; j < n; j++) if (Leader(leader, j) == root) { members++; meanY += _railY[j]; }
            meanY /= members;

            float x = 0f, y = _railY[q];
            if (members > 1) y = meanY;
            else
                for (int j = 0; j < n; j++)
                {
                    if (j == q || Leader(leader, j) != j || CountIn(leader, j, n) > 1) continue;
                    float dy = Mathf.Abs(_railY[j] - _railY[q]);
                    if (dy < DotSize) x += (q > j ? -1f : 1f) * PassStep * DotSize * (1f - dy / DotSize);
                }

            var dog = _railDogs[q];
            if (!_dotShown.TryGetValue(dog, out var shown)) shown = new Vector2(x, y);
            shown = Vector2.Lerp(shown, new Vector2(x, y), k);
            _dotShown[dog] = shown;

            bool lead = q == root;
            float size = members > 1 && lead ? DotSize + FusedGrow : DotSize;
            var s = _dots[q].style;
            // a fused dog's own dot runs into the leader's and is gone once it is there
            s.display = lead || Mathf.Abs(shown.y - meanY) > 6f ? DisplayStyle.Flex : DisplayStyle.None;
            s.width = s.height = size;
            s.top = shown.y - size * 0.5f;
            s.right = RailRight + 6f - size * 0.5f - shown.x;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = size * 0.5f;
            if (lead && members > 1)
            {
                // the ring split into every member's colour, a quarter each, round again
                int m = 0;
                var ring = new Color[4];
                for (int j = 0; j < n && m < 4; j++) if (Leader(leader, j) == root) ring[m++] = _railTint[j];
                for (int r = m; r < 4; r++) ring[r] = ring[r % m];
                s.borderTopColor = ring[0]; s.borderRightColor = ring[1]; s.borderBottomColor = ring[2]; s.borderLeftColor = ring[3];
            }
        }
        // the fused lens in front of the dots still running into it
        for (int q = 0; q < n; q++) if (Leader(leader, q) == q && CountIn(leader, q, n) > 1) _dots[q].BringToFront();
    }

    static int Leader(int[] leader, int q)
    {
        while (leader[q] != q) q = leader[q];
        return q;
    }

    static int CountIn(int[] leader, int root, int n)
    {
        int c = 0;
        for (int j = 0; j < n; j++) if (Leader(leader, j) == root) c++;
        return c;
    }

    // The dogs' own colours as the juggle controller tints them: primary, then partners.
    Color DogTint(int i)
    {
        var dogs = _stages.Dogs;
        int k = 0;
        foreach (var d in dogs)
        {
            if (d == null || d.HasFallen) continue;
            if (k++ != i) continue;
            var sr = d.GetComponentInChildren<SpriteRenderer>();
            return sr != null && sr.color != Color.white ? (Color)sr.color : Dog;
        }
        return Dog;
    }

    VisualElement Dot(int i)
    {
        while (_dots.Count <= i)
        {
            var d = new VisualElement { name = "Split Dog " + _dots.Count, pickingMode = PickingMode.Ignore };
            var s = d.style;
            // A little lens on the rail: the dog's own close-up feed, so his spin reads at a glance.
            s.position = Position.Absolute; s.right = RailRight + 6f - DotSize * 0.5f; s.width = DotSize; s.height = DotSize;
            s.backgroundColor = new Color(0.86f, 0.93f, 1f);
            s.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 5;
            s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Dog;
            float r = DotSize * 0.5f;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r;
            _doc.rootVisualElement.Add(d);
            _dots.Add(d);
            var lab = Pill("Split Dog Label " + _dotLabels.Count, 22);
            lab.style.right = 42;
            _doc.rootVisualElement.Add(lab);
            _dotLabels.Add(lab);
        }
        return _dots[i];
    }

    Label Tab(int i)
    {
        while (_tabs.Count <= i)
        {
            var t = Pill("Split Tab " + _tabs.Count, 30);
            _doc.rootVisualElement.Add(t);
            _tabs.Add(t);
        }
        return _tabs[i];
    }

    void Open()
    {
        _on = true;
        _startCentre = _main.transform.position.y;
        _startOrtho = _main.orthographicSize;
        int w = Mathf.Min(textureWidth, Mathf.Max(16, Screen.width));
        int h = Mathf.Max(16, Mathf.RoundToInt(w * (Screen.height * 0.5f) / Mathf.Max(1, Screen.width)));
        if (_rt == null || _rt.width != w || _rt.height != h)
        {
            if (_rt != null) _rt.Release();
            _rt = new RenderTexture(w, h, 16) { name = "Split top stage" };
        }
        _top.CopyFrom(_main);
        _top.rect = new Rect(0f, 0f, 1f, 1f);
        _top.depth = _main.depth - 1f;
        _top.orthographic = true;
        _top.clearFlags = CameraClearFlags.SolidColor;
        _top.backgroundColor = topSky;
        _top.cullingMask = _main.cullingMask;
        _top.targetTexture = _rt;
        _view.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_rt));
    }

    void Close()
    {
        _on = false;
        if (_overrideOn) { CameraHeightZoom.OverrideActive = false; _overrideOn = false; }
        if (_top != null) { _top.enabled = false; _top.targetTexture = null; }
        if (_view != null) _view.style.display = DisplayStyle.None;
        if (_divider != null) _divider.style.display = DisplayStyle.None;
        if (_rail != null) _rail.style.display = DisplayStyle.None;
        foreach (var d in _dots) d.style.display = DisplayStyle.None;
        foreach (var d in _dotLabels) d.style.display = DisplayStyle.None;
        foreach (var d in _tabs) d.style.display = DisplayStyle.None;
        _splitShown = false;
    }

    void OnDestroy()
    {
        Close();
        if (_rt != null) _rt.Release();
    }
}
