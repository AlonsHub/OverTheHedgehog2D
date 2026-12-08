using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

//makes a raised button feel physical (UI redesign, agreed with the Art Director 2026-12-08). The button is a
//still hit area holding a body; the body holds a dark base and the face that sits on it:
//  - hover: the body lifts a few pixels, the face brightens, a soft tick
//  - press: the face slides down onto its base (the lip almost disappears); the hit area never moves
//  - release: the face springs back and the body gives a small squash
//  - the screen's main button breathes slowly and a faint warm shine crosses its face now and then
//sits beside ButtonSfx, which owns the click sound
[RequireComponent(typeof(Button))]
public class ButtonFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("Parts")]
    [Tooltip("Shadow, base and face: lifts on hover, squashes on release")]
    [SerializeField] private RectTransform body;
    [Tooltip("The coloured top that slides down onto the base when pressed")]
    [SerializeField] private RectTransform face;
    [SerializeField] private Graphic faceGraphic;
    [Tooltip("Warm band inside the face (the face masks it); only the main button shows it")]
    [SerializeField] private RectTransform shine;

    [Header("Press")]
    [Tooltip("Reference pixels the face sinks when pressed: the lip goes from 12% to about 2% of the face height")]
    [SerializeField] private float pressTravel;
    [SerializeField] private float pressSeconds = 0.08f;
    [SerializeField] private float releaseSeconds = 0.18f;
    [Tooltip("At most 3%")]
    [SerializeField] private float releaseSquash = 0.03f;

    [Header("Hover")]
    [SerializeField] private float hoverLift = 3f;
    [SerializeField] private float hoverBrightness = 1.08f;
    [SerializeField] private string hoverSound = "ui_hover";

    [Header("Main button")]
    [Tooltip("The one button on its screen that breathes and shines")]
    [SerializeField] private bool primary;
    [SerializeField] private float breatheScale = 0.015f;
    [SerializeField] private float breatheSeconds = 3f;
    [SerializeField] private Vector2 shineEverySeconds = new Vector2(3.5f, 6f);
    [SerializeField] private float shineSeconds = 0.7f;

    [Header("Pop-in")]
    [SerializeField] private float popSeconds = 0.35f;

    Button _button;
    Vector2 _bodyRest, _faceRest, _shineFrom, _shineTo;
    Color _faceColor;
    bool _hovered, _pressed, _popping;
    Tween _breath, _shineLoop, _lift, _squash;

    public bool Primary => primary;

    void Awake()
    {
        _button = GetComponent<Button>();
        if (body == null || face == null || faceGraphic == null || shine == null)
            throw new MissingReferenceException($"ButtonFeel on {name} needs its body, face, face graphic and shine");
        if (pressTravel <= 0f)
            throw new System.InvalidOperationException($"ButtonFeel on {name}: press travel must be above 0 (the builder sets it from the face height)");
        _bodyRest = body.anchoredPosition;
        _faceRest = face.anchoredPosition;
        _faceColor = faceGraphic.color;
        //the shine crosses from just outside the face's left edge to just outside its right
        float half = face.rect.width * 0.5f + shine.rect.width;
        _shineFrom = new Vector2(-half, 0f);
        _shineTo = new Vector2(half, 0f);
    }

    void OnEnable()
    {
        if (!_popping) StartIdleVisual();
    }

    void OnDisable()
    {
        StopIdleVisual();
        body.DOKill();
        face.DOKill();
        faceGraphic.DOKill();
        transform.DOKill();
        body.anchoredPosition = _bodyRest;
        body.localScale = Vector3.one;
        face.anchoredPosition = _faceRest;
        faceGraphic.color = _faceColor;
        transform.localScale = Vector3.one;
        _hovered = _pressed = _popping = false;
    }

    //the window that shows this button decides which one is the main one (results: Next, else Play again)
    public void SetPrimary(bool value)
    {
        if (primary == value) return;
        primary = value;
        if (!isActiveAndEnabled || _popping) return;
        StopIdleVisual();
        StartIdleVisual();
    }

    //grows in from nothing after a delay, for windows that open with their buttons one after another
    public void PopIn(float delay)
    {
        StopIdleVisual();
        transform.DOKill();
        _popping = true;
        transform.localScale = Vector3.zero;
        transform.DOScale(1f, popSeconds).SetEase(Ease.OutBack).SetDelay(delay).SetUpdate(true).SetLink(gameObject)
            .OnComplete(() => { _popping = false; StartIdleVisual(); });
    }

    public void OnPointerEnter(PointerEventData e)
    {
        if (!_button.interactable) return;
        _hovered = true;
        if (!string.IsNullOrEmpty(hoverSound)) Sfx.Play(hoverSound);
        HoverVisual();
    }

    public void OnPointerExit(PointerEventData e)
    {
        _hovered = false;
        HoverVisual();
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (!_button.interactable) return;
        _pressed = true;
        face.DOKill();
        face.DOAnchorPos(_faceRest + Vector2.down * pressTravel, pressSeconds).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        HoverVisual();
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (!_pressed) return;
        _pressed = false;
        face.DOKill();
        face.DOAnchorPos(_faceRest, releaseSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
        _squash?.Kill();
        body.localScale = Vector3.one;
        _squash = body.DOScale(new Vector3(1f + releaseSquash, 1f - releaseSquash, 1f), releaseSeconds * 0.5f)
            .SetEase(Ease.OutQuad).SetLoops(2, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
        HoverVisual();
    }

    //lift and tint follow the hover/press state; position and scale tweens on the body are separate tweens
    void HoverVisual()
    {
        float lift = _hovered && !_pressed ? hoverLift : 0f;
        float bright = _pressed ? 0.94f : _hovered ? hoverBrightness : 1f;
        _lift?.Kill();
        _lift = body.DOAnchorPos(_bodyRest + Vector2.up * lift, 0.15f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        faceGraphic.DOKill();
        faceGraphic.DOColor(new Color(_faceColor.r * bright, _faceColor.g * bright, _faceColor.b * bright, _faceColor.a), 0.12f).SetUpdate(true).SetLink(gameObject);
    }

    void StartIdleVisual()
    {
        shine.gameObject.SetActive(primary);
        if (!primary) return;
        transform.localScale = Vector3.one;
        _breath = transform.DOScale(1f + breatheScale, breatheSeconds * 0.5f).SetEase(Ease.InOutSine)
            .SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
        QueueShine();
    }

    void QueueShine()
    {
        shine.anchoredPosition = _shineFrom;
        _shineLoop = DOTween.Sequence()
            .AppendInterval(Random.Range(shineEverySeconds.x, shineEverySeconds.y))
            .Append(shine.DOAnchorPos(_shineTo, shineSeconds).SetEase(Ease.InOutSine))
            .SetUpdate(true).SetLink(gameObject)
            .OnComplete(QueueShine);
    }

    void StopIdleVisual()
    {
        _breath?.Kill();
        _shineLoop?.Kill();
        _breath = _shineLoop = null;
        transform.localScale = Vector3.one;
        shine.gameObject.SetActive(false);
    }
}
