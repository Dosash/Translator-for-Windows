using Translator.Platform.Capture;

namespace Translator.Platform.Ocr;

/// <summary>
/// Optional, local preprocessing for very faint screen text. The original captured pixels are not modified,
/// and ordinary-contrast or flat images do not receive a second image. The caller must clear the returned image.
/// </summary>
internal static class OcrContrast
{
    internal const int MaximumLowContrastRange = 64;
    internal const int MinimumUsefulRange = 2;

    internal static BgraImage? TryStretch(BgraImage image, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pixels = image.Pixels;
        var min = 255;
        var max = 0;
        var stride = image.Width * 4;
        for (var y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = y * stride; i < (y + 1) * stride; i += 4)
            {
                var value = Luminance(pixels, i);
                min = Math.Min(min, value);
                max = Math.Max(max, value);
                if (max - min > MaximumLowContrastRange)
                {
                    return null;
                }
            }
        }

        var range = max - min;
        if (range < MinimumUsefulRange)
        {
            return null;
        }

        var stretched = new byte[pixels.Length];
        try
        {
            for (var y = 0; y < image.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var i = y * stride; i < (y + 1) * stride; i += 4)
                {
                    var value = (byte)(((Luminance(pixels, i) - min) * 255 + range / 2) / range);
                    stretched[i] = stretched[i + 1] = stretched[i + 2] = value;
                    stretched[i + 3] = 255;
                }
            }
            return new BgraImage(image.Width, image.Height, stretched);
        }
        catch
        {
            Array.Clear(stretched);
            throw;
        }
    }

    // Integer Rec. 601 luma approximation, rounded. BGRA channels are opaque screen pixels.
    private static int Luminance(byte[] pixels, int i) =>
        (29 * pixels[i] + 150 * pixels[i + 1] + 77 * pixels[i + 2] + 128) >> 8;
}
