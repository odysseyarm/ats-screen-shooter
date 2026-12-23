using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The point True size draws the scene from, in meters from the screen center. It rests while the
/// measured eye stays within a slack distance, because tracking noise would otherwise shake the
/// whole scene. When the player moves farther, it glides after them.
/// Ported from games/playground/src/window.rs and players.rs in the odyssey repository.
/// </summary>
public class Eye
{
    // Rate at which the average of the measured eye follows it.
    private const float FollowRate = 7f;
    // Seconds the view takes to glide to the eye.
    private const float GlideSeconds = 0.25f;
    // A glide ends when this share of the slack is left.
    private const float Settled = 0.2f;
    // Tracking noise turns the tracker about the aimpoint, so it moves the measured eye farther
    // from farther away. Tuned on synthetic marker noise.
    private const float SlackPerMeter = 0.04f;

    /// <summary>The view without a tracker to follow.</summary>
    public static readonly Vector3 Default = new(0f, 0f, -2f);

    private Vector3 average, velocity;
    private bool isGliding;

    public Vector3 Position { get; private set; }

    public Eye(Vector3 position) => Position = average = position;

    /// <summary>
    /// The point to draw from for these shooters, and how far the view may rest from it. A null
    /// goal holds the view where it is.
    /// </summary>
    public static (Vector3? goal, float slack) Goal(IEnumerable<Shooter> shooters)
    {
        var here = shooters.Where(s => s.IsHere).ToList();
        if (here.Select(s => s.Standing).FirstOrDefault(meters => meters != null) is not { } standing)
            return (Default, 0f);
        float slack = SlackPerMeter * standing;
        // A window can only be right for one pair of eyes, so it stays in the middle for a group.
        if (here.Count > 1) return (new Vector3(0f, 0f, -(standing + OdysseySpace.EyeBehindSights)), slack);
        var viewer = here[0];
        if (!viewer.AimedNearRecently) return (Default, 0f);
        return (viewer.AimsNear ? viewer.PlayerEye : (Vector3?)null, slack);
    }

    public void Follow(Vector3 goal, float slack, float seconds)
    {
        average = Vector3.Lerp(average, goal, 1f - Mathf.Exp(-FollowRate * seconds));
        float away = Vector3.Distance(Position, average);
        isGliding = away > slack || (isGliding && away > slack * Settled);
        if (!isGliding)
        {
            velocity = Vector3.zero;
            return;
        }
        // A critically damped spring, which starts and stops without a jerk.
        float stiffness = 2f / GlideSeconds;
        float decay = Mathf.Exp(-stiffness * seconds);
        var offset = Position - average;
        var push = (velocity + offset * stiffness) * seconds;
        Position = average + (offset + push) * decay;
        velocity = (velocity - push * stiffness) * decay;
    }
}
