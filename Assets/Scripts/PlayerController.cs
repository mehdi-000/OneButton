using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    [Header("Flip")]
    public float flipSpeedStart = 360f;
    public float flipSpeedMax = 450f;
    public float flipRampSeconds = 1.2f;
    [Range(0f, 1f)]
    public float releaseAngularMomentumFactor = 0.85f;

    [Header("Altitude Spin Boost")]
    public float spinBoostStartHeight = 8f;
    public float spinBoostPerUnit = 25f;
    public float maxSpinBoost = 200f;

    [Header("Bounce")]
    public float bounceBonusPerFlip = 0.18f;
    public int maxFlipsForBonus = 20;
    public float maxBounceSpeed = 38f;
    public float bounceSpeedPerJumpHeight = 0.35f;

    [Tooltip("Multiplier on the square-root height term. Higher = faster late-game climb. Growth stays unbounded, just gentler than linear.")]
    public float sublinearGrowthScale = 8f;

    [Tooltip("Extra bounce speed per clean landing already made this run. Without it the height ceiling is FIXED, not soft: with cap = A + B*sqrt(h) and h = cap^2/2g, the two equations meet at h = A^2/(sqrt(2g) - B)^2 and the run can never pass it. Tying part of the ceiling to landings made instead of height reached removes that fixed point — it cannot feed back into itself, so it raises the ceiling steadily without the runaway that linear height-scaling caused.")]
    public float bounceSpeedPerLanding = 0.5f;

    [Header("Landing")]
    [Range(0f, 90f)]
    public float maxLandingAngle = 25f;
    [Range(0f, 15f)]
    public float perfectLandingAngle = 5f;
    [Tooltip("Degrees inside maxLandingAngle that count as a dramatic close-call save.")]
    [Range(0f, 15f)]
    public float closeCallAngleMargin = 5f;
    public float perfectLandingBounceMultiplier = 1.15f;

    [Header("Apex Hang")]
    public float apexSpeedThreshold = 2.5f;
    [Range(0f, 1f)]
    public float apexGravityScale = 0.18f;
    public float apexHeightScaleMax = 3f;
    public float apexHeightForFullScale = 40f;

    [Header("Fall Speed")]
    public float maxFallSpeed = 30f;

    [Header("Movement")]
    public bool freezeHorizontalPosition = true;

    [Header("Altitude Events")]
    [SerializeField] Collider2D playSurfaceCollider;
    [SerializeField] Collider2D playerBodyCollider;

    Rigidbody2D _rb;
    float _defaultGravity;
    InputAction _flipAction;

    bool _flipHeld, _touchAccepted, _fallen, _onTrampoline, _pastApex, _attractFlipHeld;
    bool _externalFlipHeld, _flipInputManaged, _publishesFlipProgress = true;
    float _flipHoldTime, _lastFlipSpeed;
    float _prevRotation, _airSpinDegrees;
    float _baselineY, _peakY;
    bool _highAltActive;
    int _lifetimeFlips;
    int _cleanLandingsThisRun;
    Vector3 _spawnLocalPosition;

    public int LastLandingFlips { get; private set; }
    public float LandingAngleDegreesFromUpright => AngleFromUpright();
    public bool IsLandingAngleSafe => Mathf.Abs(LandingAngleDegreesFromUpright) <= maxLandingAngle;
    public bool IsOnTrampoline => _onTrampoline;
    public bool AttractMode { get; set; }
    /// <summary>The guided first jump: a bad landing stands the dog up instead of ending the run.</summary>
    public bool ForgiveLandings { get; set; }

    /// <summary>
    /// Moved by a cutscene (the opening fall): its turning is not spinning,
    /// so it counts no flips and plays no flip sounds.
    /// </summary>
    public bool ScriptedMotion { get; set; }
    public bool HasFallen => _fallen;
    public bool IsFlipHeld => _flipHeld && !_fallen;
    public float FlipHoldTime => _flipHoldTime;
    public float HeightAbovePlaySurface { get; private set; }

    /// <summary>Body centre, unmoved by the spin — the pivot orbits it while he turns.</summary>
    public float ReferenceY => CurrentReferenceY();

    /// <summary>Current vertical speed — the camera leads the landing dog by this.</summary>
    public float VerticalVelocity => _rb != null ? _rb.linearVelocity.y : 0f;

    /// <summary>Live airborne flip count of THIS dog (partners track their own spin).</summary>
    public int CurrentAirborneFlips => Mathf.FloorToInt(_airSpinDegrees / 330f);

    /// <summary>Progress toward this dog's next full flip, 0..1 — drives the ring dots on its combo bubble.</summary>
    public float CurrentFlipProgress =>
        !_onTrampoline && !_fallen ? Mathf.Repeat(_airSpinDegrees, 330f) / 330f : 0f;
    public Transform PlayerRoot => transform.parent != null ? transform.parent : transform;

    /// <summary>
    /// Render layer every dog lives on. The close-up cameras cull to exactly
    /// this layer, so the lens bubbles show the dog on clean glass instead of
    /// whatever scenery happens to sit behind it — which is also what kept the
    /// fused bubble's bands from ever matching each other. Physics is
    /// unaffected: the 2D collision matrix has every pair enabled.
    /// </summary>
    public const int DogRenderLayer = 8;

    void ApplyDogRenderLayer()
    {
        var root = PlayerRoot;
        var all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            all[i].gameObject.layer = DogRenderLayer;
    }

    /// <summary>
    /// Scales the cached base gravity. Awake() already captured the rigidbody's
    /// gravityScale, and the flip logic rewrites gravityScale from that cache every
    /// frame, so partners must go through here instead of touching the rigidbody.
    /// </summary>
    /// <summary>
    /// This dog's own clock (the ceiling variant slows only the dog at a pan):
    /// scales the held spin. Velocity and gravity are scaled by whoever sets it.
    /// 1 everywhere else.
    /// </summary>
    public float LocalTimeScale = 1f;

    public void ApplyGravityScaleMultiplier(float multiplier)
    {
        _defaultGravity *= multiplier;
        if (_rb != null)
            _rb.gravityScale = _defaultGravity;
    }

    public void SetFlipInputManaged(bool managed)
    {
        _flipInputManaged = managed;
        if (!managed)
        {
            if (isActiveAndEnabled)
                _flipAction.Enable();
            return;
        }

        if (_flipHeld)
        {
            _flipHeld = false;
            _touchAccepted = false;
            GameplayEventBus.RaiseFlipHoldEnded();
        }

        _flipAction.Disable();
    }

    public void SetPublishesFlipProgress(bool publishes) =>
        _publishesFlipProgress = publishes;

    public void SetExternalFlipHeld(bool held, float holdTime = -1f)
    {
        if (_fallen || AttractMode) return;

        if (held)
        {
            _externalFlipHeld = true;
            _flipHoldTime = holdTime >= 0f ? holdTime : 0f;
        }
        else if (_externalFlipHeld)
        {
            _externalFlipHeld = false;
            if (releaseAngularMomentumFactor > 0f)
                _rb.angularVelocity = _lastFlipSpeed * Mathf.Deg2Rad * releaseAngularMomentumFactor * LocalTimeScale;
        }
    }

    public void SetAttractFlipHeld(bool held)
    {
        if (_fallen) return;
        _attractFlipHeld = held && AttractMode;
        if (held)
            _flipHoldTime = 0f;
    }

    public void RecenterToSpawn()
    {
        if (_rb == null) return;
        var lp = transform.localPosition;
        transform.localPosition = new Vector3(_spawnLocalPosition.x, lp.y, lp.z);
        _rb.position = transform.position;
        _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
    }

    /// <summary>Moves the spot the dog is recentred to (the opening leaves him under the logo's dog).</summary>
    public void SetSpawnX(float worldX)
    {
        var parent = transform.parent;
        _spawnLocalPosition.x = parent != null ? parent.InverseTransformPoint(new Vector3(worldX, 0f, 0f)).x : worldX;
    }

    public void ResetSessionScores()
    {
        _airSpinDegrees = 0f;
        _lifetimeFlips = 0;
        _cleanLandingsThisRun = 0;
        GameplayEventBus.RaiseTotalLifetimeFlips(0);
    }

    void Awake()
    {
        ApplyDogRenderLayer();
        _rb = GetComponent<Rigidbody2D>();
        // At the fall-speed cap the dog moves about a unit per physics step;
        // discrete detection let it tunnel through the pan and fall forever.
        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        KitchenFloor.Ensure(playSurfaceCollider);
        _defaultGravity = _rb.gravityScale;
        _spawnLocalPosition = transform.localPosition;

        if (freezeHorizontalPosition)
            _rb.constraints |= RigidbodyConstraints2D.FreezePositionX;

        _prevRotation = _rb.rotation;
        if (playerBodyCollider == null)
            playerBodyCollider = GetComponent<Collider2D>();
        _baselineY = _peakY = CurrentReferenceY();

        _flipAction = new InputAction("Flip", InputActionType.Button, "<Keyboard>/space");
        _flipAction.AddBinding("<Keyboard>/enter");
        _flipAction.AddBinding("<Pointer>/press");
    }

    void OnEnable()
    {
        _flipAction.started += OnFlipDown;
        _flipAction.canceled += OnFlipUp;
        _flipAction.Enable();
    }

    void OnDisable()
    {
        _flipAction.started -= OnFlipDown;
        _flipAction.canceled -= OnFlipUp;
        _flipAction.Disable();
    }

    void FixedUpdate()
    {
        PublishAltitude();
        if (_fallen) return;
        if (FellThroughSurface()) return;

        if (_flipHeld || _attractFlipHeld || _externalFlipHeld)
        {
            _flipHoldTime += Time.fixedDeltaTime * LocalTimeScale;
            float t = flipRampSeconds > 0f ? Mathf.Clamp01(_flipHoldTime / flipRampSeconds) : 1f;
            t = t * t * (3f - 2f * t);

            float height = Mathf.Max(0f, CurrentReferenceY() - _baselineY);
            float boost = height > spinBoostStartHeight
                ? Mathf.Min((height - spinBoostStartHeight) * spinBoostPerUnit, maxSpinBoost)
                : 0f;

            _lastFlipSpeed = Mathf.Lerp(flipSpeedStart, flipSpeedMax + boost, t);
            _rb.MoveRotation(_rb.rotation + _lastFlipSpeed * Time.fixedDeltaTime * LocalTimeScale);
            _rb.angularVelocity = 0f;
        }

        if (!_onTrampoline)
        {
            if (!ScriptedMotion)
                _airSpinDegrees += Mathf.Abs(Mathf.DeltaAngle(_prevRotation, _rb.rotation));
            float currentY = CurrentReferenceY();
            if (currentY > _peakY) _peakY = currentY;

            if (!_pastApex && _rb.linearVelocity.y < 0f)
            {
                _pastApex = true;
                GameplayEventBus.RaiseApexReached();
            }

            UpdateHighAltitude();
        }

        ApplyApexHang();

        if (_rb.linearVelocity.y < -maxFallSpeed)
            _rb.linearVelocity = new Vector2(_rb.linearVelocity.x, -maxFallSpeed);

        _prevRotation = _rb.rotation;
    }

    void LateUpdate()
    {
        bool airborne = !_onTrampoline && !_fallen;
        int flips = airborne ? Mathf.FloorToInt(_airSpinDegrees / 330f) : 0;
        float progress = airborne ? Mathf.Repeat(_airSpinDegrees, 330f) / 330f : 0f;

        if (_publishesFlipProgress)
        {
            GameplayEventBus.RaiseAirborneFlipProgress(new AirborneFlipProgressInfo
            {
                IsAirborne = airborne,
                VisibleFullFlipCount = flips,
                ProgressTowardNextFlip = Mathf.Clamp01(progress),
            });
        }
    }

    void ApplyApexHang()
    {
        // A scripted fall (the opening) sets its own gravity and must not hang at its start.
        if (ScriptedMotion) return;
        if (_onTrampoline || _fallen)
        {
            _rb.gravityScale = _defaultGravity;
            return;
        }

        float absVy = Mathf.Abs(_rb.linearVelocity.y);
        if (absVy < apexSpeedThreshold)
        {
            float heightFactor = apexHeightForFullScale > 0f
                ? Mathf.Clamp01((_peakY - _baselineY) / apexHeightForFullScale)
                : 0f;
            float scaledThreshold = apexSpeedThreshold * Mathf.Lerp(1f, apexHeightScaleMax, heightFactor);

            float t = 1f - absVy / scaledThreshold;
            _rb.gravityScale = Mathf.Lerp(_defaultGravity, _defaultGravity * apexGravityScale, Mathf.Clamp01(t));
        }
        else
        {
            _rb.gravityScale = _defaultGravity;
        }
    }

    void PublishAltitude()
    {
        if (_fallen || playSurfaceCollider == null)
        {
            HeightAbovePlaySurface = 0f;
            if (!GameplayEventBus.PartnersActive)
                GameplayEventBus.SetHeightAbovePlaySurface(0f);
            return;
        }

        HeightAbovePlaySurface = Mathf.Max(0f,
            CurrentReferenceY() - playSurfaceCollider.bounds.max.y);

        if (!GameplayEventBus.PartnersActive)
            GameplayEventBus.SetHeightAbovePlaySurface(HeightAbovePlaySurface);
    }

    void UpdateHighAltitude()
    {
        if (_fallen) { ClearHighAlt(); return; }
        bool high = CurrentReferenceY() >= GameplayEventBus.HighAltitudeThresholdWorldY;
        if (high == _highAltActive) return;
        _highAltActive = high;
        if (high) GameplayEventBus.RaiseEnteredHighAir();
        else GameplayEventBus.RaiseExitedHighAir();
    }

    float CurrentReferenceY()
    {
        // Use body center so player rotation does not affect perceived altitude.
        return playerBodyCollider != null ? playerBodyCollider.bounds.center.y : _rb.position.y;
    }

    void ClearHighAlt()
    {
        if (!_highAltActive) return;
        _highAltActive = false;
        GameplayEventBus.RaiseExitedHighAir();
    }

    /// <summary>
    /// The title-screen tap that starts the game is rejected by OnFlipDown
    /// (GameStarted is still false when the action fires), so a player who taps
    /// and KEEPS holding never starts spinning. Called by the UI controller right
    /// after the game starts to adopt that still-held press as a flip hold.
    /// </summary>
    public void AcceptPendingTouchHold()
    {
        if (_flipInputManaged || _fallen || _flipHeld) return;
        var pointer = Pointer.current;
        if (pointer == null || !pointer.press.isPressed) return;

        _touchAccepted = true;
        _flipHeld = true;
        _flipHoldTime = 0f;
        GameplayEventBus.RaiseFlipHoldStarted();
    }

    void OnFlipDown(InputAction.CallbackContext ctx)
    {
        if (_flipInputManaged || _fallen || CrazyPanDogUIController.InputBlocked) return;

        if (ctx.control?.device is Pointer)
        {
            // Touch only active during gameplay; start-screen touch is handled by UIController.
            if (!CrazyPanDogUIController.GameStarted) { _touchAccepted = false; return; }
            _touchAccepted = true;
        }

        _flipHeld = true;
        _flipHoldTime = 0f;
        GameplayEventBus.RaiseFlipHoldStarted();
    }

    void OnFlipUp(InputAction.CallbackContext ctx)
    {
        if (_flipInputManaged) return;
        if (ctx.control?.device is Pointer && !_touchAccepted) return;
        bool wasFlipping = _flipHeld && !_fallen;
        _flipHeld = false;
        _touchAccepted = false;
        if (wasFlipping)
        {
            GameplayEventBus.RaiseFlipHoldEnded();
            if (releaseAngularMomentumFactor > 0f)
                _rb.angularVelocity = _lastFlipSpeed * Mathf.Deg2Rad * releaseAngularMomentumFactor * LocalTimeScale;
        }
    }

    void OnCollisionEnter2D(Collision2D col)
    {
        if (!_fallen && col.collider.GetComponent<KitchenFloor>() != null) { HitFloor(); return; }
        if (_fallen || col.collider.GetComponent<bounce>() == null) return;
        _onTrampoline = true;
        ClearHighAlt();
    }

    void OnCollisionExit2D(Collision2D col)
    {
        if (col.collider.GetComponent<bounce>() == null) return;
        _onTrampoline = false;
        _pastApex = false;
        _baselineY = _peakY = CurrentReferenceY();
    }

    float AngleFromUpright()
    {
        float z = transform.eulerAngles.z;
        return z > 180f ? z - 360f : z;
    }

    public void HandleTrampolineBounce(float bounceForce)
    {
        if (_fallen) return;

        if (AttractMode)
        {
            // Snap to upright + recenter so the next attract cycle starts from
            // a known pose and the dog never drifts or lands at a fail-angle.
            _rb.SetRotation(0f);
            _rb.angularVelocity = 0f;
            RecenterToSpawn();
        }

        int flips = Mathf.FloorToInt(_airSpinDegrees / 330f);
        float angle = AngleFromUpright();
        float absAngle = Mathf.Abs(angle);
        bool clean = AttractMode || ForgiveLandings || absAngle <= maxLandingAngle;
        if (ForgiveLandings && absAngle > maxLandingAngle)
        {
            // A forgiven miss keeps the sideways drift of the bad contact;
            // without this the guided dog slid off to the left after a miss.
            _rb.SetRotation(0f);
            _rb.angularVelocity = 0f;
            RecenterToSpawn();
        }
        bool perfect = absAngle <= perfectLandingAngle;
        bool closeCall = clean && !AttractMode && !ForgiveLandings
                         && closeCallAngleMargin > 0f
                         && absAngle >= Mathf.Max(perfectLandingAngle, maxLandingAngle - closeCallAngleMargin);

        var landing = new TrampolineLandingInfo
        {
            Dog = this,
            JumpHeight = Mathf.Max(0f, _peakY - _baselineY),
            CompletedFullFlips = flips,
            LandingAngleDegreesFromUpright = angle,
            WasCleanLanding = clean,
            WasPerfectLanding = perfect,
            WasCloseCall = closeCall,
            WorldPosition = transform.position,
            PeakWorldY = _peakY,
        };

        if (!clean)
        {
            GameplayEventBus.RaiseTrampolineLanding(landing);
            FallOff();
            return;
        }

        float multiplier = 1f;
        float velocityCap = maxBounceSpeed;
        if (!AttractMode)
        {
            int capped = Mathf.Min(flips, maxFlipsForBonus);
            multiplier = 1f + capped * bounceBonusPerFlip;
            if (perfect)
                multiplier *= perfectLandingBounceMultiplier;

            // Sub-linear (square-root) growth instead of linear. Linear growth
            // fed back into itself — a higher jump raised the cap, which allowed
            // an even higher jump — and heights ran away into the thousands.
            velocityCap += Mathf.Sqrt(Mathf.Max(0f, landing.JumpHeight))
                           * bounceSpeedPerJumpHeight * sublinearGrowthScale;

            // …but sqrt alone does hard-cap, contrary to what it looks like.
            // Feeding the cap from height means cap and height chase each other
            // to a fixed point and stop there. This second term is fed by
            // LANDINGS instead, which no jump can accelerate, so the ceiling
            // keeps rising for as long as the player keeps landing.
            velocityCap += _cleanLandingsThisRun * bounceSpeedPerLanding;
            _cleanLandingsThisRun++;
        }

        LastLandingFlips = flips;
        _airSpinDegrees = 0f;
        if (CrazyPanDogUIController.GameStarted && !AttractMode)
        {
            _lifetimeFlips += flips;
            GameplayEventBus.RaiseTotalLifetimeFlips(_lifetimeFlips);
        }

        _rb.linearVelocity = new Vector2(_rb.linearVelocity.x, 0f);
        _rb.AddForce(Vector2.up * bounceForce * multiplier, ForceMode2D.Impulse);

        if (_rb.linearVelocity.y > velocityCap)
            _rb.linearVelocity = new Vector2(_rb.linearVelocity.x, velocityCap);
        if (AttractMode)
            _rb.angularVelocity = 0f;

        GameplayEventBus.RaiseTrampolineLanding(landing);
        if (perfect) GameplayEventBus.RaisePerfectLanding();
    }

    /// <summary>
    /// Safety net under the pan: a dog that ends up below it, through the
    /// surface or past its rim, has crashed wherever it is. Without this the
    /// run never ended and the dog fell forever.
    /// </summary>
    bool FellThroughSurface()
    {
        if (playSurfaceCollider == null) return false;
        if (CurrentReferenceY() > playSurfaceCollider.bounds.min.y - 12f) return false;
        if (AttractMode || ForgiveLandings || !CrazyPanDogUIController.GameStarted) { HitFloor(); return true; }

        GameplayEventBus.RaiseTrampolineLanding(new TrampolineLandingInfo
        {
            Dog = this,
            JumpHeight = Mathf.Max(0f, _peakY - _baselineY),
            CompletedFullFlips = Mathf.FloorToInt(_airSpinDegrees / 330f),
            LandingAngleDegreesFromUpright = AngleFromUpright(),
            WasCleanLanding = false,
            WasPerfectLanding = false,
            WorldPosition = transform.position,
            PeakWorldY = _peakY,
        });
        FallOff();
        return true;
    }

    /// <summary>
    /// Missed the pan and splatted on the counter. In a run that is a crash
    /// like any bad landing; on the title screen and during the guided
    /// tutorial the dog is simply put back over the pan to try again.
    /// </summary>
    /// <summary>Set by a mode that puts a dog back over the pan instead of crashing the run; returns true when it did.</summary>
    public static System.Func<PlayerController, bool> OffPanRespawn;

    void HitFloor()
    {
        if (CrazyPanDogUIController.GameStarted && !AttractMode && OffPanRespawn != null && OffPanRespawn(this)) return;
        if (AttractMode || ForgiveLandings || !CrazyPanDogUIController.GameStarted)
        {
            RecenterToSpawn();
            float panTop = playSurfaceCollider != null ? playSurfaceCollider.bounds.max.y : _rb.position.y;
            _rb.position = new Vector2(_rb.position.x, panTop + 6f);
            _rb.linearVelocity = Vector2.zero;
            _rb.angularVelocity = 0f;
            _rb.SetRotation(0f);
            return;
        }

        GameplayEventBus.RaiseTrampolineLanding(new TrampolineLandingInfo
        {
            Dog = this,
            JumpHeight = Mathf.Max(0f, _peakY - _baselineY),
            CompletedFullFlips = Mathf.FloorToInt(_airSpinDegrees / 330f),
            LandingAngleDegreesFromUpright = AngleFromUpright(),
            WasCleanLanding = false,
            WasPerfectLanding = false,
            WorldPosition = transform.position,
            PeakWorldY = _peakY,
        });
        FallOff();
    }

    void FallOff()
    {
        _fallen = true;
        _flipHeld = false;
        _externalFlipHeld = false;
        _touchAccepted = false;
        _airSpinDegrees = 0f;
        ClearHighAlt();

        // Freeze the body at the failure pose so the player can see the bad angle.
        _rb.linearVelocity = Vector2.zero;
        _rb.angularVelocity = 0f;
        _rb.bodyType = RigidbodyType2D.Kinematic;

        if (GameplayEventBus.PartnersActive)
            GameplayEventBus.RaisePlayerFell(this);
        else
            GameplayEventBus.RaiseFallenOffSurface();
    }
}
