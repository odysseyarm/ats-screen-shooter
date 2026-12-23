using UnityEngine;

/// <summary>
/// Where the real screen is in the scene. The scene is seen through it as through a window:
/// its forward axis points into the scene, away from the shooter.
/// </summary>
public class ScreenWindow : MonoBehaviour
{
    /// <summary>Width and height of the real screen in meters.</summary>
    [field: SerializeField] public Vector2 Size { get; set; } = new Vector2(1.756f, 0.988f);

    /// <summary>Converts a position relative to the center of the real screen.</summary>
    public Vector3 ToWorld(Vector3 fromCenter) =>
        transform.position + transform.rotation * fromCenter;

    private void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(Vector3.zero, Size);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(Vector3.zero, Vector3.back);
    }
}
