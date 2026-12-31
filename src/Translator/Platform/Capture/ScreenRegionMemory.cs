namespace Translator.Platform.Capture;

/// <summary>
/// Session-only geometry of a confirmed selection. No screen pixels or text are retained.
/// A repeat takes a fresh capture only when the physical monitor layout and DPI still match.
/// </summary>
internal sealed class ScreenRegionMemory
{
    private sealed record MonitorGeometry(PixelRect Bounds, double Scale, nint Handle);
    private sealed record Selection(PixelRect Rect, HashSet<MonitorGeometry> Layout);

    private Selection? _selection;

    /// <summary>Call only after a new selection has completed and its crop succeeded, not on cancel.</summary>
    internal void Remember(PixelRect rect, IReadOnlyList<MonitorMetrics> monitors)
    {
        if (rect.Width <= 0 || rect.Height <= 0 || !monitors.Any(m => Contains(m.Bounds, rect)))
        {
            return;
        }
        _selection = new Selection(rect, GeometryOf(monitors).ToHashSet());
    }

    /// <summary>
    /// A null result asks the caller to reopen the normal area selector. A changed layout invalidates the
    /// previous location; a transient capture failure can be retried. Pixels captured during a layout
    /// change are cleared before being discarded.
    /// </summary>
    internal (PixelRect Rect, BgraImage Image)? Capture(
        Func<IReadOnlyList<MonitorMetrics>> getMonitors, Func<PixelRect, BgraImage?> captureArea)
    {
        if (_selection is not { } saved)
        {
            return null;
        }
        if (!Matches(saved, getMonitors()))
        {
            _selection = null;
            return null;
        }
        if (captureArea(saved.Rect) is not { } image)
        {
            return null;
        }
        var keepImage = false;
        try
        {
            if (!Matches(saved, getMonitors()))
            {
                _selection = null;
                return null;
            }
            keepImage = true;
            return (saved.Rect, image);
        }
        finally
        {
            if (!keepImage)
            {
                image.Clear();
            }
        }
    }

    // Work area is deliberately irrelevant: opening/closing a taskbar does not move physical screen pixels.
    private static IEnumerable<MonitorGeometry> GeometryOf(IReadOnlyList<MonitorMetrics> monitors) =>
        monitors.Select(m => new MonitorGeometry(m.Bounds, m.Scale, m.Handle));

    private static bool Matches(Selection saved, IReadOnlyList<MonitorMetrics> monitors) =>
        saved.Layout.Count == monitors.Count && saved.Layout.SetEquals(GeometryOf(monitors)) &&
        monitors.Any(m => Contains(m.Bounds, saved.Rect));

    private static bool Contains(PixelRect bounds, PixelRect rect) =>
        rect.Left >= bounds.Left && rect.Top >= bounds.Top && rect.Right <= bounds.Right && rect.Bottom <= bounds.Bottom;
}
