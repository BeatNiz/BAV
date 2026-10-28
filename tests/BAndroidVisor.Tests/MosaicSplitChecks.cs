using BAndroidVisor;
using System.Reflection;

internal static class MosaicSplitChecks
{
    public static void Run(Action<bool, string> check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var orientation in new[] { Orientation.Vertical, Orientation.Horizontal })
                {
                    double saved = 0.3;
                    using var split = new MosaicSplit(orientation, saved, value => saved = value);
                    split.Size = new Size(1000, 800);
                    int Span() => (orientation == Orientation.Vertical ? split.Width : split.Height) - split.SplitterWidth;
                    check(Math.Abs(split.SplitterDistance - Span() * 0.3) <= 1, $"{orientation}: initial proportion");
                    split.Size = new Size(1500, 1100);
                    check(Math.Abs(split.SplitterDistance - Span() * 0.3) <= 1, $"{orientation}: proportion survives resize");
                    // Raise the same event sequence emitted by the native splitter on drag.
                    typeof(SplitContainer).GetMethod("OnSplitterMoving", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
                        .Invoke(split, [new SplitterCancelEventArgs(0, 0, 400, 400)]);
                    split.SplitterDistance = 400;
                    check(Math.Abs(saved - 400.0 / Span()) < 0.001, $"{orientation}: user split is remembered");
                    split.Size = new Size(1800, 1300);
                    check(Math.Abs(split.SplitterDistance - Span() * saved) <= 1, $"{orientation}: custom proportion survives resize");
                    split.Size = new Size(100, 100);
                    check(split.Panel1.Width > 0 && split.Panel2.Height > 0, $"{orientation}: small bounds remain valid");
                    split.Size = new Size(1800, 1300);
                    check(Math.Abs(split.SplitterDistance - Span() * saved) <= 1, $"{orientation}: shrinking does not erase proportion");
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (failure != null) throw new Exception("Mosaic layout regression", failure);
    }
}
