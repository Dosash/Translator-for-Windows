using Translator.Platform.Capture;
using Translator.Platform.Ocr;

namespace Translator.Tests.Platform;

public sealed class OcrContrastTests
{
    private static BgraImage Grayscale(params byte[] values)
    {
        var pixels = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
        {
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = values[i];
            pixels[i * 4 + 3] = 255;
        }
        return new BgraImage(values.Length, 1, pixels);
    }

    [Theory]
    [InlineData(168, 174, 180)]
    [InlineData(22, 28, 34)]
    public void Low_contrast_range_is_stretched_without_modifying_input(byte low, byte middle, byte high)
    {
        var image = Grayscale(low, middle, high);
        var before = image.Pixels.ToArray();

        var enhanced = OcrContrast.TryStretch(image);

        Assert.NotNull(enhanced);
        Assert.Equal((image.Width, image.Height), (enhanced.Width, enhanced.Height));
        Assert.Equal(new byte[] { 0, 0, 0, 255, 128, 128, 128, 255, 255, 255, 255, 255 }, enhanced.Pixels);
        Assert.Equal(before, image.Pixels);
        enhanced.Clear();
        Assert.Equal(before, image.Pixels);
    }

    [Fact]
    public void Very_faint_text_is_enhanced_but_flat_and_normal_contrast_images_are_skipped()
    {
        Assert.NotNull(OcrContrast.TryStretch(Grayscale(178, 179, 180)));
        Assert.Null(OcrContrast.TryStretch(Grayscale(180, 180)));
        Assert.Null(OcrContrast.TryStretch(Grayscale(180, 181)));
        Assert.Null(OcrContrast.TryStretch(Grayscale(0, 128, 255)));
    }

    [Fact]
    public void Luma_is_calculated_from_Bgra_channels()
    {
        var image = new BgraImage(2, 1, [10, 20, 30, 255, 10, 20, 50, 255]);
        var enhanced = OcrContrast.TryStretch(image);
        Assert.NotNull(enhanced);
        Assert.Equal(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 }, enhanced.Pixels);
    }

    [Fact]
    public void Cancelled_preprocessing_does_not_change_input()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var image = Grayscale(22, 34);
        var before = image.Pixels.ToArray();
        Assert.Throws<OperationCanceledException>(() => OcrContrast.TryStretch(image, cancellation.Token));
        Assert.Equal(before, image.Pixels);
    }
}
