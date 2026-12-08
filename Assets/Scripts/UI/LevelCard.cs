using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

//the level's name and its one idea on the advice plank as the level opens. it stays up until the first press
//anywhere: grabbing the pouch counts, and that same press still starts the aim. boss levels wait for the
//fly-in to finish; the tutorial keeps the plank for its own hints
public class LevelCard : MonoBehaviour
{
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text titleLabel;
    [SerializeField] private TMP_Text blurbLabel;
    [SerializeField] private BossIntro bossIntro;

    [Header("Motion")]
    [SerializeField] private float popSeconds = 0.35f;
    [SerializeField] private float hideSeconds = 0.2f;

    bool _open;
    Tween _tween;

    void Awake()
    {
        if (panel == null || titleLabel == null || blurbLabel == null || bossIntro == null)
            throw new MissingReferenceException($"LevelCard on {name} needs its panel, title label, blurb label and the boss intro");
        panel.localScale = Vector3.zero;
    }

    void Start()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Level == null)
            throw new MissingReferenceException("LevelCard: needs a GameManager with a level");
        var level = gm.Level;
        if (level.isTutorial)
        {
            gameObject.SetActive(false);
            return;
        }
        if (string.IsNullOrWhiteSpace(level.title) || string.IsNullOrWhiteSpace(level.blurb))
            throw new InvalidOperationException($"LevelCard: level {level.name} needs a title and a blurb");

        if (level.isBoss) bossIntro.Finished += Open;
        else Open();
    }

    void OnDestroy() => bossIntro.Finished -= Open;

    void Update()
    {
        //the level can also end without a press reaching here (the results take the screen): the card never stays under them
        if (_open && (Input.GetMouseButtonDown(0) || GameManager.Instance.IsOver)) Close();
    }

    void Open()
    {
        _open = true;
        ShowVisual();
    }

    void Close()
    {
        _open = false;
        HideVisual();
    }

    void ShowVisual()
    {
        var level = GameManager.Instance.Level;
        titleLabel.text = level.title;
        blurbLabel.text = level.blurb;
        _tween?.Kill();
        panel.localScale = Vector3.one * 0.85f;
        _tween = panel.DOScale(1f, popSeconds).SetEase(Ease.OutBack).SetLink(gameObject);
        Sfx.Play("node_pop", 0.5f);
    }

    void HideVisual()
    {
        _tween?.Kill();
        _tween = panel.DOScale(0f, hideSeconds).SetEase(Ease.InBack).SetLink(gameObject);
    }
}
