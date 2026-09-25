using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One chapter of the story mode: a list of beats keyed to altitude. The
/// StoryModeController plays them as the dog climbs. Edit in the Inspector
/// (Assets/Story/*.asset); the texts are placeholders to be replaced.
/// </summary>
[CreateAssetMenu(fileName = "StoryChapter", menuName = "Crazy Pan Dog/Story Chapter")]
public class StoryChapter : ScriptableObject
{
    public List<StoryBeat> beats = new List<StoryBeat>();
}

public enum StoryBeatKind
{
    /// <summary>A comic panel hanging in the air at its altitude; read in passing.</summary>
    Panel,
    /// <summary>A visual-novel conversation in the box at the bottom; tap to advance.</summary>
    Dialogue,
}

public enum StorySpeaker
{
    Narrator,
    Pandog,
    Gull,
}

[System.Serializable]
public class StoryLine
{
    public StorySpeaker speaker = StorySpeaker.Gull;
    [TextArea(2, 4)] public string text;
}

[System.Serializable]
public class StoryBeat
{
    public StoryBeatKind kind = StoryBeatKind.Panel;

    [Tooltip("Height above the pan (the HUD's metres) at which this beat triggers. A panel hangs there; a dialogue opens once the dog first climbs past it.")]
    public float heightMeters = 100f;

    [Header("Panel")]
    public string title = "CHAPTER 1";
    [TextArea(2, 4)] public string text = "";
    [Tooltip("Horizontal offset of the panel from the dog's column, world units. Alternate left/right so the dog flies past, not through.")]
    public float xOffset = 0f;
    [Range(-8f, 8f)] public float tiltDegrees = -3f;

    [Header("Dialogue")]
    [Tooltip("The gull flies in alongside the dog for this conversation and leaves when it ends.")]
    public bool gullPresent = true;
    public List<StoryLine> lines = new List<StoryLine>();

    [System.NonSerialized] public bool done;
}
