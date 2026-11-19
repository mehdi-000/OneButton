using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The first time ever a second dog joins, the game stops right after its
/// entrance and the gull explains the pack in the tutorial's recipe box. The
/// dogs do not freeze: they hang in the air where they are, and holding the
/// button spins them all, so the player feels one thumb turning every dog
/// before reading on. The second line says to land them all butt first; the
/// next tap lets them fall again, in slow motion for a moment. Added by
/// <see cref="CrazyPanDogUIController"/> after the partner intro.
/// </summary>
public class PackGuide : MonoBehaviour
{
    const string DonePref = "PackGuideDone";

    public static bool Needed => PlayerPrefs.GetInt(DonePref, 0) == 0;

    enum Step { First, Second, Go }

    PlayerController _player;
    Step _step;
    bool _wasHeld;
    float _goLeft;
    float _savedTimeScale = 1f;
    bool _spun;

    // Every dog hangs where he is while the guide talks; this is what he had.
    struct Held { public Rigidbody2D rb; public Vector2 v; public RigidbodyConstraints2D c; }
    readonly System.Collections.Generic.List<Held> _held = new System.Collections.Generic.List<Held>();
    const float SlowMoScale = 0.35f, SlowMoSeconds = 1.4f;

    VisualElement _root, _box, _finger;
    Label _text, _status;

    void Awake()
    {
        _player = GetComponent<PlayerController>();
        if (_player == null || !Needed) { Destroy(this); return; }
    }

    void OnEnable()
    {
        BuildUi();
        _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Hang();
        // A thumb still down from the spin must lift before a tap counts.
        _wasHeld = true;
        _spun = false;
        _step = Step.First;
        Show("A second dog! Hold: your thumb spins <b>both</b> at once. Try it!", "PAUSED");
    }

    void OnDisable()
    {
        Release();
        if (Time.timeScale == 0f || Mathf.Approximately(Time.timeScale, SlowMoScale)) Time.timeScale = _savedTimeScale;
        _root?.RemoveFromHierarchy();
    }

    void Hang()
    {
        _held.Clear();
        foreach (var d in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (d == null || d.HasFallen) continue;
            var rb = d.GetComponent<Rigidbody2D>();
            if (rb == null) continue;
            // Height locked, not gravity off: the dog resets his gravity every step.
            // Turning stays free, which is the point.
            _held.Add(new Held { rb = rb, v = rb.linearVelocity, c = rb.constraints });
            rb.linearVelocity = Vector2.zero;
            rb.constraints |= RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezePositionY;
        }
    }

    void Release()
    {
        foreach (var h in _held)
        {
            if (h.rb == null) continue;
            h.rb.constraints = h.c;
            h.rb.linearVelocity = h.v;
        }
        _held.Clear();
    }

    void Update()
    {
        if (!CrazyPanDogUIController.GameStarted || _player.HasFallen) { Destroy(this); return; }
        // Paused: the pause owns time, the guide only waits.
        if (CrazyPanDogUIController.InputBlocked) return;

        bool held = _player.IsFlipHeld;
        bool pressed = held && !_wasHeld;
        _wasHeld = held;

        switch (_step)
        {
            case Step.First:
                // Spinning in the air is the lesson; the line moves on once he has let go again.
                if (held) _spun = true;
                if (_spun && !held)
                {
                    _step = Step.Second;
                    _wasHeld = true;
                    Show("Land <b>both</b> butt first. If one crashes, the run is over. Every dog <b>doubles</b> your points! Tap to go.", "PAUSED");
                }
                break;
            case Step.Second:
                if (pressed)
                {
                    _step = Step.Go;
                    _goLeft = SlowMoSeconds;
                    Release();
                    Time.timeScale = SlowMoScale;
                    PlayerPrefs.SetInt(DonePref, 1);
                    PlayerPrefs.Save();
                    Show("Hold to spin them together. Go!", "");
                }
                break;
            case Step.Go:
                _goLeft -= Time.unscaledDeltaTime;
                if (_goLeft <= 0f)
                {
                    if (Mathf.Approximately(Time.timeScale, SlowMoScale)) Time.timeScale = _savedTimeScale;
                    Destroy(this);
                }
                break;
        }

        if (_finger != null)
        {
            bool show = _step != Step.Go;
            _finger.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            float lift = 10f * Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * 5f));
            _finger.style.translate = new Translate(0f, -lift);
        }
    }

    void Show(string text, string status)
    {
        if (_text == null) return;
        _text.text = text;
        _status.text = status;
        _status.style.display = string.IsNullOrEmpty(status) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    // Same pieces and classes as the first-jump guide, so both read as one voice.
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
        var hand = Make<VisualElement>("guide-hand");
        hand.generateVisualContent += FirstJumpGuide.DrawFinger;
        _finger.Add(hand);
        _root.Add(_finger);

        _box = Make<VisualElement>("guide-box");
        _box.Add(Make<VisualElement>("guide-box-tape"));
        _box.Add(Make<VisualElement>("guide-box-portrait"));
        var name = Make<Label>("guide-box-name");
        name.text = "GULL";
        _box.Add(name);
        _text = Make<Label>("guide-box-text");
        _box.Add(_text);
        _root.Add(_box);

        doc.rootVisualElement.Add(_root);
    }

    static T Make<T>(string cls) where T : VisualElement, new()
    {
        var e = new T { pickingMode = PickingMode.Ignore };
        e.AddToClassList(cls);
        return e;
    }
}
