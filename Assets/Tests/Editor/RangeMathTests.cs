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

    [TestCase(5000u, (ushort)3, 2000u)]
    [TestCase(1000u, (ushort)3, uint.MaxValue - 1999u)]
    public void A_shot_is_matched_to_before_its_delay(uint impact, ushort delayMs, uint expected)
    {
        using var history = new TrackingHistory(10);

        Assert.That(OdysseySpace.ShotTimestamp(history, impact, delayMs), Is.EqualTo(expected));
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
