#if UNITY_EDITOR
using System.Reflection;
using UnityEngine;

/// <summary>
/// Plays the game for store footage: presses and releases the one button the
/// way a good player would, through the same hold path a real press takes, so
/// partners mirror it and every effect fires as in a real run. Editor only.
/// </summary>
public class CaptureAutopilot : MonoBehaviour
{
    public static CaptureAutopilot Instance { get; private set; }

    [Tooltip("Clean landings before the planned crash; 0 = never crash on purpose.")]
    public int crashAfterLandings;
    [Tooltip("Upper bound of flips per jump; the bot never stops before one flip.")]
    public int maxFlipsPerJump = 6;
    [Tooltip("Seconds after liftoff before the press.")]
    public float pressDelay = 0.12f;
    [Tooltip("Landing angle the release aims for, degrees; a few degrees off reads as 'just made it'.")]
    public float aimAngle;
    [Tooltip("Landings (1 = first after the run starts) that only just make it.")]
    public int[] nearMissLandings = new int[0];
    [Tooltip("Landing angle of a near miss; the game still counts landings up to maxLandingAngle.")]
    public float nearMissAngle = 68f;
    [Tooltip("Landing angle a planned crash aims for; 180 = head first.")]
    public float crashAngle = 180f;
    [Tooltip("Every dog's missed landings count as clean (the game's own ForgiveLandings), to film far into a run.")]
    public bool forgiveLandings;
    public bool verbose;

    [Header("Slow motion")]
    [Tooltip("Time scale while a chosen landing comes in.")]
    public float slowMoScale = 0.3f;
    [Tooltip("Landings (1 = first after the run starts) that come in slow.")]
    public int[] slowMoLandings = new int[0];
    public bool slowMoCrash;
    [Tooltip("Slow motion starts this many game seconds before touchdown.")]
    public float slowMoLead = 0.45f;
    [Tooltip("Unscaled seconds the slow motion holds after touchdown.")]
    public float slowMoTail = 0.35f;

    [Header("Close camera")]
    [Tooltip("Orthographic size of the follow camera; 0 leaves the game's own camera alone.")]
    public float cameraOrtho;
    [Tooltip("Height of the dog in the frame, as a fraction from the bottom.")]
    [Range(0.1f, 0.9f)] public float cameraDogFraction = 0.42f;
    public float cameraFollowSpeed = 12f;
    [Tooltip("Orthographic size while the dog is high up; 0 keeps the close size everywhere.")]
    public float cameraOrthoWide;
    [Tooltip("Height above the pan (m) below which the camera is fully close, and above which it is fully wide.")]
    public float cameraCloseHeight = 2.5f, cameraWideHeight = 14f;
    [Tooltip("How fast the zoom follows, per second. Slow, so the push-in on a landing reads as a camera move.")]
    public float cameraZoomSpeed = 2.5f;

    static readonly FieldInfo s_flipHeld = typeof(PlayerController).GetField("_flipHeld", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo s_flipHoldTime = typeof(PlayerController).GetField("_flipHoldTime", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo s_lastFlipSpeed = typeof(PlayerController).GetField("_lastFlipSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo s_playSurface = typeof(PlayerController).GetField("playSurfaceCollider", BindingFlags.Instance | BindingFlags.NonPublic);

    PlayerController _dog;
    Rigidbody2D _rb;
    Collider2D _pan;
    bool _held, _wasOnPan = true, _crashJump, _aimedRelease, _slowJump, _slowActive;
    float _aimThisJump;
    bool _ceilingAimed;
    float _slowEndAt = -1f, _camCentre = float.NaN, _camOrtho = float.NaN;
    CameraHeightZoom _camera;
    float _liftoffTime;
    int _landings, _flipsWanted;

    public int Landings => _landings;
    /// <summary>Landings of any dog that only counted because of forgiveLandings.</summary>
    public int Forgiven { get; private set; }
    public bool Holding => _held;

    public static CaptureAutopilot Attach(PlayerController dog)
    {
        if (Instance != null) Destroy(Instance);
        Instance = dog.gameObject.AddComponent<CaptureAutopilot>();
        return Instance;
    }

    void Awake()
    {
        _dog = GetComponent<PlayerController>();
        _rb = GetComponent<Rigidbody2D>();
        _pan = s_playSurface.GetValue(_dog) as Collider2D;
        _camera = FindAnyObjectByType<CameraHeightZoom>();
        GameplayEventBus.TrampolineLanding += OnLanding;
        CeilingStages.CeilingHit += OnCeilingHit;
    }

    // Knocked back down from a ceiling pan: the way down is a fresh jump to aim.
    void OnCeilingHit(PlayerController dog, bool clean)
    {
        if (dog != _dog) return;
        _aimedRelease = false;
        _ceilingAimed = false;
    }

    void OnDestroy()
    {
        GameplayEventBus.TrampolineLanding -= OnLanding;
        CeilingStages.CeilingHit -= OnCeilingHit;
        if (cameraOrtho > 0f) CameraHeightZoom.OverrideActive = false;
        if (_slowActive && Mathf.Approximately(Time.timeScale, slowMoScale)) Time.timeScale = 1f;
        if (Instance == this) Instance = null;
    }

    void OnLanding(TrampolineLandingInfo info)
    {
        if (forgiveLandings && info.Dog != null
            && Mathf.Abs(info.LandingAngleDegreesFromUpright) > info.Dog.maxLandingAngle)
        {
            Forgiven++;
            if (verbose) Debug.Log($"[Autopilot] forgiven {info.Dog.name} angle={info.LandingAngleDegreesFromUpright:F0} t={Time.time:F1}");
        }
        if (info.Dog != null && PlayerPrefs.GetInt("AutopilotLogLandings", 0) == 1)
            Debug.Log($"[AutopilotLanding] dog={info.Dog.PlayerRoot.name} flips={info.CompletedFullFlips} jump={info.JumpHeight:F1} angle={info.LandingAngleDegreesFromUpright:F0} held={_held} t={Time.time:F1}");
        if (info.Dog != _dog) return;
        if (verbose)
            Debug.Log($"[Autopilot] landing clean={info.WasCleanLanding} angle={info.LandingAngleDegreesFromUpright:F0} flips={info.CompletedFullFlips} jump={info.JumpHeight:F1} t={Time.time:F1} y={info.WorldPosition.y:F0}");
        if (_slowActive) _slowEndAt = Time.unscaledTime + slowMoTail;
        if (!info.WasCleanLanding) return;
        _landings++;
    }

    void Update()
    {
        // The game freezes time itself on game over; only undo our own slow motion.
        if (_slowActive && _slowEndAt >= 0f && Time.unscaledTime >= _slowEndAt)
        {
            if (Mathf.Approximately(Time.timeScale, slowMoScale)) Time.timeScale = 1f;
            _slowActive = false;
            _slowEndAt = -1f;
        }
        FollowCamera();
    }

    /// <summary>
    /// Holds a tight frame on the dog through the camera's own override (the one the
    /// opening fly-in uses), so the close-up is rendered natively, not cropped later.
    /// </summary>
    void FollowCamera()
    {
        if (cameraOrtho <= 0f || _camera == null || !CrazyPanDogUIController.GameStarted) return;
        // The opening (the gull drops the dog) runs its own fly-in camera; take over after it lands.
        if (_landings < 1 || _dog.ScriptedMotion) return;

        float wide = cameraOrthoWide > 0f ? cameraOrthoWide : cameraOrtho;
        float k = Mathf.InverseLerp(cameraCloseHeight, cameraWideHeight, _dog.HeightAbovePlaySurface);
        float wantOrtho = Mathf.Lerp(cameraOrtho, wide, k * k * (3f - 2f * k));
        _camOrtho = float.IsNaN(_camOrtho)
            ? CameraHeightZoom.OverrideActive ? CameraHeightZoom.OverrideOrtho : wantOrtho
            : Mathf.Lerp(_camOrtho, wantOrtho, 1f - Mathf.Exp(-cameraZoomSpeed * Time.deltaTime));
        float ortho = _camOrtho;

        // Lead the dog a little along its fall, or a fast drop leaves the frame behind it.
        float dogY = _dog.GetComponent<Collider2D>().bounds.center.y + Mathf.Min(0f, _rb.linearVelocity.y) * 0.12f;
        float target = dogY + (0.5f - cameraDogFraction) * 2f * ortho;
        target = Mathf.Max(target, _camera.FrameCentreFor(ortho));
        _camCentre = float.IsNaN(_camCentre)
            ? target
            : Mathf.Lerp(_camCentre, target, 1f - Mathf.Exp(-cameraFollowSpeed * Time.deltaTime));
        CameraHeightZoom.OverrideActive = true;
        CameraHeightZoom.OverrideOrtho = ortho;
        CameraHeightZoom.OverrideCentreY = _camCentre;
    }

    void StartSlowMo()
    {
        if (_slowActive || slowMoScale <= 0f || slowMoScale >= 1f) return;
        _slowActive = true;
        _slowEndAt = -1f;
        Time.timeScale = slowMoScale;
    }

    void FixedUpdate()
    {
        if (forgiveLandings) ForgiveAll();
        if (!CrazyPanDogUIController.GameStarted || _dog.HasFallen || CrazyPanDogUIController.InputBlocked)
        {
            if (_held) Release();
            return;
        }

        if (PlayGuide()) return;

        bool onPan = _dog.IsOnTrampoline;
        if (_slowJump && !onPan && _rb.linearVelocity.y < 0f && TimeToLand() < slowMoLead) StartSlowMo();
        if (_wasOnPan && !onPan) OnLiftoff();
        _wasOnPan = onPan;
        if (GuardPartner(onPan)) return;
        if (onPan) { if (_held) Release(); return; }

        if (!_crashJump && AimForCeiling()) return;

        if (!_held)
        {
            bool firstPress = Time.time - _liftoffTime >= pressDelay && _dog.CurrentAirborneFlips == 0 && _rb.linearVelocity.y > 0f;
            // Something (an overlay) let go mid-air: press again so the landing can still be aimed.
            // Also covers a short hop where the first press came too late and the dog tips over on its own.
            bool recover = !_crashJump && !_aimedRelease && TimeToLand() > 0.15f && Mathf.Abs(PredictedLandingAngle()) > 20f;
            if (firstPress || recover)
            {
                if (verbose && recover && !firstPress)
                    Debug.Log($"[Autopilot] recover press angle={Angle():F0} predicted={PredictedLandingAngle():F0} ttl={TimeToLand():F2} vy={_rb.linearVelocity.y:F1}");
                Press();
            }
            return;
        }

        if (_crashJump)
        {
            // Let go on the way down so the dog lands at crashAngle (head first by default).
            float ttlCrash = TimeToLand();
            bool atCrash = Mathf.Abs(Mathf.DeltaAngle(PredictedLandingAngle(), crashAngle)) < 12f;
            if (_rb.linearVelocity.y < 0f && ((ttlCrash < 0.5f && atCrash) || ttlCrash < 0.06f))
                Release();
            return;
        }

        float speed = Mathf.Max(90f, (float)s_lastFlipSpeed.GetValue(_dog)) * _dog.LocalTimeScale;
        float ttl = TimeToLand();
        float predicted = PredictedLandingAngle();
        // Spinning is positive rotation, so the dog reaches aimAngle from below.
        bool atAim = predicted >= _aimThisJump - 2f && predicted <= _aimThisJump + speed * Time.fixedDeltaTime + 2f;
        if (verbose && ttl < 1.2f && _rb.linearVelocity.y < 0f)
            Debug.Log($"[Autopilot] aim angle={Angle():F0} predicted={predicted:F0} ttl={ttl:F2} atAim={atAim} vy={_rb.linearVelocity.y:F1}");
        // Last resort right before touchdown: a tilted landing still counts up to maxLandingAngle.
        if (!atAim && ttl < 0.1f && Mathf.Abs(Mathf.DeltaAngle(_aimThisJump, predicted)) < 50f)
        {
            _aimedRelease = true;
            Release();
            return;
        }
        if (!atAim) return;

        bool enoughFlips = _dog.CurrentAirborneFlips >= _flipsWanted && ttl < 0.9f;
        // Apex hang and the pan's own motion make ttl a rough guess, so give up a flip
        // early rather than risk the next upright pass coming after touchdown.
        bool noTimeForAnother = ttl < 360f / speed + 0.45f;
        if (enoughFlips || noTimeForAnother)
        {
            _aimedRelease = true;
            Release();
        }
    }

    /// <summary>
    /// The button spins every dog at once, so a partner coming down first gets
    /// the landing aimed for it, the way a player watches whichever dog is next.
    /// Returns true while it is handling that partner's touchdown.
    /// </summary>
    bool GuardPartner(bool primaryOnPan)
    {
        if (_crashJump) return false;
        var p = NextPartnerToLand(out float pttl);
        if (p == null) return false;
        float speed = Mathf.Max(90f, (float)s_lastFlipSpeed.GetValue(p)) * p.LocalTimeScale;
        float flipTime = 360f / speed + 0.45f;
        // Wide enough to fit a whole flip: a partner that only ever gets its
        // landing straightened bounces with zero flips and sinks to the pan.
        if (pttl > Mathf.Max(1f, flipTime + 0.2f)) return false;
        // The leader needs time after this touchdown to aim its own; when it
        // comes down first or right after, its aim decides.
        if (!primaryOnPan && TimeToLand(_dog) < pttl + 1.2f) return false;

        float predicted = PredictedLandingAngle(p, pttl);
        if (!_held)
        {
            bool tilted = Mathf.Abs(predicted) > 20f && pttl > 0.15f;
            bool flipFits = p.CurrentAirborneFlips == 0 && pttl > flipTime;
            if (tilted || flipFits) Press();
            return true;
        }
        bool atAim = predicted >= aimAngle - 2f && predicted <= aimAngle + speed * Time.fixedDeltaTime + 2f;
        bool flipped = p.CurrentAirborneFlips >= 1 || pttl < flipTime;
        bool lastChance = pttl < 0.1f && Mathf.Abs(Mathf.DeltaAngle(aimAngle, predicted)) < 50f;
        if ((atAim && flipped) || lastChance)
        {
            if (verbose) Debug.Log($"[Autopilot] partner release {p.name} predicted={predicted:F0} ttl={pttl:F2}");
            Release();
        }
        return true;
    }

    MultiPlayerJuggleController _juggle;

    void ForgiveAll()
    {
        _dog.ForgiveLandings = true;
        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        if (_juggle == null) return;
        var partners = _juggle.Partners;
        for (int i = 0; i < partners.Count; i++)
            if (partners[i] != null) partners[i].ForgiveLandings = true;
    }

    PlayerController NextPartnerToLand(out float ttl)
    {
        ttl = float.PositiveInfinity;
        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        if (_juggle == null) return null;
        PlayerController best = null;
        var partners = _juggle.Partners;
        for (int i = 0; i < partners.Count; i++)
        {
            var d = partners[i];
            if (d == null || d.HasFallen || d.IsOnTrampoline) continue;
            var rb = d.GetComponent<Rigidbody2D>();
            if (rb == null) continue;
            float t = TimeToLand(d);
            if (t < ttl) { ttl = t; best = d; }
        }
        return best;
    }

    /// <summary>
    /// In the ceiling-pan variant: on a jump that reaches the hanging pan, arrive
    /// upside down (butt up). Returns true while it is handling the jump.
    /// </summary>
    bool AimForCeiling()
    {
        var stages = CeilingStages.Instance;
        if (stages == null || float.IsInfinity(stages.ContactY)) return false;
        float vy = _rb.linearVelocity.y;
        if (vy <= 0f) return false;
        float g = Mathf.Max(0.01f, -Physics2D.gravity.y * _rb.gravityScale);
        float d = stages.ContactY - _dog.GetComponent<Collider2D>().bounds.max.y;
        if (vy * vy < 2f * g * (d + 0.3f)) return false;
        float tc = (vy - Mathf.Sqrt(Mathf.Max(0f, vy * vy - 2f * g * d))) / g;
        if (_ceilingAimed) return true;
        if (!_held) { Press(); return true; }
        float speed = Mathf.Max(90f, (float)s_lastFlipSpeed.GetValue(_dog)) * _dog.LocalTimeScale;
        float drift = speed * Mathf.Deg2Rad * _dog.releaseAngularMomentumFactor * tc;
        float predicted = Mathf.DeltaAngle(0f, Angle() + drift);
        float off = Mathf.DeltaAngle(180f + aimAngle, predicted);
        bool atAim = off >= -2f && off <= speed * Time.fixedDeltaTime + 2f;
        // Only commit close to the pan: the slow turn after letting go drifts over a long climb.
        if (atAim && tc < 360f / speed + 0.45f)
        {
            _ceilingAimed = true;
            Release();
        }
        return true;
    }

    void OnLiftoff()
    {
        _ceilingAimed = false;
        _liftoffTime = Time.time;
        _aimedRelease = false;
        _crashJump = crashAfterLandings > 0 && _landings >= crashAfterLandings;
        _flipsWanted = Random.Range(1, Mathf.Max(2, maxFlipsPerJump + 1));
        _slowJump = _crashJump ? slowMoCrash : System.Array.IndexOf(slowMoLandings, _landings + 1) >= 0;
        _aimThisJump = System.Array.IndexOf(nearMissLandings, _landings + 1) >= 0 ? nearMissAngle : aimAngle;
    }

    float _guideStart = -1f;

    /// <summary>
    /// The pack guide hangs the dogs in the air, so no landing ever comes to aim for:
    /// spin a moment, let go, then tap on like a player reading the second line.
    /// </summary>
    bool PlayGuide()
    {
        var guide = FindAnyObjectByType<PackGuide>();
        if (guide == null) { _guideStart = -1f; return false; }
        if (_guideStart < 0f) _guideStart = Time.unscaledTime;
        float t = Time.unscaledTime - _guideStart;
        bool hold = t < 1.4f || (t >= 3.4f && t < 3.6f);
        if (hold && !_held) Press();
        else if (!hold && _held) Release();
        return true;
    }

    void Press()
    {
        _held = true;
        s_flipHeld.SetValue(_dog, true);
        s_flipHoldTime.SetValue(_dog, 0f);
        GameplayEventBus.RaiseFlipHoldStarted();
    }

    void Release()
    {
        if (verbose && _held)
            Debug.Log($"[Autopilot] release angle={Angle():F0} ttl={TimeToLand():F2} vy={_rb.linearVelocity.y:F1} flips={_dog.CurrentAirborneFlips} speed={(float)s_lastFlipSpeed.GetValue(_dog):F0}");
        _held = false;
        if (!(bool)s_flipHeld.GetValue(_dog)) return;
        s_flipHeld.SetValue(_dog, false);
        GameplayEventBus.RaiseFlipHoldEnded();
        if (_dog.releaseAngularMomentumFactor > 0f)
            _rb.angularVelocity = (float)s_lastFlipSpeed.GetValue(_dog) * Mathf.Deg2Rad * _dog.releaseAngularMomentumFactor * _dog.LocalTimeScale;
    }

    /// <summary>
    /// After the release the dog keeps turning slowly (release momentum), so aim
    /// at where it will be on touchdown, not where it is now.
    /// </summary>
    float PredictedLandingAngle() => PredictedLandingAngle(_dog, TimeToLand());

    float PredictedLandingAngle(PlayerController dog, float ttl)
    {
        float speed = Mathf.Max(90f, (float)s_lastFlipSpeed.GetValue(dog)) * dog.LocalTimeScale;
        float drift = speed * Mathf.Deg2Rad * dog.releaseAngularMomentumFactor * ttl;
        return Mathf.DeltaAngle(0f, Angle(dog) + drift);
    }

    float Angle() => Angle(_dog);

    static float Angle(PlayerController dog)
    {
        float z = dog.transform.eulerAngles.z;
        return z > 180f ? z - 360f : z;
    }

    float TimeToLand() => TimeToLand(_dog);

    float TimeToLand(PlayerController dog)
    {
        var pan = dog == _dog ? _pan : s_playSurface.GetValue(dog) as Collider2D;
        if (pan == null) return 10f;
        var rb = dog == _dog ? _rb : dog.GetComponent<Rigidbody2D>();
        float h = Mathf.Max(0f, dog.GetComponent<Collider2D>().bounds.min.y - pan.bounds.max.y);
        float vUp = rb.linearVelocity.y;
        float g = Mathf.Max(0.01f, -Physics2D.gravity.y * rb.gravityScale);
        return (vUp + Mathf.Sqrt(vUp * vUp + 2f * g * h)) / g;
    }
}
#endif
