using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class CheeringCrowdUI : MonoBehaviour
{
    [Header("Sprites")]
    [SerializeField] Sprite girlSprite;
    [SerializeField] Sprite manSprite;
    [SerializeField] Sprite alienSprite;

    [Header("Tier thresholds (lifetime flips, every clean landing)")]
    [SerializeField] int girlUnlockFlips = 10;
    [SerializeField] int manUnlockFlips = 40;
    [SerializeField] int alienUnlockFlips = 60;

    [Header("Title screen")]
    [SerializeField] bool showAllOnTitleScreen;

    [Header("Cameo timing")]
    [SerializeField] float slideInDuration = 0.38f;
    [SerializeField] float slideOutDuration = 0.32f;
    [SerializeField] float shakeDuration = 0.55f;
    [SerializeField] float holdAfterShake = 0.08f;
    [SerializeField] float slideOffsetPixels = 360f;
    [SerializeField] float shakeStrengthPixels = 22f;
    [SerializeField] float shakeRotationDegrees = 7f;
    [SerializeField] float shakeFrequency = 38f;
    [SerializeField] float entryOvershoot = 1.15f;

    /// <summary>
    /// Set by the ceiling-pan variant while a ceiling stands: there every bounce is
    /// a landing, and the crowd would never leave. It cheers on a breakthrough instead.
    /// </summary>
    public static bool LandingsQuiet;
    static CheeringCrowdUI s_instance;

    /// <summary>The whole crowd storms in at once, whatever has been unlocked.</summary>
    public static void CelebrateNow(float pauseSeconds = 0f)
    {
        var c = s_instance;
        if (c == null) return;
        // A celebration that pauses the game: the crowd runs on real time and
        // is not faded behind the pack for once.
        s_pauseUntil = Time.unscaledTime + pauseSeconds;
        c.PlayCameo(c._girl, slideFromLeft: false);
        c.PlayCameo(c._man, slideFromLeft: true);
        c.PlayCameo(c._alien, slideFromLeft: false);
    }

    static float s_pauseUntil = float.NegativeInfinity;
    static bool Paused => Time.unscaledTime < s_pauseUntil;
    static float Dt => Paused ? Time.unscaledDeltaTime : Time.deltaTime;

    UIDocument _ui;
    VisualElement _man;
    VisualElement _girl;
    VisualElement _alien;

    [Header("Multi-dog party gate")]
    [Tooltip("With partners active, ALL living dogs must land cleanly within this window for the crowd to appear. A single clean landing while another dog is still airborne (or crashing) is not a party.")]
    [SerializeField] float groupLandingWindowSeconds = 1.5f;

    [Header("Multi-dog appearance")]
    [Tooltip("With partners active, ONE clean landing is enough to bring the crowd in. The all-dogs-must-land gate above is what made them disappear almost entirely in the late game.")]
    [SerializeField] bool looseGateWithPartners = true;
    [Range(0f, 1f)]
    [Tooltip("Cameo opacity once partners are in play. They still storm in and cheer — they just stop covering a screen that already has four dogs, four lenses and four counters on it. Solo they stay fully opaque.")]
    [SerializeField] float cameoOpacityWithPartners = 0.45f;

    int _totalFlips;
    bool _titleCameoPlayed;
    float _windowStartTime = float.NegativeInfinity;
    int _cleanLandingsInWindow;

    // One live routine per person, keyed by element — the "only one at a time"
    // rule without triplicating it across man/girl/alien.
    readonly Dictionary<VisualElement, Coroutine> _routines = new();

    void Awake()
    {
        _ui = GetComponent<UIDocument>();
    }

    void OnEnable()
    {
        s_instance = this;
        GameplayEventBus.TrampolineLanding += OnTrampolineLanding;
        GameplayEventBus.TotalLifetimeFlipsChanged += OnTotalFlipsChanged;
        GameplayEventBus.FlipHoldStarted += OnFlipHoldStarted;
        GameplayEventBus.FallenOffSurface += OnFallenOffSurface;
        GameplayEventBus.PlayerFell += OnPlayerFell;
        ResetCrowd();
    }

    void Start() => CacheRefs();

    void OnDisable()
    {
        GameplayEventBus.TrampolineLanding -= OnTrampolineLanding;
        GameplayEventBus.TotalLifetimeFlipsChanged -= OnTotalFlipsChanged;
        GameplayEventBus.FlipHoldStarted -= OnFlipHoldStarted;
        GameplayEventBus.FallenOffSurface -= OnFallenOffSurface;
        GameplayEventBus.PlayerFell -= OnPlayerFell;
        StopAllCrowdRoutines();
        if (s_instance == this) s_instance = null;
    }

    void CacheRefs()
    {
        VisualElement root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;

        _man = root.Q<VisualElement>("cheering-man");
        _girl = root.Q<VisualElement>("cheering-girl");
        _alien = root.Q<VisualElement>("cheering-alien");

        ApplySprite(_man, manSprite);
        ApplySprite(_girl, girlSprite);
        ApplySprite(_alien, alienSprite);
    }

    static void ApplySprite(VisualElement el, Sprite sprite)
    {
        if (el == null || sprite == null) return;
        el.style.backgroundImage = new StyleBackground(sprite);
    }

    void OnTotalFlipsChanged(int total) => _totalFlips = total;

    void OnFlipHoldStarted()
    {
        if (!showAllOnTitleScreen || _titleCameoPlayed) return;
        _titleCameoPlayed = true;
        PlayCameo(_man, slideFromLeft: true);
        PlayCameo(_girl, slideFromLeft: false);
        PlayCameo(_alien, slideFromLeft: false);
    }

    void OnTrampolineLanding(TrampolineLandingInfo info)
    {
        if (!info.WasCleanLanding || LandingsQuiet) return;

        // With partners in play, one dog landing cleanly while its sibling is
        // still airborne (or about to crash into the game-over screen) is not a
        // party yet: every living dog has to touch down cleanly inside the
        // window before the crowd storms in.
        //
        // That rule is why the crowd all but vanished once partners appeared —
        // four dogs rarely land inside the same window. looseGateWithPartners
        // drops it; the crowd comes back, just faded (see CameoOpacity).
        if (GameplayEventBus.PartnersActive && !looseGateWithPartners)
        {
            if (Time.time - _windowStartTime > groupLandingWindowSeconds)
            {
                _windowStartTime = Time.time;
                _cleanLandingsInWindow = 0;
            }

            _cleanLandingsInWindow++;
            if (_cleanLandingsInWindow < CountLivingDogs())
                return;

            _windowStartTime = float.NegativeInfinity;
            _cleanLandingsInWindow = 0;
        }

        if (_totalFlips >= girlUnlockFlips)
            PlayCameo(_girl, slideFromLeft: false);

        if (_totalFlips >= manUnlockFlips)
            PlayCameo(_man, slideFromLeft: true);

        if (_totalFlips >= alienUnlockFlips)
            PlayCameo(_alien, slideFromLeft: false);
    }

    static int CountLivingDogs()
    {
        var players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        int alive = 0;
        for (int i = 0; i < players.Length; i++)
            if (players[i] != null && !players[i].HasFallen)
                alive++;
        return Mathf.Max(1, alive);
    }

    void OnFallenOffSurface()
    {
        // Run is over — the game-over card owns the screen now. Any cameo mid-
        // animation would sit on top of the TRY AGAIN button, so kill it hard.
        StopAllCrowdRoutines();
        HidePerson(_man);
        HidePerson(_girl);
        HidePerson(_alien);
    }

    void OnPlayerFell(PlayerController player)
    {
        // A dog dropped out mid-window; the group can no longer complete it.
        _windowStartTime = float.NegativeInfinity;
        _cleanLandingsInWindow = 0;
    }

    void PlayCameo(VisualElement el, bool slideFromLeft)
    {
        if (el == null) return;
        RunExclusive(el, CameoRoutine(el, slideFromLeft, () => _routines.Remove(el)));
    }

    void RunExclusive(VisualElement el, IEnumerator routine)
    {
        if (_routines.TryGetValue(el, out var running) && running != null)
            StopCoroutine(running);
        _routines[el] = StartCoroutine(routine);
    }

    /// <summary>
    /// Full opacity while the dog is alone; faded once the screen fills up.
    /// </summary>
    float CameoOpacity() =>
        GameplayEventBus.PartnersActive && !Paused ? Mathf.Clamp01(cameoOpacityWithPartners) : 1f;

    IEnumerator CameoRoutine(VisualElement el, bool slideFromLeft, System.Action onDone)
    {
        el.RemoveFromClassList("hidden");
        el.style.opacity = CameoOpacity();
        ResetPersonTransform(el);

        float offX = slideFromLeft ? -slideOffsetPixels : slideOffsetPixels;
        yield return SlideHorizontal(el, offX, 0f, slideInDuration, easeOut: true, useOvershoot: true);

        yield return ShakeCelebration(el);

        if (holdAfterShake > 0f)
        {
            ResetPersonTransform(el);
            if (Paused) yield return new WaitForSecondsRealtime(holdAfterShake);
            else yield return new WaitForSeconds(holdAfterShake);
        }

        yield return SlideHorizontal(el, 0f, offX, slideOutDuration, easeOut: false, useOvershoot: false);

        HidePerson(el);
        onDone?.Invoke();
    }

    IEnumerator SlideHorizontal(
        VisualElement el,
        float fromX,
        float toX,
        float duration,
        bool easeOut,
        bool useOvershoot)
    {
        float dur = Mathf.Max(0.01f, duration);
        float t = 0f;

        while (t < dur)
        {
            t += Dt;
            float u = Mathf.Clamp01(t / dur);
            float eased = easeOut
                ? (useOvershoot ? EaseOutBack(u, entryOvershoot) : 1f - Mathf.Pow(1f - u, 3f))
                : EaseInCubic(u);
            float x = Mathf.Lerp(fromX, toX, eased);
            ApplyTransform(el, x, 0f, 0f, 1f);
            yield return null;
        }

        ApplyTransform(el, toX, 0f, 0f, 1f);
    }

    IEnumerator ShakeCelebration(VisualElement el)
    {
        float dur = Mathf.Max(0.01f, shakeDuration);
        float t = 0f;

        while (t < dur)
        {
            t += Dt;
            float u = Mathf.Clamp01(t / dur);
            float damp = Mathf.Exp(-4.2f * u);
            float wave = t * shakeFrequency;
            float x = Mathf.Sin(wave * 1.7f) * shakeStrengthPixels * damp;
            float y = Mathf.Cos(wave * 1.3f) * shakeStrengthPixels * 0.45f * damp;
            float rot = Mathf.Sin(wave * 2.1f) * shakeRotationDegrees * damp;
            float scale = 1f + Mathf.Sin(wave * 2.8f) * 0.06f * damp;
            ApplyTransform(el, x, y, rot, scale);
            yield return null;
        }

        ResetPersonTransform(el);
    }

    static void ApplyTransform(VisualElement el, float x, float y, float rotateDeg, float scale)
    {
        el.style.translate = new Translate(new Length(x, LengthUnit.Pixel), new Length(y, LengthUnit.Pixel));
        el.style.rotate = new Rotate(new Angle(rotateDeg, AngleUnit.Degree));
        el.style.scale = new Scale(new Vector3(scale, scale, 1f));
    }

    static void ResetPersonTransform(VisualElement el)
    {
        if (el == null) return;
        el.style.translate = new Translate(0, 0);
        el.style.rotate = new Rotate(new Angle(0, AngleUnit.Degree));
        el.style.scale = new Scale(Vector3.one);
    }

    static float EaseOutBack(float t, float overshoot)
    {
        float c1 = overshoot;
        float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }

    static float EaseInCubic(float t) => t * t * t;

    static void HidePerson(VisualElement el)
    {
        if (el == null) return;
        el.AddToClassList("hidden");
        ResetPersonTransform(el);
        el.style.opacity = 0f;
    }

    void ResetCrowd()
    {
        StopAllCrowdRoutines();
        _totalFlips = 0;
        _titleCameoPlayed = false;
        HidePerson(_man);
        HidePerson(_girl);
        HidePerson(_alien);
    }

    void StopAllCrowdRoutines()
    {
        foreach (var routine in _routines.Values)
            if (routine != null) StopCoroutine(routine);
        _routines.Clear();
    }
}
