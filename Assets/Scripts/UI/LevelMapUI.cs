using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

//the garden path: one flower pot per level, planted on the stepping stones. locked levels get the
//empty pot, done ones get a daisy and their best score
public class LevelMapUI : MonoBehaviour
{
    [Tooltip("One per level, in catalogue order. Extra anchors are ignored, missing ones are stacked at the last")]
    [SerializeField] private RectTransform[] nodeAnchors;
    [SerializeField] private LevelNodeUI nodePrefab;
    [SerializeField] private Button backButton;
    [SerializeField] private RectTransform hedgehogMarker;
    [Tooltip("Scrolls the painting wherever it is bigger than the screen")]
    [SerializeField] private ScrollRect scroll;

    ScrollCover _cover;

    void Start()
    {
        if (nodeAnchors == null || nodeAnchors.Length == 0 || nodePrefab == null || backButton == null || hedgehogMarker == null || scroll == null)
            throw new MissingReferenceException($"LevelMapUI on {name} is missing its anchors, node prefab, back button, marker or scroll view");
        _cover = scroll.content != null ? scroll.content.GetComponent<ScrollCover>() : null;
        if (_cover == null)
            throw new MissingComponentException($"LevelMapUI on {name}: the scroll view's content needs a ScrollCover");
        var catalogue = LevelCatalogue.Load();
        if (catalogue == null)
            throw new MissingReferenceException("LevelMapUI: no LevelCatalogue in Resources");

        Music.Play("music_garden", 1.5f, 0.5f);
        backButton.onClick.AddListener(LevelProgress.OpenStart);

        int furthest = Mathf.Min(Mathf.Max(LevelProgress.UnlockedIndex, LevelProgress.FirstRealLevel), catalogue.Count - 1);

        for (int i = 0; i < catalogue.Count; i++)
        {
            RectTransform anchor = nodeAnchors[Mathf.Min(i, nodeAnchors.Length - 1)];
            LevelNodeUI node = Instantiate(nodePrefab, anchor);
            node.name = $"LevelNode_{i + 1}";
            var rect = (RectTransform)node.transform;
            rect.anchoredPosition = Vector2.zero;

            node.Setup(i, catalogue.Get(i), LevelProgress.IsUnlocked(i), LevelProgress.BestScore(i), LevelProgress.BestStars(i));

            //stagger them sprouting up the path
            rect.localScale = Vector3.zero;
            rect.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetDelay(0.08f * i).SetLink(node.gameObject);
            //each pot pops up a touch higher than the last
            Sfx.PlayDelayed("node_pop", 0.08f * i, 0.7f);
        }

        //the hedgehog sits on the furthest stone reached
        RectTransform furthestStone = nodeAnchors[Mathf.Min(furthest, nodeAnchors.Length - 1)];
        hedgehogMarker.SetParent(furthestStone, false);
        //to the left of the pot at its base, clear of the daisies under the pot above
        hedgehogMarker.anchoredPosition = new Vector2(-85f, 6f);
        hedgehogMarker.SetAsLastSibling();
        hedgehogMarker.DOAnchorPosY(16f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(hedgehogMarker.gameObject);

        CentreOn(furthestStone);
    }

    //scrolls so the stone sits mid-screen, as far as the painting allows
    void CentreOn(RectTransform stone)
    {
        Canvas.ForceUpdateCanvases();
        _cover.Refresh();
        Canvas.ForceUpdateCanvases();
        RectTransform content = scroll.content;
        Rect view = scroll.viewport.rect;
        //the stone's distance from the painting's bottom-left corner
        Vector2 stoneAt = (Vector2)content.InverseTransformPoint(stone.position) - content.rect.min;
        Vector2 overflow = content.rect.size - view.size;
        //an axis where the whole painting already fits has nothing to scroll
        if (overflow.x > 0f) scroll.horizontalNormalizedPosition = Mathf.Clamp01((stoneAt.x - view.width * 0.5f) / overflow.x);
        if (overflow.y > 0f) scroll.verticalNormalizedPosition = Mathf.Clamp01((stoneAt.y - view.height * 0.5f) / overflow.y);
    }
}
