using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UIElements;

public partial class CrazyPanDogUIController
{
    // ───────── options ─────────

    void OnOptionsClicked()
    {
        OpenOverlay(_optionsOverlay);
    }

    Button _btnShare, _btnGameCenter;
    bool _sharing;

    /// <summary>
    /// Controls added in code next to the UXML ones: the speaker icon on the
    /// sound switch, Game Center in the scores, share on the game-over card.
    /// </summary>
    void BuildExtraControls()
    {
        if (_btnSoundToggle != null && _btnSoundToggle.userData == null)
        {
            _btnSoundToggle.userData = true;
            _btnSoundToggle.generateVisualContent += DrawSpeaker;
        }
        RefreshSoundUI();

        foreach (var x in new[] { _btnPlayerX, _btnOptionsX, _btnScoresX })
        {
            if (x == null || x.userData != null) continue;
            x.userData = true;
            x.generateVisualContent += DrawCross;
        }

        if (_btnPlayerEdit != null && _btnPlayerEdit.userData == null)
        {
            _btnPlayerEdit.userData = true;
            _btnPlayerEdit.generateVisualContent += DrawPen;
        }

        if (_btnGameCenter == null && PlatformServices.GameCenterEnabled
            && _btnLeaderboardClose != null && _btnLeaderboardClose.parent != null)
        {
            var panel = _btnLeaderboardClose.parent;
            _btnGameCenter = MakeTextButton("<u>GAME CENTER</u>", "leaderboard-gc", "leaderboard-gc-label");
            _btnGameCenter.clicked += PlatformServices.ShowLeaderboard;
            panel.Insert(panel.IndexOf(_btnLeaderboardClose), _btnGameCenter);
        }

        if (_btnShare == null && PlatformServices.CanShare
            && _btnGameOverRestart != null && _btnGameOverRestart.parent != null)
        {
            // An icon beside TRY AGAIN: the card stays one row of buttons tall.
            _btnShare = new Button();
            _btnShare.AddToClassList("game-over-share-btn");
            _btnShare.AddToClassList("stamp");
            _btnShare.generateVisualContent += DrawShareIcon;
            _btnShare.clicked += OnShareClicked;
            _btnGameOverRestart.parent.Add(_btnShare);
        }

        AddStampLines(_ui != null ? _ui.rootVisualElement : null);
    }

    // Rubber-stamp buttons carry a second ink line just inside the border.
    // UI Toolkit has no inset box-shadow, so it is an extra child.
    static void AddStampLines(VisualElement root)
    {
        root?.Query(className: "stamp").ForEach(stamp =>
        {
            if (stamp.Q(className: "stamp-line") != null) return;
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("stamp-line");
            stamp.Insert(0, line);
        });
    }

    static Button MakeTextButton(string text, string buttonClass, string labelClass)
    {
        var button = new Button();
        button.AddToClassList(buttonClass);
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.AddToClassList(labelClass);
        button.Add(label);
        return button;
    }

    static readonly Color StickerInk = new Color(59f / 255f, 33f / 255f, 96f / 255f);

    // A speaker with sound waves, or with a cross when muted. Drawn rather than
    // shipped as a texture so it stays sharp at any panel scale.
    static void DrawSpeaker(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) / 37f;   // 24-unit icon in the 37 px inside the switch
        var o = new Vector2(r.center.x - 12f * s, r.center.y - 12f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.fillColor = StickerInk;
        p.lineWidth = 2.2f * s;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;

        p.BeginPath();
        p.MoveTo(P(3.5f, 9.5f)); p.LineTo(P(7.5f, 9.5f)); p.LineTo(P(12.5f, 5f));
        p.LineTo(P(12.5f, 19f)); p.LineTo(P(7.5f, 14.5f)); p.LineTo(P(3.5f, 14.5f));
        p.ClosePath();
        p.Fill();

        p.BeginPath();
        if (AudioManagerScript.Muted)
        {
            p.MoveTo(P(15.5f, 9f)); p.LineTo(P(21f, 15f));
            p.MoveTo(P(21f, 9f)); p.LineTo(P(15.5f, 15f));
        }
        else
        {
            p.Arc(P(12.5f, 12f), 4.5f * s, -50f, 50f);
            p.Stroke();
            p.BeginPath();
            p.Arc(P(12.5f, 12f), 8.5f * s, -50f, 50f);
        }
        p.Stroke();
    }

    static void DrawCross(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float h = Mathf.Min(r.width, r.height) / 6f;
        var c = r.center;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.6f;
        p.lineCap = LineCap.Round;
        p.BeginPath();
        p.MoveTo(c + new Vector2(-h, -h)); p.LineTo(c + new Vector2(h, h));
        p.MoveTo(c + new Vector2(h, -h)); p.LineTo(c + new Vector2(-h, h));
        p.Stroke();
    }

    // A pencil on the edit-name button.
    static void DrawPen(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) * 0.68f / 16f;
        var o = new Vector2(r.center.x - 8f * s, r.center.y - 8f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.2f * s;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(P(3f, 13f)); p.LineTo(P(4.2f, 9.4f)); p.LineTo(P(10.5f, 3f));
        p.LineTo(P(13f, 5.5f)); p.LineTo(P(6.6f, 11.8f));
        p.ClosePath();
        p.Stroke();
    }

    // Arrow up out of an open box, the share sign people know from their phone.
    static void DrawShareIcon(MeshGenerationContext ctx)
    {
        var r = ctx.visualElement.contentRect;
        float s = Mathf.Min(r.width, r.height) / 44f;   // 24-unit icon in the 44 px inside the button
        var o = new Vector2(r.center.x - 12f * s, r.center.y - 12f * s);
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        var p = ctx.painter2D;
        p.strokeColor = StickerInk;
        p.lineWidth = 2.4f * s;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(P(12f, 15f)); p.LineTo(P(12f, 3.5f));
        p.MoveTo(P(7.5f, 8f)); p.LineTo(P(12f, 3.5f)); p.LineTo(P(16.5f, 8f));
        p.MoveTo(P(5f, 12f)); p.LineTo(P(5f, 19.5f)); p.LineTo(P(19f, 19.5f)); p.LineTo(P(19f, 12f));
        p.Stroke();
    }

    void RefreshSoundUI()
    {
        bool muted = AudioManagerScript.Muted;
        _soundRow?.EnableInClassList("sound-muted", muted);
        if (_labelSoundPct != null)
            _labelSoundPct.text = muted ? Loc.Get("options_sound_off") : Mathf.RoundToInt(_sliderSound != null ? _sliderSound.value : 0f).ToString();
        _btnSoundToggle?.MarkDirtyRepaint();
    }

    void OnSoundToggleClicked()
    {
        AudioManagerScript.Muted = !AudioManagerScript.Muted;
        RefreshSoundUI();
        PlayerPrefs.Save();
    }

    void OnShareClicked()
    {
        if (_sharing) return;
        StartCoroutine(ShareScoreCard());
    }

    // The picture is the screen as it stands: the score card over the frozen
    // crash, which is the moment worth showing someone.
    IEnumerator ShareScoreCard()
    {
        _sharing = true;
        yield return new WaitForEndOfFrame();
        var shot = ScreenCapture.CaptureScreenshotAsTexture();
        string path = System.IO.Path.Combine(Application.temporaryCachePath, "crazypandog-score.png");
        System.IO.File.WriteAllBytes(path, shot.EncodeToPNG());
        Destroy(shot);

        string text = useFiniteEndMode
            ? "Crazy PanDog"
            : $"{_runScore:N0} points in Crazy PanDog. Beat that.";
        if (!string.IsNullOrEmpty(PlatformServices.StoreUrl)) text += " " + PlatformServices.StoreUrl;
        PlatformServices.ShareImage(path, text);
        _sharing = false;
    }

    void OnOptionsCloseClicked()
    {
        CloseOverlay(_optionsOverlay);
        PlayerPrefs.Save();
    }

    // Plays the guided first jump again, straight from the options.
    void OnTutorialClicked()
    {
        FirstJumpGuide.Reset();
        CloseOverlay(_optionsOverlay);
        if (!_gameStarted) TransitionToGame();
    }

    // ───────── player ─────────

    void OnPlayerClicked()
    {
        RefreshPlayerStats();
        // The tree is rebuilt when the screen shape changes; a picker built on
        // the old card would be talking to elements nobody sees.
        if (_skinPickerCard != _playerOverlay && _playerOverlay != null)
        {
            var avatar = _playerOverlay.Q<VisualElement>(className: "player-avatar");
            _skinPicker = avatar != null ? new SkinPicker(avatar, DogBodySprite) : null;
            _skinPickerCard = _playerOverlay;
        }
        _skinPicker?.Refresh();
        OpenOverlay(_playerOverlay);
    }

    void OnPlayerCloseClicked()
    {
        CloseOverlay(_playerOverlay);
        RefreshProfileName();
        PlayerPrefs.Save();
    }

    /// <summary>The player's best entry on the local board: score and place.</summary>
    void RefreshPlayerStats()
    {
        string name = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));
        int count = PlayerPrefs.GetInt("LB_Count", 0);
        int bestRank = 0, bestScore = 0;
        // Entries are stored best first, so the first match is the best one.
        for (int i = 0; i < count; i++)
        {
            if (!string.Equals(PlayerPrefs.GetString($"LB_Name_{i}", "Player"), name,
                    System.StringComparison.OrdinalIgnoreCase)) continue;
            bestRank = i + 1;
            bestScore = PlayerPrefs.GetInt($"LB_Score_{i}", 0);
            break;
        }
        if (_playerBest != null)
        {
            _playerBest.text = bestRank > 0 ? FormatScore(bestScore) : "\u2013";
            // A third of the card fits five digits at the tile's size; longer scores step down.
            _playerBest.style.fontSize = _playerBest.text.Length > 5 ? new StyleLength(20f) : new StyleLength(StyleKeyword.Null);
        }
        if (_playerRank != null) _playerRank.text = bestRank > 0 ? $"#{bestRank}" : "\u2013";
        if (_playerRuns != null) _playerRuns.text = PlayerPrefs.GetInt("RunsFinished", 0).ToString();
        if (_playerNameLabel != null) _playerNameLabel.text = name;
    }

    void OnSoundSliderChanged(ChangeEvent<float> evt)
    {
        // Moving the slider is a wish to hear something.
        if (AudioManagerScript.Muted && evt.newValue > 0f)
            AudioManagerScript.Muted = false;
        AudioManagerScript.SetSoundVolume(evt.newValue);
        RefreshSoundUI();
    }

    void OnPlayerNameChanged(ChangeEvent<string> evt)
    {
        string name = SanitisePlayerName(evt.newValue);
        // Write back so the field itself shows the truncation — otherwise the
        // player keeps typing into a value that is silently cut on save.
        if (_inputPlayerName != null && _inputPlayerName.value != name)
            _inputPlayerName.SetValueWithoutNotify(name);
        PlayerPrefs.SetString("PlayerName", name);
        RefreshProfileName();
        RefreshPlayerStats();
    }

    /// <summary>
    /// Single gate for every player name that reaches storage or the
    /// leaderboard. This used to live only in ApplyEnteredName, which the
    /// text field's own change handler bypassed — long names then overlapped
    /// the score column on the game-over board.
    /// </summary>
    public const int MaxPlayerNameLength = 12;

    static string SanitisePlayerName(string raw)
    {
        string name = string.IsNullOrWhiteSpace(raw) ? "Player" : raw.Trim();
        if (name.Length > MaxPlayerNameLength)
            name = name.Substring(0, MaxPlayerNameLength);
        return name;
    }

    void ApplySoundVolume(float val)
    {
        AudioManagerScript.ApplySoundVolume(val);
    }

    // ───────── leaderboard ─────────

    void OnLeaderboardClicked()
    {
        PopulateLeaderboard(_leaderboardList,
            SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player")));
        OpenOverlay(_leaderboardOverlay);
    }

    void OnLeaderboardCloseClicked()
    {
        CloseOverlay(_leaderboardOverlay);
    }

    void PopulateLeaderboard(
        VisualElement list,
        string highlightPlayerName = null,
        int centerRank = 0,
        int aboveCount = 0,
        int belowCount = 0)
    {
        if (list == null) return;
        if (useFiniteEndMode)
        {
            PopulateTimeLeaderboard(list, highlightPlayerName, centerRank, aboveCount, belowCount);
            return;
        }
        list.Clear();

        int count = PlayerPrefs.GetInt("LB_Count", 0);
        bool compact = aboveCount > 0 || belowCount > 0;
        if (count == 0)
        {
            var empty = new Label("No scores yet.\nLand on your butt and get on the board!");
            empty.AddToClassList("leaderboard-empty");
            list.Add(empty);
            return;
        }

        int maxShown = Mathf.Min(count, 10);
        bool IsYou(int i, string entryName) =>
            (centerRank > 0 && i + 1 == centerRank)
            || (centerRank == 0 && !string.IsNullOrEmpty(highlightPlayerName)
                && string.Equals(entryName, highlightPlayerName, System.StringComparison.OrdinalIgnoreCase));

        if (compact)
        {
            // Game over: only the player above you, you, and the player below.
            int startIndex = 0, endIndex = Mathf.Min(maxShown, 3) - 1;
            if (centerRank > 0)
            {
                int playerIndex = centerRank - 1;
                startIndex = Mathf.Max(0, playerIndex - aboveCount);
                endIndex = Mathf.Min(maxShown - 1, playerIndex + belowCount);
            }
            for (int i = startIndex; i <= endIndex; i++)
            {
                string entryName = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
                var row = MakeLeaderboardRow(i, entryName, PlayerPrefs.GetInt($"LB_Score_{i}", 0));
                bool you = IsYou(i, entryName);
                row.AddToClassList(you ? "leaderboard-row-you" : "leaderboard-row-dim");
                list.Add(row);
            }
            return;
        }

        // Scores screen: the top three on a podium (2 - 1 - 3), the rest below it.
        var podium = new VisualElement();
        podium.AddToClassList("podium");
        foreach (int i in new[] { 1, 0, 2 })
        {
            var col = new VisualElement();
            col.AddToClassList("podium-col");
            col.AddToClassList($"podium-col--{i + 1}");
            if (i < maxShown)
            {
                string entryName = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
                if (IsYou(i, entryName)) col.AddToClassList("podium-you");
                var medal = new VisualElement();
                medal.AddToClassList("podium-medal");
                var who = new Label(entryName);
                who.AddToClassList("podium-name");
                var pts = new Label(FormatScore(PlayerPrefs.GetInt($"LB_Score_{i}", 0)));
                pts.AddToClassList("podium-score");
                col.Add(medal);
                col.Add(who);
                col.Add(pts);
            }
            var block = new VisualElement();
            block.AddToClassList("podium-block");
            var place = new Label((i + 1).ToString());
            place.AddToClassList("podium-block-label");
            block.Add(place);
            col.Add(block);
            podium.Add(col);
        }
        list.Add(podium);

        var rest = new VisualElement();
        rest.AddToClassList("leaderboard-rest");
        for (int i = 3; i < maxShown; i++)
        {
            string entryName = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
            var row = MakeLeaderboardRow(i, entryName, PlayerPrefs.GetInt($"LB_Score_{i}", 0));
            if (IsYou(i, entryName)) row.AddToClassList("leaderboard-row-you");
            rest.Add(row);
        }
        list.Add(rest);
    }

    static VisualElement MakeLeaderboardRow(int index, string entryName, int score)
    {
        var row = new VisualElement();
        row.AddToClassList("leaderboard-row");
        var rankLabel = new Label($"#{index + 1}");
        rankLabel.AddToClassList("leaderboard-rank");
        var nameLabel = new Label(entryName);
        nameLabel.AddToClassList("leaderboard-name");
        var sc = new Label(FormatScore(score));
        sc.AddToClassList("leaderboard-score");
        row.Add(rankLabel);
        row.Add(nameLabel);
        row.Add(sc);
        return row;
    }

    /// <returns>1-based rank if the score made the top 10, otherwise 0.</returns>
    int SaveScoreToLeaderboard(int score)
    {
        if (score <= 0) return 0;

        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));

        int count = PlayerPrefs.GetInt("LB_Count", 0);
        int maxEntries = 10;

        int[] scores = new int[count];
        string[] names = new string[count];
        for (int i = 0; i < count; i++)
        {
            scores[i] = PlayerPrefs.GetInt($"LB_Score_{i}", 0);
            names[i] = PlayerPrefs.GetString($"LB_Name_{i}", "Player");
        }

        int insertIdx = count;
        for (int i = 0; i < count; i++)
        {
            if (score > scores[i]) { insertIdx = i; break; }
        }

        if (insertIdx >= maxEntries)
            return 0;

        int newCount = Mathf.Min(count + 1, maxEntries);
        PlayerPrefs.SetInt("LB_Count", newCount);

        for (int i = newCount - 1; i > insertIdx; i--)
        {
            int prev = (i - 1 >= 0 && i - 1 < count) ? scores[i - 1] : 0;
            string prevName = (i - 1 >= 0 && i - 1 < count) ? names[i - 1] : "Player";
            PlayerPrefs.SetInt($"LB_Score_{i}", prev);
            PlayerPrefs.SetString($"LB_Name_{i}", prevName);
        }

        PlayerPrefs.SetInt($"LB_Score_{insertIdx}", score);
        PlayerPrefs.SetString($"LB_Name_{insertIdx}", playerName);
        PlayerPrefs.Save();

        return insertIdx < maxEntries ? insertIdx + 1 : 0;
    }

}
