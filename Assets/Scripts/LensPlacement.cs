using UnityEngine;

/// <summary>
/// One frame's worth of instructions from <see cref="LensLayoutDirector"/>. All
/// of it is optional: a lens with nothing set behaves exactly as it always did.
/// </summary>
public struct LensPlacement
{
    /// <summary>
    /// Where the bubble is anchored instead of on its dog (the lens's own offset
    /// still applies on top). Unset = sit on the dog, as usual.
    /// </summary>
    public Vector3? Position;

    /// <summary>
    /// Added straight onto wherever the bubble ends up, unsmoothed: the
    /// sideways give of two lenses brushing past each other. The eased
    /// Position would trail a fast dog; this rides on it exactly.
    /// </summary>
    public Vector3 Nudge;

    public float ScaleMultiplier;

    /// <summary>
    /// Per-axis scale on top of ScaleMultiplier — the squash &amp; stretch of the
    /// klatsch. (1,1) = round. The picture deforms with the glass, which is the
    /// point: a squashed water balloon squashes its contents.
    /// </summary>
    public Vector2 ScaleXY;

    /// <summary>
    /// 0 = its own outline, 1 = outline thinned right down. Two circles pressed
    /// together with their facing rims still drawn read as two circles; thinned,
    /// the union reads as one shape.
    /// </summary>
    public float BorderFade;

    /// <summary>
    /// Colour the lobe's fill is dragged toward, and how far. Lobes tinted their
    /// own separate colours read as separate discs no matter how good the
    /// outline is — the seam just becomes a colour seam. Converging the tints
    /// is what turns them into one body of liquid.
    /// </summary>
    public Color FusionTint;
    public float TintBlend;

    /// <summary>
    /// Whole-bubble opacity, 0..1. Used for the absorption: a spare bubble fades
    /// out as it slides into the host, and back in as it re-emerges.
    /// </summary>
    public float Opacity;

    /// <summary>
    /// Stand down — the group is fused into one bubble and this is not it. That
    /// bubble shows this lens's dog in its own band.
    /// </summary>
    public bool Hidden;
}
