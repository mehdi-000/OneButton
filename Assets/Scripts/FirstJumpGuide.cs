using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The first game teaches itself in three jumps, with the gull from story mode
/// explaining in a recipe box at the bottom and a finger showing what to do.
/// Jump 1: the game stops at the top until the player holds, spins in slow
/// motion, and stops again after one spin until they let go. Jump 2: the same,
/// but it stops after three spins, and the bounce shows that more spins go
/// higher. Jump 3: the game runs normally, only LET GO! appears once, and
/// after that landing the guide is gone for good. Misses are forgiven while
/// the guide runs.
/// Added by <see cref="CrazyPanDogUIController"/> when a run starts and
/// <see cref="Needed"/> is true.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class FirstJumpGuide : MonoBehaviour
{
    const string DonePref = "FirstJumpDone";

    const float SlowScale = 0.3f;
    // A spin counts as done once the dog has come round to butt-down again.
    const float UprightWindow = 18f;
    // LET GO on the free jump appears while the dog turns through this window before upright.
    const float LetGoFromAngle = -80f, LetGoToAngle = -10f;
    const float SpinBeforeLetGo = 250f;
    // After the release the guide turns the dog the rest of the way upright,
    // so the spin momentum the release keeps cannot overshoot.
    const float AssistDegreesPerSecond = 540f;

    public static bool Needed => PlayerPrefs.GetInt(DonePref, 0) == 0;

    public static void Reset() => PlayerPrefs.DeleteKey(DonePref);

    enum Step { WaitTop, WaitHold, Spinning, WaitRelease, Falling, Free, FreeLetGo, Done }

    PlayerController _player;
    Rigidbody2D _rb;
    Step _step;
    int _jump = 1;              // 1 and 2 are guided, 3 runs free
    float _baseFixedDelta;
    float _textHold;            // seconds a timed text stays (unscaled)
    bool _assist;

    VisualElement _root, _box, _finger, _rippleA, _rippleB;
    Label _text, _status, _arrow, _letGo;

    void Awake()
    {
        _player = GetComponent<PlayerController>();
        _rb = GetComponent<Rigidbody2D>();
        // A partner dog is cloned from this one and would copy the guide too.
        if (!Needed || GameplayEventBus.PartnersActive) { Destroy(this); return; }
    }

    void OnEnable()
    {
        GameplayEventBus.TrampolineLanding += OnLanding;
        GameplayEventBus.FallenOffSurface += OnFallen;
        if (_player != null) _player.ForgiveLandings = true;
        _baseFixedDelta = Time.fixedDeltaTime;
        BuildUi();
        _step = Step.WaitTop;
    }

    void OnDisable()
    {
        GameplayEventBus.TrampolineLanding -= OnLanding;
        GameplayEventBus.FallenOffSurface -= OnFallen;
        if (_player != null) _player.ForgiveLandings = false;
        SetTime(1f);
        _root?.RemoveFromHierarchy();
    }

    void OnFallen() => enabled = false;

    void Update()
    {
        if (_player.HasFallen || !CrazyPanDogUIController.GameStarted) { enabled = false; return; }
        // Paused: the pause owns time, the guide only waits.
        if (CrazyPanDogUIController.InputBlocked) return;

        bool held = _player.IsFlipHeld;
        bool airborne = !_player.IsOnTrampoline;
        bool falling = _player.VerticalVelocity <= 0f && airborne;
        float angle = _player.LandingAngleDegreesFromUpright;
        int flips = _player.CurrentAirborneFlips;
        int spinsWanted = _jump == 1 ? 1 : 3;

        switch (_step)
        {
            case Step.WaitTop:
                // Stop at the top of the jump and wait for the thumb.
                if (falling)
                {
                    _step = Step.WaitHold;
                    SetTime(0f);
                    Show(_jump == 1 ? Loc.Get("guide_j1_hold")
                                    : Loc.Get("guide_j2_hold"), Loc.Get("guide_paused"));
                }
                break;
            case Step.WaitHold:
                if (held)
                {
                    _step = Step.Spinning;
                    SetTime(SlowScale);
                    Show(_jump == 1 ? Loc.Get("guide_j1_keep") : Loc.Get("guide_j2_keep"), Loc.Get("guide_slowmo"));
                }
                break;
            case Step.Spinning:
                if (!held)
                {
                    // Let go too early: stop again and ask for the hold.
                    _step = Step.WaitHold;
                    SetTime(0f);
                    Show(Loc.Get("guide_keep_spin"), Loc.Get("guide_paused"));
                }
                else if (flips >= spinsWanted && Mathf.Abs(angle) < UprightWindow)
                {
                    _step = Step.WaitRelease;
                    SetTime(0f);
                    _rb.SetRotation(Mathf.Round(_rb.rotation / 360f) * 360f);
                    Show(_jump == 1 ? Loc.Get("guide_j1_release")
                                    : Loc.Get("guide_j2_release"), Loc.Get("guide_paused"));
                }
                break;
            case Step.WaitRelease:
                if (!held)
                {
                    _step = Step.Falling;
                    _assist = true;
                    SetTime(1f);
                    Show("");
                }
                break;
            case Step.Free:
                if (held && _player.CurrentAirborneFlips * 330f + _player.CurrentFlipProgress * 330f >= SpinBeforeLetGo
                    && falling && angle > LetGoFromAngle && angle < LetGoToAngle)
                {
                    _step = Step.FreeLetGo;
                    if (_letGo != null) _letGo.style.display = DisplayStyle.Flex;
                }
                break;
            case Step.FreeLetGo:
                if (!held && _letGo != null) _letGo.style.display = DisplayStyle.None;
                break;
        }

        if (_textHold > 0f)
        {
            _textHold -= Time.unscaledDeltaTime;
            if (_textHold <= 0f)
            {
                Show("");
                if (_step == Step.Done) Destroy(this);
            }
        }

        AnimateFinger();
        PlaceLetGo();
    }

    void FixedUpdate()
    {
        // While a guided spin runs the dog hovers where it is: a jump from the
        // pan is too short for three slow-motion spins, and the landing must
        // not cut the lesson short.
        if (_step == Step.Spinning && !_player.IsOnTrampoline)
        {
            _rb.linearVelocity = Vector2.zero;
            return;
        }
        if (!_assist || _player.IsOnTrampoline) return;
        float target = Mathf.Round(_rb.rotation / 360f) * 360f;
        _rb.angularVelocity = 0f;
        _rb.MoveRotation(Mathf.MoveTowards(_rb.rotation, target, AssistDegreesPerSecond * Time.fixedDeltaTime));
    }

    void OnLanding(TrampolineLandingInfo info)
    {
        if (info.Dog != _player || _step == Step.Done) return;
        _assist = false;
        SetTime(1f);

        if (_jump == 1)
        {
            _jump = 2;
            _step = Step.WaitTop;
            Show("Butt first means bounce. Nice!", "", 1.6f);
        }
        else if (_jump == 2)
        {
            _jump = 3;
            _step = Step.Free;
            Show("See? 3 spins = way higher. And a <b>perfect</b> landing scores ×2.", "", 3f);
        }
        else
        {
            // The free jump landed: the lesson is over.
            _step = Step.Done;
            _player.ForgiveLandings = false;
            PlayerPrefs.SetInt(DonePref, 1);
            PlayerPrefs.Save();
            if (_letGo != null) _letGo.style.display = DisplayStyle.None;
            if (_textHold <= 0f) Destroy(this);
        }
    }

    // Slow motion scales the physics step with it, or the dog moves in visible
    // jumps (see CrazyPanDogUIController.SetIntroTimeScale). Zero just stops.
    void SetTime(float scale)
    {
        Time.timeScale = scale;
        Time.fixedDeltaTime = scale > 0f ? _baseFixedDelta * scale : _baseFixedDelta;
    }

    void Show(string text, string status = "", float seconds = 0f)
    {
        if (_text == null) return;
        bool on = !string.IsNullOrEmpty(text);
        _text.text = text;
        _box.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        _status.text = status;
        _status.style.display = string.IsNullOrEmpty(status) ? DisplayStyle.None : DisplayStyle.Flex;
        _textHold = seconds;
    }

    // The finger taps and waits, sinks in with ripples while held, and lifts
    // off with an arrow when it is time to let go.
    void AnimateFinger()
    {
        if (_finger == null) return;
        bool waitHold = _step == Step.WaitHold, spinning = _step == Step.Spinning, waitRelease = _step == Step.WaitRelease;
        bool show = waitHold || spinning || waitRelease;
        _finger.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        _arrow.style.display = waitRelease ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show) return;

        float t = Time.unscaledTime;
        float lift = waitRelease ? 26f + 6f * Mathf.Sin(t * 5f)
                   : waitHold ? 10f * Mathf.Max(0f, Mathf.Sin(t * 5f))
                   : 0f;
        _finger.style.translate = new Translate(0f, -lift);

        bool ripple = spinning || (waitHold && lift < 1f);
        float r = (t * 1.6f) % 1f;
        SetRipple(_rippleA, ripple, r);
        SetRipple(_rippleB, ripple, (r + 0.5f) % 1f);
    }

    static void SetRipple(VisualElement ring, bool on, float u)
    {
        ring.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        if (!on) return;
        float s = Mathf.Lerp(0.6f, 1.6f, u);
        ring.style.scale = new Scale(new Vector3(s, s, 1f));
        ring.style.opacity = 1f - u;
    }

    void PlaceLetGo()
    {
        if (_letGo == null || _letGo.resolvedStyle.display == DisplayStyle.None || _letGo.panel == null) return;
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 sp = cam.WorldToScreenPoint(transform.position);
        Vector2 p = RuntimePanelUtils.ScreenToPanel(_letGo.panel, new Vector2(sp.x, Screen.height - sp.y));
        _letGo.style.left = p.x + 30f;
        _letGo.style.top = p.y - 80f;
    }

    void BuildUi()
    {
        if (_root != null) return;
        var ui = FindFirstObjectByType<CrazyPanDogUIController>();
        var doc = ui != null ? ui.GetComponent<UIDocument>() : null;
        if (doc == null || doc.rootVisualElement == null) return;

        _root = Make<VisualElement>("guide-root");

        _status = Make<Label>("guide-status");
        _root.Add(_status);

        _finger = Make<VisualElement>("guide-finger");
        _rippleA = Make<VisualElement>("guide-ripple");
        _rippleB = Make<VisualElement>("guide-ripple");
        var hand = Make<VisualElement>("guide-hand");
        hand.generateVisualContent += DrawFinger;
        _arrow = Make<Label>("guide-arrow");
        _arrow.text = "▲";
        _finger.Add(_rippleA);
        _finger.Add(_rippleB);
        _finger.Add(hand);
        _finger.Add(_arrow);
        _root.Add(_finger);

        _box = Make<VisualElement>("guide-box");
        _box.Add(Make<VisualElement>("guide-box-tape"));
        _box.Add(Make<VisualElement>("guide-box-portrait"));
        var name = Make<Label>("guide-box-name");
        name.text = Loc.Get("guide_gull");
        _box.Add(name);
        _text = Make<Label>("guide-box-text");
        _box.Add(_text);
        _root.Add(_box);

        _letGo = Make<Label>("guide-letgo");
        _letGo.text = Loc.Get("guide_let_go");
        _letGo.style.display = DisplayStyle.None;
        _root.Add(_letGo);

        doc.rootVisualElement.Add(_root);
        Show("");
        _finger.style.display = DisplayStyle.None;
    }

    static T Make<T>(string cls) where T : VisualElement, new()
    {
        var e = new T { pickingMode = PickingMode.Ignore };
        e.AddToClassList(cls);
        return e;
    }

    static readonly Color Ink = new Color(59f / 255f, 33f / 255f, 96f / 255f);
    static readonly Color Cream = new Color(1f, 243f / 255f, 220f / 255f);
    static readonly Color Nail = new Color(1f, 212f / 255f, 154f / 255f);

    // A pointing finger seen from the front, tip up (96 x 120 units).
    internal static void DrawFinger(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width / 96f, r.height / 120f);
        var o = new Vector2(r.center.x - 48f * s, r.center.y - 60f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.fillColor = Cream;
        p.strokeColor = Ink;
        p.lineWidth = 5f * s;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(P(38f, 118f));
        p.LineTo(P(38f, 46f));
        p.ArcTo(P(38f, 36f), P(48f, 36f), 10f * s);
        p.ArcTo(P(58f, 36f), P(58f, 46f), 10f * s);
        p.LineTo(P(58f, 76f));
        p.LineTo(P(72f, 80f));
        p.ArcTo(P(82f, 83f), P(80f, 93f), 8f * s);
        p.LineTo(P(76f, 118f));
        p.Fill();
        p.Stroke();
        p.fillColor = Nail;
        p.BeginPath();
        p.Arc(P(48f, 44f), 6f * s, 0f, 360f);
        p.Fill();
    }
}
