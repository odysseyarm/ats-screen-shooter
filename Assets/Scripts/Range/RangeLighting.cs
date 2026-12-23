using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Switches the range between day, as the scene was lit, and night.</summary>
public class RangeLighting : MonoBehaviour
{
    private static readonly int Exposure = Shader.PropertyToID("_Exposure");

    [SerializeField, Tooltip("How bright the lights, sky and fog are at night, compared to day")]
    private float nightBrightness = 0.025f;
    [SerializeField] private Color nightAmbient = new Color(0.012f, 0.012f, 0.018f);

    private Dictionary<Light, float> dayLights;
    private (Color sky, Color equator, Color ground) dayAmbient;
    private Color dayFog;
    private float dayExposure;
    private Material skybox;

    public event Action Changed;

    public bool IsNight { get; private set; }

    private void Awake()
    {
        dayLights = FindObjectsByType<Light>().ToDictionary(l => l, l => l.intensity);
        dayAmbient = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
        dayFog = RenderSettings.fogColor;
        // A copy, so that night never writes to the shared skybox asset.
        skybox = new Material(RenderSettings.skybox);
        dayExposure = skybox.GetFloat(Exposure);
        RenderSettings.skybox = skybox;
    }

    private void OnDestroy() => Destroy(skybox);

    public void SetNight(bool night)
    {
        IsNight = night;
        float brightness = night ? nightBrightness : 1f;
        foreach (var (light, intensity) in dayLights) light.intensity = intensity * brightness;
        RenderSettings.fogColor = dayFog * brightness;
        skybox.SetFloat(Exposure, dayExposure * brightness);
        (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) =
            night ? (nightAmbient, nightAmbient, nightAmbient * 0.1f) : dayAmbient;
        Changed?.Invoke();
    }
}
