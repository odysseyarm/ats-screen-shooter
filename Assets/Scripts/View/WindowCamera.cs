using UnityEngine;
using ohc = OdysseyArm.HubClient;

/// <summary>
/// The range camera. Normally it stays where the scene put it. With <see cref="TrueSize"/> on, it
/// moves to the player's eye behind the sights and draws the scene as seen through the real screen,
/// so everything has its real size and shifts as the player leans.
/// </summary>
[RequireComponent(typeof(Camera))]
public class WindowCamera : MonoBehaviour
{
    private const float MinDistance = 0.1f;
    // Lowest eye, in meters from the center of the screen. The floor of a range is below it.
    private const float LowestEye = -1f;

    // Static so that the choice survives switching ranges.
    private static bool trueSize;

    [SerializeField] private Shooters shooters;
    [SerializeField, Tooltip("Hide what is between the shooter and the screen, such as a wall behind them")]
    private bool clipAtWindow = true;

    private Vector3 homePosition;
    private Quaternion homeRotation;
    private float homeNear;
    private Eye eye = new(Eye.Default);
    private ohc.uniffi.ScreenInfo screen;

    [field: SerializeField] public ScreenWindow Window { get; private set; }
    public Camera Camera { get; private set; }

    public bool TrueSize
    {
        get => trueSize;
        set
        {
            trueSize = value;
            SnapEye();
        }
    }

    /// <summary>
    /// How far the real screen is in front of the camera. Without <see cref="TrueSize"/>, that is
    /// where the picture is as wide as the real screen.
    /// </summary>
    public float ScreenDepth => TrueSize
        ? -eye.Position.z
        : Window.Size.x / 2f / (Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad / 2f) * Camera.aspect);

    private void Awake()
    {
        Camera = GetComponent<Camera>();
        transform.GetPositionAndRotation(out homePosition, out homeRotation);
        homeNear = Camera.nearClipPlane;
    }

    private void LateUpdate()
    {
        // The eye is measured from the screen, so a glide from the old one would mean nothing.
        if (!Equals(screen, shooters.Screen))
        {
            screen = shooters.Screen;
            SnapEye();
        }
        if (!TrueSize)
        {
            transform.SetPositionAndRotation(homePosition, homeRotation);
            Camera.nearClipPlane = homeNear;
            Camera.ResetProjectionMatrix();
            return;
        }

        var (goal, slack) = Eye.Goal(shooters.All);
        if (goal is { } wanted) eye.Follow(Within(wanted), slack, Time.deltaTime);
        var viewer = eye.Position;
        transform.SetPositionAndRotation(Window.ToWorld(viewer), Window.transform.rotation);
        Camera.nearClipPlane = clipAtWindow ? -viewer.z : MinDistance;
        Camera.projectionMatrix = Projection(viewer, Window.Size, Camera.nearClipPlane, Camera.farClipPlane);
    }

    private void SnapEye() => eye = new Eye(Within(Eye.Goal(shooters.All).goal ?? Eye.Default));

    private static Vector3 Within(Vector3 point) =>
        new(point.x, Mathf.Max(point.y, LowestEye), Mathf.Min(point.z, -MinDistance));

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
