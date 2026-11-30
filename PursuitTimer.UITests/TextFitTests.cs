namespace PursuitTimer.UITests;

/// <summary>
/// Checks that the timing text fits on screen, whole and large, in portrait and landscape.
/// Finds the text's pixels in a screenshot: clipped text runs into an edge of the timing area,
/// so a gap on every side shows the text is whole.
/// </summary>
public class TextFitTests(AppFixture fixture) : AppTest(fixture)
{
    // At least this share of the width or the height of the area is covered by the text.
    private const double MinimumCover = 0.5;

    // Pixels this far from the background, summed over red, green and blue, are text.
    private const int InkThreshold = 120;

    public enum Shown { Start, Split, SplitTime }

    [Theory]
    [InlineData(Shown.Start, ScreenOrientation.Portrait)]
    [InlineData(Shown.Split, ScreenOrientation.Portrait)]
    [InlineData(Shown.SplitTime, ScreenOrientation.Portrait)]
    [InlineData(Shown.Start, ScreenOrientation.Landscape)]
    [InlineData(Shown.Split, ScreenOrientation.Landscape)]
    [InlineData(Shown.SplitTime, ScreenOrientation.Landscape)]
    public void TimingText_FitsWholeAndLarge(Shown shown, ScreenOrientation orientation)
    {
        GoIdle();
        try
        {
            Rotate(orientation);
            Show(shown);
            // Give the page a moment to lay out and repaint before the screenshot.
            Thread.Sleep(800);

            AppiumElement area = Find("TimingText");
            Rect bounds = Visible(new(area.Location.X, area.Location.Y, area.Size.Width, area.Size.Height));
            byte[] screenshot = App.GetScreenshot().AsByteArray;
            Save($"{shown}-{orientation}", screenshot);

            Rect ink = InkBounds(Png.Read(screenshot), bounds);
            string where = $"{TimingText} in {orientation}: text {ink} in area {bounds}";

            Assert.True(ink.Width > 0, $"No text found, {where}");
            Assert.True(ink.Left > bounds.Left && ink.Right < bounds.Right, $"Text touches a side, so it is cut off, {where}");
            Assert.True(ink.Top > bounds.Top && ink.Bottom < bounds.Bottom, $"Text touches the top or bottom, so it is cut off, {where}");

            double cover = Math.Max((double)ink.Width / bounds.Width, (double)ink.Height / bounds.Height);
            Assert.True(cover >= MinimumCover, $"Text covers only {cover:P0} of the area, {where}");
        }
        finally
        {
            Rotate(ScreenOrientation.Portrait);
            GoIdle();
        }
    }

    private void Show(Shown shown)
    {
        switch (shown)
        {
            case Shown.Start:
                Assert.Equal("Start", TimingText);
                break;
            case Shown.Split:
                TapTiming();
                Assert.True(WaitFor(() => TimingText == "Split", Timeout), TimingText);
                break;
            case Shown.SplitTime:
                TakeSplits(1);
                break;
        }
    }

    private void Rotate(ScreenOrientation orientation)
    {
        if (App.Orientation != orientation) App.Orientation = orientation;

        bool landscape = orientation == ScreenOrientation.Landscape;
        bool turned = WaitFor(() =>
        {
            AppiumElement area = FindAll("TimingText").FirstOrDefault();
            return area != null && area.Size.Width > area.Size.Height == landscape;
        }, Timeout);
        if (!turned) Fail($"The timing page did not turn to {orientation}");
    }

    /// <summary>
    /// The part of the area not covered by the status and navigation bars, in case the
    /// page is drawn edge to edge, so the bars' icons are not taken for text.
    /// </summary>
    private Rect Visible(Rect area)
    {
        int left = area.Left, top = area.Top, right = area.Right, bottom = area.Bottom;

        try
        {
            foreach (object value in Android.GetSystemBars().Values)
            {
                if (value is not IDictionary<string, object> bar) continue;
                if (bar.TryGetValue("visible", out object visible) && visible is bool shown && !shown) continue;

                int x = Convert.ToInt32(bar["x"]), y = Convert.ToInt32(bar["y"]);
                int barRight = x + Convert.ToInt32(bar["width"]) - 1, barBottom = y + Convert.ToInt32(bar["height"]) - 1;
                if (barRight < left || x > right || barBottom < top || y > bottom) continue;

                bool across = x <= left && barRight >= right;
                if (across && y <= top) top = Math.Max(top, barBottom + 1);
                else if (across) bottom = Math.Min(bottom, y - 1);
                else if (x <= left) left = Math.Max(left, barRight + 1);
                else right = Math.Min(right, x - 1);
            }
        }
        catch (Exception ex) when (ex is WebDriverException or KeyNotFoundException or InvalidCastException or FormatException)
        {
            // Without the bars, check the whole area.
        }

        return new Rect(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>
    /// The smallest rectangle holding every pixel inside the area that differs from
    /// the area's background, taken from just inside its top left corner.
    /// </summary>
    private static Rect InkBounds(Png screen, Rect area)
    {
        int left = Math.Max(area.Left, 0);
        int top = Math.Max(area.Top, 0);
        int right = Math.Min(area.Right, screen.Width - 1);
        int bottom = Math.Min(area.Bottom, screen.Height - 1);

        (byte R, byte G, byte B) background = screen.Pixel(left + 2, top + 2);

        int inkLeft = int.MaxValue, inkTop = int.MaxValue, inkRight = -1, inkBottom = -1;
        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                (byte R, byte G, byte B) pixel = screen.Pixel(x, y);
                int distance = Math.Abs(pixel.R - background.R) + Math.Abs(pixel.G - background.G) + Math.Abs(pixel.B - background.B);
                if (distance < InkThreshold) continue;

                inkLeft = Math.Min(inkLeft, x);
                inkRight = Math.Max(inkRight, x);
                inkTop = Math.Min(inkTop, y);
                inkBottom = Math.Max(inkBottom, y);
            }
        }

        return inkRight < 0 ? new Rect(0, 0, 0, 0) : new Rect(inkLeft, inkTop, inkRight - inkLeft + 1, inkBottom - inkTop + 1);
    }

    /// <summary>
    /// Keeps the screenshot with the test results, so the fit can be seen as well as tested.
    /// </summary>
    private static void Save(string name, byte[] screenshot)
    {
        string folder = Environment.GetEnvironmentVariable("PURSUITTIMER_UITEST_ARTIFACTS");
        if (string.IsNullOrEmpty(folder)) return;

        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, $"TextFit-{name}.png"), screenshot);
    }

    private readonly record struct Rect(int Left, int Top, int Width, int Height)
    {
        // The last pixel inside, on each axis.
        public int Right => Left + Width - 1;
        public int Bottom => Top + Height - 1;

        public override string ToString() => $"({Left},{Top}) {Width}x{Height}";
    }
}
