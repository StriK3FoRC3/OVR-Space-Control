// PressSpring: the damped press spring shared by the wrist menu bob and the dashboard bob.
/// <summary>
/// A click kicks a damped spring. Position 1 = fully pressed in, 0 = at rest, below 0 = the pop forward.
/// </summary>
internal sealed class PressSpring
{
    public const float Frequency = 4.5f, Damping = .38f, RestAmplitude = .004f;
    private static readonly float Omega = 2 * MathF.PI * Frequency;
    private static readonly float Sigma = Damping * Omega;
    private static readonly float OmegaD = Omega * MathF.Sqrt(1 - Damping * Damping);
    /// <summary>The start speed that makes a press from rest peak at exactly Position 1.</summary>
    internal static readonly float Kick = Omega * MathF.Exp(Damping * MathF.Acos(Damping) / MathF.Sqrt(1 - Damping * Damping));

    public float Position { get; private set; }
    public float Velocity { get; private set; }
    public bool Active => Position != 0 || Velocity != 0;

    /// <summary>A press. Fast repeated presses never push the spring much further than one press does.</summary>
    public void Press() => Velocity = Math.Max(Velocity, Kick * (1 - Math.Clamp(Position, 0, 1)));

    /// <summary>Moves the spring on by this many seconds (exact step, so the frame rate does not matter).</summary>
    public void Step(float seconds)
    {
        if (!Active || !(seconds > 0)) return;
        float x0 = Position, v0 = Velocity;
        float e = MathF.Exp(-Sigma * seconds), c = MathF.Cos(OmegaD * seconds), s = MathF.Sin(OmegaD * seconds);
        float x1 = e * (x0 * c + (v0 + Sigma * x0) / OmegaD * s);
        float v1 = e * (v0 * c - (Sigma * v0 + Omega * Omega * x0) / OmegaD * s);
        // Snap to rest so the picture returns to exactly its base look and the cached calls go quiet.
        if (!float.IsFinite(x1) || !float.IsFinite(v1) || x1 * x1 + v1 / Omega * (v1 / Omega) < RestAmplitude * RestAmplitude) Reset();
        else (Position, Velocity) = (x1, v1);
    }

    public void Reset() => (Position, Velocity) = (0, 0);
}
