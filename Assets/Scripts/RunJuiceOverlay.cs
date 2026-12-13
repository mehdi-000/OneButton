using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Moment-to-moment tension & reward overlay shared across all game scenes:
/// - Close-call wobble saves ("PHEW! CLOSE!") when landing near maxLandingAngle
/// - Perfect-landing streaks ("HOT PAN! ×N") with micro-hitstop, camera shake & combo glow
/// - Skin milestone unlock sticker badge with live dog+skin preview & corner sparkles
/// </summary>
public sealed class RunJuiceOverlay : MonoBehaviour
{
    static readonly Color Ink = new Color32(59, 33, 96, 255);
    static readonly Color HotOrange = new Color32(255, 162, 56, 255);
    static readonly Color CloseMint = new Color32(158, 240, 214, 255);
    static readonly Color SparkGold = new Color32(255, 214, 72, 255);

    VisualElement _layer;
    VisualElement _comboPanel;
    Label _callout;
    VisualElement _toastCard;
    VisualElement _toastDog;
    Label _toastKicker;
    Label _toastTitle;
    VisualElement _sparkLeft;
    VisualElement _sparkRight;
    CameraHeightZoom _zoom;
    Sprite _cachedDogBody;

    readonly Queue<SkinUnlocks.SkinDef> _toastQueue = new();
    Coroutine _calloutRoutine;
    Coroutine _toastRoutine;
    Coroutine _hitstopRoutine;

    bool _runActive;
    int _perfectStreak;

    public int PerfectStreak => _perfectStreak;
    public bool IsHotPan => _perfectStreak >= 2;

    public void Attach(VisualElement uiRoot)
    {
        if (uiRoot == null || _layer != null) return;
        _comboPanel = uiRoot.Q<VisualElement>("combo-panel");

        _layer = new VisualElement { name = "run-juice-layer", pickingMode = PickingMode.Ignore };
        _layer.style.position = Position.Absolute;
        _layer.style.left = 0;
        _layer.style.right = 0;
        _layer.style.top = 0;
        _layer.style.bottom = 0;
        _layer.style.alignItems = Align.Center;
        _layer.style.justifyContent = Justify.FlexStart;

        BuildUnlockToast();
        _layer.Add(_toastCard);

        _callout = MakeStickerLabel(HotOrange, 24, -4f);
        _callout.style.position = Position.Absolute;
        _callout.style.top = Length.Percent(34);
        _callout.style.display = DisplayStyle.None;
        _layer.Add(_callout);

        uiRoot.Add(_layer);
    }

    void BuildUnlockToast()
    {
        _toastCard = new VisualElement { name = "skin-unlock-toast", pickingMode = PickingMode.Ignore };
        _toastCard.AddToClassList("skin-unlock-toast");
        _toastCard.style.display = DisplayStyle.None;

        var badge = new VisualElement { pickingMode = PickingMode.Ignore };
        badge.AddToClassList("skin-unlock-badge");
        _toastDog = new VisualElement { pickingMode = PickingMode.Ignore };
        _toastDog.AddToClassList("skin-unlock-dog");
        badge.Add(_toastDog);

        var copy = new VisualElement { pickingMode = PickingMode.Ignore };
        copy.AddToClassList("skin-unlock-copy");
        _toastKicker = new Label { pickingMode = PickingMode.Ignore };
        _toastKicker.AddToClassList("skin-unlock-kicker");
        _toastTitle = new Label { pickingMode = PickingMode.Ignore };
        _toastTitle.AddToClassList("skin-unlock-title");
        copy.Add(_toastKicker);
        copy.Add(_toastTitle);

        _sparkLeft = MakeSpark(-12f, -12f, 24f);
        _sparkRight = MakeSpark(float.NaN, -10f, 20f);
        _sparkRight.style.right = -10f;

        _toastCard.Add(badge);
        _toastCard.Add(copy);
        _toastCard.Add(_sparkLeft);
        _toastCard.Add(_sparkRight);
    }

    void OnEnable()
    {
        _zoom = FindAnyObjectByType<CameraHeightZoom>();
        GameplayEventBus.TrampolineLanding += OnLanding;
        GameplayEventBus.PartnersUnlocked += OnPartnersUnlocked;
        SkinUnlocks.SkinUnlocked += OnSkinUnlocked;
    }

    void OnDisable()
    {
        GameplayEventBus.TrampolineLanding -= OnLanding;
        GameplayEventBus.PartnersUnlocked -= OnPartnersUnlocked;
        SkinUnlocks.SkinUnlocked -= OnSkinUnlocked;
        if (_hitstopRoutine != null)
        {
            StopCoroutine(_hitstopRoutine);
            _hitstopRoutine = null;
            if (Time.timeScale < 0.2f) Time.timeScale = 1f;
        }
        _layer?.RemoveFromHierarchy();
        _layer = null;
    }

    void Update()
    {
        bool started = CrazyPanDogUIController.GameStarted;
        if (started && !_runActive)
        {
            _runActive = true;
            _perfectStreak = 0;
            UpdateHotPanVisual();
            SkinUnlocks.ResetRun();
        }
        else if (!started && _runActive)
        {
            _runActive = false;
            _perfectStreak = 0;
            UpdateHotPanVisual();
        }

        if (_runActive)
            SkinUnlocks.RecordPeakHeight(GameplayEventBus.PeakHeightAbovePlaySurface);
    }

    void OnPartnersUnlocked(int count)
    {
        if (!_runActive) return;
        SkinUnlocks.RecordPartnerUnlocked(count);
    }

    void OnLanding(TrampolineLandingInfo info)
    {
        if (!_runActive) return;

        SkinUnlocks.RecordLanding(info);

        if (!info.WasCleanLanding)
        {
            _perfectStreak = 0;
            UpdateHotPanVisual();
            return;
        }

        if (info.WasPerfectLanding)
        {
            _perfectStreak++;
            UpdateHotPanVisual();
            if (_perfectStreak >= 2)
            {
                ShowCallout(Loc.Format("callout_hot_pan", _perfectStreak), HotOrange, -4f);
                if (_zoom != null) _zoom.TriggerShake(Mathf.Min(0.6f, 0.25f + 0.08f * _perfectStreak), 0.18f);
                if (_perfectStreak >= 3) TriggerMicroHitstop(0.035f);
            }
        }
        else
        {
            _perfectStreak = 0;
            UpdateHotPanVisual();
            if (info.WasCloseCall)
            {
                ShowCallout(Loc.Get("callout_close_call"), CloseMint, 4f);
                if (_zoom != null) _zoom.TriggerShake(0.28f, 0.16f);
            }
        }
    }

    void UpdateHotPanVisual()
    {
        _comboPanel?.EnableInClassList("combo-panel--hot", _perfectStreak >= 2);
    }

    void OnSkinUnlocked(SkinUnlocks.SkinDef def)
    {
        _toastQueue.Enqueue(def);
        if (_toastRoutine == null && _toastCard != null)
            _toastRoutine = StartCoroutine(DrainToasts());
    }

    void ShowCallout(string text, Color bg, float tiltDeg)
    {
        if (_callout == null) return;
        if (_calloutRoutine != null) StopCoroutine(_calloutRoutine);
        _calloutRoutine = StartCoroutine(AnimateCallout(text, bg, tiltDeg));
    }

    IEnumerator AnimateCallout(string text, Color bg, float tiltDeg)
    {
        _callout.text = text;
        _callout.style.backgroundColor = bg;
        _callout.style.rotate = new Rotate(new Angle(tiltDeg, AngleUnit.Degree));
        _callout.style.display = DisplayStyle.Flex;
        _callout.style.opacity = 1f;

        const float popTime = 0.16f;
        const float holdTime = 0.65f;
        const float fadeTime = 0.25f;

        float t = 0f;
        while (t < popTime)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / popTime);
            float s = Mathf.LerpUnclamped(0.45f, 1.08f, 1f - Mathf.Pow(1f - u, 3f));
            _callout.style.scale = new Scale(new Vector3(s, s, 1f));
            yield return null;
        }
        _callout.style.scale = new Scale(Vector3.one);

        t = 0f;
        while (t < holdTime)
        {
            t += Time.unscaledDeltaTime;
            float lift = -14f * (t / holdTime);
            _callout.style.translate = new Translate(0f, lift);
            yield return null;
        }

        t = 0f;
        while (t < fadeTime)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fadeTime);
            _callout.style.opacity = 1f - u;
            _callout.style.translate = new Translate(0f, -14f - 18f * u);
            yield return null;
        }

        _callout.style.display = DisplayStyle.None;
        _callout.style.translate = new Translate(0f, 0f);
        _calloutRoutine = null;
    }

    IEnumerator DrainToasts()
    {
        while (_toastQueue.Count > 0)
        {
            var def = _toastQueue.Dequeue();
            _toastKicker.text = Loc.Get("unlock_kicker");
            _toastTitle.text = def.DisplayName + "!";
            DogSkinView.Show(_toastDog, FindDogBodySprite(), DogSkins.Load(def.Id));

            _toastCard.style.display = DisplayStyle.Flex;
            _toastCard.style.opacity = 0f;

            const float inTime = 0.26f;
            const float holdTime = 2.2f;
            const float outTime = 0.3f;

            float t = 0f;
            while (t < inTime)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / inTime);
                float c = 2.2f;
                float overshoot = 1f + (c + 1f) * Mathf.Pow(u - 1f, 3f) + c * Mathf.Pow(u - 1f, 2f);
                float sc = Mathf.LerpUnclamped(0.55f, 1f, overshoot);
                _toastCard.style.opacity = Mathf.Clamp01(u * 2.5f);
                _toastCard.style.scale = new Scale(new Vector3(sc, sc, 1f));
                _toastCard.style.translate = new Translate(0f, Mathf.Lerp(-28f, 0f, 1f - Mathf.Pow(1f - u, 3f)));
                yield return null;
            }
            _toastCard.style.opacity = 1f;
            _toastCard.style.scale = new Scale(Vector3.one);
            _toastCard.style.translate = new Translate(0f, 0f);

            t = 0f;
            while (t < holdTime)
            {
                t += Time.unscaledDeltaTime;
                float pulse = 0.9f + 0.22f * Mathf.Sin(t * 7f);
                _sparkLeft.style.scale = new Scale(new Vector3(pulse, pulse, 1f));
                _sparkLeft.style.rotate = new Rotate(new Angle(t * 45f, AngleUnit.Degree));
                float pulseR = 0.9f + 0.22f * Mathf.Sin(t * 7f + 1.5f);
                _sparkRight.style.scale = new Scale(new Vector3(pulseR, pulseR, 1f));
                _sparkRight.style.rotate = new Rotate(new Angle(-t * 50f, AngleUnit.Degree));
                yield return null;
            }

            t = 0f;
            while (t < outTime)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / outTime);
                _toastCard.style.opacity = 1f - u;
                _toastCard.style.translate = new Translate(0f, -20f * u);
                yield return null;
            }

            _toastCard.style.display = DisplayStyle.None;
        }
        _toastRoutine = null;
    }

    Sprite FindDogBodySprite()
    {
        if (_cachedDogBody != null) return _cachedDogBody;
        var dog = FindAnyObjectByType<PlayerController>();
        if (dog == null) return null;
        SpriteRenderer best = null;
        float bestArea = 0f;
        foreach (var sr in dog.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr.sprite == null || sr.name.StartsWith("butt-show-") || sr.name == "Skin") continue;
            float a = sr.sprite.rect.width * sr.sprite.rect.height;
            if (a > bestArea) { bestArea = a; best = sr; }
        }
        _cachedDogBody = best != null ? best.sprite : null;
        return _cachedDogBody;
    }

    void TriggerMicroHitstop(float seconds)
    {
        // Only apply hitstop during normal-speed play so we never disturb pause/slow-mo.
        if (Mathf.Abs(Time.timeScale - 1f) > 0.05f || CrazyPanDogUIController.InputBlocked) return;
        if (_hitstopRoutine != null) StopCoroutine(_hitstopRoutine);
        _hitstopRoutine = StartCoroutine(MicroHitstop(seconds));
    }

    IEnumerator MicroHitstop(float seconds)
    {
        Time.timeScale = 0.08f;
        yield return new WaitForSecondsRealtime(seconds);
        if (Mathf.Approximately(Time.timeScale, 0.08f) && !CrazyPanDogUIController.InputBlocked)
            Time.timeScale = 1f;
        _hitstopRoutine = null;
    }

    static VisualElement MakeSpark(float left, float top, float size)
    {
        var el = new VisualElement { pickingMode = PickingMode.Ignore };
        el.style.position = Position.Absolute;
        if (!float.IsNaN(left)) el.style.left = left;
        el.style.top = top;
        el.style.width = size;
        el.style.height = size;
        el.generateVisualContent += DrawSparkStar;
        return el;
    }

    static void DrawSparkStar(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        var c = r.center;
        float rad = Mathf.Min(r.width, r.height) * 0.46f;
        float inner = rad * 0.34f;
        var p = ctx.painter2D;
        p.fillColor = SparkGold;
        p.strokeColor = Ink;
        p.lineWidth = 2.4f;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        for (int i = 0; i < 8; i++)
        {
            float ang = i * Mathf.PI * 0.25f - Mathf.PI * 0.5f;
            float d = (i % 2 == 0) ? rad : inner;
            var pt = c + new Vector2(Mathf.Cos(ang) * d, Mathf.Sin(ang) * d);
            if (i == 0) p.MoveTo(pt);
            else p.LineTo(pt);
        }
        p.ClosePath();
        p.Fill();
        p.Stroke();
    }

    static Label MakeStickerLabel(Color bg, int fontSize, float tiltDeg)
    {
        var l = new Label { pickingMode = PickingMode.Ignore };
        var s = l.style;
        s.backgroundColor = bg;
        s.color = Ink;
        s.fontSize = fontSize;
        s.unityFontStyleAndWeight = FontStyle.Bold;
        s.paddingTop = 6;
        s.paddingBottom = 6;
        s.paddingLeft = 16;
        s.paddingRight = 16;
        s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 3;
        s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = Ink;
        s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 14;
        s.rotate = new Rotate(new Angle(tiltDeg, AngleUnit.Degree));
        s.unityTextAlign = TextAnchor.MiddleCenter;
        return l;
    }
}
