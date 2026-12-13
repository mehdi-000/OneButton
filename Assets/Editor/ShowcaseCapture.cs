using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Automated showcase recorder for PR #99: walks through Title (EN), Options
/// (live EN->DE switch), Player Card (locked skin challenges + progress bars),
/// and an autopilot run hitting Close-Call, Hot Pan streaks, Skin Unlock
/// toasts, and localized Game Over.
/// Invoke via: Unity -projectPath . -executeMethod ShowcaseCapture.Run
/// </summary>
[InitializeOnLoad]
public static class ShowcaseCapture
{
    const string ActiveKey = "ShowcaseCapture.Active";
    static string RawDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures", "raw"));
    static string OutName => "pr99_showcase";

    static RecorderController s_rec;
    static int s_phase;
    static int s_startFrame;
    static int s_step;
    static float s_gameOverAt = -1f;
    static bool s_runStarted;
    static bool s_wasMuted;

    static ShowcaseCapture()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    public static void Run()
    {
        Directory.CreateDirectory(RawDir);
        string donePath = Path.Combine(RawDir, OutName + ".done");
        if (File.Exists(donePath)) File.Delete(donePath);

        // Clean state so every locked skin, progress bar, and unlock toast is visible.
        PlayerPrefs.SetInt("FirstJumpDone", 1);
        PlayerPrefs.SetInt("PackGuideDone", 1);
        PlayerPrefs.SetInt("RunsFinished", 6);
        PlayerPrefs.SetInt("GameLanguage", 0); // start in English to show live EN -> DE switch
        PlayerPrefs.SetString(DogSkins.PrefKey, "");
        foreach (var s in SkinUnlocks.All)
        {
            if (!string.IsNullOrEmpty(s.Id))
                PlayerPrefs.DeleteKey("SkinUnlock_" + s.Id);
        }
        PlayerPrefs.SetInt("LifetimeFlipsTotal", 24); // partial progress so progress bar looks alive!
        PlayerPrefs.SetInt("SkinBestJumpFlips", 2);
        PlayerPrefs.SetInt("SkinBestRunPerfects", 1);
        PlayerPrefs.SetInt("SkinBestHeightMeters", 64);
        PlayerPrefs.Save();

        EditorSceneManager.OpenScene("Assets/Scenes/Game.unity", OpenSceneMode.Single);
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.isPlaying = true;
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredPlayMode) return;
        if (!SessionState.GetBool(ActiveKey, false)) return;
        SessionState.EraseBool(ActiveKey);

        s_phase = 0;
        s_step = 0;
        s_gameOverAt = -1f;
        s_runStarted = false;
        s_wasMuted = EditorUtility.audioMasterMute;
        EditorUtility.audioMasterMute = false;
        Application.runInBackground = true;
        UnityEngine.Random.InitState(7);
        EditorApplication.update += Drive;
    }

    static void Drive()
    {
        if (!EditorApplication.isPlaying) { FinishAndExit(); return; }

        if (s_phase == 0)
        {
            if (Time.frameCount < 20) return;
            if (UnityEngine.Object.FindAnyObjectByType<CameraFlyIn>() != null) return;
            StartRecorder();
            s_startFrame = Time.frameCount;
            s_phase = 1;
            return;
        }

        float t = (Time.frameCount - s_startFrame) / 30f;

        // Scripted UI tour before the live run
        if (s_step == 0 && t >= 1.6f) { s_step = 1; CallUI("OnOptionsClicked"); }
        if (s_step == 1 && t >= 2.8f) { s_step = 2; Loc.Toggle(); } // EN -> DE live!
        if (s_step == 2 && t >= 4.4f) { s_step = 3; CallUI("OnOptionsCloseClicked"); }
        if (s_step == 3 && t >= 5.0f) { s_step = 4; CallUI("OnPlayerClicked"); }
        if (s_step == 4 && t >= 6.0f) { s_step = 5; ClickSkinArrow(1); } // HUT (2/3)
        if (s_step == 5 && t >= 7.2f) { s_step = 6; ClickSkinArrow(1); } // FLIEGE (1/3)
        if (s_step == 6 && t >= 8.4f) { s_step = 7; ClickSkinArrow(1); } // CLOWN (64/100 m)
        if (s_step == 7 && t >= 9.6f) { s_step = 8; ClickSkinArrow(1); } // SHORTS (0/1)
        if (s_step == 8 && t >= 10.6f) { s_step = 9; ClickSkinArrow(1); } // LATZHOSE (24/50)
        if (s_step == 9 && t >= 11.8f) { s_step = 10; CallUI("OnPlayerCloseClicked"); }
        if (s_step == 10 && t >= 12.4f) { s_step = 11; StartAutopilotRun(); }

        if (s_runStarted && s_gameOverAt < 0f && GameOverOpen()) s_gameOverAt = t;
        bool done = t >= 42f || (s_gameOverAt >= 0f && t - s_gameOverAt >= 3.2f);
        if (!done) return;

        s_rec?.StopRecording();
        File.WriteAllText(Path.Combine(RawDir, OutName + ".done"),
            $"seconds={t:F1} landings={(CaptureAutopilot.Instance != null ? CaptureAutopilot.Instance.Landings : -1)} gameover={s_gameOverAt:F1} unlocked={SkinUnlocks.UnlockedCount}/{SkinUnlocks.All.Length}");
        FinishAndExit();
    }

    static void FinishAndExit()
    {
        EditorApplication.update -= Drive;
        Time.captureFramerate = 0;
        EditorUtility.audioMasterMute = s_wasMuted;
        s_rec = null;
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(0);
    }

    static void CallUI(string methodName)
    {
        var ui = UnityEngine.Object.FindAnyObjectByType<CrazyPanDogUIController>();
        if (ui == null) return;
        typeof(CrazyPanDogUIController)
            .GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(ui, null);
    }

    static void ClickSkinArrow(int idx)
    {
        var ui = UnityEngine.Object.FindAnyObjectByType<CrazyPanDogUIController>();
        var doc = ui != null ? ui.GetComponent<UIDocument>() : null;
        if (doc == null || doc.rootVisualElement == null) return;
        var arrows = doc.rootVisualElement.Query<Button>(className: "skin-arrow").ToList();
        if (idx >= 0 && idx < arrows.Count)
        {
            var clickable = arrows[idx].clickable;
            typeof(Clickable).GetMethod("Invoke", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(clickable, new object[] { null });
        }
    }

    static void StartAutopilotRun()
    {
        s_runStarted = true;
        CallUI("TransitionToGame");
        var dog = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        foreach (var p in UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            if (p.GetComponent<TitleAttractController>() != null) { dog = p; break; }
        var bot = CaptureAutopilot.Attach(dog);
        bot.aimAngle = 0f;
        bot.maxFlipsPerJump = 5;
        bot.nearMissLandings = new[] { 2 };
        bot.nearMissAngle = 22f;
        bot.crashAfterLandings = 7;
        bot.crashAngle = 180f;
    }

    static bool GameOverOpen()
    {
        var ui = UnityEngine.Object.FindAnyObjectByType<CrazyPanDogUIController>();
        var f = typeof(CrazyPanDogUIController).GetField("_gameOverOpen", BindingFlags.Instance | BindingFlags.NonPublic);
        return ui != null && f != null && (bool)f.GetValue(ui);
    }

    static void StartRecorder()
    {
        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var input = new GameViewInputSettings { OutputWidth = 720, OutputHeight = 1280 };
        var mov = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        mov.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.Medium,
            EncodingProfile = CoreEncoderSettings.H264EncodingProfile.High,
        };
        mov.ImageInputSettings = input;
        mov.AudioInputSettings.PreserveAudio = true;
        mov.OutputFile = Path.Combine(RawDir, OutName);
        mov.name = OutName;
        mov.Enabled = true;

        settings.AddRecorderSettings(mov);
        settings.SetRecordModeToManual();
        settings.FrameRatePlayback = FrameRatePlayback.Constant;
        settings.FrameRate = 30;
        settings.CapFrameRate = true;
        s_rec = new RecorderController(settings);
        s_rec.PrepareRecording();
        s_rec.StartRecording();
    }
}
