using UnityEngine;

//frames the level on any screen shape: the slingshot with its full pull, the front of the hog line, the structure
//and the wall to its right always fit. the ground line stays put at the bottom, extra height goes to sky, and
//the right edge of the view is the wall: on wide screens the extra width goes to the left (more garden behind
//the slingshot), so nothing ever stops against thin air mid-screen. the camera is perspective, so it fits by field of view
//from where it stands (the depth layers keep their look). re-fits when the window is resized or the phone turns.
//runs after the GameManager spawned the structure and the LevelWall placed itself
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Camera))]
public class CameraFitter : MonoBehaviour
{
    [SerializeField] private Thrower thrower;
    [SerializeField] private SpriteRenderer slingshot;
    [SerializeField] private HogStock stock;
    [SerializeField] private LevelWall wall;
    [Tooltip("The floor collider whose top is the ground line")]
    [SerializeField] private Collider2D ground;

    //never shows less than the camera's authored view (its field of view as set in the scene): the look the
    //levels were laid out for. everything below is in world units at the play plane (z = 0)
    [Header("Framing")]
    [Tooltip("How much dirt shows under the ground line")]
    [SerializeField] private float groundDepth = 2.12f;
    [SerializeField] private float sideMargin = 0.5f;
    [SerializeField] private float topMargin = 0.3f;
    [Tooltip("Share of the screen height at the top kept for the HUD row, clear of the structure")]
    [Range(0f, 0.5f)]
    [SerializeField] private float topHudFraction = 0.1f;

    //the framing the level plays at, for cutscenes (boss intro) to return to
    public Vector3 HomePosition { get; private set; }
    public float HomeFieldOfView { get; private set; }
    //a cutscene owns the camera: resizes wait until it lets go
    public bool Hold { get; set; }

    Camera _cam;
    float _minHalfHeight;
    int _fittedWidth, _fittedHeight;

    void Awake()
    {
        _cam = GetComponent<Camera>();
        if (thrower == null || slingshot == null || stock == null || wall == null || ground == null)
            throw new MissingReferenceException($"CameraFitter on {name} needs the thrower, slingshot, stock, wall and ground assigned");
        if (_cam.orthographic || _cam.usePhysicalProperties)
            throw new System.InvalidOperationException("CameraFitter fits a plain perspective camera (vertical field of view)");
        if (transform.position.z >= 0f)
            throw new System.InvalidOperationException("CameraFitter: the camera must stand in front of the play plane (z < 0)");
        if (GameManager.Instance == null || GameManager.Instance.Level == null)
            throw new MissingReferenceException("CameraFitter: needs a GameManager with a level to frame");
        _minHalfHeight = HalfHeightFor(_cam.fieldOfView);
        Fit();
    }

    void Update()
    {
        if (Hold) return;
        if (Screen.width != _fittedWidth || Screen.height != _fittedHeight) Fit();
    }

    void Fit()
    {
        _fittedWidth = Screen.width;
        _fittedHeight = Screen.height;

        Vector3 anchor = thrower.anchor.position;
        Bounds structure = GameManager.Instance.BlockSetBounds;

        float left = Mathf.Min(slingshot.bounds.min.x, stock.FrontSlot.x - stock.HogWidth * 0.5f, anchor.x - thrower.MaxPull) - sideMargin;
        float right = Mathf.Max(wall.InnerFace, structure.max.x + sideMargin);
        //a full pull straight down keeps the pouch and its hog on screen
        float bottom = Mathf.Min(ground.bounds.max.y - groundDepth, anchor.y - thrower.MaxPull - sideMargin);
        float top = Mathf.Max(structure.max.y, slingshot.bounds.max.y) + topMargin;

        float halfHeight = Mathf.Max(
            _minHalfHeight,
            (top - bottom) / (2f * (1f - topHudFraction)),
            (right - left) / (2f * _cam.aspect));

        //right edge on the wall; halfWidth covers right - left, so the left side is always in view too
        float halfWidth = halfHeight * _cam.aspect;
        HomePosition = new Vector3(right - halfWidth, bottom + halfHeight, transform.position.z);
        HomeFieldOfView = FieldOfViewFor(halfHeight);
        if (!Hold) ApplyHome();
    }

    public void ApplyHome()
    {
        transform.position = HomePosition;
        _cam.fieldOfView = HomeFieldOfView;
    }

    //field of view <-> half the view height at the play plane, from the camera's distance to it
    public float FieldOfViewFor(float halfHeight) => 2f * Mathf.Atan(halfHeight / -transform.position.z) * Mathf.Rad2Deg;
    float HalfHeightFor(float fieldOfView) => -transform.position.z * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad);
}
