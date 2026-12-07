using UnityEngine;

//an invisible wall a fixed distance right of the level's structure, so nothing tumbles away for good. it stands
//off the structure, not the screen, so the physics is the same on every device; the CameraFitter keeps it in view.
//runs after the GameManager has spawned the structure and before the CameraFitter frames it
[DefaultExecutionOrder(-60)]
[RequireComponent(typeof(BoxCollider2D))]
public class LevelWall : MonoBehaviour
{
    [Tooltip("Gap between the right edge of the structure and the wall's inner face, in world units")]
    [SerializeField] private float gap = 2f;
    [SerializeField] private float thickness = 2f;
    [Tooltip("Tall enough to catch anything lobbed high")]
    [SerializeField] private float height = 60f;

    //world x of the face things bump into
    public float InnerFace { get; private set; }

    void Awake()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Level == null)
            throw new MissingReferenceException("LevelWall: needs a GameManager with a level to stand off");
        if (gap < 0f || thickness <= 0f || height <= 0f)
            throw new System.ArgumentException($"LevelWall: gap ({gap}) must be >= 0, thickness ({thickness}) and height ({height}) > 0");

        Bounds structure = gm.BlockSetBounds;
        InnerFace = structure.max.x + gap;
        var box = GetComponent<BoxCollider2D>();
        box.size = new Vector2(thickness, height);
        box.offset = Vector2.zero;
        transform.position = new Vector3(InnerFace + thickness * 0.5f, structure.min.y, 0f);
    }
}
