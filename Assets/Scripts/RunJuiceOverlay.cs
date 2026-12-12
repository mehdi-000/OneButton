using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Moment-to-moment tension & reward overlay shared across all game scenes:
/// - Close-call wobble saves ("PHEW! CLOSE!") when landing near maxLandingAngle
/// - Perfect-landing streaks ("HOT PAN! ×N") with micro-hitstop and camera shake
/// - Skin milestone unlock toasts ("NEW SKIN: HAT!") driven by <see cref="SkinUnlocks"/>
/// </summary>
public sealed class RunJuiceOverlay : MonoBehaviour
{
    static readonly Color Ink = new Color32(59, 33, 96, 255);
    static readonly Color Cream = new Color32(255, 243, 220, 255);
    static readonly Color HotOrange = new Color32(255, 162, 56, 255);
    static readonly Color CloseMint = new Color32(158, 240, 214, 255);
    static readonly Color UnlockGold = new Color32(255, 214, 92, 255);

    VisualElement _layer;
    VisualElement _comboPanel;
    Label _callout;
    Label _toast;
    CameraHeightZoom _zoom;

    readonly Queue<string> _toastQueue = new();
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

        _toast = MakeStickerLabel(UnlockGold, 18, -1.5f);
        _toast.style.marginTop = Length.Percent(10);
        _toast.style.display = DisplayStyle.None;
        _layer.Add(_toast);

        _callout = MakeStickerLabel(HotOrange, 24, -4f);
        _callout.style.position = Position.Absolute;
        _callout.style.top = Length.Percent(34);
        _callout.style.display = DisplayStyle.None;
        _layer.Add(_callout);

        uiRoot.Add(_layer);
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
        _toastQueue.Enqueue(Loc.Format("unlock_toast", def.DisplayName));
        if (_toastRoutine == null && _toast != null)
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
            string msg = _toastQueue.Dequeue();
            _toast.text = msg;
            _toast.style.display = DisplayStyle.Flex;
            _toast.style.opacity = 0f;

            const float inTime = 0.2f;
            const float holdTime = 2.0f;
            const float outTime = 0.3f;

            float t = 0f;
            while (t < inTime)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / inTime);
                _toast.style.opacity = u;
                _toast.style.translate = new Translate(0f, Mathf.Lerp(-24f, 0f, 1f - Mathf.Pow(1f - u, 3f)));
                yield return null;
            }
            _toast.style.opacity = 1f;
            _toast.style.translate = new Translate(0f, 0f);

            yield return new WaitForSecondsRealtime(holdTime);

            t = 0f;
            while (t < outTime)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / outTime);
                _toast.style.opacity = 1f - u;
                _toast.style.translate = new Translate(0f, -16f * u);
                yield return null;
            }

            _toast.style.display = DisplayStyle.None;
        }
        _toastRoutine = null;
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
