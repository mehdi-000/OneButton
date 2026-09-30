using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One chapter of the story mode: encounters keyed to altitude. Each encounter
/// is a character waiting at the side of the climb. When the dog first gets
/// close it calls out in a speech bubble; if it has lines, the visual-novel
/// box opens for the conversation. Second visits only get the repeat bubble.
/// Edit in the Inspector (Assets/Story/*.asset); texts are placeholders.
/// </summary>
[CreateAssetMenu(fileName = "StoryChapter", menuName = "Crazy Pan Dog/Story Chapter")]
public class StoryChapter : ScriptableObject
{
    public List<StoryBeat> beats = new List<StoryBeat>();
}

public enum StorySpeaker
{
    Narrator,
    Pandog,
    /// <summary>The character of this encounter.</summary>
    Npc,
}

[System.Serializable]
public class StoryLine
{
    public StorySpeaker speaker = StorySpeaker.Npc;
    [TextArea(2, 4)] public string text;
}

[System.Serializable]
public class StoryBeat
{
    [Tooltip("Height above the pan (the HUD's metres) where this character waits.")]
    public float heightMeters = 100f;

    [Header("Character")]
    public string npcName = "GULL";
    [Tooltip("Sprite of the character. Empty = the gull.")]
    public Sprite npcSprite;
    public float npcScale = 0.09f;
    [Tooltip("Which side of the view the character waits on: negative = left edge, otherwise right edge.")]
    public float xOffset = 3f;

    [Header("Speech bubble")]
    [Tooltip("Called out the first time the dog approaches.")]
    [TextArea(1, 3)] public string bubbleText = "Hey!";
    [Tooltip("Shown on later visits instead (empty = nothing).")]
    [TextArea(1, 3)] public string repeatBubbleText = "";

    [Header("Conversation (visual-novel box)")]
    public List<StoryLine> lines = new List<StoryLine>();

    [System.NonSerialized] public bool done;
}
