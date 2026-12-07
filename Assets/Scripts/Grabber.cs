using DG.Tweening;
using UnityEngine;

public class Grabber : MonoBehaviour
{
    [SerializeField] private Camera m_Camera;
    [SerializeField] private Thrower thrower;
    [SerializeField] private Trajectory trajectory;

    public bool isGrabbing;
    //true while a cutscene (boss intro) owns the camera: the pouch ignores the mouse
    public bool locked;

    //the band creaks as it's pulled further, one creak per this much extra stretch
    [SerializeField] private float creakEvery = 0.6f;
    [Tooltip("How long a too-short pull takes to spring back to the anchor")]
    [SerializeField] private float springBackSeconds = 0.12f;
    float _creakedAt;

    //the play plane: the pouch follows the pointer where its ray crosses z = 0
    static readonly Plane PlayPlane = new Plane(Vector3.forward, Vector3.zero);

    private void Awake()
    {
        if(m_Camera == null)
        {
            m_Camera = Camera.main;
        }
        if (m_Camera == null || thrower == null || trajectory == null)
            throw new MissingReferenceException($"Grabber on {name} needs a camera, a thrower and a trajectory");
        if (GameManager.Instance == null)
            throw new MissingReferenceException($"Grabber on {name} needs a GameManager in the scene: it decides when throws are allowed");
    }

    private void OnMouseDown()
    {
        if (thrower.IsLoaded && !locked && GameManager.Instance.AcceptsThrows)
        {
            transform.DOKill();
            isGrabbing = true;
            trajectory.gameObject.SetActive(true);
            Sfx.Play("grab");
            _creakedAt = 0f;
        }
    }
    private void OnMouseDrag()
    {
        if (!isGrabbing) return;

        Ray ray = m_Camera.ScreenPointToRay(Input.mousePosition);
        if (!PlayPlane.Raycast(ray, out float enter)) return;

        //the pouch stays under the pointer, but never further from the anchor than the thrower allows
        Vector3 anchor = thrower.anchor.position;
        Vector3 pull = Vector3.ClampMagnitude(ray.GetPoint(enter) - anchor, thrower.MaxPull);
        pull.z = 0f;
        transform.position = anchor + pull;

        trajectory.DrawTrajectory(anchor, thrower.LaunchVelocity(-pull), thrower.LoadedGravityScale);

        float stretch = pull.magnitude;
        if (stretch > _creakedAt + creakEvery)
        {
            _creakedAt = stretch;
            //higher and tighter the further it's pulled
            Sfx.Play("stretch", 0.8f, 0.9f + 0.08f * stretch);
        }
    }

    private void OnMouseUp()
    {
        if (!isGrabbing) return;
        isGrabbing = false;
        trajectory.Hide();

        //a tap or a tiny tug is not a throw, and once the level is won nothing more is thrown: the pouch springs
        //back with the hog still in it
        if (!GameManager.Instance.AcceptsThrows || Vector3.Distance(thrower.anchor.position, transform.position) < thrower.MinPull)
        {
            transform.DOMove(thrower.anchor.position, springBackSeconds).SetEase(Ease.OutBack).SetLink(gameObject);
            return;
        }

        //Throw!
        thrower.Throw();
    }
}
