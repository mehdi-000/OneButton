using UnityEngine;
using Cinemachine;

/// <summary>
/// Frames the game from the pan upward.
///
/// The rule is deliberately simple, because everything more clever turned out
/// worse: the pan sits at the bottom of the frame for as long as it fits, and
/// the top of
/// the frame reaches the dog that is about to land — the lowest one. That pair
/// is the only thing the player has to judge: how far is the next dog from the
/// pan, and how fast is it closing.
///
/// Dogs higher than that are deliberately NOT forced into frame. Chasing the
/// leader is what made the camera hectic and shrank everything to specks; a dog
/// too high to show is announced by its edge marker instead, which reports both
/// its position and its spin. The frame therefore only widens when the LOWEST
/// dog climbs — that is, when the whole pack is genuinely up high — and it
/// widens slowly.
///
/// One behaviour, two ranges of the same rule. Under the zoom cap the frame
/// grows and the pan stays welded to the bottom edge. At the cap it stops
/// growing and starts TRAVELLING with the landing dog instead, so a run that
/// has climbed past what any zoom level could usefully hold goes up and down
/// rather than in and out. Late in a run — roughly from the fourth dog — that
/// is where it lives.
/// </summary>
public class CameraHeightZoom : MonoBehaviour
{
    [Header("References")]
    [SerializeField] CinemachineVirtualCamera vcam;
    [Tooltip("The pan. Its surface is pinned to the bottom of the frame.")]
    [SerializeField] Transform panTarget;

    [Header("Framing")]
    [SerializeField] float baseOrthoSize = 12.12f;
    [Tooltip("World units of air kept below the pan, so it never sits flush on the screen edge.")]
    [SerializeField] float panBottomPadding = 6f;
    [Tooltip("Pan padding as a fraction of frame HEIGHT — whichever of the two paddings is larger wins. The fixed padding alone shrank to a sliver as the zoom opened (6 units of an 800-unit frame is nothing), which is how the pan ended up glued invisibly to the bottom edge late in a run.")]
    [Range(0f, 0.2f)]
    [SerializeField] float panBottomPaddingFraction = 0.04f;
    [Tooltip("Seconds the framing looks ahead along the landing dog's vertical velocity. Framing on the dog's CURRENT position meant every response started late — the frame began opening when the dog was already near the top, and began riding down when the pan was already needed. Leading the position by a fraction of a second moves the same camera earlier instead of faster.")]
    [SerializeField] float landingLookAheadSeconds = 0.4f;
    [Tooltip("World units of headroom above the dog that is about to land.")]
    [SerializeField] float landingDogHeadroom = 7f;
    [Tooltip("Fraction of the pack's peak altitude folded into the top of the frame. This is the zoom-out: the landing dog alone keeps the frame tight forever, because after every bounce someone is near the pan again. A partial pull toward the peak lets the view open as the run escalates, without ever chasing it all the way and shrinking everything to specks. There used to be a second, wider influence that took over once every dog was airborne, and switching between the two was the reason the camera read as having two moods.")]
    [Range(0f, 1f)]
    [SerializeField] float packAltitudeInfluence = 0.34f;
    [Tooltip("How fast the remembered peak fades once the dogs come down, in fractions per second. Low = the wide view lingers. Tying the frame to the CURRENT highest dog instead made the camera dive back to the pan the moment anyone fell, so the player never got to see how high the pack had actually reached.")]
    [SerializeField] float packPeakDecay = 0.28f;
    [Tooltip("Ceiling on the zoom-out, and the point where the camera changes job: below it the frame grows and the pan stays pinned to the bottom edge; at it the frame stops growing for the rest of the run and starts TRAVELLING with the dog about to land instead. Lower = the switch happens sooner and the run zooms less overall.")]
    [SerializeField] float maxOrthoSize = 260f;
    [Tooltip("Where the dog about to land sits in a TRAVELLING frame, as the fraction of frame height kept above it. 0.5 centres it. The zoom-phase headroom is a small fixed distance, which at the cap would leave the dog pinned to the very top edge with nothing above it.")]
    [Range(0.15f, 0.85f)]
    [SerializeField] float travelDogHeadroomFraction = 0.5f;
    [Tooltip("While travelling, the dog about to land is kept at least this fraction of the frame height above the bottom edge — the camera rides down with it rather than losing it out of the bottom.")]
    [Range(0.05f, 0.6f)]
    [SerializeField] float landingVisibleFraction = 0.35f;

    [Header("Smoothing")]
    [Tooltip("How fast the frame opens up. It must not lose an incoming dog.")]
    [SerializeField] float expandSpeed = 3f;
    [Tooltip("How fast it closes back in. Slower than expanding, so a descending dog does not drag the zoom down on every single bounce — that was what made the camera feel hectic.")]
    [SerializeField] float contractSpeed = 1.2f;
    [Tooltip("Smoothing on the vertical placement of the frame.")]
    [SerializeField] float positionSmoothSpeed = 3f;

    [Header("Landscape (wide screens)")]
    [Tooltip("A wide screen shows no more height than a phone, so the same frame feels cramped: the dog has little air above it and the view opens late. These replace the values above while the screen is wider than tall; portrait is untouched.")]
    [SerializeField] float landscapeBaseOrthoSize = 7f;
    [SerializeField] float landscapeLandingDogHeadroom = 10f;
    [Range(0f, 1f)]
    [SerializeField] float landscapePackAltitudeInfluence = 0.6f;
    [SerializeField] float landscapeExpandSpeed = 2.4f;

    CinemachineTransposer _transposer;

    // Follow offset WITHOUT shake. The shake used to be added straight onto
    // m_FollowOffset while the x/z target was read back from that same field —
    // so every shake displaced the camera sideways permanently and the drift
    // accumulated over a run. Keeping a shake-free base fixes that: x/z now
    // have a stable target to return to.
    Vector3 _baseFollowOffset;
    bool _baseFollowOffsetInitialised;
    CameraAspectFitter _aspectFitter;
    MultiPlayerJuggleController _juggle;
    PlayerController _primary;

    float _ortho = float.NegativeInfinity;
    float _packPeak;

    // Once the frame has opened all the way it stays there for the rest of the
    // run. Zooming back in only to have to zoom straight back out a bounce
    // later is what made the late game feel busy; past this point the camera
    // does exactly one thing — it travels.
    bool _zoomLatched;
    bool _wasLandscape;
    float _shakeStrength;
    float _shakeUntil;

    /// <summary>
    /// Ortho size floor. When a <see cref="CameraAspectFitter"/> is present it supplies an
    /// aspect-corrected value so narrow screens keep the full playfield width in frame.
    /// </summary>
    public float BaseOrthoSize
    {
        get
        {
            float fitted = _aspectFitter != null ? _aspectFitter.EffectiveBaseOrthoSize : baseOrthoSize;
            return ScreenShape.Landscape ? Mathf.Max(fitted, landscapeBaseOrthoSize) : fitted;
        }
    }

    /// <summary>
    /// Half the world width a wide screen may show. The kitchen walls end about 340
    /// units either side of the pan; a phone never sees past 115, a wide screen at the
    /// same zoom would look round their edges.
    /// </summary>
    const float LandscapeMaxHalfWidth = 215f;

    /// <summary>The largest frame that still stays inside the walls on this screen.</summary>
    public static float CapForScreen(float ortho) =>
        ScreenShape.Landscape ? Mathf.Min(ortho, LandscapeMaxHalfWidth / ScreenShape.Aspect) : ortho;

    float MaxOrtho => CapForScreen(maxOrthoSize);
    float Headroom => ScreenShape.Landscape ? landscapeLandingDogHeadroom : landingDogHeadroom;
    float PackInfluence => ScreenShape.Landscape ? landscapePackAltitudeInfluence : packAltitudeInfluence;
    float ExpandSpeed => ScreenShape.Landscape ? landscapeExpandSpeed : expandSpeed;

    public float CurrentOrthoSize => vcam != null ? vcam.m_Lens.OrthographicSize : BaseOrthoSize;

    void Start()
    {
        if (vcam == null) vcam = GetComponent<CinemachineVirtualCamera>();
        if (_aspectFitter == null) _aspectFitter = GetComponent<CameraAspectFitter>();
        if (panTarget == null)
        {
            var tramp = GameObject.Find("trampoline");
            if (tramp != null) panTarget = tramp.transform;
        }

        _transposer = vcam.GetCinemachineComponent<CinemachineTransposer>();
        if (_transposer != null)
        {
            _baseFollowOffset = _transposer.m_FollowOffset;
            _baseFollowOffsetInitialised = true;
        }
        _ortho = BaseOrthoSize;
    }

    // Fly-in override (CameraFlyIn): while set, the frame is placed exactly
    // where the fly-in says, with no smoothing, and the follow logic sleeps.
    public static bool OverrideActive;
    /// <summary>Multiplies whatever zoom the frame has: below 1 punches in (the ceiling breakthrough).</summary>
    public static float Punch = 1f;
    public static float OverrideCentreY;
    public static float OverrideOrtho;
    /// <summary>The fly-in's camera height above the pan, for the space art to fade in by.</summary>
    public static float OverrideAltitude;
    /// <summary>While above zero, used instead of contractSpeed (the opening closes in faster).</summary>
    public static float ContractSpeedOverride;
    /// <summary>While above zero, used instead of ExpandSpeed (the ceiling variant opens up faster).</summary>
    public static float ExpandSpeedOverride;
    /// <summary>Extra world units above the landing dog (the opening keeps the gull above him in frame).</summary>
    public static float ExtraHeadroom;
    /// <summary>While set, the highest dog claims the top of the frame as hard as the landing one (the ceiling variant: one dog at the top pan, one at the bottom, both in view).</summary>
    public static bool FrameHighestDog;
    /// <summary>World Y the top of the frame is pulled up to while set (the ceiling variant shows the top pan as a dog rises toward it). NegativeInfinity = off.</summary>
    public static float RevealTopY = float.NegativeInfinity;
    /// <summary>While above zero, the title frame never closes in tighter than this (set by the opening, dropped when a run starts).</summary>
    public static float MinOrtho;
    /// <summary>Set to jump straight to the wanted frame on the next update, without smoothing (the opening's first frame).</summary>
    public static bool SnapNext;
    float _savedYDamping = -1f;

    public float PanY => panTarget != null ? panTarget.position.y : 0f;

    /// <summary>Centre and size of the normal resting frame on the pan, for the fly-in to land on.</summary>
    public void RestingFrame(out float centreY, out float ortho)
    {
        ortho = BaseOrthoSize;
        float pad = Mathf.Max(panBottomPadding, panBottomPaddingFraction * 2f * ortho);
        centreY = PanY - pad + ortho;
    }

    /// <summary>Centre of a frame of this size with the pan on its bottom edge, as the camera would place it.</summary>
    public float FrameCentreFor(float ortho)
    {
        float pad = Mathf.Max(panBottomPadding, panBottomPaddingFraction * 2f * ortho);
        return PanY - pad + ortho;
    }

    void LateUpdate()
    {
        if (vcam == null || _transposer == null) return;

        if (OverrideActive)
        {
            if (_savedYDamping < 0f) { _savedYDamping = _transposer.m_YDamping; _transposer.m_YDamping = 0f; }
            _ortho = CapForScreen(OverrideOrtho);
            vcam.m_Lens.OrthographicSize = _ortho * Punch;
            if (!_baseFollowOffsetInitialised) { _baseFollowOffset = _transposer.m_FollowOffset; _baseFollowOffsetInitialised = true; }
            _baseFollowOffset.y = OverrideCentreY - FollowAnchorY();
            _transposer.m_FollowOffset = _baseFollowOffset;
            OverrideAltitude = OverrideCentreY - PanY;
            return;
        }
        if (_savedYDamping >= 0f) { _transposer.m_YDamping = _savedYDamping; _savedYDamping = -1f; }

        // A window dragged from tall to wide (or a rotated device) changes the zoom
        // ceiling under a running camera: drop straight inside the new one, and let
        // the latch be earned again against it.
        bool landscape = ScreenShape.Landscape;
        if (landscape != _wasLandscape)
        {
            _wasLandscape = landscape;
            _zoomLatched = false;
        }
        if (!float.IsNegativeInfinity(_ortho)) _ortho = Mathf.Min(_ortho, MaxOrtho);

        float panY = panTarget != null ? panTarget.position.y : 0f;
        // Fraction-based padding reads the previous frame's ortho — the two
        // feed each other, but the fraction is far below 1 so it settles
        // within a couple of smoothed frames.
        float orthoNow = float.IsNegativeInfinity(_ortho) ? BaseOrthoSize : _ortho;
        float pad = Mathf.Max(panBottomPadding, panBottomPaddingFraction * 2f * orthoNow);
        float bottom = panY - pad;

        if (!CrazyPanDogUIController.GameStarted)
        {
            _packPeak = 0f;
            _zoomLatched = false;
        }
        else MinOrtho = 0f;

        // Two claims on the top of the frame, whichever reaches higher:
        // the dog about to land (hard — it must be visible), and a partial pull
        // toward the pack's PEAK (soft — this is the zoom-out as the run
        // escalates). The peak rises at once and fades slowly, so a dog coming
        // down does not immediately drag the view back to the pan with it.
        ResolveDogSpan(panY, out float landingDogY, out float landingVy, out float highestY);

        float packNow = Mathf.Max(0f, highestY - panY);
        _packPeak = packNow > _packPeak
            ? packNow
            : Mathf.Lerp(_packPeak, packNow, 1f - Mathf.Exp(-packPeakDecay * Time.deltaTime));

        // Where the landing dog is ABOUT to be, not where it is — the camera's
        // whole lateness problem, both directions. Never led below the pan:
        // a hard bounce points sharply down for a frame and would otherwise
        // yank the framing under the floor.
        float landingLedY = Mathf.Max(panY, landingDogY + landingVy * landingLookAheadSeconds);

        // The lead belongs to the TRAVELLING camera, where it pulls the frame
        // down in time for a landing. In the early zoom phase it made the
        // frame jump open ahead of a rising dog, and that phase felt better
        // without it (the 2 Sept build) — so it fades in with the cap
        // approach and the zoom phase frames the dog where it actually is.
        float leadInZoom = MaxOrtho > BaseOrthoSize
            ? Mathf.InverseLerp(MaxOrtho * 0.7f, MaxOrtho, orthoNow)
            : 0f;
        float landingLedZoom = Mathf.Max(panY, landingDogY + landingVy * landingLookAheadSeconds * leadInZoom);

        // Rising: the led position opens the frame before the dog gets there.
        // Falling: the max() keeps the actual dog in charge, so the zoom target
        // never drops a dog that is still on screen.
        float landingTop = Mathf.Max(landingDogY, landingLedZoom) + Headroom + ExtraHeadroom;
        float top = Mathf.Max(landingTop, panY + _packPeak * PackInfluence);
        if (FrameHighestDog) top = Mathf.Max(top, highestY + Headroom + ExtraHeadroom);
        if (!float.IsNegativeInfinity(RevealTopY)) top = Mathf.Max(top, RevealTopY);

        float wanted = Mathf.Clamp((top - bottom) * 0.5f, BaseOrthoSize, MaxOrtho);
        if (MinOrtho > 0f) wanted = Mathf.Max(wanted, CapForScreen(MinOrtho));

        if (_zoomLatched) wanted = MaxOrtho;
        else if (wanted >= MaxOrtho - 0.01f) _zoomLatched = true;

        if (float.IsNegativeInfinity(_ortho) || SnapNext) _ortho = wanted;
        float speed = wanted > _ortho ? (ExpandSpeedOverride > 0f ? ExpandSpeedOverride : ExpandSpeed)
            : ContractSpeedOverride > 0f ? ContractSpeedOverride : contractSpeed;
        _ortho = Mathf.Lerp(_ortho, wanted, 1f - Mathf.Exp(-speed * Time.deltaTime));

        vcam.m_Lens.OrthographicSize = _ortho * Punch;

        if (!_baseFollowOffsetInitialised)
        {
            _baseFollowOffset = _transposer.m_FollowOffset;
            _baseFollowOffsetInitialised = true;
        }

        // Below the zoom cap the pan is pinned to the bottom edge and the frame
        // grows upward only — zooming is the whole story, and a dog that
        // outruns the (deliberately unhurried) zoom is reported by its edge
        // marker until the frame catches up. Past the cap the frame cannot grow
        // any further, so it lifts off the pan and travels instead, by exactly
        // as much as it takes to hold the dog about to land and not one unit
        // more. That dog coming back down takes the rise to zero on its own,
        // which is what puts the pan back on screen.
        //
        // Measured against MaxOrtho rather than the live _ortho on purpose:
        // against the live value the frame also slid upward during every
        // ordinary zoom transient, which put a pan on top of every zoom.
        //
        // Nothing here needs to know whether the zoom has latched. Both terms
        // are continuous in _ortho, so the camera slides into travelling and
        // back out of it without a seam.
        // How far into the cap the zoom already is. The travel framing is faded
        // in against this rather than switched on, so the frame can never start
        // sliding while an ordinary zoom is still doing the work — a pan on top
        // of a zoom is twice the motion for one event, and reads as busy.
        float capApproach = MaxOrtho > BaseOrthoSize
            ? Mathf.InverseLerp(MaxOrtho * 0.7f, MaxOrtho, _ortho)
            : 0f;
        float travelHeadroom = Mathf.Lerp(
            Headroom, travelDogHeadroomFraction * 2f * MaxOrtho, capApproach);

        // Past the zoom cap the frame follows the TOP of the pack — no yo-yo
        // per bounce — but the dog about to land is a HARD constraint, not a
        // suggestion: the one thing the player must always see is the dog they
        // are about to catch. It caps the rise so it stays comfortably inside
        // the lower part of the frame, rides the camera down as it falls (all
        // the way to the full pan view at touchdown), and on the way back up
        // the camera can climb only as fast as the rising dog releases the
        // cap. Anchored purely to the pack top, a run was lost to a landing
        // that was never on screen.
        float rise = Mathf.Max(0f, (landingDogY + travelHeadroom) - (bottom + 2f * MaxOrtho));
        if (_zoomLatched)
        {
            // The cap reads the LED position: a falling dog pulls the camera
            // down while it is still high (the pan is back on screen before it
            // is needed), a rising one releases the climb the moment it turns
            // upward — the "in time" in both directions.
            float packRise = Mathf.Max(0f, (highestY + travelHeadroom) - (bottom + 2f * MaxOrtho));
            float landerCap = landingLedY - bottom - landingVisibleFraction * 2f * MaxOrtho;
            rise = Mathf.Max(0f, Mathf.Min(packRise, landerCap));
        }

        // x and z are held at their shake-free base, never read back from the
        // live offset — that read is what let shake displacement accumulate.
        float centre = bottom + _ortho + rise;
        Vector3 target = new Vector3(
            _baseFollowOffset.x,
            centre - FollowAnchorY(),
            _baseFollowOffset.z);

        Vector3 shake = Vector3.zero;
        if (Time.unscaledTime < _shakeUntil)
        {
            float remain = _shakeUntil - Time.unscaledTime;
            float amp = _shakeStrength * remain;   // linear decay
            shake = new Vector3(
                (Mathf.PerlinNoise(Time.unscaledTime * 27f, 0.3f) - 0.5f) * 2f * amp,
                (Mathf.PerlinNoise(0.7f, Time.unscaledTime * 31f) - 0.5f) * 2f * amp,
                0f);
        }

        // Down is urgent, up is comfort: the frame chasing a falling landing
        // dog must not lag half a screen behind, while drifting up with the
        // pack may stay lazy.
        float followSpeed = target.y < _baseFollowOffset.y
            ? positionSmoothSpeed * 2.2f
            : positionSmoothSpeed;
        _baseFollowOffset = Vector3.Lerp(
            _baseFollowOffset, target,
            SnapNext ? 1f : 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
        if (SnapNext)
        {
            SnapNext = false;
            vcam.PreviousStateIsValid = false;
        }

        // Shake is applied on top and thrown away next frame, so it can never
        // become part of the camera's resting position.
        _transposer.m_FollowOffset = _baseFollowOffset + shake;
    }

    float FollowAnchorY() => vcam.Follow != null ? vcam.Follow.position.y : 0f;

    /// <summary>Kick a decaying camera shake (world units, seconds).</summary>
    public void TriggerShake(float strength, float duration)
    {
        _shakeStrength = strength / Mathf.Max(0.05f, duration);
        _shakeUntil = Time.unscaledTime + duration;
    }

    /// <summary>
    /// Height of the dog closest to landing, and of the highest one. Dogs at or
    /// below the pan are skipped for the landing figure: one sitting in the pan
    /// would otherwise pin the frame to its minimum while the rest are still up.
    /// </summary>
    void ResolveDogSpan(float panY, out float landingY, out float landingVy, out float highestY)
    {
        float lowest = float.PositiveInfinity;
        float lowestVy = 0f;
        float highest = float.NegativeInfinity;

        if (_juggle == null) _juggle = FindAnyObjectByType<MultiPlayerJuggleController>();
        if (_juggle != null)
        {
            var partners = _juggle.Partners;
            for (int i = 0; i < partners.Count; i++)
                Consider(partners[i], panY, ref lowest, ref lowestVy, ref highest);
        }

        if (_primary == null || _primary.HasFallen) _primary = ResolvePrimary();
        Consider(_primary, panY, ref lowest, ref lowestVy, ref highest);

        highestY = float.IsNegativeInfinity(highest) ? panY : highest;

        // Nothing inbound: hold the tightest useful frame rather than snapping
        // to whatever is left lying in the pan.
        landingY = float.IsPositiveInfinity(lowest) ? panY : lowest;
        landingVy = float.IsPositiveInfinity(lowest) ? 0f : lowestVy;
    }

    static void Consider(PlayerController dog, float panY, ref float lowest, ref float lowestVy, ref float highest)
    {
        if (dog == null || dog.HasFallen) return;

        // The body centre, not the pivot: the pivot circles it on every flip, and
        // framing on it made the zoom breathe in and out with the spin.
        float y = dog.ReferenceY;
        highest = Mathf.Max(highest, y);
        // Slack below the pan: the landing dog dips to (and briefly under) pan
        // height during the bounce, and excluding it right then handed the
        // "landing dog" role to someone far above — the camera sprang up and
        // took the pan off screen in the exact moment of the landing.
        if (y > panY - 20f && y < lowest)
        {
            lowest = y;
            lowestVy = dog.VerticalVelocity;
        }
    }

    static PlayerController ResolvePrimary()
    {
        var dogs = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var d in dogs)
            if (d != null && !d.HasFallen && !d.PlayerRoot.name.Contains("Partner"))
                return d;
        return null;
    }
}
