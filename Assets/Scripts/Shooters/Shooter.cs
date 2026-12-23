using UnityEngine;
using UnityEngine.UI;
using ohc = OdysseyArm.HubClient;

/// <summary>One connected tracker and what it last reported.</summary>
public class Shooter
{
    private const uint HistoryLength = 1000;
    private const float LostAfterSeconds = 0.5f;

    private readonly ohc.uniffi.TrackingHistory history = new(HistoryLength);
    private ohc.uniffi.TrackingEvent latest;
    private ohc.uniffi.ScreenInfo screen;
    private float lastSeen = float.NegativeInfinity;

    public ohc.uniffi.Device Device { get; set; }
    public ushort ShotDelayMs { get; set; }
    public int Slot { get; }
    public Color Color { get; }
    public Image Crosshair { get; }

    /// <summary>Where it is aimed: (0, 0) is the top left of the screen, (1, 1) the bottom right.</summary>
    public Vector2 Aim { get; private set; }

    /// <summary>
    /// Where its zeroed sight line starts, in front of the screen. See <see cref="OdysseySpace.FromScreenCenter"/>.
    /// </summary>
    public Vector3 Position { get; private set; }

    public bool IsTracked => Time.unscaledTime - lastSeen < LostAfterSeconds;

    public Shooter(ohc.uniffi.Device device, int slot, Color color, Image crosshair)
    {
        Device = device;
        Slot = slot;
        Color = color;
        Crosshair = crosshair;
    }

    public void Track(ohc.uniffi.TrackingEvent tracking, ohc.uniffi.ScreenInfo loadedScreen)
    {
        if (OdysseySpace.Aim(tracking) is not { } aim) return;
        latest = tracking;
        screen = loadedScreen;
        Aim = aim;
        Position = OdysseySpace.FromScreenCenter(tracking.AimPose, screen);
        lastSeen = Time.unscaledTime;
        // Some events carry no time, so a shot cannot be matched to them.
        if (tracking.Timestamp != 0) history.Push(tracking);
    }

    /// <summary>The shot it would fire right now.</summary>
    public Shot? ShotNow => latest is { } now ? ToShot(now) : null;

    /// <summary>The shot as it was when the trigger broke, or null if that is not known.</summary>
    public Shot? ShotAtImpact(uint impact) =>
        history.GetClosest(OdysseySpace.ShotTimestamp(history, impact, ShotDelayMs)) is { } then
            ? ToShot(then)
            : null;

    private Shot? ToShot(ohc.uniffi.TrackingEvent tracking) =>
        OdysseySpace.Aim(tracking) is { } aim
            ? new Shot(aim, Color, OdysseySpace.TracerStart(tracking.AimPose, screen))
            : null;
}
