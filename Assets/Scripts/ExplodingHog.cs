using DG.Tweening;
using UnityEngine;

//tap anywhere while it flies (or let it hit something) to light the fuse: it puffs up its cheeks for a
//beat, still bouncing about, then goes off
public class ExplodingHog : Hog
{
    [Header("Explosion")]
    [SerializeField] private float explosionRadius = 5f;
    [SerializeField] private float explosionForce = 5f;
    [Tooltip("Hens inside this radius pop outright, no need to knock them over")]
    [SerializeField] private float lethalRadius = 2f;
    public float ExplosionRadius => explosionRadius;
    public float ExplosionForce => explosionForce;
    public float LethalRadius => lethalRadius;
    [Tooltip("Wooden posts and beams inside this radius splinter; crates only get shoved")]
    [SerializeField] private float shatterRadius = 3f;
    [SerializeField] private GameObject explosionVfx;
    [Tooltip("Delay between lighting the fuse (a tap in the air, or the first hit) and going off, gives the impact anim its puff-up beat")]
    [Min(0f)]
    [SerializeField] private float fuseDelay = 0.8f;
    [Tooltip("How much the hog swells while the fuse burns; the tell that it is about to go")]
    [SerializeField] private float puffScale = 1.3f;
    [SerializeField] private Color puffTint = new Color(1f, 0.75f, 0.7f);

    bool _lit = false;

    protected override void Update()
    {
        base.Update();
        if (_lit || !IsFlying) return;

        if (TappedThisFrame())
            LightFuse();
    }

    //no popcorn for this one: it keeps bouncing and rolling while the fuse burns, then goes off
    //wherever it ended up. a hit with no tap before it lights the fuse
    public override void Impact()
    {
        LightFuse();
    }

    void LightFuse()
    {
        if (_lit) return;
        _lit = true;

        anim.SetTrigger("Impact");
        Sfx.Play("fuse");
        //swell and flush over the fuse, with a quickening wobble, then a bright blink right before the bang
        var gfx = anim.transform;
        var sr = gfx.GetComponent<SpriteRenderer>();
        Vector3 baseScale = gfx.localScale;
        DOTween.Sequence().SetLink(gameObject)
            .Append(gfx.DOScale(baseScale * puffScale, fuseDelay * 0.85f).SetEase(Ease.InQuad))
            .Join(gfx.DOPunchScale(baseScale * 0.06f, fuseDelay * 0.85f, 8, 0.5f))
            .Append(gfx.DOScale(baseScale * (puffScale + 0.15f), fuseDelay * 0.15f).SetEase(Ease.OutBack));
        if (sr != null)
            DOTween.Sequence().SetLink(gameObject)
                .Append(sr.DOColor(puffTint, fuseDelay * 0.8f))
                .Append(sr.DOColor(new Color(1.6f, 1.5f, 1.3f, 1f), fuseDelay * 0.2f));
        DOVirtual.DelayedCall(fuseDelay, Explode, false).SetLink(gameObject);
    }

    void Explode()
    {
        //the husk is gone in the flash: nothing may bump into it, and the blast shouldn't find it
        col.enabled = false;
        rb.simulated = false;

        Vector3 at = transform.position;
        Collider2D[] colliders = Physics2D.OverlapCircleAll(at, explosionRadius);
        var planks = new System.Collections.Generic.HashSet<Splinterable>();

        foreach (Collider2D collider in colliders)
        {
            Vector3 away = collider.transform.position - at;

            //force falls off with distance so the blast has a heart to it
            float falloff = 1f - Mathf.Clamp01(away.magnitude / explosionRadius);
            collider.attachedRigidbody?.AddForce(away.normalized * explosionForce * falloff, ForceMode2D.Impulse);

            if (away.magnitude <= lethalRadius && collider.TryGetComponent(out Enemy enemy))
                enemy.TakeHit(1);
            if (away.magnitude <= shatterRadius && collider.TryGetComponent(out Splinterable plank))
                planks.Add(plank);
        }
        //break the planks after the push so whatever stood on them gets its shove first
        foreach (var plank in planks) plank.Shatter(at);

        if (explosionVfx != null)
            Vfx.Spawn(explosionVfx, at);
        Sfx.Play("explosion");

        //the explosion VFX is the cloud now, so the hog itself vanishes in the flash
        var sr = anim.GetComponent<SpriteRenderer>();
        if (sr != null) sr.enabled = false;
        Destroy(gameObject, 0.1f);
    }
}
