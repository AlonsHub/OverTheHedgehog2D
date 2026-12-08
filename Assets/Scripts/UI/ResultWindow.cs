using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

//the "Level clear!" / "Oh no!" panel that drops in when the level ends. its rows (title, daisies, scores, the
//record ribbon) stack in a layout group, so a hidden row closes up; the buttons have their own row at the bottom
public class ResultWindow : MonoBehaviour
{
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text titleLabel;
    [SerializeField] private TMP_Text scoreLabel;
    [SerializeField] private TMP_Text bestLabel;
    [SerializeField] private TMP_Text bonusLabel;
    [Tooltip("The \"New record!\" ribbon row")]
    [SerializeField] private GameObject recordRibbon;
    [SerializeField] private Button playAgainButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button mapButton;
    [SerializeField] private Image[] stars;
    [SerializeField] private Sprite earnedSprite;
    [SerializeField] private Sprite unearnedSprite;

    [Header("Copy")]
    [SerializeField] private string winTitle = "Level clear!";
    [SerializeField] private string bossWinTitle = "Boss plucked!";
    [SerializeField] private string loseTitle = "Out of hogs...";

    [Header("Motion")]
    [SerializeField] private float dropDuration = 0.6f;
    [Tooltip("Gap between the buttons popping in, left to right, once the panel has landed")]
    [SerializeField] private float buttonStagger = 0.08f;

    ButtonFeel _againFeel, _nextFeel, _mapFeel;

    //the window starts inactive in the scene, so this runs the first time Show() wakes it up
    void Awake()
    {
        if (panel == null || titleLabel == null || scoreLabel == null || bestLabel == null || bonusLabel == null || recordRibbon == null
            || playAgainButton == null || nextButton == null || mapButton == null || earnedSprite == null || unearnedSprite == null)
            throw new MissingReferenceException($"ResultWindow on {name} is missing a label, the record ribbon, a button or a daisy sprite");
        _againFeel = FeelOf(playAgainButton);
        _nextFeel = FeelOf(nextButton);
        _mapFeel = FeelOf(mapButton);
        playAgainButton.onClick.AddListener(LevelProgress.Replay);
        nextButton.onClick.AddListener(LevelProgress.PlayNext);
        mapButton.onClick.AddListener(LevelProgress.OpenMap);
    }

    static ButtonFeel FeelOf(Button button)
    {
        var feel = button.GetComponent<ButtonFeel>();
        if (feel == null) throw new MissingComponentException($"ResultWindow: {button.name} has no ButtonFeel");
        return feel;
    }

    public void Show(bool won, int score, int best, bool isRecord, int bonus, bool hasNext, int earnedStars)
    {
        if (stars == null || stars.Length != LevelProgress.MaxStars)
            throw new MissingReferenceException($"ResultWindow on {name} needs exactly {LevelProgress.MaxStars} daisy images");
        var minStars = won ? 1 : 0;
        var maxStars = won ? LevelProgress.MaxStars : 0;
        if (earnedStars < minStars || earnedStars > maxStars)
            throw new System.ArgumentOutOfRangeException(nameof(earnedStars), earnedStars, $"ResultWindow: a win shows 1 to {LevelProgress.MaxStars} daisies, a loss none");

        gameObject.SetActive(true);
        //the HUD restart button has no job once the results are up; Play again covers it
        var restart = FindFirstObjectByType<RestartButton>();
        if (restart != null) restart.gameObject.SetActive(false);

        bool boss = GameManager.Instance != null && GameManager.Instance.Level != null && GameManager.Instance.Level.isBoss;
        titleLabel.text = won ? (boss ? bossWinTitle : winTitle) : loseTitle;
        Sfx.PlayDelayed(won ? (boss ? "boss_win" : "win") : "lose", dropDuration * 0.5f);
        scoreLabel.text = $"Score  {score:N0}";
        bestLabel.text = $"Best  {best:N0}";
        bonusLabel.gameObject.SetActive(won && bonus > 0);
        bonusLabel.text = $"+{bonus:N0} for spared hogs";
        recordRibbon.SetActive(won && isRecord);

        //Next leads when there is a next level; otherwise Play again does
        bool next = won && hasNext;
        nextButton.gameObject.SetActive(next);
        _nextFeel.SetPrimary(next);
        _againFeel.SetPrimary(!next);

        //the daisies GameManager worked out for this result
        for (int i = 0; i < stars.Length; i++)
        {
            if (stars[i] == null) throw new MissingReferenceException($"ResultWindow on {name}: daisy {i + 1} is missing");
            stars[i].gameObject.SetActive(true);
            //an open daisy for each one earned, a closed bud for the rest
            stars[i].sprite = i < earnedStars ? earnedSprite : unearnedSprite;
            stars[i].color = i < earnedStars ? Color.white : new Color(0.85f, 0.85f, 0.8f, 0.9f);
            stars[i].transform.localScale = Vector3.zero;
            stars[i].transform.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetDelay(dropDuration + 0.15f * i).SetUpdate(true).SetLink(gameObject);
            if (i < earnedStars) Sfx.PlayDelayed("star", dropDuration + 0.15f * i, 1f);
        }

        //swing in from above, then the buttons pop in one after another
        Vector2 target = panel.anchoredPosition;
        panel.anchoredPosition = target + Vector2.up * 900f;
        panel.DOKill();
        panel.DOAnchorPos(target, dropDuration).SetEase(Ease.OutBounce).SetUpdate(true).SetLink(gameObject);
        float popAt = dropDuration;
        foreach (var feel in new[] { _mapFeel, _againFeel, _nextFeel })
        {
            if (!feel.gameObject.activeSelf) continue;
            feel.PopIn(popAt);
            popAt += buttonStagger;
        }
    }
}
