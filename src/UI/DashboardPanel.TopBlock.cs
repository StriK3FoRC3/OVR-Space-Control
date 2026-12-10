// Dashboard panel top block (all pages with a title): the one helper that draws the page title and its description lines, and the numbers it uses.
internal sealed partial class DashboardPanel
{
    /// <summary>Where the description lines sit: <see cref="Beside"/> the title (first line centre y 176) or <see cref="UnderButtons"/> on a page with top-right buttons (first line centre y 190, under the button row).</summary>
    internal enum TopBlockKind { Beside, UnderButtons }

    /// <summary>One description line: its text, colour and size (18 px unless it is a question).</summary>
    internal readonly record struct TopLine(string Text, Color Color, int Size = 18);

    /// <summary>What <see cref="DrawTopBlock"/> drew (the self-test compares these over all pages; the line count with the first line's x and width gives every line's box).</summary>
    internal readonly record struct TopBlockRecord(TopBlockKind Kind, Rectangle Title, Rectangle FirstLine, int LineCount = 0);

    /// <summary>Title: centre y 144 on every page. Lines: first centre y by kind, step 21.</summary>
    internal const int TitleCenterY = 144, TitleHeight = 44, TopLineStep = 21, BesideFirstCenter = 176, UnderButtonsFirstCenter = 190, TopBlockLimit = 226;

    /// <summary>Every top block drawn so far (once per distinct rectangle pair); checked by the self-test.</summary>
    internal static readonly List<TopBlockRecord> TopBlocks = [];

    /// <summary>The title box: the same y and height on every page.</summary>
    internal static Rectangle TopTitleRect(int x, int width) => new(x, TitleCenterY - TitleHeight / 2, width, TitleHeight);

    /// <summary>The box of description line <paramref name="index"/> (0 = first), text centred in it.</summary>
    internal static Rectangle TopLineRect(TopBlockKind kind, int x, int width, int index) =>
        new(x, (kind == TopBlockKind.Beside ? BesideFirstCenter : UnderButtonsFirstCenter) + index * TopLineStep - 15, width, 30);

    /// <summary>Where the block of <paramref name="lineCount"/> lines ends (0 lines: the title only, which ends inside y 126..226).</summary>
    internal static int TopBlockEnd(TopBlockKind kind, int lineCount) =>
        lineCount == 0 ? 0 : TopLineRect(kind, 0, 0, lineCount - 1).Y + 15 + 7;

    /// <summary>Top of the cards: <see cref="CardTop"/> when the block ends inside y 226, else 8 px under the block.</summary>
    internal static int CardTopAfterBlock(TopBlockKind kind, int lineCount) =>
        TopBlockEnd(kind, lineCount) <= TopBlockLimit ? CardTop : TopBlockEnd(kind, lineCount) + 8;

    /// <summary>Draws the page title and its description lines. <paramref name="titleWidth"/> is the room for the title, <paramref name="lineWidth"/> the room for the lines (both start at <paramref name="x"/>).</summary>
    private static void DrawTopBlock(Graphics g, string title, int x, int titleWidth, int lineWidth, TopBlockKind kind, IReadOnlyList<TopLine> lines)
    {
        var titleBox = TopTitleRect(x, titleWidth);
        Text(g, title, titleBox, 30, InterfaceStyle.Heading, bold: true, middle: true, minSize: 24);
        for (int i = 0; i < lines.Count; i++)
            Text(g, lines[i].Text, TopLineRect(kind, x, lineWidth, i), lines[i].Size, lines[i].Color, middle: true, minSize: lines[i].Size);
        var record = new TopBlockRecord(kind, titleBox, lines.Count > 0 ? TopLineRect(kind, x, lineWidth, 0) : Rectangle.Empty, lines.Count);
        lock (TopBlocks)
            if (TopBlocks.Count < 200 && !TopBlocks.Contains(record)) TopBlocks.Add(record);
    }

    /// <summary>Lines of the usual 18 px Secondary description colour.</summary>
    private static List<TopLine> SecondaryLines(IEnumerable<string> texts) => [.. texts.Select(text => new TopLine(text, InterfaceStyle.Secondary))];
}
