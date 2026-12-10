// Dashboard press bob (pure): the spring of the one pressed dashboard control and its move as a value (PanelBob).
/// <summary>
/// The move of the one pressed dashboard control: its hit rectangle and the spring position
/// (1 = fully pressed in, 0 = rest, below 0 = the pop).
/// </summary>
internal readonly record struct PanelBob(Rectangle Target, float Position)
{
    public static readonly PanelBob None = default;

    public bool Moves => !Target.IsEmpty && Position != 0 && float.IsFinite(Position);
}

/// <summary>
/// The press bob of the dashboard: the same spring as a clicked wrist button. Only the pressed control moves.
/// </summary>
internal sealed class DashboardPressBob
{
    public const float MaxSqueeze = WristPressBob.ButtonSqueeze;
    /// <summary>No edge of a big control moves further than this many pixels at full press.</summary>
    public const float MaxTravel = 6f;
    /// <summary>Pixels around the control's shape that scale with it (the button with its anti-aliased edge).</summary>
    public const int Halo = 1;
    /// <summary>Pixels beyond the scaled region that the pop can reach.</summary>
    public const int Reach = 4;

    private readonly PressSpring spring = new();

    /// <summary>The hit rectangle of the pressed control (empty at rest).</summary>
    public Rectangle Target { get; private set; }
    /// <summary>Where it was pressed (panel pixels).</summary>
    public PointF Point { get; private set; }
    public bool Active => spring.Active;
    public float Position => spring.Position;

    /// <summary>A press on this control. Another control than the current one starts clean.</summary>
    public void Press(Rectangle target, PointF point)
    {
        if (target.IsEmpty) return;
        if (target != Target) spring.Reset();
        (Target, Point) = (target, point);
        spring.Press();
    }

    /// <summary>Moves the spring on; at rest the target is gone.</summary>
    public void Step(float seconds)
    {
        spring.Step(seconds);
        if (!spring.Active) Target = Rectangle.Empty;
    }

    public void Reset()
    {
        spring.Reset();
        Target = Rectangle.Empty;
    }

    /// <summary>The current move (<see cref="PanelBob.None"/> at rest).</summary>
    public PanelBob Now => Active && !Target.IsEmpty ? new(Target, Position) : PanelBob.None;

    /// <summary>Small buttons squeeze 10 % like the wrist; a control longer than 120 px squeezes less, so its far edges move 6 px at most.</summary>
    public static float SqueezeFor(Size shape) => Math.Min(MaxSqueeze, 2 * MaxTravel / Math.Max(1, Math.Max(shape.Width, shape.Height)));
}
