using TMPro;
using UnityEngine;

//shows how many hogs are still to be thrown: the ones waiting in the stock plus the one on the thrower. the tag it
//sits on carries a hog icon, so the label is just the number
public class HogCounterHUD : MonoBehaviour
{
    [SerializeField] private Thrower thrower;
    [SerializeField] private TMP_Text label;
    [SerializeField] private string format = "{0}";

    private int _shown = -1;

    private void Awake()
    {
        if (thrower == null || label == null)
            throw new MissingReferenceException($"HogCounterHUD on {name} needs its thrower and label assigned");
    }

    private void Update()
    {
        var remaining = thrower.HogsLeft;
        if (remaining == _shown) return;

        _shown = remaining;
        label.text = string.Format(format, remaining);
    }
}
