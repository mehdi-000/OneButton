using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;

/// <summary>
/// Records store footage (preview videos, marketing clips, screenshot frames)
/// with the Unity Recorder while CaptureAutopilot plays. One call per take:
/// StoreCapture.Take(...) enters play mode, records, and leaves play mode;
/// Captures/raw/&lt;name&gt;.done appears when the file is finished.
/// </summary>
[InitializeOnLoad]
public static class StoreCapture
{
    [Serializable]
    public class Request
    {
        public string name = "take";
        public int width = 1320, height = 2868;
        public int fps = 30;
        public float seconds = 30f;
        [Tooltip("Seconds of title screen before the run starts; negative = start the run before recording.")]
        public float titleSeconds = -1f;
        [Tooltip("Seconds kept after game over before stopping.")]
        public float tailSeconds = 3f;
        [Tooltip("Seconds the run plays before recording starts (skips the opening fall).")]
        public float preRollSeconds;
        public int crashAfterLandings;
        public int maxFlipsPerJump = 6;
        public float aimAngle = -12f;
        public bool pngFrames;
        [Tooltip("Frames per second written in pngFrames mode.")]
        public int pngFps = 4;
        public int seed = 1;
        public bool verbose;
        public float crashAngle = 180f;
        [Tooltip("0 = the game's own camera; otherwise a close follow camera of this orthographic size.")]
        public float cameraOrtho;
        public float cameraDogFraction = 0.42f;
        public float cameraOrthoWide;
        public float cameraWideHeight = 14f;
        public float slowMoScale = 0.3f;
        public int[] slowMoLandings = new int[0];
        public bool slowMoCrash;
        [Tooltip("Record game sound effects only, so a cut can lay one continuous music track underneath.")]
        public bool muteMusic;
        public int[] nearMissLandings = new int[0];
        public float nearMissAngle = 68f;
        [Tooltip("Ceiling-pan scene only: start the run at this stage.")]
        public int ceilingStage;
        [Tooltip("Ceiling-pan scene only: baseBounce, flipBonus, perfectBonus, heightGrowth, landingGrowth, maxSpeed; empty = scene values.")]
        public float[] ceilingTuning = new float[0];
        [Tooltip("Ceiling-pan scene only: 0 = landing camera, 1 = split stages; -1 = the saved choice.")]
        public int ceilingMode = -1;
        [Tooltip("Every dog's missed landings count as clean, to film far into a run. The .done file reports how many were forgiven.")]
        public bool forgiveLandings;
        [Tooltip("Show the pack guide when the second dog joins (captures skip it by default).")]
        public bool packGuide;
        [Tooltip("Ceiling-pan scene only: 0 = growth like the main game, 1 = gentle; -1 = the saved choice.")]
        public int ceilingGrowth = -1;
    }

    const string PendingKey = "StoreCapture.Pending";
    public static string RawDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures", "raw"));

    static Request s_req;
    static RecorderController s_rec;
    static int s_phase, s_startFrame, s_frames;
    static float s_gameOverAt = -1f;
    static bool s_runStarted, s_wasMuted;
    static float s_preRollUntil = -1f;

    static StoreCapture()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    public static void Take(string json)
    {
        var req = JsonUtility.FromJson<Request>(json);
        Directory.CreateDirectory(RawDir);
        File.Delete(Path.Combine(RawDir, req.name + ".done"));
        PlayerPrefs.SetInt("FirstJumpDone", 1);
        PlayerPrefs.SetInt("PackGuideDone", req.packGuide ? 0 : 1);
        PlayerPrefs.Save();
        SessionState.SetString(PendingKey, JsonUtility.ToJson(req));
        EditorApplication.isPlaying = true;
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredPlayMode) return;
        string json = SessionState.GetString(PendingKey, "");
        if (string.IsNullOrEmpty(json)) return;
        SessionState.EraseString(PendingKey);
        s_req = JsonUtility.FromJson<Request>(json);
        s_phase = 0;
        s_gameOverAt = -1f;
        s_runStarted = false;
        s_preRollUntil = -1f;
        // The recorder taps the mixer, so the editor's mute would record silence.
        s_wasMuted = EditorUtility.audioMasterMute;
        EditorUtility.audioMasterMute = false;
        Application.runInBackground = true;
        UnityEngine.Random.InitState(s_req.seed);
        EditorApplication.update += Drive;
    }

    static void Drive()
    {
        if (!EditorApplication.isPlaying) { Cleanup(); return; }
        if (s_req.muteMusic) Mixer?.SetFloat("musicVolume", -80f);

        // Let the scene come up before anything is captured.
        if (s_phase == 0)
        {
            if (Time.frameCount < 20) return;
            if (s_req.titleSeconds < 0f && !s_runStarted)
            {
                // The opening must finish first: a run forced into it lands the dog
                // as the game's own, mid-tumble, and that is a crash, not the game.
                if (OpeningPlaying) return;
                StartRun();
                s_preRollUntil = Time.time + s_req.preRollSeconds;
            }
            if (s_runStarted && Time.time < s_preRollUntil) return;
            StartRecorder();
            s_startFrame = Time.frameCount;
            s_phase = 1;
            return;
        }

        float t = (Time.frameCount - s_startFrame) / (float)Fps;
        if (!s_runStarted && t >= s_req.titleSeconds && !OpeningPlaying) StartRun();

        if (s_runStarted && s_gameOverAt < 0f && GameOverOpen()) s_gameOverAt = t;
        bool done = t >= s_req.seconds || (s_gameOverAt >= 0f && t - s_gameOverAt >= s_req.tailSeconds);
        if (!done) return;

        s_rec?.StopRecording();
        File.WriteAllText(Path.Combine(RawDir, s_req.name + ".done"),
            $"seconds={t:F1} landings={(CaptureAutopilot.Instance != null ? CaptureAutopilot.Instance.Landings : -1)} gameover={s_gameOverAt:F1} forgiven={(CaptureAutopilot.Instance != null ? CaptureAutopilot.Instance.Forgiven : 0)}");
        Cleanup();
        EditorApplication.isPlaying = false;
    }

    static void Cleanup()
    {
        EditorApplication.update -= Drive;
        Time.captureFramerate = 0;
        CeilingStages.DebugStartStage = 0;
        CeilingStages.DebugMode = -1;
        CeilingStages.DebugGrowth = -1;
        EditorUtility.audioMasterMute = s_wasMuted;
        if (s_req != null && s_req.muteMusic) Mixer?.ClearFloat("musicVolume");
        s_rec = null;
    }

    static UnityEngine.Audio.AudioMixer Mixer =>
        AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/Master.mixer");

    static int Fps => s_req.pngFrames ? s_req.pngFps : s_req.fps;

    static bool OpeningPlaying => UnityEngine.Object.FindAnyObjectByType<CameraFlyIn>() != null;

    static void StartRun()
    {
        s_runStarted = true;
        CeilingStages.DebugStartStage = s_req.ceilingStage;
        CeilingStages.DebugMode = s_req.ceilingMode;
        CeilingStages.DebugGrowth = s_req.ceilingGrowth;
        var t = s_req.ceilingTuning;
        if (t != null && t.Length == 6 && CeilingStages.Instance != null)
            CeilingStages.Instance.SetTuning(t[0], t[1], t[2], t[3], t[4], t[5]);
        var ui = UnityEngine.Object.FindAnyObjectByType<CrazyPanDogUIController>();
        typeof(CrazyPanDogUIController).GetMethod("TransitionToGame", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(ui, null);
        var dog = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        foreach (var p in UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            if (p.GetComponent<TitleAttractController>() != null) { dog = p; break; }
        var bot = CaptureAutopilot.Attach(dog);
        bot.crashAfterLandings = s_req.crashAfterLandings;
        bot.maxFlipsPerJump = s_req.maxFlipsPerJump;
        bot.aimAngle = s_req.aimAngle;
        bot.verbose = s_req.verbose;
        bot.forgiveLandings = s_req.forgiveLandings;
        bot.crashAngle = s_req.crashAngle;
        bot.cameraOrtho = s_req.cameraOrtho;
        bot.cameraDogFraction = s_req.cameraDogFraction;
        bot.cameraOrthoWide = s_req.cameraOrthoWide;
        bot.cameraWideHeight = s_req.cameraWideHeight;
        bot.slowMoScale = s_req.slowMoScale;
        bot.slowMoLandings = s_req.slowMoLandings ?? new int[0];
        bot.slowMoCrash = s_req.slowMoCrash;
        bot.nearMissLandings = s_req.nearMissLandings ?? new int[0];
        bot.nearMissAngle = s_req.nearMissAngle;
        if (s_req.cameraOrtho > 0f)
        {
            // Close up the dog is already big; the solo lens would draw a second, tiny dog on top of it.
            var solo = typeof(MagnifiyingLens).GetField("soloAppearHeightMeters", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var lens in UnityEngine.Object.FindObjectsByType<MagnifiyingLens>(FindObjectsSortMode.None))
                solo?.SetValue(lens, 1e9f);
        }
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
        var input = new GameViewInputSettings { OutputWidth = s_req.width, OutputHeight = s_req.height };
        RecorderSettings rs;
        if (s_req.pngFrames)
        {
            var img = ScriptableObject.CreateInstance<ImageRecorderSettings>();
            img.OutputFormat = ImageRecorderSettings.ImageRecorderOutputFormat.PNG;
            img.imageInputSettings = input;
            img.OutputFile = Path.Combine(RawDir, s_req.name, s_req.name + "_" + DefaultWildcard.Frame);
            rs = img;
        }
        else
        {
            var mov = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            mov.EncoderSettings = new CoreEncoderSettings
            {
                Codec = CoreEncoderSettings.OutputCodec.MP4,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.Custom,
                TargetBitRate = 40f,
                EncodingProfile = CoreEncoderSettings.H264EncodingProfile.High,
            };
            mov.ImageInputSettings = input;
            mov.AudioInputSettings.PreserveAudio = true;
            mov.OutputFile = Path.Combine(RawDir, s_req.name);
            rs = mov;
        }
        rs.name = s_req.name;
        rs.Enabled = true;
        settings.AddRecorderSettings(rs);
        settings.SetRecordModeToManual();
        settings.FrameRatePlayback = FrameRatePlayback.Constant;
        // PNG takes render only a few frames a second; physics keeps its own fixed step, so the run plays the same.
        settings.FrameRate = Fps;
        settings.CapFrameRate = true;
        s_rec = new RecorderController(settings);
        s_rec.PrepareRecording();
        s_rec.StartRecording();
    }
}
