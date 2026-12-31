using Translator.Platform;
using Translator.Platform.Capture;

namespace Translator.Tests.Platform;

public class ScreenRegionMemoryTests
{
    private static readonly MonitorMetrics Left = new(new PixelRect(-1920, 0, 0, 1080), new PixelRect(-1920, 0, 0, 1040), 1.0) { Handle = 1 };
    private static readonly MonitorMetrics Right = new(new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1390), 1.5) { Handle = 2 };
    private static readonly PixelRect Region = new(-900, 200, -898, 202);

    private static BgraImage Image(byte value) => new(Region.Width, Region.Height, Enumerable.Repeat(value, Region.Width * Region.Height * 4).ToArray());

    [Fact]
    public void NoSavedRegionDoesNotCapture()
    {
        var memory = new ScreenRegionMemory();
        Assert.Null(memory.Capture(() => [Left, Right], _ => throw new InvalidOperationException("Capture should not run")));
    }

    [Fact]
    public void FetchesFreshPixelsForEachRepeatAndAllowsReorderedMonitors()
    {
        var memory = new ScreenRegionMemory();
        memory.Remember(Region, [Left, Right]);
        var calls = 0;
        BgraImage Capture(PixelRect rect)
        {
            Assert.Equal(Region, rect);
            return Image((byte)++calls);
        }

        var first = memory.Capture(() => [Right, Left], Capture);
        Assert.True(first.HasValue);
        Assert.Equal(Region, first.Value.Rect);
        Assert.All(first.Value.Image.Pixels, pixel => Assert.Equal((byte)1, pixel));
        first.Value.Image.Clear();

        var second = memory.Capture(() => [Left, Right], Capture);
        Assert.True(second.HasValue);
        Assert.All(second.Value.Image.Pixels, pixel => Assert.Equal((byte)2, pixel));
        Assert.Equal(2, calls);
        second.Value.Image.Clear();
    }

    [Fact]
    public void InvalidNewSelectionDoesNotReplacePreviousSavedArea()
    {
        var memory = new ScreenRegionMemory();
        memory.Remember(Region, [Left, Right]);
        memory.Remember(new PixelRect(-3, 5, 3, 20), [Left, Right]); // spans monitors
        var result = memory.Capture(() => [Left, Right], rect =>
        {
            Assert.Equal(Region, rect);
            return Image(1);
        });
        Assert.True(result.HasValue);
        result.Value.Image.Clear();
    }

    [Fact]
    public void ChangedGeometryScaleIdentityOrMissingMonitorRequiresNewSelection()
    {
        IReadOnlyList<MonitorMetrics>[] changed =
        [
            [Left with { Bounds = new PixelRect(-1280, 0, 0, 720) }, Right],
            [Left with { Scale = 1.25 }, Right],
            [Left with { Handle = 3 }, Right],
            [Left],
        ];
        foreach (var layout in changed)
        {
            var memory = new ScreenRegionMemory();
            memory.Remember(Region, [Left, Right]);
            Assert.Null(memory.Capture(() => layout, _ => throw new InvalidOperationException("Stale region must not be captured")));
            Assert.Null(memory.Capture(() => [Left, Right], _ => throw new InvalidOperationException("Stale region must stay invalid")));
        }
    }

    [Fact]
    public void ChangedWorkAreaAloneDoesNotInvalidatePhysicalCoordinates()
    {
        var memory = new ScreenRegionMemory();
        memory.Remember(Region, [Left, Right]);
        var result = memory.Capture(() => [Left with { WorkArea = Left.Bounds }, Right], _ => Image(1));
        Assert.True(result.HasValue);
        result.Value.Image.Clear();
    }

    [Fact]
    public void LayoutChangeDuringCaptureClearsDiscardedPixels()
    {
        var memory = new ScreenRegionMemory();
        memory.Remember(Region, [Left, Right]);
        var layoutReads = 0;
        var image = Image(42);
        Assert.Null(memory.Capture(() => ++layoutReads == 1 ? [Left, Right] : [Left], _ => image));
        Assert.All(image.Pixels, pixel => Assert.Equal((byte)0, pixel));
    }

    [Fact]
    public void TransientCaptureFailureCanBeRetried()
    {
        var memory = new ScreenRegionMemory();
        memory.Remember(Region, [Left, Right]);
        Assert.Null(memory.Capture(() => [Left, Right], _ => null));
        var result = memory.Capture(() => [Left, Right], _ => Image(1));
        Assert.True(result.HasValue);
        result.Value.Image.Clear();
    }
}
