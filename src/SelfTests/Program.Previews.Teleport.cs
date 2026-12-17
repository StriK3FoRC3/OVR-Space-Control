// Program: --preview-ui pictures of the soft glass Teleport pages and their sidebar (Teleport with turn and smooth transition, Circle, Sweep, saved patterns with pager).
internal static partial class Program
{
    private static void PreviewTeleportPages(DashboardPanel panel, string folder)
    {
        var baseState = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "Ready.", true, Custom: new CustomEditorState(false, true, false, 0, 1000, Selected: -1));
        void Save(PanelState state, string file)
        {
            panel.Render(state);
            panel.SavePreview(Path.Combine(folder, file));
        }
        Save(baseState with { Turn = new TurnControls(true, 1.25m, true, 750) }, "teleport-turn-smooth.png");
        Save(baseState with { Turn = new TurnControls(false, 1m) }, "teleport-turn-off.png");
        Save(baseState with { Mode = TeleportMode.Circle, Settings = CircleControls.Default with { Random = true, SmoothTransition = true } }, "circle-smooth-random.png");
        Save(baseState with { Mode = TeleportMode.Sweep, Enabled = false, Sweep = SweepControls.Default with { Stacked = true, Random = true } }, "sweep-vertical-horizontal.png");
        var names = new[] { "Living room", "A very long recorded pattern name 32ch", "Pattern 3", "Pattern 4" };
        var saved = new CustomEditorState(false, true, false, 0, 1000, Names: names, Selected: 1, Name: names[1]);
        Save(baseState with { Mode = TeleportMode.Custom, Custom = saved with { Pattern = new SavedPattern([new System.Numerics.Vector3(1, 0, 1)], 1000, names[1], [0f]), PointCount = 1 } }, "sidebar-saved-patterns.png");
        Save(baseState with { Mode = TeleportMode.Custom, Custom = saved with { Page = 1, Selected = 3, Name = names[3] } }, "sidebar-saved-patterns-page2.png");
        Save(baseState with { Mode = TeleportMode.Custom, Custom = new CustomEditorState(false, true, false, 0, 1000, Selected: -1) }, "sidebar-no-patterns.png");
    }
}
