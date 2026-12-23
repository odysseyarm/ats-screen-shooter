using System.Linq;
using UnityEngine;

/// <summary>The B27 paper target, held at the chosen distance straight ahead of the shooter.</summary>
[DefaultExecutionOrder(50)] // After WindowCamera, so the distance is from this frame's view.
public class QualificationTarget : MonoBehaviour
{
    private const float MetersPerYard = 0.9144f;
    private const float MinDistance = 1f;
    private const float SmoothTime = 0.2f;
    // Bullet holes stand off the surface they hit, so this much room keeps them behind the screen too.
    private const float HoleClearance = 0.02f;

    [SerializeField] private Shooters shooters;
    [SerializeField] private WindowCamera view;
    [SerializeField] private RangeLighting lighting;
    [SerializeField] private Renderer paper;
    [SerializeField] private Material dayPaper;
    [SerializeField] private Material nightPaper;

    private float? matchedFrom;
    private float distance;
    private float velocity;
    // How far the stand and frame reach from the paper toward the shooter.
    private float front;

    [field: SerializeField] public float Yards { get; set; } = 3f;

    /// <summary>
    /// Keeps the target the same apparent size as the shooter moves toward or away from the
    /// screen. True size does this by itself, so it has no effect there.
    /// </summary>
    public bool MatchesShooterDistance
    {
        get => matchedFrom.HasValue;
        set => matchedFrom = value && shooters.Viewer is { } viewer ? -viewer.z : null;
    }

    private void OnEnable()
    {
        lighting.Changed += SetPaper;
        SetPaper();
        front = paper.bounds.center.z - GetComponentsInChildren<Renderer>().Min(part => part.bounds.min.z);
        distance = Distance();
    }

    private void OnDisable() => lighting.Changed -= SetPaper;

    private void LateUpdate()
    {
        distance = Mathf.SmoothDamp(distance, Distance(), ref velocity, SmoothTime);
        // Applied after the smoothing, so that switching True size never slides the target through the screen.
        float fromCamera = view.TrueSize
            ? TrueSizeDistance(distance, view.ScreenDepth, front + HoleClearance)
            : distance;
        var face = paper.bounds.center;
        transform.position += new Vector3(
            view.Window.transform.position.x - face.x,
            0f,
            view.transform.position.z + fromCamera - face.z);
    }

    private float Distance()
    {
        float meters = Yards * MetersPerYard;
        return !view.TrueSize && matchedFrom is { } then && shooters.Viewer is { } now
            ? Matched(meters, then, -now.z)
            : meters;
    }

    /// <summary>
    /// The size of the picture of a target falls with its distance, and the size the shooter sees
    /// falls again with their distance to the screen. This keeps the product of the two constant.
    /// </summary>
    public static float Matched(float meters, float shooterThen, float shooterNow) =>
        Mathf.Max(MinDistance, meters * shooterThen / shooterNow);

    /// <summary>
    /// Meters from the camera to the paper in True size. The camera is at the eye, which is behind
    /// the sights that <paramref name="meters"/> is measured from. The screen clips what is nearer
    /// than itself, so the paper stays <paramref name="margin"/> behind it.
    /// </summary>
    public static float TrueSizeDistance(float meters, float screenDepth, float margin) =>
        Mathf.Max(meters + OdysseySpace.EyeBehindSights, screenDepth + margin);

    private void SetPaper() => paper.sharedMaterial = lighting.IsNight ? nightPaper : dayPaper;
}
