using UnityEngine;

/// <summary>The B27 paper target, held at the chosen distance straight ahead of the shooter.</summary>
[DefaultExecutionOrder(50)] // After WindowCamera, so the distance is from this frame's view.
public class QualificationTarget : MonoBehaviour
{
    private const float MetersPerYard = 0.9144f;
    private const float MinDistance = 1f;
    private const float SmoothTime = 0.2f;

    [SerializeField] private Shooters shooters;
    [SerializeField] private WindowCamera view;
    [SerializeField] private RangeLighting lighting;
    [SerializeField] private Renderer paper;
    [SerializeField] private Material dayPaper;
    [SerializeField] private Material nightPaper;

    private float? matchedFrom;
    private float distance;
    private float velocity;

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
        distance = Distance();
    }

    private void OnDisable() => lighting.Changed -= SetPaper;

    private void LateUpdate()
    {
        distance = Mathf.SmoothDamp(distance, Distance(), ref velocity, SmoothTime);
        var face = paper.bounds.center;
        transform.position += new Vector3(
            view.Window.transform.position.x - face.x,
            0f,
            view.transform.position.z + distance - face.z);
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

    private void SetPaper() => paper.sharedMaterial = lighting.IsNight ? nightPaper : dayPaper;
}
