using UnityEngine;
using ohc = OdysseyArm.HubClient;

/// <summary>
/// Converts Odyssey's coordinates to Unity's. The conventions are in the SDK docs:
/// https://odysseyarm.com/developers/
/// </summary>
public static class OdysseySpace
{
    // An impact with this timestamp came from an accessory, which has no device clock.
    private const uint AccessoryTimestamp = 0xFFFFFFFF;

    // Where a tracer starts, in meters below and behind the sights. The eye is on the sight line,
    // so this is outside the view and the tracer flies in from the edge of the screen.
    private const float TracerDrop = 0.06f;
    private const float TracerBack = 0.5f;
    // How far to the shooter's side it starts for a shot along the screen. This exaggerates the angle.
    private const float TracerSide = 0.25f;

    /// <summary>Meters from the sights back to the player's eye, along the sight line.</summary>
    public const float EyeBehindSights = 0.6f;

    public static Vector2 ScreenSize(ohc.uniffi.ScreenInfo screen) => new Vector2(
        Vector2.Distance(ToVector(screen.Tl), ToVector(screen.Tr)),
        Vector2.Distance(ToVector(screen.Tl), ToVector(screen.Bl)));

    /// <summary>
    /// Where a pose is relative to the centre of the screen, in meters: x right, y up,
    /// z into the screen, so a tracker in front of the screen has a negative z.
    /// </summary>
    public static Vector3 FromScreenCenter(ohc.uniffi.Pose pose, ohc.uniffi.ScreenInfo screen)
    {
        // Screen corners measure y down; the pose measures y up, and z toward the shooter.
        Vector2 center = (ToVector(screen.Tl) + ToVector(screen.Br)) / 2f;
        return new Vector3(
            pose.Translation.X - center.x,
            pose.Translation.Y + center.y,
            -pose.Translation.Z);
    }

    /// <summary>
    /// Finds the eye of a player who aims along <paramref name="aimPose"/>, relative to the centre
    /// of the screen. It stays put while they turn the gun to aim elsewhere.
    /// </summary>
    public static Vector3 EyePosition(ohc.uniffi.Pose aimPose, ohc.uniffi.ScreenInfo screen) =>
        FromScreenCenter(aimPose, screen) + Back(aimPose) * EyeBehindSights;

    /// <summary>
    /// Where the tracer of a shot starts, relative to the centre of the screen.
    /// <paramref name="aimPose"/> is the sight line at the time of the shot.
    /// </summary>
    public static Vector3 TracerStart(ohc.uniffi.Pose aimPose, ohc.uniffi.ScreenInfo screen)
    {
        // The columns are the gun's own axes: right, up, and back toward the shooter.
        var axes = aimPose.Rotation;
        var up = new Vector3(axes.M12, axes.M22, -axes.M32);
        var back = Back(aimPose);
        return FromScreenCenter(aimPose, screen)
            - up * TracerDrop
            + back * TracerBack
            + Vector3.right * (back.x * TracerSide);
    }

    private static Vector3 Back(ohc.uniffi.Pose pose) =>
        new(pose.Rotation.M13, pose.Rotation.M23, -pose.Rotation.M33);

    /// <summary>The aimpoint as Unity screen pixels, whose origin is the bottom left.</summary>
    public static Vector2 ToPixels(Vector2 aim) =>
        new Vector2(aim.x * Screen.width, (1f - aim.y) * Screen.height);

    /// <summary>The aimpoint, or null for an update that found the tracker but no aim.</summary>
    public static Vector2? Aim(ohc.uniffi.TrackingEvent tracking) =>
        tracking.Distance == 0f && tracking.Aimpoint.X == 0f && tracking.Aimpoint.Y == 0f
            ? null
            : ToVector(tracking.Aimpoint);

    /// <summary>The device time at which the trigger broke.</summary>
    public static uint ShotTimestamp(ohc.uniffi.TrackingHistory history, uint impact, ushort shotDelayMs)
    {
        if (impact == AccessoryTimestamp && history.Latest() is { } latest)
            impact = latest.Timestamp;
        return unchecked(impact - shotDelayMs * 1000u);
    }

    private static Vector2 ToVector(ohc.uniffi.Vector2f32 v) => new Vector2(v.X, v.Y);
}
