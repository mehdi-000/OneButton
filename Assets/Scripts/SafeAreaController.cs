using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Applies the device safe area (notch, Dynamic Island, home indicator) as padding on
/// the UIDocument's root element. UI Toolkit has no built-in equivalent of uGUI's
/// safe-area handling, so without this the HUD hugs the physical screen edges.
///
/// Screen.safeArea is in screen pixels; the panel works in logical units, so the
/// insets are converted through RuntimePanelUtils before being applied.
/// </summary>
[RequireComponent(typeof(UIDocument))]
[DisallowMultipleComponent]
public class SafeAreaController : MonoBehaviour
{
    UIDocument _document;
    Rect _appliedSafeArea = new Rect(-1f, -1f, -1f, -1f);

    void OnEnable()
    {
        _document = GetComponent<UIDocument>();
        Apply();
    }

    // Cheap comparison per frame; orientation changes and iPad Stage Manager can
    // alter the safe area at runtime, and there is no callback for it.
    void Update() => Apply();

    void Apply()
    {
        if (_document == null || _document.rootVisualElement == null)
            return;

        Rect safeArea = Screen.safeArea;
        if (safeArea == _appliedSafeArea)
            return;

        var root = _document.rootVisualElement;
        if (root.panel == null)
            return;

        // Screen space has its origin bottom-left; panel space top-left. Convert the
        // two corners and derive the four insets in panel units.
        Vector2 topLeft = RuntimePanelUtils.ScreenToPanel(
            root.panel, new Vector2(safeArea.xMin, Screen.height - safeArea.yMax));
        Vector2 bottomRight = RuntimePanelUtils.ScreenToPanel(
            root.panel, new Vector2(Screen.width - safeArea.xMax, safeArea.yMin));

        root.style.paddingLeft = Mathf.Max(0f, topLeft.x);
        root.style.paddingTop = Mathf.Max(0f, topLeft.y);
        root.style.paddingRight = Mathf.Max(0f, bottomRight.x);
        root.style.paddingBottom = Mathf.Max(0f, bottomRight.y);

        _appliedSafeArea = safeArea;
    }
}
