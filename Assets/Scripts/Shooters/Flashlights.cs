using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>At night, every tracker is a flashlight that lights what it is aimed at.</summary>
[DefaultExecutionOrder(100)] // After WindowCamera, so the beams use this frame's view.
public class Flashlights : MonoBehaviour
{
    [SerializeField] private Shooters shooters;
    [SerializeField] private RangeLighting lighting;
    [SerializeField] private WindowCamera view;
    [SerializeField, Tooltip("Meters up to which the light has its normal intensity")]
    private float fullBrightnessDistance = 3f;
    [SerializeField] private float intensity = 60f;
    [SerializeField] private float range = 100f;
    [SerializeField] private float spotAngle = 25f;
    [SerializeField] private float innerSpotAngle = 10f;
    [SerializeField] private Color color = new Color(0.95f, 0.95f, 1f);
    [SerializeField, Tooltip("Where the light sits relative to the camera, when the view does not follow the tracker")]
    private Vector3 mountOffset = new Vector3(0.1f, -0.15f, 0.3f);

    private readonly Dictionary<Shooter, Light> lights = new();

    private void LateUpdate()
    {
        foreach (var gone in lights.Keys.Except(shooters.All).ToList())
        {
            Destroy(lights[gone].gameObject);
            lights.Remove(gone);
        }
        foreach (var shooter in shooters.All)
        {
            if (!lights.TryGetValue(shooter, out var beam)) lights[shooter] = beam = NewLight(shooter);
            beam.enabled = lighting.IsNight && shooter.IsTracked;
            if (beam.enabled) Point(beam, shooter);
        }
    }

    private void Point(Light beam, Shooter shooter)
    {
        var ray = view.Camera.ScreenPointToRay(OdysseySpace.ToPixels(shooter.Aim));
        var target = Physics.Raycast(ray, out var hit, range) ? hit.point : ray.GetPoint(range);
        var from = view.TrueSize
            ? view.Window.ToWorld(shooter.Position)
            : view.transform.TransformPoint(mountOffset);
        beam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
        // Light falls with the square of the distance. This makes it linear, so the backstop stays visible.
        beam.intensity = intensity * Mathf.Max(1f, Vector3.Distance(from, target) / fullBrightnessDistance);
    }

    private Light NewLight(Shooter shooter)
    {
        var beam = new GameObject($"Flashlight {shooter.Slot + 1}").AddComponent<Light>();
        beam.transform.SetParent(transform);
        beam.type = LightType.Spot;
        beam.range = range;
        beam.spotAngle = spotAngle;
        beam.innerSpotAngle = innerSpotAngle;
        beam.color = color;
        beam.shadows = LightShadows.Soft;
        return beam;
    }
}
