using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ohc = OdysseyArm.HubClient;

/// <summary>Everyone with a connected tracker, and their crosshairs.</summary>
public class Shooters : MonoBehaviour
{
    [SerializeField] private HubConnection hub;
    [SerializeField] private ScreenWindow window;
    [SerializeField] private Canvas crosshairCanvas;
    [SerializeField] private Canvas zeroTargetCanvas;
    [SerializeField] private Sprite crosshairSprite;
    [SerializeField, Tooltip("Shooters beyond the last color share it")]
    private Color[] colors;

    private readonly List<Shooter> all = new();
    private ohc.uniffi.ScreenInfo screen;

    public event Action Changed;

    public event Action<Shot> Fired;

    public IReadOnlyList<Shooter> All => all;

    /// <summary>The screen these shooters play on, or null while there is none.</summary>
    public ohc.uniffi.ScreenInfo Screen => screen;

    /// <summary>The sights of the first tracker that sees the screen. Match my distance follows them.</summary>
    public Vector3? Viewer => all.FirstOrDefault(s => s.IsTracked)?.Position;

    public bool ShowCrosshairs { get; set; } = true;
    public bool ShowZeroTarget { get => zeroTargetCanvas.enabled; set => zeroTargetCanvas.enabled = value; }
    public bool AcceptsShots { get; set; } = true;

    private void OnEnable()
    {
        ShowZeroTarget = false;
        hub.StatusChanged += SetScreen;
        hub.DevicesChanged += SetDevices;
        hub.Tracked += Track;
        hub.Fired += Fire;
        hub.ShotDelayChanged += SetShotDelay;
    }

    private void OnDisable()
    {
        hub.StatusChanged -= SetScreen;
        hub.DevicesChanged -= SetDevices;
        hub.Tracked -= Track;
        hub.Fired -= Fire;
        hub.ShotDelayChanged -= SetShotDelay;
    }

    private void Update()
    {
        foreach (var shooter in all)
        {
            shooter.Crosshair.enabled = ShowCrosshairs && shooter.IsTracked;
            shooter.Crosshair.rectTransform.position = OdysseySpace.ToPixels(shooter.Aim);
        }
    }

    /// <summary>Fires where the first tracker is aimed, or at the center without one.</summary>
    public void FireTestShot()
    {
        if (!AcceptsShots) return;
        var shooter = all.FirstOrDefault(s => s.IsTracked);
        Fired?.Invoke(shooter?.ShotNow ?? new Shot(new Vector2(0.5f, 0.5f), Color.white, null));
    }

    private void SetScreen()
    {
        if (Equals(screen, hub.ChosenScreen)) return;
        screen = hub.ChosenScreen;
        foreach (var shooter in all) shooter.Forget();
        if (screen != null) window.Size = OdysseySpace.ScreenSize(screen);
    }

    private void SetDevices(ohc.uniffi.Device[] devices)
    {
        foreach (var gone in all.Where(s => !devices.Any(d => IsSame(d, s.Device))).ToList())
        {
            Destroy(gone.Crosshair.gameObject);
            all.Remove(gone);
        }
        foreach (var device in devices)
        {
            if (Find(device) is { } known) known.Device = device;
            else all.Add(NewShooter(device));
        }
        Changed?.Invoke();
    }

    private Shooter NewShooter(ohc.uniffi.Device device)
    {
        // The lowest free slot, so a tracker that reconnects gets its color back.
        int slot = Enumerable.Range(0, all.Count + 1).First(i => all.All(s => s.Slot != i));
        var crosshair = new GameObject($"Crosshair {slot + 1}").AddComponent<Image>();
        crosshair.transform.SetParent(crosshairCanvas.transform, false);
        crosshair.raycastTarget = false;
        crosshair.sprite = crosshairSprite;
        crosshair.color = colors[Mathf.Min(slot, colors.Length - 1)];
        crosshair.SetNativeSize();
        return new Shooter(device, slot, crosshair.color, crosshair);
    }

    private void Track(ohc.uniffi.Device device, ohc.uniffi.TrackingEvent tracking) =>
        Find(device)?.Track(tracking, hub.ChosenScreen);

    private void Fire(ohc.uniffi.Device device, uint impact)
    {
        if (AcceptsShots && Find(device)?.ShotAtImpact(impact, hub.ChosenScreen) is { } shot) Fired?.Invoke(shot);
    }

    private void SetShotDelay(ohc.uniffi.Device device, ushort delayMs)
    {
        if (Find(device) is { } shooter) shooter.ShotDelayMs = delayMs;
    }

    private Shooter Find(ohc.uniffi.Device device) => all.Find(s => IsSame(s.Device, device));

    private static bool IsSame(ohc.uniffi.Device a, ohc.uniffi.Device b) => a.Uuid.AsSpan().SequenceEqual(b.Uuid);
}
