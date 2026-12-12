using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UIElements;

/// <summary>How a newly unlocked dog is announced.</summary>
public enum PartnerIntroStyle
{
    /// <summary>The original centre-stage text slam.</summary>
    Banner,
    /// <summary>Smash-style: slow-mo, letterbox bars, silhouette meets headline.</summary>
    Challenger,
}

[RequireComponent(typeof(UIDocument))]
[DefaultExecutionOrder(100)]
public class CrazyPanDogUIController : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern System.IntPtr NamePrompt_Show(string message, string defaultValue);
#endif

    [SerializeField] float introSeconds = 0.28f;
    [SerializeField] float holdSeconds = 0.42f;
    [SerializeField] float fadeOutSeconds = 0.22f;
    [SerializeField] float jitterPixels = 22f;
    [SerializeField] float liveCountPulseScale = 1.32f;
    [SerializeField] float liveCountPulseDuration = 0.22f;
    [SerializeField] float promptBlinkInterval = 0.8f;

    [Header("World Flip Combo")]
    [SerializeField] PanelSettings flipComboPanelSettings;
    [SerializeField] VisualTreeAsset flipComboWorldTree;
    [Tooltip("Added to (0, HeightAbovePlaySurface, 0). Z puts it behind the player.")]
    [SerializeField] Vector3 liveCounterWorldOffset = new Vector3(0f, 2.5f, -2.8f);
    [Tooltip("Target offset when the lens first appears; scales up with lens zoom after that.")]
    [SerializeField] Vector3 liveCounterLensWorldOffset = new Vector3(2f, 5f, -2.8f);
    [SerializeField] float liveCounterLensOffsetBlendSeconds = 0.3f;
    [SerializeField] MagnifiyingLens magnifyingLens;
    [Tooltip("On-screen growth of the combo bubble per unit of camera zoom-out (zoomRatio - 1). 0 keeps the old constant screen size. Keep small — this compounds over a whole run's zoom range, and zoom ratios reach ~30+ in a good run.")]
    [SerializeField] float comboZoomScaleBoost = 0.015f;
    [Tooltip("Cap on that growth — the bubble never gets more than this factor bigger on screen.")]
    [SerializeField] float comboZoomScaleBoostMax = 1.25f;
    [Tooltip("Base on-screen size of the combo bubble, as a scale factor per camera zoom unit. Screen size stays constant regardless of zoom or dog count.")]
    [SerializeField] float comboScreenScale = 0.65f;
    [Tooltip("Size of a partner dog's own combo bubble relative to the primary one — several counters on screen must not overload the frame.")]
    [SerializeField, Range(0.3f, 1.2f)] float partnerComboScale = 1f;

    [Header("Flip Combo Constant Screen Size")]
    [FormerlySerializedAs("flipComboReferenceOrthoSize")]
    [SerializeField] float referenceOrthoSize = 12.12f;
    [FormerlySerializedAs("flipComboWorldScale")]
    [SerializeField, Range(0.05f, 2f)] float overallSizeMultiplier = 0.35f;
    [SerializeField] CameraHeightZoom cameraHeightZoom;

    [Header("Combo Counter Motion")]
    [Tooltip("Distance from the dog to its counter, as a fraction of half screen height. This is a RADIUS: it never changes during a jump. Only the angle around the dog moves.")]
    [SerializeField, Range(0.05f, 0.6f)] float comboOrbitRadiusFraction = 0.2f;
    [Tooltip("Angle in degrees measured from straight DOWN. The counter holds here while the dog climbs and at its peak: near zero is directly under the dog, a small value nudges it to the dog's side.")]
    [SerializeField, Range(0f, 90f)] float comboOrbitLowAngle = 22f;
    [Tooltip("Angle in degrees at landing. 90 is level with the dog, above that swings it up: 135 puts the counter at the dog's upper right (or upper left) as it reaches the pan.")]
    [SerializeField, Range(45f, 175f)] float comboOrbitHighAngle = 135f;
    [Tooltip("Progress through the jump at which the counter starts travelling up the circle. Below this it stays parked under the dog, so the climb and the peak are calm and the whole sweep happens on the way down.")]
    [SerializeField, Range(0f, 0.9f)] float comboOrbitSweepStart = 0.45f;
    [Tooltip("How quickly the counter glides along the arc path. Low is floaty, high is glued.")]
    [SerializeField] float comboTrailLerpSpeed = 8f;
    [Tooltip("How far past screen centre the dog must be before its counter switches sides. Stops the bubble flipping back and forth around the middle.")]
    [SerializeField, Range(0f, 0.4f)] float comboSideFlipHysteresis = 0.08f;

    [Header("Partner Intro")]
    [Tooltip("How a new dog joining the pack is announced. Banner is the original text slam; Challenger is the slow-mo letterbox reveal.")]
    [SerializeField] PartnerIntroStyle partnerIntroStyle = PartnerIntroStyle.Challenger;
    [Tooltip("Silhouette for the Challenger intro. Left empty, the primary dog's own sprite is used.")]
    [SerializeField] Sprite partnerIntroSilhouette;
    [Tooltip("Slow-motion factor during the Challenger intro. A hard freeze (0) reads as a hitch in a game that never stops moving, so this stays above zero.")]
    [SerializeField, Range(0.05f, 1f)] float challengerTimeScale = 0.15f;

    const float FlipComboWorldPanelWidth = 600f;
    const float MagnifyingLensWorldPanelWidth = 300f;

    [Header("Altitude (optional)")]
    [SerializeField] Transform altitudePlayer;
    [SerializeField] Collider2D altitudeGroundCollider;

    [Header("Gameplay")]
    [SerializeField] PlayerController playerController;

    [Header("Audio")]
    [SerializeField] AudioSource musicSource;
    [SerializeField] AudioSource sfxSource;

    [Header("Minimap")]
    [SerializeField] RenderTexture closeViewTexture;
    [SerializeField] float minimapCloseViewMinHeightMeters = 6f;

    [Header("Game Over Reveal")]
    [SerializeField] float gameOverScoreCountSeconds = 1.05f;
    [SerializeField] float gameOverScorePunchSeconds = 0.22f;
    [SerializeField] float gameOverRankRevealDelay = 0.12f;
    [SerializeField] float gameOverRankRevealSeconds = 0.35f;
    [Tooltip("Delay (seconds) between FallenOffSurface and the overlay appearing.")]
    [SerializeField] float gameOverShowDelaySeconds = 1.0f;

    [Header("Finite End Mode (GameWithEnd scene)")]
    [Tooltip("When true: progress shown as percent, win condition active, scoring switches to time-to-goal.")]
    [SerializeField] bool useFiniteEndMode;
    [SerializeField] float goalHeightMeters = 1000f;
    [SerializeField] float endOverlayFadeSeconds = 0.6f;
    [SerializeField] float endUfoBoardDelaySeconds = 0.4f;
    [SerializeField] float endUfoBoardSeconds = 6f;
    [SerializeField] float endUfoBoardScaleEnd = 0.2f;
    [SerializeField] float endUfoBoardRiseMeters = 40f;
    [SerializeField] float endCreditsHoldSeconds = 22f;
    [SerializeField] float endStatsRevealFadeSeconds = 0.45f;
    [SerializeField] Transform endSequencePlayerRoot;
    [SerializeField] Transform ufoBeamTarget;
    [SerializeField] Vector3 ufoBeamWorldOffset = Vector3.zero;

    UIDocument _ui;
    UIDocument _worldFlipComboUi;
    Transform _worldFlipComboTransform;
    Vector3 _flipComboBaseScale = Vector3.one;

    // start screen
    VisualElement _startScreen;
    VisualElement _titleWrap;
    VisualElement _startBottomBar;
    VisualElement _playPrompt;
    Button _btnProfile;
    Label _labelProfileName;
    Button _btnOptions;
    Button _btnLeaderboard;

    // overlays
    VisualElement _optionsOverlay;
    VisualElement _leaderboardOverlay;
    VisualElement _playerOverlay;
    SkinPicker _skinPicker;
    UILocalizer _localizer;
    RunJuiceOverlay _runJuice;
    VisualElement _skinPickerCard;
    Button _btnPlayerClose, _btnPlayerX, _btnPlayerEdit, _btnOptionsX, _btnScoresX, _btnTutorial;
    Label _playerBest, _playerRank, _playerRuns, _playerNameLabel;
    Slider _sliderSound;
    Button _btnSoundToggle;
    VisualElement _soundRow;
    Label _labelSoundPct;
    Label _gameOverTip, _gameOverHeightValue;
    VisualElement _gameOverDogYou, _gameOverDogRight;
    TextField _inputPlayerName;
    TouchScreenKeyboard _nameKeyboard;
    int _maxDogsThisRun = 1;
    float _lastFailAngle = float.NaN;   // angle of the dog that actually crashed
    Label _scoreSubLabel;
    VisualElement _scoreWrap;
    VisualElement _liveBar;
    Label _comboDogsChip;
    VisualElement _liveStack;
    readonly System.Collections.Generic.List<VisualElement> _ringDots = new();
    MultiPlayerJuggleController _juggle;
    bool _bubbleTallyActive;
    VisualElement _comboPanel, _comboPanelRows;
    Label _comboPanelTotal, _comboPanelMult;
    readonly System.Collections.Generic.List<VisualElement> _comboPanelRowEls = new();
    Label _partnerBanner;
    VisualElement _screenFlash;
    UIConfetti _uiConfetti;
    Coroutine _spawnSpectacle;

    float _liveCounterArcU;
    Vector3 _liveCounterSmoothedPos;
    bool _liveCounterPosInit;
    float _liveCounterLaunchVy;
    float _liveCounterPrevVy;
    float _liveCounterApexHeight;
    float _liveCounterBurstHoldUntil;
    bool _liveCounterWasHeld;
    float _liveCounterSide = 1f;

    VisualElement _partnerIntro;
    VisualElement _introBarTop;
    VisualElement _introBarBottom;
    VisualElement _introSilhouette;
    VisualElement _introShockwave;
    VisualElement[] _introStreaks;
    Label _introHeadline;

    // True only while a Challenger intro is holding the slow-mo. Game-over
    // clears it so the intro cannot undo the end-screen's own freeze.
    bool _introTimeScaleOwned;
    Button _btnOptionsClose;
    Button _btnLeaderboardClose;
    VisualElement _leaderboardList;

    VisualElement _gameOverOverlay;
    VisualElement _gameOverScoreBlock;
    Label _gameOverScore;
    Label _gameOverScoreSub;
    VisualElement _gameOverAngleRow;
    Label _gameOverAngleValue;
    Label _gameOverAngleSafe;
    VisualElement _gameOverRankBadge;
    Label _gameOverRankCaption;
    VisualElement _gameOverRankValueRow;
    Label _gameOverRankNumber;
    Label _gameOverRankFallback;
    VisualElement _gameOverLeaderboardList;
    VisualElement _gameOverExtraStats;
    VisualElement _gameOverTimeRow;
    Label _gameOverTimeValue;
    Button _btnGameOverRestart;
    VisualElement _cheeringCrowd;

    // game hud
    VisualElement _gameHud;
    VisualElement _liveWrap;
    VisualElement _liveAuraInner;
    VisualElement _liveAuraOuter;
    Label _liveLabel;
    VisualElement _meterFill;
    Label _liveMilestoneLabel;
    VisualElement _altitudeWrap;
    Label _altitudeLabel;
    Label _altitudePeakLabel;
    float _runPeakHeight;
    Label _scoreLabel;
    VisualElement _minimapChrome;
    Image _minimapCloseView;

    Camera _cachedCam;
    Coroutine _punchRoutine;
    Coroutine _milestoneRoutine;
    Coroutine _gameOverRevealRoutine;
    Coroutine _gameOverDelayRoutine;
    Coroutine _endFlowRoutine;

    int _lastLiveFlipFloor = -1;
    int _totalFlips;
    int _runCleanLandings, _runLandedFlips;   // for the game-over tip
    bool _gameStarted;
    bool _overlayOpen;
    bool _gameOverOpen;
    bool _minimapVisible;
    bool _startScreenTouchHeld;
    int _overlayClosedFrame = -10;

    // finite-mode end UI
    VisualElement _gameEndOverlay;
    VisualElement _gameEndCredits;
    Label _endStatFlips;
    Label _endStatPerfect;
    Label _endNewBest;

    // finite-mode per-run stats
    int _runPerfectFlips;
    int _runPerfectStreak;
    float _runStartTime;
    bool _gameWon;
    bool _isFiniteWinReveal;
    float _winRunTime;
    int _winFlips;
    int _winPerfect;
    int _winRank;
    EndFlowPhase _endPhase = EndFlowPhase.None;
    bool _perfectStreakMedalAwarded;

    enum EndFlowPhase { None, UfoBoarding, Credits, Actions }
    float _flipComboOffsetBlend;
    bool _flipComboLensClassApplied;
    float _lensOffsetReferenceZoomRatio = 1f;
    bool _lensOffsetReferenceCaptured;
    Coroutine _promptBlink;
    Rect _lastSafeArea;

    static readonly string[] TierClasses =
    {
        "tier-live-zero", "tier-low", "tier-mid", "tier-high", "tier-hype", "tier-god"
    };

    static readonly string[] MilestoneClasses =
    {
        "ms-1", "ms-2", "ms-3", "ms-4", "ms-5"
    };

    // (threshold, word, milestone-class)
    static readonly (int threshold, string word, string cls)[] LiveMilestones =
    {
        (5,   "STREAK!",   "ms-1"),
        (10,  "ON FIRE!",  "ms-2"),
        (20,  "BLAZING!",  "ms-3"),
        (50,  "INSANE!",   "ms-4"),
        (100, "LEGEND!",   "ms-5"),
    };


    const int LeaderboardMetricVersion = 3;   // 3: the run score (flips, height, perfects, dogs) replaces height × dogs

    /// <summary>
    /// True when a UI overlay is open. PlayerController should check this
    /// and ignore input while it's true.
    /// </summary>
    public static bool InputBlocked
    {
        get => _inputBlocked || _pauseBlocksInput;
        internal set => _inputBlocked = value;
    }
    static bool _inputBlocked;
    // Kept apart from the flag above: the game's own flows set and clear that
    // one while a pause is up, and a pause must not hand back a stale value.
    static bool _pauseBlocksInput;

    public static bool GameStarted { get; private set; }

    static CrazyPanDogUIController _instance;

    /// <summary>
    /// True when the pointer is over an interactive UI button. PlayerController
    /// checks this so a tap-to-rotate anywhere on screen still leaves the
    /// start-screen / game-over buttons clickable.
    /// </summary>
    public static bool PointerOverUiButton(Vector2 screenPos)
    {
        var inst = _instance;
        if (inst == null || inst._ui == null) return false;
        VisualElement root = inst._ui.rootVisualElement;
        if (root == null || root.panel == null) return false;

        Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, screenPos);
        VisualElement picked = root.panel.Pick(panelPos);
        while (picked != null)
        {
            if (picked is Button) return true;
            picked = picked.parent;
        }
        return false;
    }

    void Awake()
    {
        _baseFixedDelta = Time.fixedDeltaTime;
        _ui = GetComponent<UIDocument>();
        UseOwnPanelSettings();
        EnsureWorldFlipComboUi();
#if UNITY_IOS || UNITY_ANDROID
        // Phones default to 30 fps; vSyncCount is ignored there.
        Application.targetFrameRate = 60;
#endif
        if (useFiniteEndMode)
            NewgroundsApi.Init();
    }

    void OnEnable()
    {
        _instance = this;
        _screenShape = -1;
        GameplayEventBus.TrampolineLanding += OnTrampolineLanding;
        GameplayEventBus.AirborneFlipProgress += OnAirborneFlipProgress;
        GameplayEventBus.TotalLifetimeFlipsChanged += OnTotalFlipsChanged;
        GameplayEventBus.FlipHoldStarted += OnFlipHoldStarted;
        GameplayEventBus.FallenOffSurface += OnFallenOffSurface;
        GameplayEventBus.PartnersUnlocked += OnPartnersUnlocked;
        GameplayEventBus.PerfectLanding += OnPerfectLandingForRun;

        CacheAllRefs();
        SetupStartScreen();
    }

    void OnDisable()
    {
        GameplayEventBus.TrampolineLanding -= OnTrampolineLanding;
        GameplayEventBus.AirborneFlipProgress -= OnAirborneFlipProgress;
        GameplayEventBus.TotalLifetimeFlipsChanged -= OnTotalFlipsChanged;
        GameplayEventBus.FlipHoldStarted -= OnFlipHoldStarted;
        GameplayEventBus.FallenOffSurface -= OnFallenOffSurface;
        GameplayEventBus.PartnersUnlocked -= OnPartnersUnlocked;
        GameplayEventBus.PerfectLanding -= OnPerfectLandingForRun;

        UnbindButtons();
        _localizer?.Dispose();
        _localizer = null;
        _skinPicker?.Dispose();
        _skinPicker = null;
        ReleaseIntroTimeScale();
        InputBlocked = false;
        _pauseBlocksInput = false;
        if (_instance == this) _instance = null;
    }

    void Start()
    {
        if (cameraHeightZoom == null)
            cameraHeightZoom = FindAnyObjectByType<CameraHeightZoom>();
        if (playerController == null)
            playerController = FindAnyObjectByType<PlayerController>();
        if (FindAnyObjectByType<DogSkins>() == null)
            gameObject.AddComponent<DogSkins>();
        CacheAllRefs();
    }

    void Update()
    {
        PollNativeNameKeyboard();
        UpdateComboPanel();

        bool spacePressed = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        var pointer = UnityEngine.InputSystem.Pointer.current; // disambiguate from System.Reflection.Pointer
        bool tapped = pointer != null && pointer.press.wasPressedThisFrame;

        if (UpdatePause(spacePressed, tapped, pointer)) return;
        if (UpdateLogoIntro(spacePressed, tapped)) return;

        // UFO boarding: space or tap skips straight to credits.
        if (_endPhase == EndFlowPhase.UfoBoarding)
        {
            if (spacePressed || tapped)
                SkipUfoBoardingToCredits();
            return;
        }

        // Credits phase: space or tap skips to the win reveal.
        if (_endPhase == EndFlowPhase.Credits)
        {
            if (spacePressed || tapped)
                SkipCreditsToReveal();
            return;
        }

        // Win reveal (Actions phase) or game-over screen: space restarts
        // (touch uses the TRY AGAIN button to avoid accidental restarts).
        if (_endPhase == EndFlowPhase.Actions || _gameOverOpen)
        {
            if (spacePressed)
                OnGameOverRestartClicked();
        }

        CheckManualButtonTaps();

        // Release external flip held that was started by start-screen touch.
        if (_startScreenTouchHeld && (pointer == null || !pointer.press.isPressed))
        {
            playerController?.SetExternalFlipHeld(false);
            _startScreenTouchHeld = false;
        }
    }

    // ───────── logo intro ─────────

    // Once per app launch: a restart reloads the scene and must go straight
    // to the title.
    static bool s_logoIntroPlayed;
    VisualElement _logoIntro, _logoIntroLogo;
    TitleLogoSprite _titleLogoSprite;

    /// <summary>
    /// The logo is drawn in the world behind the attract dog (see TitleLogoSprite);
    /// the UI element only keeps its place in the layout.
    /// </summary>
    void StartTitleLogoSprite()
    {
        if (_titleLogoSprite != null || _titleWrap == null) return;
        var titleImage = _titleWrap.Q<VisualElement>(className: "title-image");
        if (titleImage == null) return;
        var dogRenderer = playerController != null ? playerController.GetComponentInChildren<SpriteRenderer>() : null;
        _titleLogoSprite = TitleLogoSprite.Create(titleImage, dogRenderer != null ? dogRenderer.sharedMaterial : null);
    }
    float _logoIntroT;
    bool _logoIntroPlaced;
    float _logoIntroLift;   // panel units from the title spot up/down to the screen's centre

    const float IntroPopSeconds = 0.45f;
    const float IntroHoldUntil = 1.25f;
    const float IntroEndSeconds = 1.7f;
    const float IntroBigScale = 1.2f;
    // Warm and light: the logo's outline is dark ink and vanished on plum.
    static readonly Color IntroBackground = new Color(1f, 0.906f, 0.66f);
    // The iOS launch screen (Textures/LaunchScreen.png) is these rays with the
    // logo at IntroBigScale in the middle, so the intro picks up where it ends.
    const string IntroRays = "LaunchRays";

    /// <summary>
    /// The title logo used to be the first thing to fade: the attract dog flies
    /// through its band the whole time. On launch it now gets a moment of its
    /// own — it pops in big over a plum screen, holds, then shrinks into its
    /// title spot while the screen clears. A tap skips ahead to the hand-over.
    /// </summary>
    bool _logoIntroOverScene;

    /// <summary>
    /// After the opening fly-in: the same logo hand-over as the launch intro
    /// (pop big in the middle, hold, glide up into the title spot), played
    /// over the scene instead of over the ray backdrop.
    /// </summary>
    public void PlayLogoOverScene()
    {
        s_logoIntroPlayed = false;
        _logoIntroOverScene = true;
        StartLogoIntro();
        _logoIntroT = 0f;
        if (_logoIntro != null)
        {
            _logoIntro.style.backgroundColor = Color.clear;
            _logoIntro.style.unityBackgroundImageTintColor = Color.clear;
        }
    }

    void StartLogoIntro()
    {
        if (s_logoIntroPlayed || _logoIntro != null) return;
        var root = _ui != null ? _ui.rootVisualElement : null;
        var titleImage = _titleWrap != null ? _titleWrap.Q<VisualElement>(className: "title-image") : null;
        if (root == null || titleImage == null) { s_logoIntroPlayed = true; return; }

        _logoIntro = new VisualElement { pickingMode = PickingMode.Position };
        _logoIntro.style.position = Position.Absolute;
        _logoIntro.style.left = _logoIntro.style.top = _logoIntro.style.right = _logoIntro.style.bottom = 0f;
        _logoIntro.style.backgroundColor = IntroBackground;
        var rays = Resources.Load<Texture2D>(IntroRays);
        if (rays != null)
        {
            _logoIntro.style.backgroundImage = rays;
            _logoIntro.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        }

        _logoIntroLogo = new VisualElement { pickingMode = PickingMode.Ignore };
        _logoIntroLogo.style.position = Position.Absolute;
        _logoIntroLogo.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        _logoIntroLogo.style.opacity = 0f;
        _logoIntro.Add(_logoIntroLogo);
        root.Add(_logoIntro);

        // Starts at the hold: the launch screen already showed the logo standing.
        _logoIntroT = IntroPopSeconds;
        _logoIntroPlaced = false;
        _overlayOpen = true;
        InputBlocked = true;
    }

    /// <summary>True while the intro owns this frame.</summary>
    bool UpdateLogoIntro(bool spacePressed, bool tapped)
    {
        if (_logoIntro == null) return false;

        // Lay the copy exactly over the real logo, once layout has run.
        if (!_logoIntroPlaced)
        {
            var titleImage = _titleWrap != null ? _titleWrap.Q<VisualElement>(className: "title-image") : null;
            var bound = titleImage != null ? titleImage.worldBound : Rect.zero;
            if (bound.width < 1f || float.IsNaN(bound.width)) return true;
            var local = _logoIntro.WorldToLocal(bound);
            // Read here, not in StartLogoIntro: before the first layout pass the
            // style is unresolved and the copy would get no image.
            _logoIntroLogo.style.backgroundImage = titleImage.resolvedStyle.backgroundImage;
            _logoIntroLogo.style.left = local.x;
            _logoIntroLogo.style.top = local.y;
            _logoIntroLogo.style.width = local.width;
            _logoIntroLogo.style.height = local.height;
            // The intro plays in the middle of the screen and travels up into
            // the title spot during the hand-over.
            // The intro element itself has no layout yet in this frame; its parent does.
            float screenH = _logoIntro.parent != null ? _logoIntro.parent.layout.height : 0f;
            _logoIntroLift = float.IsNaN(screenH) || screenH <= 0f ? 0f : screenH * 0.5f - (local.y + local.height * 0.5f);
            _logoIntroPlaced = true;
            // Falls through, so the logo shows centred in this same frame.
        }

        if ((spacePressed || tapped) && _logoIntroT < IntroHoldUntil)
            _logoIntroT = IntroHoldUntil;
        // Capped: the first frames after the scene loads arrive with long
        // deltas and would otherwise swallow half the intro unseen.
        _logoIntroT += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
        float t = _logoIntroT;

        float scale, logoAlpha = 1f, bgAlpha = 1f, tilt = 0f, lift = 1f;
        if (t < IntroPopSeconds)
        {
            float u = t / IntroPopSeconds;
            scale = Mathf.LerpUnclamped(0.3f, IntroBigScale, EaseOutBackCurve(u));
            logoAlpha = Mathf.Clamp01(u * 3f);
            tilt = (1f - u) * -8f;
        }
        else if (t < IntroHoldUntil)
        {
            scale = IntroBigScale * (1f + 0.015f * Mathf.Sin((t - IntroPopSeconds) * 7f));
        }
        else if (t < IntroEndSeconds)
        {
            float u = (t - IntroHoldUntil) / (IntroEndSeconds - IntroHoldUntil);
            float e = u * u * (3f - 2f * u);
            scale = Mathf.Lerp(IntroBigScale, 1f, e);
            lift = 1f - e;
            bgAlpha = 1f - e;
        }
        else
        {
            EndLogoIntro();
            return false;
        }

        _logoIntroLogo.style.opacity = logoAlpha;
        _logoIntroLogo.style.scale = new Scale(new Vector2(scale, scale));
        _logoIntroLogo.style.rotate = new Rotate(Angle.Degrees(tilt));
        _logoIntroLogo.style.translate = new Translate(0f, _logoIntroLift * lift);
        // Over the scene: no backdrop colour, only the launch screen's rays,
        // flaring up behind the logo as it pops and dying away as it glides
        // into place.
        float raysAlpha = bgAlpha;
        if (_logoIntroOverScene)
        {
            // a short flare: up with the pop, gone well before the glide
            raysAlpha = t < IntroPopSeconds
                ? 0.45f * Mathf.Clamp01(t / (IntroPopSeconds * 0.5f))
                : 0.45f * Mathf.Exp(-(t - IntroPopSeconds) * 3.5f);
            bgAlpha = 0f;
        }
        var bg = IntroBackground; bg.a = bgAlpha;
        _logoIntro.style.backgroundColor = bg;
        _logoIntro.style.unityBackgroundImageTintColor = new Color(1f, 1f, 1f, raysAlpha);
        return true;
    }

    void EndLogoIntro()
    {
        _logoIntro?.RemoveFromHierarchy();
        _logoIntro = _logoIntroLogo = null;
        s_logoIntroPlayed = true;
        _overlayOpen = false;
        InputBlocked = false;
        _overlayClosedFrame = Time.frameCount;   // the skipping tap must not also start a run
        if (_titleWrap != null) _titleWrap.style.opacity = 1f;
        _logoIntroOverScene = false;
    }

    static float EaseOutBackCurve(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    // ───────── pause on interruption ─────────

    bool _paused;
    bool _resumePressHeld;
    float _pausedTimeScale = 1f;
    VisualElement _pauseOverlay;

    // A call, a notification pulled down, the app switcher: the run used to
    // carry on the moment the app came back, with nobody holding the screen.
    void OnApplicationPause(bool paused)
    {
        if (!paused) return;
        PlayerPrefs.Save();   // settings changed in the options are not lost to a kill in the background
        PauseForInterruption();
    }
    void OnApplicationFocus(bool focused) { if (!focused) PauseForInterruption(); }

    void PauseForInterruption()
    {
        // Not in the editor: the Game view loses focus all the time there.
        if (Application.isEditor) return;
        if (_paused || !_gameStarted || _gameOverOpen || _gameWon || _endPhase != EndFlowPhase.None) return;
        _paused = true;
        _pausedTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        _pauseBlocksInput = true;
        playerController?.SetExternalFlipHeld(false);
        _startScreenTouchHeld = false;
        ShowPauseOverlay();
    }

    void ShowPauseOverlay()
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;
        if (_pauseOverlay == null)
        {
            _pauseOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _pauseOverlay.AddToClassList("overlay");
            var title = new Label(Loc.Get("guide_paused")) { pickingMode = PickingMode.Ignore };
            title.AddToClassList("overlay-title");
            _pauseOverlay.Add(title);
            var hint = new Label(Loc.Get("pause_resume")) { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("overlay-close-label");
            _pauseOverlay.Add(hint);
        }
        if (_pauseOverlay.parent != root) root.Add(_pauseOverlay);
        _pauseOverlay.BringToFront();
        ShowElement(_pauseOverlay);
    }

    /// <summary>True while the pause owns this frame's input.</summary>
    bool UpdatePause(bool spacePressed, bool tapped, UnityEngine.InputSystem.Pointer pointer)
    {
        if (_paused)
        {
            // A slow-mo routine running on real time may have set the scale
            // behind the overlay: keep its value for the resume, stay frozen.
            if (Time.timeScale != 0f) { _pausedTimeScale = Time.timeScale; Time.timeScale = 0f; }
            if (!spacePressed && !tapped) return true;

            _paused = false;
            _resumePressHeld = true;
            // If the intro let go of its slow-mo meanwhile, its scale is stale.
            Time.timeScale = _introTimeScaleOwned ? _pausedTimeScale : 1f;
            HideElement(_pauseOverlay);
            return true;
        }

        // The press that resumes is not a flip: input stays blocked until it lifts.
        if (_resumePressHeld)
        {
            bool held = (pointer != null && pointer.press.isPressed)
                        || (Keyboard.current != null && Keyboard.current.spaceKey.isPressed);
            if (held) return true;
            _resumePressHeld = false;
            _pauseBlocksInput = false;
        }
        return false;
    }

    void LateUpdate()
    {
        ApplyScreenShape();
        ApplySafeArea();
        UpdateAltitude();
        UpdateLiveCounterPlacement();
        MaintainFlipComboScreenSize();
        SyncPartnerComboBubbles();
        UpdateTitleFade();
    }

    /// <summary>
    /// Raw progress (0..1) through the dog's current jump: 0 at the bounce,
    /// ½ at the apex, 1 back at the pan.
    ///
    /// The falling half is measured by HEIGHT, not velocity. A purely
    /// velocity-based reading only reaches 1 when the dog falls as fast as it
    /// launched — with several dogs their arcs drift apart and one routinely
    /// lands from lower than it left, so its counter stalled halfway round the
    /// circle. Height always runs out at the pan, whatever the speeds did.
    /// </summary>
    static float ComboArcTarget(
        PlayerController dog, Rigidbody2D rb,
        ref float launchVy, ref float prevVy, ref float apexHeight)
    {
        if (rb == null || dog == null) return 1f;

        float vy = rb.linearVelocity.y;
        float height = Mathf.Max(0f, dog.HeightAbovePlaySurface);

        if (prevVy <= 0f && vy > 0f)          // bounce: a new arc begins
        {
            launchVy = vy;
            apexHeight = 0f;
        }
        else if (vy > launchVy) launchVy = vy;

        if (prevVy > 0f && vy <= 0f)          // apex: remember how high it got
            apexHeight = height;

        prevVy = vy;

        if (vy > 0f)
            return launchVy > 0.5f ? 0.5f * Mathf.Clamp01(1f - vy / launchVy) : 0f;

        if (apexHeight <= 0.01f) apexHeight = Mathf.Max(height, 0.01f);
        return 0.5f + 0.5f * Mathf.Clamp01(1f - height / apexHeight);
    }

    /// <summary>
    /// Smoothed progress. While the bubble is bursting its progress is pinned
    /// at 1 — the burst is a landing celebration and must play where the
    /// counter LANDED (upper side), not wherever the next bounce has already
    /// dragged it. The frame the hold ends, progress snaps to live rather than
    /// gliding back down.
    /// </summary>
    float ComboArcProgress(
        PlayerController dog, Rigidbody2D rb,
        ref float launchVy, ref float prevVy, ref float apexHeight,
        float current, float burstHoldUntil, ref bool wasHeld)
    {
        float target = ComboArcTarget(dog, rb, ref launchVy, ref prevVy, ref apexHeight);

        if (Time.unscaledTime < burstHoldUntil)
        {
            wasHeld = true;
            return 1f;
        }

        if (wasHeld)
        {
            wasHeld = false;
            return target;
        }

        return Mathf.Lerp(current, target,
            1f - Mathf.Exp(-Mathf.Max(0.01f, comboTrailLerpSpeed) * Time.deltaTime));
    }

    /// <summary>
    /// World-space offset from the dog to its counter. The counter orbits the
    /// dog on a circle of FIXED radius — the distance between the two never
    /// changes, only the angle does. Earlier versions interpolated x and y
    /// independently (x as a share of half the screen WIDTH, y of half the
    /// HEIGHT), which meant the gap grew and shrank constantly.
    ///
    /// The angle starts just off straight-down and holds there while the dog
    /// climbs and rides its peak; on the way down it sweeps up the circle, so
    /// by the time the dog reaches the pan the counter sits at its upper side.
    /// </summary>
    Vector2 ComboOrbitOffset(float u, float side, float halfH)
    {
        float sweep = Mathf.InverseLerp(comboOrbitSweepStart, 1f, Mathf.Clamp01(u));
        sweep = sweep * sweep * (3f - 2f * sweep);   // ease in and out of the travel

        float radians = Mathf.Lerp(comboOrbitLowAngle, comboOrbitHighAngle, sweep) * Mathf.Deg2Rad;
        float radius = comboOrbitRadiusFraction * halfH;

        // Angle 0 = straight down; it opens toward the dog's own side.
        return new Vector2(side * radius * Mathf.Sin(radians), -radius * Mathf.Cos(radians));
    }

    /// <summary>
    /// Which side of its dog a counter sits on: right of centre keeps it right,
    /// left keeps it left, so the pack reads in the order it is arranged. The
    /// dead zone stops a dog hovering near the middle from flipping its bubble
    /// back and forth.
    /// </summary>
    float ComboSide(float dogX, float centreX, float halfWidth, float currentSide)
    {
        float dead = comboSideFlipHysteresis * halfWidth;
        if (dogX > centreX + dead) return 1f;
        if (dogX < centreX - dead) return -1f;
        return currentSide;
    }

    // The logo used to fade whenever the attract dog flew through its band, which
    // was nearly all the time. It now sits behind the dog in the world
    // (TitleLogoSprite), so it only hides for the launch intro.
    void UpdateTitleFade()
    {
        if (_titleWrap == null) return;
        // The intro shows its own copy of the logo; the real one waits hidden
        // and takes over in the same spot when the intro ends.
        if (_logoIntro != null) { _titleWrap.style.opacity = 0f; return; }

        // A menu card over the title hides the logo, so the card reads alone.
        float target = _overlayOpen && !_gameStarted ? 0f : 1f;
        float current = _titleWrap.resolvedStyle.opacity;
        _titleWrap.style.opacity = Mathf.Lerp(current, target, Time.unscaledDeltaTime * 10f);
    }

    void OnFlipHoldStarted()
    {
        if (_gameStarted || _overlayOpen) return;
        StartCoroutine(TransitionToGameNextFrame());
    }

    IEnumerator TransitionToGameNextFrame()
    {
        yield return null;
        if (!_gameStarted && !_overlayOpen)
            TransitionToGame();
    }

    // Manual button hit-testing — replaces UI Toolkit button.clicked for mobile WebGL
    // where canvas touch events may not reach the event pipeline reliably.
    void CheckManualButtonTaps()
    {
        var ptr = UnityEngine.InputSystem.Pointer.current;
        if (ptr == null || !ptr.press.wasPressedThisFrame) return;
        if (CameraFlyIn.SwallowsTaps) return;

        // Swallow the press that just closed an overlay so it doesn't bleed
        // through to "tap anywhere to start" on the same input cycle.
        if (Time.frameCount - _overlayClosedFrame <= 1) return;

        var pos = ptr.position.ReadValue();

        // Overlays open: UI Toolkit's native button.clicked handles BACK reliably
        // (no picking-mode=Ignore on the overlay-panel path). Skipping any manual
        // hit-test here prevents the close button's generous hit margin from
        // catching taps on the slider/textfield rows above it.
        if (_overlayOpen && !_gameOverOpen) return;

        // Game-over card: TRY AGAIN.
        if (_gameOverOpen)
        {
            if (HitButton(_btnGameOverRestart, pos)) OnGameOverRestartClicked();
            return;
        }

        // Start screen: use screen-space zones (panel-space hit-testing is unreliable on WebGL).
        if (!_gameStarted)
        {
            float nx = pos.x / Screen.width;
            float ny = pos.y / Screen.height; // Y=0 at bottom in Unity screen space

            // On a wide screen the buttons sit in the corners with empty space between
            // them, so the phone's screen-fraction zones would swallow clicks meant to
            // start the run: there the buttons' own bounds decide.
            bool wide = ScreenShape.Landscape;
            if (wide)
            {
                if (HitButton(_btnOptions, pos)) { OnOptionsClicked(); return; }
                if (HitButton(_btnLeaderboard, pos)) { OnLeaderboardClicked(); return; }
                if (HitButton(_btnProfile, pos)) { OnPlayerClicked(); return; }
            }
            bool inBottomBar = !wide && ny < 0.12f;

            // Bottom bar: OPTIONS (left half) or SCORES (right half).
            if (inBottomBar)
            {
                if (nx < 0.5f) OnOptionsClicked();
                else OnLeaderboardClicked();
                return;
            }

            // Profile chip: top-right corner.
            if (!wide && ny > 0.88f && nx > 0.6f)
            {
                OnPlayerClicked();
                return;
            }

            // Anywhere else starts the game.
            TransitionToGame();
            if (playerController != null)
            {
                playerController.SetExternalFlipHeld(true);
                _startScreenTouchHeld = true;
            }
        }
    }

    bool HitButton(VisualElement el, Vector2 screenPos)
    {
        if (el == null || _ui == null) return false;
        var panel = _ui.rootVisualElement.panel;
        if (panel == null) return false;
        var p = RuntimePanelUtils.ScreenToPanel(panel, screenPos);
        var b = el.worldBound;
        if (b.width <= 0 || b.height <= 0) return false;
        float mx = Mathf.Max(b.width * 0.5f, 40f);
        float my = Mathf.Max(b.height * 1.0f, 44f);
        return p.x >= b.xMin - mx && p.x <= b.xMax + mx
            && p.y >= b.yMin - my && p.y <= b.yMax + my;
    }

    // ───────── caching ─────────

    void CacheAllRefs()
    {
        VisualElement root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;

        _startScreen = root.Q<VisualElement>("start-screen");
        _titleWrap = root.Q<VisualElement>("title-wrap");
        _startBottomBar = root.Q<VisualElement>(className: "start-bottom-bar");
        _playPrompt = root.Q<VisualElement>("play-prompt");
        var promptText = root.Q<Label>("play-prompt-text");
        if (promptText != null) promptText.text = Application.isMobilePlatform ? Loc.Get("prompt_hold_mobile") : Loc.Get("prompt_hold_desktop");
        if (_localizer == null) _localizer = new UILocalizer(root, RefreshSoundUI);
        if (_runJuice == null) _runJuice = GetComponent<RunJuiceOverlay>() ?? gameObject.AddComponent<RunJuiceOverlay>();
        _runJuice.Attach(root);
        _btnProfile = root.Q<Button>("btn-profile");
        _labelProfileName = root.Q<Label>("label-profile-name");
        _btnOptions = root.Q<Button>("btn-options");
        _btnLeaderboard = root.Q<Button>("btn-leaderboard");

        _optionsOverlay = root.Q<VisualElement>("options-overlay");
        _leaderboardOverlay = root.Q<VisualElement>("leaderboard-overlay");
        _playerOverlay = root.Q<VisualElement>("player-overlay");
        _btnPlayerClose = root.Q<Button>("btn-player-close");
        _btnPlayerX = root.Q<Button>("btn-player-x");
        _btnPlayerEdit = root.Q<Button>("btn-player-edit");
        _btnOptionsX = root.Q<Button>("btn-options-x");
        _btnTutorial = root.Q<Button>("btn-tutorial");
        _btnScoresX = root.Q<Button>("btn-scores-x");
        _playerBest = root.Q<Label>("player-best");
        _playerRank = root.Q<Label>("player-rank");
        _playerRuns = root.Q<Label>("player-runs");
        _playerNameLabel = root.Q<Label>("player-name");
        _sliderSound = root.Q<Slider>("slider-sound");
        _btnSoundToggle = root.Q<Button>("btn-sound-toggle");
        _soundRow = root.Q<VisualElement>("sound-row");
        _labelSoundPct = root.Q<Label>("label-sound-pct");
        _inputPlayerName = root.Q<TextField>("input-player-name");
        _btnOptionsClose = root.Q<Button>("btn-options-close");
        _btnLeaderboardClose = root.Q<Button>("btn-leaderboard-close");
        _leaderboardList = root.Q<VisualElement>("leaderboard-list");

        _gameOverOverlay = root.Q<VisualElement>("game-over-overlay");
        _gameOverScoreBlock = root.Q<VisualElement>("game-over-score-block");
        _gameOverScore = root.Q<Label>("game-over-score");
        _gameOverRankBadge = root.Q<VisualElement>("game-over-rank-badge");
        _gameOverRankCaption = root.Q<Label>("game-over-rank-caption");
        _gameOverRankValueRow = root.Q<VisualElement>("game-over-rank-value-row");
        _gameOverRankNumber = root.Q<Label>("game-over-rank-number");
        _gameOverRankFallback = root.Q<Label>("game-over-rank-fallback");
        _gameOverScoreSub = root.Q<Label>("game-over-score-sub");
        _gameOverAngleRow = root.Q<VisualElement>("game-over-angle-row");
        _gameOverAngleValue = root.Q<Label>("game-over-angle-value");
        _gameOverAngleSafe = root.Q<Label>("game-over-angle-safe");
        _gameOverLeaderboardList = root.Q<VisualElement>("game-over-leaderboard-list");
        _gameOverTip = root.Q<Label>("game-over-tip");
        _gameOverHeightValue = root.Q<Label>("game-over-height-value");
        _gameOverDogYou = root.Q<VisualElement>("game-over-dog-you");
        _gameOverDogRight = root.Q<VisualElement>("game-over-dog-right");
        _gameOverExtraStats = root.Q<VisualElement>("game-over-extra-stats");
        _gameOverTimeRow = root.Q<VisualElement>("game-over-time-row");
        _gameOverTimeValue = root.Q<Label>("game-over-time-value");
        _btnGameOverRestart = root.Q<Button>("btn-game-over-restart");

        _cheeringCrowd = root.Q<VisualElement>("cheering-crowd");

        _gameEndOverlay = root.Q<VisualElement>("game-end-overlay");
        _gameEndCredits = root.Q<VisualElement>("game-end-credits");
        _endStatFlips = root.Q<Label>("end-stat-flips");
        _endStatPerfect = root.Q<Label>("end-stat-perfect");
        _endNewBest = root.Q<Label>("end-new-best");

        _gameHud = root.Q<VisualElement>("game-hud");
        _altitudeWrap = root.Q<VisualElement>("altitude-hud-wrap");
        _partnerBanner = root.Q<Label>("partner-banner");
        _comboPanel = root.Q<VisualElement>("combo-panel");
        _comboPanelRows = root.Q<VisualElement>("combo-panel-rows");
        _comboPanelTotal = root.Q<Label>("combo-panel-total");
        _comboPanelMult = root.Q<Label>("combo-panel-mult");
        _screenFlash = root.Q<VisualElement>("screen-flash");
        _partnerIntro = root.Q<VisualElement>("partner-intro");
        _introBarTop = root.Q<VisualElement>("intro-bar-top");
        _introBarBottom = root.Q<VisualElement>("intro-bar-bottom");
        _introSilhouette = root.Q<VisualElement>("intro-silhouette");
        _introShockwave = root.Q<VisualElement>("intro-shockwave");
        _introStreaks = new[]
        {
            root.Q<VisualElement>("intro-streak-0"),
            root.Q<VisualElement>("intro-streak-1"),
            root.Q<VisualElement>("intro-streak-2"),
            root.Q<VisualElement>("intro-streak-3"),
            root.Q<VisualElement>("intro-streak-4"),
        };
        _introHeadline = root.Q<Label>("intro-headline");
        if (_uiConfetti == null) _uiConfetti = GetComponent<UIConfetti>();
        if (_uiConfetti == null) _uiConfetti = gameObject.AddComponent<UIConfetti>();
        _altitudeLabel = root.Q<Label>("altitude-label");
        _altitudePeakLabel = root.Q<Label>("altitude-peak-label");
        _scoreLabel = root.Q<Label>("score-label");
        _scoreSubLabel = root.Q<Label>("score-sub-label");
        _scoreWrap = root.Q<VisualElement>("score-wrap");

        _minimapChrome = root.Q<VisualElement>("minimap-chrome");
        _minimapCloseView = root.Q<Image>("minimap-close-view");
        if (_minimapCloseView != null && closeViewTexture != null)
            _minimapCloseView.image = closeViewTexture;

        CacheFlipComboWorldRefs();
    }

    void EnsureWorldFlipComboUi()
    {
        if (_worldFlipComboUi != null) return;

        if (flipComboWorldTree == null)
            flipComboWorldTree = Resources.Load<VisualTreeAsset>("UI/FlipComboWorld");
        if (flipComboPanelSettings == null || flipComboWorldTree == null) return;

        var go = new GameObject("FlipComboWorld");
        _worldFlipComboTransform = go.transform;
        _flipComboBaseScale = _worldFlipComboTransform.localScale;

        _worldFlipComboUi = go.AddComponent<UIDocument>();
        _worldFlipComboUi.panelSettings = flipComboPanelSettings;
        _worldFlipComboUi.visualTreeAsset = flipComboWorldTree;
        _worldFlipComboUi.sortingOrder = -5;
        ConfigureWorldSpacePanel(_worldFlipComboUi, 600f, 400f);

        go.SetActive(false);
    }

    static void ConfigureWorldSpacePanel(UIDocument doc, float width, float height)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(UIDocument);
        type.GetField("m_WorldSpaceSizeMode", flags)?.SetValue(doc, 1);
        type.GetField("m_WorldSpaceWidth", flags)?.SetValue(doc, width);
        type.GetField("m_WorldSpaceHeight", flags)?.SetValue(doc, height);
    }

    void CacheFlipComboWorldRefs()
    {
        EnsureWorldFlipComboUi();
        if (_worldFlipComboUi == null) return;

        VisualElement root = _worldFlipComboUi.rootVisualElement;
        if (root == null) return;

        _liveWrap = root.Q<VisualElement>("live-flip-wrap");
        _liveAuraInner = root.Q<VisualElement>("live-flip-aura");
        _liveAuraOuter = root.Q<VisualElement>("live-flip-aura-outer");
        _liveLabel = root.Q<Label>("live-flip-label");
        _liveBar = root.Q<VisualElement>("live-flip-bar");
        _comboDogsChip = root.Q<Label>("combo-dogs-chip");
        _liveStack = root.Q<VisualElement>("live-flip-stack");
        _meterFill = root.Q<VisualElement>("live-flip-meter-fill");
        _liveMilestoneLabel = root.Q<Label>("live-flip-milestone");
    }

    // ───────── start screen ─────────

    void SetupStartScreen()
    {
        _gameStarted = false;
        GameStarted = false;
        _overlayOpen = false;
        _gameOverOpen = false;
        _gameWon = false;
        _endPhase = EndFlowPhase.None;
        InputBlocked = false;
        _paused = false;
        _resumePressHeld = false;
        _pauseBlocksInput = false;
        Time.timeScale = 1f; // restart reloads the scene but timeScale persists across loads

        MigrateLeaderboardMetricIfNeeded();
        RefreshProfileName();

        ShowElement(_startScreen);
        HideElement(_gameHud);
        HideElement(_optionsOverlay);
        HideElement(_leaderboardOverlay);
        HideElement(_playerOverlay);
        HideElement(_gameOverOverlay);
        HideElement(_gameEndOverlay);
        HideElement(_gameEndCredits);
        HideElement(_gameOverExtraStats);
        HideElement(_gameOverTimeRow);
        HideElement(_gameOverAngleRow);
        if (_endNewBest != null) HideElement(_endNewBest);
        _isFiniteWinReveal = false;
        if (_gameOverScoreSub != null) _gameOverScoreSub.text = "SCORE";

        UnbindButtons();
        BindButtons();

        if (_sliderSound != null)
        {
            float savedSound = AudioManagerScript.GetSavedSoundVolume();
            _sliderSound.value = savedSound;
            ApplySoundVolume(savedSound);
            _sliderSound.RegisterValueChangedCallback(OnSoundSliderChanged);
        }

        if (_inputPlayerName != null)
        {
            _inputPlayerName.value = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));
            _inputPlayerName.RegisterValueChangedCallback(OnPlayerNameChanged);
            // UI Toolkit TextField keyboard input is unreliable on WebGL — route
            // taps to a native browser prompt() so the user can actually type.
            _inputPlayerName.isReadOnly = true;
            _inputPlayerName.RegisterCallback<PointerDownEvent>(OnNameFieldTapped, TrickleDown.TrickleDown);
        }

        PopulateLeaderboard(_leaderboardList);
        BuildExtraControls();
        StartTitleLogoSprite();
        // First title screen of this launch: fly in from space instead of the
        // logo intro, so the opening shows how high the game goes.
        if (CameraFlyIn.ShouldPlay && !useFiniteEndMode && cameraHeightZoom != null && playerController != null)
        {
            s_logoIntroPlayed = true;
            gameObject.AddComponent<CameraFlyIn>().Begin(cameraHeightZoom, playerController, _ui.rootVisualElement);
        }
        StartLogoIntro();
        PlatformServices.SignIn();

        if (_promptBlink != null) StopCoroutine(_promptBlink);
        _promptBlink = StartCoroutine(PromptBlinkRoutine());
    }

    void RefreshProfileName()
    {
        if (_labelProfileName == null) return;
        string name = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));
        _labelProfileName.text = string.IsNullOrWhiteSpace(name) ? "Player" : name.Trim();
    }

    static void MigrateLeaderboardMetricIfNeeded()
    {
        if (PlayerPrefs.GetInt("LB_MetricVersion", 0) >= LeaderboardMetricVersion) return;
        PlayerPrefs.SetInt("LB_Count", 0);
        PlayerPrefs.SetInt("LB_MetricVersion", LeaderboardMetricVersion);
        PlayerPrefs.Save();
    }

    static string FormatScore(int storedScore) => storedScore.ToString("N0");

    void BindButtons()
    {
        if (_btnProfile != null) _btnProfile.clicked += OnPlayerClicked;
        if (_btnPlayerClose != null) _btnPlayerClose.clicked += OnPlayerCloseClicked;
        if (_btnPlayerX != null) _btnPlayerX.clicked += OnPlayerCloseClicked;
        if (_btnPlayerEdit != null) _btnPlayerEdit.clicked += OpenNameEditor;
        if (_btnOptionsX != null) _btnOptionsX.clicked += OnOptionsCloseClicked;
        if (_btnTutorial != null) _btnTutorial.clicked += OnTutorialClicked;
        if (_btnScoresX != null) _btnScoresX.clicked += OnLeaderboardCloseClicked;
        if (_btnSoundToggle != null) _btnSoundToggle.clicked += OnSoundToggleClicked;
        if (_btnOptions != null) _btnOptions.clicked += OnOptionsClicked;
        if (_btnLeaderboard != null) _btnLeaderboard.clicked += OnLeaderboardClicked;
        if (_btnOptionsClose != null) _btnOptionsClose.clicked += OnOptionsCloseClicked;
        if (_btnLeaderboardClose != null) _btnLeaderboardClose.clicked += OnLeaderboardCloseClicked;
        if (_btnGameOverRestart != null) _btnGameOverRestart.clicked += OnGameOverRestartClicked;
    }

    void UnbindButtons()
    {
        if (_btnProfile != null) _btnProfile.clicked -= OnPlayerClicked;
        if (_btnPlayerClose != null) _btnPlayerClose.clicked -= OnPlayerCloseClicked;
        if (_btnPlayerX != null) _btnPlayerX.clicked -= OnPlayerCloseClicked;
        if (_btnPlayerEdit != null) _btnPlayerEdit.clicked -= OpenNameEditor;
        if (_btnOptionsX != null) _btnOptionsX.clicked -= OnOptionsCloseClicked;
        if (_btnTutorial != null) _btnTutorial.clicked -= OnTutorialClicked;
        if (_btnScoresX != null) _btnScoresX.clicked -= OnLeaderboardCloseClicked;
        if (_btnSoundToggle != null) _btnSoundToggle.clicked -= OnSoundToggleClicked;
        if (_btnOptions != null) _btnOptions.clicked -= OnOptionsClicked;
        if (_btnLeaderboard != null) _btnLeaderboard.clicked -= OnLeaderboardClicked;
        if (_btnOptionsClose != null) _btnOptionsClose.clicked -= OnOptionsCloseClicked;
        if (_btnLeaderboardClose != null) _btnLeaderboardClose.clicked -= OnLeaderboardCloseClicked;
        if (_btnGameOverRestart != null) _btnGameOverRestart.clicked -= OnGameOverRestartClicked;

        if (_sliderSound != null) _sliderSound.UnregisterValueChangedCallback(OnSoundSliderChanged);
        if (_inputPlayerName != null)
        {
            _inputPlayerName.UnregisterValueChangedCallback(OnPlayerNameChanged);
            _inputPlayerName.UnregisterCallback<PointerDownEvent>(OnNameFieldTapped, TrickleDown.TrickleDown);
        }
    }

    void OnNameFieldTapped(PointerDownEvent evt)
    {
        evt.StopPropagation();
        OpenNameEditor();
    }

    void OpenNameEditor()
    {
        string current = _inputPlayerName != null ? _inputPlayerName.value : "Player";

        // The field is read-only and input is routed to a platform prompt. The
        // WebGL build uses a JS prompt; iOS/Android never had a path at all, so
        // tapping the field silently did nothing on phones.
        if (TouchScreenKeyboard.isSupported && !Application.isEditor)
        {
            _nameKeyboard = TouchScreenKeyboard.Open(
                current, TouchScreenKeyboardType.Default,
                autocorrection: false, multiline: false, secure: false,
                alert: false, textPlaceholder: "Enter your name", characterLimit: 12);
            return;
        }

        string entered = PromptForName("Enter your name", current);
        ApplyEnteredName(entered, current);
    }

    void ApplyEnteredName(string entered, string fallback)
    {
        if (string.IsNullOrWhiteSpace(entered)) entered = fallback;
        entered = SanitisePlayerName(entered);
        if (_inputPlayerName != null && entered != _inputPlayerName.value)
            _inputPlayerName.value = entered;
    }

    void PollNativeNameKeyboard()
    {
        if (_nameKeyboard == null) return;

        var status = _nameKeyboard.status;
        if (status == TouchScreenKeyboard.Status.Done)
        {
            ApplyEnteredName(_nameKeyboard.text,
                _inputPlayerName != null ? _inputPlayerName.value : "Player");
            _nameKeyboard = null;
        }
        else if (status == TouchScreenKeyboard.Status.Canceled
                 || status == TouchScreenKeyboard.Status.LostFocus)
        {
            _nameKeyboard = null;
        }
    }

    static string PromptForName(string message, string defaultValue)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        var ptr = NamePrompt_Show(message ?? "", defaultValue ?? "");
        return Marshal.PtrToStringUTF8(ptr) ?? defaultValue;
#else
        return defaultValue;
#endif
    }

    IEnumerator PromptBlinkRoutine()
    {
        while (!_gameStarted)
        {
            if (_playPrompt != null) _playPrompt.AddToClassList("pulse-dim");
            yield return new WaitForSecondsRealtime(promptBlinkInterval);
            if (_playPrompt != null) _playPrompt.RemoveFromClassList("pulse-dim");
            yield return new WaitForSecondsRealtime(promptBlinkInterval);
        }
    }

    void TransitionToGame()
    {
        _gameStarted = true;
        GameStarted = true;
        if (_promptBlink != null) StopCoroutine(_promptBlink);

        GameplayEventBus.ResetPeakHeight();
        GameplayEventBus.ResetRunStats();
        _runPeakHeight = 0f;
        _comboBankTotal = 0;
        _runScore = 0;
        _runCleanLandings = _runLandedFlips = 0;
        _bankedPeak = 0;
        _queuedPeak = 0;
        _comboBankShown = 0f;
        _lastShownBank = -1;
        _lastMultShown = -1;
        _tallyQueue.Clear();
        if (_tallyRunner != null) { StopCoroutine(_tallyRunner); _tallyRunner = null; }
        if (_perfectGate != null) _perfectGate.style.display = DisplayStyle.None;
        if (playerController != null)
        {
            playerController.ResetSessionScores();
            // The tap that started the game was rejected as flip input (game not
            // started yet at action time) — adopt it if the finger is still down,
            // so hold-to-start spins immediately instead of needing a second press.
            playerController.AcceptPendingTouchHold();
        }
        _maxDogsThisRun = 1;
        _lastFailAngle = float.NaN;
        // The counter's side is remembered from wherever the title or the opening
        // last had the dog (far left under the gull); every run starts it on the right.
        _liveCounterSide = 1f;

        _runPerfectFlips = 0;
        _runPerfectStreak = 0;
        _perfectStreakMedalAwarded = false;
        _runStartTime = Time.unscaledTime;
        GameplayEventBus.RunStartTime = _runStartTime;
        _gameWon = false;
        _isFiniteWinReveal = false;
        _endPhase = EndFlowPhase.None;
        Time.timeScale = 1f;
        if (_gameOverScoreSub != null) _gameOverScoreSub.text = "SCORE";
        // The very first game teaches the jump with the thumb (once ever).
        if (!useFiniteEndMode && playerController != null && FirstJumpGuide.Needed
            && playerController.GetComponent<FirstJumpGuide>() == null)
            playerController.gameObject.AddComponent<FirstJumpGuide>();
        HideElement(_gameOverExtraStats);
        HideElement(_gameOverTimeRow);
        HideElement(_gameOverAngleRow);
        if (_endNewBest != null) HideElement(_endNewBest);
        if (_cheeringCrowd != null) ShowElement(_cheeringCrowd);

        HideElement(_startScreen);
        HideElement(_optionsOverlay);
        HideElement(_leaderboardOverlay);
        HideElement(_playerOverlay);
        ShowElement(_gameHud);

        _overlayOpen = false;
        _gameOverOpen = false;
        InputBlocked = false;
        HideElement(_gameOverOverlay);

        RefreshAltitudeVisibility();
        if (_worldFlipComboTransform != null) _worldFlipComboTransform.gameObject.SetActive(true);
        // The world combo's rootVisualElement is null while its GameObject is
        // inactive, so any caching done before this point silently failed —
        // re-cache now that the panel actually exists.
        CacheFlipComboWorldRefs();
        if (_liveWrap != null) _liveWrap.AddToClassList("hidden");
        HideMilestone();
        if (_scoreLabel != null) _scoreLabel.text = "0";

        _minimapVisible = false;
        if (_minimapChrome != null) _minimapChrome.RemoveFromClassList("minimap-visible");
        _flipComboOffsetBlend = 0f;
        _lensOffsetReferenceCaptured = false;
        _lensOffsetReferenceZoomRatio = 1f;
        UpdateFlipComboLensVisuals(false);
    }

    // ───────── overlay input blocking ─────────

    void OpenOverlay(VisualElement overlay)
    {
        _overlayOpen = true;
        InputBlocked = true;
        ShowElement(overlay);
        if (overlay != null)
            overlay.pickingMode = PickingMode.Position;
    }

    void CloseOverlay(VisualElement overlay)
    {
        _overlayOpen = false;
        if (!_gameOverOpen)
            InputBlocked = false;
        _overlayClosedFrame = Time.frameCount;
        HideElement(overlay);
    }

    // ───────── game over ─────────

    /// <summary>Marks the score chips that fly into the bank, so leftovers can be cleared.</summary>
    const string FlyChipClass = "fly-chip";

    /// <summary>
    /// A chip removes itself when its flight finishes. A run ending mid-flight
    /// stops that coroutine, and the chip was left stranded on top of the
    /// game-over card.
    /// </summary>
    void ClearFlyChips()
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;
        root.Query<Label>(className: FlyChipClass).ForEach(c => c.RemoveFromHierarchy());
        root.Query(className: LandingSlipClass).ForEach(c => c.RemoveFromHierarchy());
    }

    void OnFallenOffSurface()
    {
        if (!_gameStarted || _gameOverOpen) return;
        if (_gameWon) return; // won runs never fall through to game-over

        _gameOverOpen = true;
        _overlayOpen = true;
        InputBlocked = true;

        // A partner intro mid-flight owns timeScale right now; drop it first so
        // it cannot restore 1f on top of the freeze below.
        if (_spawnSpectacle != null)
        {
            StopCoroutine(_spawnSpectacle);
            _spawnSpectacle = null;
        }
        _introTimeScaleOwned = false;
        HideIntroOverlay();
        ClearFlyChips();

        // Freeze the falling world so it stops moving behind the end screen.
        // All end-screen UI animates on unscaled time, so it keeps running.
        Time.timeScale = 0f;

        HideElement(_optionsOverlay);
        HideElement(_leaderboardOverlay);
        HideElement(_playerOverlay);

        if (_gameOverDelayRoutine != null) StopCoroutine(_gameOverDelayRoutine);
        _gameOverDelayRoutine = StartCoroutine(GameOverShowRoutine());
    }

    IEnumerator GameOverShowRoutine()
    {
        // Clear the in-game HUD immediately so it doesn't double up over the card.
        HideElement(_gameHud);
        _minimapVisible = false;
        if (_minimapChrome != null) _minimapChrome.RemoveFromClassList("minimap-visible");
        if (_worldFlipComboTransform != null) _worldFlipComboTransform.gameObject.SetActive(false);

        // Elapsed run time captured at the moment of the fall (unscaled time keeps
        // ticking through the frozen world).
        float runTime = Mathf.Max(0f, Time.unscaledTime - _runStartTime);

        // The frozen crash pose is intentional (look at your landing angle!), but
        // without any signal it reads as the game hanging. Stamp the moment.
        var failFlash = _ui != null && _ui.rootVisualElement != null ? _ui.rootVisualElement.Q<Label>("fail-flash") : null;
        float delay = Mathf.Max(0f, gameOverShowDelaySeconds);
        Coroutine flashAnim = null;
        if (failFlash != null && delay > 0f)
        {
            int failAngle = !float.IsNaN(_lastFailAngle)
                ? Mathf.Abs(Mathf.RoundToInt(_lastFailAngle))
                : (playerController != null
                    ? Mathf.Abs(Mathf.RoundToInt(playerController.LandingAngleDegreesFromUpright)) : 0);
            failFlash.text = failAngle > 0 ? Loc.Format("callout_ouch_angle", failAngle) : Loc.Get("callout_ouch");
            failFlash.RemoveFromClassList("hidden");
            flashAnim = StartCoroutine(AnimateFailFlash(failFlash, delay));
        }
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);
        if (flashAnim != null) StopCoroutine(flashAnim);
        if (failFlash != null)
            failFlash.AddToClassList("hidden");

        float peak = GameplayEventBus.PeakHeightAbovePlaySurface;
        int runScore = useFiniteEndMode
            ? PercentFromHeight(peak)            // finite mode: display % of goal
            : _runScore;
        if (!useFiniteEndMode && _gameOverScoreSub != null)
            _gameOverScoreSub.text = Loc.Get("go_score");

        // The score is the headline and the leaderboard entry; the height sits
        // in a tile beside the rank.
        if (_gameOverHeightValue != null)
            _gameOverHeightValue.text = $"{peak:F1} m";
        int rank = useFiniteEndMode ? 0 : SaveScoreToLeaderboard(runScore);
        if (!useFiniteEndMode && _gameOverScoreSub != null)
            _gameOverScoreSub.text = rank == 1 && runScore > 0 ? Loc.Get("go_score_new_best") : Loc.Get("go_score");
        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));

        if (useFiniteEndMode)
        {
            if (_gameOverLeaderboardList != null)
                _gameOverLeaderboardList.AddToClassList("hidden");
            if (_gameOverScoreSub != null) _gameOverScoreSub.text = Loc.Get("go_progress");
            HideElement(_gameOverExtraStats);
            if (_endNewBest != null) HideElement(_endNewBest);
            if (_gameOverTimeValue != null) _gameOverTimeValue.text = FormatRunTime(runTime);
            ShowElement(_gameOverTimeRow);
        }
        else
        {
            HideElement(_gameOverTimeRow);
            // Only your neighbours: the one you just beat and the one to beat next.
            PopulateLeaderboard(_gameOverLeaderboardList, playerName, rank, aboveCount: 1, belowCount: 1);
        }

        PopulateAngleRow();
        PopulateGameOverTip();

        ResetGameOverPresentation();

        ShowElement(_gameOverOverlay);
        if (_gameOverOverlay != null)
            _gameOverOverlay.pickingMode = PickingMode.Position;

        if (_gameOverRevealRoutine != null)
            StopCoroutine(_gameOverRevealRoutine);
        _gameOverRevealRoutine = StartCoroutine(GameOverRevealRoutine(useFiniteEndMode ? peak : runScore, runScore, rank));
        _gameOverDelayRoutine = null;

        if (!useFiniteEndMode)
        {
            PlatformServices.ReportScore(runScore);
            PlatformServices.RunFinished(newBest: rank == 1 && runScore > 0);
            PlayerPrefs.Save();
        }
    }

    int PercentFromHeight(float meters) =>
        goalHeightMeters > 0f
            ? Mathf.Clamp(Mathf.RoundToInt(meters / goalHeightMeters * 100f), 0, 100)
            : 0;

    void ResetGameOverPresentation()
    {
        if (_gameOverScore != null)
        {
            _gameOverScore.text = "0.0";
            _gameOverScore.style.opacity = 0f;
            _gameOverScore.style.scale = new Scale(Vector3.one * 0.35f);
            _gameOverScore.style.rotate = new Rotate(0f);
        }

        if (_gameOverScoreBlock != null)
            _gameOverScoreBlock.style.opacity = 1f;

        HideElement(_gameOverRankBadge);
        if (_gameOverRankBadge != null)
        {
            _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");
            _gameOverRankBadge.style.opacity = 0f;
            _gameOverRankBadge.style.scale = new Scale(Vector3.one * 0.7f);
        }

        if (_gameOverRankValueRow != null)
            ShowElement(_gameOverRankValueRow);
        if (_gameOverRankCaption != null)
            ShowElement(_gameOverRankCaption);
        HideElement(_gameOverRankFallback);

        if (_gameOverLeaderboardList != null)
            _gameOverLeaderboardList.style.opacity = 0.35f;
    }

    IEnumerator GameOverRevealRoutine(float targetValue, int runScore, int rank)
    {
        float countDur = Mathf.Max(0.01f, gameOverScoreCountSeconds);
        float punchDur = Mathf.Max(0.01f, gameOverScorePunchSeconds);
        float target = Mathf.Max(0f, targetValue);
        bool finite = useFiniteEndMode;
        bool isWin = _isFiniteWinReveal;
        int finitePct = (finite && !isWin) ? PercentFromHeight(target) : 0;

        // Count up the headline number with ease-out while scaling in.
        float t = 0f;
        while (t < countDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / countDur);
            float eased = 1f - Mathf.Pow(1f - u, 3f);

            if (_gameOverScore != null)
            {
                string txt;
                if (isWin) txt = FormatRunTime(target * eased);
                else if (finite) txt = $"{Mathf.RoundToInt(finitePct * eased)}%";
                else txt = Mathf.RoundToInt(target * eased).ToString("N0");
                _gameOverScore.text = txt;

                float s = Mathf.Lerp(0.45f, 1.08f, eased);
                _gameOverScore.style.scale = new Scale(Vector3.one * s);
                _gameOverScore.style.opacity = Mathf.Lerp(0f, 1f, Mathf.Min(1f, u * 2.5f));
                float wobble = Mathf.Sin(u * Mathf.PI * 3f) * (1f - u) * 4f;
                _gameOverScore.style.rotate = new Rotate(wobble);
            }

            yield return null;
        }

        if (_gameOverScore != null)
        {
            string txt;
            if (isWin) txt = FormatRunTime(target);
            else if (finite) txt = $"{finitePct}%";
            else txt = Mathf.RoundToInt(target).ToString("N0");
            _gameOverScore.text = txt;
            _gameOverScore.style.opacity = 1f;
        }

        // Landing punch on the final height.
        t = 0f;
        float sign = Random.value < 0.5f ? -1f : 1f;
        float angleAmp = 7f * sign;
        while (t < punchDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / punchDur);
            float s;
            if (u < 0.45f)       s = Mathf.Lerp(1.08f, 1.22f, u / 0.45f);
            else if (u < 0.78f)  s = Mathf.Lerp(1.22f, 0.96f, (u - 0.45f) / 0.33f);
            else                 s = Mathf.Lerp(0.96f, 1f, (u - 0.78f) / 0.22f);

            if (_gameOverScore != null)
            {
                _gameOverScore.style.scale = new Scale(Vector3.one * s);
                _gameOverScore.style.rotate = new Rotate(angleAmp * (1f - u));
            }
            yield return null;
        }

        if (_gameOverScore != null)
        {
            _gameOverScore.style.scale = new Scale(Vector3.one);
            _gameOverScore.style.rotate = new Rotate(0f);
        }

        if (gameOverRankRevealDelay > 0f)
            yield return new WaitForSecondsRealtime(gameOverRankRevealDelay);

        // Finite-mode FALL has no leaderboard (only wins enter the time leaderboard).
        // Finite-mode WIN gets the full reveal (rank + leaderboard + extra stats).
        if (useFiniteEndMode && !_isFiniteWinReveal)
        {
            _gameOverRevealRoutine = null;
            yield break;
        }

        ConfigureGameOverRankBadge(runScore, rank);
        ShowElement(_gameOverRankBadge);

        float revealDur = Mathf.Max(0.01f, gameOverRankRevealSeconds);
        t = 0f;
        while (t < revealDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / revealDur);
            float eased = 1f - Mathf.Pow(1f - u, 3f);
            float s = Mathf.Lerp(0.72f, 1.06f, eased);
            if (_gameOverRankBadge != null)
            {
                _gameOverRankBadge.style.opacity = eased;
                _gameOverRankBadge.style.scale = new Scale(Vector3.one * s);
            }
            yield return null;
        }

        if (_gameOverRankBadge != null)
        {
            _gameOverRankBadge.style.opacity = 1f;
            _gameOverRankBadge.style.scale = new Scale(Vector3.one);
        }

        // Fade leaderboard in after the headline stats land.
        if (_gameOverLeaderboardList != null)
        {
            float lbFade = 0.28f;
            t = 0f;
            while (t < lbFade)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / lbFade);
                _gameOverLeaderboardList.style.opacity = Mathf.Lerp(0.35f, 1f, u);
                yield return null;
            }
            _gameOverLeaderboardList.style.opacity = 1f;
        }

        _gameOverRevealRoutine = null;
    }

    void ConfigureGameOverRankBadge(int runScore, int rank)
    {
        if (_gameOverRankBadge == null) return;

        // Finite-mode FALL: hide the rank badge — only wins enter the time leaderboard.
        if (useFiniteEndMode && !_isFiniteWinReveal)
        {
            HideElement(_gameOverRankBadge);
            return;
        }

        // The tile keeps its shape in every case: a short value over YOUR RANK.
        // Sentences here ran out of the half-width tile.
        if (_gameOverRankCaption != null)
        {
            _gameOverRankCaption.text = "YOUR RANK";
            ShowElement(_gameOverRankCaption);
        }

        if (runScore <= 0)
        {
            _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");
            HideElement(_gameOverRankValueRow);
            if (_gameOverRankFallback != null)
            {
                _gameOverRankFallback.text = "\u2013";
                ShowElement(_gameOverRankFallback);
            }
            return;
        }

        if (rank > 0)
        {
            if (rank <= 3)
                _gameOverRankBadge.AddToClassList("game-over-rank-badge-top");
            else
                _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");

            ShowElement(_gameOverRankValueRow);
            HideElement(_gameOverRankFallback);
            if (_gameOverRankNumber != null)
                _gameOverRankNumber.text = rank.ToString();
            return;
        }

        _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");

        HideElement(_gameOverRankValueRow);
        if (_gameOverRankFallback != null)
        {
            _gameOverRankFallback.text = "10+";
            ShowElement(_gameOverRankFallback);
        }
    }

    /// <summary>
    /// Slams the OUCH stamp in with an overshoot pop, then wobbles it for the
    /// rest of the freeze so the frozen crash pose reads as a deliberate beat.
    /// </summary>
    IEnumerator AnimateFailFlash(Label flash, float duration)
    {
        const float popTime = 0.22f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            if (t < popTime)
            {
                // ease-out-back: overshoots past 1 and settles
                float u = Mathf.Clamp01(t / popTime);
                float c = 2.2f;
                float eased = 1f + (c + 1f) * Mathf.Pow(u - 1f, 3f) + c * Mathf.Pow(u - 1f, 2f);
                float s = Mathf.LerpUnclamped(0.25f, 1f, eased);
                flash.style.scale = new Scale(new Vector3(s, s, 1f));
                flash.style.rotate = new Rotate(new Angle(-6f, AngleUnit.Degree));
            }
            else
            {
                float w = (t - popTime) * 9f;
                float s = 1f + 0.05f * Mathf.Sin(w * 1.3f) * Mathf.Exp(-0.6f * (t - popTime));
                flash.style.scale = new Scale(new Vector3(s, s, 1f));
                flash.style.rotate = new Rotate(new Angle(-6f + Mathf.Sin(w) * 2.5f, AngleUnit.Degree));
            }
            yield return null;
        }
    }

    void OnGameOverRestartClicked()
    {
        // These are static and survive the scene reload. TitleAttractController's
        // OnEnable runs before our Start() re-initialises them, so a stale
        // GameStarted=true made its flip loop bail instantly — the attract dog
        // bounced without ever spinning after a restart.
        GameStarted = false;
        InputBlocked = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ───────── options ─────────

    void OnOptionsClicked()
    {
        OpenOverlay(_optionsOverlay);
    }

    Button _btnShare, _btnGameCenter;
    bool _sharing;

    /// <summary>
    /// Controls added in code next to the UXML ones: the speaker icon on the
    /// sound switch, Game Center in the scores, share on the game-over card.
    /// </summary>
    void BuildExtraControls()
    {
        if (_btnSoundToggle != null && _btnSoundToggle.userData == null)
        {
            _btnSoundToggle.userData = true;
            _btnSoundToggle.generateVisualContent += DrawSpeaker;
        }
        RefreshSoundUI();

        foreach (var x in new[] { _btnPlayerX, _btnOptionsX, _btnScoresX })
        {
            if (x == null || x.userData != null) continue;
            x.userData = true;
            x.generateVisualContent += DrawCross;
        }

        if (_btnPlayerEdit != null && _btnPlayerEdit.userData == null)
        {
            _btnPlayerEdit.userData = true;
            _btnPlayerEdit.generateVisualContent += DrawPen;
        }

        if (_btnGameCenter == null && PlatformServices.GameCenterEnabled
            && _btnLeaderboardClose != null && _btnLeaderboardClose.parent != null)
        {
            var panel = _btnLeaderboardClose.parent;
            _btnGameCenter = MakeTextButton("<u>GAME CENTER</u>", "leaderboard-gc", "leaderboard-gc-label");
            _btnGameCenter.clicked += PlatformServices.ShowLeaderboard;
            panel.Insert(panel.IndexOf(_btnLeaderboardClose), _btnGameCenter);
        }

        if (_btnShare == null && PlatformServices.CanShare
            && _btnGameOverRestart != null && _btnGameOverRestart.parent != null)
        {
            // An icon beside TRY AGAIN: the card stays one row of buttons tall.
            _btnShare = new Button();
            _btnShare.AddToClassList("game-over-share-btn");
            _btnShare.AddToClassList("stamp");
            _btnShare.generateVisualContent += DrawShareIcon;
            _btnShare.clicked += OnShareClicked;
            _btnGameOverRestart.parent.Add(_btnShare);
        }

        AddStampLines(_ui != null ? _ui.rootVisualElement : null);
    }

    // Rubber-stamp buttons carry a second ink line just inside the border.
    // UI Toolkit has no inset box-shadow, so it is an extra child.
    static void AddStampLines(VisualElement root)
    {
        root?.Query(className: "stamp").ForEach(stamp =>
        {
            if (stamp.Q(className: "stamp-line") != null) return;
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("stamp-line");
            stamp.Insert(0, line);
        });
    }

    static Button MakeTextButton(string text, string buttonClass, string labelClass)
    {
        var button = new Button();
        button.AddToClassList(buttonClass);
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.AddToClassList(labelClass);
        button.Add(label);
        return button;
    }

    static readonly Color StickerInk = new Color(59f / 255f, 33f / 255f, 96f / 255f);

    // A speaker with sound waves, or with a cross when muted. Drawn rather than
    // shipped as a texture so it stays sharp at any panel scale.
    static void DrawSpeaker(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) / 37f;   // 24-unit icon in the 37 px inside the switch
        var o = new Vector2(r.center.x - 12f * s, r.center.y - 12f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.fillColor = StickerInk;
        p.lineWidth = 2.2f * s;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;

        p.BeginPath();
        p.MoveTo(P(3.5f, 9.5f)); p.LineTo(P(7.5f, 9.5f)); p.LineTo(P(12.5f, 5f));
        p.LineTo(P(12.5f, 19f)); p.LineTo(P(7.5f, 14.5f)); p.LineTo(P(3.5f, 14.5f));
        p.ClosePath();
        p.Fill();

        p.BeginPath();
        if (AudioManagerScript.Muted)
        {
            p.MoveTo(P(15.5f, 9f)); p.LineTo(P(21f, 15f));
            p.MoveTo(P(21f, 9f)); p.LineTo(P(15.5f, 15f));
        }
        else
        {
            p.Arc(P(12.5f, 12f), 4.5f * s, -50f, 50f);
            p.Stroke();
            p.BeginPath();
            p.Arc(P(12.5f, 12f), 8.5f * s, -50f, 50f);
        }
        p.Stroke();
    }

    static void DrawCross(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float h = Mathf.Min(r.width, r.height) / 6f;
        var c = r.center;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.6f;
        p.lineCap = LineCap.Round;
        p.BeginPath();
        p.MoveTo(c + new Vector2(-h, -h)); p.LineTo(c + new Vector2(h, h));
        p.MoveTo(c + new Vector2(h, -h)); p.LineTo(c + new Vector2(-h, h));
        p.Stroke();
    }

    // A pencil on the edit-name button.
    static void DrawPen(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) * 0.68f / 16f;
        var o = new Vector2(r.center.x - 8f * s, r.center.y - 8f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.2f * s;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(P(3f, 13f)); p.LineTo(P(4.2f, 9.4f)); p.LineTo(P(10.5f, 3f));
        p.LineTo(P(13f, 5.5f)); p.LineTo(P(6.6f, 11.8f));
        p.ClosePath();
        p.Stroke();
    }

    // Arrow up out of an open box, the share sign people know from their phone.
    static void DrawShareIcon(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) / 44f;   // 24-unit icon in the 44 px inside the button
        var o = new Vector2(r.center.x - 12f * s, r.center.y - 12f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.4f * s;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(P(12f, 15f)); p.LineTo(P(12f, 3.5f));
        p.MoveTo(P(7.5f, 8f)); p.LineTo(P(12f, 3.5f)); p.LineTo(P(16.5f, 8f));
        p.MoveTo(P(5f, 12f)); p.LineTo(P(5f, 19.5f)); p.LineTo(P(19f, 19.5f)); p.LineTo(P(19f, 12f));
        p.Stroke();
    }

    void RefreshSoundUI()
    {
        bool muted = AudioManagerScript.Muted;
        _soundRow?.EnableInClassList("sound-muted", muted);
        if (_labelSoundPct != null)
            _labelSoundPct.text = muted ? Loc.Get("options_sound_off") : Mathf.RoundToInt(_sliderSound != null ? _sliderSound.value : 0f).ToString();
        _btnSoundToggle?.MarkDirtyRepaint();
    }

    void OnSoundToggleClicked()
    {
        AudioManagerScript.Muted = !AudioManagerScript.Muted;
        RefreshSoundUI();
        PlayerPrefs.Save();
    }

    void OnShareClicked()
    {
        if (_sharing) return;
        StartCoroutine(ShareScoreCard());
    }

    // The picture is the screen as it stands: the score card over the frozen
    // crash, which is the moment worth showing someone.
    IEnumerator ShareScoreCard()
    {
        _sharing = true;
        yield return new WaitForEndOfFrame();
        var shot = ScreenCapture.CaptureScreenshotAsTexture();
        string path = System.IO.Path.Combine(Application.temporaryCachePath, "crazypandog-score.png");
        System.IO.File.WriteAllBytes(path, shot.EncodeToPNG());
        Destroy(shot);

        string text = useFiniteEndMode
            ? "Crazy PanDog"
            : $"{_runScore:N0} points in Crazy PanDog. Beat that.";
        if (!string.IsNullOrEmpty(PlatformServices.StoreUrl)) text += " " + PlatformServices.StoreUrl;
        PlatformServices.ShareImage(path, text);
        _sharing = false;
    }

    void OnOptionsCloseClicked()
    {
        CloseOverlay(_optionsOverlay);
        PlayerPrefs.Save();
    }

    // Plays the guided first jump again, straight from the options.
    void OnTutorialClicked()
    {
        FirstJumpGuide.Reset();
        CloseOverlay(_optionsOverlay);
        if (!_gameStarted) TransitionToGame();
    }

    // ───────── player ─────────

    void OnPlayerClicked()
    {
        RefreshPlayerStats();
        // The tree is rebuilt when the screen shape changes; a picker built on
        // the old card would be talking to elements nobody sees.
        if (_skinPickerCard != _playerOverlay && _playerOverlay != null)
        {
            var avatar = _playerOverlay.Q<VisualElement>(className: "player-avatar");
            _skinPicker = avatar != null ? new SkinPicker(avatar, DogBodySprite) : null;
            _skinPickerCard = _playerOverlay;
        }
        _skinPicker?.Refresh();
        OpenOverlay(_playerOverlay);
    }

    void OnPlayerCloseClicked()
    {
        CloseOverlay(_playerOverlay);
        RefreshProfileName();
        PlayerPrefs.Save();
    }

    /// <summary>The player's best entry on the local board: score and place.</summary>
    void RefreshPlayerStats()
    {
        string name = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));
        int count = PlayerPrefs.GetInt("LB_Count", 0);
        int bestRank = 0, bestScore = 0;
        // Entries are stored best first, so the first match is the best one.
        for (int i = 0; i < count; i++)
        {
            if (!string.Equals(PlayerPrefs.GetString($"LB_Name_{i}", "Player"), name,
                    System.StringComparison.OrdinalIgnoreCase)) continue;
            bestRank = i + 1;
            bestScore = PlayerPrefs.GetInt($"LB_Score_{i}", 0);
            break;
        }
        if (_playerBest != null)
        {
            _playerBest.text = bestRank > 0 ? FormatScore(bestScore) : "\u2013";
            // A third of the card fits five digits at the tile's size; longer scores step down.
            _playerBest.style.fontSize = _playerBest.text.Length > 5 ? new StyleLength(20f) : new StyleLength(StyleKeyword.Null);
        }
        if (_playerRank != null) _playerRank.text = bestRank > 0 ? $"#{bestRank}" : "\u2013";
        if (_playerRuns != null) _playerRuns.text = PlayerPrefs.GetInt("RunsFinished", 0).ToString();
        if (_playerNameLabel != null) _playerNameLabel.text = name;
    }

    void OnSoundSliderChanged(ChangeEvent<float> evt)
    {
        // Moving the slider is a wish to hear something.
        if (AudioManagerScript.Muted && evt.newValue > 0f)
            AudioManagerScript.Muted = false;
        AudioManagerScript.SetSoundVolume(evt.newValue);
        RefreshSoundUI();
    }

    void OnPlayerNameChanged(ChangeEvent<string> evt)
    {
        string name = SanitisePlayerName(evt.newValue);
        // Write back so the field itself shows the truncation — otherwise the
        // player keeps typing into a value that is silently cut on save.
        if (_inputPlayerName != null && _inputPlayerName.value != name)
            _inputPlayerName.SetValueWithoutNotify(name);
        PlayerPrefs.SetString("PlayerName", name);
        RefreshProfileName();
        RefreshPlayerStats();
    }

    /// <summary>
    /// Single gate for every player name that reaches storage or the
    /// leaderboard. This used to live only in ApplyEnteredName, which the
    /// text field's own change handler bypassed — long names then overlapped
    /// the score column on the game-over board.
    /// </summary>
    public const int MaxPlayerNameLength = 12;

    static string SanitisePlayerName(string raw)
    {
        string name = string.IsNullOrWhiteSpace(raw) ? "Player" : raw.Trim();
        if (name.Length > MaxPlayerNameLength)
            name = name.Substring(0, MaxPlayerNameLength);
        return name;
    }

    void ApplySoundVolume(float val)
    {
        AudioManagerScript.ApplySoundVolume(val);
    }

    // ───────── leaderboard ─────────

    void OnLeaderboardClicked()
    {
        PopulateLeaderboard(_leaderboardList,
            SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player")));
        OpenOverlay(_leaderboardOverlay);
    }

    void OnLeaderboardCloseClicked()
    {
        CloseOverlay(_leaderboardOverlay);
    }

    void PopulateLeaderboard(
        VisualElement list,
        string highlightPlayerName = null,
        int centerRank = 0,
        int aboveCount = 0,
        int belowCount = 0)
    {
        if (list == null) return;
        if (useFiniteEndMode)
        {
            PopulateTimeLeaderboard(list, highlightPlayerName, centerRank, aboveCount, belowCount);
            return;
        }
        list.Clear();

        int count = PlayerPrefs.GetInt("LB_Count", 0);
        bool compact = aboveCount > 0 || belowCount > 0;
        if (count == 0)
        {
            var empty = new Label("No scores yet.\nLand on your butt and get on the board!");
            empty.AddToClassList("leaderboard-empty");
            list.Add(empty);
            return;
        }

        int maxShown = Mathf.Min(count, 10);
        bool IsYou(int i, string entryName) =>
            (centerRank > 0 && i + 1 == centerRank)
            || (centerRank == 0 && !string.IsNullOrEmpty(highlightPlayerName)
                && string.Equals(entryName, highlightPlayerName, System.StringComparison.OrdinalIgnoreCase));

        if (compact)
        {
            // Game over: only the player above you, you, and the player below.
            int startIndex = 0, endIndex = Mathf.Min(maxShown, 3) - 1;
            if (centerRank > 0)
            {
                int playerIndex = centerRank - 1;
                startIndex = Mathf.Max(0, playerIndex - aboveCount);
                endIndex = Mathf.Min(maxShown - 1, playerIndex + belowCount);
            }
            for (int i = startIndex; i <= endIndex; i++)
            {
                string entryName = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
                var row = MakeLeaderboardRow(i, entryName, PlayerPrefs.GetInt($"LB_Score_{i}", 0));
                bool you = IsYou(i, entryName);
                row.AddToClassList(you ? "leaderboard-row-you" : "leaderboard-row-dim");
                list.Add(row);
            }
            return;
        }

        // Scores screen: the top three on a podium (2 - 1 - 3), the rest below it.
        var podium = new VisualElement();
        podium.AddToClassList("podium");
        foreach (int i in new[] { 1, 0, 2 })
        {
            var col = new VisualElement();
            col.AddToClassList("podium-col");
            col.AddToClassList($"podium-col--{i + 1}");
            if (i < maxShown)
            {
                string entryName = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
                if (IsYou(i, entryName)) col.AddToClassList("podium-you");
                var medal = new VisualElement();
                medal.AddToClassList("podium-medal");
                var who = new Label(entryName);
                who.AddToClassList("podium-name");
                var pts = new Label(FormatScore(PlayerPrefs.GetInt($"LB_Score_{i}", 0)));
                pts.AddToClassList("podium-score");
                col.Add(medal);
                col.Add(who);
                col.Add(pts);
            }
            var block = new VisualElement();
            block.AddToClassList("podium-block");
            var place = new Label((i + 1).ToString());
            place.AddToClassList("podium-block-label");
            block.Add(place);
            col.Add(block);
            podium.Add(col);
        }
        list.Add(podium);

        var rest = new VisualElement();
        rest.AddToClassList("leaderboard-rest");
        for (int i = 3; i < maxShown; i++)
        {
            string entryName = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
            var row = MakeLeaderboardRow(i, entryName, PlayerPrefs.GetInt($"LB_Score_{i}", 0));
            if (IsYou(i, entryName)) row.AddToClassList("leaderboard-row-you");
            rest.Add(row);
        }
        list.Add(rest);
    }

    static VisualElement MakeLeaderboardRow(int index, string entryName, int score)
    {
        var row = new VisualElement();
        row.AddToClassList("leaderboard-row");
        var rankLabel = new Label($"#{index + 1}");
        rankLabel.AddToClassList("leaderboard-rank");
        var nameLabel = new Label(entryName);
        nameLabel.AddToClassList("leaderboard-name");
        var sc = new Label(FormatScore(score));
        sc.AddToClassList("leaderboard-score");
        row.Add(rankLabel);
        row.Add(nameLabel);
        row.Add(sc);
        return row;
    }

    /// <returns>1-based rank if the score made the top 10, otherwise 0.</returns>
    int SaveScoreToLeaderboard(int score)
    {
        if (score <= 0) return 0;

        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));

        int count = PlayerPrefs.GetInt("LB_Count", 0);
        int maxEntries = 10;

        int[] scores = new int[count];
        string[] names = new string[count];
        for (int i = 0; i < count; i++)
        {
            scores[i] = PlayerPrefs.GetInt($"LB_Score_{i}", 0);
            names[i] = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
        }

        int insertIdx = count;
        for (int i = 0; i < count; i++)
        {
            if (score > scores[i]) { insertIdx = i; break; }
        }

        if (insertIdx >= maxEntries)
            return 0;

        int newCount = Mathf.Min(count + 1, maxEntries);
        PlayerPrefs.SetInt("LB_Count", newCount);

        for (int i = newCount - 1; i > insertIdx; i--)
        {
            int prev = (i - 1 >= 0 && i - 1 < count) ? scores[i - 1] : 0;
            string prevName = (i - 1 >= 0 && i - 1 < count) ? names[i - 1] : "Player";
            PlayerPrefs.SetInt($"LB_Score_{i}", prev);
            PlayerPrefs.SetString($"LB_Name_{i}", prevName);
        }

        PlayerPrefs.SetInt($"LB_Score_{insertIdx}", score);
        PlayerPrefs.SetString($"LB_Name_{insertIdx}", playerName);
        PlayerPrefs.Save();

        return insertIdx < maxEntries ? insertIdx + 1 : 0;
    }

    // ───────── screen shape ─────────

    static readonly Vector2Int PortraitPanelReference = new Vector2Int(450, 800);
    const float PortraitPanelMatch = 0.5f;
    // Panel units of height on a wide screen. The phone layout has 800; a monitor is read
    // from further away and has the width to spare, so everything is drawn larger there.
    const int LandscapePanelHeight = 620;
    int _screenShape = -1;
    PanelSettings _ownPanelSettings;

    /// <summary>
    /// The scale mode below is switched while the game runs. The panel settings are a
    /// project asset, and changing that would write the wide-screen values into it in
    /// the Editor, so the document gets a copy of its own. Documents created later
    /// take their settings from this one and follow along.
    /// </summary>
    void UseOwnPanelSettings()
    {
        if (_ui == null || _ui.panelSettings == null || _ownPanelSettings != null) return;
        _ownPanelSettings = Instantiate(_ui.panelSettings);
        _ownPanelSettings.name = _ui.panelSettings.name + " (runtime)";
        _ui.panelSettings = _ownPanelSettings;
    }

    void OnDestroy()
    {
        if (_ownPanelSettings != null) Destroy(_ownPanelSettings);
    }

    /// <summary>
    /// The layout is built for a phone. On a wide screen the half-and-half scale match
    /// leaves about 450 panel units of height and every stacked card overlaps itself.
    /// Matching height there gives a fixed panel height and lets the width grow instead.
    /// </summary>
    void ApplyScreenShape()
    {
        int shape = ScreenShape.Landscape ? 1 : 0;
        if (shape == _screenShape) return;
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null || _ownPanelSettings == null) return;
        _screenShape = shape;
        _ownPanelSettings.match = shape == 1 ? 1f : PortraitPanelMatch;
        _ownPanelSettings.referenceResolution = shape == 1
            ? new Vector2Int(PortraitPanelReference.x, LandscapePanelHeight)
            : PortraitPanelReference;
        root.EnableInClassList("landscape", shape == 1);
    }

    // ───────── safe area ─────────

    void ApplySafeArea()
    {
        Rect safeArea = Screen.safeArea;
        if (safeArea == _lastSafeArea) return;
        _lastSafeArea = safeArea;

        float sw = Screen.width;
        float sh = Screen.height;
        if (sw <= 0 || sh <= 0) return;

        float topPct = (sh - safeArea.yMax) / sh * 100f;
        float bottomPct = safeArea.y / sh * 100f;
        float leftPct = safeArea.x / sw * 100f;
        float rightPct = (sw - safeArea.xMax) / sw * 100f;

        ApplySafeInsets(_startScreen, topPct, bottomPct, leftPct, rightPct);
        ApplySafeInsets(_gameHud, topPct, bottomPct, leftPct, rightPct);
        ApplySafeInsets(_optionsOverlay, topPct, bottomPct, leftPct, rightPct);
        ApplySafeInsets(_leaderboardOverlay, topPct, bottomPct, leftPct, rightPct);
        ApplySafeInsets(_playerOverlay, topPct, bottomPct, leftPct, rightPct);
        ApplySafeInsets(_gameOverOverlay, topPct, bottomPct, leftPct, rightPct);

        if (_startBottomBar != null)
        {
            _startBottomBar.style.paddingBottom = new Length(bottomPct + 3f, LengthUnit.Percent);
            _startBottomBar.style.paddingLeft = new Length(leftPct + 4f, LengthUnit.Percent);
            _startBottomBar.style.paddingRight = new Length(rightPct + 4f, LengthUnit.Percent);
        }
    }

    static void ApplySafeInsets(VisualElement el, float topPct, float bottomPct,
        float leftPct, float rightPct)
    {
        if (el == null) return;
        el.style.paddingTop = new Length(topPct + 3f, LengthUnit.Percent);
        el.style.paddingLeft = new Length(leftPct + 3f, LengthUnit.Percent);
        el.style.paddingRight = new Length(rightPct + 3f, LengthUnit.Percent);
        el.style.paddingBottom = new Length(bottomPct + 2f, LengthUnit.Percent);
    }

    // ───────── altitude ─────────

    void RefreshAltitudeVisibility()
    {
        if (_altitudeWrap == null) return;
        bool show = altitudePlayer != null && altitudeGroundCollider != null;
        if (show) _altitudeWrap.RemoveFromClassList("hidden");
        else _altitudeWrap.AddToClassList("hidden");
    }

    void UpdateAltitude()
    {
        float heightAboveSurface;
        if (altitudePlayer != null && altitudeGroundCollider != null)
        {
            float groundTop = altitudeGroundCollider.bounds.max.y;
            heightAboveSurface = Mathf.Max(0f, altitudePlayer.position.y - groundTop);
        }
        else
        {
            // Same value PlayerController drives each physics frame (play surface collider).
            heightAboveSurface = GameplayEventBus.HeightAbovePlaySurface;
        }

        // With several dogs airborne, the primary's own height is an arbitrary
        // pick — it says nothing about how the run is going. Read out the
        // leader instead, and keep the run's best underneath it, since that is
        // the number the player is actually competing against.
        float leaderHeight = GameplayEventBus.PartnersActive
            ? Mathf.Max(heightAboveSurface, GameplayEventBus.PartnersMaxHeightAboveSurface)
            : heightAboveSurface;

        if (_gameStarted && leaderHeight > _runPeakHeight) _runPeakHeight = leaderHeight;

        if (_altitudeWrap != null && _altitudeLabel != null)
        {
            if (useFiniteEndMode && goalHeightMeters > 0f)
            {
                int pct = Mathf.RoundToInt(Mathf.Clamp01(heightAboveSurface / goalHeightMeters) * 100f);
                _altitudeLabel.text = $"{pct}%";
            }
            else
            {
                _altitudeLabel.text = $"{leaderHeight:F1} m";
            }
        }

        // BEST lives in the combo ledger on the right now — the left column
        // keeps only the live height.
        if (_altitudePeakLabel != null)
            _altitudePeakLabel.EnableInClassList("hidden", true);

        // Finite-mode win detection.
        if (useFiniteEndMode && _gameStarted && !_gameWon &&
            heightAboveSurface >= goalHeightMeters)
        {
            TriggerGameWon();
        }

        if (_minimapChrome != null)
        {
            float hysteresis = _minimapVisible ? 9f : 0f;
            bool showChrome = _gameStarted &&
                              heightAboveSurface >= (minimapCloseViewMinHeightMeters - hysteresis);
            if (showChrome != _minimapVisible)
            {
                _minimapVisible = showChrome;
                if (showChrome)
                    _minimapChrome.AddToClassList("minimap-visible");
                else
                    _minimapChrome.RemoveFromClassList("minimap-visible");
            }
        }
    }

    // ───────── gameplay HUD events ─────────

    void OnTotalFlipsChanged(int total)
    {
        _totalFlips = total;
        if (_scoreLabel != null)
            _scoreLabel.text = total.ToString();
    }

    /// <summary>
    /// Flip progress as a dotted ring around the bubble (arcade convention) —
    /// replaces the stray bar that used to float underneath.
    /// </summary>
    void UpdateFlipRing(float progress, string tier) =>
        UpdateRingDots(_liveStack, _ringDots, progress, RingOrange);

    readonly System.Collections.Generic.List<VisualElement> _liveStars = new();

    /// <summary>The ring of a partner dog wears that dog's accent, saturated enough to read on the sky.</summary>
    Color PartnerRingColor(int index)
    {
        if (_juggle == null) return RingOrange;
        Color.RGBToHSV(_juggle.PartnerAccent(index), out float h, out float sat, out float v);
        return Color.HSVToRGB(h, Mathf.Max(sat, 0.55f), Mathf.Max(v, 0.95f));
    }

    /// <summary>
    /// Big combos get juicier: gold stars circle the number from x5 (4, 6 at
    /// x10, 8 at x20). Size and colour growth come from the tier classes.
    /// </summary>
    static void UpdateBubbleJuice(VisualElement stack, System.Collections.Generic.List<VisualElement> stars, int flips)
    {
        if (stack == null) return;
        // A rebuilt bubble tree leaves the old stars on the discarded one.
        if (stars.Count > 0 && stars[0].parent != stack) stars.Clear();
        int wanted = flips >= 20 ? 8 : flips >= 10 ? 6 : flips >= 5 ? 4 : 0;
        while (stars.Count < 8)
        {
            var star = new VisualElement { pickingMode = PickingMode.Ignore };
            star.style.position = Position.Absolute;
            star.style.width = star.style.height = 46;
            star.generateVisualContent += DrawStar;
            stack.Add(star);
            stars.Add(star);
        }

        float w = stack.layout.width; if (w <= 0f) w = 210f;
        float h = stack.layout.height; if (h <= 0f) h = 170f;
        float t = Time.unscaledTime;
        float radius = flips >= 20 ? 165f : flips >= 10 ? 150f : 140f;
        for (int i = 0; i < stars.Count; i++)
        {
            var star = stars[i];
            bool on = i < wanted;
            star.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) continue;
            float a = i * Mathf.PI * 2f / wanted + t * 1.5f;
            float r = radius + (i % 2) * 22f;
            star.style.left = w * 0.5f + Mathf.Cos(a) * r - 23f;
            star.style.top = h * 0.5f + Mathf.Sin(a) * r - 23f;
        }
    }

    static readonly Color StarGold = new Color(1f, 200f / 255f, 60f / 255f);

    internal static void DrawStar(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) / 20f;
        var o = r.center - new Vector2(10f, 10f) * s;
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.fillColor = StarGold;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.2f * s;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(P(10f, 1f)); p.LineTo(P(12.4f, 7.6f)); p.LineTo(P(19f, 10f)); p.LineTo(P(12.4f, 12.4f));
        p.LineTo(P(10f, 19f)); p.LineTo(P(7.6f, 12.4f)); p.LineTo(P(1f, 10f)); p.LineTo(P(7.6f, 7.6f));
        p.ClosePath();
        p.Fill();
        p.Stroke();
    }

    /// <summary>Shared ring renderer — every combo bubble (primary and partner) gets the same progress ring:
    /// an orange arc with an ink outline, like the sticker menus. One element, redrawn when the progress moves.</summary>
    static void UpdateRingDots(VisualElement stack, System.Collections.Generic.List<VisualElement> dots, float progress, Color colour)
    {
        if (stack == null) return;

        if (dots.Count == 0)
        {
            var arc = new VisualElement { pickingMode = PickingMode.Ignore };
            arc.style.position = Position.Absolute;
            arc.style.left = arc.style.top = arc.style.right = arc.style.bottom = 0;
            arc.generateVisualContent += DrawFlipArc;
            stack.Insert(0, arc);
            dots.Add(arc);
        }

        var ring = dots[0];
        float p = Mathf.Round(Mathf.Clamp01(progress) * 90f) / 90f;
        if (ring.userData is RingState old && Mathf.Approximately(old.Progress, p) && old.Colour == colour) return;
        ring.userData = new RingState { Progress = p, Colour = colour };
        ring.MarkDirtyRepaint();
    }

    sealed class RingState { public float Progress; public Color Colour; }

    static readonly Color RingOrange = new Color(1f, 154f / 255f, 60f / 255f);

    // 330° is one flip (PlayerController counts a flip every 330°), so the
    // track is 330° long and fills clockwise from 12 o'clock.
    static void DrawFlipArc(MeshGenerationContext ctx)
    {
        var el = ctx.visualElement;
        var state = el.userData as RingState;
        float p = state != null ? state.Progress : 0f;
        Color colour = state != null ? state.Colour : RingOrange;
        var c = el.contentRect.center;
        const float radius = 112f, start = -90f, track = 330f;
        var painter = ctx.painter2D;
        painter.lineCap = LineCap.Round;

        painter.strokeColor = new Color(StickerInk.r, StickerInk.g, StickerInk.b, 0.15f);
        painter.lineWidth = 22f;
        painter.BeginPath();
        painter.Arc(c, radius, start, start + track);
        painter.Stroke();
        if (p <= 0.001f) return;

        painter.strokeColor = StickerInk;
        painter.BeginPath();
        painter.Arc(c, radius, start, start + track * p);
        painter.Stroke();

        painter.strokeColor = colour;
        painter.lineWidth = 10f;
        painter.BeginPath();
        painter.Arc(c, radius, start, start + track * p);
        painter.Stroke();
    }

    /// <summary>
    /// Static screen-anchored combo ledger: headline total + growing multiplier,
    /// one tinted source row per dog. Mirrors the arcade convention where the
    /// score read-out holds still while the action moves.
    /// </summary>
    void UpdateComboPanel()
    {
        if (_comboPanel == null) return;

        bool show = _gameStarted && !_gameOverOpen;
        if (!show)
        {
            _comboPanel.AddToClassList("hidden");
            return;
        }
        _comboPanel.RemoveFromClassList("hidden");

        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();

        // ---- headline: the BANKED combo total ----
        // One currency end to end: spins get banked on landing (fly-in), this
        // number rolls up odometer-style, and the run ends on the same figure.
        var partners = _juggle != null ? _juggle.Partners : null;

        _comboBankShown = Mathf.Lerp(_comboBankShown, _comboBankTotal, Time.unscaledDeltaTime * 6f);
        if (_comboBankTotal - _comboBankShown < 1f) _comboBankShown = _comboBankTotal;
        int shown = Mathf.RoundToInt(_comboBankShown);

        if (_comboPanelTotal != null)
        {
            if (shown != _lastShownBank)
            {
                _comboPanelTotal.text = FormatBank(shown);
                _lastShownBank = shown;
                _bankPulse = Mathf.Max(_bankPulse, 0.35f);   // tick pop while rolling
            }

            // Impact pulse decays; heat colour rises with the total (log ramp).
            _bankPulse = Mathf.MoveTowards(_bankPulse, 0f, Time.unscaledDeltaTime * 4f);
            float ps = 1f + 0.18f * _bankPulse;
            _comboPanelTotal.style.scale = new Scale(new Vector3(ps, ps, 1f));

            // Always the card's violet; the roll-up pulse carries the excitement.
            _comboPanelTotal.style.color = new Color(122f / 255f, 70f / 255f, 184f / 255f);
        }

        // ---- multiplier: purely the number of dogs in play ----
        // It used to drift upward with the combo, which meant it moved while
        // still flying solo — the multiplier has one meaning, and that's dogs.
        if (_comboPanelMult != null)
        {
            if (_maxDogsThisRun != _lastMultShown)
            {
                _comboPanelMult.text = "\u00d7" + _maxDogsThisRun;
                bool grew = _maxDogsThisRun > _lastMultShown && _lastMultShown >= 1;
                _lastMultShown = _maxDogsThisRun;
                if (grew)
                {
                    if (_multSlam != null) StopCoroutine(_multSlam);
                    _multSlam = StartCoroutine(MultSlamRoutine());
                }
            }

            float hot = Mathf.Clamp01((_maxDogsThisRun - 1f) / 3f);
            _comboPanelMult.style.color = Color.Lerp(
                RingOrange, new Color(1f, 0.25f, 0.15f), hot);
            if (_multSlam == null)
            {
                _multPop = Mathf.MoveTowards(_multPop, 0f, Time.unscaledDeltaTime * 3f);
                float pulse = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 7f) * hot + 0.4f * _multPop;
                _comboPanelMult.style.scale = new Scale(new Vector3(pulse, pulse, 1f));
            }
        }

        // ---- living ledger rows: run totals, always on ----
        // The rows ARE the stat display now: total flips of the run, the live
        // height (moved here from the left HUD), and the run's best. Landing
        // chips visibly bump/drain them, but the numbers never blink to zero.
        var lf = EnsureLedgerRow(ref _ledgerFlips, "FLIPS", new Color(1f, 0.85f, 0.4f));
        var lb = EnsureLedgerRow(ref _ledgerBest, "MAX", HeightBlue);
        if (lf != null) lf.text = "<color=#8A6FA8>FLIPS</color>  " + _totalFlips;
        // Shows the BANKED peak, not the live one: the row must hold still
        // until the landing chip arrives and hands the new value over —
        // otherwise the number has already climbed on its own and the flight
        // delivers nothing.
        if (lb != null) lb.text = "<color=#8A6FA8>MAX</color>  " + _bankedPeak + " m";

        // ---- source rows: retired ----
        // Every dog carries its own full counter now, and the breakdown chip
        // explains each bank — a second list of the same numbers was noise.
        int wanted = 0;
        while (_comboPanelRowEls.Count < wanted)
        {
            var row = new VisualElement();
            row.pickingMode = PickingMode.Ignore;
            row.AddToClassList("combo-panel-row");
            var dot = new VisualElement();
            dot.pickingMode = PickingMode.Ignore;
            dot.AddToClassList("combo-panel-row-dot");
            row.Add(dot);
            var lbl = new Label();
            lbl.pickingMode = PickingMode.Ignore;
            lbl.AddToClassList("combo-panel-row-label");
            row.Add(lbl);
            _comboPanelRows.Add(row);
            _comboPanelRowEls.Add(row);
        }

        for (int i = 0; i < _comboPanelRowEls.Count; i++)
        {
            var row = _comboPanelRowEls[i];
            PlayerController dog = partners != null && i < partners.Count ? partners[i] : null;

            bool rowVisible = dog != null && !dog.HasFallen && i < wanted;
            if (!rowVisible) { row.AddToClassList("hidden"); continue; }
            row.RemoveFromClassList("hidden");

            Color tint = _juggle.PartnerAccent(i);
            row[0].style.backgroundColor = tint;          // the dot carries the identity
            var lbl = (Label)row[1];
            lbl.text = dog.CurrentAirborneFlips.ToString();
        }
    }

    void OnPartnersUnlocked(int partnerCount)
    {
        if (!_gameStarted) return;
        _maxDogsThisRun = Mathf.Max(_maxDogsThisRun, 1 + partnerCount);

        // A second unlock landing mid-intro would strand the slow-mo otherwise.
        if (_spawnSpectacle != null) StopCoroutine(_spawnSpectacle);
        ReleaseIntroTimeScale();
        HideIntroOverlay();

        _spawnSpectacle = StartCoroutine(PartnerIntroRoutine(partnerCount));
    }

    IEnumerator PartnerIntroRoutine(int partnerCount)
    {
        switch (partnerIntroStyle)
        {
            case PartnerIntroStyle.Challenger:
                yield return ChallengerIntro(partnerCount);
                break;
            default:
                yield return PartnerSpawnSpectacle(partnerCount);
                break;
        }
        _spawnSpectacle = null;

        // The very first second dog ever: stop and let the gull explain the pack.
        if (PackGuide.Needed && playerController != null && !_gameOverOpen
            && playerController.GetComponent<PackGuide>() == null)
            playerController.gameObject.AddComponent<PackGuide>();
    }

    /// <summary>
    /// A new dog joining the pack is THE moment of a run — full-screen colour
    /// pop, camera shake, UI confetti and a centre-stage banner slamming in.
    /// </summary>
    IEnumerator PartnerSpawnSpectacle(int partnerCount)
    {
        if (cameraHeightZoom != null)
            cameraHeightZoom.TriggerShake(0.55f, 0.45f);
        if (_uiConfetti != null)
            _uiConfetti.Burst();

        // colour pop: two quick fading flashes
        if (_screenFlash != null)
        {
            _screenFlash.RemoveFromClassList("hidden");
            for (int burst = 0; burst < 2; burst++)
            {
                float t = 0f;
                const float flashTime = 0.22f;
                while (t < flashTime)
                {
                    t += Time.unscaledDeltaTime;
                    _screenFlash.style.opacity = Mathf.Lerp(0.8f, 0f, t / flashTime);
                    yield return null;
                }
            }
            _screenFlash.AddToClassList("hidden");
            _screenFlash.style.opacity = 1f;
        }

        if (_partnerBanner != null)
        {
            _partnerBanner.text = PartnerMilestoneLabel(partnerCount);
            _partnerBanner.RemoveFromClassList("hidden");

            const float popTime = 0.24f;
            const float holdTime = 1.3f;
            float t2 = 0f;
            while (t2 < popTime + holdTime)
            {
                t2 += Time.unscaledDeltaTime;
                if (t2 < popTime)
                {
                    float u = Mathf.Clamp01(t2 / popTime);
                    float c = 2.4f;
                    float eased = 1f + (c + 1f) * Mathf.Pow(u - 1f, 3f) + c * Mathf.Pow(u - 1f, 2f);
                    float sc = Mathf.LerpUnclamped(0.2f, 1f, eased);
                    _partnerBanner.style.scale = new Scale(new Vector3(sc, sc, 1f));
                }
                else
                {
                    float w = (t2 - popTime) * 8f;
                    float sc = 1f + 0.05f * Mathf.Sin(w);
                    _partnerBanner.style.scale = new Scale(new Vector3(sc, sc, 1f));
                    _partnerBanner.style.rotate = new Rotate(new Angle(-4f + Mathf.Sin(w * 1.4f) * 2f, AngleUnit.Degree));
                }
                yield return null;
            }
            _partnerBanner.AddToClassList("hidden");
            _partnerBanner.style.scale = StyleKeyword.Null;
            _partnerBanner.style.rotate = StyleKeyword.Null;
        }
        _spawnSpectacle = null;
    }

    // ═══════════ PARTNER INTROS ═══════════
    // Both styles animate on UNSCALED time: the Challenger intro slows the
    // world down on purpose, and its own presentation must not slow with it.

    static Translate Pct(float x, float y) =>
        new(new Length(x, LengthUnit.Percent), new Length(y, LengthUnit.Percent));

    void ShowIntroOverlay()
    {
        if (_partnerIntro == null) return;
        _partnerIntro.RemoveFromClassList("hidden");
        _partnerIntro.BringToFront();
    }

    void HideIntroOverlay()
    {
        if (_partnerIntro != null) _partnerIntro.AddToClassList("hidden");

        ParkIntroPiece(_introBarTop, Pct(-110f, 0f));
        ParkIntroPiece(_introBarBottom, Pct(110f, 0f));
        ParkIntroPiece(_introSilhouette, Pct(0f, -260f));
        ParkIntroPiece(_introHeadline, Pct(0f, 0f));
        if (_introCard != null) _introCard.style.opacity = 0f;
        foreach (var st in _introStars) st.style.opacity = 0f;
        HideElementIfPresent(_introSilhouette);
        HideElementIfPresent(_introHeadline);
        HideElementIfPresent(_introShockwave);

        if (_partnerIntro != null) _partnerIntro.style.backgroundColor = Color.clear;
        if (_introStreaks != null)
            for (int i = 0; i < _introStreaks.Length; i++)
                if (_introStreaks[i] != null) _introStreaks[i].style.opacity = 0f;
    }

    static void ParkIntroPiece(VisualElement el, Translate parked)
    {
        if (el == null) return;
        el.style.translate = parked;
        el.style.scale = StyleKeyword.Null;
        el.style.rotate = StyleKeyword.Null;
    }

    static void HideElementIfPresent(VisualElement el)
    {
        if (el != null) el.AddToClassList("hidden");
    }

    static void RevealIntroPiece(VisualElement el)
    {
        if (el != null) el.RemoveFromClassList("hidden");
    }

    // The project's Fixed Timestep, captured before any intro can scale it.
    float _baseFixedDelta;

    /// <summary>
    /// Enter or deepen the intro's slow-motion.
    ///
    /// Physics advances at timeScale / fixedDeltaTime steps per REAL second, so
    /// dropping timeScale to the hit-stop value alone left the simulation
    /// running about twice a second while the screen kept drawing sixty frames
    /// — the dogs moved in visible jumps and the whole moment read as a stutter
    /// rather than as slow motion. Scaling the step by the same factor keeps the
    /// physics rate exactly where it was.
    /// </summary>
    void SetIntroTimeScale(float scale)
    {
        if (_baseFixedDelta <= 0f) _baseFixedDelta = Time.fixedDeltaTime;
        Time.timeScale = scale;
        Time.fixedDeltaTime = _baseFixedDelta * scale;
    }

    void ReleaseIntroTimeScale()
    {
        // Unconditional: the project's step is the right value in every state,
        // including the ones where the slow-mo was never ours to begin with.
        if (_baseFixedDelta > 0f) Time.fixedDeltaTime = _baseFixedDelta;

        if (!_introTimeScaleOwned) return;
        _introTimeScaleOwned = false;

        // Game-over and the win screen both freeze the world at 0. If one of
        // them got there first, restoring 1f here would unfreeze it behind the
        // end screen. Anything in (0, challengerTimeScale] is ours though —
        // including the brief hit-stop dip below the base slow-mo.
        if (Time.timeScale > 0f && Time.timeScale <= challengerTimeScale + 0.001f)
            Time.timeScale = 1f;
    }

    /// <summary>The dog unlocked by this event, or null if it is already gone.</summary>
    PlayerController NewestPartner(int partnerCount)
    {
        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        var partners = _juggle != null ? _juggle.Partners : null;
        int index = partnerCount - 1;
        if (partners == null || index < 0 || index >= partners.Count) return null;
        return partners[index];
    }

    /// <summary>
    /// The sprite the player actually sees. The dog's hierarchy also carries
    /// disabled placeholder renderers (a Square and a Capsule) that come first
    /// in hierarchy order, so "the first SpriteRenderer" is a box, not a dog.
    /// </summary>
    Sprite PrimaryDogSprite()
    {
        if (playerController == null) return null;

        var renderers = playerController.PlayerRoot.GetComponentsInChildren<SpriteRenderer>(true);
        Sprite fallback = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            var sr = renderers[i];
            if (sr == null || sr.sprite == null) continue;
            if (sr.enabled && sr.gameObject.activeInHierarchy)
                return sr.sprite;
            if (fallback == null) fallback = sr.sprite;
        }
        return fallback;
    }

    Color PartnerIntroTint(int partnerCount)
    {
        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        return _juggle != null ? _juggle.PartnerAccent(partnerCount - 1) : Color.white;
    }

    static string ChallengerHeadline(int partnerCount)
    {
        // Line breaks are explicit: left to wrap on its own, "CHALLENGER!" splits
        // mid-word on a narrow portrait panel. The ×N is its own pink stamp.
        return partnerCount switch
        {
            1 => "NEW\nCHALLENGER!",
            2 => "ANOTHER\nONE!",
            _ => "DOG\nSTORM!",
        };
    }

    static string PartnerDogName(int partnerCount) => partnerCount switch
    {
        1 => "BLUE DOG",
        2 => "PURPLE DOG",
        _ => "PINK DOG",
    };

    // The new dog in its own colour: pre-recoloured art (UI Toolkit images
    // take no custom shader), same hues as the in-game recolour and the ring.
    static Texture2D PartnerArt(string kind, int partnerCount) =>
        Resources.Load<Texture2D>($"Partner/Partner{kind}{Mathf.Clamp(partnerCount, 1, 3)}");

    VisualElement _introCard, _introCardPortrait;
    Label _introCardName, _introX2;
    readonly System.Collections.Generic.List<VisualElement> _introStars = new();

    void EnsureChallengerPieces()
    {
        if (_introCard != null && _introCard.panel != null) return;
        _introCard = new VisualElement { pickingMode = PickingMode.Ignore };
        _introCard.AddToClassList("intro-card");
        _introCardPortrait = new VisualElement { pickingMode = PickingMode.Ignore };
        _introCardPortrait.AddToClassList("intro-card-portrait");
        _introCardName = new Label { pickingMode = PickingMode.Ignore };
        _introCardName.AddToClassList("intro-card-name");
        var sub = new Label("JOINS THE PAN") { pickingMode = PickingMode.Ignore };
        sub.AddToClassList("intro-card-sub");
        _introX2 = new Label { pickingMode = PickingMode.Ignore };
        _introX2.AddToClassList("intro-x2");
        _introCard.Add(_introCardPortrait);
        _introCard.Add(_introCardName);
        _introCard.Add(sub);
        _introCard.Add(_introX2);
        _partnerIntro.Add(_introCard);

        _introStars.Clear();
        for (int i = 0; i < 6; i++)
        {
            var star = new VisualElement { pickingMode = PickingMode.Ignore };
            star.AddToClassList("intro-star");
            star.generateVisualContent += DrawStar;
            _partnerIntro.Add(star);
            _introStars.Add(star);
        }
    }

    /// <summary>
    /// The new dog's entrance in the sticker look (the "Kombi" mock): tape
    /// strips slide in from both sides, the new dog drops in in its own
    /// colour, NEW CHALLENGER! slams in logo letters with a shake and a burst
    /// of stars, a small wanted card with the dog's head rises underneath and
    /// the pink ×N stamp slaps onto it.
    /// </summary>
    IEnumerator ChallengerIntro(int partnerCount)
    {
        if (_partnerIntro == null || _introHeadline == null)
        {
            // No overlay in this UXML — the banner is the honest fallback.
            yield return PartnerSpawnSpectacle(partnerCount);
            yield break;
        }

        ShowIntroOverlay();
        EnsureChallengerPieces();

        var dogArt = PartnerArt("Dog", partnerCount);
        bool hasDog = _introSilhouette != null && dogArt != null;
        if (hasDog)
        {
            _introSilhouette.style.backgroundImage = new StyleBackground(dogArt);
            _introSilhouette.style.unityBackgroundImageTintColor = Color.white;
            ParkIntroPiece(_introSilhouette, Pct(0f, -260f));
            RevealIntroPiece(_introSilhouette);
        }

        var headArt = PartnerArt("Head", partnerCount);
        if (headArt != null) _introCardPortrait.style.backgroundImage = new StyleBackground(headArt);
        Color ring = PartnerIntroTint(partnerCount);
        Color.RGBToHSV(ring, out float rh, out float rs, out float rv);
        ring = Color.HSVToRGB(rh, Mathf.Max(rs, 0.55f), Mathf.Max(rv, 0.95f));
        _introCardPortrait.style.borderTopColor = _introCardPortrait.style.borderBottomColor =
            _introCardPortrait.style.borderLeftColor = _introCardPortrait.style.borderRightColor = ring;
        _introCardName.text = PartnerDogName(partnerCount);
        _introX2.text = "\u00d7" + (partnerCount + 1);

        _introHeadline.text = ChallengerHeadline(partnerCount);
        ParkIntroPiece(_introHeadline, Pct(0f, 0f));
        RevealIntroPiece(_introHeadline);
        _introHeadline.style.opacity = 0f;
        _introCard.style.opacity = 0f;
        _introX2.style.opacity = 0f;
        foreach (var st in _introStars) st.style.opacity = 0f;
        ParkIntroPiece(_introBarTop, Pct(-110f, 0f));
        ParkIntroPiece(_introBarBottom, Pct(110f, 0f));

        _introTimeScaleOwned = true;
        SetIntroTimeScale(challengerTimeScale);
        // The moment is a pause: no flips start while it plays, and a thumb
        // still down from before is let go so the pack does not spin through it.
        InputBlocked = true;
        playerController?.SetExternalFlipHeld(false);

        var veil = new Color(0.09f, 0.03f, 0.16f, 0f);
        const float veilAlpha = 0.5f;
        bool slammed = false;

        // The mock's beats, one by one; once everything has arrived it holds
        // still — the motion is in the entrance, not afterwards.
        const float total = 2.6f, outTime = 0.4f;
        float t = 0f;
        while (t < total)
        {
            t += Time.unscaledDeltaTime;

            veil.a = veilAlpha * Seg(t, 0f, 0.25f);
            _partnerIntro.style.backgroundColor = veil;

            // tape strips slide in from both sides
            float bars = Ease3(Seg(t, 0f, 0.25f));
            if (_introBarTop != null) _introBarTop.style.translate = Pct(Mathf.Lerp(-110f, 0f, bars), 0f);
            if (_introBarBottom != null) _introBarBottom.style.translate = Pct(Mathf.Lerp(110f, 0f, bars), 0f);

            // the new dog drops in turning upright, squashes on arrival
            if (hasDog)
            {
                float d = Seg(t, 0.15f, 0.55f);
                _introSilhouette.style.translate = Pct(0f, Mathf.Lerp(-260f, 0f, d * d * (3f - 2f * d)));
                _introSilhouette.style.rotate = new Rotate(Mathf.Lerp(-160f, 0f, d));
                float sq = d < 1f ? 1f : Mathf.Lerp(1.25f, 1f, Seg(t, 0.55f, 0.75f));
                _introSilhouette.style.scale = new Scale(new Vector3(sq, sq, 1f));
            }

            // NEW CHALLENGER! slams from three times its size, with a jolt
            float h = Seg(t, 0.55f, 0.7f);
            if (h > 0f)
            {
                _introHeadline.style.opacity = 1f;
                float sc = Mathf.Lerp(3f, 1f, h * h * (3f - 2f * h));
                _introHeadline.style.scale = new Scale(new Vector3(sc, sc, 1f));
                _introHeadline.style.rotate = new Rotate(-4f);
            }
            if (!slammed && h >= 1f)
            {
                slammed = true;
                if (cameraHeightZoom != null) cameraHeightZoom.TriggerShake(0.35f, 0.12f);
                if (_uiConfetti != null) _uiConfetti.Burst();
            }
            PlaceIntroStars(Seg(t, 0.7f, 1.2f));

            // the wanted card rises under it, then the ×N stamp slaps on
            float c = Seg(t, 0.85f, 1.1f);
            if (c > 0f)
            {
                _introCard.style.opacity = 1f;
                _introCard.style.translate = new Translate(Length.Percent(-50f), Mathf.LerpUnclamped(80f, 0f, EaseOutBackIntro(c, 1.9f)));
                _introCard.style.rotate = new Rotate(-3f);
            }
            float k = Seg(t, 1.15f, 1.28f);
            if (k > 0f)
            {
                _introX2.style.opacity = 1f;
                float ks = Mathf.Lerp(2.4f, 1f, k * k * (3f - 2f * k));
                _introX2.style.scale = new Scale(new Vector3(ks, ks, 1f));
            }
            yield return null;
        }

        // ── out: everything fades, the strips slide back out ─────────────────
        float o = 0f;
        while (o < outTime)
        {
            o += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(o / outTime);
            float fade = 1f - u;
            if (_introBarTop != null) _introBarTop.style.translate = Pct(Mathf.Lerp(0f, -110f, u * u), 0f);
            if (_introBarBottom != null) _introBarBottom.style.translate = Pct(Mathf.Lerp(0f, 110f, u * u), 0f);
            _introHeadline.style.opacity = fade;
            _introCard.style.opacity = fade;
            if (hasDog) _introSilhouette.style.opacity = fade;
            foreach (var st in _introStars) st.style.opacity = Mathf.Min(st.resolvedStyle.opacity, fade);
            veil.a = veilAlpha * fade;
            _partnerIntro.style.backgroundColor = veil;
            yield return null;
        }
        if (hasDog) _introSilhouette.style.opacity = StyleKeyword.Null;

        ReleaseIntroTimeScale();
        HideIntroOverlay();
        // A short breath before the thumb counts again.
        yield return new WaitForSecondsRealtime(0.5f);
        InputBlocked = false;
    }

    static float Seg(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));
    static float Ease3(float u) => 1f - Mathf.Pow(1f - u, 3f);

    // Stars burst out of the headline at the slam, spin and are gone (u = 0..1).
    void PlaceIntroStars(float u)
    {
        if (_introStars.Count == 0 || _partnerIntro == null) return;
        var box = _introHeadline.layout;
        Vector2 c = box.width > 0f ? box.center : new Vector2(_partnerIntro.layout.width * 0.5f, _partnerIntro.layout.height * 0.24f);
        float r = Mathf.Lerp(20f, 175f, u * u * (3f - 2f * u));
        for (int i = 0; i < _introStars.Count; i++)
        {
            var st = _introStars[i];
            float a = i * Mathf.PI * 2f / _introStars.Count + 0.3f;
            st.style.left = c.x + Mathf.Cos(a) * r - 18f;
            st.style.top = c.y + Mathf.Sin(a) * r * 0.7f - 18f;
            st.style.rotate = new Rotate(u * 180f);
            st.style.scale = StyleKeyword.Null;
            st.style.opacity = u > 0f && u < 1f ? 1f : 0f;
        }
    }

    static float EaseOutBackIntro(float t, float overshoot)
    {
        float c3 = overshoot + 1f;
        float x = t - 1f;
        return 1f + c3 * x * x * x + overshoot * x * x;
    }

    static string PartnerMilestoneLabel(int partnerCount) => partnerCount switch
    {
        1 => "DOUBLE DOG!\nSCORE \u00d72",
        2 => "TRIPLE DOG!\nSCORE \u00d73",
        _ => $"DOG STORM!\nSCORE \u00d7{partnerCount + 1}",
    };

    static string PartnerMilestoneClass(int partnerCount) => "ms-5";

    // 6-tier escalation used by both live counter & landing popup.
    static string TierForFlips(int flips)
    {
        if (flips <= 0) return "tier-live-zero";
        if (flips <= 1) return "tier-low";
        if (flips <= 4) return "tier-mid";
        if (flips <= 9) return "tier-high";
        if (flips <= 19) return "tier-hype";
        return "tier-god";
    }

    static void ApplyTier(VisualElement el, string tier)
    {
        if (el == null) return;
        foreach (string c in TierClasses) el.RemoveFromClassList(c);
        el.AddToClassList(tier);
    }

    // Returns the milestone tuple if newN just crossed any threshold from oldN.
    static bool TryGetCrossedMilestone(int oldN, int newN, out string word, out string cls)
    {
        // Crossing in reverse order so 100 wins over 50 etc.
        for (int i = LiveMilestones.Length - 1; i >= 0; i--)
        {
            var m = LiveMilestones[i];
            if (oldN < m.threshold && newN >= m.threshold)
            {
                word = m.word;
                cls = m.cls;
                return true;
            }
        }
        word = null; cls = null;
        return false;
    }

    VisualElement ComboRootOrRoot()
    {
        if (_ui == null) _ui = GetComponent<UIDocument>();
        VisualElement ve = _ui != null ? _ui.rootVisualElement : null;
        if (ve == null) return null;
        VisualElement named = ve.Q<VisualElement>("combo-root");
        return named != null ? named : ve;
    }

    void OnAirborneFlipProgress(AirborneFlipProgressInfo info)
    {
        if (!_gameStarted) return;

        if (_liveWrap == null || _liveLabel == null) CacheFlipComboWorldRefs();
        if (_liveWrap == null || _liveLabel == null) return;

        if (!info.IsAirborne)
        {
            if (!_bubbleTallyActive)
            {
                _liveWrap.AddToClassList("hidden");
                HideMilestone();
            }
            _lastLiveFlipFloor = -1;
            return;
        }

        _liveWrap.RemoveFromClassList("hidden");

        int n = info.VisibleFullFlipCount;
        _liveLabel.text = n > 0 ? $"x{n}" : string.Empty;

        string tier = TierForFlips(n);
        ApplyTier(_liveLabel, tier);
        ApplyTier(_liveAuraInner, tier);
        ApplyTier(_liveAuraOuter, tier);
        ApplyTier(_meterFill, tier);

        UpdateFlipRing(Mathf.Clamp01(info.ProgressTowardNextFlip), tier);
        UpdateBubbleJuice(_liveStack, _liveStars, n);

        bool incremented = n > _lastLiveFlipFloor && (_lastLiveFlipFloor >= 0 || n >= 1);
        if (incremented)
        {
            if (_punchRoutine != null) StopCoroutine(_punchRoutine);
            _punchRoutine = StartCoroutine(PunchLabelRoutine(_liveLabel, n));

            if (TryGetCrossedMilestone(Mathf.Max(0, _lastLiveFlipFloor), n, out string word, out string cls))
                TriggerMilestone(word, cls);
        }

        _lastLiveFlipFloor = n;
    }

    // ───────── placement: Y from height above play surface only ─────────

    Camera ResolveCamera()
    {
        if (_cachedCam != null && _cachedCam.isActiveAndEnabled) return _cachedCam;
        _cachedCam = Camera.main;
        return _cachedCam;
    }

    /// <summary>
    /// The bubble rides beside the PRIMARY dog at a constant screen offset. It
    /// used to blend between a height-space anchor and a "dock onto the lens"
    /// offset (with a 2x panel-size compensation) — with several dogs the lens
    /// toggles constantly as dogs cross the frame edge, which pumped the
    /// bubble's size and position every few seconds.
    /// </summary>
    void UpdateLiveCounterPlacement()
    {
        if (_worldFlipComboTransform == null) return;

        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return;

        // Same rule as the partner bubbles: when this counter's dog is off
        // screen (edge marker showing), the counter goes with it.
        if (_liveWrap != null)
        {
            bool hide = _gameOverOpen
                || (playerController != null && OffscreenDogIndicators.IsMarked(playerController));
            _liveWrap.style.display = hide ? (StyleEnum<DisplayStyle>)DisplayStyle.None : StyleKeyword.Null;
        }

        float halfW = cam.orthographicSize * cam.aspect;
        float halfH = cam.orthographicSize;
        Vector3 c = cam.transform.position;

        // Anchor on the primary dog's physics centre (the body transform
        // wobbles with rotation); fall back to height-space if it is gone.
        Vector2 anchor;
        var rb = playerController != null ? playerController.GetComponent<Rigidbody2D>() : null;
        anchor = rb != null
            ? rb.worldCenterOfMass
            : new Vector2(c.x, GameplayEventBus.HeightAbovePlaySurface);

        _liveCounterSide = ComboSide(anchor.x, c.x, halfW, _liveCounterSide);
        _liveCounterArcU = ComboArcProgress(
            playerController, rb,
            ref _liveCounterLaunchVy, ref _liveCounterPrevVy, ref _liveCounterApexHeight,
            _liveCounterArcU, _liveCounterBurstHoldUntil, ref _liveCounterWasHeld);
        Vector2 orbit = ComboOrbitOffset(_liveCounterArcU, _liveCounterSide, halfH);

        // No frustum clamping: clamping moves the bubble relative to its dog,
        // which is exactly the varying gap this orbit exists to remove. The
        // counter is hidden anyway once its dog leaves the frame.
        Vector3 pos = new Vector3(
            anchor.x + orbit.x,
            anchor.y + orbit.y,
            liveCounterWorldOffset.z);

        // While the dog is shown inside a fused lens bubble, orbiting the dog
        // means orbiting INTO the glass. The counter docks beside the fused
        // bubble instead, at the height of this dog's band.
        pos = DockAtFusedBubble(playerController, c.x, pos);

        // Smoothed: the anchor JUMPS when a fusion starts or ends (orbit and
        // dock are different places), and a counter that teleports reads as a
        // glitch. Everything else about it stays exact.
        if (!_liveCounterPosInit) { _liveCounterSmoothedPos = pos; _liveCounterPosInit = true; }
        _liveCounterSmoothedPos = Vector3.Lerp(
            _liveCounterSmoothedPos, pos, 1f - Mathf.Exp(-10f * Time.deltaTime));
        pos = _liveCounterSmoothedPos;

        _worldFlipComboTransform.position = pos;
        _worldFlipComboTransform.rotation = Quaternion.identity;

        UpdateFlipComboLensVisuals(IsMagnifyingLensVisible());
    }

    /// <summary>
    /// If this dog is currently displayed inside a fused lens bubble, its
    /// combo counter belongs beside that bubble — at its band's height, on the
    /// side facing the screen centre — not orbiting a dog that is visually
    /// inside the glass (where it sat ON the bubble and read as clutter).
    /// </summary>
    Vector3 DockAtFusedBubble(PlayerController dog, float camX, Vector3 fallback)
    {
        var lens = MagnifiyingLens.ForDog(dog);
        if (lens == null ||
            !lens.TryGetFusedBadgeAnchor(
                out Vector2 fc, out float fr, out float side, out int slot, out int slots))
            return fallback;

        // Spacing in units of the BASE bubble radius, not the fused one: the
        // counters keep their screen size no matter how big the fused bubble
        // grows, so spacing that scaled with the fused radius left them
        // overlapping beside a small bubble and scattered beside a big one.
        float r0 = lens.BubbleBaseWorldRadius;
        return new Vector3(
            fc.x + side * (fr + r0 * 0.95f),
            fc.y + (slot - (slots - 1) * 0.5f) * r0 * 1.7f,
            fallback.z);
    }

    float GetLensZoomRatio()
    {
        if (magnifyingLens == null)
            magnifyingLens = FindAnyObjectByType<MagnifiyingLens>();
        if (magnifyingLens != null && magnifyingLens.OverallSizeMultiplier > 0f)
            return magnifyingLens.ScreenSizeScaleFactor / magnifyingLens.OverallSizeMultiplier;

        Camera cam = ResolveCamera();
        if (cam == null) return 1f;

        float zoomBase = referenceOrthoSize;
        float zoomCurrent = cam.orthographicSize;

        if (cameraHeightZoom == null)
            cameraHeightZoom = FindAnyObjectByType<CameraHeightZoom>();
        if (cameraHeightZoom != null)
        {
            zoomBase = cameraHeightZoom.BaseOrthoSize;
            zoomCurrent = cameraHeightZoom.CurrentOrthoSize;
        }

        return zoomBase > 0f ? zoomCurrent / zoomBase : 1f;
    }

    bool IsMagnifyingLensVisible()
    {
        if (magnifyingLens == null)
            magnifyingLens = FindAnyObjectByType<MagnifiyingLens>();
        return magnifyingLens != null && magnifyingLens.IsMinimapVisible;
    }

    void UpdateFlipComboLensVisuals(bool lensActive)
    {
        if (_liveWrap == null) return;

        if (lensActive && !_flipComboLensClassApplied)
        {
            _liveWrap.AddToClassList("live-flip-wrap--lens-active");
            _flipComboLensClassApplied = true;
        }
        else if (!lensActive && _flipComboLensClassApplied)
        {
            _liveWrap.RemoveFromClassList("live-flip-wrap--lens-active");
            _flipComboLensClassApplied = false;
        }
    }

    void MaintainFlipComboScreenSize()
    {
        if (_worldFlipComboTransform == null) return;

        Camera cam = ResolveCamera();
        if (cam == null || !cam.orthographic) return;

        float scaleFactor = ComputeFlipComboScreenSizeScale();
        if (scaleFactor <= 0f) return;

        // Same partnerComboScale as the partner bubbles — the primary counter
        // ran un-shrunk for no reason and dwarfed the others.
        _worldFlipComboTransform.localScale = _flipComboBaseScale * scaleFactor * partnerComboScale;
    }

    // ───────── per-dog combo bubbles (partners) ─────────
    //
    // Every partner dog carries its OWN counter showing only its own spins,
    // tinted with the dog's accent colour. Reuses the FlipComboWorld tree but
    // drives only label + auras — meter, milestones and punch stay exclusive
    // to the primary counter.

    class PartnerComboBubble
    {
        public PlayerController Dog;
        public Transform Root;
        public UIDocument Doc;
        public VisualElement Wrap;
        public VisualElement AuraInner, AuraOuter;
        public Label Label;
        public VisualElement Stack;
        public readonly System.Collections.Generic.List<VisualElement> RingDots = new();
        public readonly System.Collections.Generic.List<VisualElement> Stars = new();
        public int LastFlips = -1;
        public bool Tinted;
        public Coroutine Punch;

        /// <summary>Smoothed progress (0..1) along the jump arc.</summary>
        public float ArcU;
        public Vector3 SmoothedPos;
        public bool PosInit;
        public float LaunchVy;
        public float PrevVy;
        public float ApexHeight;
        public float BurstHoldUntil;
        public bool WasHeld;

        /// <summary>
        /// UIDocument panels build a frame late AND rebuild their root tree
        /// after initialisation — cached refs then point into the discarded
        /// tree (writes vanish, the live tree shows UXML defaults). Re-query
        /// whenever the cached label is detached from a panel.
        /// </summary>
        public bool EnsureRefs()
        {
            if (Label != null && Label.panel != null) return true;
            var root = Doc != null ? Doc.rootVisualElement : null;
            if (root == null) return false;

            Tinted = false;   // fresh elements need the accent again
            LastFlips = -1;   // ...and the label rewritten

            Wrap = root.Q<VisualElement>("live-flip-wrap");
            AuraInner = root.Q<VisualElement>("live-flip-aura");
            AuraOuter = root.Q<VisualElement>("live-flip-aura-outer");
            Label = root.Q<Label>("live-flip-label");
            Stack = root.Q<VisualElement>("live-flip-stack");
            RingDots.Clear();   // old dots died with the discarded tree
            Stars.Clear();      // ...and so did the stars
            root.Q<VisualElement>("live-flip-meter")?.AddToClassList("hidden");
            root.Q<Label>("live-flip-milestone")?.AddToClassList("hidden");
            root.Q<Label>("combo-dogs-chip")?.AddToClassList("hidden");
            Wrap?.RemoveFromClassList("hidden");
            return Label != null;
        }
    }

    readonly System.Collections.Generic.List<PartnerComboBubble> _partnerBubbles = new();

    void SyncPartnerComboBubbles()
    {
        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        var partners = _juggle != null ? _juggle.Partners : null;
        int wanted = partners != null ? partners.Count : 0;

        // Retire bubbles whose dog is gone (run reset destroys partners).
        for (int i = _partnerBubbles.Count - 1; i >= 0; i--)
        {
            if (i >= wanted || partners[i] == null || _partnerBubbles[i].Dog != partners[i])
            {
                if (_partnerBubbles[i].Root != null)
                    Destroy(_partnerBubbles[i].Root.gameObject);
                _partnerBubbles.RemoveAt(i);
            }
        }

        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return;

        for (int i = 0; i < wanted; i++)
        {
            var dog = partners[i];
            if (dog == null) continue;

            if (i >= _partnerBubbles.Count)
            {
                var bubble = CreatePartnerComboBubble(dog);
                if (bubble == null) return; // panel settings/tree missing
                _partnerBubbles.Add(bubble);
            }

            UpdatePartnerComboBubble(_partnerBubbles[i], i, cam);
        }
    }

    PartnerComboBubble CreatePartnerComboBubble(PlayerController dog)
    {
        if (flipComboWorldTree == null)
            flipComboWorldTree = Resources.Load<VisualTreeAsset>("UI/FlipComboWorld");
        if (flipComboPanelSettings == null || flipComboWorldTree == null) return null;

        var go = new GameObject("PartnerFlipCombo");
        var doc = go.AddComponent<UIDocument>();
        doc.panelSettings = flipComboPanelSettings;
        doc.visualTreeAsset = flipComboWorldTree;
        doc.sortingOrder = -5;
        ConfigureWorldSpacePanel(doc, 600f, 400f);

        var bubble = new PartnerComboBubble { Dog = dog, Root = go.transform, Doc = doc };
        bubble.EnsureRefs();
        return bubble;
    }

    void UpdatePartnerComboBubble(PartnerComboBubble b, int index, Camera cam)
    {
        if (b.Root == null) return;

        bool show = GameStarted && !_gameOverOpen && b.Dog != null && !b.Dog.HasFallen
            && !OffscreenDogIndicators.IsMarked(b.Dog);
        b.Root.gameObject.SetActive(show);
        if (!show) return;

        if (!b.EnsureRefs()) return;

        // Identical design to the primary counter: same tier classes drive
        // aura scale/opacity and label size (the growth), same punch on every
        // new flip. Only the aura HUE is overridden with the dog's accent —
        // inline background-color wins over the tier palette while the tier's
        // opacity/scale keep animating.
        int flips = b.Dog.CurrentAirborneFlips;
        string tier = TierForFlips(flips);
        ApplyTier(b.Label, tier);
        ApplyTier(b.AuraInner, tier);
        ApplyTier(b.AuraOuter, tier);

        if (!b.Tinted && _juggle != null && b.AuraInner != null)
        {
            Color accent = _juggle.PartnerAccent(index);
            b.AuraInner.style.backgroundColor = new Color(accent.r, accent.g, accent.b, 0.85f);
            if (b.AuraOuter != null)
                b.AuraOuter.style.backgroundColor = new Color(accent.r, accent.g, accent.b, 0.45f);
            b.Tinted = true;
        }

        if (flips != b.LastFlips && b.Label != null)
        {
            b.Label.text = flips > 0 ? "x" + flips : string.Empty;
            if (flips > b.LastFlips && b.LastFlips >= 0 && flips >= 1)
            {
                if (b.Punch != null) StopCoroutine(b.Punch);
                b.Punch = StartCoroutine(PunchLabelRoutine(b.Label, flips));
            }
            b.LastFlips = flips;
        }

        UpdateRingDots(b.Stack, b.RingDots, b.Dog.CurrentFlipProgress, PartnerRingColor(index));
        UpdateBubbleJuice(b.Stack, b.Stars, flips);

        float halfW = cam.orthographicSize * cam.aspect;
        float halfH = cam.orthographicSize;
        Vector3 c = cam.transform.position;

        var rb = b.Dog.GetComponent<Rigidbody2D>();
        Vector2 anchor = rb != null ? rb.worldCenterOfMass : (Vector2)b.Dog.transform.position;

        // Dogs left of the primary carry their bubble on their LEFT side —
        // keeps every bubble on the outside of the pack instead of piling
        // toward the middle.
        float mainX = playerController != null ? playerController.PlayerRoot.position.x : c.x;
        float side = b.Dog.PlayerRoot.position.x < mainX ? -1f : 1f;

        b.ArcU = ComboArcProgress(
            b.Dog, rb,
            ref b.LaunchVy, ref b.PrevVy, ref b.ApexHeight,
            b.ArcU, b.BurstHoldUntil, ref b.WasHeld);
        Vector2 orbit = ComboOrbitOffset(b.ArcU, side, halfH);

        float scaleFactor = Mathf.Max(0.001f, ComputeFlipComboScreenSizeScale()) * partnerComboScale;
        Vector3 pos = new Vector3(
            anchor.x + orbit.x,
            anchor.y + orbit.y,
            liveCounterWorldOffset.z);

        // Docked beside the fused bubble while this dog rides inside it.
        pos = DockAtFusedBubble(b.Dog, c.x, pos);

        // Smoothed for the same reason as the primary counter: the dock/orbit
        // handover must glide, not teleport.
        if (!b.PosInit) { b.SmoothedPos = pos; b.PosInit = true; }
        b.SmoothedPos = Vector3.Lerp(b.SmoothedPos, pos, 1f - Mathf.Exp(-10f * Time.deltaTime));
        pos = b.SmoothedPos;

        b.Root.position = pos;
        b.Root.rotation = Quaternion.identity;
        b.Root.localScale = Vector3.one * scaleFactor;
    }

    // ───────── combo banking (THPS-style: land clean to bank your spins) ─────────
    //
    // Every clean landing converts that dog's spins into score and visibly
    // flies it into the static panel; a crash forfeits the unbanked spins.
    // bank = flips × 10 × (1 + arcHeight/100) × (perfect ? 2 : 1) × dogs.

    int _comboBankTotal;
    /// <summary>The run's score: what the bank will read once every chip has landed.</summary>
    int _runScore;
    int _bankedPeak;    // what the MAX row currently displays
    int _queuedPeak;    // highest peak already promised to a queued tally
    float _comboBankShown;
    int _lastShownBank = -1;
    float _bankPulse;
    int _lastMultShown = -1;
    float _multPop;
    Coroutine _multSlam;

    public int ComboBankTotal => _comboBankTotal;

    /// <summary>Keeps the headline short — six raw digits crashed into the metre display.</summary>
    static string FormatBank(int v) =>
        v < 10000 ? v.ToString("0000")
        : v < 1000000 ? (v / 1000f).ToString("0.0") + "K"
        : (v / 1000000f).ToString("0.00") + "M";

    void HandleComboBanking(TrampolineLandingInfo info)
    {
        if (info.Dog == null || info.Dog.AttractMode) return;
        int flips = info.CompletedFullFlips;
        if (flips < 1) return;

        // A botched landing still forfeits the arc's spins — but silently. The
        // "-xN LOST" callout only rubbed it in; the missing tally says it.
        if (!info.WasCleanLanding) return;

        StartCoroutine(BurstDogBubble(info.Dog));

        // Bayonetta verse tally: the landing posts plain additive lines
        // (FLIPS, HÖHE, PERFEKT ×2), which then drain one by one into the
        // total. Jobs queue up, so two dogs landing back to back never mix.
        // The height contribution is the gain over the peak already banked —
        // banking a different number (this arc's height) is exactly what made
        // the score feel arbitrary. _bankedPeak only moves when the chip lands
        // (see TallyOne), so the MAX row stays put until then.
        // Gains are measured against the QUEUED peak so two landings in quick
        // succession cannot each claim the same climb; the displayed
        // _bankedPeak follows later, when each chip actually lands.
        int peakNow = Mathf.RoundToInt(_runPeakHeight);
        int heightGain = Mathf.Max(0, peakNow - _queuedPeak);
        if (heightGain > 0) _queuedPeak = peakNow;

        // The score is settled here, at the landing. The bank on screen only
        // catches up as the chips arrive, and a crash sweeps chips still in
        // flight away — counting from the bank lost the last landings of a run.
        int landingGain = (flips * 10 + heightGain) * (info.WasPerfectLanding ? 2 : 1) * Mathf.Max(1, _maxDogsThisRun);
        _runScore += landingGain;
        StartCoroutine(LandingSlip(info.Dog, landingGain, flips, info.WasPerfectLanding));

        _tallyQueue.Enqueue(new TallyJob
        {
            Dog = info.Dog,
            NewPeak = peakNow,
            Flips = flips,
            FlipsPts = flips * 10,
            HeightPts = heightGain,
            Perfect = info.WasPerfectLanding,
            Dogs = Mathf.Max(1, _maxDogsThisRun),
        });
        if (_tallyRunner == null)
            _tallyRunner = StartCoroutine(TallyRunner());
    }

    const string LandingSlipClass = "landing-slip";

    /// <summary>
    /// A recipe-card slip over the dog: what this landing adds to the score.
    /// Display only — the score itself was settled in HandleComboBanking, and
    /// the bank on the card catches up as the chips arrive.
    /// </summary>
    IEnumerator LandingSlip(PlayerController dog, int gain, int flips, bool perfect)
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null || dog == null || gain <= 0) yield break;

        var slip = new VisualElement { pickingMode = PickingMode.Ignore };
        slip.AddToClassList(LandingSlipClass);
        // Violet with a cream rim and a thin ink edge outside it, like the
        // dog's sticker rim. A label has one outline, so the ink edge is a
        // second copy behind with a wider one.
        string points = "+" + gain.ToString("N0");
        var value = new VisualElement { pickingMode = PickingMode.Ignore };
        var edge = new Label(points) { pickingMode = PickingMode.Ignore };
        edge.AddToClassList("landing-slip-value");
        edge.AddToClassList("landing-slip-value--edge");
        var face = new Label(points) { pickingMode = PickingMode.Ignore };
        face.AddToClassList("landing-slip-value");
        value.Add(edge);
        value.Add(face);
        slip.Add(value);
        if (perfect)
        {
            var sub = new Label(Loc.Get("callout_perfect_x2")) { pickingMode = PickingMode.Ignore };
            sub.AddToClassList("landing-slip-sub");
            slip.Add(sub);
        }
        root.Add(slip);

        Vector2 at = PanelPosOfWorld(dog.transform.position);
        const float hold = 0.75f, fade = 0.25f, rise = 30f;
        float t = 0f;
        while (t < hold + fade)
        {
            t += Time.unscaledDeltaTime;
            float pop = Mathf.Clamp01(t / 0.12f);
            float sc = Mathf.Lerp(1.3f, 1f, pop);
            slip.style.left = at.x;
            slip.style.top = at.y - 110f - rise * Mathf.Clamp01(t / (hold + fade));
            slip.style.scale = new Scale(new Vector3(sc, sc, 1f));
            slip.style.opacity = t < hold ? 1f : 1f - (t - hold) / fade;
            yield return null;
        }
        slip.RemoveFromHierarchy();
    }

    struct TallyJob
    {
        public PlayerController Dog;
        public int NewPeak;
        public int Flips;
        public int FlipsPts;
        public int HeightPts;
        public bool Perfect;
        public int Dogs;
    }

    readonly System.Collections.Generic.Queue<TallyJob> _tallyQueue = new();
    Coroutine _tallyRunner;
    Label _ledgerFlips, _ledgerBest;

    /// <summary>
    /// Height is blue everywhere — the MAX row, the metre display it flies out
    /// of, and every chip carrying height. One colour per currency is what
    /// makes the two streams tellable apart mid-flight.
    /// </summary>
    static readonly Color HeightBlue = new Color(0.55f, 0.85f, 1f);

    /// <summary>
    /// Ledger rows are lines on the recipe card: ink on paper, the look lives
    /// in the combo-ledger-row USS class. The tint parameter is kept for the
    /// call sites; the flying chips still carry the row colours.
    /// </summary>
    Label EnsureLedgerRow(ref Label row, string caption, Color tint, float fontSize = 15f)
    {
        if (row != null && row.panel != null) return row;
        if (_comboPanelRows == null) return null;

        row = new Label(caption);
        row.pickingMode = PickingMode.Ignore;
        row.AddToClassList("combo-ledger-row");
        _comboPanelRows.Add(row);
        return row;
    }

    /// <summary>
    /// A flying number chip — the visible Bayonetta motion. Everything that
    /// changes a counter travels there as a chip first: flips from the burst
    /// bubble, height from the metre display, and each ledger line up into
    /// the total.
    /// </summary>
    IEnumerator FlyChip(string text, Color color, Vector2 from, VisualElement target, float dur, float fontSize)
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null || target == null) yield break;

        var chip = new Label(text);
        chip.pickingMode = PickingMode.Ignore;
        chip.AddToClassList(FlyChipClass);   // so a run that ends mid-flight can sweep it up
        var cs = chip.style;
        cs.position = Position.Absolute;
        cs.unityFontStyleAndWeight = FontStyle.Bold;
        cs.fontSize = fontSize;
        cs.color = color;
        root.Add(chip);

        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            float e = u * u * (3f - 2f * u);
            Vector2 end = target.worldBound.center;
            Vector2 pos = Vector2.Lerp(from, end, e);
            pos.y -= Mathf.Sin(u * Mathf.PI) * 36f;
            cs.left = pos.x;
            cs.top = pos.y;
            float sc = Mathf.Lerp(1.15f, 0.85f, e);
            cs.scale = new Scale(new Vector3(sc, sc, 1f));
            yield return null;
        }
        chip.RemoveFromHierarchy();
    }

    Vector2 PanelPosOfWorld(Vector3 worldPos)
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        var cam = Camera.main;
        if (root == null || cam == null) return Vector2.zero;
        Vector3 sp = cam.WorldToScreenPoint(worldPos);
        return RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
    }

    Vector2 DogBubblePanelPos(PlayerController dog)
    {
        if (dog == playerController && _worldFlipComboTransform != null)
            return PanelPosOfWorld(_worldFlipComboTransform.position);
        foreach (var b in _partnerBubbles)
            if (b.Dog == dog && b.Root != null)
                return PanelPosOfWorld(b.Root.position);
        return PanelPosOfWorld(dog != null ? dog.transform.position : Vector3.zero);
    }

    IEnumerator TallyRunner()
    {
        while (_tallyQueue.Count > 0)
        {
            var job = _tallyQueue.Dequeue();
            yield return TallyOne(job);
        }
        _tallyRunner = null;
    }

    IEnumerator TallyOne(TallyJob job)
    {
        var fRow = EnsureLedgerRow(ref _ledgerFlips, "FLIPS", new Color(1f, 0.85f, 0.4f));
        var bRow = EnsureLedgerRow(ref _ledgerBest, "MAX", HeightBlue);
        if (fRow == null)
        {
            _comboBankTotal += (job.FlipsPts + job.HeightPts) * (job.Perfect ? 2 : 1) * job.Dogs;
            yield break;
        }

        // The landing's flips fly out of the burst bubble INTO the FLIPS row,
        // and a new best height flies over from the metre display on the left
        // into the MAX row. The travel teaches what each row means, which is
        // why the captions can stay this short.
        Coroutine heightTrip = null;
        if (job.HeightPts > 0 && bRow != null && _altitudeLabel != null && _altitudeLabel.panel != null)
        {
            heightTrip = StartCoroutine(FlyChip(
                // Leaves the white metre display, so it travels white — it
                // only takes on the MAX row's blue once it has arrived.
                _runPeakHeight.ToString("F0") + "m", new Color(0.82f, 0.92f, 1f),
                _altitudeLabel.worldBound.center, bRow, 0.45f, 24f));
        }

        yield return FlyChip("+" + job.Flips, new Color(1f, 0.85f, 0.4f),
            DogBubblePanelPos(job.Dog), fRow, 0.4f, 24f);
        if (heightTrip != null) yield return heightTrip;

        // Hand-over: the row adopts the new peak exactly when the chip lands.
        if (job.HeightPts > 0) _bankedPeak = job.NewPeak;

        float t = 0f;
        const float popDur = 0.15f;
        while (t < popDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / popDur);
            float sc = Mathf.Lerp(1.3f, 1f, u);
            fRow.style.scale = new Scale(new Vector3(sc, sc, 1f));
            if (job.HeightPts > 0 && bRow != null) bRow.style.scale = new Scale(new Vector3(sc, sc, 1f));
            yield return null;
        }

        // Perfect landing: a pink ×2 GATE appears beside the pills. Every chip
        // passes through it on the way up and visibly doubles there — the
        // bonus is a checkpoint in the motion, not a caption in the stack.
        if (job.Perfect)
            ShowPerfectGate(fRow, bRow != null ? bRow : fRow);

        yield return WaitUnscaled(0.25f);

        if (job.Perfect)
            yield return DrainBothThroughGate(fRow, bRow != null ? bRow : fRow, job);
        else
        {
            yield return DrainRow(fRow, job.FlipsPts, false, job.Dogs, new Color(1f, 0.82f, 0.3f));
            if (job.HeightPts > 0 && bRow != null)
                yield return DrainRow(bRow, job.HeightPts, false, job.Dogs, HeightBlue);
        }

        if (job.Perfect)
            yield return HidePerfectGate();
    }

    Label _perfectGate;
    Vector2 _gateCenter;
    static readonly Vector2 PerfectGateSize = new Vector2(40f, 28f);

    void ShowPerfectGate(VisualElement rowA, VisualElement rowB)
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;

        if (_perfectGate == null || _perfectGate.panel == null)
        {
            _perfectGate = new Label("\u00d72");
            _perfectGate.pickingMode = PickingMode.Ignore;
            var gs = _perfectGate.style;
            gs.position = Position.Absolute;
            gs.unityFontStyleAndWeight = FontStyle.Bold;
            gs.width = PerfectGateSize.x;
            gs.height = PerfectGateSize.y;
            gs.fontSize = 19f;
            gs.color = StickerInk;
            _perfectGate.AddToClassList("perfect-gate");
            root.Add(_perfectGate);
        }

        // Inside the score card, in the free space right of FLIPS and MAX,
        // on the midline between the two rows.
        var a = rowA.worldBound;
        var b = rowB.worldBound;
        float right = _comboPanel != null ? _comboPanel.worldBound.xMax - 22f : Mathf.Max(a.xMax, b.xMax);
        float midY = (a.center.y + b.center.y) * 0.5f;
        _perfectGate.style.left = right - PerfectGateSize.x;
        _perfectGate.style.top = midY - PerfectGateSize.y * 0.5f;

        // Chips aim at this remembered point: worldBound is still stale in the
        // frame the gate gets positioned, which sent them to the wrong spot.
        _gateCenter = new Vector2(right - PerfectGateSize.x * 0.5f, midY);
        _perfectGate.style.display = DisplayStyle.Flex;
        _perfectGate.style.opacity = 1f;
        _perfectGate.style.scale = new Scale(new Vector3(1.4f, 1.4f, 1f));
        StartCoroutine(GatePopIn());
    }

    IEnumerator GatePopIn()
    {
        float t = 0f;
        while (t < 0.15f && _perfectGate != null)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / 0.15f);
            float sc = Mathf.Lerp(1.4f, 1f, u);
            _perfectGate.style.scale = new Scale(new Vector3(sc, sc, 1f));
            yield return null;
        }
    }

    IEnumerator HidePerfectGate()
    {
        if (_perfectGate == null) yield break;
        float t = 0f;
        while (t < 0.18f)
        {
            t += Time.unscaledDeltaTime;
            _perfectGate.style.opacity = 1f - Mathf.Clamp01(t / 0.18f);
            yield return null;
        }
        _perfectGate.style.display = DisplayStyle.None;
        _perfectGate.style.opacity = 1f;
    }

    /// <summary>
    /// Perfect landing: BOTH chips fly into the gate, merge into one sum
    /// there, double with a pop, and travel on as a single doubled chip.
    /// </summary>
    IEnumerator DrainBothThroughGate(Label flipsRow, Label heightRow, TallyJob job)
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        int sum = job.FlipsPts + job.HeightPts;
        int gain = sum * 2 * job.Dogs;
        if (root == null || _comboPanelTotal == null || _perfectGate == null || _perfectGate.panel == null)
        {
            _comboBankTotal += gain;
            _bankPulse = Mathf.Max(_bankPulse, 1f);
            yield break;
        }

        Vector2 gate = _gateCenter;

        // Both chips are individually readable: distinct row colours, and they
        // park on OPPOSITE sides of the gate instead of landing on the same
        // pixel — stacked on one point they merged instantly and looked like a
        // single pre-summed chip.
        var a = MakeChip(root, "+" + job.FlipsPts, new Color(1f, 0.82f, 0.3f));
        Vector2 slotA = gate + new Vector2(-30f, -9f);

        bool hasHeight = job.HeightPts > 0;
        Label b = null;
        Vector2 slotB = gate + new Vector2(-30f, 9f);
        if (hasHeight)
            b = MakeChip(root, "+" + job.HeightPts, HeightBlue);

        var moveA = StartCoroutine(MoveChip(a, flipsRow.worldBound.center, slotA, 0.3f));
        if (hasHeight)
            yield return MoveChip(b, heightRow.worldBound.center, slotB, 0.3f);
        yield return moveA;

        // Beat with BOTH visible, flanking the gate.
        yield return WaitUnscaled(0.22f);

        // They slide into the gate and become one sum.
        var closeA = StartCoroutine(MoveChip(a, slotA, gate, 0.16f));
        if (hasHeight)
            yield return MoveChip(b, slotB, gate, 0.16f);
        yield return closeA;

        if (hasHeight) b.RemoveFromHierarchy();
        a.text = "+" + sum;
        a.style.color = new Color(1f, 0.95f, 0.75f);
        yield return WaitUnscaled(0.12f);

        // …and the gate doubles it.
        a.text = "+" + (sum * 2) + (job.Dogs > 1 ? "  \u00d7" + job.Dogs : "");
        a.style.color = new Color(1f, 0.55f, 0.85f);
        a.style.fontSize = 22f;
        if (job.Dogs > 1) _multPop = 1f;
        StartCoroutine(GatePopIn());
        yield return WaitUnscaled(0.14f);

        yield return MoveChip(a, gate, _comboPanelTotal.worldBound.center, 0.3f);
        a.RemoveFromHierarchy();

        _comboBankTotal += gain;
        _bankPulse = Mathf.Max(_bankPulse, 1.5f);
    }

    Label MakeChip(VisualElement root, string text, Color color)
    {
        var chip = new Label(text);
        chip.pickingMode = PickingMode.Ignore;
        chip.AddToClassList(FlyChipClass);   // so a run that ends mid-flight can sweep it up
        var cs = chip.style;
        cs.position = Position.Absolute;
        cs.unityFontStyleAndWeight = FontStyle.Bold;
        cs.fontSize = 18f;   // these chips meet on the ×2 stamp inside the score card
        cs.color = color;
        root.Add(chip);
        return chip;
    }

    /// <summary>
    /// The landing's worth detaches at its pill and flies into the total.
    /// </summary>
    IEnumerator DrainRow(Label row, int pts, bool perfect, int dogs, Color tint)
    {
        int gain = pts * (perfect ? 2 : 1) * dogs;
        Vector2 from = row.worldBound.center;
        if (dogs > 1) _multPop = 1f;

        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null || _comboPanelTotal == null)
        {
            _comboBankTotal += gain;
            yield break;
        }

        var chip = new Label("+" + pts);
        chip.pickingMode = PickingMode.Ignore;
        chip.AddToClassList(FlyChipClass);   // so a run that ends mid-flight can sweep it up
        var cs = chip.style;
        cs.position = Position.Absolute;
        cs.unityFontStyleAndWeight = FontStyle.Bold;
        cs.fontSize = 26f;
        cs.color = tint;
        root.Add(chip);

        if (perfect && _perfectGate != null && _perfectGate.panel != null)
        {
            // Leg 1: into the gate.
            yield return MoveChip(chip, from, _gateCenter, 0.22f);

            // The doubling moment: value flips, chip turns pink, gate kicks.
            chip.text = "+" + (pts * 2) + (dogs > 1 ? "  \u00d7" + dogs : "");
            cs.color = new Color(1f, 0.55f, 0.85f);
            StartCoroutine(GatePopIn());

            // Leg 2: up into the total.
            yield return MoveChip(chip, _gateCenter, _comboPanelTotal.worldBound.center, 0.28f);
        }
        else
        {
            if (dogs > 1) chip.text = "+" + pts + "  \u00d7" + dogs;
            yield return MoveChip(chip, from, _comboPanelTotal.worldBound.center, 0.3f);
        }
        chip.RemoveFromHierarchy();

        _comboBankTotal += gain;
        _bankPulse = Mathf.Max(_bankPulse, 1f);
    }

    IEnumerator MoveChip(Label chip, Vector2 from, Vector2 to, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            float e = u * u * (3f - 2f * u);
            Vector2 pos = Vector2.Lerp(from, to, e);
            pos.y -= Mathf.Sin(u * Mathf.PI) * 22f;
            chip.style.left = pos.x;
            chip.style.top = pos.y;
            yield return null;
        }
    }

    static IEnumerator WaitUnscaled(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    /// <summary>
    /// The dog's own combo bubble POPS on landing — it is the vessel whose
    /// contents fly into the bank, so it visibly bursts open.
    /// </summary>
    IEnumerator BurstDogBubble(PlayerController dog)
    {
        const float dur = 0.22f;

        // Pin the counter where it landed for the whole burst. The bounce that
        // triggers this also restarts the arc, which used to drag the bubble
        // back under the dog mid-pop.
        VisualElement stack = null;
        if (dog == playerController)
        {
            stack = _liveStack;
            _liveCounterBurstHoldUntil = Time.unscaledTime + dur;
        }
        else
        {
            foreach (var b in _partnerBubbles)
                if (b.Dog == dog) { stack = b.Stack; b.BurstHoldUntil = Time.unscaledTime + dur; break; }
        }
        if (stack == null) yield break;

        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            float sc = Mathf.Lerp(1f, 1.6f, u);
            stack.style.scale = new Scale(new Vector3(sc, sc, 1f));
            stack.style.opacity = 1f - u;
            yield return null;
        }
        stack.style.scale = new Scale(Vector3.one);
        stack.style.opacity = 1f;
    }

    /// <summary>
    /// A new dog joining SLAMS the multiplier in — the ×N must feel like the
    /// jackpot event it is, not a silent relabel.
    /// </summary>
    IEnumerator MultSlamRoutine()
    {
        if (_comboPanelMult == null) yield break;

        const float dur = 0.45f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            // overshoot: 2.8 → 0.92 → 1
            float s = u < 0.7f
                ? Mathf.Lerp(2.8f, 0.92f, u / 0.7f)
                : Mathf.Lerp(0.92f, 1f, (u - 0.7f) / 0.3f);
            float rot = (1f - u) * 14f * Mathf.Sin(u * 26f);
            _comboPanelMult.style.scale = new Scale(new Vector3(s, s, 1f));
            _comboPanelMult.style.rotate = new Rotate(rot);
            yield return null;
        }
        _comboPanelMult.style.rotate = new Rotate(0f);
        _multSlam = null;
    }

    /// <summary>
    /// Constant screen size, independent of lens state and dog count. The old
    /// formula folded in a lens-docking panel ratio that halved the bubble
    /// whenever the lens was visible — with several dogs that toggles all the
    /// time and read as the bubble randomly shrinking.
    /// </summary>
    float ComputeFlipComboScreenSizeScale()
    {
        float zoomRatio = GetLensZoomRatio();
        if (zoomRatio <= 0f) return 0f;

        return zoomRatio * comboScreenScale * ComboZoomSizeBoost(zoomRatio);
    }

    float ComboZoomSizeBoost(float zoomRatio) =>
        Mathf.Min(comboZoomScaleBoostMax,
            1f + comboZoomScaleBoost * Mathf.Max(0f, zoomRatio - 1f));

    // ───────── punch animation: overshoot + rotation jitter ─────────

    IEnumerator PunchLabelRoutine(Label label, int flipCount)
    {
        if (label == null) yield break;

        float d = Mathf.Max(0.10f, liveCountPulseDuration);
        // Bigger combos punch harder.
        float bonus = Mathf.Min(0.40f, Mathf.Max(0, flipCount - 1) * 0.04f);
        float peak = liveCountPulseScale + bonus;
        float undershoot = 0.92f - bonus * 0.15f;

        float sign = Random.value < 0.5f ? -1f : 1f;
        float angleAmp = Mathf.Min(14f, 4f + flipCount * 0.7f) * sign;

        float t = 0f;
        while (t < d)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / d);

            float s;
            if (u < 0.35f)            s = Mathf.Lerp(1f, peak, u / 0.35f);
            else if (u < 0.70f)       s = Mathf.Lerp(peak, undershoot, (u - 0.35f) / 0.35f);
            else                      s = Mathf.Lerp(undershoot, 1f, (u - 0.70f) / 0.30f);

            float angle = angleAmp * (1f - u) * Mathf.Sin(u * Mathf.PI * 2f);

            label.style.scale = new Scale(Vector3.one * s);
            label.style.rotate = new Rotate(angle);
            yield return null;
        }
        label.style.scale = new Scale(Vector3.one);
        label.style.rotate = new Rotate(0f);
    }

    // ───────── milestone banner (5 / 10 / 20 / 50 / 100) ─────────

    void TriggerMilestone(string word, string cls)
    {
        if (_milestoneRoutine != null) StopCoroutine(_milestoneRoutine);
        _milestoneRoutine = StartCoroutine(ShowMilestoneRoutine(word, cls));
    }

    void HideMilestone()
    {
        if (_milestoneRoutine != null) StopCoroutine(_milestoneRoutine);
        _milestoneRoutine = null;
        if (_liveMilestoneLabel != null)
        {
            _liveMilestoneLabel.AddToClassList("hidden");
            _liveMilestoneLabel.style.opacity = 0f;
            _liveMilestoneLabel.style.scale = new Scale(Vector3.one);
            _liveMilestoneLabel.style.rotate = new Rotate(0f);
        }
    }

    IEnumerator ShowMilestoneRoutine(string word, string cls)
    {
        if (_liveMilestoneLabel == null) yield break;
        _liveMilestoneLabel.text = word;
        foreach (string c in MilestoneClasses) _liveMilestoneLabel.RemoveFromClassList(c);
        _liveMilestoneLabel.AddToClassList(cls);
        _liveMilestoneLabel.RemoveFromClassList("hidden");

        // Punch in.
        float intro = 0.20f;
        float t = 0f;
        float sign = Random.value < 0.5f ? -1f : 1f;
        float spinAmp = 9f * sign;
        while (t < intro)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / intro);
            float eased = 1f - Mathf.Pow(1f - u, 3f);
            float s = Mathf.Lerp(0.35f, 1.20f, eased);
            float angle = spinAmp * (1f - eased);
            _liveMilestoneLabel.style.scale = new Scale(Vector3.one * s);
            _liveMilestoneLabel.style.rotate = new Rotate(angle);
            _liveMilestoneLabel.style.opacity = eased;
            yield return null;
        }

        // Settle bounce.
        float settle = 0.16f;
        t = 0f;
        while (t < settle)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / settle);
            float s = Mathf.Lerp(1.20f, 1.0f, u);
            _liveMilestoneLabel.style.scale = new Scale(Vector3.one * s);
            _liveMilestoneLabel.style.rotate = new Rotate(0f);
            yield return null;
        }

        // Hold while airborne.
        float hold = 0.85f;
        yield return new WaitForSecondsRealtime(hold);

        // Fade out.
        float fade = 0.35f;
        t = 0f;
        while (t < fade)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fade);
            _liveMilestoneLabel.style.opacity = 1f - u;
            yield return null;
        }
        _liveMilestoneLabel.AddToClassList("hidden");
        _liveMilestoneLabel.style.opacity = 0f;
        _milestoneRoutine = null;
    }

    // ───────── landing combo popup ─────────

    void OnTrampolineLanding(TrampolineLandingInfo info)
    {
        if (!_gameStarted) return;

        // Remember the crashing dog's angle: with partners, the game-over card
        // used to show the PRIMARY's (often clean) angle while a partner died.
        if (!info.WasCleanLanding)
            _lastFailAngle = info.LandingAngleDegreesFromUpright;
        else
        {
            _runCleanLandings++;
            _runLandedFlips += info.CompletedFullFlips;
        }

        HandleComboBanking(info);

        // Finite-mode perfect-streak: a clean-but-not-perfect landing breaks the chain.
        if (useFiniteEndMode && info.WasCleanLanding && !info.WasPerfectLanding)
            _runPerfectStreak = 0;

        VisualElement root = ComboRootOrRoot();
        if (root == null) return;
        if (!info.WasCleanLanding) return;

        int flips = info.CompletedFullFlips;
        if (flips < 1) return;

        string tier = TierForFlips(flips);

        // Group so the milestone word sits centered above the count.
        var group = new VisualElement();
        group.pickingMode = PickingMode.Ignore;
        group.style.flexDirection = FlexDirection.Column;
        group.style.alignItems = Align.Center;
        group.style.opacity = 0f;
        group.style.marginLeft = new Length(Random.Range(-jitterPixels, jitterPixels), LengthUnit.Pixel);


        if (flips >= 5 && TryGetCrossedMilestone(0, flips, out string word, out _))
        {
            var subLabel = new Label(word);
            subLabel.AddToClassList("combo-popup-sub");
            subLabel.AddToClassList(tier);
            group.Add(subLabel);
        }

        // The popup is words-only now (PERFECT! / milestone words). All numbers,
        // the pack addition and its burst live in the combo bubble itself — the
        // bubble is the stage, the screen stays clean.
        int packTotal = flips;
        if (GameplayEventBus.PartnersActive && _juggle != null)
        {
            foreach (var partner in _juggle.Partners)
            {
                if (partner == null || partner.HasFallen) continue;
                int pf = partner.IsOnTrampoline
                    ? partner.LastLandingFlips
                    : partner.CurrentAirborneFlips;
                if (pf > 0) packTotal += pf;
            }
            if (packTotal > flips)
                StartCoroutine(BubbleTallyRoutine(flips, packTotal));
        }

        // nothing worth popping? bail — no group spam on plain landings
        if (group.childCount == 0)
        {
            group.RemoveFromHierarchy();
            return;
        }

        float introScaleCap = Mathf.Min(2.4f, 1f + flips * 0.18f);
        group.style.scale = new Scale(Vector3.one * introScaleCap);

        root.Add(group);
        StartCoroutine(AnimatePopup(group, introScaleCap));
    }

    /// <summary>
    /// Pack landing payoff INSIDE the combo bubble: the bubble stays up briefly,
    /// its number ticks from the primary's count to the pack total, punches,
    /// and a radial burst fires around the bubble. No screen-level text spam.
    /// </summary>
    IEnumerator BubbleTallyRoutine(int from, int to)
    {
        if (_liveLabel == null || _liveStack == null || _liveWrap == null) yield break;

        _bubbleTallyActive = true;
        _liveWrap.RemoveFromClassList("hidden");

        const float tally = 0.4f;
        float t = 0f;
        while (t < tally)
        {
            t += Time.unscaledDeltaTime;
            int val = Mathf.RoundToInt(Mathf.Lerp(from, to, Mathf.Clamp01(t / tally)));
            _liveLabel.text = $"x{val}";
            yield return null;
        }
        _liveLabel.text = $"x{to}";

        var burst = new System.Collections.Generic.List<VisualElement>();
        for (int i = 0; i < 12; i++)
        {
            var b = new VisualElement();
            b.pickingMode = PickingMode.Ignore;
            b.style.position = Position.Absolute;
            b.style.left = Length.Percent(50);
            b.style.top = Length.Percent(50);
            b.style.width = 12; b.style.height = 12;
            b.style.backgroundColor = i % 2 == 0
                ? new Color(1f, 0.82f, 0.3f) : new Color(1f, 0.5f, 0.15f);
            _liveStack.Add(b);
            burst.Add(b);
        }

        const float boom = 0.55f;
        t = 0f;
        while (t < boom)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / boom);
            float eased = 1f - Mathf.Pow(1f - u, 2f);
            float punch = 1f + 0.4f * (1f - u);
            _liveLabel.style.scale = new Scale(new Vector3(punch, punch, 1f));
            for (int i = 0; i < burst.Count; i++)
            {
                float a = i * Mathf.PI * 2f / burst.Count;
                float r = 150f * eased;
                burst[i].style.translate = new Translate(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                burst[i].style.opacity = 1f - u;
                burst[i].style.rotate = new Rotate(new Angle(u * 260f, AngleUnit.Degree));
            }
            yield return null;
        }
        _liveLabel.style.scale = StyleKeyword.Null;
        foreach (var b in burst) b.RemoveFromHierarchy();

        _bubbleTallyActive = false;
    }

    IEnumerator AnimatePopup(VisualElement el, float introPeakScale)
    {
        float rt = Mathf.Max(0.01f, introSeconds);
        float t = 0f;

        // Bouncy entry: overshoot then settle.
        while (t < rt)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / rt);
            float eased = Mathf.Sin(u * Mathf.PI * 0.5f);
            el.style.opacity = eased;
            float s = Mathf.Lerp(introPeakScale, 0.94f, eased);
            el.style.scale = new Scale(Vector3.one * s);
            yield return null;
        }

        // Tiny over-settle back to 1.
        float settle = 0.10f;
        t = 0f;
        while (t < settle)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / settle);
            float s = Mathf.Lerp(0.94f, 1f, u);
            el.style.scale = new Scale(Vector3.one * s);
            yield return null;
        }
        el.style.opacity = 1f;
        el.style.scale = new Scale(Vector3.one);

        if (holdSeconds > 0f)
            yield return new WaitForSecondsRealtime(holdSeconds);

        float fo = Mathf.Max(0.01f, fadeOutSeconds);
        t = 0f;
        while (t < fo)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fo);
            el.style.opacity = 1f - u;
            yield return null;
        }
        el.RemoveFromHierarchy();
    }

    // ───────── finite-mode win flow ─────────

    void OnPerfectLandingForRun()
    {
        if (!_gameStarted || _gameWon) return;

        _runPerfectFlips++;
        _runPerfectStreak++;
        GameplayEventBus.RunPerfectFlips = _runPerfectFlips;

        if (useFiniteEndMode && !_perfectStreakMedalAwarded && _runPerfectStreak >= 10)
        {
            _perfectStreakMedalAwarded = true;
            NewgroundsApi.UnlockPerfectStreakX10();
        }
    }

    void TriggerGameWon()
    {
        if (_gameWon) return;
        _gameWon = true;

        float runTime = Mathf.Max(0f, Time.unscaledTime - _runStartTime);
        int rank = SaveTimeToLeaderboard(runTime, _totalFlips, _runPerfectFlips);

        _winRunTime = runTime;
        _winFlips = _totalFlips;
        _winPerfect = _runPerfectFlips;
        _winRank = rank;

        GameplayEventBus.RunFinishTime = runTime;
        GameplayEventBus.RunFlips = _totalFlips;
        GameplayEventBus.RunPerfectFlips = _runPerfectFlips;
        GameplayEventBus.RaiseGameWon();

        SubmitWinToNewgrounds(runTime);

        // Cut HUD-driven input; only the win-flow screens accept input from here.
        InputBlocked = true;
        if (playerController != null)
        {
            playerController.SetFlipInputManaged(true);
        }

        if (_worldFlipComboTransform != null)
            _worldFlipComboTransform.gameObject.SetActive(false);

        ResolveEndSequenceRefs();

        if (_gameOverDelayRoutine != null) StopCoroutine(_gameOverDelayRoutine);
        if (_gameOverRevealRoutine != null) StopCoroutine(_gameOverRevealRoutine);
        HideElement(_gameOverOverlay);
        _gameOverOpen = false;

        if (_endFlowRoutine != null) StopCoroutine(_endFlowRoutine);
        _endFlowRoutine = StartCoroutine(EndFlowRoutine());
    }

    void SubmitWinToNewgrounds(float runTime)
    {
        NewgroundsApi.SubmitTime(runTime);
        NewgroundsApi.UnlockReachTop();
        if (runTime < 60f)
            NewgroundsApi.UnlockSpeedrunUnder60();
        // All-perfect: every clean landing this run was perfect (no streak break happened).
        if (_runPerfectFlips > 0 && _runPerfectStreak == _runPerfectFlips)
            NewgroundsApi.UnlockAllPerfect();
    }

    void ResolveEndSequenceRefs()
    {
        if (endSequencePlayerRoot == null && playerController != null)
            endSequencePlayerRoot = playerController.PlayerRoot;

        if (ufoBeamTarget == null)
        {
            var ufo = GameObject.Find("Ufo");
            if (ufo != null)
            {
                var beam = ufo.transform.Find("Square");
                ufoBeamTarget = beam != null ? beam : ufo.transform;
            }
        }
    }

    Vector3 GetUfoBoardTarget(Vector3 fromPosition)
    {
        float targetY = fromPosition.y + Mathf.Max(5f, endUfoBoardRiseMeters);
        if (ufoBeamTarget != null)
            targetY = Mathf.Max(targetY, ufoBeamTarget.position.y + ufoBeamWorldOffset.y);
        return new Vector3(fromPosition.x, targetY, fromPosition.z);
    }

    IEnumerator PlayUfoBoardingAnimation()
    {
        if (endSequencePlayerRoot == null)
            yield break;

        Vector3 startPos = endSequencePlayerRoot.position;
        Vector3 startScale = endSequencePlayerRoot.localScale;
        Quaternion startRot = endSequencePlayerRoot.rotation;
        float startY = startPos.y;
        float targetY = GetUfoBoardTarget(startPos).y;
        float dur = Mathf.Max(0.5f, endUfoBoardSeconds);

        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            // Ease-in: slow start, accelerates upward into the beam like a suction pull.
            float eased = u * u * u;
            var pos = endSequencePlayerRoot.position;
            pos.y = Mathf.Lerp(startY, targetY, eased);
            endSequencePlayerRoot.position = pos;
            float scale = Mathf.Lerp(1f, endUfoBoardScaleEnd, eased);
            endSequencePlayerRoot.localScale = startScale * scale;
            endSequencePlayerRoot.rotation = Quaternion.Slerp(startRot, Quaternion.identity, eased);
            yield return null;
        }
    }

    /// <summary>
    /// Optional gate a scene can set before the finite ending's UFO boarding
    /// starts (the story mode runs its trace challenge here). While it returns
    /// false the end flow waits; the phase stays None, so the boarding skip does
    /// not fire. Null = no gate.
    /// </summary>
    public static System.Func<bool> EndFlowGate;

    IEnumerator EndFlowRoutine()
    {
        HideElement(_gameHud);
        HideElement(_gameOverOverlay);
        HideElement(_optionsOverlay);
        HideElement(_leaderboardOverlay);
        HideElement(_playerOverlay);
        HideElement(_cheeringCrowd);
        HideElement(_gameEndOverlay);
        HideElement(_gameEndCredits);

        while (EndFlowGate != null && !EndFlowGate())
            yield return null;

        // Phase 1: pandog gets sucked into the UFO (world stays visible).
        _endPhase = EndFlowPhase.UfoBoarding;
        if (endUfoBoardDelaySeconds > 0f)
            yield return new WaitForSecondsRealtime(endUfoBoardDelaySeconds);
        yield return PlayUfoBoardingAnimation();

        // Phase 2: credits screen. Freeze the world now that boarding is done.
        _endPhase = EndFlowPhase.Credits;
        Time.timeScale = 0f;
        GameplayEventBus.RaiseEndCreditsStarted();
        ShowElement(_gameEndOverlay);
        if (_gameEndOverlay != null)
        {
            _gameEndOverlay.pickingMode = PickingMode.Position;
            _gameEndOverlay.style.opacity = 0f;
        }
        ShowElement(_gameEndCredits);
        if (_gameEndCredits != null)
            _gameEndCredits.style.opacity = 0f;

        float fadeIn = Mathf.Max(0.01f, endOverlayFadeSeconds);
        float t = 0f;
        while (t < fadeIn)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fadeIn);
            if (_gameEndOverlay != null) _gameEndOverlay.style.opacity = u;
            if (_gameEndCredits != null) _gameEndCredits.style.opacity = u;
            yield return null;
        }
        if (_gameEndOverlay != null) _gameEndOverlay.style.opacity = 1f;
        if (_gameEndCredits != null) _gameEndCredits.style.opacity = 1f;

        float holdDur = Mathf.Max(1f, endCreditsHoldSeconds);
        t = 0f;
        while (t < holdDur)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        HideElement(_gameEndCredits);
        HideElement(_gameEndOverlay);

        StartFiniteWinReveal();
        _endFlowRoutine = null;
    }

    void SkipUfoBoardingToCredits()
    {
        if (_endFlowRoutine != null) StopCoroutine(_endFlowRoutine);
        _endFlowRoutine = null;
        _endFlowRoutine = StartCoroutine(CreditsFromUfoSkipRoutine());
    }

    IEnumerator CreditsFromUfoSkipRoutine()
    {
        _endPhase = EndFlowPhase.Credits;
        Time.timeScale = 0f;
        GameplayEventBus.RaiseEndCreditsStarted();
        ShowElement(_gameEndOverlay);
        ShowElement(_gameEndCredits);
        if (_gameEndOverlay != null) _gameEndOverlay.style.opacity = 1f;
        if (_gameEndCredits != null) _gameEndCredits.style.opacity = 1f;

        float holdDur = Mathf.Max(1f, endCreditsHoldSeconds);
        float t = 0f;
        while (t < holdDur)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        HideElement(_gameEndCredits);
        HideElement(_gameEndOverlay);
        StartFiniteWinReveal();
        _endFlowRoutine = null;
    }

    void SkipCreditsToReveal()
    {
        if (_endFlowRoutine != null) StopCoroutine(_endFlowRoutine);
        _endFlowRoutine = null;
        HideElement(_gameEndCredits);
        HideElement(_gameEndOverlay);
        StartFiniteWinReveal();
    }

    void StartFiniteWinReveal()
    {
        _endPhase = EndFlowPhase.Actions;
        _isFiniteWinReveal = true;

        HideElement(_cheeringCrowd);
        HideElement(_gameOverAngleRow);
        HideElement(_gameOverTimeRow);

        if (_gameOverScoreSub != null) _gameOverScoreSub.text = "TIME";
        if (_gameOverExtraStats != null) ShowElement(_gameOverExtraStats);
        if (_endStatFlips != null) _endStatFlips.text = _winFlips.ToString();
        if (_endStatPerfect != null) _endStatPerfect.text = _winPerfect.ToString();
        if (_endNewBest != null)
        {
            if (_winRank == 1) ShowElement(_endNewBest);
            else HideElement(_endNewBest);
        }

        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));
        PopulateLeaderboard(_gameOverLeaderboardList, playerName, _winRank, aboveCount: 2, belowCount: 2);

        ResetGameOverPresentation();

        ShowElement(_gameOverOverlay);
        if (_gameOverOverlay != null)
        {
            _gameOverOverlay.pickingMode = PickingMode.Position;
            _gameOverOverlay.BringToFront(); // raise above game-end-overlay's comic layer
        }
        _gameOverOpen = true;
        InputBlocked = true;

        if (_gameOverRevealRoutine != null) StopCoroutine(_gameOverRevealRoutine);
        // dummy runScore=1 so the "no height recorded" fallback branch isn't taken.
        _gameOverRevealRoutine = StartCoroutine(GameOverRevealRoutine(_winRunTime, 1, _winRank));
    }

    static string FormatRunTime(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        int m = (int)(seconds / 60f);
        float rest = seconds - m * 60f;
        return $"{m}:{rest:00.00}";
    }

    /// <summary>
    /// The crash explained: the dog at the angle it hit the pan next to the
    /// dog standing on its butt, so a new player sees what went wrong.
    /// </summary>
    void PopulateAngleRow()
    {
        if (_gameOverAngleRow == null) return;
        if (_isFiniteWinReveal || playerController == null)
        {
            HideElement(_gameOverAngleRow);
            return;
        }

        float angle = float.IsNaN(_lastFailAngle)
            ? playerController.LandingAngleDegreesFromUpright
            : _lastFailAngle;

        if (_gameOverAngleValue != null)
            _gameOverAngleValue.text = Loc.Format("go_you_angle", Mathf.RoundToInt(Mathf.Abs(angle)));
        if (_gameOverAngleSafe != null)
            _gameOverAngleSafe.text = Loc.Get("go_butt_first");

        var body = DogBodySprite();
        var skin = DogSkins.Load(DogSkins.Selected);
        foreach (var dog in new[] { _gameOverDogYou, _gameOverDogRight })
            DogSkinView.Show(dog, body, skin);
        // Unity's z angle turns counter-clockwise, UI Toolkit's rotate clockwise.
        if (_gameOverDogYou != null) _gameOverDogYou.style.rotate = new Rotate(-angle);

        ShowElement(_gameOverAngleRow);
    }

    Sprite DogBodySprite()
    {
        if (playerController == null) return null;
        // The body is the largest sprite on the dog; the title show's copies
        // and the rim are children with a prefix and never larger. The skin is
        // drawn on a full canvas and would win, so it is left out.
        SpriteRenderer best = null;
        float bestArea = 0f;
        foreach (var sr in playerController.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr.sprite == null || sr.name.StartsWith("butt-show-") || sr.name == "Skin") continue;
            float a = sr.sprite.rect.width * sr.sprite.rect.height;
            if (a > bestArea) { bestArea = a; best = sr; }
        }
        return best != null ? best.sprite : null;
    }

    const int GameOverTipRuns = 5;

    /// <summary>
    /// For the first few runs, one line under the comparison: why the crash
    /// happened, and the next thing to learn once landings work.
    /// </summary>
    void PopulateGameOverTip()
    {
        if (_gameOverTip == null) return;
        int runs = PlayerPrefs.GetInt("RunsFinished", 0) + 1;
        PlayerPrefs.SetInt("RunsFinished", runs);
        if (useFiniteEndMode || runs > GameOverTipRuns)
        {
            HideElement(_gameOverTip);
            return;
        }
        bool fewSpins = _runCleanLandings == 0 || _runLandedFlips < _runCleanLandings;
        _gameOverTip.text = fewSpins
            ? Loc.Get("go_tip_few_spins")
            : Loc.Get("go_tip_angle");
        ShowElement(_gameOverTip);
    }

    // ───────── time-based leaderboard (finite mode) ─────────

    /// <returns>1-based rank if the time made the top 10, otherwise 0.</returns>
    int SaveTimeToLeaderboard(float runTimeSeconds, int flips, int perfectFlips)
    {
        int cs = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, runTimeSeconds) * 100f), 1, int.MaxValue);
        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));

        int count = PlayerPrefs.GetInt("LBT_Count", 0);
        const int maxEntries = 10;

        int[] times = new int[count];
        string[] names = new string[count];
        int[] flipsArr = new int[count];
        int[] perfectArr = new int[count];
        for (int i = 0; i < count; i++)
        {
            times[i] = PlayerPrefs.GetInt($"LBT_Time_{i}", int.MaxValue);
            names[i] = PlayerPrefs.GetString($"LBT_Name_{i}", "Player");
            flipsArr[i] = PlayerPrefs.GetInt($"LBT_Flips_{i}", 0);
            perfectArr[i] = PlayerPrefs.GetInt($"LBT_Perfect_{i}", 0);
        }

        int insertIdx = count;
        for (int i = 0; i < count; i++)
            if (cs < times[i]) { insertIdx = i; break; }

        if (insertIdx >= maxEntries) return 0;

        int newCount = Mathf.Min(count + 1, maxEntries);
        PlayerPrefs.SetInt("LBT_Count", newCount);

        for (int i = newCount - 1; i > insertIdx; i--)
        {
            int prevT = (i - 1 < count) ? times[i - 1] : int.MaxValue;
            string prevN = (i - 1 < count) ? names[i - 1] : "Player";
            int prevF = (i - 1 < count) ? flipsArr[i - 1] : 0;
            int prevP = (i - 1 < count) ? perfectArr[i - 1] : 0;
            PlayerPrefs.SetInt($"LBT_Time_{i}", prevT);
            PlayerPrefs.SetString($"LBT_Name_{i}", prevN);
            PlayerPrefs.SetInt($"LBT_Flips_{i}", prevF);
            PlayerPrefs.SetInt($"LBT_Perfect_{i}", prevP);
        }

        PlayerPrefs.SetInt($"LBT_Time_{insertIdx}", cs);
        PlayerPrefs.SetString($"LBT_Name_{insertIdx}", playerName);
        PlayerPrefs.SetInt($"LBT_Flips_{insertIdx}", flips);
        PlayerPrefs.SetInt($"LBT_Perfect_{insertIdx}", perfectFlips);
        PlayerPrefs.Save();

        return insertIdx + 1;
    }

    static string FormatTimeScore(int centiseconds)
    {
        float s = centiseconds / 100f;
        int m = (int)(s / 60f);
        float rest = s - m * 60f;
        return $"{m}:{rest:00.00}";
    }

    void PopulateTimeLeaderboard(VisualElement list, string highlightPlayerName, int centerRank, int aboveCount, int belowCount)
    {
        list.Clear();

        int count = PlayerPrefs.GetInt("LBT_Count", 0);
        if (count == 0)
        {
            var empty = new Label("No times yet — reach 1000m!");
            empty.style.color = new Color(0.7f, 0.7f, 0.8f);
            empty.style.fontSize = 16;
            empty.style.unityTextAlign = TextAnchor.MiddleCenter;
            empty.style.marginTop = 16;
            list.Add(empty);
            return;
        }

        int maxShown = Mathf.Min(count, 10);
        int startIndex = 0;
        int endIndex = maxShown - 1;

        if (aboveCount > 0 || belowCount > 0)
        {
            if (centerRank > 0)
            {
                int playerIndex = centerRank - 1;
                startIndex = Mathf.Max(0, playerIndex - aboveCount);
                endIndex = Mathf.Min(maxShown - 1, playerIndex + belowCount);
            }
            else
            {
                endIndex = Mathf.Min(maxShown, 5) - 1;
            }
        }

        for (int i = startIndex; i <= endIndex; i++)
        {
            int cs = PlayerPrefs.GetInt($"LBT_Time_{i}", int.MaxValue);
            string entryName = PlayerPrefs.GetString($"LBT_Name_{i}", "Player");

            var row = new VisualElement();
            row.AddToClassList("leaderboard-row");
            if (i < 3) row.AddToClassList("leaderboard-row-top");

            bool isCurrentRun = centerRank > 0 && i + 1 == centerRank;
            bool isNameMatch = !string.IsNullOrEmpty(highlightPlayerName) &&
                string.Equals(entryName, highlightPlayerName, System.StringComparison.OrdinalIgnoreCase);
            if (isCurrentRun || (centerRank == 0 && isNameMatch))
                row.AddToClassList("leaderboard-row-you");

            var rankLabel = new Label($"#{i + 1}");
            rankLabel.AddToClassList("leaderboard-rank");

            var nameLabel = new Label(entryName);
            nameLabel.AddToClassList("leaderboard-name");

            var sc = new Label(FormatTimeScore(cs));
            sc.AddToClassList("leaderboard-score");

            row.Add(rankLabel);
            row.Add(nameLabel);
            row.Add(sc);
            list.Add(row);
        }
    }

    // ───────── helpers ─────────

    static void ShowElement(VisualElement el)
    {
        if (el != null) el.RemoveFromClassList("hidden");
    }

    static void HideElement(VisualElement el)
    {
        if (el != null) el.AddToClassList("hidden");
    }
}
