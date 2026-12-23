using UnityEngine;

/// <summary>One shot, as it was when the trigger broke.</summary>
public readonly struct Shot
{
    /// <summary>Where it was aimed: (0, 0) is the top left of the screen, (1, 1) the bottom right.</summary>
    public readonly Vector2 Aim;
    public readonly Color Color;

    /// <summary>Where its tracer starts, relative to the center of the screen, if the gun's place is known.</summary>
    public readonly Vector3? TracerStart;

    public Shot(Vector2 aim, Color color, Vector3? tracerStart)
    {
        Aim = aim;
        Color = color;
        TracerStart = tracerStart;
    }
}
