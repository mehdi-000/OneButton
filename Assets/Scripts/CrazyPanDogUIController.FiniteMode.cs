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
    // ───────── finite-mode win flow ─────────

    void OnPerfectLandingForRun()
    {
        if (!_gameStarted || _gameWon) return;

        _runPerfectFlips++;
        _runPerfectStreak++;
        GameplayEventBus.RunPerfectFlips = _runPerfectFlips;

        if (useFiniteEndMode && !_perfectStreakMedalAwarded && _runPerfectStreak >= 10)
        {
            _perfectStreakMedalAwarded = true;
            NewgroundsApi.UnlockPerfectStreakX10();
        }
    }

    void TriggerGameWon()
    {
        if (_gameWon) return;
        _gameWon = true;

        float runTime = Mathf.Max(0f, Time.unscaledTime - _runStartTime);
        int rank = SaveTimeToLeaderboard(runTime, _totalFlips, _runPerfectFlips);

        _winRunTime = runTime;
        _winFlips = _totalFlips;
        _winPerfect = _runPerfectFlips;
        _winRank = rank;

        GameplayEventBus.RunFinishTime = runTime;
        GameplayEventBus.RunFlips = _totalFlips;
        GameplayEventBus.RunPerfectFlips = _runPerfectFlips;
        GameplayEventBus.RaiseGameWon();

        SubmitWinToNewgrounds(runTime);

        // Cut HUD-driven input; only the win-flow screens accept input from here.
        InputBlocked = true;
        if (playerController != null)
        {
            playerController.SetFlipInputManaged(true);
        }

        if (_worldFlipComboTransform != null)
            _worldFlipComboTransform.gameObject.SetActive(false);

        ResolveEndSequenceRefs();

        if (_gameOverDelayRoutine != null) StopCoroutine(_gameOverDelayRoutine);
        if (_gameOverRevealRoutine != null) StopCoroutine(_gameOverRevealRoutine);
        HideElement(_gameOverOverlay);
        _gameOverOpen = false;

        if (_endFlowRoutine != null) StopCoroutine(_endFlowRoutine);
        _endFlowRoutine = StartCoroutine(EndFlowRoutine());
    }

    void SubmitWinToNewgrounds(float runTime)
    {
        NewgroundsApi.SubmitTime(runTime);
        NewgroundsApi.UnlockReachTop();
        if (runTime < 60f)
            NewgroundsApi.UnlockSpeedrunUnder60();
        // All-perfect: every clean landing this run was perfect (no streak break happened).
        if (_runPerfectFlips > 0 && _runPerfectStreak == _runPerfectFlips)
            NewgroundsApi.UnlockAllPerfect();
    }

    void ResolveEndSequenceRefs()
    {
        if (endSequencePlayerRoot == null && playerController != null)
            endSequencePlayerRoot = playerController.PlayerRoot;

        if (ufoBeamTarget == null)
        {
            var ufo = GameObject.Find("Ufo");
            if (ufo != null)
            {
                var beam = ufo.transform.Find("Square");
                ufoBeamTarget = beam != null ? beam : ufo.transform;
            }
        }
    }

    Vector3 GetUfoBoardTarget(Vector3 fromPosition)
    {
        float targetY = fromPosition.y + Mathf.Max(5f, endUfoBoardRiseMeters);
        if (ufoBeamTarget != null)
            targetY = Mathf.Max(targetY, ufoBeamTarget.position.y + ufoBeamWorldOffset.y);
        return new Vector3(fromPosition.x, targetY, fromPosition.z);
    }

    IEnumerator PlayUfoBoardingAnimation()
    {
        if (endSequencePlayerRoot == null)
            yield break;

        Vector3 startPos = endSequencePlayerRoot.position;
        Vector3 startScale = endSequencePlayerRoot.localScale;
        Quaternion startRot = endSequencePlayerRoot.rotation;
        float startY = startPos.y;
        float targetY = GetUfoBoardTarget(startPos).y;
        float dur = Mathf.Max(0.5f, endUfoBoardSeconds);

        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            // Ease-in: slow start, accelerates upward into the beam like a suction pull.
            float eased = u * u * u;
            var pos = endSequencePlayerRoot.position;
            pos.y = Mathf.Lerp(startY, targetY, eased);
            endSequencePlayerRoot.position = pos;
            float scale = Mathf.Lerp(1f, endUfoBoardScaleEnd, eased);
            endSequencePlayerRoot.localScale = startScale * scale;
            endSequencePlayerRoot.rotation = Quaternion.Slerp(startRot, Quaternion.identity, eased);
            yield return null;
        }
    }

    /// <summary>
    /// Optional gate a scene can set before the finite ending's UFO boarding
    /// starts (the story mode runs its trace challenge here). While it returns
    /// false the end flow waits; the phase stays None, so the boarding skip does
    /// not fire. Null = no gate.
    /// </summary>
    public static System.Func<bool> EndFlowGate;

    IEnumerator EndFlowRoutine()
    {
        HideElement(_gameHud);
        HideElement(_gameOverOverlay);
        HideElement(_optionsOverlay);
        HideElement(_leaderboardOverlay);
        HideElement(_playerOverlay);
        HideElement(_cheeringCrowd);
        HideElement(_gameEndOverlay);
        HideElement(_gameEndCredits);

        while (EndFlowGate != null && !EndFlowGate())
            yield return null;

        // Phase 1: pandog gets sucked into the UFO (world stays visible).
        _endPhase = EndFlowPhase.UfoBoarding;
        if (endUfoBoardDelaySeconds > 0f)
            yield return new WaitForSecondsRealtime(endUfoBoardDelaySeconds);
        yield return PlayUfoBoardingAnimation();

        // Phase 2: credits screen. Freeze the world now that boarding is done.
        _endPhase = EndFlowPhase.Credits;
        Time.timeScale = 0f;
        GameplayEventBus.RaiseEndCreditsStarted();
        ShowElement(_gameEndOverlay);
        if (_gameEndOverlay != null)
        {
            _gameEndOverlay.pickingMode = PickingMode.Position;
            _gameEndOverlay.style.opacity = 0f;
        }
        ShowElement(_gameEndCredits);
        if (_gameEndCredits != null)
            _gameEndCredits.style.opacity = 0f;

        float fadeIn = Mathf.Max(0.01f, endOverlayFadeSeconds);
        float t = 0f;
        while (t < fadeIn)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fadeIn);
            if (_gameEndOverlay != null) _gameEndOverlay.style.opacity = u;
            if (_gameEndCredits != null) _gameEndCredits.style.opacity = u;
            yield return null;
        }
        if (_gameEndOverlay != null) _gameEndOverlay.style.opacity = 1f;
        if (_gameEndCredits != null) _gameEndCredits.style.opacity = 1f;

        float holdDur = Mathf.Max(1f, endCreditsHoldSeconds);
        t = 0f;
        while (t < holdDur)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        HideElement(_gameEndCredits);
        HideElement(_gameEndOverlay);

        StartFiniteWinReveal();
        _endFlowRoutine = null;
    }

    void SkipUfoBoardingToCredits()
    {
        if (_endFlowRoutine != null) StopCoroutine(_endFlowRoutine);
        _endFlowRoutine = null;
        _endFlowRoutine = StartCoroutine(CreditsFromUfoSkipRoutine());
    }

    IEnumerator CreditsFromUfoSkipRoutine()
    {
        _endPhase = EndFlowPhase.Credits;
        Time.timeScale = 0f;
        GameplayEventBus.RaiseEndCreditsStarted();
        ShowElement(_gameEndOverlay);
        ShowElement(_gameEndCredits);
        if (_gameEndOverlay != null) _gameEndOverlay.style.opacity = 1f;
        if (_gameEndCredits != null) _gameEndCredits.style.opacity = 1f;

        float holdDur = Mathf.Max(1f, endCreditsHoldSeconds);
        float t = 0f;
        while (t < holdDur)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        HideElement(_gameEndCredits);
        HideElement(_gameEndOverlay);
        StartFiniteWinReveal();
        _endFlowRoutine = null;
    }

    void SkipCreditsToReveal()
    {
        if (_endFlowRoutine != null) StopCoroutine(_endFlowRoutine);
        _endFlowRoutine = null;
        HideElement(_gameEndCredits);
        HideElement(_gameEndOverlay);
        StartFiniteWinReveal();
    }

    void StartFiniteWinReveal()
    {
        _endPhase = EndFlowPhase.Actions;
        _isFiniteWinReveal = true;

        HideElement(_cheeringCrowd);
        HideElement(_gameOverAngleRow);
        HideElement(_gameOverTimeRow);

        if (_gameOverScoreSub != null) _gameOverScoreSub.text = Loc.Get("go_time");
        if (_gameOverExtraStats != null) ShowElement(_gameOverExtraStats);
        if (_endStatFlips != null) _endStatFlips.text = _winFlips.ToString();
        if (_endStatPerfect != null) _endStatPerfect.text = _winPerfect.ToString();
        if (_endNewBest != null)
        {
            if (_winRank == 1) ShowElement(_endNewBest);
            else HideElement(_endNewBest);
        }

        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));
        PopulateLeaderboard(_gameOverLeaderboardList, playerName, _winRank, aboveCount: 2, belowCount: 2);

        ResetGameOverPresentation();

        ShowElement(_gameOverOverlay);
        if (_gameOverOverlay != null)
        {
            _gameOverOverlay.pickingMode = PickingMode.Position;
            _gameOverOverlay.BringToFront(); // raise above game-end-overlay's comic layer
        }
        _gameOverOpen = true;
        InputBlocked = true;

        if (_gameOverRevealRoutine != null) StopCoroutine(_gameOverRevealRoutine);
        // dummy runScore=1 so the "no height recorded" fallback branch isn't taken.
        _gameOverRevealRoutine = StartCoroutine(GameOverRevealRoutine(_winRunTime, 1, _winRank));
    }

    static string FormatRunTime(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        int m = (int)(seconds / 60f);
        float rest = seconds - m * 60f;
        return $"{m}:{rest:00.00}";
    }

    /// <summary>
    /// The crash explained: the dog at the angle it hit the pan next to the
    /// dog standing on its butt, so a new player sees what went wrong.
    /// </summary>
    void PopulateAngleRow()
    {
        if (_gameOverAngleRow == null) return;
        if (_isFiniteWinReveal || playerController == null)
        {
            HideElement(_gameOverAngleRow);
            return;
        }

        float angle = float.IsNaN(_lastFailAngle)
            ? playerController.LandingAngleDegreesFromUpright
            : _lastFailAngle;

        if (_gameOverAngleValue != null)
            _gameOverAngleValue.text = Loc.Format("go_you_angle", Mathf.RoundToInt(Mathf.Abs(angle)));
        if (_gameOverAngleSafe != null)
            _gameOverAngleSafe.text = Loc.Get("go_butt_first");

        var body = DogBodySprite();
        var skin = DogSkins.Load(DogSkins.Selected);
        foreach (var dog in new[] { _gameOverDogYou, _gameOverDogRight })
            DogSkinView.Show(dog, body, skin);
        // Unity's z angle turns counter-clockwise, UI Toolkit's rotate clockwise.
        if (_gameOverDogYou != null) _gameOverDogYou.style.rotate = new Rotate(-angle);

        ShowElement(_gameOverAngleRow);
    }

    Sprite DogBodySprite()
    {
        if (playerController == null) return null;
        // The body is the largest sprite on the dog; the title show's copies
        // and the rim are children with a prefix and never larger. The skin is
        // drawn on a full canvas and would win, so it is left out.
        SpriteRenderer best = null;
        float bestArea = 0f;
        foreach (var sr in playerController.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr.sprite == null || sr.name.StartsWith("butt-show-") || sr.name == "Skin") continue;
            float a = sr.sprite.rect.width * sr.sprite.rect.height;
            if (a > bestArea) { bestArea = a; best = sr; }
        }
        return best != null ? best.sprite : null;
    }

    const int GameOverTipRuns = 5;

    /// <summary>
    /// For the first few runs, one line under the comparison: why the crash
    /// happened, and the next thing to learn once landings work.
    /// </summary>
    void PopulateGameOverTip()
    {
        if (_gameOverTip == null) return;
        int runs = PlayerPrefs.GetInt("RunsFinished", 0) + 1;
        PlayerPrefs.SetInt("RunsFinished", runs);
        if (useFiniteEndMode)
        {
            HideElement(_gameOverTip);
            return;
        }
        if (runs > GameOverTipRuns)
        {
            if (SkinUnlocks.TryGetClosestLocked(out var def, out int cur, out int tgt, out string unit))
            {
                _gameOverTip.text = Loc.Format("go_next_skin", def.DisplayName, def.UnlockHint, cur, tgt + unit);
                ShowElement(_gameOverTip);
            }
            else
            {
                HideElement(_gameOverTip);
            }
            return;
        }
        bool fewSpins = _runCleanLandings == 0 || _runLandedFlips < _runCleanLandings;
        _gameOverTip.text = fewSpins
            ? Loc.Get("go_tip_few_spins")
            : Loc.Get("go_tip_angle");
        ShowElement(_gameOverTip);
    }

    // ───────── time-based leaderboard (finite mode) ─────────

    /// <returns>1-based rank if the time made the top 10, otherwise 0.</returns>
    int SaveTimeToLeaderboard(float runTimeSeconds, int flips, int perfectFlips)
    {
        int cs = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, runTimeSeconds) * 100f), 1, int.MaxValue);
        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));

        int count = PlayerPrefs.GetInt("LBT_Count", 0);
        const int maxEntries = 10;

        int[] times = new int[count];
        string[] names = new string[count];
        int[] flipsArr = new int[count];
        int[] perfectArr = new int[count];
        for (int i = 0; i < count; i++)
        {
            times[i] = PlayerPrefs.GetInt($"LBT_Time_{i}", int.MaxValue);
            names[i] = PlayerPrefs.GetString($"LBT_Name_{i}", "Player");
            flipsArr[i] = PlayerPrefs.GetInt($"LBT_Flips_{i}", 0);
            perfectArr[i] = PlayerPrefs.GetInt($"LBT_Perfect_{i}", 0);
        }

        int insertIdx = count;
        for (int i = 0; i < count; i++)
            if (cs < times[i]) { insertIdx = i; break; }

        if (insertIdx >= maxEntries) return 0;

        int newCount = Mathf.Min(count + 1, maxEntries);
        PlayerPrefs.SetInt("LBT_Count", newCount);

        for (int i = newCount - 1; i > insertIdx; i--)
        {
            int prevT = (i - 1 < count) ? times[i - 1] : int.MaxValue;
            string prevN = (i - 1 < count) ? names[i - 1] : "Player";
            int prevF = (i - 1 < count) ? flipsArr[i - 1] : 0;
            int prevP = (i - 1 < count) ? perfectArr[i - 1] : 0;
            PlayerPrefs.SetInt($"LBT_Time_{i}", prevT);
            PlayerPrefs.SetString($"LBT_Name_{i}", prevN);
            PlayerPrefs.SetInt($"LBT_Flips_{i}", prevF);
            PlayerPrefs.SetInt($"LBT_Perfect_{i}", prevP);
        }

        PlayerPrefs.SetInt($"LBT_Time_{insertIdx}", cs);
        PlayerPrefs.SetString($"LBT_Name_{insertIdx}", playerName);
        PlayerPrefs.SetInt($"LBT_Flips_{insertIdx}", flips);
        PlayerPrefs.SetInt($"LBT_Perfect_{insertIdx}", perfectFlips);
        PlayerPrefs.Save();

        return insertIdx + 1;
    }

    static string FormatTimeScore(int centiseconds)
    {
        float s = centiseconds / 100f;
        int m = (int)(s / 60f);
        float rest = s - m * 60f;
        return $"{m}:{rest:00.00}";
    }

    void PopulateTimeLeaderboard(VisualElement list, string highlightPlayerName, int centerRank, int aboveCount, int belowCount)
    {
        list.Clear();

        int count = PlayerPrefs.GetInt("LBT_Count", 0);
        if (count == 0)
        {
            var empty = new Label("No times yet — reach 1000m!");
            empty.style.color = new Color(0.7f, 0.7f, 0.8f);
            empty.style.fontSize = 16;
            empty.style.unityTextAlign = TextAnchor.MiddleCenter;
            empty.style.marginTop = 16;
            list.Add(empty);
            return;
        }

        int maxShown = Mathf.Min(count, 10);
        int startIndex = 0;
        int endIndex = maxShown - 1;

        if (aboveCount > 0 || belowCount > 0)
        {
            if (centerRank > 0)
            {
                int playerIndex = centerRank - 1;
                startIndex = Mathf.Max(0, playerIndex - aboveCount);
                endIndex = Mathf.Min(maxShown - 1, playerIndex + belowCount);
            }
            else
            {
                endIndex = Mathf.Min(maxShown, 5) - 1;
            }
        }

        for (int i = startIndex; i <= endIndex; i++)
        {
            int cs = PlayerPrefs.GetInt($"LBT_Time_{i}", int.MaxValue);
            string entryName = PlayerPrefs.GetString($"LBT_Name_{i}", "Player");

            var row = new VisualElement();
            row.AddToClassList("leaderboard-row");
            if (i < 3) row.AddToClassList("leaderboard-row-top");

            bool isCurrentRun = centerRank > 0 && i + 1 == centerRank;
            bool isNameMatch = !string.IsNullOrEmpty(highlightPlayerName) &&
                string.Equals(entryName, highlightPlayerName, System.StringComparison.OrdinalIgnoreCase);
            if (isCurrentRun || (centerRank == 0 && isNameMatch))
                row.AddToClassList("leaderboard-row-you");

            var rankLabel = new Label($"#{i + 1}");
            rankLabel.AddToClassList("leaderboard-rank");

            var nameLabel = new Label(entryName);
            nameLabel.AddToClassList("leaderboard-name");

            var sc = new Label(FormatTimeScore(cs));
            sc.AddToClassList("leaderboard-score");

            row.Add(rankLabel);
            row.Add(nameLabel);
            row.Add(sc);
            list.Add(row);
        }
    }

}
