// Program: self-test checks for the edge-faded grid images: walls, and the flat one for floor, ceiling and gimmick surface (plain source image unchanged, fade at the right edges, only alpha changes, built once).
internal static partial class Program
{
    private static void TestGridFade()
    {
        const int size = OpenVr.GridSize;
        static int Alpha(byte[] pixels, int x, int y) => pixels[(y * size + x) * 4 + 3];

        var plain = OpenVr.GridPixels.Value;
        var wall = OpenVr.WallGridPixels.Value;
        var ceiling = OpenVr.FlatGridPixels.Value;

        Check(Alpha(plain, 0, 5) == 210 && Alpha(plain, 1023, 5) == 210 && Alpha(plain, 5, 0) == 210 && Alpha(plain, 5, 1023) == 210,
            "The plain grid image keeps its full alpha 210 on the line pixels at all four edges");

        int middle = (512 * size + 512) * 4;
        bool rowRises = true, rowMirrors = true;
        for (int x = 0; x < OpenVr.GridFadePixels; x++) rowRises &= Alpha(wall, x, 512) <= Alpha(wall, x + 1, 512);
        for (int x = 0; x < size; x++) rowMirrors &= Alpha(wall, x, 512) == Alpha(wall, size - 1 - x, 512);
        Check(Alpha(wall, 512, 512) == 210 && wall[middle] == 255 && wall[middle + 1] == 255 && wall[middle + 2] == 255,
            "The wall grid image keeps full alpha and white color in the middle");
        Check(Alpha(wall, 0, 512) == 0 && Alpha(wall, 1023, 512) == 0 && Alpha(wall, 512, 0) == 0,
            "The wall grid image is fully transparent on the left, right and top edges");
        Check(Alpha(wall, 512, 1023) == 210 && Alpha(wall, 0, 1023) == 0 && Alpha(wall, 1023, 1023) == 0,
            "The wall grid image stays sharp on the bottom edge, which stands on the floor, but fades in the bottom corners");
        Check(Alpha(wall, OpenVr.GridFadePixels, 512) == 210 && Alpha(wall, 1023 - OpenVr.GridFadePixels, 512) == 210 && Alpha(wall, OpenVr.GridFadePixels / 2, 512) == 105,
            "The wall grid fade ends at full alpha after the fade width and is half way at half the width");
        Check(rowRises, "The wall grid alpha never decreases from the left edge to the end of the fade");
        Check(rowMirrors, "The wall grid fade looks the same on the left and the right");

        bool columnMirrors = true;
        rowMirrors = true;
        for (int i = 0; i < size; i++)
        {
            columnMirrors &= Alpha(ceiling, 512, i) == Alpha(ceiling, 512, size - 1 - i);
            rowMirrors &= Alpha(ceiling, i, 512) == Alpha(ceiling, size - 1 - i, 512);
        }
        Check(Alpha(ceiling, 0, 512) == 0 && Alpha(ceiling, 1023, 512) == 0 && Alpha(ceiling, 512, 0) == 0 && Alpha(ceiling, 512, 1023) == 0 && Alpha(ceiling, 512, 512) == 210,
            "The flat grid image (floor, ceiling, gimmick surface) is fully transparent at all four edges and fully lit in the middle");
        Check(columnMirrors && rowMirrors, "The flat grid fade looks the same at the top and bottom and on the left and right");

        foreach (var (image, name) in new[] { (wall, "wall"), (ceiling, "flat") })
        {
            bool onlyAlpha = image.Length == plain.Length, never = true, clear = true;
            for (int i = 0; i < plain.Length && onlyAlpha; i += 4)
            {
                onlyAlpha &= image[i] == plain[i] && image[i + 1] == plain[i + 1] && image[i + 2] == plain[i + 2];
                never &= image[i + 3] <= plain[i + 3];
                clear &= plain[i + 3] != 0 || image[i + 3] == 0;
            }
            Check(onlyAlpha && never && clear, $"The {name} grid image changes only the alpha, never makes it stronger, and keeps clear pixels clear");
        }

        Check(ReferenceEquals(wall, OpenVr.WallGridPixels.Value) && ReferenceEquals(ceiling, OpenVr.FlatGridPixels.Value) &&
            !ReferenceEquals(wall, plain) && !ReferenceEquals(ceiling, plain) && !ReferenceEquals(wall, ceiling),
            "The faded wall and flat images are built once and are separate from the plain image and from each other");
        Check(OpenVr.GridFadePixels >= OpenVr.GridSize * 0.15 && OpenVr.GridFadePixels <= OpenVr.GridSize * 0.20,
            "The fade width is between 15 and 20 percent of the grid image");
    }
}
