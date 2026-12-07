using UnityEngine;

//shrinks this rect to the part of the screen that isn't under a notch, punch-hole or rounded corner. the HUD
//and buttons live under it; full-screen layers (backdrops, the map, the result dim) stay on the canvas itself.
//re-applies when the safe area, resolution or orientation changes
[RequireComponent(typeof(RectTransform))]
public class SafeArea : MonoBehaviour
{
    RectTransform _rect;
    Rect _applied;
    Vector2Int _appliedScreen;

    void Awake()
    {
        _rect = (RectTransform)transform;
        if (transform.parent == null || transform.parent.GetComponent<Canvas>() == null)
            throw new System.InvalidOperationException($"SafeArea on {name} must sit directly under a Canvas");
        Apply();
    }

    void Update()
    {
        if (Screen.safeArea != _applied || Screen.width != _appliedScreen.x || Screen.height != _appliedScreen.y) Apply();
    }

    void Apply()
    {
        _applied = Screen.safeArea;
        _appliedScreen = new Vector2Int(Screen.width, Screen.height);
        var screen = new Vector2(Screen.width, Screen.height);
        _rect.anchorMin = _applied.min / screen;
        _rect.anchorMax = _applied.max / screen;
        _rect.offsetMin = Vector2.zero;
        _rect.offsetMax = Vector2.zero;
    }
}
