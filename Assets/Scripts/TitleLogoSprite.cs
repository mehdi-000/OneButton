using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Draws the title logo in the world instead of on the UI panel, so the attract
/// dog flies in FRONT of it and the logo no longer has to fade out of its way.
/// The UI element stays in the layout as the placeholder that says where and how
/// big the logo is: this sprite copies its screen rectangle and its effective
/// opacity every frame, and the element's own image is tinted invisible.
/// </summary>
public class TitleLogoSprite : MonoBehaviour
{
    // In front of the wall and its decor (z 0 … -0.31), behind the pan (-1.54) and the dog (-5).
    const float Depth = -0.5f;

    VisualElement _placeholder;
    SpriteRenderer _renderer;
    Camera _cam;

    /// <summary>The live title logo, for the opening to build its pieces on.</summary>
    public static TitleLogoSprite Current { get; private set; }

    /// <summary>
    /// While the opening assembles the logo from pieces (OpeningLogoBuild):
    /// keep placing it although the title screen is still hidden, and leave
    /// the whole picture undrawn.
    /// </summary>
    public bool Assembling { get; set; }

    public Material Material => _renderer != null ? _renderer.sharedMaterial : null;

    public static TitleLogoSprite Create(VisualElement placeholder, Material material)
    {
        var go = new GameObject("TitleLogoSprite");
        var logo = go.AddComponent<TitleLogoSprite>();
        logo._placeholder = placeholder;
        logo._renderer = go.AddComponent<SpriteRenderer>();
        if (material != null) logo._renderer.sharedMaterial = material;
        logo._renderer.enabled = false;
        Current = logo;
        return logo;
    }

    void LateUpdate()
    {
        _renderer.enabled = false;
        if (_placeholder == null || _placeholder.panel == null) return;
        if (_cam == null) _cam = Camera.main;
        if (_cam == null || (_renderer.sprite == null && !TryMakeSprite())) return;

        float alpha = Assembling ? 1f : EffectiveOpacity(_placeholder);
        Rect box = _placeholder.worldBound;
        float panelWidth = _placeholder.panel.visualTree.layout.width;
        if (alpha <= 0.001f || box.width < 1f || float.IsNaN(box.width) || panelWidth <= 0f) return;

        // Panel units to screen pixels; panel y runs down, screen y up.
        float toScreen = Screen.width / panelWidth;
        var tex = _renderer.sprite.texture;
        // The element scales its image to fit: the limiting side fills the box, centred.
        float fit = Mathf.Min(box.width / tex.width, box.height / tex.height);
        var centre = new Vector2(box.center.x * toScreen, Screen.height - box.center.y * toScreen);
        float distance = Depth - _cam.transform.position.z;
        Vector3 mid = _cam.ScreenToWorldPoint(new Vector3(centre.x, centre.y, distance));
        Vector3 right = _cam.ScreenToWorldPoint(new Vector3(centre.x + tex.width * fit * toScreen, centre.y, distance));

        transform.position = mid;
        transform.localScale = Vector3.one * ((right.x - mid.x) / _renderer.sprite.bounds.size.x);
        _renderer.color = new Color(1f, 1f, 1f, alpha);
        _renderer.enabled = !Assembling;
    }

    /// <summary>
    /// Where a pixel of the logo image shows on screen, as a viewport point
    /// (0..1, y up). Independent of the camera: the logo is laid out by the UI.
    /// </summary>
    public bool TryImagePixelToViewport(Vector2 px, Vector2 imageSize, out Vector2 viewport)
    {
        viewport = default;
        if (_placeholder == null || _placeholder.panel == null) return false;
        Rect box = _placeholder.worldBound;
        var panel = _placeholder.panel.visualTree.layout;
        if (box.width < 1f || float.IsNaN(box.width) || panel.width <= 0f || panel.height <= 0f) return false;
        // The element scales its image to fit: the limiting side fills the box, centred.
        float fit = Mathf.Min(box.width / imageSize.x, box.height / imageSize.y);
        float x = box.center.x + (px.x - imageSize.x * 0.5f) * fit;
        float y = box.center.y + (px.y - imageSize.y * 0.5f) * fit;
        viewport = new Vector2(x / panel.width, 1f - y / panel.height);
        return true;
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    bool TryMakeSprite()
    {
        var tex = _placeholder.resolvedStyle.backgroundImage.texture;
        if (tex == null) return false;
        _renderer.sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        // The element keeps its image (the launch intro copies it) but no longer draws it.
        _placeholder.style.unityBackgroundImageTintColor = Color.clear;
        return true;
    }

    static float EffectiveOpacity(VisualElement element)
    {
        float alpha = 1f;
        for (var e = element; e != null; e = e.parent)
        {
            var style = e.resolvedStyle;
            if (style.display == DisplayStyle.None || style.visibility == Visibility.Hidden) return 0f;
            alpha *= style.opacity;
        }
        return alpha;
    }
}
