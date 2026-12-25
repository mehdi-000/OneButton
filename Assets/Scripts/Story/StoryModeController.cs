using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// Story mode: one dog, a ceiling far up, and characters waiting at the side
/// of the climb. Each one calls out in a speech bubble the first time the dog
/// gets close, then the visual-novel box opens for the conversation (swipe
/// right while holding to turn the page). At the top the UFO appears; before
/// it beams the dog up, a Challenger-style slam asks the player to trace the
/// UFO's outline with the held finger.
///
/// All visuals are built in code on the scene's UIDocument, so the game's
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
    [Tooltip("Default character sprite when a beat has none.")]
    [SerializeField] Sprite gullSprite;
    [Tooltip("Where the talking character hovers during a conversation, viewport 0..1.")]
    [SerializeField] Vector2 talkerViewportAnchor = new Vector2(0.80f, 0.70f);

    [Header("Encounters")]
    [Tooltip("The speech bubble pops when the dog is this many metres below the character.")]
    [SerializeField] float bubbleLeadMeters = 60f;
    [Tooltip("The conversation opens when the dog is this close below the character (or above it).")]
    [SerializeField] float talkTriggerMeters = 12f;
    [Tooltip("The bubble fades once the dog is this far above the character.")]
    [SerializeField] float bubbleFadeAboveMeters = 40f;
    [Tooltip("A character is only shown while the dog is within this many metres below it...")]
    [SerializeField] float npcShowBelowMeters = 150f;
    [Tooltip("...or this many metres above it. The zoomed-out view spans hundreds of metres, and without this every character of the chapter stood in the frame at once.")]
    [SerializeField] float npcShowAboveMeters = 80f;
    [Tooltip("Where the characters wait across the view, as the distance from the nearer screen edge (viewport fraction). The beat's xOffset only picks the side.")]
    [SerializeField, Range(0.05f, 0.4f)] float npcEdgeInset = 0.14f;

    [Header("Reading")]
    [Tooltip("Turn the page by swiping right with the held finger: this fraction of the screen width, mostly horizontal. B or the right arrow do the same on a keyboard.")]
    [SerializeField, Range(0.05f, 0.4f)] float swipeFraction = 0.12f;
    [SerializeField] float swipeCooldownSeconds = 0.35f;
    [SerializeField] float charsPerSecond = 42f;

    [Header("UFO ending")]
    [Tooltip("The UFO appears once the dog is this many metres below the goal.")]
    [SerializeField] float ufoLeadMeters = 90f;
    [Tooltip("How far above the goal height the UFO hovers.")]
    [SerializeField] float ufoAboveGoalMeters = 30f;
    [Tooltip("UFO width as a fraction of the visible width when it appears.")]
    [SerializeField, Range(0.2f, 1f)] float ufoViewWidthFraction = 0.55f;
    [Tooltip("How close the finger must stay to the outline, as a fraction of the screen width.")]
    [SerializeField, Range(0.03f, 0.2f)] float traceRadiusFraction = 0.09f;
    [Tooltip("Keyboard players cannot trace: holding Space completes the outline in this many seconds.")]
    [SerializeField] float keyboardTraceSeconds = 2.5f;

    [Header("Title")]
    [SerializeField] string titleStickerText = "STORY MODE\n<size=62%><color=#8A5CC0>CLIMB. MEET THE GULL. READ.</color></size>";

    // ── colours in the logo's voice ──
    static readonly Color Cream = new Color(1f, 0.965f, 0.882f);
    static readonly Color Ink = new Color(0.44f, 0.20f, 0.59f);
    static readonly Color InkDark = new Color(0.15f, 0.086f, 0.22f);
    static readonly Color Orange = new Color(1f, 0.70f, 0.28f);
    static readonly Color Cyan = new Color(0.62f, 0.97f, 1f);

    VisualElement _root;
    VisualElement _box, _portrait;
    Label _name, _text;
    SwipeHint _cursor;                 // the little hand that slides right until the player swipes once
    bool _swipedOnce;

    // encounters
    readonly List<StoryNpc> _npcs = new List<StoryNpc>();
    readonly List<VisualElement> _bubbles = new List<VisualElement>();
    readonly List<Label> _bubbleLabels = new List<Label>();
    readonly List<float> _bubblePop = new List<float>();
    readonly List<bool> _bubbleArmed = new List<bool>();   // may pop when the dog next approaches
    float _column;                                         // fixed world x of the climb (pan centre)
    Collider2D _surface;
    Transform _body;

    // dialogue
    int _activeBeat = -1;
    int _line;
    float _typed;
    bool _typing;
    float _boxAlpha;

    // input
    float _pressStart = -1f;
    Vector2 _swipeAnchor;
    float _lastSwipeTime = -10f;

    // ending
    GameObject _ufo;
    bool _ufoPlaced;
    bool _challengeRunning, _challengeDone;
    float _goal = 800f;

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
        _column = _surface != null ? _surface.bounds.center.x : 0f;
        if (player != null) _body = player.transform;
        if (chapter != null) foreach (var b in chapter.beats) b.done = false;
        _goal = ReadGoalHeight();
        FindUfo();
    }

    void OnEnable()
    {
        GameplayEventBus.GameWon += OnGameWon;
    }

    void OnDisable()
    {
        GameplayEventBus.GameWon -= OnGameWon;
        if (CrazyPanDogUIController.EndFlowGate == Gate) CrazyPanDogUIController.EndFlowGate = null;
    }

    void Start()
    {
        BuildNpcs();
    }

    void EnsureNpcs()
    {
        if (chapter == null || _npcs.Count >= chapter.beats.Count) return;
        foreach (var n in FindObjectsByType<StoryNpc>(FindObjectsSortMode.None)) Destroy(n.gameObject);
        _npcs.Clear();
        BuildNpcs();
    }

    float ReadGoalHeight()
    {
        var ui = FindAnyObjectByType<CrazyPanDogUIController>();
        if (ui == null) return 800f;
        var f = typeof(CrazyPanDogUIController).GetField("goalHeightMeters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return f != null ? (float)f.GetValue(ui) : 800f;
    }

    void FindUfo()
    {
        foreach (var go in gameObject.scene.GetRootGameObjects())
            if (go.name == "Ufo") { _ufo = go; break; }
    }

    void BuildNpcs()
    {
        if (chapter == null) return;
        float surfaceY = _surface != null ? _surface.bounds.max.y : 0f;
        float z = _body != null ? _body.position.z - 0.3f : -5.3f;
        foreach (var beat in chapter.beats)
        {
            var go = new GameObject("story-npc " + beat.npcName);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = beat.npcSprite != null ? beat.npcSprite : gullSprite;
            sr.sortingOrder = 1;
            go.transform.localScale = Vector3.one * beat.npcScale;
            var npc = go.AddComponent<StoryNpc>();
            npc.worldSpot = new Vector3(_column + beat.xOffset, surfaceY + beat.heightMeters, z);
            npc.viewportAnchor = talkerViewportAnchor;
            npc.edgeViewportX = beat.xOffset < 0f ? npcEdgeInset : 1f - npcEdgeInset;
            npc.visible = false;
            npc.face = _body;
            npc.SnapToSpot();
            _npcs.Add(npc);
        }
    }

    bool EnsureUi()
    {
        if (_root != null) return true;
        if (uiDocument == null || uiDocument.rootVisualElement == null) return false;
        _root = uiDocument.rootVisualElement;

        var sticker = _root.Q<Label>("tutorial-hint");
        if (sticker != null && !string.IsNullOrEmpty(titleStickerText))
        {
            sticker.text = titleStickerText;
            // Renamed so UILocalizer does not put the arcade hint back on a language switch.
            sticker.name = "story-title-sticker";
        }

        BuildBubbles();
        BuildBox();
        return true;
    }

    // Story elements sit above the start screen but below every overlay
    // (options, game over, end), so nothing of ours can cover a button.
    int InsertIndex()
    {
        for (int i = 0; i < _root.childCount; i++)
            if (_root[i].ClassListContains("overlay")) return i;
        return _root.childCount;
    }

    static void Border(VisualElement e, float w, Color c, float radius)
    {
        e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = w;
        e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = c;
        e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
    }

    void BuildBubbles()
    {
        if (chapter == null) return;
        foreach (var beat in chapter.beats)
        {
            var bubble = new VisualElement { pickingMode = PickingMode.Ignore };
            bubble.style.position = Position.Absolute;
            bubble.style.maxWidth = Length.Percent(48f);
            bubble.style.backgroundColor = Cream;
            Border(bubble, 2.5f, Ink, 12f);
            bubble.style.paddingTop = 7f; bubble.style.paddingBottom = 8f; bubble.style.paddingLeft = 11f; bubble.style.paddingRight = 11f;
            bubble.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-100f));
            bubble.style.transformOrigin = new TransformOrigin(Length.Percent(50f), Length.Percent(100f));
            bubble.style.opacity = 0f;

            var text = new Label(beat.bubbleText) { pickingMode = PickingMode.Ignore };
            text.style.fontSize = 13f;
            text.style.color = InkDark;
            text.style.unityFontStyleAndWeight = FontStyle.Bold;
            text.style.whiteSpace = WhiteSpace.Normal;
            bubble.Add(text);

            // tail: a small rotated square hanging off the bottom-left
            var tail = new VisualElement { pickingMode = PickingMode.Ignore };
            tail.style.position = Position.Absolute;
            tail.style.width = 14f; tail.style.height = 14f;
            tail.style.left = 18f; tail.style.bottom = -9f;
            tail.style.backgroundColor = Cream;
            tail.style.borderBottomWidth = 2.5f; tail.style.borderRightWidth = 2.5f;
            tail.style.borderBottomColor = Ink; tail.style.borderRightColor = Ink;
            tail.style.rotate = new Rotate(Angle.Degrees(45f));
            bubble.Add(tail);

            _root.Insert(InsertIndex(), bubble);
            _bubbles.Add(bubble);
            _bubbleLabels.Add(text);
            _bubblePop.Add(0f);
            _bubbleArmed.Add(true);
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
        Border(_box, 2f, Cream, 12f);
        _box.style.paddingTop = _box.style.paddingBottom = 12f;
        _box.style.paddingLeft = _box.style.paddingRight = 12f;
        _box.style.opacity = 0f;
        _box.style.display = DisplayStyle.None;

        _portrait = new VisualElement { pickingMode = PickingMode.Ignore };
        _portrait.style.width = 84f; _portrait.style.height = 84f;
        _portrait.style.flexShrink = 0f;
        _portrait.style.marginRight = 12f;
        Border(_portrait, 3f, Cream, 42f);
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

        _cursor = new SwipeHint { pickingMode = PickingMode.Ignore };
        _cursor.style.position = Position.Absolute;
        _cursor.style.right = 10f; _cursor.style.bottom = 6f;
        _cursor.style.width = 92f; _cursor.style.height = 44f;
        _box.Add(_cursor);

        _root.Insert(InsertIndex(), _box);
    }

    // ── per frame ─────────────────────────────────────────────────────

    bool Playing => CrazyPanDogUIController.GameStarted && !CrazyPanDogUIController.InputBlocked
                    && player != null && !player.HasFallen;

    void Update()
    {
        if (!EnsureUi()) return;
        EnsureNpcs();

        if (!Playing)
        {
            foreach (var n in _npcs) if (n != null) n.visible = false;
            if (_activeBeat >= 0) CloseDialogue(markDone: false);
            _boxAlpha = 0f;
            _box.style.opacity = 0f;
            _box.style.display = DisplayStyle.None;
            _pressStart = -1f;
            return;
        }

        ReadTaps();
        UpdateNpcVisibility();
        if (_activeBeat < 0) UpdateEncounters();
        else StepDialogue();
        UpdateUfoApproach();
    }

    void LateUpdate()
    {
        if (_root == null) return;
        PlaceBubbles();
        FadeBox();
    }

    // ── input: swipe right while holding (touch or mouse), or B / right arrow ──

    void ReadTaps()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.bKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame)) OnTap();

        var ptr = Pointer.current;
        if (ptr == null) return;
        Vector2 pos = ptr.position.ReadValue();
        if (ptr.press.wasPressedThisFrame) { _pressStart = Time.unscaledTime; _swipeAnchor = pos; }
        if (!ptr.press.isPressed) { _pressStart = -1f; return; }
        if (_pressStart < 0f) { _pressStart = Time.unscaledTime; _swipeAnchor = pos; }

        // swipe right while the finger (or mouse button) stays down
        float dx = pos.x - _swipeAnchor.x;
        float dy = pos.y - _swipeAnchor.y;
        if (dx < 0f) _swipeAnchor = pos;                       // moving left re-arms from there
        else if (dx >= swipeFraction * Screen.width && Mathf.Abs(dy) < dx
                 && Time.unscaledTime - _lastSwipeTime > swipeCooldownSeconds)
        {
            _lastSwipeTime = Time.unscaledTime;
            _swipeAnchor = pos;
            if (_activeBeat >= 0) _swipedOnce = true;
            OnTap();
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

    // ── encounters ────────────────────────────────────────────────────

    void UpdateEncounters()
    {
        if (chapter == null) return;
        if (_bubbleArmed.Count < chapter.beats.Count || _npcs.Count < chapter.beats.Count) return;
        float h = player.HeightAbovePlaySurface;
        for (int i = 0; i < chapter.beats.Count; i++)
        {
            var b = chapter.beats[i];
            // re-arm the bubble once the dog has dropped well below again
            if (!_bubbleArmed[i] && h < b.heightMeters - bubbleLeadMeters - 30f) { _bubbleArmed[i] = true; _bubblePop[i] = 0f; }

            bool near = h >= b.heightMeters - bubbleLeadMeters;
            if (near && _bubbleArmed[i])
            {
                string say = b.done ? b.repeatBubbleText : b.bubbleText;
                if (!string.IsNullOrEmpty(say)) { _bubbleLabels[i].text = say; _bubblePop[i] = 0.0001f; }
                _bubbleArmed[i] = false;
            }

            if (!b.done && b.lines.Count > 0 && h >= b.heightMeters - talkTriggerMeters && !player.IsOnTrampoline)
            {
                OpenDialogue(i);
                return;
            }
        }
    }

    void UpdateNpcVisibility()
    {
        if (chapter == null || _npcs.Count < chapter.beats.Count) return;
        float h = player.HeightAbovePlaySurface;
        for (int i = 0; i < chapter.beats.Count; i++)
        {
            float d = h - chapter.beats[i].heightMeters;
            _npcs[i].visible = i == _activeBeat || (d >= -npcShowBelowMeters && d <= npcShowAboveMeters);
        }
    }

    void PlaceBubbles()
    {
        var cam = Camera.main;
        if (cam == null || _bubbles.Count == 0 || _npcs.Count < _bubbles.Count || _bubblePop.Count < _bubbles.Count) return;
        bool show = Playing && _activeBeat < 0;
        float h = player != null ? player.HeightAbovePlaySurface : 0f;
        for (int i = 0; i < _bubbles.Count; i++)
        {
            var bubble = _bubbles[i];
            float pop = _bubblePop[i];
            if (!show || pop <= 0f) { bubble.style.opacity = 0f; continue; }
            if (pop < 1f) _bubblePop[i] = pop = Mathf.Min(1f, pop + Time.deltaTime / 0.35f);

            var npc = _npcs[i];
            float half = 0.9f;
            var sr = npc.GetComponent<SpriteRenderer>();
            if (sr != null) half = sr.bounds.extents.y;
            Vector3 world = npc.transform.position + new Vector3(0f, half + 0.35f, 0f);
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) { bubble.style.opacity = 0f; continue; }
            Vector2 p = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, Screen.height - sp.y));
            float pw = _root.resolvedStyle.width;
            p.x = Mathf.Clamp(p.x, pw * 0.27f, pw * 0.73f);   // keep the bubble on screen (it is up to 48 % wide)
            bubble.style.left = p.x;
            bubble.style.top = p.y;
            float s = EaseOutBack(pop);
            bubble.style.scale = new Scale(new Vector2(s, s));

            float above = h - chapter.beats[i].heightMeters;
            float fade = above > 0f ? 1f - Mathf.Clamp01(above / Mathf.Max(1f, bubbleFadeAboveMeters)) : 1f;
            bubble.style.opacity = Mathf.Clamp01(pop) * fade;
        }
    }

    // ── dialogue ──────────────────────────────────────────────────────

    void OpenDialogue(int index)
    {
        _activeBeat = index;
        _box.style.display = DisplayStyle.Flex;
        _npcs[index].followCamera = true;
        ShowLine(0);
    }

    void ShowLine(int i)
    {
        var beat = chapter.beats[_activeBeat];
        _line = i;
        var line = beat.lines[i];
        _name.text = line.speaker == StorySpeaker.Pandog ? "PANDOG" : line.speaker == StorySpeaker.Npc ? beat.npcName : "";
        _text.text = "";
        _typed = 0f;
        _typing = true;
        ApplyPortrait(beat, line.speaker);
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
        _cursor.style.opacity = _typing ? 0f : (_swipedOnce ? 0.55f : 1f);
        _cursor.Phase = Mathf.Repeat(Time.unscaledTime, 1.6f) / 1.6f;
        _cursor.Subtle = _swipedOnce;
        _cursor.MarkDirtyRepaint();
    }

    void CloseDialogue(bool markDone)
    {
        if (_activeBeat >= 0)
        {
            if (markDone) chapter.beats[_activeBeat].done = true;
            _npcs[_activeBeat].followCamera = false;
        }
        _activeBeat = -1;
        _typing = false;
    }

    void FadeBox()
    {
        float target = _activeBeat >= 0 ? 1f : 0f;
        _boxAlpha = Mathf.MoveTowards(_boxAlpha, target, Time.deltaTime * (target > _boxAlpha ? 5f : 3f));
        _box.style.opacity = _boxAlpha;
        _box.style.translate = new Translate(0f, (1f - _boxAlpha) * 40f);
        if (_boxAlpha <= 0.001f && _activeBeat < 0) _box.style.display = DisplayStyle.None;
    }

    void ApplyPortrait(StoryBeat beat, StorySpeaker s)
    {
        Sprite sp = s == StorySpeaker.Pandog ? dogPortrait : s == StorySpeaker.Npc ? (beat.npcSprite != null ? beat.npcSprite : gullSprite) : null;
        if (sp == null) { _portrait.style.display = DisplayStyle.None; return; }
        _portrait.style.display = DisplayStyle.Flex;
        _portrait.style.backgroundImage = new StyleBackground(sp);
        _portrait.style.backgroundColor = s == StorySpeaker.Pandog ? new Color(0.91f, 0.45f, 0.23f) : new Color(0.65f, 0.78f, 0.93f);
        float fy = s == StorySpeaker.Pandog ? dogPortraitFocusY : 0.5f;
        _portrait.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top, Length.Percent(fy * 100f));
        _portrait.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
    }

    // ── UFO ending ────────────────────────────────────────────────────

    void UpdateUfoApproach()
    {
        if (_ufo == null || _ufoPlaced || player == null || _surface == null) return;
        if (player.HeightAbovePlaySurface < _goal - ufoLeadMeters) return;
        var cam = Camera.main;
        if (cam == null) return;
        float surfaceY = _surface.bounds.max.y;
        var sr = _ufo.GetComponent<SpriteRenderer>();
        float viewWidth = cam.orthographicSize * 2f * cam.aspect;
        float unit = sr != null && sr.sprite != null ? sr.sprite.bounds.size.x : 22f;
        float scale = ufoViewWidthFraction * viewWidth / Mathf.Max(0.01f, unit);
        float z = _body != null ? _body.position.z - 1.5f : -6.5f;
        _ufo.transform.localScale = Vector3.one * scale;
        _ufo.transform.position = new Vector3(_column, surfaceY + _goal + ufoAboveGoalMeters, z);
        _ufo.SetActive(true);
        _ufoPlaced = true;
    }

    bool Gate() => _challengeDone;

    void OnGameWon()
    {
        if (_challengeRunning || _challengeDone) return;
        _challengeRunning = true;
        CrazyPanDogUIController.EndFlowGate = Gate;
        if (_activeBeat >= 0) CloseDialogue(markDone: false);
        // hold the dog still under the UFO while the player traces
        if (player != null)
        {
            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null) { rb.linearVelocity = Vector2.zero; rb.angularVelocity = 0f; rb.bodyType = RigidbodyType2D.Kinematic; }
        }
        StartCoroutine(TraceChallenge());
    }

    // Challenger-style slam (letterbox, streaks, silhouette, shockwave,
    // headline) and then the outline to trace. Real time throughout.
    IEnumerator TraceChallenge()
    {
        if (!EnsureUi()) { _challengeDone = true; yield break; }
        var root = _root;
        var layer = new VisualElement { pickingMode = PickingMode.Ignore };
        layer.style.position = Position.Absolute;
        layer.style.left = layer.style.right = layer.style.top = layer.style.bottom = 0f;
        layer.style.overflow = Overflow.Hidden;
        root.Add(layer);   // on top of everything, the win flow has hidden the HUD
        var hidden = new List<VisualElement>();
        for (int i = 0; i < root.childCount; i++)
            if (root[i].name == "combo-panel" && root[i].resolvedStyle.display != DisplayStyle.None) { root[i].style.display = DisplayStyle.None; hidden.Add(root[i]); }

        float W = root.resolvedStyle.width, H = root.resolvedStyle.height;

        var barTop = new VisualElement { pickingMode = PickingMode.Ignore };
        var barBot = new VisualElement { pickingMode = PickingMode.Ignore };
        foreach (var bar in new[] { barTop, barBot })
        {
            bar.style.position = Position.Absolute; bar.style.left = bar.style.right = 0f;
            bar.style.height = Length.Percent(14f);
            bar.style.backgroundColor = new Color(0.04f, 0.03f, 0.06f);
            layer.Add(bar);
        }
        barTop.style.top = 0f; barBot.style.bottom = 0f;
        barTop.style.translate = new Translate(0f, Length.Percent(-100f));
        barBot.style.translate = new Translate(0f, Length.Percent(100f));

        var streaks = new List<VisualElement>();
        for (int i = 0; i < 5; i++)
        {
            var s = new VisualElement { pickingMode = PickingMode.Ignore };
            s.style.position = Position.Absolute;
            s.style.width = Length.Percent(34f); s.style.height = 7f;
            s.style.top = Length.Percent(18f + i * 14f);
            s.style.left = Length.Percent(-40f);
            s.style.backgroundColor = new Color(1f, 1f, 1f, 0.9f);
            Border(s, 0f, Color.clear, 4f);
            s.style.opacity = 0f;
            layer.Add(s); streaks.Add(s);
        }

        var sil = new VisualElement { pickingMode = PickingMode.Ignore };
        sil.style.position = Position.Absolute;
        sil.style.left = Length.Percent(50f); sil.style.top = Length.Percent(40f);
        sil.style.width = Length.Percent(60f); sil.style.height = Length.Percent(20f);
        sil.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
        sil.style.scale = new Scale(Vector2.zero);
        if (_ufo != null && _ufo.GetComponent<SpriteRenderer>() != null && _ufo.GetComponent<SpriteRenderer>().sprite != null)
        {
            sil.style.backgroundImage = new StyleBackground(_ufo.GetComponent<SpriteRenderer>().sprite);
            sil.style.unityBackgroundImageTintColor = Color.black;
            sil.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }
        else { sil.style.backgroundColor = Color.black; Border(sil, 0f, Color.clear, 200f); }
        layer.Add(sil);

        var shock = new VisualElement { pickingMode = PickingMode.Ignore };
        shock.style.position = Position.Absolute;
        shock.style.left = Length.Percent(50f); shock.style.top = Length.Percent(40f);
        shock.style.width = 150f; shock.style.height = 150f;
        shock.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
        Border(shock, 6f, Color.white, 999f);
        shock.style.opacity = 0f;
        layer.Add(shock);

        var head = new Label("TRACE THE UFO!") { pickingMode = PickingMode.Ignore };
        head.style.position = Position.Absolute;
        head.style.left = 0f; head.style.right = 0f; head.style.top = Length.Percent(20f);
        head.style.unityTextAlign = TextAnchor.MiddleCenter;
        head.style.fontSize = 34f;
        head.style.letterSpacing = 2f;
        head.style.unityFontStyleAndWeight = FontStyle.Bold;
        head.style.color = Color.white;
        head.style.textShadow = new TextShadow { offset = new Vector2(3f, 3f), blurRadius = 0f, color = Ink };
        head.style.rotate = new Rotate(Angle.Degrees(-3f));
        head.style.scale = new Scale(Vector2.zero);
        layer.Add(head);

        // 1. bars in
        yield return Tween(0.25f, u => { float k = EaseOutCubic(u); barTop.style.translate = new Translate(0f, Length.Percent(-100f + 100f * k)); barBot.style.translate = new Translate(0f, Length.Percent(100f - 100f * k)); });
        // 2. streaks whip across
        yield return Tween(0.45f, u => { for (int i = 0; i < streaks.Count; i++) { float k = Mathf.Clamp01((u - i * 0.06f) / 0.6f); streaks[i].style.left = Length.Percent(-40f + 150f * k); streaks[i].style.opacity = k > 0f && k < 1f ? 1f : 0f; } });
        // 3. silhouette slams in with the shockwave and the headline
        yield return Tween(0.22f, u => { float k = EaseOutBack(u); sil.style.scale = new Scale(new Vector2(k, k)); shock.style.opacity = 1f - u; float sk = 0.2f + 1.8f * u; shock.style.scale = new Scale(new Vector2(sk, sk)); });
        yield return Tween(0.18f, u => { float k = EaseOutBack(u); head.style.scale = new Scale(new Vector2(k, k)); });
        yield return new WaitForSecondsRealtime(0.8f);
        // 4. silhouette out, headline up to make room
        yield return Tween(0.2f, u => { float k = 1f - u; sil.style.scale = new Scale(new Vector2(k, k)); head.style.top = Length.Percent(20f - 8f * u); });

        // 5. the outline to trace
        var trace = new TraceView();
        trace.pickingMode = PickingMode.Ignore;
        trace.style.position = Position.Absolute;
        trace.style.left = trace.style.right = trace.style.top = trace.style.bottom = 0f;
        trace.Build(W, H);
        layer.Add(trace);

        var pct = new Label("0%") { pickingMode = PickingMode.Ignore };
        pct.style.position = Position.Absolute;
        pct.style.right = Length.Percent(8f); pct.style.top = Length.Percent(24f);
        pct.style.fontSize = 24f; pct.style.unityFontStyleAndWeight = FontStyle.Bold;
        pct.style.color = Cyan;
        layer.Add(pct);

        var hint = new Label("hold and follow the line") { pickingMode = PickingMode.Ignore };
        hint.style.position = Position.Absolute;
        hint.style.left = 0f; hint.style.right = 0f; hint.style.top = Length.Percent(60f);
        hint.style.unityTextAlign = TextAnchor.MiddleCenter;
        hint.style.fontSize = 13f; hint.style.letterSpacing = 1.5f; hint.style.unityFontStyleAndWeight = FontStyle.Bold;
        hint.style.color = Cream;
        layer.Add(hint);

        float radius = traceRadiusFraction * W;
        float kbProgress = 0f;
        while (trace.Progress < 1f)
        {
            var ptr = Pointer.current;
            if (ptr != null && ptr.press.isPressed)
            {
                Vector2 sp = ptr.position.ReadValue();
                Vector2 p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
                trace.Feed(p, radius);
            }
            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.isPressed || kb.enterKey.isPressed))
            {
                kbProgress += Time.unscaledDeltaTime / Mathf.Max(0.3f, keyboardTraceSeconds);
                trace.SetProgressAtLeast(kbProgress);
            }
            trace.Pulse = Time.unscaledTime;
            trace.MarkDirtyRepaint();
            pct.text = Mathf.RoundToInt(trace.Progress * 100f) + "%";
            yield return null;
        }

        // 6. done: white flash, shockwave, headline swap
        trace.Flash = 1f; trace.MarkDirtyRepaint();
        head.text = "BEAM ME UP!";
        hint.style.opacity = 0f;
        pct.style.opacity = 0f;
        shock.style.top = Length.Percent(42f);
        yield return Tween(0.35f, u => { trace.Flash = 1f - u; trace.MarkDirtyRepaint(); shock.style.opacity = 1f - u; float sk = 0.3f + 2.4f * u; shock.style.scale = new Scale(new Vector2(sk, sk)); });
        yield return new WaitForSecondsRealtime(0.4f);
        yield return Tween(0.25f, u => { trace.style.opacity = 1f - u; head.style.opacity = 1f - u; barTop.style.translate = new Translate(0f, Length.Percent(-100f * u)); barBot.style.translate = new Translate(0f, Length.Percent(100f * u)); });
        layer.RemoveFromHierarchy();
        foreach (var e in hidden) e.style.display = DisplayStyle.Flex;

        _challengeDone = true;
        _challengeRunning = false;
    }

    static IEnumerator Tween(float seconds, System.Action<float> step)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            step(Mathf.Clamp01(t / seconds));
            yield return null;
        }
        step(1f);
    }

    static float EaseOutCubic(float x) { x = Mathf.Clamp01(x); return 1f - Mathf.Pow(1f - x, 3f); }

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        x = Mathf.Clamp01(x);
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    /// <summary>
    /// The swipe hint: a small pointing hand that slides to the right with a
    /// motion trail, on a loop, until the player has swiped once; after that a
    /// smaller, quieter version. Drawn with Painter2D so it needs no font glyph.
    /// </summary>
    class SwipeHint : VisualElement
    {
        public float Phase;      // 0..1 along the loop
        public bool Subtle;

        public SwipeHint() { generateVisualContent += Draw; }

        static float EaseInOut(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            float w = resolvedStyle.width, h = resolvedStyle.height;
            float m = EaseInOut((Phase - 0.2f) / 0.5f);      // rest, slide, rest
            float travel = Subtle ? 14f : 30f;
            float x = w - 30f - travel + travel * m;
            float y = h * 0.5f;
            float scale = Subtle ? 0.75f : 1f;

            float trailA = Subtle ? 0f : Mathf.Sin(Mathf.Clamp01(m) * Mathf.PI);
            if (trailA > 0.02f)
            {
                p.lineCap = LineCap.Round;
                p.strokeColor = new Color(1f, 0.70f, 0.28f, 0.9f * trailA);
                p.lineWidth = 4f;
                p.BeginPath(); p.MoveTo(new Vector2(x - 34f * m - 6f, y + 4f)); p.LineTo(new Vector2(x - 6f, y + 4f)); p.Stroke();
                p.strokeColor = new Color(1f, 0.70f, 0.28f, 0.5f * trailA);
                p.lineWidth = 2.5f;
                p.BeginPath(); p.MoveTo(new Vector2(x - 26f * m - 6f, y - 4f)); p.LineTo(new Vector2(x - 6f, y - 4f)); p.Stroke();
            }

            var fill = new Color(1f, 0.965f, 0.882f);
            var ink = new Color(0.44f, 0.20f, 0.59f);
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            p.fillColor = fill;
            p.strokeColor = ink;
            p.lineWidth = 2f;

            float fw = 7f * scale, fh = 16f * scale;     // index finger
            float pw = 18f * scale, ph = 14f * scale;    // palm
            float top = y - 16f * scale;
            p.BeginPath();
            p.MoveTo(new Vector2(x - fw * 0.5f, top + fw * 0.5f));
            p.Arc(new Vector2(x, top + fw * 0.5f), fw * 0.5f, 180f, 360f);
            p.LineTo(new Vector2(x + fw * 0.5f, top + fh));
            p.LineTo(new Vector2(x - fw * 0.5f, top + fh));
            p.ClosePath(); p.Fill(); p.Stroke();

            float px0 = x - pw * 0.55f, py0 = top + fh - 2f;
            p.BeginPath();
            p.MoveTo(new Vector2(px0 + 4f, py0));
            p.LineTo(new Vector2(px0 + pw - 4f, py0));
            p.Arc(new Vector2(px0 + pw - 4f, py0 + 4f), 4f, 270f, 360f);
            p.LineTo(new Vector2(px0 + pw, py0 + ph - 5f));
            p.Arc(new Vector2(px0 + pw - 5f, py0 + ph - 5f), 5f, 0f, 90f);
            p.LineTo(new Vector2(px0 + 5f, py0 + ph));
            p.Arc(new Vector2(px0 + 5f, py0 + ph - 5f), 5f, 90f, 180f);
            p.LineTo(new Vector2(px0, py0 + 4f));
            p.Arc(new Vector2(px0 + 4f, py0 + 4f), 4f, 180f, 270f);
            p.ClosePath(); p.Fill(); p.Stroke();

            p.lineWidth = 1.5f;
            for (int i = 1; i <= 2; i++)
            {
                float kx = px0 + pw * (0.25f + 0.25f * i) + 2f;
                p.BeginPath(); p.MoveTo(new Vector2(kx, py0 + 1f)); p.LineTo(new Vector2(kx, py0 + 6f)); p.Stroke();
            }
        }
    }

    /// <summary>
    /// Draws the UFO outline (dome + saucer) with Painter2D: a dashed guide,
    /// the traced part lit in cyan, a pulsing ring at the start point.
    /// Feed() advances the trace when the finger is near the next points.
    /// </summary>
    class TraceView : VisualElement
    {
        readonly List<Vector2> _pts = new List<Vector2>();
        int _reached;            // number of points reached in order
        public float Pulse;
        public float Flash;

        public float Progress => _pts.Count <= 1 ? 1f : (float)_reached / (_pts.Count - 1);

        public TraceView() { generateVisualContent += Draw; }

        public void Build(float w, float h)
        {
            _pts.Clear();
            float cx = w * 0.5f, cy = h * 0.42f;
            float unit = w * 0.70f;          // outline width
            float r = unit * 0.25f;          // dome radius
            float rx = unit * 0.5f, ry = unit * 0.11f, sy = cy + unit * 0.09f;
            // dome: left base over the top to the right base
            for (int i = 0; i <= 16; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(180f, 360f, i / 16f);
                _pts.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
            }
            // saucer: from the right base round the bottom back to the left base
            for (int i = 1; i <= 30; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(-60f, 240f, i / 30f);
                _pts.Add(new Vector2(cx + Mathf.Cos(a) * rx, sy + Mathf.Sin(a) * ry));
            }
            _reached = 0;
        }

        public void Feed(Vector2 p, float radius)
        {
            // the finger may be a little ahead: accept up to 3 points forward
            for (int k = 3; k >= 1; k--)
            {
                int idx = _reached + k;
                if (idx < _pts.Count && (_pts[idx] - p).magnitude <= radius) { _reached = idx; return; }
            }
            if (_reached == 0 && (_pts[0] - p).magnitude <= radius * 1.4f) _reached = 1;
        }

        public void SetProgressAtLeast(float f)
        {
            int n = Mathf.RoundToInt(Mathf.Clamp01(f) * (_pts.Count - 1));
            if (n > _reached) _reached = n;
        }

        void Draw(MeshGenerationContext ctx)
        {
            if (_pts.Count < 2) return;
            var p = ctx.painter2D;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            // dashed guide
            p.strokeColor = new Color(1f, 0.965f, 0.882f, 0.8f);
            p.lineWidth = 3f;
            for (int i = 0; i + 1 < _pts.Count; i += 2)
            {
                p.BeginPath(); p.MoveTo(_pts[i]); p.LineTo(_pts[i + 1]); p.Stroke();
            }

            // lit part
            if (_reached > 0)
            {
                p.strokeColor = Color.Lerp(Cyan, Color.white, Flash);
                p.lineWidth = 6f + 6f * Flash;
                p.BeginPath(); p.MoveTo(_pts[0]);
                for (int i = 1; i <= _reached; i++) p.LineTo(_pts[i]);
                p.Stroke();
            }

            // start ring
            if (_reached == 0)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Pulse * 5f);
                p.strokeColor = new Color(1f, 1f, 1f, 0.6f + 0.4f * k);
                p.lineWidth = 3f;
                p.BeginPath(); p.Arc(_pts[0], 16f + 6f * k, 0f, 360f); p.Stroke();
            }
            else if (_reached < _pts.Count - 1)
            {
                // marker at the next point
                p.strokeColor = new Color(1f, 1f, 1f, 0.9f);
                p.lineWidth = 3f;
                p.BeginPath(); p.Arc(_pts[Mathf.Min(_pts.Count - 1, _reached + 1)], 10f, 0f, 360f); p.Stroke();
            }
        }
    }
}
