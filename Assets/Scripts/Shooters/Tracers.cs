using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Draws a tracer for each shot. It flies in from the shooter's side of the screen, bends onto the
/// line that scored, passes the screen at the aimpoint and follows that line exactly beyond it.
/// </summary>
[DefaultExecutionOrder(100)] // After WindowCamera, so the tracers use this frame's view.
public class Tracers : MonoBehaviour
{
    // In widths of the screen, so that a monitor and a projected wall look the same.
    private const float Speed = 28f;
    private const float Radius = 0.00375f;

    private const float TailSeconds = 0.03f;
    // The bullet hole appears at once, so a tracer to a far target has to hurry.
    private const float MaxSecondsBeyondScreen = 0.12f;
    // A far tracer would be thinner than a pixel. This is its smallest apparent size, next to its size at the screen.
    private const float MinApparentSize = 0.25f;
    private const float MinDepth = 0.05f;
    private const int BendSteps = 12;
    private const int DrawnPoints = 12;

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    [SerializeField] private WindowCamera view;
    [SerializeField, Tooltip("The streak in the shooter's color")]
    private Material shellMaterial;
    [SerializeField, Tooltip("The white-hot line inside it")]
    private Material coreMaterial;
    [SerializeField, Tooltip("Dim enough to keep the shooter's color")]
    private float shellGlow = 1.5f;
    [SerializeField, Tooltip("Bright enough to turn white")]
    private float coreGlow = 30f;

    private readonly List<Flight> flights = new();

    private class Flight
    {
        public Vector3[] Path;
        public float ToScreen;
        // Added up once: rounded differently elsewhere, a flight might never reach it.
        public float Length;
        public float ScreenWidth;
        public float Age;
        public LineRenderer Shell;
        public LineRenderer Core;

        /// <summary>How far along the path something is that left <paramref name="seconds"/> ago.</summary>
        public float Travelled(float seconds)
        {
            float speed = Speed * ScreenWidth;
            float fast = Mathf.Max(speed, (Length - ToScreen) / MaxSecondsBeyondScreen);
            float beyond = (seconds - ToScreen / speed) * fast;
            return Mathf.Clamp(beyond > 0f ? ToScreen + beyond : seconds * speed, 0f, Length);
        }
    }

    /// <summary>Starts a tracer that ends at <paramref name="end"/>, which is what the shot hit.</summary>
    public void Fly(Shot shot, Vector3 end)
    {
        var eye = view.transform.position;
        float depth = view.ScreenDepth;
        var atScreen = Vector3.Lerp(eye, end, depth / Mathf.Max(DepthOf(end), MinDepth));
        // Without True size the camera is not the shooter's eye, and the path from the real gun could
        // cross the lens. So only the side it comes from is real, and it starts below the view.
        float side = shot.TracerStart?.x ?? view.transform.InverseTransformPoint(atScreen).x * 0.4f;
        var start = view.TrueSize && shot.TracerStart is { } known
            ? view.Window.ToWorld(known)
            : view.transform.TransformPoint(side, -0.45f * depth, 0.65f * depth);

        var bend = Bend(start, atScreen, (end - eye).normalized);
        float toScreen = bend.Zip(bend.Skip(1), Vector3.Distance).Sum();
        flights.Add(new Flight
        {
            Path = bend.Append(end).ToArray(),
            ToScreen = toScreen,
            Length = toScreen + Vector3.Distance(atScreen, end),
            ScreenWidth = view.Window.Size.x,
            Shell = NewLine(shellMaterial, shot.Color, shellGlow),
            Core = NewLine(coreMaterial, shot.Color, coreGlow),
        });
    }

    /// <summary>A curve from the gun to the screen that arrives in the direction of the scored line.</summary>
    public static Vector3[] Bend(Vector3 start, Vector3 atScreen, Vector3 direction)
    {
        var middle = atScreen - direction * (Vector3.Distance(start, atScreen) * 0.4f);
        return Enumerable.Range(0, BendSteps + 1)
            .Select(step => (float)step / BendSteps)
            .Select(t => Vector3.Lerp(Vector3.Lerp(start, middle, t), Vector3.Lerp(middle, atScreen, t), t))
            .ToArray();
    }

    private void LateUpdate()
    {
        foreach (var flight in flights)
        {
            flight.Age += Time.deltaTime;
            Draw(flight);
        }
        flights.RemoveAll(flight =>
        {
            if (flight.Travelled(flight.Age - TailSeconds) < flight.Length) return false;
            Destroy(flight.Shell.gameObject);
            Destroy(flight.Core.gameObject);
            return true;
        });
    }

    private void Draw(Flight flight)
    {
        float tail = flight.Travelled(flight.Age - TailSeconds);
        float head = flight.Travelled(flight.Age);
        var points = new List<Vector3>();
        var widths = new List<float>();
        for (int i = 0; i < DrawnPoints; i++)
        {
            var point = PointAt(flight.Path, Mathf.Lerp(tail, head, i / (DrawnPoints - 1f)));
            float depth = DepthOf(point);
            if (depth < MinDepth) continue;
            float width = 2f * Radius * flight.ScreenWidth
                * Mathf.Max(1f, MinApparentSize * depth / view.ScreenDepth);
            // The camera draws nothing nearer than its near plane. Moved there along the line of
            // sight and enlarged as much, a point looks the same.
            float pushed = Mathf.Max(1f, view.Camera.nearClipPlane * 1.01f / depth);
            points.Add(Vector3.LerpUnclamped(view.transform.position, point, pushed));
            widths.Add(width * pushed);
        }
        SetLine(flight.Shell, points, widths, 1f);
        SetLine(flight.Core, points, widths, 0.35f);
    }

    private static void SetLine(LineRenderer line, List<Vector3> points, List<float> widths, float thickness)
    {
        line.enabled = points.Count > 1;
        if (!line.enabled) return;
        line.positionCount = points.Count;
        line.SetPositions(points.ToArray());
        var curve = new AnimationCurve(
            widths.Select((width, i) => new Keyframe(i / (widths.Count - 1f), width)).ToArray());
        for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
        line.widthCurve = curve;
        line.widthMultiplier = thickness;
    }

    private static Vector3 PointAt(Vector3[] path, float distance)
    {
        for (int i = 1; i < path.Length; i++)
        {
            float length = Vector3.Distance(path[i - 1], path[i]);
            if (distance <= length) return Vector3.Lerp(path[i - 1], path[i], distance / Mathf.Max(length, 1e-6f));
            distance -= length;
        }
        return path[^1];
    }

    private float DepthOf(Vector3 point) => view.transform.InverseTransformPoint(point).z;

    private LineRenderer NewLine(Material material, Color color, float glow)
    {
        var line = new GameObject("Tracer").AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.sharedMaterial = material;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        var tint = new MaterialPropertyBlock();
        var bright = color.linear * glow;
        // SetColor would convert the color, which must stay brighter than 1.
        tint.SetVector(BaseColor, new Vector4(bright.r, bright.g, bright.b, 1f));
        line.SetPropertyBlock(tint);
        return line;
    }
}
