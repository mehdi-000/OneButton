using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
[DefaultExecutionOrder(50)]
public class MagnifiyingLens : MonoBehaviour
{
    [SerializeField] RenderTexture closeViewTexture;

    [Header("Follow Target")]
    [SerializeField] Transform followTarget;
    [SerializeField] Vector3 offset = new Vector3(-0.9f, 0.2f, -1.3f);

    [Header("Constant Screen Size")]
    [SerializeField] float referenceOrthoSize = 12.12f;
    [SerializeField, Range(0.05f, 2f)] float overallSizeMultiplier = 0.35f;
    [SerializeField] CameraHeightZoom cameraHeightZoom;

    [Header("Partner Lens")]
    [SerializeField] PlayerController trackedPlayer;
    [SerializeField] bool destroyWhenTrackedPlayerFalls;

    [Header("Appearance")]
    [Tooltip("Solo: the lens only appears once the run's PEAK has passed this height — early on the dog is big and centred, a lens is noise. Peak-based so it does not flicker with every bounce; resets each run. With partners active the lens is always on.")]
    [SerializeField] float soloAppearHeightMeters = 150f;

    [Header("Partner Hover Placement (multi-dog)")]
    [Tooltip("With partners active, the partner lens hovers just above its dog — close enough that dog and bubble read as one unit.")]
    [SerializeField] bool hoverAboveDogWithPartners = true;
    [Tooltip("Vertical offset from the dog centre. 0 = the bubble sits directly ON the partner dog, acting as its zoomed stand-in.")]
    [SerializeField] float hoverUp = 0f;
    [Tooltip("Sideways nudge toward screen centre. 0 = centred on the dog.")]
    [SerializeField] float hoverInwardNudge = 0f;
    [SerializeField] float placementLerpSpeed = 7f;

    [Header("Fusion")]
    [Tooltip("How much of the document's bounds the visible circle fills. The rim sits a little inside the panel that holds it.")]
    [Range(0.5f, 1.2f)]
    [SerializeField] float bubbleRadiusFraction = 0.94f;
    [Tooltip("Fallback radius per unit of lens scale, used only if the document has no renderer to measure.")]
    [SerializeField] float bubbleRadiusPerScale = 1.45f;
    [Tooltip("How far the outline fades once fused. Some fade helps the lobes read as one shape, but taken too far the blob loses its edge entirely — against the near-black sky high up it turns to mush. Screenshots at 0.8 looked worse than at half that, so it stays moderate.")]
    [Range(0f, 1f)]
    [SerializeField] float borderFadeAmount = 0.45f;


    UIDocument _ui;
    VisualElement _minimapChrome;
    VisualElement _minimapCloseView;
    bool _minimapVisible;
    bool _gameStarted;

    public bool IsMinimapVisible => _minimapVisible;
    /// <summary>Dogs whose own lens stays hidden because a pan lens (the ceiling variant) shows them. Rewritten every frame by PanLenses.</summary>
    public static readonly HashSet<PlayerController> CoveredDogs = new HashSet<PlayerController>();
    public float ScreenSizeScaleFactor { get; private set; } = 1f;
    public float OverallSizeMultiplier => overallSizeMultiplier;

    // ── LensLayoutDirector surface ──────────────────────────────────────────

    /// <summary>
    /// This lens belongs to a live dog in a live run, so it deserves a slot in
    /// the layout. Deliberately broader than actual visibility: a dog that has
    /// briefly left the frame must keep its lane, or every lane shuffles
    /// sideways the moment anyone flies off the top.
    /// </summary>
    public bool WantsLayout =>
        _gameStarted && (trackedPlayer == null || !trackedPlayer.HasFallen);

    /// <summary>
    /// Stable sort key. Anything live — height, screen x — would let two dogs
    /// swap order and drag their bubbles straight through each other.
    /// </summary>
    public int LayoutKey => _layoutKey;
    /// <summary>
    /// The dog's LANE, as the juggle controller assigned it at spawn: the
    /// horizontal offset it launches at. Left lane = negative. This is the
    /// world's left-to-right order of the dogs and never changes for the
    /// rest of the run, so it is what the fused lens orders its columns by.
    /// </summary>
    public float LaneX { get; private set; }
    public void SetLaneX(float x) => LaneX = x;

    /// <summary>Only InitializePartner sets destroyWhenTrackedPlayerFalls.</summary>
    public bool IsPartnerLens => trackedPlayer != null && destroyWhenTrackedPlayerFalls;

    public Vector3 DogWorldCentre
    {
        get
        {
            Transform body = ResolveBodyTransform();
            if (body == null) return transform.position;
            var rb2d = body.GetComponent<Rigidbody2D>();
            Vector2 centre = rb2d != null ? rb2d.worldCenterOfMass : (Vector2)body.position;
            return new Vector3(centre.x, centre.y, 0f);
        }
    }

    /// <summary>Depth the bubble's anchor sits at; the offset's z is added on top.</summary>
    public const float AnchorZ = -6f;

    public float RestingZ => AnchorZ + offset.z;

    /// <summary>What the close-up sees normally: the world plus the dogs' own layer.</summary>
    static int NormalCloseMask => (1 << 0) | (1 << PlayerController.DogRenderLayer);

    /// <summary>Vertical speed of this lens's dog (0 without one), for the director's grouping.</summary>
    public float DogVerticalVelocity { get { var d = RegistryDog(); return d != null ? d.VerticalVelocity : 0f; } }

    /// <summary>
    /// Rotation-stable anchor: the body's centre of mass. Physics spins the
    /// dog around it, both under its own momentum and while the button turns
    /// it, so it travels a clean arc. The PIVOT circles it about 0.9 units out
    /// with every flip, and the fused bubble centred on pivots shook in time
    /// with the spins.
    /// </summary>
    public Vector3 DogStableCentre
    {
        get
        {
            Transform body = ResolveBodyTransform();
            if (body == null) return transform.position;
            var rb2d = body.GetComponent<Rigidbody2D>();
            Vector2 centre = rb2d != null ? rb2d.worldCenterOfMass : (Vector2)body.position;
            return new Vector3(centre.x, centre.y, 0f);
        }
    }

    /// <summary>Vertical speed of the simulated body; negative = falling.</summary>
    public float DogVelocityY
    {
        get
        {
            Transform body = ResolveBodyTransform();
            if (body == null) return 0f;
            var rb2d = body.GetComponent<Rigidbody2D>();
            return rb2d != null ? rb2d.linearVelocity.y : 0f;
        }
    }

    /// <summary>
    /// Seconds until the dog reaches the play surface if it keeps falling under
    /// gravity from its current height and vertical speed. +inf while rising.
    /// </summary>
    public float SecondsToLanding
    {
        get
        {
            Transform body = ResolveBodyTransform();
            if (body == null) return float.PositiveInfinity;
            var rb2d = body.GetComponent<Rigidbody2D>();
            if (rb2d == null) return float.PositiveInfinity;
            float v = rb2d.linearVelocity.y;
            if (v >= 0f) return float.PositiveInfinity;
            float h = Mathf.Max(0f, GetTrackingHeight());
            float g = Mathf.Abs(Physics2D.gravity.y * rb2d.gravityScale);
            if (g < 0.01f) return h / -v;
            // h = |v| t + g t^2 / 2  ->  t = (-|v| + sqrt(v^2 + 2 g h)) / g, with |v| = -v
            return (v + Mathf.Sqrt(v * v + 2f * g * h)) / g;
        }
    }

    Renderer _uiRenderer;

    /// <summary>
    /// Where the bubble actually IS on screen, and how big — read from the
    /// document's own renderer bounds rather than from the transform.
    ///
    /// The transform is the panel's origin, and the visible circle sits offset
    /// inside that panel. Drawing the union outline at the transform put the
    /// outline beside the bubbles it was supposed to trace. Bounds also make the
    /// radius exact instead of a calibrated guess, and both follow the placement
    /// smoothing for free, so the outline can never drift off its lobes.
    /// </summary>
    public bool TryGetBubble(out Vector2 centre, out float radius)
    {
        centre = default;
        radius = 0f;
        if (_uiRenderer == null) _uiRenderer = GetComponent<Renderer>();
        if (_uiRenderer == null) return false;

        Bounds b = _uiRenderer.bounds;
        centre = new Vector2(b.center.x, b.center.y);
        radius = Mathf.Min(b.extents.x, b.extents.y) * bubbleRadiusFraction;
        return radius > 0.0001f;
    }

    /// <summary>
    /// Radius of the bubble in world units. The director groups by whether two
    /// of these actually overlap, so the threshold scales with the zoom on its
    /// own — a fixed world distance did not, and left the bubbles sitting on top
    /// of each other at full zoom-out while refusing to fuse.
    /// </summary>
    public float BubbleWorldRadius
    {
        get
        {
            Vector2 c; float r;
            return TryGetBubble(out c, out r)
                ? r
                : bubbleRadiusPerScale * Mathf.Abs(_baseScale.x) * ScreenSizeScaleFactor;
        }
    }

    /// <summary>
    /// The radius with the director's own layout scaling divided back out.
    /// All of the director's distance maths uses this: measuring with the
    /// squashed/enlarged radius feeds the choreography's output back into its
    /// trigger, and the merge un-decides itself the moment it squashes.
    /// </summary>
    public float BubbleBaseWorldRadius =>
        BubbleWorldRadius / Mathf.Max(0.01f, LayoutScaleApplied);

    /// <summary>Min-axis layout scale actually applied last frame.</summary>
    public float LayoutScaleApplied { get; private set; } = 1f;

    /// <summary>
    /// The close-up camera feeding this bubble, found by the texture it renders
    /// into. Needed for the last stage of the fusion, where one bubble has to
    /// hold the whole group.
    /// </summary>
    public Camera CloseUpCamera
    {
        get
        {
            if (_closeUpCamResolved) return _closeUpCam;
            _closeUpCamResolved = true;
            _closeUpCam = null;
            if (closeViewTexture == null) return null;

            var cams = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null || cams[i].targetTexture != closeViewTexture) continue;
                _closeUpCam = cams[i];
                _baseCloseUpOrtho = cams[i].orthographicSize;
                _closeUpBaseLocalPos = cams[i].transform.localPosition;
                _closeUpCam.cullingMask = NormalCloseMask;
                break;
            }
            return _closeUpCam;
        }
    }

    public float BaseCloseUpOrthoSize
    {
        get { var _ = CloseUpCamera; return _baseCloseUpOrtho; }
    }

    public Color AccentColor => _partnerAccentColor ?? Color.white;

    /// <summary>
    /// Point this lens's close-up camera into a SHARED texture, filling only the
    /// band it has been given.
    ///
    /// This is how one fused bubble shows every dog in its group without any of
    /// them shrinking to nothing. The alternative — one camera pulled back far
    /// enough to frame dogs eighty units apart — has to show eighty units, and
    /// then it is showing the same thing as the main camera. Several cameras
    /// each rendering their own dog into their own slice of one texture keeps
    /// every dog at a readable size, and the distance between them stops
    /// mattering at all.
    /// </summary>
    public void SetSplitView(RenderTexture shared, Rect band, float ortho)
    {
        var cam = CloseUpCamera;
        if (cam == null || shared == null) return;

        _splitActive = true;
        cam.targetTexture = shared;
        cam.rect = band;
        cam.orthographicSize = Mathf.Max(0.05f, ortho);
        // Bands show the dog on clean glass: every band rendering its own
        // patch of scenery is what drew a hard seam between them. The normal
        // close view keeps the world (clouds, planets, real sky brightness).
        cam.cullingMask = 1 << PlayerController.DogRenderLayer;
    }

    /// <summary>Paint this lens's camera background (used for uniform fused bands).</summary>
    public void SetCloseCamBackground(Color c)
    {
        if (_closeUpCam != null) _closeUpCam.backgroundColor = c;
    }

    public void ClearSplitView()
    {
        RestoreDisplayTexture();
        if (!_splitActive) return;
        _splitActive = false;

        var cam = _closeUpCam;
        if (cam == null) return;
        cam.targetTexture = closeViewTexture;
        cam.rect = new Rect(0f, 0f, 1f, 1f);
        cam.orthographicSize = _baseCloseUpOrtho;
        cam.cullingMask = NormalCloseMask;
    }

    /// <summary>The texture this bubble displays — the shared one when fused.</summary>
    public RenderTexture OwnCloseTexture => closeViewTexture;

    RenderTexture _displayed;

    /// <summary>
    /// Show a different texture than this lens's own.
    ///
    /// Once a group is rendering into one shared texture, EVERY lobe shows that
    /// same composite, not just the one that will survive. Otherwise there is a
    /// stretch where the lobes are already sitting on top of each other but each
    /// still shows only its own dog — so the front one hides the others and a
    /// dog appears to vanish partway through the fusion.
    /// </summary>
    public void SetDisplayTexture(RenderTexture rt)
    {
        if (_minimapCloseView == null || rt == null || _displayed == rt) return;
        _displayed = rt;
        _minimapCloseView.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(rt));
    }

    public void RestoreDisplayTexture()
    {
        if (_minimapCloseView == null || _displayed == null) return;
        _displayed = null;
        if (closeViewTexture != null)
            _minimapCloseView.style.backgroundImage =
                new StyleBackground(Background.FromRenderTexture(closeViewTexture));
    }

    /// <summary>A blank instruction sheet for the director to fill in.</summary>
    public LensPlacement Placement => new LensPlacement { ScaleMultiplier = 1f, ScaleXY = Vector2.one, Opacity = 1f };

    public void Apply(LensPlacement placement)
    {
        _layout = placement;
        _layoutApplied = true;
    }

    /// <summary>Called once per frame before the director decides anew.</summary>
    public void ClearLayout() => _layoutApplied = false;

    /// <summary>Hand the lens fully back to itself — used when the mode changes.</summary>
    public void ReleaseLayout()
    {
        _layoutApplied = false;
        FuseProgress = 0f;
        FuseLatched = false;
        DeepLatched = false;
        HostsLiveComposite = false;
        ClearFusedBadgeAnchor();
        ClearLandingHighlight();
        ApplyBorderFade(0f);
        ApplyOpacity(1f);
        ClearSplitView();
    }

    public void SetLayoutKey(int key) => _layoutKey = key;

    /// <summary>The dog this lens stands for.</summary>
    public PlayerController Dog => RegistryDog();

    /// <summary>
    /// How far this bubble has melted into its group, 0..1. Owned by the
    /// director; kept here so it survives the group re-forming around a
    /// different set of dogs.
    /// </summary>
    public float MergeBlend { get; set; }

    /// <summary>
    /// Which group this lens belonged to last frame, or -1. Two lenses sharing
    /// a stamp are already stuck together and get the wider split distance.
    /// </summary>
    public int MergeGroupStamp { get; set; } = -1;

    /// <summary>
    /// How far through the absorption this bubble is, 0..1. Owned by the
    /// director, which ramps it over fuseOverSeconds in both directions.
    /// </summary>
    public float FuseProgress { get; set; }

    /// <summary>
    /// Whether this lens's group counted as touching last frame — the touch
    /// threshold gets hysteresis from it, so a jittering depth cannot yo-yo
    /// the cling.
    /// </summary>
    public bool FuseLatched { get; set; }

    /// <summary>Whether the group was pressed DEEP enough to fully merge last frame.</summary>
    public bool DeepLatched { get; set; }

    /// <summary>
    /// Set by the director while this lens is the visible bubble of a fused
    /// group. Its OWN dog leaving the frame must not hide it then — the other
    /// dogs it displays are still on screen, and hiding the host would leave
    /// them with no lens at all.
    /// </summary>
    public bool HostsLiveComposite { get; set; }

    // ── fused badge anchor: where this dog's combo counter should sit while
    //    its dog is shown inside a fused bubble's band ─────────────────────
    VisualElement _landingChip;
    Color _landingAccent;
    bool _landingActive;
    readonly List<VisualElement> _columnDividers = new();
    int _dividerCount = -1;

    /// <summary>
    /// The artifact-style landing cue for the fused composite: the slot whose
    /// dog lands next carries a filled accent CIRCLE with a dark ▼ (plus the
    /// director tints that column's glass; the ▼ is the sticker arrow drawn in
    /// DrawLandingArrow), and thin divider lines separate
    /// the columns. No rectangular frame — the world-space panel clips
    /// children rectangularly and a frame poked out of the round glass.
    /// </summary>
    public void SetLandingHighlight(int index, int count, bool columns, Color accent)
    {
        if (_minimapCloseView == null) return;

        if (_landingChip == null || _landingChip.parent != _minimapCloseView)
        {
            _landingChip?.RemoveFromHierarchy();
            _landingChip = new VisualElement { pickingMode = PickingMode.Ignore };
            _landingChip.style.position = Position.Absolute;
            _landingChip.generateVisualContent += DrawLandingArrow;
            _minimapCloseView.Add(_landingChip);
            _dividerCount = -1;   // dividers died with the old tree too
        }

        // Thin dividers on every internal column boundary — the artifact's
        // "Linie in der Mitte".
        if (_dividerCount != (columns ? count : 0))
        {
            foreach (var d in _columnDividers) d.RemoveFromHierarchy();
            _columnDividers.Clear();
            if (columns)
            {
                for (int i = 1; i < count; i++)
                {
                    var d = new VisualElement { pickingMode = PickingMode.Ignore };
                    d.style.position = Position.Absolute;
                    d.style.left = Length.Percent(i * 100f / count);
                    d.style.top = Length.Percent(0f);
                    d.style.height = Length.Percent(100f);
                    d.style.width = 2f;
                    d.style.backgroundColor = new Color(1f, 1f, 1f, 0.07f);
                    _minimapCloseView.Add(d);
                    _columnDividers.Add(d);
                }
            }
            _dividerCount = columns ? count : 0;
            _landingChip.BringToFront();
        }

        float w = _minimapCloseView.resolvedStyle.width;
        float chip = float.IsNaN(w) || w < 1f ? 56f : w * 0.15f;
        float frac = 100f / Mathf.Max(1, count);
        _landingChip.style.width = chip;
        _landingChip.style.height = chip;

        if (columns)
        {
            // Centred in the landing column, low but safely inside the circle.
            float cxPct = (index + 0.5f) * frac;
            _landingChip.style.left = Length.Percent(cxPct);
            _landingChip.style.top = Length.Percent(80f);
            _landingChip.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
        }
        else
        {
            float cyPct = (count - 1 - index + 0.5f) * frac;
            _landingChip.style.left = Length.Percent(78f);
            _landingChip.style.top = Length.Percent(cyPct);
            _landingChip.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
        }

        _landingAccent = accent;
        _landingActive = true;
        _landingChip.style.display = DisplayStyle.Flex;
    }

    // The landing arrow, sticker style like the score card: a chunky ▼ in the
    // dog's colour, ink outline over a cream one, bobbing gently. Drawn on an
    // 80-unit box, the shape 64 wide, the cream rim filling the rest.
    static readonly Vector2[] s_arrow =
    {
        new(-16f, -30f), new(16f, -30f), new(16f, 0f), new(32f, 0f),
        new(0f, 34f), new(-32f, 0f), new(-16f, 0f),
    };
    static readonly Color s_arrowInk = new Color32(40, 0, 90, 255);
    static readonly Color s_arrowCream = new Color32(255, 248, 234, 255);
    // The leader has no partner accent (AccentColor falls back to white):
    // his arrow takes his orange, as on the rail.
    static readonly Color s_leaderArrow = new Color32(242, 155, 58, 255);
    float _landingBob;

    void DrawLandingArrow(MeshGenerationContext ctx)
    {
        var r = _landingChip.contentRect;
        if (r.width < 1f) return;
        float s = r.width / 80f;
        var c = new Vector2(r.width * 0.5f, r.height * 0.5f + _landingBob * 5f * s);
        var p = ctx.painter2D;
        p.lineJoin = LineJoin.Round;

        void Shape()
        {
            p.BeginPath();
            p.MoveTo(c + s_arrow[0] * s);
            for (int i = 1; i < s_arrow.Length; i++) p.LineTo(c + s_arrow[i] * s);
            p.ClosePath();
        }

        Shape();
        p.strokeColor = s_arrowCream;
        p.lineWidth = 16f * s;
        p.Stroke();
        Shape();
        var fill = _landingAccent == Color.white ? s_leaderArrow : _landingAccent;
        fill.a = 1f;
        p.fillColor = fill;
        p.Fill();
        p.strokeColor = s_arrowInk;
        p.lineWidth = 6f * s;
        p.Stroke();
        // a glint on the left of the stem
        p.BeginPath();
        p.MoveTo(c + new Vector2(-9f, -24f) * s);
        p.LineTo(c + new Vector2(-9f, 2f) * s);
        p.strokeColor = new Color(1f, 1f, 1f, 0.55f);
        p.lineWidth = 4f * s;
        p.lineCap = LineCap.Round;
        p.Stroke();
    }

    public void ClearLandingHighlight()
    {
        _landingActive = false;
        if (_landingChip != null) _landingChip.style.display = DisplayStyle.None;
        foreach (var d in _columnDividers) d.style.display = DisplayStyle.None;
    }

    Vector2 _badgeCentre;
    float _badgeRadius;
    int _badgeBand = -1;
    float _badgeSide;
    int _badgeSlot;
    int _badgeSlotCount;

    public void SetFusedBadgeAnchor(
        Vector2 centre, float radius, int band, float side, int slot, int slotCount)
    {
        _badgeCentre = centre;
        _badgeRadius = radius;
        _badgeBand = band;
        _badgeSide = side;
        _badgeSlot = slot;
        _badgeSlotCount = Mathf.Max(1, slotCount);
    }

    public void ClearFusedBadgeAnchor() => _badgeBand = -1;

    /// <summary>The docked side currently in use, or 0 while not docked.</summary>
    public float CurrentBadgeSide => _badgeBand >= 0 ? _badgeSide : 0f;

    /// <summary>
    /// The dog's lane, frozen at the first frame it was seen. Everything that
    /// orders things left-to-right (columns in the fused bubble, marker slots,
    /// counter sides) sorts by THIS — the live body x jitters with the physics
    /// and would let two close lanes swap their places mid-run.
    /// </summary>
    public float LaneAnchorX { get; private set; }
    bool _laneAnchored;

    /// <summary>
    /// While this dog is displayed inside a fused bubble, its combo counter
    /// docks beside that bubble — on the side its dog actually is (left dogs
    /// left, right dogs right), spread evenly among the counters sharing that
    /// side — instead of orbiting a dog that is visually inside the glass.
    /// </summary>
    public bool TryGetFusedBadgeAnchor(
        out Vector2 centre, out float radius, out float side, out int slot, out int slotCount)
    {
        centre = _badgeCentre;
        radius = _badgeRadius;
        side = _badgeSide;
        slot = _badgeSlot;
        slotCount = _badgeSlotCount;
        return _badgeBand >= 0;
    }

    Vector3 _baseScale;
    Camera _cam;
    Color? _partnerAccentColor;
    Vector3 _smoothedOffset;
    bool _offsetInitialized;
    PlayerController _registryDog;

    LensPlacement _layout;
    bool _layoutApplied;
    /// <summary>Seconds a released lens takes to be exactly back on its dog.</summary>
    const float HomeOverSeconds = 0.35f;

    Vector3 _smoothedLayoutPos;
    bool _layoutPosInitialized;
    float _homeBlend;
    int _layoutKey;
    Color _baseBorderColor;
    bool _baseBorderCaptured;
    Color _baseTint;
    bool _baseTintCaptured;
    Camera _closeUpCam;
    bool _closeUpCamResolved;
    float _baseCloseUpOrtho = 2f;
    Vector3 _closeUpBaseLocalPos;
    bool _splitActive;

    /// <summary>Every enabled lens — the lookup other systems use to reach a dog's lens.</summary>
    public static readonly List<MagnifiyingLens> All = new();

    /// <summary>The lens standing for this dog, or null.</summary>
    public static MagnifiyingLens ForDog(PlayerController dog)
    {
        if (dog == null) return null;
        for (int i = 0; i < All.Count; i++)
            if (All[i] != null && All[i].Dog == dog) return All[i];
        return null;
    }

    /// <summary>
    /// Dogs currently shown by a lens. Purely informational for other systems;
    /// the lens/marker hand-off is driven the other way round — see
    /// <see cref="UpdateMinimapVisibility"/>.
    /// </summary>
    static readonly HashSet<PlayerController> DogsWithVisibleLens = new();

    public static bool HasVisibleLensFor(PlayerController dog) =>
        dog != null && DogsWithVisibleLens.Contains(dog);

    void Awake()
    {
        _ui = GetComponent<UIDocument>();
        _baseScale = transform.localScale;
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        LensLayoutDirector.Register(this);
        GameplayEventBus.FlipHoldStarted += OnFlipHoldStarted;
        GameplayEventBus.FallenOffSurface += OnFallenOffSurface;
        GameplayEventBus.PlayerFell += OnPlayerFell;
    }

    void OnDisable()
    {
        All.Remove(this);
        LensLayoutDirector.Unregister(this);
        ClearSplitView();
        GameplayEventBus.FlipHoldStarted -= OnFlipHoldStarted;
        GameplayEventBus.FallenOffSurface -= OnFallenOffSurface;
        GameplayEventBus.PlayerFell -= OnPlayerFell;
        UnregisterVisibleLens();
    }

    void Start()
    {
        _cam = Camera.main;
        if (cameraHeightZoom == null)
            cameraHeightZoom = FindAnyObjectByType<CameraHeightZoom>();
        CacheRefs();
    }

    public void InitializePartner(
        PlayerController partner,
        RenderTexture texture,
        Vector3 lensOffset,
        Color accentColor)
    {
        trackedPlayer = partner;
        _registryDog = null;
        closeViewTexture = texture;
        _closeUpCamResolved = false;
        _closeUpCam = null;
        offset = lensOffset;
        destroyWhenTrackedPlayerFalls = true;
        _gameStarted = CrazyPanDogUIController.GameStarted;

        CacheRefs();
        _partnerAccentColor = accentColor;
        ApplyPartnerAccent();

        if (_gameStarted && partner != null && !partner.HasFallen)
            ShowLens();
    }

    void LateUpdate()
    {
        if (!_laneAnchored)
        {
            LaneAnchorX = DogStableCentre.x;
            _laneAnchored = true;
        }

        // UIDocument panels can rebuild their tree (panel-settings changes,
        // editor domain reloads) — cached element refs then point into a
        // discarded tree and every style write vanishes. Same guard as the
        // combo bubbles: re-query whenever the cached chrome is detached.
        if (_minimapChrome == null || _minimapChrome.panel == null)
        {
            _baseBorderCaptured = false;
            _baseTintCaptured = false;
            CacheRefs();
            if (_minimapChrome != null)
                _minimapChrome.style.display = _minimapVisible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        Transform trackTransform = ResolveTrackTransform();
        float trackX = trackTransform != null ? trackTransform.position.x : 0f;

        // Anchor on the dog's actual body in every mode. The old solo path lived
        // in "height space" (y = metres above the pan), which drifts far from
        // the dog's world position — the lens floated in the sky instead of
        // sitting on the dog.
        bool bodyAnchored = hoverAboveDogWithPartners;
        Transform body = ResolveBodyTransform();
        Vector3 anchor;
        if (bodyAnchored && body != null)
        {
            // Anchor on the physics centre of mass — the body transform sits
            // visibly offset from the sprite, which parked the bubble beside
            // the dog instead of above it.
            var rb2d = body.GetComponent<Rigidbody2D>();
            Vector2 centre = rb2d != null ? rb2d.worldCenterOfMass : (Vector2)body.position;
            anchor = new Vector3(centre.x, centre.y, AnchorZ);
        }
        else
        {
            anchor = new Vector3(trackX, GetTrackingHeight(), AnchorZ);
        }

        Vector3 targetOffset = ComputeTargetOffset(trackX, bodyAnchored && body != null);
        if (!_offsetInitialized)
        {
            _smoothedOffset = targetOffset;
            _offsetInitialized = true;
        }
        _smoothedOffset = Vector3.Lerp(
            _smoothedOffset, targetOffset, Time.deltaTime * placementLerpSpeed);

        // No frustum clamp: its margin scaled with the camera zoom
        // (lensWorldRadius * ScreenSizeScaleFactor / overallSizeMultiplier —
        // ~55 world units at a wide zoom), so the lens stopped dead that far
        // from the screen edge while its dog flew on toward the pan, then
        // snapped back once the dog re-entered the allowed band. The lens
        // simply follows its dog now and hides when the dog leaves the frame.
        // A director-supplied position replaces the dog anchor, but is eased into
        // rather than snapped to — joining a fused group is a move, and a bubble
        // that teleports reads as a bug. The way BACK is a fixed-time blend:
        // an exponential chase of a moving dog never catches it (the lag is
        // velocity/lerpSpeed, and the old 1cm release threshold was never met),
        // which left every lens that had ever fused trailing beside its dog.
        Vector3 restTarget = anchor + _smoothedOffset;

        if (_layoutApplied && _layout.Position.HasValue)
        {
            if (!_layoutPosInitialized)
            {
                _smoothedLayoutPos = restTarget;
                _layoutPosInitialized = true;
            }
            _homeBlend = 1f;
            _smoothedLayoutPos = Vector3.Lerp(
                _smoothedLayoutPos, _layout.Position.Value + _smoothedOffset,
                Time.deltaTime * placementLerpSpeed);
            transform.position = _smoothedLayoutPos;
        }
        else if (_layoutPosInitialized)
        {
            // Released: glide home over HomeOverSeconds, then follow exactly.
            _homeBlend = Mathf.MoveTowards(_homeBlend, 0f, Time.deltaTime / HomeOverSeconds);
            _smoothedLayoutPos = Vector3.Lerp(
                _smoothedLayoutPos, restTarget, Time.deltaTime * placementLerpSpeed);
            transform.position = Vector3.Lerp(restTarget, _smoothedLayoutPos, _homeBlend);
            if (_homeBlend <= 0f) _layoutPosInitialized = false;
        }
        else
        {
            transform.position = restTarget;
        }
        if (_layoutApplied) transform.position += _layout.Nudge;

        if (_landingActive && _landingChip != null)
        {
            _landingBob = Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.1f);
            _landingChip.MarkDirtyRepaint();
            foreach (var d in _columnDividers) d.style.display = DisplayStyle.Flex;
        }

        UpdateMinimapVisibility();
        MaintainConstantScreenSize();
        ApplyBorderFade(_layoutApplied ? _layout.BorderFade : 0f);
        ApplyOpacity(_layoutApplied ? _layout.Opacity : 1f);
        ApplyFusionTint(
            _layoutApplied ? _layout.FusionTint : Color.white,
            _layoutApplied ? _layout.TintBlend : 0f);
    }

    /// <summary>Fade the whole bubble — chrome, picture and all.</summary>
    void ApplyOpacity(float o)
    {
        if (_minimapChrome == null) return;
        _minimapChrome.style.opacity = Mathf.Clamp01(o);
    }

    /// <summary>
    /// Drag the lobe's fill toward the group's colour as it fuses, so the lobes
    /// stop reading as separate discs pressed together.
    /// </summary>
    void ApplyFusionTint(Color target, float t)
    {
        if (_minimapCloseView == null) return;

        if (!_baseTintCaptured)
        {
            _baseTint = Color.white;   // clear glass; the dog carries its own colour
            _baseTintCaptured = true;
        }

        _minimapCloseView.style.unityBackgroundImageTintColor =
            Color.Lerp(_baseTint, target, Mathf.Clamp01(t));
    }

    /// <summary>
    /// Thin the outline as the bubble fuses. Captured once from whatever the
    /// USS or the partner accent resolved to, so this works for the primary
    /// lens and the tinted partner lenses alike.
    /// </summary>
    void ApplyBorderFade(float fade)
    {
        if (_minimapChrome == null) return;

        if (!_baseBorderCaptured)
        {
            _baseBorderColor = _minimapChrome.resolvedStyle.borderTopColor;   // the ink edge
            if (_baseBorderColor.a <= 0.001f) _baseBorderColor = Color.white;
            _baseBorderCaptured = true;
        }

        Color c = _baseBorderColor;
        c.a *= Mathf.Clamp01(1f - Mathf.Clamp01(fade) * borderFadeAmount);
        _minimapChrome.style.borderTopColor =
            _minimapChrome.style.borderBottomColor =
                _minimapChrome.style.borderLeftColor =
                    _minimapChrome.style.borderRightColor = c;
    }

    /// <summary>
    /// The physically simulated body (the sprite the player actually sees). The
    /// PlayerRoot can drift from it, so callout and side-aware anchoring must not
    /// use the root.
    /// </summary>
    Transform ResolveBodyTransform()
    {
        if (trackedPlayer != null && !trackedPlayer.HasFallen)
            return trackedPlayer.transform;
        return followTarget;
    }

    Transform ResolveTrackTransform()
    {
        if (trackedPlayer != null && !trackedPlayer.HasFallen)
            return trackedPlayer.PlayerRoot;

        return followTarget;
    }

    float GetTrackingHeight()
    {
        if (trackedPlayer != null && !trackedPlayer.HasFallen)
            return trackedPlayer.HeightAbovePlaySurface;

        return GameplayEventBus.HeightAbovePlaySurface;
    }

    void MaintainConstantScreenSize()
    {
        if (_cam == null || !_cam.orthographic) return;

        float zoomBase = referenceOrthoSize;
        float zoomCurrent = _cam.orthographicSize;

        if (cameraHeightZoom != null)
        {
            zoomBase = cameraHeightZoom.BaseOrthoSize;
            zoomCurrent = cameraHeightZoom.CurrentOrthoSize;
        }

        if (zoomBase <= 0f) return;

        float scaleFactor = (zoomCurrent / zoomBase) * overallSizeMultiplier;

        // ScreenSizeScaleFactor stays the un-laid-out value: other placement
        // maths is expressed in terms of it and must not shrink with the lane.
        ScreenSizeScaleFactor = scaleFactor;

        // Applied directly: the director animates the scale itself (squash,
        // wobble), and smoothing on top of an animation flattens it into mush.
        float layoutScale = _layoutApplied ? Mathf.Max(0.01f, _layout.ScaleMultiplier) : 1f;
        Vector2 axis = _layoutApplied && _layout.ScaleXY != Vector2.zero ? _layout.ScaleXY : Vector2.one;
        LayoutScaleApplied = layoutScale * Mathf.Min(Mathf.Abs(axis.x), Mathf.Abs(axis.y));
        Vector3 s = _baseScale * (scaleFactor * layoutScale);
        s.x *= axis.x;
        s.y *= axis.y;
        transform.localScale = s;
    }

    void CacheRefs()
    {
        VisualElement root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;

        _minimapChrome = root.Q<VisualElement>("minimap-chrome");
        _minimapCloseView = root.Q<VisualElement>("minimap-close-view");

        if (_minimapCloseView != null && closeViewTexture != null)
            _minimapCloseView.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(closeViewTexture));

        if (_minimapChrome != null && !_minimapVisible)
            _minimapChrome.style.display = DisplayStyle.None;

        ApplyPartnerAccent();
    }

    // Same saturated hue as the dog's flip ring and edge tab.
    static Color RingColour(Color accent)
    {
        Color.RGBToHSV(accent, out float h, out float s, out float v);
        return Color.HSVToRGB(h, Mathf.Max(s, 0.55f), Mathf.Max(v, 0.95f));
    }

    void ApplyPartnerAccent()
    {
        if (!_partnerAccentColor.HasValue) return;

        // Sticker lens: the rim between the ink edge and the glass wears the
        // dog's ring colour. The glass itself stays clear, the dog is already
        // recoloured.
        if (_minimapChrome != null)
            _minimapChrome.style.backgroundColor = RingColour(_partnerAccentColor.Value);
    }

    void OnFlipHoldStarted()
    {
        _gameStarted = true;
    }

    void OnFallenOffSurface()
    {
        _gameStarted = false;
        HideLens();
    }

    void OnPlayerFell(PlayerController player)
    {
        if (trackedPlayer == null || player != trackedPlayer)
            return;

        HideLens();
        if (destroyWhenTrackedPlayerFalls)
            Destroy(gameObject);
    }


    Vector3 ComputeTargetOffset(float trackX, bool bodyAnchored)
    {
        if (!bodyAnchored)
            return offset;

        // Hover just above the dog, nudged slightly toward screen centre. Close
        // enough that bubble and dog read as one unit — no connector chrome.
        float camX = _cam != null ? _cam.transform.position.x : 0f;
        float inward = trackX >= camX ? -1f : 1f;
        float zoomRatio = overallSizeMultiplier > 0f
            ? ScreenSizeScaleFactor / overallSizeMultiplier
            : 1f;

        return new Vector3(inward * hoverInwardNudge * zoomRatio, hoverUp * zoomRatio, offset.z);
    }

    /// <summary>
    /// The lens shows its dog only while that dog is on screen. Once the dog
    /// leaves the frame the edge marker represents it instead and the lens
    /// disappears completely — it must never park at the screen edge standing
    /// in for a dog that is elsewhere. The marker's own hysteresis is the
    /// single source of truth for "off screen", so exactly one of the two is
    /// showing at any moment.
    ///
    /// Solo (no partners yet) it additionally waits for the run's peak to pass
    /// soloAppearHeightMeters — early on the dog is big and centred, and a lens
    /// is just noise. Peak-based, so it does not flicker on every bounce.
    /// </summary>
    void UpdateMinimapVisibility()
    {
        if (_minimapChrome == null) return;

        bool show = _gameStarted && (trackedPlayer == null || !trackedPlayer.HasFallen);

        if (show && !GameplayEventBus.PartnersActive)
            show = GameplayEventBus.PeakHeightAbovePlaySurface >= soloAppearHeightMeters;

        if (show && !HostsLiveComposite && OffscreenDogIndicators.IsMarked(RegistryDog()))
            show = false;

        // A dog already under a pan's glass (PanLenses) is shown large there.
        if (show && CoveredDogs.Count > 0 && CoveredDogs.Contains(RegistryDog()))
            show = false;

        // Set while the group is fused into one bubble that is not this one —
        // that bubble shows this lens's dog in its own band, so nothing is lost.
        if (_layoutApplied && _layout.Hidden) show = false;

        SetMinimapVisible(show);
    }

    void SetMinimapVisible(bool show)
    {
        if (show == _minimapVisible) return;

        _minimapVisible = show;
        if (show)
            ShowLens();
        else
            HideLens();
    }

    void ShowLens()
    {
        _minimapVisible = true;
        RegisterVisibleLens();
        if (_minimapChrome == null) return;
        _minimapChrome.style.display = DisplayStyle.Flex;
        _minimapChrome.AddToClassList("minimap-visible");
    }

    void HideLens()
    {
        _minimapVisible = false;
        UnregisterVisibleLens();
        if (_minimapChrome == null) return;
        _minimapChrome.RemoveFromClassList("minimap-visible");
        _minimapChrome.style.display = DisplayStyle.None;
    }

    /// <summary>
    /// The dog this lens stands for, for the marker hand-off registry. Partner
    /// lenses know it directly; the primary lens only has a followTarget
    /// transform, so the controller is looked up around it.
    /// </summary>
    PlayerController RegistryDog()
    {
        if (_registryDog != null) return _registryDog;

        _registryDog = trackedPlayer;
        if (_registryDog == null && followTarget != null)
        {
            _registryDog = followTarget.GetComponentInChildren<PlayerController>();
            if (_registryDog == null)
                _registryDog = followTarget.GetComponentInParent<PlayerController>();
        }
        return _registryDog;
    }

    void RegisterVisibleLens()
    {
        // Statics outlive scene reloads; drop entries whose dog is gone.
        DogsWithVisibleLens.RemoveWhere(d => d == null);

        var dog = RegistryDog();
        if (dog != null)
            DogsWithVisibleLens.Add(dog);
    }

    void UnregisterVisibleLens()
    {
        if (_registryDog != null)
            DogsWithVisibleLens.Remove(_registryDog);
    }
}
