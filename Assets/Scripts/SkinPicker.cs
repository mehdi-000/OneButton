using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The skin choice on the player card: the dog in the avatar circle wearing
/// the chosen skin, arrows either side, swipe or tap to change. Every change
/// spins the dog once round and pops him, with the new skin already on.
/// The choice goes straight to <see cref="DogSkins.Selected"/>.
/// </summary>
public sealed class SkinPicker
{
    static readonly Color Ink = new Color32(59, 33, 96, 255);
    const float SwipeMinPx = 30f;
    const long SpinMs = 380;

    static readonly string[] Options = { "", "Skin_Hut", "Skin_Schleifi", "Skin_Clown", "Skin_Hose1", "Skin_Hose2" };
    static readonly string[] Names = { "CLASSIC", "HAT", "BOW TIE", "CLOWN", "SHORTS", "OVERALLS" };

    readonly Func<Sprite> _body;
    readonly VisualElement _dog;
    readonly Label _name;
    int _index;
    float _pressX = float.NaN;

    public SkinPicker(VisualElement avatar, Func<Sprite> body)
    {
        _body = body;
        var card = avatar.parent;

        var row = new VisualElement();
        row.AddToClassList("skin-picker-row");
        card.Insert(card.IndexOf(avatar), row);
        avatar.RemoveFromHierarchy();

        avatar.AddToClassList("skin-stage");
        avatar.pickingMode = PickingMode.Position;
        _dog = new VisualElement { pickingMode = PickingMode.Ignore };
        _dog.AddToClassList("skin-stage-dog");
        avatar.Add(_dog);

        row.Add(Arrow(-1));
        row.Add(avatar);
        row.Add(Arrow(1));

        _name = new Label { pickingMode = PickingMode.Ignore };
        _name.AddToClassList("skin-name");
        card.Insert(card.IndexOf(row) + 1, _name);

        avatar.RegisterCallback<PointerDownEvent>(e =>
        {
            _pressX = e.position.x;
            avatar.CapturePointer(e.pointerId);
        });
        avatar.RegisterCallback<PointerUpEvent>(e =>
        {
            avatar.ReleasePointer(e.pointerId);
            if (float.IsNaN(_pressX)) return;
            float dx = e.position.x - _pressX;
            _pressX = float.NaN;
            Step(Mathf.Abs(dx) < SwipeMinPx ? 1 : dx < 0f ? 1 : -1);
        });

        Refresh();
    }

    /// <summary>Show the stored choice; called when the card opens.</summary>
    public void Refresh()
    {
        _index = Mathf.Max(0, Array.IndexOf(Options, DogSkins.Selected));
        Show();
    }

    void Step(int dir)
    {
        _index = (_index + dir + Options.Length) % Options.Length;
        DogSkins.Selected = Options[_index];
        Show();
        Spin(dir);
    }

    void Show()
    {
        DogSkinView.Show(_dog, _body(), DogSkins.Load(Options[_index]));
        _name.text = Names[_index];
    }

    void Spin(int dir)
    {
        _dog.experimental.animation.Start(0f, 1f, (int)SpinMs, (e, t) =>
        {
            float turn = 1f - Mathf.Pow(1f - t, 3f);
            e.style.rotate = new Rotate(dir * 360f * turn);
            float pop = 1f + 0.28f * Mathf.Sin(Mathf.PI * t);
            e.style.scale = new Scale(new Vector3(pop, pop, 1f));
        });
    }

    Button Arrow(int dir)
    {
        var b = new Button(() => Step(dir));
        b.AddToClassList("skin-arrow");
        b.generateVisualContent += ctx => DrawChevron(ctx, dir);
        return b;
    }

    static void DrawChevron(MeshGenerationContext ctx, int dir)
    {
        var r = ctx.visualElement.contentRect;
        float h = Mathf.Min(r.width, r.height) / 5f;
        var c = r.center + new Vector2(-0.25f * h * dir, 0f);
        var p = ctx.painter2D;
        p.strokeColor = Ink;
        p.lineWidth = 3.4f;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        p.MoveTo(c + new Vector2(-0.6f * h * dir, -h));
        p.LineTo(c + new Vector2(0.6f * h * dir, 0f));
        p.LineTo(c + new Vector2(-0.6f * h * dir, h));
        p.Stroke();
    }
}
