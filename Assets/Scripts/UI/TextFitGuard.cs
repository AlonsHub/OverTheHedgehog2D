using TMPro;
using UnityEngine;

//every label sits inside its background: if its text (even at auto-fit's smallest size) runs past its box, that
//is a layout bug to fix by giving the label more room, so it is reported, never left to spill
[RequireComponent(typeof(TMP_Text))]
public class TextFitGuard : MonoBehaviour
{
    const float Tolerance = 1f;

    TMP_Text _text;

    void Awake() => _text = GetComponent<TMP_Text>();

    void OnEnable() => TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);

    void OnDisable() => TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);

    void OnTextChanged(Object changed)
    {
        if (changed != _text) return;
        var problem = Problem(_text);
        if (problem != null) Debug.LogError($"TextFitGuard: {problem}", this);
    }

    //null when the text fits its box; the builder runs the same check on every label it makes. width is the widest
    //laid-out line (how TextMeshPro wraps: by advance, so a glyph's ink may overhang its line by a pixel or two, as in
    //any typesetting); height is the rendered text
    public static string Problem(TMP_Text text)
    {
        if (string.IsNullOrEmpty(text.text)) return null;
        var box = text.rectTransform.rect.size - new Vector2(text.margin.x + text.margin.z, text.margin.y + text.margin.w);
        var info = text.textInfo;
        float widest = 0f;
        for (int i = 0; i < info.lineCount; i++) widest = Mathf.Max(widest, info.lineInfo[i].length);
        var used = new Vector2(widest, text.GetRenderedValues(false).y);
        if (used.x <= box.x + Tolerance && used.y <= box.y + Tolerance) return null;
        return $"\"{text.text}\" on {text.name} needs {used.x:F0}x{used.y:F0} but its box is {box.x:F0}x{box.y:F0} (font size {text.fontSize:F0})";
    }
}
