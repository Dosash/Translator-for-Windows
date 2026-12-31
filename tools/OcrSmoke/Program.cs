using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Translator.Platform.Capture;
using Translator.Platform.Ocr;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

internal static class Program
{
    private const int Width = 650;
    private const int Height = 59;
    private const int Padding = 16;
    private const string Expected = "The quick brown fox jumps over the lazy dog. Version 2.0 is ready.";
    // The range-two fixture has only a handful of quantized levels, so its exploratory acceptance
    // criterion is explicit: at least 95% case- and punctuation-sensitive character accuracy.
    private const double ExtremeMinimumAccuracy = 0.95;

    private sealed record Fixture(string Name, byte Background, byte Foreground, bool Extreme = false);

    // Explicit, local developer smoke check: no screenshots, external services, or user content.
    // This is not included in the unit-test solution because installed Windows OCR languages vary.
    [STAThread]
    private static int Main()
    {
        var language = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(candidate =>
            candidate.LanguageTag.Equals("en", StringComparison.OrdinalIgnoreCase) ||
            candidate.LanguageTag.StartsWith("en-", StringComparison.OrdinalIgnoreCase));
        var engine = language is null ? null : OcrEngine.TryCreateFromLanguage(language);
        if (engine is null)
        {
            Console.Error.WriteLine("Smoke test requires an installed English Windows OCR recognizer.");
            return 2;
        }

        Console.WriteLine($"Windows OCR {language!.LanguageTag}; maximum image dimension {OcrEngine.MaxImageDimension}");
        Console.WriteLine($"Expected: {Expected}");
        Fixture[] fixtures =
        [
            new("normal contrast", 255, 0),
            new("faint light on light", 180, 168),
            new("very faint light on light", 180, 178, Extreme: true),
            new("faint dark-background", 22, 34),
        ];

        var passed = true;
        foreach (var fixture in fixtures)
        {
            var image = RenderFixture(fixture);
            try
            {
                var before = image.Pixels.ToArray();
                var baseline = RecognizeUnmodifiedAsync(image, engine).GetAwaiter().GetResult();
                var result = ScreenTextRecognizer.RecognizeAsync(image, "en").GetAwaiter().GetResult();
                var exact = string.Equals(result.Text, Expected, StringComparison.Ordinal);
                var rawAccuracy = CharacterAccuracy(Expected, baseline);
                var accuracy = CharacterAccuracy(Expected, result.Text);
                var meetsCriterion = result.Kind == OcrOutcomeKind.Text &&
                    (fixture.Extreme ? accuracy >= ExtremeMinimumAccuracy && accuracy >= rawAccuracy : exact);
                var inputUnchanged = before.SequenceEqual(image.Pixels);
                Console.WriteLine($"{fixture.Name}: raw OCR = \"{baseline}\" ({rawAccuracy:P1})");
                Console.WriteLine($"  production OCR = \"{result.Text}\" ({result.Kind}); " +
                    $"accuracy {accuracy:P1}; exact {exact}; criterion {(fixture.Extreme ? ">=95%" : "exact")} " +
                    $"passed {meetsCriterion}, original pixels unchanged {inputUnchanged}");
                passed &= meetsCriterion && inputUnchanged;
                Array.Clear(before);

            }
            finally
            {
                image.Clear();
            }
        }

        return passed ? 0 : 1;
    }

    private static BgraImage RenderFixture(Fixture fixture)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(fixture.Background, fixture.Background, fixture.Background)),
                null, new Rect(0, 0, Width, Height));
            var text = new FormattedText(Expected, CultureInfo.GetCultureInfo("en-US"),
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 16,
                new SolidColorBrush(Color.FromRgb(fixture.Foreground, fixture.Foreground, fixture.Foreground)), 1.0);
            context.DrawText(text, new Point(10, 10));
        }

        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[Width * Height * 4];
        bitmap.CopyPixels(pixels, Width * 4, 0);
        return new BgraImage(Width, Height, pixels);
    }

    // Same native image preparation as the first production pass, without contrast retry.
    // Height is 59px so the first pass already uses the maximum preferred whole 3x scale.
    private static async Task<string> RecognizeUnmodifiedAsync(BgraImage image, OcrEngine engine)
    {
        var scale = OcrScaling.InitialScale(image.Width, image.Height, (int)OcrEngine.MaxImageDimension, Padding);
        var scaled = image.Scale(scale);
        BgraImage? prepared = null;
        try
        {
            prepared = scaled.Pad(Padding);
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(prepared.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8,
                prepared.Width, prepared.Height, BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(bitmap);
            return result.Text;
        }
        finally
        {
            if (prepared is not null && !ReferenceEquals(prepared, image))
            {
                prepared.Clear();
            }
            if (!ReferenceEquals(scaled, image) && !ReferenceEquals(scaled, prepared))
            {
                scaled.Clear();
            }
        }
    }

    // Levenshtein character accuracy over the entire expected sentence, including punctuation, case, and spaces.
    private static double CharacterAccuracy(string expected, string actual)
    {
        var row = Enumerable.Range(0, actual.Length + 1).ToArray();
        for (var i = 1; i <= expected.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= actual.Length; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(row[j - 1] + 1, above + 1), diagonal + (expected[i - 1] == actual[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return Math.Max(0, 1.0 - (double)row[^1] / Math.Max(1, expected.Length));
    }
}
