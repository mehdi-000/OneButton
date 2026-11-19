using UnityEngine;

/// <summary>
/// Keeps a minimum slice of the world visible regardless of screen aspect ratio.
///
/// An orthographic camera's size fixes the visible HEIGHT; the visible width falls out of
/// the aspect ratio. On a long phone (19.5:9) that means less width than on 16:9, which is
/// what cropped the pan on the sides. This component derives the base ortho size from a
/// required world width as well, so narrow screens grow vertically instead of losing
/// horizontal content.
/// </summary>
[DisallowMultipleComponent]
public class CameraAspectFitter : MonoBehaviour
{
    [Tooltip("World units that must stay visible horizontally on every aspect ratio.")]
    [SerializeField] float minVisibleWorldWidth = 6.75f;

    [Tooltip("World units that must stay visible vertically on every aspect ratio.")]
    [SerializeField] float minVisibleWorldHeight = 12f;

    [Tooltip("Camera whose aspect drives the fit. Falls back to Camera.main.")]
    [SerializeField] Camera referenceCamera;

    float _cachedAspect = -1f;
    float _effectiveBaseOrthoSize;

    /// <summary>Base ortho size that satisfies both minimums for the current aspect.</summary>
    public float EffectiveBaseOrthoSize
    {
        get
        {
            Recalculate();
            return _effectiveBaseOrthoSize;
        }
    }

    void Awake() => Recalculate();

    void Recalculate()
    {
        float aspect = CurrentAspect();
        if (Mathf.Approximately(aspect, _cachedAspect))
            return;

        _cachedAspect = aspect;

        float fromHeight = minVisibleWorldHeight * 0.5f;
        float fromWidth = aspect > 0.0001f ? minVisibleWorldWidth * 0.5f / aspect : fromHeight;

        _effectiveBaseOrthoSize = Mathf.Max(fromHeight, fromWidth);
    }

    /// <summary>
    /// Prefers the rendering camera's aspect. Screen.width/height is deliberately a last
    /// resort: inside the Editor it reports the Game view's backing window, not the chosen
    /// device resolution, which yields a wrong aspect during play-mode verification.
    /// </summary>
    float CurrentAspect()
    {
        if (referenceCamera == null)
            referenceCamera = Camera.main;

        if (referenceCamera != null && referenceCamera.aspect > 0.0001f)
            return referenceCamera.aspect;

        if (Screen.height <= 0) return 1f;
        return (float)Screen.width / Screen.height;
    }
}

/// <summary>
/// Whether the game is showing on a screen wider than it is tall (a desktop window
/// or monitor) instead of the phone-shaped screen it was laid out for.
/// </summary>
public static class ScreenShape
{
    public static float Aspect
    {
        get
        {
            // The rendering camera first: in the Editor Screen reports the Game view's
            // backing window, not the chosen resolution.
            var cam = Camera.main;
            if (cam != null && cam.aspect > 0.0001f) return cam.aspect;
            return Screen.height > 0 ? (float)Screen.width / Screen.height : 1f;
        }
    }

    public static bool Landscape => Aspect > 1.05f;
}
