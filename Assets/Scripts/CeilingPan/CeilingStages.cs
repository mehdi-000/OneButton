using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;

/// <summary>
/// The ceiling-pan variant (scene GameCeiling): above the kitchen pan hangs a
/// second pan, upside down. Reaching it (the first at any angle, the later ones
/// butt-first, head-first being game over), knocks him back down to the
/// kitchen pan. Every hit counts like a landing and cracks the ceiling; the last
/// breaks through and he flies on up to the next ceiling pan. Past the last
/// stage the game runs as it always did. The climb is slower than in the main
/// game, so the dog never races from one pan to the next out of sight.
/// </summary>
public class CeilingStages : MonoBehaviour
{
    [Serializable]
    public class Stage
    {
        public string name = "Kitchen ceiling";
        [Tooltip("Height of the hanging pan's surface above the kitchen pan, in metres.")]
        public float height = 60f;
    }

    public static CeilingStages Instance { get; private set; }
    /// <summary>Test hook: the next run starts at this stage (0 = kitchen ceiling).</summary>
    public static int DebugStartStage;
    /// <summary>Test hook: the next run uses this TwoPanMode; -1 = the saved choice (PlayerPrefs) or the inspector's.</summary>
    public static int DebugMode = -1;
    public const string ModePref = "CeilingTwoPanMode";

    /// <summary>
    /// How the second ceiling (phase 2, the long way up) is shown. LandingCamera:
    /// the game camera glides onto whichever pan is about to be hit. SplitStages:
    /// the screen splits, the ceiling pan on top, the kitchen pan below, both at
    /// landing size, until the ceiling breaks.
    /// </summary>
    public enum TwoPanMode { LandingCamera = 0, SplitStages = 1 }
    public static TwoPanMode SavedMode(TwoPanMode fallback) => (TwoPanMode)PlayerPrefs.GetInt(ModePref, (int)fallback);
    /// <summary>A dog reached the current ceiling pan; true when butt-first.</summary>
    public static event Action<PlayerController, bool> CeilingHit;

    [SerializeField] Stage[] stages =
    {
        new Stage { name = "Kitchen ceiling", height = 66f },
        new Stage { name = "Second ceiling", height = 350f },
    };
    [SerializeField] int hitsToBreak = 5;
    [Tooltip("Hits needed per ceiling (first, second, third…); a ceiling past the end of the list uses hitsToBreak.")]
    [SerializeField] int[] hitsPerStage = { 3, 4, 5 };
    [Tooltip("From this stage on (0 = the first pan) only a butt-first hit counts and any other angle is game over; below it, however he hits the pan, it counts. The first pan is a ceiling, the later ones are real pans.")]
    [SerializeField] int buttFirstFromStage = 1;
    [Tooltip("Downward speed after a hit, as a fraction of the speed he arrived with.")]
    [SerializeField] float knockBack = 0.5f;
    [SerializeField] float minKnockDownSpeed = 6f;
    [Tooltip("Upward speed kept when he breaks through, at least this much. 0 = he flies on with the energy he arrived with (a boost here read as a jolt out of nowhere).")]
    [SerializeField] float breakThroughSpeed = 0f;
    [Tooltip("The lid: a launch never carries the dog more than this many metres past the ceiling pan.")]
    [SerializeField] float reboundOvershoot = 2f;
    [Header("Hit feedback")]
    [Tooltip("The world all but stops this long (real seconds) when a butt hits a ceiling pan.")]
    [SerializeField] float hitStopSeconds = 0.08f;
    [SerializeField] float hitShake = 0.6f;
    [Tooltip("Drawn crack stages for the first ceiling, one per hit: the first hit shows element 0. Empty until the art exists.")]
    [SerializeField] Sprite[] ceilingCrackStages = new Sprite[0];
    [Tooltip("The first ceiling is drawn: a band across the whole width (Resources/Ceiling) instead of a pan, cracking with each hit and shattering into pieces at the breakthrough. Off = the mirrored kitchen pan.")]
    [SerializeField] bool drawnCeiling = true;
    [Tooltip("How far the drawn ceiling reaches either side of the pans, world units (a wide screen may look 215 either way).")]
    [SerializeField] float ceilingBandHalfWidth = 240f;
    [Tooltip("Pieces the drawn ceiling bursts into at the breakthrough.")]
    [SerializeField] int ceilingPieceCount = 18;
    [Tooltip("Real pans (from buttFirstFromStage on): how far a hit knocks the pan up, world units.")]
    [SerializeField] float panKick = 1.2f;
    [Tooltip("And how much more crooked it hangs after every hit, degrees.")]
    [SerializeField] float panTiltPerHit = 7f;
    [Tooltip("The pans from the second ceiling on, against the kitchen pan's size.")]
    [SerializeField] float realPanScale = 1.8f;
    [Tooltip("The hit card under a real pan, against the first ceiling's: the camera is much further out up there.")]
    [SerializeField] float realPanCardScale = 1.6f;

    [Header("Breakthrough")]
    [Tooltip("The breakthrough is a pause: the world nearly stands still this long (real seconds) while the crowd celebrates.")]
    [SerializeField] float celebrationSeconds = 2.5f;
    [SerializeField, Range(0f, 1f)] float celebrationTimeScale = 0.03f;
    [SerializeField] float breakShake = 3f;
    [Tooltip("How far the camera punches in at the break (0.8 = to 80 % of the frame), springing back after.")]
    [SerializeField, Range(0.5f, 1f)] float breakPunch = 0.8f;

    [Header("Off the pan")]
    [Tooltip("A dog that lands beside the pan, or ends up below its top by more than this (m), is put back over his own column and dropped in again instead of crashing the run.")]
    [SerializeField] float respawnBelowPan = 1.5f;
    [SerializeField] float respawnDropHeight = 6f;
    [Header("Opening")]
    [Tooltip("The kitchen shelf the dog sleeps on in this variant's opening (instead of the gull). Empty = gull opening.")]
    [SerializeField] string openingShelf = "Background_Wall-deco_5";
    [Tooltip("The board's top edge above the bottom of the shelf art, world units (measured from the art: the board is the bottom 0.42).")]
    [SerializeField] float openingBoardTop = 0.42f;
    [Tooltip("The board's left and right ends from the left of the shelf art, world units (the art has empty space around the board).")]
    [SerializeField] float openingBoardLeft = 1.9f;
    [SerializeField] float openingBoardRight = 10f;

    [Header("Two pans (phase 2)")]
    [Tooltip("How the long way up to the second ceiling is shown. Overridden by the title's toggle (PlayerPrefs) and the DebugMode test hook.")]
    [SerializeField] TwoPanMode twoPanMode = TwoPanMode.LandingCamera;
    [Tooltip("The one ceiling rule: a launch off the kitchen pan never carries the dog more than reboundOvershoot past the ceiling pan, and a launch that had to be capped does not grow his bounce. Past the pan he carries on from where his own jumps had got him.")]
    [SerializeField] bool capClimbAtPan = true;
    [Tooltip("Landing camera: it engages when a dog would reach a pan within this many seconds.")]
    [SerializeField] float landingCamSeconds = 1.5f;
    [Tooltip("Landing camera: seconds the glide onto the pan takes.")]
    [SerializeField] float landingCamBlend = 0.4f;
    [Tooltip("Landing camera: stays this long after the hit or landing, so the moment reads.")]
    [SerializeField] float landingCamHold = 0.5f;
    [Tooltip("Landing camera: the ceiling pan sits this fraction of the frame height below the top edge.")]
    [SerializeField, Range(0.05f, 0.5f)] float landingCamPanFraction = 0.2f;
    [Tooltip("Landing camera: half the frame height in world units; 0 = the game's resting zoom on the pan.")]
    [SerializeField] float landingCamOrtho = 0f;
    [Tooltip("Split stages: the screen splits once a dog would reach the ceiling pan within this many seconds, and stays split until the ceiling breaks.")]
    [SerializeField] float splitEngageSeconds = 2.5f;
    TwoPanMode _mode;
    bool _splitArmed;
    /// <summary>The mode this run plays in.</summary>
    public TwoPanMode Mode => _mode;
    /// <summary>The landing camera has (nearly) arrived on a pan: dogs in the picture are big enough without their lens.</summary>
    public bool LandingCamEngaged => _lockOn && _lockBlend >= 0.6f;
    /// <summary>Split stages wants the screen split right now (SplitStages renders it).</summary>
    public bool SplitWanted { get; private set; }
    bool _lockOn;
    int _lockTarget;   // 0 none, 1 ceiling pan, 2 kitchen pan
    float _lockBlend, _lockLastWanted = float.NegativeInfinity, _lockStartCentre, _lockStartOrtho;
    CameraHeightZoom _zoom;

    [Header("Slow motion")]
    [Tooltip("Phase 1: time runs at this rate in the last moments before the rim. 1 = off.")]
    [SerializeField, Range(0.3f, 1f)] float slowMoScale = 0.7f;
    [Tooltip("Phase 1: seconds before contact at which the slow motion sets in.")]
    [SerializeField] float slowMoSeconds = 0.3f;
    [Tooltip("Phase 2: the bullet time before the ceiling pan and before the kitchen pan. Time is global: the other dog slows with it, so this stays a short, light dip.")]
    [SerializeField, Range(0.3f, 1f)] float slowMoScalePhase2 = 0.75f;
    [Tooltip("Phase 2: seconds before contact at which it sets in.")]
    [SerializeField] float slowMoSecondsPhase2 = 0.35f;

    [Header("Camera")]
    [Tooltip("Climb: how fast the game camera opens up when a dog rises (game default 3). Fast, so the top is always in view.")]
    [SerializeField] float climbCameraExpandSpeed = 8f;
    [Tooltip("Climb: how fast it closes back in when he comes down (game default 1.2). Slow is fine; being zoomed out a little long does no harm.")]
    [SerializeField] float climbCameraContractSpeed = 0.8f;
    [Tooltip("Climb: extra world units kept above the highest dog, so what is coming is on screen.")]
    [SerializeField] float climbCameraHeadroom = 12f;
    [Tooltip("Climb: once a rising dog would reach the ceiling pan within this many seconds at his current speed, the top of the frame is pulled up to the pan, so he sees what he must hit. Seconds, not metres: the first pan is reached slowly, the later ones fast. 0 = never.")]
    [SerializeField] float panRevealSeconds = 1.2f;
    [Tooltip("Room kept above the ceiling pan when it is revealed, so it sits a little below the top edge rather than on it.")]
    [SerializeField] float panRevealRoom = 12f;
    [Tooltip("Phase 2: how fast the game camera opens up instead.")]
    [SerializeField] float climbCameraExpandSpeedPhase2 = 12f;

    [Header("Growth")]
    [Tooltip("Game: exactly the main game's jump logic and values, ceilings higher (scene GameCeilingGame). Gentle: the same logic with the growth damped by one factor, ceilings lower (scene GameCeiling). Set per scene; the DebugGrowth test hook overrides it.")]
    [SerializeField] Growth growth = Growth.Gentle;
    [Tooltip("Gentle: top launch speed (m/s) before any landing. The height is set by this ceiling, not by the flips.")]
    [SerializeField] float gentleStartSpeed = 14f;
    [Tooltip("Gentle: every clean landing raises that top speed by this much (m/s), the same in every phase. 3.5 is about 7 jumps to the 66 m pan and 13 more to 350 m.")]
    [SerializeField] float gentlePerLanding = 3.5f;
    [Tooltip("Gentle: the same from the second pan on, where the jumps are long and 3.5 a landing barely shows.")]
    [SerializeField] float gentlePerLandingPhase2 = 6f;
    [Tooltip("Gentle, after the first pan: every clean landing raises the top speed by this fraction of itself (0.08 = 8 %), so each jump grows by the same share however high he is. Never less than the fixed step above.")]
    [SerializeField] float gentleGrowthAfterPan1 = 0.08f;
    [Tooltip("Gentle, from the second pan on: the same, stronger.")]
    [SerializeField] float gentleGrowthAfterPan2 = 0.15f;
    [Tooltip("Gentle: a dog that has just joined gets his first this-many launches at least this fraction of the leader's last one, however little he spun.")]
    [SerializeField] int newDogHelpLaunches = 3;
    [SerializeField, Range(0f, 1f)] float newDogHelpFraction = 0.75f;
    readonly Dictionary<PlayerController, int> _helpLeft = new Dictionary<PlayerController, int>();
    [Tooltip("Gentle: no launch is more than this much faster (m/s) than the dog's previous one, so a dog that has fallen behind (a partner joining mid-air) catches up in steps, not in one leap.")]
    [SerializeField] float gentleMaxStep = 7f;
    readonly Dictionary<PlayerController, float> _lastLaunch = new Dictionary<PlayerController, float>();
    [Tooltip("Ceiling heights in metres for each growth version, first and second pan.")]
    [SerializeField] float[] gameCeilings = { 150f, 700f };
    [SerializeField] float[] gentleCeilings = { 66f, 350f };
    [Tooltip("Debug: log every launch off the kitchen pan (speed, cap, landing count).")]
    [SerializeField] bool logLaunches = true;

    [Header("After the first breakthrough")]
    [Tooltip("Seconds after the kitchen ceiling breaks before the second dog joins: the crowd gets its moment first.")]
    [SerializeField] float secondDogDelay = 4f;
    [Tooltip("The second dog appears this far up the arc the leading dog was just launched on (0.5 = halfway between the pan and his coming apex).")]
    [SerializeField, Range(0.1f, 0.9f)] float partnerSpawnArcFraction = 0.5f;
    [Tooltip("And never lower than this above the pan, metres.")]
    [SerializeField] float partnerSpawnMinMeters = 12f;

    public enum Growth { Game = 0, Gentle = 1 }
    /// <summary>Test hook: the next run uses this Growth; -1 = the saved choice or the inspector's.</summary>
    public static int DebugGrowth = -1;
    Growth _growth;
    public Growth CurrentGrowth => _growth;

    struct Tuning { public float flipBonus, perfectMult, growth, perLanding, panForce, maxSpeed; }
    Tuning _base;
    bool _baseRead;
    readonly HashSet<PlayerController> _tuned = new HashSet<PlayerController>();

    static readonly FieldInfo s_cleanLandings = typeof(PlayerController).GetField("_cleanLandingsThisRun", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo s_baseline = typeof(PlayerController).GetField("_baselineY", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo s_peak = typeof(PlayerController).GetField("_peakY", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo s_pastApex = typeof(PlayerController).GetField("_pastApex", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly MethodInfo s_fallOff = typeof(PlayerController).GetMethod("FallOff", BindingFlags.Instance | BindingFlags.NonPublic);

    int _stage, _hits;
    float _panTop;
    GameObject _bottomPan;
    Transform _stageRoot;
    SpriteRenderer _hangingPan;
    Vector3 _panBasePos;
    float _panKickAge = float.PositiveInfinity;
    readonly List<SpriteRenderer> _pips = new List<SpriteRenderer>();
    SpriteRenderer _card;
    float _cardUnit = 1f;                     // one card unit (one slot) in world units
    float _cardDrop;                          // extra room under a real pan
    TextMeshPro _cardLabel;
    static readonly Dictionary<int, Sprite> s_cards = new Dictionary<int, Sprite>();
    readonly List<float> _pipPopAge = new List<float>();
    static Sprite s_starGold, s_starCream, s_starOrange, s_spark, s_white;
    readonly List<PlayerController> _dogs = new List<PlayerController>();
    float _nextDogScan;
    bool _runSeen;

    /// <summary>World Y the dog's top touches, or +infinity when no ceiling is left.</summary>
    public float ContactY => _stage < stages.Length && _runSeen ? _panTop + stages[_stage].height : float.PositiveInfinity;
    public int Hits => _hits;
    public int HitsToBreak => hitsPerStage != null && _stage < hitsPerStage.Length ? hitsPerStage[_stage] : hitsToBreak;
    public int StageIndex => _stage;
    public bool RunSeen => _runSeen;
    /// <summary>Top of the kitchen pan's collider, world Y.</summary>
    public float PanTopY => _panTop;
    /// <summary>The pans' column, world X (the kitchen pan's art; the hanging pan copies it).</summary>
    public float PanX => _panX;
    public IReadOnlyList<PlayerController> Dogs => _dogs;
    float _panX;

    /// <summary>
    /// Seconds until this dog reaches the ceiling pan at his current speed, or
    /// infinity if he is not rising. Gravity is left out: he is slower than
    /// this, so anything timed on it fires a touch late, never early.
    /// </summary>
    public float SecondsToCeiling(PlayerController dog)
    {
        if (dog == null || dog.HasFallen) return float.PositiveInfinity;
        float contact = ContactY;
        if (float.IsPositiveInfinity(contact)) return float.PositiveInfinity;
        float vy = dog.VerticalVelocity;
        if (vy <= 0f) return float.PositiveInfinity;
        return Mathf.Max(0f, contact - dog.ReferenceY) / vy;
    }

    /// <summary>
    /// Seconds until this falling dog touches the kitchen pan, gravity included,
    /// or infinity if he is not falling.
    /// </summary>
    public float SecondsToKitchen(PlayerController dog)
    {
        if (dog == null || dog.HasFallen || dog.IsOnTrampoline) return float.PositiveInfinity;
        float vy = dog.VerticalVelocity;
        if (vy >= 0f) return float.PositiveInfinity;
        var rb = dog.GetComponent<Rigidbody2D>();
        var col = dog.GetComponent<Collider2D>();
        if (rb == null || col == null) return float.PositiveInfinity;
        float g = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.01f, rb.gravityScale);
        float h = Mathf.Max(0f, col.bounds.min.y - _panTop);
        float v = -vy;
        return (-v + Mathf.Sqrt(v * v + 2f * g * h)) / g;
    }


    void Awake()
    {
        Instance = this;
        CheeringCrowdUI.LandingsQuiet = true;
        GameplayEventBus.TrampolineLanding += OnPanLanding;
        _zoom = FindAnyObjectByType<CameraHeightZoom>();
        if (GetComponent<SplitStages>() == null) gameObject.AddComponent<SplitStages>();
        if (GetComponent<DogSkins>() == null) gameObject.AddComponent<DogSkins>();

        // The opening: asleep on the shelf, not dropped by the gull.
        var shelf = string.IsNullOrEmpty(openingShelf) ? null : GameObject.Find(openingShelf);
        var art = shelf != null ? shelf.GetComponent<SpriteRenderer>() : null;
        if (art != null)
        {
            CameraFlyIn.ShelfTopY = art.bounds.min.y + openingBoardTop;
            CameraFlyIn.ShelfMinX = art.bounds.min.x + openingBoardLeft + 1.3f;
            CameraFlyIn.ShelfMaxX = art.bounds.min.x + openingBoardRight - 1.3f;
        }
    }

    // The one ceiling rule, applied to every launch off the kitchen pan: never
    // further than just past the ceiling pan, so he arrives there slowly; and a
    // launch that had to be held back does not grow his bounce, so nothing is
    // stored up under the pan to be cashed in once it is gone. No other boost,
    // no forced ping-pong: a dog that has not spun enough simply falls short.
    void OnPanLanding(TrampolineLandingInfo info)
    {
        var dog = info.Dog;
        if (dog == null) return;
        // the bounce has already set his new speed; only his clock goes back
        Unslow(dog, false);
        if (!dog.IsOnTrampoline || !info.WasCleanLanding || !_runSeen) return;
        var rb = dog.GetComponent<Rigidbody2D>();
        var col = dog.GetComponent<Collider2D>();
        if (rb == null || col == null) return;
        // Gentle: a partner catches up one step at a time, never in a leap. (The
        // leader is not held: his strong launch after a weak one under the pan
        // is only him getting back to where he already was.)
        bool helped = false;
        if (_respawnHelp.TryGetValue(dog, out var rh) && rh.left > 0)
        {
            _respawnHelp[dog] = (rh.left - 1, rh.vy);
            if (rb.linearVelocity.y < rh.vy) { rb.linearVelocity = new Vector2(rb.linearVelocity.x, rh.vy); helped = true; }
        }
        if (_growth == Growth.Gentle && IsPartner(dog) && !helped)
        {
            var lead = _juggle != null ? _juggle.PrimaryPlayer : null;
            // Just joined: a head start, so he is not left spinning his way up
            // from the floor while the leader flies far above.
            if (_helpLeft.TryGetValue(dog, out int help) && help > 0)
            {
                _helpLeft[dog] = help - 1;
                if (lead != null && _lastLaunch.TryGetValue(lead, out float leadVy) && rb.linearVelocity.y < leadVy * newDogHelpFraction)
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x, leadVy * newDogHelpFraction);
            }
            else if (_lastLaunch.TryGetValue(dog, out float last) && rb.linearVelocity.y > last + gentleMaxStep)
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, last + gentleMaxStep);
            // and never above the leader: landing more often lower down, he
            // would otherwise grow past him.
            if (lead != null && _lastLaunch.TryGetValue(lead, out float leadLast) && rb.linearVelocity.y > leadLast)
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, leadLast);
        }
        ApplyLid(dog, rb, col);
        _lastLaunch[dog] = rb.linearVelocity.y;
        if (!_respawnBest.TryGetValue(dog, out float bestVy) || rb.linearVelocity.y > bestVy) _respawnBest[dog] = rb.linearVelocity.y;
        GrowByShare(dog);
        if (logLaunches)
            Debug.Log($"[Launch] {dog.PlayerRoot.name} stage={_stage} growth={_growth} clean={info.WasCleanLanding} flips={info.CompletedFullFlips} jumpH={info.JumpHeight:F0} vy={rb.linearVelocity.y:F1} landings={(int)s_cleanLandings.GetValue(dog)} t={Time.time:F1}");
    }

    MultiPlayerJuggleController _juggle;
    bool IsPartner(PlayerController dog)
    {
        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        if (_juggle == null) return false;
        foreach (var p in _juggle.Partners) if (p == dog) return true;
        return false;
    }

    void ApplyLid(PlayerController dog, Rigidbody2D rb, Collider2D col)
    {
        if (!capClimbAtPan || _stage >= stages.Length) return;
        float g = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.01f, rb.gravityScale);
        float rise = ContactY - col.bounds.max.y + reboundOvershoot;
        float need = Mathf.Sqrt(2f * g * Mathf.Max(0f, rise));
        if (rb.linearVelocity.y <= need) return;
        rb.linearVelocity = new Vector2(rb.linearVelocity.x, need);
        int landings = (int)s_cleanLandings.GetValue(dog);
        if (landings > 0) s_cleanLandings.SetValue(dog, landings - 1);
    }

    // A dog off the pan comes back over his column. Dropped from a few metres
    // he would only hop and could never spin his way up again, so his next
    // launches get the joining dog's head start (newDogHelpFraction of the
    // leader's last launch; the leader himself, of his own).
    bool RespawnOnPan(PlayerController dog)
    {
        if (!_runSeen || dog == null) return false;
        var rb = dog.GetComponent<Rigidbody2D>();
        if (rb == null) return false;
        var lead = _juggle != null ? _juggle.PrimaryPlayer : null;
        float best = 0f;
        if (lead != null && _lastLaunch.TryGetValue(lead, out float leadVy)) best = leadVy;
        if (_respawnBest.TryGetValue(dog, out float own)) best = Mathf.Max(best, own);
        dog.RecenterToSpawn();
        rb.position = new Vector2(rb.position.x, _panTop + respawnDropHeight);
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
        rb.SetRotation(0f);
        _respawnHelp[dog] = (newDogHelpLaunches, best * newDogHelpFraction);
        return true;
    }

    readonly Dictionary<PlayerController, (int left, float vy)> _respawnHelp = new Dictionary<PlayerController, (int, float)>();
    readonly Dictionary<PlayerController, float> _respawnBest = new Dictionary<PlayerController, float>();

    void OnDestroy()
    {
        if (PlayerController.OffPanRespawn == (System.Func<PlayerController, bool>)RespawnOnPan) PlayerController.OffPanRespawn = null;
        GameplayEventBus.TrampolineLanding -= OnPanLanding;
        CheeringCrowdUI.LandingsQuiet = false;
        CameraHeightZoom.Punch = 1f;
        if (Instance == this) Instance = null;
        CameraFlyIn.ShelfTopY = float.NaN;
        CameraFlyIn.ShelfMinX = float.NegativeInfinity;
        CameraFlyIn.ShelfMaxX = float.PositiveInfinity;
        CameraHeightZoom.FrameHighestDog = false;
        CameraHeightZoom.RevealTopY = float.NegativeInfinity;
        CameraHeightZoom.ContractSpeedOverride = 0f;
        CameraHeightZoom.ExpandSpeedOverride = 0f;
        CameraHeightZoom.ExtraHeadroom = 0f;
        ReleaseLandingCamera();
        SplitWanted = false;
        UnslowAll();
    }

    void Start()
    {
        var pan = FindAnyObjectByType<bounce>();
        if (pan == null) { enabled = false; return; }
        _bottomPan = pan.gameObject;
        _panTop = pan.GetComponent<Collider2D>().bounds.max.y;
        _panX = pan.transform.position.x;
        foreach (var r in _bottomPan.GetComponentsInChildren<SpriteRenderer>())
            if (r.sprite != null && r.bounds.size.x > 4f) { _panX = r.transform.position.x; break; }
        var primary = FindAnyObjectByType<PlayerController>();
        if (primary != null)
        {
            _base = new Tuning
            {
                flipBonus = primary.bounceBonusPerFlip,
                perfectMult = primary.perfectLandingBounceMultiplier,
                growth = primary.sublinearGrowthScale,
                perLanding = primary.bounceSpeedPerLanding,
                panForce = pan.bounceForce,
                maxSpeed = primary.maxBounceSpeed,
            };
            _baseRead = true;
        }
    }

    // Set from the scene's own values (the main game's), not multiplied in
    // place: partner dogs are clones of an already tuned dog, and scaling them
    // again would compound. Once per dog for the whole run; nothing changes
    // between phases.
    void Tune(PlayerController dog)
    {
        if (!_baseRead || !_tuned.Add(dog)) return;
        if (_growth == Growth.Game)
        {
            // The main game, exactly: height feeds flips, flips feed height.
            dog.bounceBonusPerFlip = _base.flipBonus;
            dog.perfectLandingBounceMultiplier = _base.perfectMult;
            dog.sublinearGrowthScale = _base.growth;
            dog.bounceSpeedPerLanding = _base.perLanding;
            dog.maxBounceSpeed = _base.maxSpeed;
        }
        else
        {
            // Gentle: that loop cannot be damped (it either runs away or stalls),
            // so the height comes from one ceiling instead: flips give plenty, a
            // top speed limits, and every landing raises it by the same amount.
            dog.bounceBonusPerFlip = _base.flipBonus * 2f;
            dog.perfectLandingBounceMultiplier = _base.perfectMult;
            dog.sublinearGrowthScale = 0f;
            dog.bounceSpeedPerLanding = gentlePerLanding;
            dog.maxBounceSpeed = gentleStartSpeed;
            if (_stage >= 1) SetPerLanding(dog, gentlePerLandingPhase2);
        }
        if (_bottomPan != null) _bottomPan.GetComponent<bounce>().bounceForce = _base.panForce * (_growth == Growth.Game ? 1f : 0.7f);
    }

    // Past the first pan a fixed step per landing shrinks next to the speed it
    // is added to: the jumps grew by fewer metres per second of play the
    // higher he got. The step is reset after every landing to a share of his
    // top speed, so the next landing raises it by that share.
    void GrowByShare(PlayerController dog)
    {
        if (_growth != Growth.Gentle || _stage < 1) return;
        float share = _stage >= 2 ? gentleGrowthAfterPan2 : gentleGrowthAfterPan1;
        int landings = (int)s_cleanLandings.GetValue(dog);
        float top = dog.maxBounceSpeed + Mathf.Max(0, landings - 1) * dog.bounceSpeedPerLanding;
        SetPerLanding(dog, Mathf.Max(gentlePerLandingPhase2, top * share));
    }

    // A new rate per landing, from here on only: the base moves the other way by
    // what the landings so far would gain, so his top speed does not jump.
    void SetPerLanding(PlayerController dog, float perLanding)
    {
        int landings = (int)s_cleanLandings.GetValue(dog);
        dog.maxBounceSpeed -= landings * (perLanding - dog.bounceSpeedPerLanding);
        dog.bounceSpeedPerLanding = perLanding;
    }

    /// <summary>Test hook kept for the capture tool; runs now play with the scene's values.</summary>
    public void SetTuning(float baseBounce, float flipBonus, float perfectBonus, float heightGrowth, float landingGrowth, float maxSpeed)
    {
        _tuned.Clear();
    }

    void Update()
    {
        // The ceiling only exists in a run: the opening's gull drops the dog from above it.
        if (!_runSeen && CrazyPanDogUIController.GameStarted)
        {
            _runSeen = true;
            _stage = Mathf.Clamp(DebugStartStage, 0, stages.Length);
            _mode = DebugMode >= 0 ? (TwoPanMode)DebugMode : SavedMode(twoPanMode);
            _growth = DebugGrowth >= 0 ? (Growth)DebugGrowth : growth;
            // As many pans as the growth version lists heights for.
            var heights = _growth == Growth.Game ? gameCeilings : gentleCeilings;
            var built = new Stage[heights.Length];
            for (int i = 0; i < heights.Length; i++)
                built[i] = new Stage { name = i < stages.Length ? stages[i].name : $"Ceiling {i + 1}", height = heights[i] };
            stages = built;
            _tuned.Clear();
            _helpLeft.Clear();
            _splitArmed = false;
            foreach (var d in FindObjectsByType<PlayerController>(FindObjectsSortMode.None)) Tune(d);
            _respawnHelp.Clear();
            _respawnBest.Clear();
            PlayerController.OffPanRespawn = RespawnOnPan;
            BuildStage();
        }
        UpdateStageFeedback();
        UpdateCamera();
    }

    void FixedUpdate()
    {
        UpdateSlowMo();
        if (_runSeen)
            foreach (var d in _dogs)
                if (d != null && !d.HasFallen && d.ReferenceY < _panTop - respawnBelowPan) RespawnOnPan(d);
        if (!_runSeen || _stage >= stages.Length) return;
        if (Time.time >= _nextDogScan)
        {
            _nextDogScan = Time.time + 0.5f;
            _dogs.Clear();
            _dogs.AddRange(FindObjectsByType<PlayerController>(FindObjectsSortMode.None));
            foreach (var d in _dogs) Tune(d);
        }
        float contact = ContactY;
        foreach (var dog in _dogs)
        {
            if (dog == null || dog.HasFallen) continue;
            var rb = dog.GetComponent<Rigidbody2D>();
            var col = dog.GetComponent<Collider2D>();
            if (rb == null || col == null || rb.linearVelocity.y <= 0f) continue;
            if (col.bounds.max.y >= contact) Hit(dog, rb, col, contact);
            if (_stage >= stages.Length) break;
        }
    }

    void Hit(PlayerController dog, Rigidbody2D rb, Collider2D col, float contact)
    {
        Unslow(dog, true);
        float angle = Mathf.DeltaAngle(0f, dog.transform.eulerAngles.z);
        float offUpsideDown = 180f - Mathf.Abs(angle);
        bool clean = _stage < buttFirstFromStage || offUpsideDown <= dog.maxLandingAngle;
        float peak = (float)s_peak.GetValue(dog);
        float baseline = (float)s_baseline.GetValue(dog);
        var info = new TrampolineLandingInfo
        {
            Dog = dog,
            JumpHeight = Mathf.Max(0f, peak - baseline),
            // The spins fly on with him and are banked at the kitchen pan, once.
            CompletedFullFlips = 0,
            // Reported as the tilt away from butt-up, the way the game reads a landing.
            LandingAngleDegreesFromUpright = clean ? Mathf.Sign(angle) * offUpsideDown : angle,
            WasCleanLanding = clean,
            WasPerfectLanding = clean && offUpsideDown <= dog.perfectLandingAngle,
            WorldPosition = new Vector3(dog.transform.position.x, contact, 0f),
            PeakWorldY = Mathf.Max(peak, col.bounds.center.y),
        };

        // Hold him right under the pan, so the hit (or the crash pose) reads in the frame.
        float over = col.bounds.max.y - contact;
        rb.position -= new Vector2(0f, over + 0.05f);

        if (!clean)
        {
            GameplayEventBus.RaiseTrampolineLanding(info);
            CeilingHit?.Invoke(dog, false);
            s_fallOff.Invoke(dog, null);
            return;
        }

        _hits++;
        GameplayEventBus.RaiseTrampolineLanding(info);
        if (info.WasPerfectLanding) GameplayEventBus.RaisePerfectLanding();

        // The fall from up here counts as the jump's height, so the kitchen pan
        // sends him back up as hard as a jump this high deserves, not like a hop
        // from the floor.
        s_baseline.SetValue(dog, _panTop);
        s_peak.SetValue(dog, col.bounds.center.y);
        s_pastApex.SetValue(dog, false);

        if (_hits >= HitsToBreak)
        {
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, Mathf.Max(rb.linearVelocity.y, breakThroughSpeed));
            BreakThrough();
        }
        else
        {
            float down = Mathf.Max(rb.linearVelocity.y * knockBack, minKnockDownSpeed);
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, -down);
            rb.angularVelocity = 0f;
            HitFeedback();
        }
        CeilingHit?.Invoke(dog, true);
    }

    // ── stages ──────────────────────────────────────────────────────────────

    void BuildStage()
    {
        _hits = 0;
        // This variant's crowd cheers the breakthroughs and nothing else, for the whole run.
        CheeringCrowdUI.LandingsQuiet = true;
        if (_stage >= stages.Length) return;
        var st = stages[_stage];
        float contact = _panTop + st.height;
        var root = new GameObject($"Ceiling Stage: {st.name}").transform;
        root.position = new Vector3(_bottomPan.transform.position.x, contact, 0f);
        _stageRoot = root;

        // The first ceiling is the drawn band when its art is there; the later ones are pans.
        _band = !RealPan && drawnCeiling && LoadCeilingArt();
        _hangingPan = _band ? CeilingBand(root, contact) : HangingPan(root, contact);
        _panBasePos = _hangingPan != null ? _hangingPan.transform.position : Vector3.zero;
        // The hit card is part of the world like the pan under it, sized to the pan
        // (not to the zoom, or it grew and shrank against the pan as the camera moved).
        // Under the band it keeps the kitchen pan's size: the band is the whole width.
        float panWidth = _band ? KitchenPanArt().bounds.size.x : _hangingPan != null ? _hangingPan.bounds.size.x : 6f;
        _cardUnit = CardPanFraction * panWidth / CardWidth(HitsToBreak) * (RealPan ? realPanCardScale : 1f);
        // A real pan swings crooked as it is beaten; the card hangs clear of its lowest rim.
        _cardDrop = RealPan ? 0.25f * panWidth : 0f;
        _panKickAge = float.PositiveInfinity;
        BuildPips(root);
    }

    // ── hit feedback ─────────────────────────────────────────────────────────
    // A butt on the pan: the world all but stops for a blink, the camera jolts,
    // the next notch under the pan pops and a stamp says how far along it is
    // ("ONE MORE!" when one is left). The first ceiling gets drawn crack stages;
    // the real pans after it are knocked up and hang more crooked every time.

    bool RealPan => _stage >= buttFirstFromStage;

    void HitFeedback()
    {
        int need = HitsToBreak;
        float s = PopupScale();
        Popup(_hits == need - 1 ? "ONE MORE!" : $"{_hits} / {need}", ContactY - 4.6f * s, 16f);
        if (_hits - 1 < _pipPopAge.Count)
        {
            _pipPopAge[_hits - 1] = 0f;
            // Little sparks out of the new star, behind the dogs like the card.
            // (Stamps are placed every frame, shown or not, so the slot is where it will pop.)
            var slot = _pips[_hits - 1] != null ? _pips[_hits - 1].transform.position : new Vector3(PanX, ContactY, CardZ);
            slot.z = CardZ - 0.02f;
            StartCoroutine(FlyBits(slot, Vector2.zero, new[] { s_spark }, 5, Vector2.up, 360f, 4f * _cardUnit, 0.45f * _cardUnit, 0f, 0.45f, Color.white, true, 0));
        }
        if (_band && _hangingPan != null && _hits - 1 < s_bandCracks.Length && s_bandCracks[_hits - 1] != null)
            _hangingPan.sprite = s_bandCracks[_hits - 1];
        else if (!_band && !RealPan && _hangingPan != null && ceilingCrackStages != null && _hits - 1 < ceilingCrackStages.Length && ceilingCrackStages[_hits - 1] != null)
            _hangingPan.sprite = ceilingCrackStages[_hits - 1];
        if (RealPan) _panKickAge = 0f;
        if (_zoom != null && hitShake > 0f) _zoom.TriggerShake(hitShake, 0.3f);
        if (hitStopSeconds > 0f) StartCoroutine(HitStop());
    }

    IEnumerator HitStop()
    {
        if (Time.timeScale <= 0f) yield break;
        const float Stop = 0.02f;
        float prev = Time.timeScale;
        Time.timeScale = Stop;
        yield return new WaitForSecondsRealtime(hitStopSeconds);
        if (Mathf.Approximately(Time.timeScale, Stop)) Time.timeScale = prev;
    }

    static float PopupScale() => (Camera.main != null ? Camera.main.orthographicSize : 12f) / 12f;

    void BuildPips(Transform root)
    {
        _pips.Clear();
        _pipPopAge.Clear();
        LoadArt();
        int need = HitsToBreak;
        // UI layer, like the popups: the pan windows skip it.
        var card = new GameObject("Hit card") { layer = 5 };
        card.transform.SetParent(root, false);
        _card = card.AddComponent<SpriteRenderer>();
        if (!s_cards.TryGetValue(need, out var cardSprite)) s_cards[need] = cardSprite = MakeCardSprite(need);
        _card.sprite = cardSprite;
        _card.sortingOrder = 0;   // ordered by depth like the dogs: CardZ keeps it behind dog and lens
        var label = new GameObject("Hit card label") { layer = 5 };
        label.transform.SetParent(card.transform, false);
        _cardLabel = label.AddComponent<TextMeshPro>();
        _cardLabel.text = "HITS";
        _cardLabel.fontSize = 2.6f;
        _cardLabel.fontStyle = FontStyles.Bold;
        _cardLabel.alignment = TextAlignmentOptions.Left;
        _cardLabel.color = new Color(0.54f, 0.5f, 0.66f);
        _cardLabel.sortingOrder = 0;
        _cardLabel.rectTransform.pivot = new Vector2(0f, 0.5f);
        _cardLabel.rectTransform.sizeDelta = new Vector2(4f, 1f);
        _cardLabel.transform.localPosition = new Vector3(-CardWidth(need) * 0.5f + 0.3f, 0.38f, -0.01f);
        for (int i = 0; i < need; i++)
        {
            var go = new GameObject($"Hit stamp {i + 1}") { layer = 5 };
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s_starOrange;
            sr.sortingOrder = 0;
            _pips.Add(sr);
            _pipPopAge.Add(float.PositiveInfinity);
        }
    }

    // The hit card, in card units (one per slot): a slot per hit, a margin either side.
    static float CardWidth(int slots) => slots + 0.62f;
    const float CardHeight = 1.44f, CardPx = 64f, CardTop = 8f, SlotHeight = 0.42f;
    // Depth of the hit card: dogs sit at -5 and their lenses nearer still, so the card
    // passes behind both (a card over a dog flying up hid the dog), yet in front of the room.
    const float CardZ = -4.6f;
    const float CardPanFraction = 0.65f;      // card width against the pan's

    // The hit card drawn like the score box: cream, a thick ink border, round
    // corners, a strip of tape on top, and a dashed slot for every hit.
    static Sprite MakeCardSprite(int slots)
    {
        int w = Mathf.RoundToInt(CardWidth(slots) * CardPx), h = Mathf.RoundToInt(CardHeight * CardPx);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var ink = new Color(0.16f, 0.08f, 0.31f, 1f);
        var cream = new Color(1f, 0.99f, 0.96f, 1f);
        var dash = new Color(0.16f, 0.08f, 0.31f, 0.35f);
        var tape = new Color(0.95f, 0.83f, 0.42f, 1f);
        const float R = 16f, Border = 6f;   // corner radius, ink width
        float cardH = h - CardTop;           // the strip above the card is room for the tape
        float slotY = cardH * SlotHeight, slotHalf = 23f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = Color.clear;
                // rounded-rect distance (negative inside)
                float qx = Mathf.Abs(x + 0.5f - w * 0.5f) - (w * 0.5f - R), qy = Mathf.Abs(y + 0.5f - cardH * 0.5f) - (cardH * 0.5f - R);
                float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - R;
                if (d < 0f) c = d > -Border ? ink : cream;
                else if (d < 1f) { c = ink; c.a = 1f - d; }
                if (c == cream)
                    for (int i = 0; i < slots; i++)
                    {
                        float cx = (0.31f + i + 0.5f) * CardPx;
                        float ax = Mathf.Abs(x + 0.5f - cx), ay = Mathf.Abs(y + 0.5f - slotY);
                        bool onEdge = Mathf.Max(ax, ay) <= slotHalf && Mathf.Max(ax, ay) > slotHalf - 2.5f;
                        float along = ax > ay ? y : x;
                        if (onEdge && (int)(along / 5f) % 2 == 0) c = Color.Lerp(cream, ink, dash.a);
                    }
                if (Mathf.Abs(x + 0.5f - w * 0.5f) < 22f && y > cardH - 10f) c = tape;
                tex.SetPixel(x, y, c);
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, (cardH * 0.5f) / h), CardPx);
    }

    // The stamps are the title logo's orange star; the other logo stars fly at the breakthrough.
    static void LoadArt()
    {
        if (s_starGold == null) s_starGold = Resources.Load<Sprite>("Opening/Logo/star1");
        if (s_starCream == null) s_starCream = Resources.Load<Sprite>("Opening/Logo/star2");
        if (s_starOrange == null) s_starOrange = Resources.Load<Sprite>("Opening/Logo/star3");
        if (s_spark == null) s_spark = Resources.Load<Sprite>("Opening/Logo/spark_gold");
        if (s_white == null)
        {
            var w = Texture2D.whiteTexture;
            s_white = Sprite.Create(w, new Rect(0, 0, w.width, w.height), new Vector2(0.5f, 0.5f), w.width);
        }
    }

    // Bits that fly off and fade, on real time (the world is all but stopped when they fly).
    IEnumerator FlyBits(Vector3 origin, Vector2 jitter, Sprite[] sprites, int count, Vector2 dir, float cone,
        float speed, float size, float gravity, float life, Color tint, bool shrink, int order)
    {
        var bits = new List<(Transform t, SpriteRenderer sr, Vector2 v, float spin, float size)>();
        for (int i = 0; i < count; i++)
        {
            var sprite = sprites[i % sprites.Length];
            if (sprite == null) continue;
            var go = new GameObject("Fly bit");
            go.layer = 5;
            go.transform.position = origin + new Vector3(UnityEngine.Random.Range(-jitter.x, jitter.x), UnityEngine.Random.Range(-jitter.y, jitter.y), 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingOrder = order;
            float a = Mathf.Atan2(dir.y, dir.x) + UnityEngine.Random.Range(-0.5f, 0.5f) * cone * Mathf.Deg2Rad;
            var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * speed * UnityEngine.Random.Range(0.55f, 1f);
            bits.Add((go.transform, sr, v, UnityEngine.Random.Range(-540f, 540f), size * UnityEngine.Random.Range(0.6f, 1.4f)));
        }
        for (float t = 0f; t < life; t += Time.unscaledDeltaTime)
        {
            float k = t / life;
            for (int i = 0; i < bits.Count; i++)
            {
                var b = bits[i];
                if (b.t == null) continue;
                b.v.y -= gravity * Time.unscaledDeltaTime;
                bits[i] = b;
                b.t.position += (Vector3)(b.v * Time.unscaledDeltaTime);
                b.t.Rotate(0f, 0f, b.spin * Time.unscaledDeltaTime);
                b.t.localScale = Vector3.one * b.size * (shrink ? 1f - k : 1f);
                var c = tint;
                c.a = tint.a * (k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f);
                b.sr.color = c;
            }
            yield return null;
        }
        foreach (var b in bits) if (b.t != null) Destroy(b.t.gameObject);
    }

    // Notches and the knocked pan, every frame: sized like the popups, for
    // whatever the camera's zoom is.
    void UpdateStageFeedback()
    {
        if (_stageRoot == null) return;
        int n = _pips.Count;
        float unit = _cardUnit;
        // Under a pan the card hangs below it; on the drawn ceiling it sits on the
        // ceiling's lower edge, where the dog strikes.
        float y = _band ? ContactY + 0.9f * unit : ContactY - _cardDrop - 2.2f * unit;
        const float CardTilt = 2f;
        var cardRot = Quaternion.Euler(0f, 0f, CardTilt);
        var centre = new Vector3(PanX, y, CardZ);
        if (_card != null)
        {
            _card.transform.SetPositionAndRotation(centre, cardRot);
            _card.transform.localScale = Vector3.one * unit;
        }
        float slotY = (SlotHeight - 0.5f) * (CardHeight - CardTop / CardPx);   // slot centre against the card's middle
        for (int i = 0; i < n; i++)
        {
            var sr = _pips[i];
            if (sr == null) continue;
            _pipPopAge[i] += Time.unscaledDeltaTime;
            float a = _pipPopAge[i];
            // The logo star's pop: in small, past its size, settled.
            float stamp = a < 0.12f ? Mathf.Lerp(0.4f, 1.5f, a / 0.12f) : a < 0.3f ? Mathf.Lerp(1.5f, 1f, (a - 0.12f) / 0.18f) : 1f;
            sr.transform.position = centre + cardRot * new Vector3((i - (n - 1) * 0.5f) * unit, slotY * unit, -0.01f);
            sr.transform.rotation = Quaternion.Euler(0f, 0f, CardTilt - 14f + i * 7f);
            float size = 0.8f * unit / Mathf.Max(0.01f, sr.sprite != null ? sr.sprite.bounds.size.x : 1f);
            sr.transform.localScale = Vector3.one * size * stamp;
            sr.enabled = i < _hits;
        }

        if (!RealPan || _hangingPan == null) return;
        _panKickAge += Time.deltaTime;
        float k = _panKickAge;
        float side = _hits % 2 == 1 ? 1f : -1f;
        float tilt = _hits * panTiltPerHit * side;
        float lift = 0f, wobble = 0f;
        if (k < 1.2f)
        {
            lift = panKick * Mathf.Exp(-5f * k) * Mathf.Abs(Mathf.Sin(k * 11f));
            wobble = 9f * Mathf.Exp(-4f * k) * Mathf.Sin(k * 18f);
        }
        _hangingPan.transform.position = _panBasePos + new Vector3(0f, lift, 0f);
        _hangingPan.transform.rotation = Quaternion.Euler(0f, 0f, tilt + wobble);
    }

    // The last hit knocks a real pan clean off: it spins away like a frisbee.
    IEnumerator FrisbeeAway(SpriteRenderer sr)
    {
        var t = sr.transform;
        Vector3 start = t.position;
        Vector3 scale = t.localScale;
        float dir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        float s = PopupScale();
        float age = 0f;
        while (age < 1.6f && t != null)
        {
            age += Time.unscaledDeltaTime;
            t.position = start + new Vector3(dir * 14f * s * age, 9f * s * age - 6f * s * age * age, 0f);
            t.localScale = new Vector3(scale.x, scale.y * (0.3f + 0.7f * Mathf.Abs(Mathf.Cos(age * 9f))), 1f);
            t.rotation = Quaternion.Euler(0f, 0f, dir * age * 240f);
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
    }

    // ── the drawn ceiling ───────────────────────────────────────────────────
    // A band of ceiling across the whole width, its lower edge on the contact line.
    // The middle sheet sits over the pans and takes the cracks; plain sheets either
    // side, every other one mirrored so the seams meet the same edge.

    bool _band;
    static Sprite s_bandWhole;
    static Sprite[] s_bandCracks = new Sprite[0];
    static Sprite[] s_ceilingPieces = new Sprite[0];

    static bool LoadCeilingArt()
    {
        if (s_bandWhole == null)
        {
            s_bandWhole = Resources.Load<Sprite>("Ceiling/ceiling_band_0");
            s_bandCracks = new[] { Resources.Load<Sprite>("Ceiling/ceiling_band_1"), Resources.Load<Sprite>("Ceiling/ceiling_band_2") };
            s_ceilingPieces = new[] { Resources.Load<Sprite>("Ceiling/ceiling_piece_1"), Resources.Load<Sprite>("Ceiling/ceiling_piece_2"), Resources.Load<Sprite>("Ceiling/ceiling_piece_3") };
        }
        return s_bandWhole != null;
    }

    // The kitchen pan's art: the largest sprite under it (the burner flames and oil stay behind).
    SpriteRenderer KitchenPanArt()
    {
        SpriteRenderer art = null;
        foreach (var r in _bottomPan.GetComponentsInChildren<SpriteRenderer>())
            if (r.enabled && (art == null || r.bounds.size.sqrMagnitude > art.bounds.size.sqrMagnitude)) art = r;
        return art;
    }

    SpriteRenderer CeilingBand(Transform root, float contact)
    {
        var art = KitchenPanArt();
        float z = art != null ? art.transform.position.z : 0f;
        SpriteRenderer Sheet(string name, Transform parent, float x, bool mirror)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, contact, z);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s_bandWhole;
            sr.flipX = mirror;
            if (art != null) { sr.sortingLayerID = art.sortingLayerID; sr.sortingOrder = art.sortingOrder; }
            return sr;
        }
        var middle = Sheet("Ceiling Band", root, PanX, false);
        float w = s_bandWhole.bounds.size.x;
        int each = Mathf.CeilToInt(Mathf.Max(0f, ceilingBandHalfWidth - 0.5f * w) / w);
        for (int i = 1; i <= each; i++)
        {
            Sheet($"Ceiling Band L{i}", middle.transform, PanX - i * w, i % 2 == 1);
            Sheet($"Ceiling Band R{i}", middle.transform, PanX + i * w, i % 2 == 1);
        }
        return middle;
    }

    // The band bursts: a cluster of big pieces where the dog went through, smaller
    // ones along the rest of the visible ceiling, all flung up and falling back.
    void ShatterBand(float contact)
    {
        if (s_ceilingPieces.Length == 0 || s_ceilingPieces[0] == null) return;
        var cam = Camera.main;
        float halfView = cam != null ? cam.orthographicSize * cam.aspect : 20f;
        float s = PopupScale();
        var origin = new Vector3(PanX, contact + 2f, -4.8f);
        int near = Mathf.Max(3, ceilingPieceCount / 3);
        StartCoroutine(FlyBits(origin, new Vector2(4f, 1.5f), s_ceilingPieces, near, Vector2.up, 120f, 22f * s, 0.45f, 38f * s, 1.8f, Color.white, false, 210));
        StartCoroutine(FlyBits(origin, new Vector2(Mathf.Min(halfView, ceilingBandHalfWidth), 1.5f), s_ceilingPieces, Mathf.Max(0, ceilingPieceCount - near), Vector2.up, 70f, 12f * s, 0.25f, 30f * s, 1.8f, Color.white, false, 210));
    }

    SpriteRenderer HangingPan(Transform root, float contact)
    {
        // The kitchen pan's art, mirrored so its cooking surface faces down.
        var art = KitchenPanArt();
        var go = new GameObject("Hanging Pan");
        go.transform.SetParent(root, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = art.sprite;
        sr.sortingLayerID = art.sortingLayerID;
        sr.sortingOrder = art.sortingOrder;
        // A real pan hangs far up, filmed from far off: at the kitchen pan's size it was
        // a speck smaller than the lens, and the touch could not be seen coming.
        float k = RealPan ? realPanScale : 1f;
        var scale = art.transform.lossyScale * k;
        go.transform.localScale = new Vector3(scale.x, -scale.y, 1f);
        // The line the dog lands on, measured from the art's pivot, mirrored about the contact line.
        float surfaceAbovePivot = (_panTop - art.transform.position.y) * k;
        go.transform.position = new Vector3(art.transform.position.x, contact + surfaceAbovePivot, art.transform.position.z);
        return sr;
    }

    void BreakThrough()
    {
        bool alien = _stage >= 1;
        if (RealPan && _hangingPan != null)
        {
            _hangingPan.transform.SetParent(null, true);
            StartCoroutine(FrisbeeAway(_hangingPan));
        }
        if (_band) ShatterBand(ContactY);
        _band = false;
        _hangingPan = null;
        if (_stageRoot != null) Destroy(_stageRoot.gameObject);
        _stageRoot = null;
        StartCoroutine(Celebrate(alien));
        _stage++;
        // The next pan is far above: the split waits until a dog is on his way up to it.
        _splitArmed = false;
        if (_stage == 1 && _growth == Growth.Gentle)
            foreach (var d in _dogs) if (d != null) SetPerLanding(d, gentlePerLandingPhase2);
        // One new dog per breakthrough: the second after the first pan, the third after the second, …
        StartCoroutine(NextDogAfterCelebration(_stage - 1));
        BuildStage();
    }

    // The breakthrough is a pause: the world nearly stands still, the crowd storms
    // in at full opacity and the banner names the moment ("WRONG PLANET!" from the
    // second pan on). The pause is also where the alien animation will go.
    IEnumerator Celebrate(bool alien)
    {
        LoadArt();
        float contact = ContactY;
        CheeringCrowdUI.CelebrateNow(celebrationSeconds);
        // The ceiling bursts: a white flash, a hard jolt and a punch in.
        StartCoroutine(Flash());
        if (_zoom != null && breakShake > 0f) _zoom.TriggerShake(breakShake, 0.6f);
        StartCoroutine(PunchIn());
        bool paused = celebrationSeconds > 0f && Time.timeScale > 0f;
        float prev = Time.timeScale;
        if (paused)
        {
            Time.timeScale = celebrationTimeScale;
            CrazyPanDogUIController.InputBlocked = true;
            foreach (var d in _dogs) if (d != null) d.SetExternalFlipHeld(false);
        }

        // The banner slams down word by word like the title logo, stars spraying
        // from each word's ends; then three stars pop, pip-pip-pip.
        float hold = Mathf.Max(0.8f, celebrationSeconds);
        var words = alien ? new[] { "WRONG", "PLANET!" } : new[] { "BREAK", "THROUGH!" };
        yield return new WaitForSecondsRealtime(0.1f);
        for (int w = 0; w < words.Length; w++)
        {
            var tmp = Popup(words[w], contact, 18f, hold - 0.1f - 0.35f * w, true, 0.38f - 0.2f * w, true);
            yield return new WaitForSecondsRealtime(0.12f);
            if (w == 1) FindAnyObjectByType<UIConfetti>()?.Burst();
            if (tmp != null)
            {
                var b = tmp.GetComponent<Renderer>().bounds;
                float ss = PopupScale();
                var stars = new[] { s_starGold, s_starCream };
                StartCoroutine(FlyBits(new Vector3(b.min.x, b.center.y, -3f), Vector2.zero, stars, 4, Vector2.left, 90f, 9f * ss, 0.9f * ss, 0f, 0.6f, Color.white, true, 202));
                StartCoroutine(FlyBits(new Vector3(b.max.x, b.center.y, -3f), Vector2.zero, stars, 4, Vector2.right, 90f, 9f * ss, 0.9f * ss, 0f, 0.6f, Color.white, true, 202));
            }
            yield return new WaitForSecondsRealtime(0.23f);
        }
        for (int i = 0; i < 3; i++)
        {
            StartCoroutine(StarStamp(i, hold - 0.9f - 0.14f * i));
            yield return new WaitForSecondsRealtime(0.14f);
        }
        float left = celebrationSeconds - 0.1f - 0.35f * words.Length - 0.42f;
        if (left > 0f) yield return new WaitForSecondsRealtime(left);
        if (paused)
        {
            if (Mathf.Approximately(Time.timeScale, celebrationTimeScale)) Time.timeScale = prev;
            CrazyPanDogUIController.InputBlocked = false;
        }
    }

    IEnumerator Flash()
    {
        var go = new GameObject("Break flash");
        go.layer = 5;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s_white;
        sr.sortingOrder = 250;
        for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                float h = 2.4f * cam.orthographicSize;
                go.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, -4f);
                go.transform.localScale = new Vector3(h * cam.aspect, h, 1f);
            }
            sr.color = new Color(1f, 1f, 1f, 0.9f * (1f - t / 0.3f));
            yield return null;
        }
        Destroy(go);
    }

    IEnumerator PunchIn()
    {
        const float In = 0.12f, Back = 0.7f;
        for (float t = 0f; t < In + Back; t += Time.unscaledDeltaTime)
        {
            float depth = 1f - breakPunch;
            CameraHeightZoom.Punch = t < In
                ? 1f - depth * (t / In)
                : 1f - depth * Mathf.Exp(-6f * (t - In)) * Mathf.Cos((t - In) * 14f);
            yield return null;
        }
        CameraHeightZoom.Punch = 1f;
    }

    // One of the three stars under the banner: pops in, sits pinned to the screen, fades.
    IEnumerator StarStamp(int i, float hold)
    {
        var go = new GameObject("Banner star");
        go.layer = 5;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s_starGold;
        sr.sortingOrder = 201;
        for (float t = 0f; t < hold + 0.3f; t += Time.unscaledDeltaTime)
        {
            var cam = Camera.main;
            if (cam == null) break;
            float o = cam.orthographicSize, s = o / 12f;
            float pop = t < 0.12f ? Mathf.Lerp(0.4f, 1.5f, t / 0.12f) : t < 0.3f ? Mathf.Lerp(1.5f, 1f, (t - 0.12f) / 0.18f) : 1f;
            go.transform.position = new Vector3(cam.transform.position.x + (i - 1) * 2.4f * s, cam.transform.position.y - 0.02f * o, -3f);
            go.transform.localScale = Vector3.one * 1.6f * s * pop;
            sr.color = new Color(1f, 1f, 1f, t < hold ? 1f : 1f - (t - hold) / 0.3f);
            yield return null;
        }
        Destroy(go);
    }

    // The breakthrough is celebrated first; a beat later the next dog drops in.
    IEnumerator NextDogAfterCelebration(int partnersBefore)
    {
        yield return new WaitForSeconds(secondDogDelay);
        // The NEW CHALLENGER card takes the input for a moment. Played while a dog
        // is coming down to the pan, it left him no time to turn and he landed on
        // his side; so it waits until every dog has just been launched upward.
        float waited = 0f;
        while (waited < 8f)
        {
            bool allRising = true;
            foreach (var d in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                if (d != null && !d.HasFallen && d.VerticalVelocity < 8f) { allRising = false; break; }
            if (allRising) break;
            waited += Time.deltaTime;
            yield return null;
        }
        if (!CrazyPanDogUIController.GameStarted) yield break;
        var juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        if (juggle == null || juggle.Partners.Count != partnersBefore) yield break;
        // Halfway up the arc the leading dog has just been launched on: in the
        // middle of the picture, and on his rhythm rather than on the pan.
        float apex = _panTop;
        foreach (var d in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (d == null || d.HasFallen) continue;
            var drb = d.GetComponent<Rigidbody2D>();
            if (drb == null) continue;
            float g = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.01f, drb.gravityScale);
            float vy = Mathf.Max(0f, drb.linearVelocity.y);
            apex = Mathf.Max(apex, d.ReferenceY + vy * vy / (2f * g));
        }
        juggle.DebugUnlockPartnerNow();
        if (juggle.Partners.Count == partnersBefore) yield break;
        var partner = juggle.Partners[juggle.Partners.Count - 1];
        // He joins where the leader is: same bounce ceiling from his very first
        // landing (set now, not on a later scan, or that first landing would be
        // a hop and the next a jump out of nowhere).
        PlayerController leader = null;
        foreach (var d in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            if (d != partner && d != null && !d.HasFallen && (leader == null || (int)s_cleanLandings.GetValue(d) > (int)s_cleanLandings.GetValue(leader))) leader = d;
        Tune(partner);
        if (leader != null)
        {
            s_cleanLandings.SetValue(partner, s_cleanLandings.GetValue(leader));
            partner.maxBounceSpeed = leader.maxBounceSpeed;
            partner.bounceSpeedPerLanding = leader.bounceSpeedPerLanding;
        }
        _helpLeft[partner] = newDogHelpLaunches;
        float targetY = _panTop + Mathf.Max(partnerSpawnMinMeters, (apex - _panTop) * partnerSpawnArcFraction);
        float shift = targetY - partner.ReferenceY;
        partner.PlayerRoot.position += new Vector3(0f, shift, 0f);
        var prb = partner.GetComponent<Rigidbody2D>();
        if (prb != null) { prb.position += new Vector2(0f, shift); prb.linearVelocity = Vector2.zero; }
    }

    TextMeshPro Popup(string text, float y, float size = 12f, float hold = 0.8f, bool onScreen = false, float screenY = 0.25f, bool slam = false)
    {
        var go = new GameObject("Ceiling Popup");
        // UI layer: sized for the far-off game camera, it would be a wall of
        // letters in the pan windows (PanLenses), which skip that layer.
        go.layer = 5;
        go.transform.position = new Vector3(_bottomPan.transform.position.x, y, -3f);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 0.79f, 0.24f);
        tmp.fontStyle = FontStyles.Bold;
        tmp.fontMaterial.EnableKeyword("OUTLINE_ON");
        tmp.outlineWidth = 0.3f;
        tmp.outlineColor = new Color32(40, 0, 90, 255);
        tmp.sortingOrder = 200;
        StartCoroutine(PopupLife(go.transform, tmp, hold, onScreen, screenY, slam));
        return tmp;
    }

    IEnumerator PopupLife(Transform t, TextMeshPro tmp, float hold, bool onScreen, float screenY, bool slam)
    {
        float life = 0f;
        while (life < hold + 0.3f && t != null)
        {
            life += Time.unscaledDeltaTime;
            // A slam drops in from big and squashes once; a plain popup grows past its size and settles.
            float pop = slam
                ? life < 0.12f ? Mathf.Lerp(3f, 1f, life / 0.12f) : 1f - 0.12f * Mathf.Sin(Mathf.Clamp01((life - 0.12f) / 0.12f) * Mathf.PI)
                : life < 0.12f ? Mathf.Lerp(0.5f, 1.25f, life / 0.12f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((life - 0.12f) / 0.15f));
            var cam = Camera.main;
            float ortho = cam != null ? cam.orthographicSize : 12f;
            // Never wider than the screen: a long word at full size ran off both edges.
            float fit = cam != null && tmp.preferredWidth > 0f ? 0.85f * 2f * ortho * cam.aspect / tmp.preferredWidth : float.MaxValue;
            float s = pop * Mathf.Min(ortho / 12f, fit);
            t.localScale = new Vector3(s, s, 1f);
            if (onScreen && cam != null)
                t.position = new Vector3(cam.transform.position.x, cam.transform.position.y + screenY * ortho, t.position.z);
            var c = tmp.color;
            c.a = life < hold ? 1f : 1f - (life - hold) / 0.3f;
            tmp.color = c;
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
    }

    // ── camera ────────────────────────────────────────────────────────────────
    // The game's own camera films everything: the bottom pan pinned to the lower
    // edge, every dog in the frame (the highest one hard, not just the landing
    // one), opening up fast and closing in at leisure, with room above.

    void UpdateCamera()
    {
        bool climbing = _runSeen && _stage < stages.Length;
        bool phase2 = climbing && _stage >= 1;
        CameraHeightZoom.FrameHighestDog = climbing;
        CameraHeightZoom.ContractSpeedOverride = climbing ? climbCameraContractSpeed : 0f;
        CameraHeightZoom.ExpandSpeedOverride = climbing ? (phase2 ? climbCameraExpandSpeedPhase2 : climbCameraExpandSpeed) : 0f;
        CameraHeightZoom.ExtraHeadroom = climbing ? climbCameraHeadroom : 0f;

        float toCeiling = float.PositiveInfinity, toKitchen = float.PositiveInfinity;
        PlayerController nearCeiling = null, nearKitchen = null;
        if (climbing)
            foreach (var dog in _dogs)
            {
                float s = SecondsToCeiling(dog);
                if (s < toCeiling) { toCeiling = s; nearCeiling = dog; }
                if (!phase2) continue;
                s = SecondsToKitchen(dog);
                if (s < toKitchen) { toKitchen = s; nearKitchen = dog; }
            }

        // Phase 1: the top pan comes into view while a dog is on his way up to it;
        // once he is knocked back down the claim lapses and the frame closes in at
        // leisure. Phase 2 has the landing camera or the split for that.
        CameraHeightZoom.RevealTopY = climbing && !phase2 && panRevealSeconds > 0f && toCeiling <= panRevealSeconds
            ? ContactY + panRevealRoom
            : float.NegativeInfinity;

        // Phase 2, split stages: once a dog is on his way to the ceiling pan the
        // screen splits and stays split until the ceiling breaks.
        if (!phase2) _splitArmed = false;
        else if (_mode == TwoPanMode.SplitStages && toCeiling <= splitEngageSeconds) _splitArmed = true;
        SplitWanted = phase2 && _mode == TwoPanMode.SplitStages && _splitArmed;

        UpdateLandingCamera(phase2 && _mode == TwoPanMode.LandingCamera, toCeiling, toKitchen, nearCeiling, nearKitchen);

    }

    // ── slow motion, per dog ─────────────────────────────────────────────────
    // Only the dog about to reach a pan slows down; the other one flies on at
    // full speed. His own clock is slowed by f: velocity ×f, gravity ×f², spin ×f
    // (PlayerController.LocalTimeScale). It holds until the contact, where his
    // clock is set back before the hit or the bounce is worked out, so neither
    // the knock-down nor the next launch loses any energy to it.
    readonly Dictionary<PlayerController, float> _slowed = new Dictionary<PlayerController, float>();

    void UpdateSlowMo()
    {
        bool climbing = _runSeen && _stage < stages.Length;
        bool phase2 = climbing && _stage >= 1;
        float scale = phase2 ? slowMoScalePhase2 : slowMoScale;
        float secs = phase2 ? slowMoSecondsPhase2 : slowMoSeconds;
        foreach (var dog in _dogs)
        {
            if (dog == null) continue;
            bool on = _slowed.ContainsKey(dog);
            if (!climbing || dog.HasFallen || scale >= 1f) { if (on) Unslow(dog, true); continue; }
            float toC = SecondsToCeiling(dog);
            float toK = phase2 ? SecondsToKitchen(dog) : float.PositiveInfinity;
            if (on)
            {
                // still heading for the pan: stay slow until the contact releases him
                if (float.IsPositiveInfinity(toC) && float.IsPositiveInfinity(toK)) Unslow(dog, true);
            }
            else if (Mathf.Min(toC, toK) <= secs) Slow(dog, scale);
        }
    }

    void Slow(PlayerController dog, float f)
    {
        var rb = dog.GetComponent<Rigidbody2D>();
        if (rb == null) return;
        _slowed[dog] = f;
        rb.linearVelocity *= f;
        rb.angularVelocity *= f;
        dog.ApplyGravityScaleMultiplier(f * f);
        dog.LocalTimeScale = f;
    }

    void Unslow(PlayerController dog, bool restoreVelocity)
    {
        if (dog == null || !_slowed.TryGetValue(dog, out float f)) return;
        _slowed.Remove(dog);
        dog.ApplyGravityScaleMultiplier(1f / (f * f));
        dog.LocalTimeScale = 1f;
        var rb = dog.GetComponent<Rigidbody2D>();
        if (rb == null || !restoreVelocity) return;
        rb.linearVelocity /= f;
        rb.angularVelocity /= f;
    }

    void UnslowAll()
    {
        foreach (var dog in new List<PlayerController>(_slowed.Keys)) Unslow(dog, true);
    }

    // The landing camera (phase 2, mode LandingCamera): the game camera glides
    // onto the pan about to be hit, at the game's own landing zoom, the pan near
    // the far edge and the dog coming in from the other side. It takes the frame
    // over through CameraHeightZoom's override, blended from wherever the camera
    // is, and hands it back a beat after the hit; the zoom carries on from there.
    // The frame never drops the dog it is there for: it rests on the pan at the
    // game's landing zoom, and while he is still farther out than that frame
    // reaches it stays open just far enough to hold him (a little ahead of him,
    // the way the game's own camera leads), closing in as he comes.
    PlayerController _lockDog;
    void UpdateLandingCamera(bool on, float toCeiling, float toKitchen, PlayerController nearCeiling, PlayerController nearKitchen)
    {
        if (!on || _zoom == null || Camera.main == null) { ReleaseLandingCamera(); return; }
        int want = 0;
        if (toCeiling <= landingCamSeconds || toKitchen <= landingCamSeconds) want = toCeiling <= toKitchen ? 1 : 2;
        if (want != 0) { _lockLastWanted = Time.unscaledTime; _lockDog = want == 1 ? nearCeiling : nearKitchen; }
        bool keep = _lockTarget != 0 && Time.unscaledTime - _lockLastWanted <= landingCamHold;
        if (want == 0 && !keep) { ReleaseLandingCamera(); return; }
        if (want != 0 && want != _lockTarget)
        {
            var cam = Camera.main;
            _lockStartCentre = cam.transform.position.y;
            _lockStartOrtho = cam.orthographicSize;
            _lockBlend = 0f;
            _lockTarget = want;
        }
        _lockBlend = Mathf.Min(1f, _lockBlend + Time.unscaledDeltaTime / Mathf.Max(0.01f, landingCamBlend));
        float k = Mathf.SmoothStep(0f, 1f, _lockBlend);
        _zoom.RestingFrame(out float restCentre, out float restOrtho);
        float ortho = landingCamOrtho > 0f ? landingCamOrtho : restOrtho;
        float dogY = _lockDog != null && !_lockDog.HasFallen ? _lockDog.ReferenceY + 0.3f * _lockDog.VerticalVelocity : float.NaN;
        float centre;
        if (_lockTarget == 1)
        {
            float top = ContactY + 2f * ortho * landingCamPanFraction;
            if (!float.IsNaN(dogY)) ortho = Mathf.Max(ortho, (top - (dogY - 3f)) * 0.5f);
            centre = top - ortho;
        }
        else
        {
            float bottom = restCentre - restOrtho;
            if (!float.IsNaN(dogY)) ortho = Mathf.Max(ortho, ((dogY + 3f) - bottom) * 0.5f);
            centre = bottom + ortho;
        }
        CameraHeightZoom.OverrideActive = true;
        CameraHeightZoom.OverrideCentreY = Mathf.Lerp(_lockStartCentre, centre, k);
        CameraHeightZoom.OverrideOrtho = Mathf.Lerp(_lockStartOrtho, ortho, k);
        _lockOn = true;
    }

    void ReleaseLandingCamera()
    {
        if (_lockOn) { CameraHeightZoom.OverrideActive = false; _lockOn = false; }
        _lockTarget = 0;
        _lockDog = null;
    }
}
