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
    // ───────── game over ─────────

    /// <summary>Marks the score chips that fly into the bank, so leftovers can be cleared.</summary>
    const string FlyChipClass = "fly-chip";

    /// <summary>
    /// A chip removes itself when its flight finishes. A run ending mid-flight
    /// stops that coroutine, and the chip was left stranded on top of the
    /// game-over card.
    /// </summary>
    void ClearFlyChips()
    {
        var root = _ui != null ? _ui.rootVisualElement : null;
        if (root == null) return;
        root.Query<Label>(className: FlyChipClass).ForEach(c => c.RemoveFromHierarchy());
        root.Query(className: LandingSlipClass).ForEach(c => c.RemoveFromHierarchy());
    }

    void OnFallenOffSurface()
    {
        if (!_gameStarted || _gameOverOpen) return;
        if (_gameWon) return; // won runs never fall through to game-over

        _gameOverOpen = true;
        _overlayOpen = true;
        InputBlocked = true;

        // A partner intro mid-flight owns timeScale right now; drop it first so
        // it cannot restore 1f on top of the freeze below.
        if (_spawnSpectacle != null)
        {
            StopCoroutine(_spawnSpectacle);
            _spawnSpectacle = null;
        }
        _introTimeScaleOwned = false;
        HideIntroOverlay();
        ClearFlyChips();

        // Freeze the falling world so it stops moving behind the end screen.
        // All end-screen UI animates on unscaled time, so it keeps running.
        Time.timeScale = 0f;

        HideElement(_optionsOverlay);
        HideElement(_leaderboardOverlay);
        HideElement(_playerOverlay);

        if (_gameOverDelayRoutine != null) StopCoroutine(_gameOverDelayRoutine);
        _gameOverDelayRoutine = StartCoroutine(GameOverShowRoutine());
    }

    IEnumerator GameOverShowRoutine()
    {
        // Clear the in-game HUD immediately so it doesn't double up over the card.
        HideElement(_gameHud);
        _minimapVisible = false;
        if (_minimapChrome != null) _minimapChrome.RemoveFromClassList("minimap-visible");
        if (_worldFlipComboTransform != null) _worldFlipComboTransform.gameObject.SetActive(false);

        // Elapsed run time captured at the moment of the fall (unscaled time keeps
        // ticking through the frozen world).
        float runTime = Mathf.Max(0f, Time.unscaledTime - _runStartTime);

        // The frozen crash pose is intentional (look at your landing angle!), but
        // without any signal it reads as the game hanging. Stamp the moment.
        var failFlash = _ui != null && _ui.rootVisualElement != null ? _ui.rootVisualElement.Q<Label>("fail-flash") : null;
        float delay = Mathf.Max(0f, gameOverShowDelaySeconds);
        Coroutine flashAnim = null;
        if (failFlash != null && delay > 0f)
        {
            int failAngle = !float.IsNaN(_lastFailAngle)
                ? Mathf.Abs(Mathf.RoundToInt(_lastFailAngle))
                : (playerController != null
                    ? Mathf.Abs(Mathf.RoundToInt(playerController.LandingAngleDegreesFromUpright)) : 0);
            failFlash.text = failAngle > 0 ? Loc.Format("callout_ouch_angle", failAngle) : Loc.Get("callout_ouch");
            failFlash.RemoveFromClassList("hidden");
            flashAnim = StartCoroutine(AnimateFailFlash(failFlash, delay));
        }
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);
        if (flashAnim != null) StopCoroutine(flashAnim);
        if (failFlash != null)
            failFlash.AddToClassList("hidden");

        float peak = GameplayEventBus.PeakHeightAbovePlaySurface;
        int runScore = useFiniteEndMode
            ? PercentFromHeight(peak)            // finite mode: display % of goal
            : _runScore;
        if (!useFiniteEndMode && _gameOverScoreSub != null)
            _gameOverScoreSub.text = Loc.Get("go_score");

        // The score is the headline and the leaderboard entry; the height sits
        // in a tile beside the rank.
        if (_gameOverHeightValue != null)
            _gameOverHeightValue.text = $"{peak:F1} m";
        int rank = useFiniteEndMode ? 0 : SaveScoreToLeaderboard(runScore);
        if (!useFiniteEndMode && _gameOverScoreSub != null)
            _gameOverScoreSub.text = rank == 1 && runScore > 0 ? Loc.Get("go_score_new_best") : Loc.Get("go_score");
        string playerName = SanitisePlayerName(PlayerPrefs.GetString("PlayerName", "Player"));

        if (useFiniteEndMode)
        {
            if (_gameOverLeaderboardList != null)
                _gameOverLeaderboardList.AddToClassList("hidden");
            if (_gameOverScoreSub != null) _gameOverScoreSub.text = Loc.Get("go_progress");
            HideElement(_gameOverExtraStats);
            if (_endNewBest != null) HideElement(_endNewBest);
            if (_gameOverTimeValue != null) _gameOverTimeValue.text = FormatRunTime(runTime);
            ShowElement(_gameOverTimeRow);
        }
        else
        {
            HideElement(_gameOverTimeRow);
            // Only your neighbours: the one you just beat and the one to beat next.
            PopulateLeaderboard(_gameOverLeaderboardList, playerName, rank, aboveCount: 1, belowCount: 1);
        }

        PopulateAngleRow();
        PopulateGameOverTip();

        ResetGameOverPresentation();

        ShowElement(_gameOverOverlay);
        if (_gameOverOverlay != null)
            _gameOverOverlay.pickingMode = PickingMode.Position;

        if (_gameOverRevealRoutine != null)
            StopCoroutine(_gameOverRevealRoutine);
        _gameOverRevealRoutine = StartCoroutine(GameOverRevealRoutine(useFiniteEndMode ? peak : runScore, runScore, rank));
        _gameOverDelayRoutine = null;

        if (!useFiniteEndMode)
        {
            PlatformServices.ReportScore(runScore);
            PlatformServices.RunFinished(newBest: rank == 1 && runScore > 0);
            PlayerPrefs.Save();
        }
    }

    int PercentFromHeight(float meters) =>
        goalHeightMeters > 0f
            ? Mathf.Clamp(Mathf.RoundToInt(meters / goalHeightMeters * 100f), 0, 100)
            : 0;

    void ResetGameOverPresentation()
    {
        if (_gameOverScore != null)
        {
            _gameOverScore.text = "0.0";
            _gameOverScore.style.opacity = 0f;
            _gameOverScore.style.scale = new Scale(Vector3.one * 0.35f);
            _gameOverScore.style.rotate = new Rotate(0f);
        }

        if (_gameOverScoreBlock != null)
            _gameOverScoreBlock.style.opacity = 1f;

        HideElement(_gameOverRankBadge);
        if (_gameOverRankBadge != null)
        {
            _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");
            _gameOverRankBadge.style.opacity = 0f;
            _gameOverRankBadge.style.scale = new Scale(Vector3.one * 0.7f);
        }

        if (_gameOverRankValueRow != null)
            ShowElement(_gameOverRankValueRow);
        if (_gameOverRankCaption != null)
            ShowElement(_gameOverRankCaption);
        HideElement(_gameOverRankFallback);

        if (_gameOverLeaderboardList != null)
            _gameOverLeaderboardList.style.opacity = 0.35f;
    }

    IEnumerator GameOverRevealRoutine(float targetValue, int runScore, int rank)
    {
        float countDur = Mathf.Max(0.01f, gameOverScoreCountSeconds);
        float punchDur = Mathf.Max(0.01f, gameOverScorePunchSeconds);
        float target = Mathf.Max(0f, targetValue);
        bool finite = useFiniteEndMode;
        bool isWin = _isFiniteWinReveal;
        int finitePct = (finite && !isWin) ? PercentFromHeight(target) : 0;

        // Count up the headline number with ease-out while scaling in.
        float t = 0f;
        while (t < countDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / countDur);
            float eased = 1f - Mathf.Pow(1f - u, 3f);

            if (_gameOverScore != null)
            {
                string txt;
                if (isWin) txt = FormatRunTime(target * eased);
                else if (finite) txt = $"{Mathf.RoundToInt(finitePct * eased)}%";
                else txt = Mathf.RoundToInt(target * eased).ToString("N0");
                _gameOverScore.text = txt;

                float s = Mathf.Lerp(0.45f, 1.08f, eased);
                _gameOverScore.style.scale = new Scale(Vector3.one * s);
                _gameOverScore.style.opacity = Mathf.Lerp(0f, 1f, Mathf.Min(1f, u * 2.5f));
                float wobble = Mathf.Sin(u * Mathf.PI * 3f) * (1f - u) * 4f;
                _gameOverScore.style.rotate = new Rotate(wobble);
            }

            yield return null;
        }

        if (_gameOverScore != null)
        {
            string txt;
            if (isWin) txt = FormatRunTime(target);
            else if (finite) txt = $"{finitePct}%";
            else txt = Mathf.RoundToInt(target).ToString("N0");
            _gameOverScore.text = txt;
            _gameOverScore.style.opacity = 1f;
        }

        // Landing punch on the final height.
        t = 0f;
        float sign = Random.value < 0.5f ? -1f : 1f;
        float angleAmp = 7f * sign;
        while (t < punchDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / punchDur);
            float s;
            if (u < 0.45f)       s = Mathf.Lerp(1.08f, 1.22f, u / 0.45f);
            else if (u < 0.78f)  s = Mathf.Lerp(1.22f, 0.96f, (u - 0.45f) / 0.33f);
            else                 s = Mathf.Lerp(0.96f, 1f, (u - 0.78f) / 0.22f);

            if (_gameOverScore != null)
            {
                _gameOverScore.style.scale = new Scale(Vector3.one * s);
                _gameOverScore.style.rotate = new Rotate(angleAmp * (1f - u));
            }
            yield return null;
        }

        if (_gameOverScore != null)
        {
            _gameOverScore.style.scale = new Scale(Vector3.one);
            _gameOverScore.style.rotate = new Rotate(0f);
        }

        if (gameOverRankRevealDelay > 0f)
            yield return new WaitForSecondsRealtime(gameOverRankRevealDelay);

        // Finite-mode FALL has no leaderboard (only wins enter the time leaderboard).
        // Finite-mode WIN gets the full reveal (rank + leaderboard + extra stats).
        if (useFiniteEndMode && !_isFiniteWinReveal)
        {
            _gameOverRevealRoutine = null;
            yield break;
        }

        ConfigureGameOverRankBadge(runScore, rank);
        ShowElement(_gameOverRankBadge);

        float revealDur = Mathf.Max(0.01f, gameOverRankRevealSeconds);
        t = 0f;
        while (t < revealDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / revealDur);
            float eased = 1f - Mathf.Pow(1f - u, 3f);
            float s = Mathf.Lerp(0.72f, 1.06f, eased);
            if (_gameOverRankBadge != null)
            {
                _gameOverRankBadge.style.opacity = eased;
                _gameOverRankBadge.style.scale = new Scale(Vector3.one * s);
            }
            yield return null;
        }

        if (_gameOverRankBadge != null)
        {
            _gameOverRankBadge.style.opacity = 1f;
            _gameOverRankBadge.style.scale = new Scale(Vector3.one);
        }

        // Fade leaderboard in after the headline stats land.
        if (_gameOverLeaderboardList != null)
        {
            float lbFade = 0.28f;
            t = 0f;
            while (t < lbFade)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / lbFade);
                _gameOverLeaderboardList.style.opacity = Mathf.Lerp(0.35f, 1f, u);
                yield return null;
            }
            _gameOverLeaderboardList.style.opacity = 1f;
        }

        _gameOverRevealRoutine = null;
    }

    void ConfigureGameOverRankBadge(int runScore, int rank)
    {
        if (_gameOverRankBadge == null) return;

        // Finite-mode FALL: hide the rank badge — only wins enter the time leaderboard.
        if (useFiniteEndMode && !_isFiniteWinReveal)
        {
            HideElement(_gameOverRankBadge);
            return;
        }

        // The tile keeps its shape in every case: a short value over YOUR RANK.
        // Sentences here ran out of the half-width tile.
        if (_gameOverRankCaption != null)
        {
            _gameOverRankCaption.text = Loc.Get("go_your_rank");
            ShowElement(_gameOverRankCaption);
        }

        if (runScore <= 0)
        {
            _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");
            HideElement(_gameOverRankValueRow);
            if (_gameOverRankFallback != null)
            {
                _gameOverRankFallback.text = "\u2013";
                ShowElement(_gameOverRankFallback);
            }
            return;
        }

        if (rank > 0)
        {
            if (rank <= 3)
                _gameOverRankBadge.AddToClassList("game-over-rank-badge-top");
            else
                _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");

            ShowElement(_gameOverRankValueRow);
            HideElement(_gameOverRankFallback);
            if (_gameOverRankNumber != null)
                _gameOverRankNumber.text = rank.ToString();
            return;
        }

        _gameOverRankBadge.RemoveFromClassList("game-over-rank-badge-top");

        HideElement(_gameOverRankValueRow);
        if (_gameOverRankFallback != null)
        {
            _gameOverRankFallback.text = "10+";
            ShowElement(_gameOverRankFallback);
        }
    }

    /// <summary>
    /// Slams the OUCH stamp in with an overshoot pop, then wobbles it for the
    /// rest of the freeze so the frozen crash pose reads as a deliberate beat.
    /// </summary>
    IEnumerator AnimateFailFlash(Label flash, float duration)
    {
        const float popTime = 0.22f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            if (t < popTime)
            {
                // ease-out-back: overshoots past 1 and settles
                float u = Mathf.Clamp01(t / popTime);
                float c = 2.2f;
                float eased = 1f + (c + 1f) * Mathf.Pow(u - 1f, 3f) + c * Mathf.Pow(u - 1f, 2f);
                float s = Mathf.LerpUnclamped(0.25f, 1f, eased);
                flash.style.scale = new Scale(new Vector3(s, s, 1f));
                flash.style.rotate = new Rotate(new Angle(-6f, AngleUnit.Degree));
            }
            else
            {
                float w = (t - popTime) * 9f;
                float s = 1f + 0.05f * Mathf.Sin(w * 1.3f) * Mathf.Exp(-0.6f * (t - popTime));
                flash.style.scale = new Scale(new Vector3(s, s, 1f));
                flash.style.rotate = new Rotate(new Angle(-6f + Mathf.Sin(w) * 2.5f, AngleUnit.Degree));
            }
            yield return null;
        }
    }

    void OnGameOverRestartClicked()
    {
        // These are static and survive the scene reload. TitleAttractController's
        // OnEnable runs before our Start() re-initialises them, so a stale
        // GameStarted=true made its flip loop bail instantly — the attract dog
        // bounced without ever spinning after a restart.
        GameStarted = false;
        InputBlocked = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

}
