using UnityEngine;
using UnityEngine.Serialization;

public class AudioManagerScript : MonoBehaviour
{
    const string SoundVolumePref = "SoundVolume";
    const string SoundMutedPref = "SoundMuted";

    [SerializeField] AudioSource bounceLowClip;
    [SerializeField] AudioSource bounceHighClip;

    [Tooltip("Minimum seconds between landing SFX bursts (bounce + cheer). Guards against multi-dog landings machine-gunning the same samples.")]
    [SerializeField] float landingSfxMinInterval = 0.09f;
    float _lastLandingSfxTime = float.NegativeInfinity;


    [SerializeField] AudioSource kitchenBackgroundLoop;
    [SerializeField] AudioSource panFizzleSoundLoop;

    [SerializeField] AudioSource FlipSFX;
    [SerializeField] AudioSource gameOverSFX;
    [SerializeField] AudioSource[] musicLayers;
    [SerializeField] AudioSource[] cheerSound;
    [SerializeField] AudioSource[] milestoneSFX;
    [SerializeField] AudioSource gameWonSFX;
    [SerializeField] AudioSource openingSFX;
    [SerializeField] AudioSource lensMergeSFX;
    [SerializeField] AudioSource lensSplitSFX;
    [SerializeField] AudioSource newDogSFX;

    [Header("Sound Volume")]
    [SerializeField]
    [FormerlySerializedAs("musicMixer")]
    [FormerlySerializedAs("soundMixer")]
    UnityEngine.Audio.AudioMixer soundMixer;

    [Header ("FlipSFX")]
    public float pitchIncrease = 0.015f;
    [Range(0f, 1f)] public float flipVolumeScale = 0.7f;



    [Header("Music layers")]
    [Tooltip("Within a run the music only ever climbs: a weak landing after a big one keeps the layer you earned. Off = the music follows every landing up and down.")]
    [SerializeField] bool musicOnlyClimbsWithinRun = true;

    // -1 means "no layer is playing", so the next tier change is free to start
    // one. This was never assigned at all, which is why every landing above 5
    // flips restarted the track from the top.
    int currentTrackNum;

    // Best landing inside the current burst window — several dogs touch down
    // within milliseconds and the first one must not get to define the music.
    int _burstBestFlips = -1;

    int _lastLiveFlipFloor = -1;

    float _musicMutedUntil = -1f;
    const float OpeningSoundDelay = 1.85f;
    const float NewDogSoundDelay = 0.15f;

    // Airborne flip counts that earn a milestone sting, in ascending order.
    static readonly int[] MilestoneFlipCounts = { 5, 10, 20 };

#if UNITY_IOS && !UNITY_EDITOR
    // See Plugins/iOS/AudioSessionPlayback.mm — lets the game be heard with the
    // ring/silent switch on silent, which Unity gives no setting for.
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void CPD_SetAudioSessionPlayback();
#endif

    void Start()
    {
#if UNITY_IOS && !UNITY_EDITOR
        CPD_SetAudioSessionPlayback();
#endif
        musicLayers[0].Play();
        currentTrackNum = 0;
        ApplySoundVolume(GetSavedSoundVolume());
        if (FlipSFX != null)
            FlipSFX.volume *= flipVolumeScale;
    }

    public static float GetSavedSoundVolume()
    {
        if (PlayerPrefs.HasKey(SoundVolumePref))
            return PlayerPrefs.GetFloat(SoundVolumePref, 80f);

        return PlayerPrefs.GetFloat("MusicVolume", 80f);
    }

    public static void SetSoundVolume(float percent)
    {
        percent = Mathf.Clamp(percent, 0f, 100f);
        PlayerPrefs.SetFloat(SoundVolumePref, percent);
        ApplySoundVolume(percent);
    }

    public static void ApplySoundVolume(float percent)
    {
        AudioListener.volume = Muted ? 0f : percent / 100f;
    }

    /// <summary>Mute is kept apart from the volume, so unmuting returns to the level the player chose.</summary>
    public static bool Muted
    {
        get => PlayerPrefs.GetInt(SoundMutedPref, 0) != 0;
        set
        {
            PlayerPrefs.SetInt(SoundMutedPref, value ? 1 : 0);
            ApplySoundVolume(GetSavedSoundVolume());
        }
    }

    void OnEnable()
    {
        GameplayEventBus.TrampolineLanding += OnTrampolineLanding;
        GameplayEventBus.AirborneFlipProgress += OnAirborneFlipProgress;
        GameplayEventBus.GameWon += PlayGameWonSFX;
        GameplayEventBus.EndCreditsStarted += StopMusic;
        GameplayEventBus.OpeningStarted += PlayOpeningSFX;
        GameplayEventBus.LensesMerged += PlayLensMergeSFX;
        GameplayEventBus.LensesSplit += PlayLensSplitSFX;
        GameplayEventBus.PartnersUnlocked += PlayNewDogSFX;
    }

    void OnDisable()
    {
        GameplayEventBus.TrampolineLanding -= OnTrampolineLanding;
        GameplayEventBus.AirborneFlipProgress -= OnAirborneFlipProgress;
        GameplayEventBus.GameWon -= PlayGameWonSFX;
        GameplayEventBus.EndCreditsStarted -= StopMusic;
        GameplayEventBus.OpeningStarted -= PlayOpeningSFX;
        GameplayEventBus.LensesMerged -= PlayLensMergeSFX;
        GameplayEventBus.LensesSplit -= PlayLensSplitSFX;
        GameplayEventBus.PartnersUnlocked -= PlayNewDogSFX;
    }

    void PlayGameWonSFX()
    {
        gameWonSFX.Play();
    }

    void PlayOpeningSFX()
    {
        if (openingSFX == null || openingSFX.clip == null) return;
        // The track begins when the gull lets the dog go; the scene's first
        // frames add about 0.6 s, so the delay is that much shorter.
        openingSFX.PlayDelayed(OpeningSoundDelay);
        // Unscaled: the opening slows time almost to a stop while the logo builds.
        _musicMutedUntil = Time.unscaledTime + OpeningSoundDelay + openingSFX.clip.length;
        SetMusicMuted(true);
    }

    void Update()
    {
        if (_musicMutedUntil < 0f || Time.unscaledTime < _musicMutedUntil) return;
        _musicMutedUntil = -1f;
        SetMusicMuted(false);
    }

    // Muted rather than stopped, so the layer keeps its place and comes back
    // mid-track instead of restarting once the intro is over.
    void SetMusicMuted(bool muted)
    {
        foreach (var layer in musicLayers)
            if (layer != null) layer.mute = muted;
    }
    void PlayLensMergeSFX() => PlayIfSet(lensMergeSFX);
    void PlayLensSplitSFX() => PlayIfSet(lensSplitSFX);
    // The new dog drops into the challenger card this long after the unlock.
    void PlayNewDogSFX(int _)
    {
        if (newDogSFX != null) newDogSFX.PlayDelayed(NewDogSoundDelay);
    }

    static void PlayIfSet(AudioSource source)
    {
        if (source != null) source.Play();
    }

    void StopMusic()
    {
        foreach (var layer in musicLayers)
            if (layer != null) layer.Stop();

        // Nothing is playing now. Without this the next run's first landing
        // would hit the "already on this layer" guard and never restart it.
        currentTrackNum = -1;
    }

    void OnTrampolineLanding(TrampolineLandingInfo info)
    {
        FlipSFX.pitch = 1f;

        if (!info.WasCleanLanding)
        {
            gameOverSFX.Play();
            StopMusic();
            return;
        }

        int tier = MusicTierForFlips(info.CompletedFullFlips);

        // Every dog raises this event on every touch-down. Inside the burst
        // window we stay quiet so the samples don't machine-gun — but a BETTER
        // landing still gets to raise the music tier, otherwise whichever dog
        // happened to land first decides the music for the whole pack.
        if (Time.unscaledTime - _lastLandingSfxTime < landingSfxMinInterval)
        {
            if (info.CompletedFullFlips > _burstBestFlips)
            {
                _burstBestFlips = info.CompletedFullFlips;
                ChangeMusic(tier);
            }
            return;
        }

        _lastLandingSfxTime = Time.unscaledTime;
        _burstBestFlips = info.CompletedFullFlips;

        ChangeMusic(tier);
        PlayCheerForTier(tier);

        // Single bounce per landing. A slight pitch spread keeps frequent
        // bounces from sounding like the identical sample on repeat.
        var bounceSrc = info.CompletedFullFlips < 15 ? bounceLowClip : bounceHighClip;
        if (bounceSrc != null)
        {
            bounceSrc.pitch = 1f + Random.Range(-0.05f, 0.05f);
            bounceSrc.Play();
        }
    }

    static int MusicTierForFlips(int flips)
    {
        if (flips < 5) return 0;
        if (flips < 15) return 1;
        if (flips < 30) return 2;
        return 3;
    }

    void PlayCheerForTier(int tier)
    {
        switch (tier)
        {
            case 0: PlayCheer(0); break;
            case 1: PlayCheer(1); break;
            case 2: PlayCheer(2); PlayCheer(3); break;
            default: PlayCheer(4); PlayCheer(5); break;
        }
    }

    void PlayCheer(int index)
    {
        if (cheerSound != null && index < cheerSound.Length && cheerSound[index] != null)
            cheerSound[index].Play();
    }

    void ChangeMusic(int trackNum)
    {
        // Already on this layer: re-running the loop would call Play() on it
        // again, which rewinds the track to zero. With several dogs landing
        // constantly the music never got past its first second.
        if (trackNum == currentTrackNum) return;
        if (musicOnlyClimbsWithinRun && trackNum < currentTrackNum) return;

        currentTrackNum = trackNum;
        for (int i = 0; i < musicLayers.Length; i++)
        {
            if (musicLayers[i] == null) continue;
            if (i == trackNum) musicLayers[i].Play();
            else musicLayers[i].Stop();
        }
    }

    void OnAirborneFlipProgress(AirborneFlipProgressInfo info)
    {
        if (!info.IsAirborne)
        {
            _lastLiveFlipFloor = -1;
            StopAllCoroutines();
            return;
        }

        int n = info.VisibleFullFlipCount;
        bool incremented = n > _lastLiveFlipFloor && (_lastLiveFlipFloor >= 0 || n >= 1);
        if (incremented)
        {
            FlipSFX.Play();
            FlipSFX.pitch += pitchIncrease;
        }

        // Fire on the crossing only. These used to sit outside the increment
        // check, and this event is raised from LateUpdate on EVERY rendered
        // frame — so a flip count parked on 5 restarted the same sample sixty
        // times a second. That was the distortion.
        for (int i = 0; i < MilestoneFlipCounts.Length && i < milestoneSFX.Length; i++)
        {
            int threshold = MilestoneFlipCounts[i];
            if (_lastLiveFlipFloor < threshold && n >= threshold && milestoneSFX[i] != null)
                milestoneSFX[i].Play();
        }

        _lastLiveFlipFloor = n;
    }



}
