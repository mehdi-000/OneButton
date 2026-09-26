using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// Story mode: one dog, a ceiling far up, and a story that arrives as the dog
/// climbs. Comic panels hang in the air at their altitude and are read in
/// passing; conversations open a visual-novel box at the bottom, with the gull
/// flying alongside. Hold = spin as always; a short tap turns the page.
///
/// Everything visual is built in code on the scene's UIDocument, so the game's
/// UXML/USS stay untouched. Texts live in a StoryChapter asset.
/// </summary>
public class StoryModeController : MonoBehaviour
{
    [Header("Story")]
    [SerializeField] StoryChapter chapter;
    [SerializeField] PlayerController player;
    [SerializeField] UIDocument uiDocument;

    [Header("Characters")]
    [SerializeField] Sprite dogPortrait;
    [Tooltip("Vertical position of the portrait crop: 0 = top of the sprite (the dog's head), 1 = bottom.")]
    [SerializeField, Range(0f, 1f)] float dogPortraitFocusY = 0.05f;
    [SerializeField] Sprite gullSprite;
    [SerializeField] float gullScale = 0.09f;
    [SerializeField] Vector2 gullViewportAnchor = new Vector2(0.80f, 0.70f);

    [Header("Reading")]
    [Tooltip("Turn the page by swiping right with the held finger: this fraction of the screen width, mostly horizontal. B or the right arrow do the same on a keyboard.")]
    [SerializeField, Range(0.05f, 0.4f)] float swipeFraction = 0.12f;
    [SerializeField] float swipeCooldownSeconds = 0.35f;
    [Tooltip("A press shorter than this also turns the page (mouse users who do not hold).")]
    [SerializeField] float tapMaxSeconds = 0.25f;
    [SerializeField] float charsPerSecond = 42f;
    [Tooltip("The dialogue box only opens while the dog is airborne; it stays open through bounces.")]
    [SerializeField] bool openOnlyAirborne = true;

    [Header("Title")]
    [SerializeField] string titleStickerText = "STORY MODE\n<size=62%><color=#8A5CC0>CLIMB. MEET THE GULL. READ.</color></size>";

    // ── colours in the logo's voice ──
    static readonly Color Cream = new Color(1f, 0.965f, 0.882f);
    static readonly Color Ink = new Color(0.44f, 0.20f, 0.59f);
    static readonly Color InkDark = new Color(0.15f, 0.086f, 0.22f);
    static readonly Color Orange = new Color(1f, 0.70f, 0.28f);

    VisualElement _root;
    VisualElement _box, _portrait, _cursor;
    Label _name, _text;
    readonly List<VisualElement> _panels = new List<VisualElement>();
    readonly List<StoryBeat> _panelBeats = new List<StoryBeat>();
    readonly List<float> _panelPop = new List<float>();      // 0 = not yet popped in, 1 = standing
    float _panelX;                                          // fixed world column for the panels (the pan's centre)

    [Header("Panels")]
    [Tooltip("A panel pops in once the dog is this many metres below it, then stands still.")]
    [SerializeField] float panelPopLeadMeters = 70f;
    [Tooltip("A panel fades out once the dog is this many metres above it.")]
    [SerializeField] float panelFadeAboveMeters = 50f;
    [SerializeField] float panelPopSeconds = 0.45f;

    StorySeagull _gull;
    Collider2D _surface;
    Transform _body;

    int _activeBeat = -1;
    int _line;
    float _typed;          // characters revealed so far
    bool _typing;
    float _boxAlpha;
    float _pressStart = -1f;
    bool _pressWasHeld;
    Vector2 _swipeAnchor;
    float _lastSwipeTime = -10f;

    // ── setup ─────────────────────────────────────────────────────────

    void Awake()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (uiDocument == null)
        {
            var ui = FindAnyObjectByType<CrazyPanDogUIController>();
            if (ui != null) uiDocument = ui.GetComponent<UIDocument>();
        }
        var bounce = FindAnyObjectByType<bounce>();
        if (bounce != null) _surface = bounce.GetComponent<Collider2D>();
        _panelX = _surface != null ? _surface.bounds.center.x : 0f;
        if (player != null) _body = player.transform;
        if (chapter != null) foreach (var b in chapter.beats) b.done = false;
    }

    void Start()
    {
        BuildGull();
        // UI Toolkit's root exists after the first layout; build lazily in Update.
    }

    void BuildGull()
    {
        if (gullSprite == null) return;
        var go = new GameObject("story-gull");
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = gullSprite;
        sr.sortingOrder = 1;
        go.transform.localScale = Vector3.one * gullScale;
        float z = _body != null ? _body.position.z - 0.3f : -5.3f;
        go.transform.position = new Vector3(0f, 0f, z);
        _gull = go.AddComponent<StorySeagull>();
        _gull.viewportAnchor = gullViewportAnchor;
        _gull.SetDepth(z);
        _gull.SetPresent(false, true);
    }

    bool EnsureUi()
    {
        if (_root != null) return true;
        if (uiDocument == null || uiDocument.rootVisualElement == null) return false;
        _root = uiDocument.rootVisualElement;

        // Rename the title sticker so the scene announces itself.
        var sticker = _root.Q<Label>("tutorial-hint");
        if (sticker != null && !string.IsNullOrEmpty(titleStickerText)) sticker.text = titleStickerText;

        BuildPanels();
        BuildBox();
        return true;
    }

    void BuildPanels()
    {
        if (chapter == null) return;
        foreach (var beat in chapter.beats)
        {
            if (beat.kind != StoryBeatKind.Panel) continue;
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.style.position = Position.Absolute;
            card.style.width = Length.Percent(58f);
            card.style.backgroundColor = Color.white;
            card.style.borderTopWidth = card.style.borderBottomWidth = card.style.borderLeftWidth = card.style.borderRightWidth = 3f;
            card.style.borderTopColor = card.style.borderBottomColor = card.style.borderLeftColor = card.style.borderRightColor = Ink;
            card.style.borderTopLeftRadius = card.style.borderTopRightRadius = card.style.borderBottomLeftRadius = card.style.borderBottomRightRadius = 6f;
            card.style.paddingTop = 8f; card.style.paddingBottom = 9f; card.style.paddingLeft = 11f; card.style.paddingRight = 11f;
            card.style.rotate = new Rotate(Angle.Degrees(beat.tiltDegrees));
            card.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
            card.style.opacity = 0f;

            var title = new Label(beat.title) { pickingMode = PickingMode.Ignore };
            title.style.fontSize = 10f;
            title.style.letterSpacing = 2f;
            title.style.color = Ink;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginBottom = 3f;
            card.Add(title);

            var text = new Label(beat.text) { pickingMode = PickingMode.Ignore };
            text.style.fontSize = 13f;
            text.style.color = InkDark;
            text.style.unityFontStyleAndWeight = FontStyle.Bold;
            text.style.whiteSpace = WhiteSpace.Normal;
            card.Add(text);

            _root.Insert(InsertIndex(), card);
            _panels.Add(card);
            _panelBeats.Add(beat);
            _panelPop.Add(0f);
        }
    }

    void BuildBox()
    {
        _box = new VisualElement { pickingMode = PickingMode.Ignore };
        _box.style.position = Position.Absolute;
        _box.style.left = Length.Percent(3f);
        _box.style.right = Length.Percent(3f);
        _box.style.bottom = Length.Percent(3f);
        _box.style.height = Length.Percent(23f);
        _box.style.flexDirection = FlexDirection.Row;
        _box.style.backgroundColor = new Color(0.15f, 0.086f, 0.22f, 0.93f);
        _box.style.borderTopWidth = _box.style.borderBottomWidth = _box.style.borderLeftWidth = _box.style.borderRightWidth = 2f;
        _box.style.borderTopColor = _box.style.borderBottomColor = _box.style.borderLeftColor = _box.style.borderRightColor = Cream;
        _box.style.borderTopLeftRadius = _box.style.borderTopRightRadius = _box.style.borderBottomLeftRadius = _box.style.borderBottomRightRadius = 12f;
        _box.style.paddingTop = _box.style.paddingBottom = 12f;
        _box.style.paddingLeft = _box.style.paddingRight = 12f;
        _box.style.opacity = 0f;
        _box.style.display = DisplayStyle.None;

        _portrait = new VisualElement { pickingMode = PickingMode.Ignore };
        _portrait.style.width = 84f; _portrait.style.height = 84f;
        _portrait.style.flexShrink = 0f;
        _portrait.style.marginRight = 12f;
        _portrait.style.borderTopLeftRadius = _portrait.style.borderTopRightRadius = _portrait.style.borderBottomLeftRadius = _portrait.style.borderBottomRightRadius = 42f;
        _portrait.style.borderTopWidth = _portrait.style.borderBottomWidth = _portrait.style.borderLeftWidth = _portrait.style.borderRightWidth = 3f;
        _portrait.style.borderTopColor = _portrait.style.borderBottomColor = _portrait.style.borderLeftColor = _portrait.style.borderRightColor = Cream;
        _portrait.style.backgroundColor = new Color(0.65f, 0.78f, 0.93f);
        _portrait.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        _box.Add(_portrait);

        var column = new VisualElement { pickingMode = PickingMode.Ignore };
        column.style.flexGrow = 1f;
        column.style.flexDirection = FlexDirection.Column;
        _box.Add(column);

        _name = new Label("") { pickingMode = PickingMode.Ignore };
        _name.style.fontSize = 11f;
        _name.style.letterSpacing = 2f;
        _name.style.color = Orange;
        _name.style.unityFontStyleAndWeight = FontStyle.Bold;
        _name.style.marginBottom = 4f;
        column.Add(_name);

        _text = new Label("") { pickingMode = PickingMode.Ignore };
        _text.style.fontSize = 15f;
        _text.style.color = Cream;
        _text.style.unityFontStyleAndWeight = FontStyle.Bold;
        _text.style.whiteSpace = WhiteSpace.Normal;
        _text.style.flexGrow = 1f;
        column.Add(_text);

        _cursor = new Label("swipe  →") { pickingMode = PickingMode.Ignore };
        _cursor.style.letterSpacing = 1.5f;
        _cursor.style.unityFontStyleAndWeight = FontStyle.Bold;
        _cursor.style.position = Position.Absolute;
        _cursor.style.right = 12f; _cursor.style.bottom = 8f;
        _cursor.style.fontSize = 11f;
        _cursor.style.color = Cream;
        _box.Add(_cursor);

        _root.Insert(InsertIndex(), _box);
    }

    // ── per frame ─────────────────────────────────────────────────────

    void Update()
    {
        if (!EnsureUi()) return;

        bool playing = CrazyPanDogUIController.GameStarted && !CrazyPanDogUIController.InputBlocked
                       && player != null && !player.HasFallen;

        if (!playing)
        {
            if (_activeBeat >= 0) CloseDialogue(markDone: false);
            // no fade-out under a game-over card: vanish at once
            _boxAlpha = 0f;
            _box.style.opacity = 0f;
            _box.style.display = DisplayStyle.None;
            _pressStart = -1f;
            return;
        }

        ReadTaps();
        if (_activeBeat < 0) TryOpenNext();
        else StepDialogue();
    }

    void LateUpdate()
    {
        if (_root == null) return;
        PlacePanels();
        FadeBox();
    }

    // Tap = press shorter than tapMaxSeconds. Longer presses are spins and are
    // left alone (PlayerController reads them itself).
// Page turn while holding: swipe right with the held finger (or press B /
    // right arrow). A short tap works too. Long presses are spins and are left
    // alone (PlayerController reads them itself).
    void ReadTaps()
    {
        bool down = false, up = false, held = false, key = false;
        var kb = Keyboard.current;
        var ptr = Pointer.current;
        if (kb != null)
        {
            down |= kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame;
            up |= kb.spaceKey.wasReleasedThisFrame || kb.enterKey.wasReleasedThisFrame;
            held |= kb.spaceKey.isPressed || kb.enterKey.isPressed;
            key = kb.bKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame;
        }
        Vector2 pos = Vector2.zero;
        bool ptrHeld = false;
        if (ptr != null)
        {
            down |= ptr.press.wasPressedThisFrame;
            up |= ptr.press.wasReleasedThisFrame;
            ptrHeld = ptr.press.isPressed;
            held |= ptrHeld;
            pos = ptr.position.ReadValue();
        }

        if (key) OnTap();

        if (down && _pressStart < 0f)
        {
            _pressStart = Time.unscaledTime;
            _pressWasHeld = false;
            _swipeAnchor = pos;
        }
        if (_pressStart >= 0f && held && Time.unscaledTime - _pressStart > tapMaxSeconds) _pressWasHeld = true;

        // swipe right while the finger stays down
        if (ptrHeld && _pressStart >= 0f)
        {
            float dx = pos.x - _swipeAnchor.x;
            float dy = pos.y - _swipeAnchor.y;
            if (dx < 0f) _swipeAnchor = pos;                       // moving left re-arms from there
            else if (dx >= swipeFraction * Screen.width && Mathf.Abs(dy) < dx
                     && Time.unscaledTime - _lastSwipeTime > swipeCooldownSeconds)
            {
                _lastSwipeTime = Time.unscaledTime;
                _swipeAnchor = pos;
                _pressWasHeld = true;                              // the release after a swipe is not a tap
                OnTap();
            }
        }

        if (up && _pressStart >= 0f)
        {
            bool tap = !_pressWasHeld && Time.unscaledTime - _pressStart <= tapMaxSeconds;
            _pressStart = -1f;
            if (tap) OnTap();
        }
    }

    void OnTap()
    {
        if (_activeBeat < 0) return;
        var beat = chapter.beats[_activeBeat];
        if (_typing)
        {
            _typed = beat.lines[_line].text.Length;
            _typing = false;
            _text.text = beat.lines[_line].text;
            return;
        }
        if (_line + 1 < beat.lines.Count) ShowLine(_line + 1);
        else CloseDialogue(markDone: true);
    }

    void TryOpenNext()
    {
        if (chapter == null || player == null) return;
        if (openOnlyAirborne && player.IsOnTrampoline) return;
        float h = player.HeightAbovePlaySurface;
        for (int i = 0; i < chapter.beats.Count; i++)
        {
            var b = chapter.beats[i];
            if (b.kind != StoryBeatKind.Dialogue || b.done || b.lines.Count == 0) continue;
            if (h >= b.heightMeters) { OpenDialogue(i); return; }
        }
    }

    void OpenDialogue(int index)
    {
        _activeBeat = index;
        _box.style.display = DisplayStyle.Flex;
        var beat = chapter.beats[index];
        if (_gull != null && beat.gullPresent) _gull.SetPresent(true);
        ShowLine(0);
    }

    void ShowLine(int i)
    {
        var beat = chapter.beats[_activeBeat];
        _line = i;
        var line = beat.lines[i];
        _name.text = SpeakerName(line.speaker);
        _text.text = "";
        _typed = 0f;
        _typing = true;
        ApplyPortrait(line.speaker);
    }

    void StepDialogue()
    {
        var beat = chapter.beats[_activeBeat];
        var line = beat.lines[_line];
        if (_typing)
        {
            _typed += charsPerSecond * Time.deltaTime;
            int n = Mathf.Min(line.text.Length, Mathf.FloorToInt(_typed));
            _text.text = line.text.Substring(0, n);
            if (n >= line.text.Length) _typing = false;
        }
        // cursor blinks only when the line is fully shown
        _cursor.style.opacity = _typing ? 0f : (Mathf.Sin(Time.time * 6f) > 0f ? 1f : 0.25f);
    }

    void CloseDialogue(bool markDone)
    {
        if (_activeBeat >= 0 && markDone) chapter.beats[_activeBeat].done = true;
        _activeBeat = -1;
        _typing = false;
        if (_gull != null) _gull.SetPresent(false);
    }

    void FadeBox()
    {
        float target = _activeBeat >= 0 ? 1f : 0f;
        _boxAlpha = Mathf.MoveTowards(_boxAlpha, target, Time.deltaTime * (target > _boxAlpha ? 5f : 3f));
        _box.style.opacity = _boxAlpha;
        _box.style.translate = new Translate(0f, (1f - _boxAlpha) * 40f);
        if (_boxAlpha <= 0.001f && _activeBeat < 0) _box.style.display = DisplayStyle.None;
    }

    string SpeakerName(StorySpeaker s)
    {
        switch (s)
        {
            case StorySpeaker.Pandog: return "PANDOG";
            case StorySpeaker.Gull: return "GULL";
            default: return "";
        }
    }

    void ApplyPortrait(StorySpeaker s)
    {
        Sprite sp = s == StorySpeaker.Pandog ? dogPortrait : s == StorySpeaker.Gull ? gullSprite : null;
        if (sp == null)
        {
            _portrait.style.display = DisplayStyle.None;
            return;
        }
        _portrait.style.display = DisplayStyle.Flex;
        _portrait.style.backgroundImage = new StyleBackground(sp);
        _portrait.style.backgroundColor = s == StorySpeaker.Pandog ? new Color(0.91f, 0.45f, 0.23f) : new Color(0.65f, 0.78f, 0.93f);
        // the dog sprite is tall: show the head
        float fy = s == StorySpeaker.Pandog ? dogPortraitFocusY : 0.5f;
        _portrait.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top, Length.Percent(fy * 100f));
        _portrait.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
    }

    // Panels hang at their altitude in the dog's column, nudged by xOffset.
// Panels are pinned to the world: a fixed column above the pan, at their
    // altitude. They do not follow the dog. Each one pops in (scale, ease-out
    // back) when the dog gets close from below, stands still, and fades once
    // the dog has climbed past it.
    void PlacePanels()
    {
        if (_panels.Count == 0) return;
        var cam = Camera.main;
        if (cam == null || _surface == null || player == null) return;
        bool show = CrazyPanDogUIController.GameStarted && !CrazyPanDogUIController.InputBlocked
                    && !player.HasFallen && _activeBeat < 0;   // never under a conversation or a game-over card
        float surfaceY = _surface.bounds.max.y;
        float dogH = player.HeightAbovePlaySurface;
        float z = _body != null ? _body.position.z : -5f;
        for (int i = 0; i < _panels.Count; i++)
        {
            var beat = _panelBeats[i];
            var card = _panels[i];

            // pop state
            bool near = dogH >= beat.heightMeters - panelPopLeadMeters;
            if (near && show && _panelPop[i] < 1f)
                _panelPop[i] = Mathf.Min(1f, _panelPop[i] + Time.deltaTime / Mathf.Max(0.05f, panelPopSeconds));
            float pop = _panelPop[i];
            if (!show || pop <= 0f)
            {
                card.style.opacity = 0f;
                continue;
            }

            Vector3 world = new Vector3(_panelX + beat.xOffset, surfaceY + beat.heightMeters, z);
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool onScreen = sp.z > 0f && sp.x > -Screen.width && sp.x < 2 * Screen.width && sp.y > -Screen.height && sp.y < 2 * Screen.height;
            if (!onScreen) { card.style.opacity = 0f; continue; }

            Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
            card.style.left = p.x;
            card.style.top = p.y;
            float s = EaseOutBack(pop);
            card.style.scale = new Scale(new Vector2(s, s));

            float above = dogH - beat.heightMeters;
            float fade = above > 0f ? 1f - Mathf.Clamp01(above / Mathf.Max(1f, panelFadeAboveMeters)) : 1f;
            card.style.opacity = Mathf.Clamp01(pop) * fade;
        }
    }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        x = Mathf.Clamp01(x);
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }


// Story elements sit above the start screen but below every overlay
    // (options, game over, end), so a card can never cover the TRY AGAIN button.
    int InsertIndex()
    {
        for (int i = 0; i < _root.childCount; i++)
            if (_root[i].ClassListContains("overlay")) return i;
        return _root.childCount;
    }
}
