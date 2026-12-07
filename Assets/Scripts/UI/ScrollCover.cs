using UnityEngine;
using UnityEngine.UI;

//sizes a scroll view's content picture so it always covers the viewport at the picture's own aspect: full width
//and taller than the screen on wide screens (the ScrollRect then scrolls it up and down), full height and cropped
//at the sides, centred, on narrow ones. it drives only the size, anchors and pivot; the ScrollRect owns the position
[ExecuteAlways]
[RequireComponent(typeof(Image))]
public class ScrollCover : MonoBehaviour
{
    RectTransform _rect;
    RectTransform _viewport;
    Image _picture;
    Vector2 _coveredSize = new Vector2(-1f, -1f);
    DrivenRectTransformTracker _tracker;

    void OnEnable()
    {
        _rect = (RectTransform)transform;
        _picture = GetComponent<Image>();
        _viewport = transform.parent as RectTransform;
        if (_viewport == null || _picture.sprite == null)
        {
            enabled = false;
            throw new System.InvalidOperationException($"ScrollCover on {name} needs a sprite on its Image and must sit under the scroll view's viewport");
        }
        _tracker.Add(this, _rect, DrivenTransformProperties.Anchors | DrivenTransformProperties.Pivot | DrivenTransformProperties.SizeDelta);
        Refresh();
    }

    void OnDisable() => _tracker.Clear();

    void Update()
    {
        if (_viewport.rect.size != _coveredSize) Refresh();
    }

    public void Refresh()
    {
        Vector2 view = _viewport.rect.size;
        _coveredSize = view;
        float aspect = _picture.sprite.rect.width / _picture.sprite.rect.height;
        float width = Mathf.Max(view.x, view.y * aspect);
        //top-centre, so a fresh map starts at the top and a narrow screen crops both sides evenly
        _rect.anchorMin = _rect.anchorMax = new Vector2(0.5f, 1f);
        _rect.pivot = new Vector2(0.5f, 1f);
        _rect.sizeDelta = new Vector2(width, width / aspect);
    }
}
