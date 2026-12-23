using UnityEngine;
using UnityEngine.UI;
using ohc = OdysseyArm.HubClient;

/// <summary>One connected tracker and what it last reported.</summary>
public class Shooter
{
    private const uint HistoryLength = 1000;
    private const float LostAfterSeconds = 0.5f;
    // An aim this far past an edge, as a fraction of the screen, still moves the view. The hub keeps
    // estimating a lowered gun for seconds, and the point behind it is not the player's eye.
    private const float ViewMargin = 0.5f;
    // Seconds the view holds still after the gun leaves the screen, before it returns to the center.
    private const float ViewHoldSeconds = 5f;

    private readonly ohc.uniffi.TrackingHistory history = new(HistoryLength);
    private ohc.uniffi.TrackingEvent latest;
    private ohc.uniffi.ScreenInfo screen;
    private float lastSeen = float.NegativeInfinity;
    private float lastNear = float.NegativeInfinity;
    private bool isElsewhere;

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

    /// <summary>The player's eye at the last aim at this screen.</summary>
    public Vector3 PlayerEye { get; private set; }

    /// <summary>Meters from the screen to the sights at the last aim at it, if there was one.</summary>
    public float? Standing { get; private set; }

    /// <summary>True when the last aim was on the screen or near enough to move the view.</summary>
    public bool AimsNear { get; private set; }

    public bool AimedNearRecently => Time.unscaledTime - lastNear < ViewHoldSeconds;

    /// <summary>True unless the tracker has been aimed at another screen for a while.</summary>
    public bool IsHere => !isElsewhere || AimedNearRecently;

    public bool IsTracked => Time.unscaledTime - lastSeen < LostAfterSeconds;

    public Shooter(ohc.uniffi.Device device, int slot, Color color, Image crosshair)
    {
        Device = device;
        Slot = slot;
        Color = color;
        Crosshair = crosshair;
    }

    /// <summary>Takes in an update. One for another screen means the tracker is not aimed at this one.</summary>
    public void Track(ohc.uniffi.TrackingEvent tracking, ohc.uniffi.ScreenInfo chosen)
    {
        if (OdysseySpace.Aim(tracking) is not { } aim) return;
        // Some events carry no time, so a shot cannot be matched to them. Other screens' events are
        // kept, so that a shot fired at one does not match an older aim at this screen.
        if (tracking.Timestamp != 0) history.Push(tracking);
        isElsewhere = !IsOn(tracking, chosen);
        if (isElsewhere)
        {
            latest = null;
            lastSeen = float.NegativeInfinity;
            AimsNear = false;
            return;
        }
        latest = tracking;
        screen = chosen;
        Aim = aim;
        // Odyssey Desktop 0.7.5 and older do not send AimPose. The SDK then fills in Pose, and your own game needs no code for this.
        Position = OdysseySpace.FromScreenCenter(tracking.AimPose, screen);
        PlayerEye = OdysseySpace.EyePosition(tracking.AimPose, screen);
        Standing = -Position.z;
        lastSeen = Time.unscaledTime;
        AimsNear = IsNear(aim.x) && IsNear(aim.y);
        if (AimsNear) lastNear = lastSeen;
    }

    /// <summary>Drops what it knows about its aim, which a change of screen makes meaningless.</summary>
    public void Forget()
    {
        latest = null;
        lastSeen = lastNear = float.NegativeInfinity;
        isElsewhere = AimsNear = false;
        Standing = null;
    }

    private static bool IsNear(float aim) => aim >= -ViewMargin && aim <= 1f + ViewMargin;

    /// <summary>The update it is aimed by, or null while it is not aimed at this screen.</summary>
    public ohc.uniffi.TrackingEvent Latest => latest;

    /// <summary>The shot it would fire right now.</summary>
    public Shot? ShotNow => latest is { } now ? ToShot(now, screen) : null;

    /// <summary>
    /// The shot as it was when the trigger broke, or null if that is not known or it was not aimed
    /// at the <paramref name="chosen"/> screen.
    /// </summary>
    public Shot? ShotAtImpact(uint impact, ohc.uniffi.ScreenInfo chosen) =>
        history.GetClosest(OdysseySpace.ShotTimestamp(history, impact, ShotDelayMs)) is { } then
        && IsOn(then, chosen)
            ? ToShot(then, chosen)
            : null;

    private static bool IsOn(ohc.uniffi.TrackingEvent tracking, ohc.uniffi.ScreenInfo chosen) =>
        chosen != null && tracking.ScreenId == chosen.Id;

    private Shot? ToShot(ohc.uniffi.TrackingEvent tracking, ohc.uniffi.ScreenInfo on) =>
        OdysseySpace.Aim(tracking) is { } aim
            ? new Shot(aim, Color, OdysseySpace.TracerStart(tracking.AimPose, on))
            : null;
}
