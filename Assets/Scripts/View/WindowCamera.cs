using UnityEngine;

/// <summary>
/// The range camera. Normally it stays where the scene put it. With <see cref="TrueSize"/> on, it
/// moves to where the shooter is in front of the real screen and draws the scene as seen through
/// that screen, so everything has its real size and shifts as the shooter moves.
/// </summary>
[RequireComponent(typeof(Camera))]
public class WindowCamera : MonoBehaviour
{
    private const float MinDistance = 0.1f;
    private const float SmoothTime = 0.08f;

    // Used until a tracker sees the screen.
    private static readonly Vector3 DefaultViewer = new Vector3(0f, 0f, -2f);

    // Static so that the choice survives switching ranges.
    private static bool trueSize;

    [SerializeField] private Shooters shooters;
    [SerializeField, Tooltip("Hide what is between the shooter and the screen, such as a wall behind them")]
    private bool clipAtWindow = true;

    private Vector3 homePosition;
    private Quaternion homeRotation;
    private float homeNear;
    private Vector3 viewer = DefaultViewer;
    private Vector3 velocity;

    [field: SerializeField] public ScreenWindow Window { get; private set; }
    public Camera Camera { get; private set; }

    public bool TrueSize
    {
        get => trueSize;
        set
        {
            trueSize = value;
            viewer = shooters.Viewer ?? DefaultViewer;
            velocity = Vector3.zero;
        }
    }

    /// <summary>
    /// How far the real screen is in front of the camera. Without <see cref="TrueSize"/>, that is
    /// where the picture is as wide as the real screen.
    /// </summary>
    public float ScreenDepth => TrueSize
        ? -viewer.z
        : Window.Size.x / 2f / (Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad / 2f) * Camera.aspect);

    private void Awake()
    {
        Camera = GetComponent<Camera>();
        transform.GetPositionAndRotation(out homePosition, out homeRotation);
        homeNear = Camera.nearClipPlane;
    }

    private void LateUpdate()
    {
        if (!TrueSize)
        {
            transform.SetPositionAndRotation(homePosition, homeRotation);
            Camera.nearClipPlane = homeNear;
            Camera.ResetProjectionMatrix();
            return;
        }

        viewer = Vector3.SmoothDamp(viewer, shooters.Viewer ?? viewer, ref velocity, SmoothTime);
        viewer.z = Mathf.Min(viewer.z, -MinDistance);
        transform.SetPositionAndRotation(Window.ToWorld(viewer), Window.transform.rotation);
        Camera.nearClipPlane = clipAtWindow ? -viewer.z : MinDistance;
        Camera.projectionMatrix = Projection(viewer, Window.Size, Camera.nearClipPlane, Camera.farClipPlane);
    }

    /// <summary>
    /// Off-axis projection of an eye looking through a window, after Kooima, "Generalized
    /// Perspective Projection". <paramref name="eye"/> is relative to the center of the window.
    /// </summary>
    public static Matrix4x4 Projection(Vector3 eye, Vector2 window, float near, float far)
    {
        float toNear = near / -eye.z;
        return Matrix4x4.Frustum(
            (-window.x / 2f - eye.x) * toNear,
            (window.x / 2f - eye.x) * toNear,
            (-window.y / 2f - eye.y) * toNear,
            (window.y / 2f - eye.y) * toNear,
            near,
            far);
    }
}
