using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Applies the active <see cref="Loc"/> language to all static UXML labels in
/// <c>CrazyPanDogUI.uxml</c> and adds a Language toggle button inside the
/// Options overlay. Subscribes to <see cref="Loc.Changed"/> so switching
/// language updates every visible screen immediately.
/// </summary>
public sealed class UILocalizer : IDisposable
{
    readonly VisualElement _root;
    readonly Action _onRefreshExtra;
    Label _langCaption;
    Label _langBtnLabel;

    public UILocalizer(VisualElement root, Action onRefreshExtra = null)
    {
        _root = root;
        _onRefreshExtra = onRefreshExtra;
        BuildLanguageRow();
        Loc.Changed += Apply;
        Apply();
    }

    public void Dispose()
    {
        Loc.Changed -= Apply;
    }

    void BuildLanguageRow()
    {
        if (_root == null) return;
        var optionsOverlay = _root.Q<VisualElement>("options-overlay");
        var soundRow = optionsOverlay?.Q<VisualElement>("sound-row");
        var cardBody = soundRow?.parent;
        if (cardBody == null || cardBody.Q<VisualElement>("language-row") != null) return;

        int insertAt = cardBody.IndexOf(soundRow) + 1;

        _langCaption = new Label(Loc.Get("options_language"));
        _langCaption.AddToClassList("option-caption");
        _langCaption.style.marginTop = 8;

        var row = new VisualElement { name = "language-row" };
        row.AddToClassList("option-row");
        row.style.justifyContent = Justify.Center;
        row.style.marginBottom = 4;

        var btn = new Button(Loc.Toggle) { name = "btn-language-toggle" };
        btn.AddToClassList("overlay-close-btn");
        btn.AddToClassList("overlay-close-btn--light");
        btn.AddToClassList("stamp");
        btn.style.minWidth = 170;
        btn.style.height = 42;
        btn.style.marginTop = 0;

        _langBtnLabel = new Label(Loc.Get("options_lang_value")) { pickingMode = PickingMode.Ignore };
        _langBtnLabel.AddToClassList("overlay-close-label");
        _langBtnLabel.style.fontSize = 18;
        btn.Add(_langBtnLabel);
        row.Add(btn);

        cardBody.Insert(insertAt, _langCaption);
        cardBody.Insert(insertAt + 1, row);
    }

    public void Apply()
    {
        if (_root == null) return;

        // Start screen
        SetText(_root.Q<Label>("play-prompt-text"),
            Application.isMobilePlatform ? Loc.Get("prompt_hold_mobile") : Loc.Get("prompt_hold_desktop"));
        SetText(_root.Q<Label>("tutorial-hint"), Loc.Get("tutorial_hint"));
        SetButtonLabel(_root.Q<Button>("btn-options"), Loc.Get("btn_options"));
        SetButtonLabel(_root.Q<Button>("btn-leaderboard"), Loc.Get("btn_scores"));

        // Options overlay
        var options = _root.Q<VisualElement>("options-overlay");
        if (options != null)
        {
            SetText(options.Q<Label>(className: "overlay-title"), Loc.Get("options_title"));
            SetButtonLabel(options.Q<Button>("btn-tutorial"), Loc.Get("options_tutorial"));
            SetButtonLabel(options.Q<Button>("btn-options-close"), Loc.Get("options_back"));
            var captions = options.Query<Label>(className: "option-caption").ToList();
            if (captions.Count > 0) captions[0].text = Loc.Get("options_sound");
            if (_langCaption != null) _langCaption.text = Loc.Get("options_language");
            if (_langBtnLabel != null) _langBtnLabel.text = Loc.Get("options_lang_value");
            if (captions.Count > 0)
            {
                var last = captions[captions.Count - 1];
                if (last != _langCaption && last != captions[0])
                    last.text = Loc.Get("options_made_by");
            }
        }

        // Player overlay
        var player = _root.Q<VisualElement>("player-overlay");
        if (player != null)
        {
            SetText(player.Q<Label>(className: "overlay-title"), Loc.Get("player_title"));
            SetButtonLabel(player.Q<Button>("btn-player-close"), Loc.Get("player_done"));
            var statCaptions = player.Query<Label>(className: "stat-caption").ToList();
            if (statCaptions.Count >= 3)
            {
                statCaptions[0].text = Loc.Get("player_best");
                statCaptions[1].text = Loc.Get("player_rank");
                statCaptions[2].text = Loc.Get("player_runs");
            }
        }

        // Leaderboard overlay
        var lb = _root.Q<VisualElement>("leaderboard-overlay");
        if (lb != null)
        {
            SetText(lb.Q<Label>(className: "overlay-title"), Loc.Get("scores_title"));
            SetButtonLabel(lb.Q<Button>("btn-leaderboard-close"), Loc.Get("options_back"));
        }

        // Game Over overlay
        var go = _root.Q<VisualElement>("game-over-overlay");
        if (go != null)
        {
            SetText(go.Q<Label>("end-new-best"), Loc.Get("go_new_best"));
            SetText(go.Q<Label>("game-over-angle-safe"), Loc.Get("go_butt_first"));
            SetText(go.Q<Label>("game-over-rank-caption"), Loc.Get("go_your_rank"));
            SetButtonLabel(go.Q<Button>("btn-game-over-restart"), Loc.Get("go_try_again"));

            var heightChip = go.Q<VisualElement>("game-over-height-chip");
            SetText(heightChip?.Q<Label>(className: "stat-caption"), Loc.Get("go_max_height"));

            var timeRow = go.Q<VisualElement>("game-over-time-row");
            SetText(timeRow?.Q<Label>(className: "end-stat-label"), Loc.Get("go_time"));

            var extraStats = go.Q<VisualElement>("game-over-extra-stats");
            if (extraStats != null)
            {
                var labels = extraStats.Query<Label>(className: "end-stat-label").ToList();
                if (labels.Count >= 2)
                {
                    labels[0].text = Loc.Get("go_total_flips");
                    labels[1].text = Loc.Get("go_perfect");
                }
            }
        }

        // HUD
        SetText(_root.Q<Label>("combo-panel-caption"), Loc.Get("hud_combo"));
        SetText(_root.Q<Label>("score-sub-label"), Loc.Get("hud_flips"));

        // End credits
        var endOverlay = _root.Q<VisualElement>("game-end-overlay");
        if (endOverlay != null)
        {
            SetText(endOverlay.Q<Label>(className: "end-message-title"), Loc.Get("end_family"));
            SetText(endOverlay.Q<Label>(className: "end-credit-thanks"), Loc.Get("end_thanks"));
        }

        _onRefreshExtra?.Invoke();
    }

    static void SetText(Label label, string text)
    {
        if (label != null) label.text = text;
    }

    static void SetButtonLabel(Button btn, string text)
    {
        var label = btn?.Q<Label>();
        if (label != null) label.text = text;
    }
}
