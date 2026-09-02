using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Edge markers telling the player where each dog is while it is off screen.
///
/// The camera frames the pan and the dog about to land; anything higher is
/// intentionally left out rather than zoomed into a speck. These markers are
/// what makes that affordable — a dog off the top edge gets an arrow above its
/// own column, its distance, and a live close-up showing how it is spinning.
/// </summary>
[RequireComponent(typeof(UIDocument))]
[DefaultExecutionOrder(90)]
public class OffscreenDogIndicators : MonoBehaviour
{
    [SerializeField] Camera mainCamera;
    [SerializeField] float edgeMarginPixels = 26f;
    [Tooltip("Minimum horizontal gap between two markers, in panel units.")]
    [SerializeField] float markerSeparation = 118f;
    [Tooltip("Fraction of screen height kept clear at the top, so markers hang below the score HUD instead of colliding with it.")]
    [Range(0f, 0.4f)]
    [SerializeField] float topInsetFraction = 0.16f;

    [Header("Steadiness")]
    [Tooltip("A dog must be this many pixels outside the view before its marker appears. Screen pixels, not metres: at a wide zoom four metres is a sliver and at a tight zoom it is a sixth of the screen, so a world-space threshold behaves differently at every zoom level.")]
    [SerializeField] float showBeyondPixels = 55f;
    [Tooltip("...and must come back within this before it disappears again. The gap between the two is what stops a dog hovering on the edge from flickering the marker on and off.")]
    [SerializeField] float hideWithinPixels = 15f;
    [Tooltip("How fast the marker slides sideways to follow its dog. The dog's screen position wobbles as it tumbles; without this the marker inherits every twitch.")]
    [SerializeField] float horizontalFollowSpeed = 9f;

    UIDocument _ui;
    VisualElement _root;
    MultiPlayerJuggleController _juggle;
    PlayerController _primary;

    /// <summary>
    /// One marker per dog, keyed by the dog itself. Handing markers out of a
    /// shared pool in call order meant a dog could be drawn by a different
    /// element from one frame to the next, so its position, tint and close-up
    /// all swapped places — which read as the markers jittering.
    /// </summary>
    class Marker
    {
        public VisualElement Root;
        public Label Arrow;
        public VisualElement View;
        public Label Distance;
        public bool Shown;
        public bool Placed;      // has a smoothed position to interpolate from
        public float X;
        public float ScreenY;
    }

    /// <summary>
    /// Dogs currently represented by a marker. The magnifying lens reads this to
    /// stand down: exactly one of the two shows any given dog, so the player is
    /// never left with two stacked circles — nor with none.
    /// </summary>
    static readonly HashSet<PlayerController> Marked = new();

    public static bool IsMarked(PlayerController dog) => dog != null && Marked.Contains(dog);

    readonly Dictionary<PlayerController, Marker> _markers = new();
    readonly Dictionary<PlayerController, RenderTexture> _closeViews = new();
    readonly List<Marker> _visible = new();
    readonly List<PlayerController> _slotOrder = new();
    readonly Dictionary<PlayerController, int> _slots = new();
    readonly List<PlayerController> _dogs = new();
    readonly List<Color> _tints = new();

    bool _runEnded;

    void Awake()
    {
        _ui = GetComponent<UIDocument>();
        if (mainCamera == null) mainCamera = Camera.main;
    }

    void OnEnable()
    {
        GameplayEventBus.FallenOffSurface += OnRunEnded;
        GameplayEventBus.FlipHoldStarted += OnRunStarted;
    }

    void OnDisable()
    {
        GameplayEventBus.FallenOffSurface -= OnRunEnded;
        GameplayEventBus.FlipHoldStarted -= OnRunStarted;
    }

    // GameStarted stays true through the game-over overlay while surviving
    // partners are still airborne — without this the markers kept floating on
    // top of the end screen.
    void OnRunEnded() => _runEnded = true;
    void OnRunStarted() => _runEnded = false;

    void LateUpdate()
    {
        if (_root == null)
        {
            _root = _ui != null ? _ui.rootVisualElement : null;
            if (_root == null) return;
        }
        if (mainCamera == null) mainCamera = Camera.main;

        CollectDogs();

        if (mainCamera != null && CrazyPanDogUIController.GameStarted && !_runEnded)
        {
            _visible.Clear();
            Marked.Clear();
            for (int i = 0; i < _dogs.Count; i++)
                UpdateMarker(_dogs[i], _tints[i]);
            SeparateHorizontally();
        }
        else
        {
            Marked.Clear();
            foreach (var kv in _markers) Hide(kv.Value);
        }
    }

    void CollectDogs()
    {
        _dogs.Clear();
        _tints.Clear();

        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        if (_primary == null || _primary.HasFallen) _primary = ResolvePrimary();

        if (_primary != null && !_primary.HasFallen)
        {
            _dogs.Add(_primary);
            _tints.Add(new Color(1f, 0.85f, 0.45f));
        }

        if (_juggle != null)
        {
            var partners = _juggle.Partners;
            for (int i = 0; i < partners.Count; i++)
            {
                if (partners[i] == null || partners[i].HasFallen) continue;
                _dogs.Add(partners[i]);
                _tints.Add(_juggle.PartnerAccent(i));
            }
        }

        // Retire markers whose dog is gone.
        foreach (var kv in _markers)
            if (kv.Key == null || kv.Key.HasFallen || !_dogs.Contains(kv.Key))
                Hide(kv.Value);

        // FIXED slots, ordered by lane: the leftmost dog owns the leftmost
        // marker slot, and that is where its marker always lives. Markers that
        // chased their dog's live x and then shoved each other apart were in
        // constant, abrupt motion; a marker with a home is glanceable.
        _slotOrder.Clear();
        _slotOrder.AddRange(_dogs);
        _slotOrder.Sort((a, b) => a.PlayerRoot.position.x.CompareTo(b.PlayerRoot.position.x));
        _slots.Clear();
        for (int i = 0; i < _slotOrder.Count; i++) _slots[_slotOrder[i]] = i;
    }

    PlayerController ResolvePrimary()
    {
        var dogs = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var d in dogs)
            if (d != null && !d.HasFallen && !d.PlayerRoot.name.Contains("Partner")) return d;
        return null;
    }

    Marker MarkerFor(PlayerController dog)
    {
        if (_markers.TryGetValue(dog, out var existing)) return existing;

        var m = new Marker { Root = new VisualElement() };
        m.Root.pickingMode = PickingMode.Ignore;
        m.Root.AddToClassList("dog-marker");
        m.Arrow = new Label { pickingMode = PickingMode.Ignore };
        m.Arrow.AddToClassList("dog-marker-arrow");
        m.View = new VisualElement { pickingMode = PickingMode.Ignore };
        m.View.AddToClassList("dog-marker-view");
        m.Distance = new Label { pickingMode = PickingMode.Ignore };
        m.Distance.AddToClassList("dog-marker-distance");
        m.Root.Add(m.Arrow);
        m.Root.Add(m.View);
        m.Root.Add(m.Distance);
        _root.Add(m.Root);

        _markers[dog] = m;
        return m;
    }

    static void Hide(Marker m)
    {
        if (m == null || m.Root == null) return;
        m.Shown = false;
        m.Placed = false;
        m.Root.AddToClassList("hidden");
    }

    void UpdateMarker(PlayerController dog, Color tint)
    {
        var m = MarkerFor(dog);

        // Track the physics centre of mass, not the body transform — the body
        // wobbles around the sprite as the dog tumbles, which made the marker
        // shake in sync with the dog's rotation (same fix as the lens anchor).
        var rb = dog.GetComponent<Rigidbody2D>();
        Vector3 worldPos = rb != null ? (Vector3)rb.worldCenterOfMass : dog.transform.position;

        float screenH = Screen.height;
        Vector3 sp = mainCamera.WorldToScreenPoint(worldPos);
        if (sp.z < 0f) { Hide(m); return; }

        float overshootPx = sp.y > screenH ? sp.y - screenH : (sp.y < 0f ? -sp.y : 0f);

        // Two thresholds, not one: a dog drifting along the edge would otherwise
        // switch its own marker on and off every few frames.
        float threshold = m.Shown ? hideWithinPixels : showBeyondPixels;
        if (overshootPx < threshold) { Hide(m); return; }

        float worldPerPixel = mainCamera.orthographicSize * 2f / Mathf.Max(1f, mainCamera.pixelHeight);
        float gapMetres = overshootPx * worldPerPixel;

        bool above = sp.y > screenH;
        m.Shown = true;
        m.ScreenY = above ? screenH - (edgeMarginPixels + topInsetFraction * screenH) : edgeMarginPixels;
        m.Root.RemoveFromClassList("hidden");

        int slot; int slotCount = Mathf.Max(1, _dogs.Count);
        if (!_slots.TryGetValue(dog, out slot)) slot = 0;
        float targetX = Mathf.Clamp(
            Screen.width * ((slot + 0.5f) / slotCount),
            edgeMarginPixels, Screen.width - edgeMarginPixels);
        float topInset = edgeMarginPixels + topInsetFraction * screenH;
        float yPx = above ? screenH - topInset : edgeMarginPixels;

        Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(
            _root.panel, new Vector2(targetX, screenH - yPx));

        // Snap on the first frame, glide afterwards.
        if (!m.Placed) { m.X = panelPos.x; m.Placed = true; }
        else m.X = Mathf.Lerp(m.X, panelPos.x,
            1f - Mathf.Exp(-horizontalFollowSpeed * Time.deltaTime));

        m.Root.style.top = panelPos.y;
        m.Root.style.translate = new Translate(
            Length.Percent(-50f), Length.Percent(above ? 0f : -100f));
        m.Root.EnableInClassList("dog-marker--below", !above);

        m.Arrow.text = above ? "▲" : "▼";
        m.Arrow.style.color = tint;

        RenderTexture closeView = ResolveCloseView(dog);
        if (closeView != null)
        {
            m.View.style.display = DisplayStyle.Flex;
            m.View.style.backgroundImage = Background.FromRenderTexture(closeView);
            m.View.style.borderTopColor = m.View.style.borderBottomColor =
                m.View.style.borderLeftColor = m.View.style.borderRightColor = tint;
        }
        else m.View.style.display = DisplayStyle.None;

        m.Distance.text = Mathf.RoundToInt(gapMetres) + "m";

        _visible.Add(m);
        Marked.Add(dog);
    }

    /// <summary>
    /// The dog's own close-up camera feed, cached per dog. The camera lives under
    /// the player root and holds its rotation upright, so the texture shows the
    /// dog tumbling against a fixed frame.
    /// </summary>
    RenderTexture ResolveCloseView(PlayerController dog)
    {
        if (_closeViews.TryGetValue(dog, out var cached)) return cached;

        RenderTexture found = null;
        Transform root = dog.PlayerRoot;
        if (root != null)
        {
            var cams = root.GetComponentsInChildren<Camera>(true);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null || cams[i].targetTexture == null) continue;
                found = cams[i].targetTexture;
                break;
            }
        }

        _closeViews[dog] = found;
        return found;
    }

    /// <summary>
    /// Nudges markers apart when several dogs share a column. Dogs hover over the
    /// same pan, so their markers land on top of each other by default and the
    /// distance labels overlap into garbage.
    /// </summary>
    void SeparateHorizontally()
    {
        float panelW = _root.worldBound.width;

        if (_visible.Count == 0 || panelW <= 1f)
            return;

        // A marker that lands on a visible lens bubble reads as part of the
        // bubble — arrow inside the glass, icon half-buried. Push it sideways
        // out of any bubble that reaches into its strip, BEFORE the markers
        // spread among themselves (this must also run for a single marker).
        DodgeLensBubbles(panelW);

        // The fixed lane slots are already evenly spread — no mutual shoving
        // needed any more. Only the lens dodge remains, for the rare moment a
        // bubble drifts into a marker's home.
        for (int i = 0; i < _visible.Count; i++)
            _visible[i].Root.style.left = Mathf.Clamp(
                _visible[i].X, markerSeparation * 0.5f, panelW - markerSeparation * 0.5f);
    }

    void DodgeLensBubbles(float panelW)
    {
        if (mainCamera == null) return;

        float pxPerWorld = mainCamera.pixelHeight / Mathf.Max(0.01f, mainCamera.orthographicSize * 2f);
        float panelPerScreen = panelW / Mathf.Max(1f, Screen.width);
        float halfMarker = markerSeparation * 0.5f;

        for (int li = 0; li < MagnifiyingLens.All.Count; li++)
        {
            var lens = MagnifiyingLens.All[li];
            if (lens == null || !lens.IsMinimapVisible) continue;
            if (!lens.TryGetBubble(out Vector2 c, out float r)) continue;

            Vector3 sp = mainCamera.WorldToScreenPoint(c);
            if (sp.z < 0f) continue;
            float rPx = r * pxPerWorld;

            float cPanel = sp.x * panelPerScreen;
            float rPanel = rPx * panelPerScreen;

            for (int i = 0; i < _visible.Count; i++)
            {
                var m = _visible[i];
                if (Mathf.Abs(sp.y - m.ScreenY) > rPx + 80f) continue;   // bubble misses the strip

                float clearance = rPanel + halfMarker;
                float d = m.X - cPanel;
                if (Mathf.Abs(d) >= clearance) continue;

                // Out to the nearer side; dead-centre goes toward panel middle.
                float side = Mathf.Abs(d) > 1f ? Mathf.Sign(d)
                    : (cPanel < panelW * 0.5f ? 1f : -1f);
                m.X = Mathf.Clamp(cPanel + side * clearance, halfMarker, panelW - halfMarker);
            }
        }
    }
}
