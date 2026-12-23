using System.Collections.Generic;
using NUnit.Framework;
using OdysseyArm.HubClient.uniffi;
using UnityEngine;

public class RangeMathTests
{
    private const float ScreenWidth = 1.2f;
    private const float ScreenHeight = 0.675f;

    private static readonly Vector2 Window = new Vector2(ScreenWidth, ScreenHeight);

    [TestCase(0f, 0f, -2f)]
    [TestCase(0.4f, -0.2f, -1.2f)]
    public void The_edges_of_the_window_are_the_edges_of_the_picture(float x, float y, float z)
    {
        var eye = new Vector3(x, y, z);

        AssertClose(new Vector2(1f, 1f), Project(eye, new Vector3(ScreenWidth / 2f, ScreenHeight / 2f, 0f)));
        AssertClose(new Vector2(-1f, -1f), Project(eye, new Vector3(-ScreenWidth / 2f, -ScreenHeight / 2f, 0f)));
    }

    [TestCase(1f, 3f)]
    [TestCase(2f, 7f)]
    [TestCase(2f, 15f)]
    public void A_target_covers_as_much_of_the_screen_as_a_real_one_would(float shooterMeters, float targetMeters)
    {
        const float targetWidth = 0.61f;
        var eye = new Vector3(0f, 0f, -shooterMeters);
        float z = targetMeters - shooterMeters;

        float covered = (Project(eye, new Vector3(targetWidth / 2f, 0f, z)).x
            - Project(eye, new Vector3(-targetWidth / 2f, 0f, z)).x) / 2f;

        Assert.That(covered * ScreenWidth, Is.EqualTo(targetWidth * shooterMeters / targetMeters).Within(1e-4f));
    }

    [Test]
    public void A_tracker_in_front_of_the_screen_is_behind_the_window()
    {
        // Odyssey: origin at the top left, y up, z toward the shooter.
        var pose = new OdysseyArm.HubClient.uniffi.Pose(
            Rotation: default,
            Translation: new Matrix3x1f32(ScreenWidth / 2f + 0.3f, -ScreenHeight / 2f + 0.1f, 2f));

        var position = OdysseySpace.FromScreenCenter(pose, TestScreen());

        Assert.That(Vector3.Distance(position, new Vector3(0.3f, 0.1f, -2f)), Is.LessThan(1e-5f));
    }

    [TestCase(-0.8f)]
    [TestCase(0.8f)]
    public void A_tracer_starts_below_and_behind_the_sights_on_the_shooters_side(float side)
    {
        // Stands to one side, 2 m back, and aims at the center of the screen.
        var back = new Vector3(side, 0f, 2f).normalized;
        var right = Vector3.Cross(Vector3.up, back);
        var aimPose = new OdysseyArm.HubClient.uniffi.Pose(
            Rotation: new Matrix3f32(right.x, 0f, back.x, right.y, 1f, back.y, right.z, 0f, back.z),
            Translation: new Matrix3x1f32(ScreenWidth / 2f + side, -ScreenHeight / 2f, 2f));

        var fromSights = OdysseySpace.TracerStart(aimPose, TestScreen())
            - OdysseySpace.FromScreenCenter(aimPose, TestScreen());

        Assert.That(fromSights.y, Is.EqualTo(-0.06f).Within(1e-5f));
        Assert.That(fromSights.z, Is.EqualTo(-0.5f * back.z).Within(1e-5f));
        Assert.That(fromSights.x, Is.EqualTo(0.75f * back.x).Within(1e-5f));
    }

    [Test]
    public void A_tracer_meets_the_screen_along_the_line_that_scored()
    {
        var start = new Vector3(0.5f, -0.3f, -2.4f);
        var atScreen = new Vector3(0.1f, 0.2f, 0f);
        var direction = new Vector3(0.05f, 0.1f, 1f).normalized;

        var bend = Tracers.Bend(start, atScreen, direction);

        Assert.That(Vector3.Distance(bend[0], start), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(bend[^1], atScreen), Is.LessThan(1e-5f));
        Assert.That(Vector3.Angle(bend[^1] - bend[^2], direction), Is.LessThan(3f));
    }

    [Test]
    public void Matched_distance_keeps_the_apparent_size()
    {
        float matched = QualificationTarget.Matched(6.4f, 2f, 1f);

        Assert.That(matched / 2f, Is.EqualTo(6.4f / 1f).Within(1e-4f));
    }

    [TestCase(3f, 2f, 3.3432f, TestName = "3 yd at 2 m is measured from the sights")]
    [TestCase(3f, 3f, 3.62f, TestName = "3 yd at 3 m is held at the screen")]
    [TestCase(7f, 3f, 7.0008f, TestName = "7 yd at 3 m is measured from the sights")]
    public void True_size_never_places_a_target_in_front_of_the_screen(float yards, float standing, float expected)
    {
        float screenDepth = standing + OdysseySpace.EyeBehindSights;

        float fromCamera = QualificationTarget.TrueSizeDistance(yards * 0.9144f, screenDepth, 0.02f);

        Assert.That(fromCamera, Is.EqualTo(expected).Within(1e-4f));
    }

    [Test]
    public void A_zero_is_unsaved_until_it_is_undone()
    {
        var unsaved = new HashSet<string>();

        RangeHud.ZeroOutcome(unsaved, "tracker", isZero: true, worked: true);
        RangeHud.ZeroOutcome(unsaved, "tracker", isZero: false, worked: false);
        RangeHud.ZeroOutcome(unsaved, "tracker", isZero: null, worked: true);
        Assert.That(unsaved, Does.Contain("tracker"));

        RangeHud.ZeroOutcome(unsaved, "tracker", isZero: false, worked: true);
        Assert.That(unsaved, Is.Empty);
    }

    [TestCase("Left", 0x5211, "Left")]
    [TestCase("", 0x5211, "ATS Lite1 · ABCD")]
    [TestCase("   ", 0x5210, "ATS Lite · ABCD")]
    [TestCase("", null, "Unknown · ABCD")]
    public void A_tracker_without_a_name_is_labelled_as_in_Odyssey_Desktop(string name, int? productId, string expected)
    {
        var address = new byte[] { 0, 1, 2, 3, 0xab, 0xcd };

        Assert.That(RangeHud.TrackerName(name, (ushort?)productId, address), Is.EqualTo(expected));
    }

    [TestCase(5000u, (ushort)3, 2000u)]
    [TestCase(1000u, (ushort)3, uint.MaxValue - 1999u)]
    public void A_shot_is_matched_to_before_its_delay(uint impact, ushort delayMs, uint expected)
    {
        using var history = new TrackingHistory(10);

        Assert.That(OdysseySpace.ShotTimestamp(history, impact, delayMs), Is.EqualTo(expected));
    }

    [TestCase((byte)1, null, 0, new byte[] { 0, 1 }, 1, TestName = "The argument wins over the saved screen")]
    [TestCase((byte)1, (byte)0, 0, new byte[] { 0, 1 }, 1, TestName = "The argument wins over the screen in play")]
    [TestCase((byte)2, (byte)0, 0, new byte[] { 0, 1 }, null, TestName = "An uncalibrated argument has no screen")]
    [TestCase(null, null, 0, new byte[] { 1 }, 1, TestName = "The only calibrated screen needs no choice")]
    [TestCase(null, null, 1, new byte[] { 0, 1 }, 1, TestName = "The saved screen is used among several")]
    [TestCase(null, null, -1, new byte[] { 0, 1 }, null, TestName = "Several screens without a saved one ask")]
    [TestCase(null, null, 3, new byte[] { 0, 1 }, null, TestName = "A saved screen that lost its calibration asks")]
    [TestCase(null, (byte)1, -1, new byte[] { 0, 1 }, 1, TestName = "A second calibration keeps the screen in play")]
    [TestCase(null, (byte)1, 0, new byte[] { 0, 1 }, 1, TestName = "The screen in play wins over the saved one")]
    [TestCase(null, (byte)0, -1, new byte[] { 1, 2 }, null, TestName = "Losing the screen in play asks among several")]
    [TestCase(null, (byte)0, -1, new byte[] { 1 }, 1, TestName = "Losing the screen in play takes the only one left")]
    [TestCase(null, (byte)1, 1, new byte[0], null, TestName = "No calibration has no screen")]
    public void The_screen_is_selected(object requested, object held, int saved, byte[] calibrated, int? expected)
    {
        var selected = HubConnection.SelectScreen((byte?)requested, (byte?)held, saved, calibrated);

        Assert.That(selected, Is.EqualTo((byte?)expected));
    }

    [TestCase("game --odyssey-screen 5", 5)]
    [TestCase("game --odyssey-screen 6", null)]
    [TestCase("game --odyssey-screen one", null)]
    [TestCase("game --odyssey-screen", null)]
    [TestCase("game", null)]
    public void Only_a_screen_id_is_accepted_as_argument(string commandLine, int? expected)
    {
        Assert.That(HubConnection.ScreenArgument(commandLine.Split(' ')), Is.EqualTo((byte?)expected));
    }

    [Test]
    public void A_shot_counts_by_the_screen_it_was_aimed_at_when_fired()
    {
        var shooter = new Shooter(null, 0, Color.white, null);
        var screen = TestScreen();

        shooter.Track(Aimed(1000u, screenId: 0), screen);
        shooter.Track(Aimed(2000u, screenId: 1), screen);

        Assert.That(shooter.IsTracked, Is.False);
        Assert.That(shooter.ShotNow, Is.Null);
        Assert.That(shooter.ShotAtImpact(2000u, screen), Is.Null);
        Assert.That(shooter.ShotAtImpact(1000u, screen), Is.Not.Null);
        Assert.That(shooter.ShotAtImpact(1000u, null), Is.Null);
    }

    [Test]
    public void Noise_around_a_still_tracker_does_not_move_the_view()
    {
        var (view, start) = Watching(out var shooter);

        Watch(view, shooter, 600, i => Sighted(
            new Vector3(Mathf.Sin(i * 1.7f), Mathf.Sin(i * 2.3f), Mathf.Sin(i * 2.9f)) * 0.03f,
            yaw: Mathf.Sin(i * 3.1f) * Mathf.Deg2Rad));

        Assert.That(view.Position, Is.EqualTo(start));
    }

    [Test]
    public void The_view_follows_a_lean()
    {
        var (view, start) = Watching(out var shooter);

        Watch(view, shooter, 90, _ => Sighted(new Vector3(0.3f, 0f, 0f)));

        Assert.That(Vector3.Distance(view.Position, start + new Vector3(0.3f, 0f, 0f)), Is.LessThan(0.04f));
    }

    [Test]
    public void Turning_the_gun_about_the_eye_does_not_move_the_view()
    {
        var (view, start) = Watching(out var shooter);
        const float edge = 12f * Mathf.Deg2Rad;

        Watch(view, shooter, 120, i =>
        {
            float yaw = Mathf.Lerp(-edge, edge, i / 119f);
            // The sights circle the eye, which is EyeBehindSights back along the sight line.
            var back = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            return Sighted((Vector3.forward - back) * OdysseySpace.EyeBehindSights, yaw);
        });

        Assert.That(Mathf.Abs(shooter.Position.x), Is.GreaterThan(0.1f), "the sights did move");
        Assert.That(Vector3.Distance(view.Position, start), Is.LessThan(1e-5f));
    }

    [Test]
    public void The_view_holds_for_a_lowered_gun_and_stays_central_for_a_group()
    {
        var alone = new Shooter(null, 0, Color.white, null);
        var other = new Shooter(null, 1, Color.white, null);

        alone.Track(Sighted(Vector3.zero), TestScreen());
        alone.Track(Sighted(new Vector3(0.3f, 0f, 0f), aimY: 1.6f), TestScreen());
        other.Track(Sighted(Vector3.zero), TestScreen());

        Assert.That(Eye.Goal(new[] { alone }).goal, Is.Null);
        var central = Eye.Goal(new[] { alone, other }).goal.Value;
        Assert.That(Vector3.Distance(central, new Vector3(0f, 0f, -2.6f)), Is.LessThan(1e-5f));
    }

    /// <summary>A view at rest on the eye of a tracker 2 m in front of the middle of the screen.</summary>
    private static (Eye view, Vector3 start) Watching(out Shooter shooter)
    {
        shooter = new Shooter(null, 0, Color.white, null);
        shooter.Track(Sighted(Vector3.zero), TestScreen());
        return (new Eye(shooter.PlayerEye), shooter.PlayerEye);
    }

    private static void Watch(Eye view, Shooter shooter, int frames, System.Func<int, TrackingEvent> at)
    {
        for (int i = 0; i < frames; i++)
        {
            shooter.Track(at(i), TestScreen());
            var (goal, slack) = Eye.Goal(new[] { shooter });
            view.Follow(goal.Value, slack, 1f / 60f);
        }
    }

    /// <summary>A tracker <paramref name="moved"/> from there, in Odyssey's axes, turned by <paramref name="yaw"/>.</summary>
    private static TrackingEvent Sighted(Vector3 moved, float yaw = 0f, float aimY = 0.5f)
    {
        float cos = Mathf.Cos(yaw), sin = Mathf.Sin(yaw);
        var pose = new OdysseyArm.HubClient.uniffi.Pose(
            Rotation: new Matrix3f32(cos, 0f, sin, 0f, 1f, 0f, -sin, 0f, cos),
            Translation: new Matrix3x1f32(
                ScreenWidth / 2f + moved.x, -ScreenHeight / 2f + moved.y, 2f + moved.z));
        return new TrackingEvent(0, new Vector2f32(0.5f, aimY), pose, pose, 2f, 0);
    }

    private static TrackingEvent Aimed(uint timestamp, uint screenId)
    {
        var pose = new OdysseyArm.HubClient.uniffi.Pose(
            Rotation: new Matrix3f32(1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f),
            Translation: new Matrix3x1f32(ScreenWidth / 2f, -ScreenHeight / 2f, 2f));
        return new TrackingEvent(timestamp, new Vector2f32(0.5f, 0.5f), pose, pose, 2f, screenId);
    }

    private static ScreenInfo TestScreen() => new ScreenInfo(
        0,
        new Vector2f32(0f, 0f),
        new Vector2f32(ScreenWidth, 0f),
        new Vector2f32(0f, ScreenHeight),
        new Vector2f32(ScreenWidth, ScreenHeight));

    /// <summary>Where a point relative to the window appears, from (-1, -1) to (1, 1).</summary>
    private static Vector2 Project(Vector3 eye, Vector3 point)
    {
        // Camera space looks along negative z.
        var fromEye = point - eye;
        return WindowCamera.Projection(eye, Window, 0.1f, 100f)
            .MultiplyPoint(new Vector3(fromEye.x, fromEye.y, -fromEye.z));
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.That(Vector2.Distance(expected, actual), Is.LessThan(1e-4f), $"{expected} and {actual}");
}
