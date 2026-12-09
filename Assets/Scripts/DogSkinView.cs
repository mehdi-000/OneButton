using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The dog as a UI picture with its skin on top, placed the way
/// <see cref="DogSkins"/> places it in the world: the skin's full canvas centred
/// on the body's pivot, at the body's scale. The element shows the body with
/// scale-to-fit; the skin is a child laid over it.
/// </summary>
public static class DogSkinView
{
    const string LayerName = "dog-skin";

    public static void Show(VisualElement dog, Sprite body, Sprite skin)
    {
        if (dog == null || body == null) return;
        dog.style.backgroundImage = new StyleBackground(body);
        var layer = dog.Q<VisualElement>(LayerName) ?? AddLayer(dog);
        layer.userData = new Pair(body, skin);
        layer.style.backgroundImage = skin != null ? new StyleBackground(skin) : new StyleBackground(StyleKeyword.None);
        layer.style.display = skin != null ? DisplayStyle.Flex : DisplayStyle.None;
        Fit(dog, layer);
    }

    sealed class Pair
    {
        public readonly Sprite Body, Skin;
        public Pair(Sprite body, Sprite skin) { Body = body; Skin = skin; }
    }

    static VisualElement AddLayer(VisualElement dog)
    {
        var layer = new VisualElement { name = LayerName, pickingMode = PickingMode.Ignore };
        layer.style.position = Position.Absolute;
        dog.style.overflow = Overflow.Visible;
        dog.Add(layer);
        dog.RegisterCallback<GeometryChangedEvent>(_ => Fit(dog, layer));
        return layer;
    }

    static void Fit(VisualElement dog, VisualElement layer)
    {
        if (!(layer.userData is Pair p) || p.Skin == null) return;
        float w = dog.resolvedStyle.width, h = dog.resolvedStyle.height;
        if (float.IsNaN(w) || float.IsNaN(h) || w <= 0f || h <= 0f) return;

        var body = p.Body.rect;
        float scale = Mathf.Min(w / body.width, h / body.height);
        float side = p.Skin.rect.width * scale;
        // Sprite pivots count from the bottom, UI from the top.
        float pivotX = 0.5f * w + (p.Body.pivot.x - 0.5f * body.width) * scale;
        float pivotY = 0.5f * h - (p.Body.pivot.y - 0.5f * body.height) * scale;
        layer.style.width = side;
        layer.style.height = side;
        layer.style.left = pivotX - 0.5f * side;
        layer.style.top = pivotY - 0.5f * side;
    }
}
