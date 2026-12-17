// Dashboard panel Teleport (Single), Circle and Sweep pages (soft glass): their row lists (drawn and hit-tested alike) and drawing.
internal sealed partial class DashboardPanel
{
    private const int TeleportCardGap = 12;
    /// <summary>Width of both cards: they share the 882 px beside the sidebar.</summary>
    private const int EqualCardWidth = (ContentCardWidth - TeleportCardGap) / 2;
    private static readonly string[] TurnHelp =
        ["After a teleport, use the turn control to rotate in place.", "Use Action to teleport again or Reset to return control to the game."];

    private static Rectangle TeleportLeftCard(int height) => new(ContentCardLeft, CardTop, EqualCardWidth, height);
    private static Rectangle TeleportRightCard(int height) =>
        new(ContentCardLeft + EqualCardWidth + TeleportCardGap, CardTop, ContentCardWidth - EqualCardWidth - TeleportCardGap, height);

    private static string TeleportPageName(TeleportMode mode) => mode switch { TeleportMode.Circle => "Circle Teleport", TeleportMode.Sweep => "Sweep Teleport", _ => "Teleport" };

    /// <summary>The controls of the Teleport (Single), Circle or Sweep page in drawing order (the main switch first, so its glow lies under the rest).</summary>
    internal static List<PanelRow> TeleportRows(PanelState state)
    {
        var mode = state.Mode;
        var left = TeleportLeftCard(0);
        var right = TeleportRightCard(0);
        Rectangle Left(int row) => CardRow(left with { Y = CardTop }, row);
        Rectangle Right(int row) => CardRow(right with { Y = CardTop }, row);
        var rows = new List<PanelRow>
        {
            new(RowKind.Main, MainTile, TeleportPageName(mode), "", DashboardAction.Toggle, On: state.Enabled),
            new(RowKind.Button, ResetCenteredTile, "Reset play space", "", DashboardAction.Reset, Enabled: state.Connected, Icon: GlassIcon.Reset)
        };
        if (mode == TeleportMode.Teleport)
        {
            var turn = state.Turn;
            rows.Add(new(RowKind.Switch, Left(0), "Space Turn", "", DashboardAction.ToggleTurn, On: turn.Enabled));
            rows.Add(new(RowKind.Stepper, Left(1), "Turn speed", $"{turn.Multiplier:0.##}x", DashboardAction.TurnDown, DashboardAction.TurnUp, Enabled: turn.Enabled));
            rows.Add(new(RowKind.Choice, Right(0), "Movement", turn.SmoothTransition ? "Smooth" : "Teleport", DashboardAction.PatternTransition));
            rows.Add(new(RowKind.Stepper, Right(1), "Travel time (ms)", $"{turn.TransitionMs}", DashboardAction.IntervalDown, DashboardAction.IntervalUp, Enabled: turn.SmoothTransition));
            return rows;
        }
        if (mode == TeleportMode.Circle)
        {
            var circle = state.Settings;
            rows.Add(new(RowKind.Stepper, Left(0), "Radius (m)", $"{circle.Radius:0.##}", DashboardAction.RadiusDown, DashboardAction.RadiusUp));
            rows.Add(new(RowKind.Stepper, Left(1), "Points", $"{circle.Points}", DashboardAction.PointsDown, DashboardAction.PointsUp));
            rows.Add(new(RowKind.Stepper, Right(0), "Interval (ms)", $"{circle.IntervalMs}", DashboardAction.IntervalDown, DashboardAction.IntervalUp));
            rows.Add(new(RowKind.Choice, Right(1), "Point order", circle.Random ? "Random" : "Sequential", DashboardAction.Order));
            rows.Add(new(RowKind.Choice, Right(2), "Movement", circle.SmoothTransition ? "Smooth" : "Teleport", DashboardAction.PatternTransition));
            return rows;
        }
        var sweep = state.Sweep;
        rows.Add(new(RowKind.Stepper, Left(0), "Width (m)", $"{sweep.Width:0.##}", DashboardAction.RadiusDown, DashboardAction.RadiusUp));
        rows.Add(new(RowKind.Stepper, Left(1), "Rows", $"{sweep.Rows}", DashboardAction.PointsDown, DashboardAction.PointsUp));
        rows.Add(new(RowKind.Stepper, Left(2), "Points per row", $"{sweep.PointsPerRow}", DashboardAction.SweepPointsDown, DashboardAction.SweepPointsUp));
        rows.Add(new(RowKind.Stepper, Left(3), "Row gap (m)", $"{sweep.EffectiveRowDistance:0.##}", DashboardAction.RowDistanceDown, DashboardAction.RowDistanceUp));
        rows.Add(new(RowKind.Choice, Left(4), "Row direction", sweep.Stacked ? "Vertical + Horizontal" : sweep.Vertical ? "Vertical" : "Horizontal", DashboardAction.SweepDirection));
        rows.Add(new(RowKind.Stepper, Right(0), "Interval (ms)", $"{sweep.IntervalMs}", DashboardAction.IntervalDown, DashboardAction.IntervalUp));
        rows.Add(new(RowKind.Choice, Right(1), "Point order", sweep.Random ? "Random" : "Sequential", DashboardAction.Order));
        rows.Add(new(RowKind.Choice, Right(2), "Movement", sweep.SmoothTransition ? "Smooth" : "Teleport", DashboardAction.PatternTransition));
        return rows;
    }

    /// <summary>The help sentences of the Teleport page, wrapped to the left card (a blank entry separates two sentences).</summary>
    private static List<string> TurnHelpLines(Graphics g, int cardWidth)
    {
        var lines = new List<string>();
        foreach (string sentence in TurnHelp)
        {
            if (lines.Count > 0) lines.Add("");
            lines.AddRange(WrapLines(g, sentence, cardWidth - 84, 18));
        }
        return lines;
    }

    /// <summary>Where the first line of the Space Turn help is drawn on the Teleport page (the card's text box).</summary>
    internal static Rectangle TurnHelpFirstBox() => CardTextBox(TeleportLeftCard(0), RowTop(CardTop, 1) + RowHeight + 12, 28);

    private static void DrawTeleportPage(Graphics g, PanelState state)
    {
        var mode = state.Mode;
        var rows = TeleportRows(state);
        DrawRow(g, rows[0]);
        string[] instructions = mode == TeleportMode.Teleport
            ? ["Hold Action and aim at the floor.", "Release when the ring lights up."]
            : ["Hold Action and aim at the center.", "Release to start. Press Action to stop."];
        // Title and lines stay left of the Reset button (x 512), which is centred on the main card; the lines wrap like on the 3D Space Drag and Flight pages.
        DrawTopBlock(g, rows[0].Label, ContentCardLeft, ResetTile.X - ContentCardLeft - 10, ResetTile.X - ContentCardLeft - 10, TopBlockKind.Beside, SecondaryLines(WrapLines(g, string.Join(" ", instructions), ResetTile.X - ContentCardLeft - 34, 18)));

        // Both cards are as high as the longer content: the most rows, or the rows and help text of the Teleport page.
        int lastRows = mode switch { TeleportMode.Sweep => 5, TeleportMode.Circle => 3, _ => 2 };
        int bottom = RowTop(CardTop, lastRows - 1) + RowHeight;
        List<string>? help = null;
        if (mode == TeleportMode.Teleport)
        {
            help = TurnHelpLines(g, EqualCardWidth);
            bottom += 12 + help.Count * 24;
        }
        int height = bottom + CardBottomPad - CardTop;
        var leftCard = TeleportLeftCard(height);
        var rightCard = TeleportRightCard(height);
        switch (mode)
        {
            case TeleportMode.Teleport:
                GlassCard(g, leftCard, "Space Turn", GlassIcon.Rotate);
                GlassCard(g, rightCard, "Movement", GlassIcon.ArrowRight);
                break;
            case TeleportMode.Circle:
                GlassCard(g, leftCard, "Shape", GlassIcon.Target);
                GlassCard(g, rightCard, "Playback", GlassIcon.Play);
                break;
            default:
                GlassCard(g, leftCard, "Shape", GlassIcon.Grid);
                GlassCard(g, rightCard, "Playback", GlassIcon.Play);
                break;
        }
        for (int i = 1; i < rows.Count; i++) DrawRow(g, rows[i]);
        if (help is null) return;
        int top = RowTop(CardTop, 1) + RowHeight + 12;
        for (int i = 0; i < help.Count; i++)
            if (help[i].Length > 0) Text(g, help[i], CardTextBox(leftCard, top + i * 24, 28), 18, InterfaceStyle.Muted, minSize: 18);
    }
}
