// Self-tests: the wrist menu while Freeze is on (part of TestFreeze): the other modes' buttons are greyed out and do nothing; the pure rule, the live menu, the drawing, the other gimmicks, the dashboard and the Info text.
using System.Numerics;

internal static partial class Program
{
    private static void FreezeWristChecks()
    {
        FreezeWristRuleChecks();
        FreezeWristDrawingChecks();

        string path = Path.Combine(Path.GetTempPath(), $"ovr-freeze-wrist-{Guid.NewGuid():N}.json");
        try
        {
            var library = new PatternLibrary(path);
            library.Save(1, new SavedPattern([new Vector3(1, 0, 2), new Vector3(3, 0, 4)], 100, "Pattern A"));
            library.Save(2, new SavedPattern([new Vector3(2, 0, 1), new Vector3(4, 0, 3)], 100, "Pattern B"));
            library.Read();
            FreezeWristLiveChecks(library);
        }
        finally { try { File.Delete(path); } catch (IOException) { } }

        FreezeWristOtherGimmickChecks();
        FreezeWristDashboardChecks();
        Check(InfoPages.Topics.First(topic => topic.Title == "Gimmicks").Paragraphs.Any(p => p.StartsWith("Freeze keeps your headset") &&
            p.Contains("While Freeze is on, the other modes on the wrist menu are greyed out; turn Freeze off first.")), "The Info page says the other wrist modes are greyed out while Freeze is on");
    }

    /// <summary>The gimmicks whose wrist buttons Freeze greys out.</summary>
    private static bool FreezeGreys(WristToggle? toggle) =>
        toggle is null or WristToggle.Australian or WristToggle.Spiderman or WristToggle.RubberBand or WristToggle.DirectWalk or WristToggle.Swing;

    private static void FreezeWristRuleChecks()
    {
        // IsUsable as it was before Freeze greyed anything, written out on its own.
        static bool Before(WristToggle toggle, bool gimmickOn, bool spidermanOn, bool wallsMode, bool placing, bool teleportMode, bool flipOn, bool bandOn, bool swingOn) =>
            swingOn && toggle is WristToggle.Boundaries or WristToggle.IdleBobbing or WristToggle.ResetOffset ? false :
            toggle is WristToggle.RollForward45 or WristToggle.RollBack45 or WristToggle.RollForward90 or WristToggle.RollBack90 ? !gimmickOn :
            toggle == WristToggle.ResetOffset ? !flipOn :
            toggle == WristToggle.Walls ? placing || (gimmickOn ? spidermanOn : wallsMode) :
            toggle == WristToggle.SmoothReset ? (!gimmickOn || bandOn) && !teleportMode :
            toggle == WristToggle.NextWall ? spidermanOn :
            toggle is WristToggle.Boundaries or WristToggle.IdleBobbing || !gimmickOn ||
                toggle is WristToggle.Australian or WristToggle.Spiderman or WristToggle.RubberBand or WristToggle.DirectWalk or WristToggle.Freeze or WristToggle.Swing;

        var wrong = new List<string>();
        foreach (var toggle in Enum.GetValues<WristToggle>())
            for (int bits = 0; bits < 256; bits++)
            {
                bool B(int i) => (bits & 1 << i) != 0;
                bool before = Before(toggle, B(0), B(1), B(2), B(3), B(4), B(5), B(6), B(7));
                bool off = Gimmicks.IsUsable(toggle, B(0), B(1), B(2), B(3), B(4), B(5), B(6), B(7), freezeOn: false);
                bool on = Gimmicks.IsUsable(toggle, B(0), B(1), B(2), B(3), B(4), B(5), B(6), B(7), freezeOn: true);
                bool wanted = toggle == WristToggle.Freeze || !FreezeGreys(toggle) && before;
                if (off != before || on != wanted) wrong.Add($"{toggle} {bits}: off {off}/{before}, on {on}/{wanted}");
            }
        Check(wrong.Count == 0, "Freeze off: every wrist toggle is usable as before; Freeze on: the other gimmicks' buttons are not, Freeze is, the rest as before: " + string.Join("; ", wrong.Take(5)));
        Check(Gimmicks.IsModeUsable(false) && !Gimmicks.IsModeUsable(true), "Mode buttons work unless Freeze is on");
    }

    /// <summary>Whether the top strip (no label there: the face and its edge only) of two equally big buttons has the same pixels in two pictures.</summary>
    private static bool SameFaceStrip(byte[] first, int firstWidth, Rectangle a, byte[] second, int secondWidth, Rectangle b)
    {
        for (int y = 0; y < 30; y++)
            if (!first.AsSpan(((a.Y + y) * firstWidth + a.X) * 4, a.Width * 4).SequenceEqual(second.AsSpan(((b.Y + y) * secondWidth + b.X) * 4, b.Width * 4))) return false;
        return true;
    }

    private static void FreezeWristDrawingChecks()
    {
        var layout = WristLayout.Create(["SpaceDrag", "toggle:DirectWalk", "pattern:p.json", "toggle:Freeze"], 4, 1, [("p.json", "P")]);
        var usual = new WristToggleState(0, null);
        var frozen = new WristToggleState(0, null, WristToggleState.Bit(WristToggle.DirectWalk), ModesUnavailable: true);
        int width = layout.TextureWidth;
        byte[] Panel(TeleportMode? active, WristToggleState state, string? pattern = null) => WristMenu.Render(active, layout, pattern, true, state);
        var greyed = Panel(null, frozen);
        var idle = Panel(null, usual);
        Check(SameFaceStrip(greyed, width, layout.Bounds(0), greyed, width, layout.Bounds(1)) && SameFaceStrip(greyed, width, layout.Bounds(2), greyed, width, layout.Bounds(1)) &&
            !SameFaceStrip(greyed, width, layout.Bounds(0), idle, width, layout.Bounds(0)) && !SameFaceStrip(greyed, width, layout.Bounds(2), idle, width, layout.Bounds(2)),
            "With Freeze on a mode button and a pattern button have the face of a greyed toggle");
        var slots = new int[WristLayout.MaxOutlines];
        Check(Panel(TeleportMode.SpaceDrag, frozen).SequenceEqual(greyed) && Panel(TeleportMode.Custom, frozen, "p.json").SequenceEqual(greyed) &&
            WristMenu.LitKeys(TeleportMode.SpaceDrag, layout, null, frozen).Count == 0 && !WristMenu.AnyLit(TeleportMode.SpaceDrag, layout, null, frozen) &&
            WristMenu.SelectedSlots(slots, TeleportMode.SpaceDrag, layout, null, frozen) == 0 && WristMenu.SelectedSlots(slots, TeleportMode.SpaceDrag, layout, null, usual) == 1,
            "A greyed mode button is never lit or outlined, even when it is the selected one");
        var button = WristMenu.RenderButton(TeleportMode.SpaceDrag, layout, 0, null, true, frozen);
        Check(button.SequenceEqual(WristMenu.RenderButton(null, layout, 0, null, true, frozen)) && !button.SequenceEqual(WristMenu.RenderButton(null, layout, 0, null, true, usual)),
            "The button sprite draws the greyed mode button too");
    }

    private static void FreezeWristLiveChecks(PatternLibrary library)
    {
        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.UsePatternLibrary(library);
        window.Act(DashboardAction.Custom);
        window.Act(DashboardAction.PatternRow); // the first saved pattern is the selected mode before Freeze
        var patterns = new[] { (library.KeyOf(1)!, "Pattern A"), (library.KeyOf(2)!, "Pattern B") };
        var everything = WristLayout.Palette(null, patterns).Select(entry => (string?)entry.Key).ToArray();
        var menus = new (string Name, int Columns, int Rows, string?[] Slots)[]
        {
            ("every entry", WristLayout.MaxColumns, WristLayout.MaxRows, everything),
            ("default", WristLayout.DefaultColumns, WristLayout.DefaultRows, WristLayout.DefaultSlots()),
            ("patterns", 4, 2, ["SpaceDrag", WristEntry.PatternKey(library.KeyOf(1)!), WristEntry.PatternKey(library.KeyOf(2)!), "Flight", "toggle:IdleBobbing", "toggle:Boundaries", "toggle:ResetOffset", "toggle:Swing"])
        };
        var freeze = WristEntry.ForToggle(Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.Freeze));
        foreach (var (name, columns, rows, menuSlots) in menus)
        {
            window.SetWristGrid(columns, rows, menuSlots);
            var layout = window.WristLayoutNow;
            var before = window.WristToggles();
            byte[] Picture(WristToggleState state) => WristMenu.Render(window.WristShownMode, layout, null, true, state);
            var pictureBefore = Picture(before);
            bool hasFreeze = layout.Entries.Any(entry => entry.Toggle == WristToggle.Freeze);
            window.ActivateWrist(freeze);
            var on = window.WristToggles();
            var frozenNow = (window.SettingsNow.Mode, window.PanelStateNow.Mode, window.SelectedPatternNow, Gimmicks: string.Join("", Gimmicks.All.Select(gimmick => gimmick.IsOn(window) ? 1 : 0)));
            Check(window.FreezeSwitchedOn && !before.ModesUnavailable && on.ModesUnavailable && (name != "every entry" || layout.Entries.Count == everything.Length && hasFreeze),
                $"{name}: Freeze is on and the wrist state says the mode buttons are greyed");

            var wrong = new List<string>();
            foreach (int slot in layout.Items)
            {
                var entry = layout.Entries[slot];
                bool greys = FreezeGreys(entry.Toggle);
                if (greys && (!on.IsUnavailable(entry) || window.WristHoverable(slot, on) != -1)) wrong.Add($"{entry.Key} not greyed");
                if (entry.Toggle == WristToggle.Freeze && window.WristHoverable(slot, on) != slot) wrong.Add("Freeze not hoverable");
                if (entry.Toggle is WristToggle.IdleBobbing or WristToggle.Boundaries or WristToggle.ResetOffset &&
                    (on.IsUnavailable(entry) != before.IsUnavailable(entry) || on.IsOn(entry.Toggle.Value) != before.IsOn(entry.Toggle.Value) || window.WristHoverable(slot, on) != slot))
                    wrong.Add($"{entry.Key} changed");
                if (!greys) continue;
                // As the laser click does it (only a hovered button is clicked), and the entry itself, which refuses too.
                int hover = window.WristHoverable(slot, window.WristToggles());
                if (hover >= 0) window.ClickWristSlotForTest(hover);
                window.ActivateWrist(entry);
                var after = (window.SettingsNow.Mode, window.PanelStateNow.Mode, window.SelectedPatternNow, Gimmicks: string.Join("", Gimmicks.All.Select(gimmick => gimmick.IsOn(window) ? 1 : 0)));
                if (after != frozenNow || !window.FreezeSwitchedOn || window.WristBobNow.Active) wrong.Add($"{entry.Key} press did something");
            }
            Check(wrong.Count == 0, $"{name}: with Freeze on the modes, patterns and other gimmicks are greyed, not hoverable and do nothing; Freeze and the small switches work: " + string.Join("; ", wrong.Take(8)));

            if (name == "default")
            {
                // Without the panel background, whose gradient differs from row to row under the see-through greyed face.
                var picture = WristMenu.Render(window.WristShownMode, layout, null, true, on, drawBackground: false);
                var usualPicture = WristMenu.Render(window.WristShownMode, layout, null, true, before, drawBackground: false);
                int greyedToggle = Array.FindIndex([.. layout.Entries], entry => entry.Toggle == WristToggle.DirectWalk);
                Check(layout.Items.Where(slot => !layout.Entries[slot].IsToggle).All(slot => SameFaceStrip(picture, layout.TextureWidth, layout.Bounds(slot), picture, layout.TextureWidth, layout.Bounds(greyedToggle)) &&
                    !SameFaceStrip(picture, layout.TextureWidth, layout.Bounds(slot), usualPicture, layout.TextureWidth, layout.Bounds(slot))),
                    "The live menu's mode buttons are drawn in the greyed look while Freeze is on");
            }

            // Off again: by the wrist's own Freeze button where the menu has one.
            if (hasFreeze) window.ClickWristSlotForTest(window.WristHoverable(Array.FindIndex([.. layout.Entries], entry => entry.Toggle == WristToggle.Freeze), on));
            else window.ActivateWrist(freeze);
            var off = window.WristToggles();
            Check(!window.FreezeSwitchedOn && off == before && !off.ModesUnavailable && Picture(off).SequenceEqual(pictureBefore) &&
                Picture(off with { ModesUnavailable = false }).SequenceEqual(pictureBefore) && !Picture(off with { ModesUnavailable = true }).SequenceEqual(pictureBefore),
                $"{name}: Freeze off again, the wrist menu is as before, byte for byte");
            window.WristBobNow.Reset();
        }
    }

    private static void FreezeWristOtherGimmickChecks()
    {
        foreach (var on in new WristToggle?[] { null, WristToggle.Swing, WristToggle.RubberBand, WristToggle.Australian, WristToggle.Spiderman, WristToggle.DirectWalk })
        {
            using var window = new MainWindow(connectOnShow: false);
            window.AssumeDriverReady(true);
            window.SetWristGrid(3, 1, ["SpaceDrag", "Flight", "Teleport"]);
            bool modesOnly = !window.WristToggles().ModesUnavailable; // also without any toggle on the menu
            window.SetWristGrid(3, 1, ["SpaceDrag", "Flight", "toggle:Freeze"]);
            if (on is { } toggle) window.Act(DashboardAction.GimmickToggle + Gimmicks.IndexOf(Gimmicks.For(toggle)!));
            bool running = window.IsGimmickOn == on is not null;
            var state = window.WristToggles();
            bool hoverable = window.WristHoverable(0, state) == 0 && window.WristHoverable(1, state) == 1;
            window.ClickWristSlotForTest(1);
            Check(modesOnly && running && !state.ModesUnavailable && hoverable && !window.IsGimmickOn && window.SettingsNow.Mode == TeleportMode.Flight,
                $"With {on?.ToString() ?? "no gimmick"} on the mode buttons are not greyed and work");
        }
        using var bare = new MainWindow(connectOnShow: false);
        bare.AssumeDriverReady(true);
        bare.SetWristGrid(2, 1, ["SpaceDrag", "Flight"]);
        bare.Act(FreezeToggle); // a menu without any toggle, Freeze started elsewhere
        var frozen = bare.WristToggles();
        Check(bare.FreezeSwitchedOn && frozen.ModesUnavailable && bare.WristHoverable(0, frozen) == -1 && bare.WristHoverable(1, frozen) == -1,
            "A menu of mode buttons only is greyed with Freeze on too");
    }

    private static void FreezeWristDashboardChecks()
    {
        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.Act(FreezeToggle);
        bool invert = window.SettingsNow.AustralianInvertLeftRight;
        window.Act(DashboardAction.AustralianInvertLeftRight);
        bool switched = window.SettingsNow.AustralianInvertLeftRight != invert && window.FreezeSwitchedOn;
        window.Act(DashboardAction.Fly);
        bool tab = !window.FreezeSwitchedOn && window.SettingsNow.Mode == TeleportMode.Flight;
        window.Act(FreezeToggle);
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        Check(switched && tab && window.DirectWalkSwitchedOn && !window.FreezeSwitchedOn,
            "The dashboard is as before with Freeze on: another gimmick's switch flips, a mode tab and another gimmick take over from Freeze");
    }
}
