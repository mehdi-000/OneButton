using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// A sticker in the top left of the title and the game-over card that picks
/// how the next run of the ceiling variant shows the second ceiling
/// (CeilingStages.TwoPanMode). The choice is kept in PlayerPrefs and read at the
/// start of the next run. Taps are hit-tested by hand, the way the title's own
/// zones are, and the press is swallowed so it does not also start the game.
/// Runs before the UI controller. Added by CeilingStages.
/// </summary>
[DefaultExecutionOrder(-50)]
public class CeilingModeToggle : MonoBehaviour
{
    static readonly Color Ink = new Color32(59, 33, 96, 255);
    static readonly Color Paper = new Color32(255, 243, 220, 255);

    UIDocument _doc;
    VisualElement _column, _modeCard;
    Label _modeLabel;
    CeilingStages.TwoPanMode _mode;

    void Start()
    {
        PanelSettings panel = null;
        foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            if (d.visualTreeAsset != null && d.visualTreeAsset.name == "CrazyPanDogUI") { panel = d.panelSettings; break; }
        if (panel == null) { enabled = false; return; }
        _mode = CeilingStages.SavedMode(CeilingStages.TwoPanMode.SplitStages);

        var ui = new GameObject("Ceiling Mode Toggle UI");
        ui.transform.SetParent(transform, false);
        _doc = ui.AddComponent<UIDocument>();
        _doc.panelSettings = panel;
        _doc.sortingOrder = 4;
        var root = _doc.rootVisualElement;
        root.pickingMode = PickingMode.Ignore;
        root.style.position = Position.Absolute;
        root.style.left = 0; root.style.top = 0; root.style.right = 0; root.style.bottom = 0;

        _column = new VisualElement { name = "Ceiling Toggles", pickingMode = PickingMode.Ignore };
        _column.style.position = Position.Absolute;
        _column.style.left = Length.Percent(3);
        _column.style.top = Length.Percent(2.5f);
        root.Add(_column);

        _modeCard = Card(out _modeLabel, -2f);
        Refresh();
    }

    VisualElement Card(out Label label, float tilt)
    {
        var card = new VisualElement { pickingMode = PickingMode.Ignore };
        var cs = card.style;
        cs.paddingTop = 6; cs.paddingBottom = 6; cs.paddingLeft = 12; cs.paddingRight = 12;
        cs.backgroundColor = Paper;
        cs.borderTopWidth = cs.borderBottomWidth = cs.borderLeftWidth = cs.borderRightWidth = 3;
        cs.borderTopColor = cs.borderBottomColor = cs.borderLeftColor = cs.borderRightColor = Ink;
        cs.borderTopLeftRadius = cs.borderTopRightRadius = cs.borderBottomLeftRadius = cs.borderBottomRightRadius = 12;
        cs.rotate = new Rotate(new Angle(tilt, AngleUnit.Degree));
        cs.alignSelf = Align.FlexStart;
        label = new Label { pickingMode = PickingMode.Ignore };
        label.style.color = Ink;
        label.style.fontSize = 22;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.marginBottom = 0; label.style.marginTop = 0;
        card.Add(label);
        var hint = new Label { text = "antippen zum Wechseln", pickingMode = PickingMode.Ignore };
        hint.style.color = Ink;
        hint.style.fontSize = 14;
        hint.style.opacity = 0.7f;
        hint.style.marginTop = 0;
        card.Add(hint);
        _column.Add(card);
        return card;
    }

    void Refresh()
    {
        _modeLabel.text = _mode == CeilingStages.TwoPanMode.SplitStages ? "Decke: Zwei Bühnen" : "Decke: Landekamera";
    }

    void Update()
    {
        if (_column == null) return;
        bool show = !CrazyPanDogUIController.GameStarted;
        _column.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show || CameraFlyIn.SwallowsTaps) return;

        var ptr = Pointer.current;
        if (ptr == null || !ptr.press.wasPressedThisFrame) return;
        var panel = _doc.rootVisualElement.panel;
        if (panel == null) return;
        var pos = ptr.position.ReadValue();
        Vector2 p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pos.x, Screen.height - pos.y));

        if (Hit(_modeCard, p))
        {
            _mode = _mode == CeilingStages.TwoPanMode.SplitStages ? CeilingStages.TwoPanMode.LandingCamera : CeilingStages.TwoPanMode.SplitStages;
            PlayerPrefs.SetInt(CeilingStages.ModePref, (int)_mode);
        }
        else return;
        PlayerPrefs.Save();
        Refresh();
        CameraFlyIn.SwallowTap();
    }

    static bool Hit(VisualElement card, Vector2 p)
    {
        var r = card.worldBound;
        r.xMin -= 10f; r.yMin -= 6f; r.xMax += 10f; r.yMax += 6f;
        return r.Contains(p);
    }
}
