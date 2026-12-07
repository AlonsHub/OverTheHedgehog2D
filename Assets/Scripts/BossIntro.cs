using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;

//boss levels open on the boss: the camera starts tight on it, holds a beat while it struts, then eases
//back out and over to the level's framing. the slingshot is locked until the camera is home
public class BossIntro : MonoBehaviour
{
    [SerializeField] private Grabber grabber;
    [SerializeField] private CameraFitter fitter;
    [Tooltip("Half the view height around the boss during the close-up, in world units")]
    [SerializeField] private float closeHalfHeight = 2.6f;
    [SerializeField] private float holdSeconds = 1.4f;
    [SerializeField] private float pullBackSeconds = 1.6f;
    [SerializeField] private string stingSound = "boss_hit";

    //raised once the camera is home and the slingshot is free: the level card waits for it
    public event Action Finished;

    void Awake()
    {
        if (grabber == null || fitter == null)
            throw new MissingReferenceException($"BossIntro on {name} needs the grabber and the camera fitter");
    }

    IEnumerator Start()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Level == null)
            throw new MissingReferenceException("BossIntro: needs a GameManager with a level");
        if (!gm.Level.isBoss) yield break;

        //the boss is the toughest hen on the field
        Enemy boss = null;
        foreach (var e in Enemy.enemies) if (boss == null || e.HitPoints > boss.HitPoints) boss = e;
        if (boss == null)
            throw new MissingReferenceException($"BossIntro: boss level {gm.Level.name} has no hens");

        var cam = fitter.GetComponent<Camera>();
        fitter.Hold = true;
        grabber.locked = true;

        cam.fieldOfView = fitter.FieldOfViewFor(closeHalfHeight);
        cam.transform.position = new Vector3(boss.transform.position.x, boss.transform.position.y + 0.4f, fitter.HomePosition.z);
        yield return null;
        Sfx.Play(stingSound);
        yield return new WaitForSeconds(holdSeconds);

        var seq = DOTween.Sequence().SetLink(gameObject);
        seq.Join(cam.transform.DOMove(fitter.HomePosition, pullBackSeconds).SetEase(Ease.InOutCubic));
        seq.Join(cam.DOFieldOfView(fitter.HomeFieldOfView, pullBackSeconds).SetEase(Ease.InOutCubic));
        yield return seq.WaitForCompletion();

        fitter.ApplyHome();
        fitter.Hold = false;
        grabber.locked = false;
        Finished?.Invoke();
    }
}
