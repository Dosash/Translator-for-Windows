# Screen OCR quality validation

This addresses the quality report in [issue #1](https://github.com/Dosash/Translator-for-Windows/issues/1).
The reported PNG/Google comparison uses a different image-recognition pipeline and does not by itself
identify where the errors occur.

## What the app captures

The screen snapshot is a top-down 32-bit DIB copied at physical monitor resolution by GDI
`BitBlt`; selecting a region copies its original BGRA pixels into a new in-memory buffer.
There is no JPEG conversion, PNG encoder, or screenshot compression.
The Windows OCR engine has a maximum bitmap dimension: when a selected region exceeds it, the
recognition copy can be downsampled, but the selected original is not modified. The engine is
also sensitive to font size, contrast, language recognizer, and the particular installed Windows version.

The recognition flow now:
- maintains the original recognition path, including the scale and edge padding;
- when that path finds no text, tries a separate low-contrast grayscale stretch before the usual
  scaling/padding, solely in memory. Flat or already high-contrast regions do not receive this fallback.
  An already-recognized original will never be replaced by the contrast retry;
- can try a fractional increase when a smaller engine bitmap limit leaves at least 1.2x but not
  a whole-factor increase. The native pass remains a candidate; ties keep it for a fractional retry;
- clears scaled, enhanced and intermediate resampling buffers after use or failure.

There is no new network request, screenshot storage, external recognition service, or new OCR-model
dependency. The selected Windows OCR recognizers still perform recognition locally. The existing choice
of offline/online *translation* is separate and has not changed.

## Synthetic spot check (2026-12-31)

A local Windows PowerShell 5 experiment on Windows build 26200 called the real Windows.Media.Ocr
engine directly. It reported maximum image dimension 10,000 and installed recognizers en-US/ru.
The experiment generated in-memory synthetic Segoe UI text (no desktop capture), encoded the test
bitmap as an in-memory PNG for the test adapter, and used GDI+ high-quality bicubic resizing.
This was a preprocessing experiment, **not** a Windows 10 run nor a test of the app's complete
capture pipeline or its exact Catmull-Rom filter.

Expected sentence: "The quick brown fox jumps over the lazy dog. Version 2.0 is ready."

- Nine low-contrast fixtures combined font sizes 10, 12 and 16 pixels with grayscale background/text
  values 180/168, 180/178 and 22/34. Both the unmodified 1x image and separately enlarged 3x image
  produced empty text in all nine cases. Stretching the grayscale range to 0..255 before scaling
  yielded the exact sentence in all six 12/16-pixel cases at 3x, and a recognizable but imperfect
  sentence in all three 10-pixel cases. This demonstrates why the no-text contrast retry can help;
  it does not guarantee every real screenshot will improve.
- To illustrate the size constraint, a 2000-pixel-wide, 60-pixel-tall synthetic strip was tested
  at 1x and 1.284x, which fits a hypothetical 2600-pixel engine limit with 16 pixels of padding
  on each side. At 10-pixel font size the native result was missing words and fractional enlargement
  yielded the full phrase except for punctuation/case errors. At 12-pixel size the native result
  was better. Retaining the native candidate is important; the OCR engine has no reliable confidence
  score exposed here, so candidate choice is heuristic.
- The checked-in pure tests cover contrast conversion and unchanged original pixels, skipping flat
  and ordinary-contrast inputs, cancellation, and the fractional dimension bound.

## Optional production-path smoke check

On Windows with an English OCR language feature and the project's .NET SDK, run:

```powershell
dotnet run --project tools/OcrSmoke/OcrSmoke.csproj
```

This developer tool is deliberately outside the automated solution. It renders normal-contrast and
three faint-text samples into synthetic WPF bitmaps, compares unmodified native Windows OCR with
the app's actual ScreenTextRecognizer entrypoint, and checks that every original pixel is unchanged.
The normal and ordinary faint-light/dark fixtures require an **exact full-sentence match**.
The exploratory extreme fixture (background 180, text 178: a luminance difference of two, at most three integer levels)
requires at least 95% case- and punctuation-sensitive character accuracy, and no loss against raw OCR.
Accuracy is `max(0, 1 - LevenshteinDistance(expected, actual) / expected.Length)`, including spaces.
The tool always prints actual text, exact-match status and character accuracy, so a partially recovered
extreme sentence is not reported as an exact match. Exit 0 means these criteria and the pixel checks
passed; exit 1 means a fixture failed; exit 2 means English OCR is not installed.
No actual screen capture or translation network request is performed.

### Actual app entrypoint result (2026-12-31, same Windows host)

| Fixture | Raw OCR | Actual production OCR | Input unchanged |
| --- | --- | --- | --- |
| Normal contrast | 100% | 100%, exact | yes |
| Faint light background | 0%, empty | 100%, exact | yes |
| Faint dark background | 0%, empty | 100%, exact | yes |
| Extreme light background (range two) | 0%, empty | 97.0%, not exact | yes |

In the extreme case the recovered text was "lhe quick brown fox jumps over the lazy dog. Version 2.0 is ready-",
two character edits from the 66-character expected sentence. This is substantial recovery, not
perfect recognition or a guarantee for all low-contrast screens.

An exploratory comparison using the same synthetic production resampler tested gamma curves
0.65, 1.0 and 1.5 at 2x/3x. Gamma 1.5 at 3x fixed the two errors in the extreme example, but a
held-out matrix of two different phrases, font sizes 12/16, and light/dark range-two text showed
it was not consistently better. For example, on a light 12-pixel phrase, linear contrast scored
98.4%, whereas gamma 1.5 scored 76.2%. Some extremely faint dark-background cases remained
poor with every curve. There is no exposed Windows OCR confidence score to reliably select these
variants without knowing the expected text. The simpler conservative linear retry was retained
instead of tuning the production algorithm to the first synthetic sentence.

## How to triage a real complaint

1. Select the same text at the same application zoom. In Translator, inspect **Original** before
   looking at the translated text.
2. If Original is wrong, choose the correct source language if installed, retry a tighter crop or
   enlarge the source application text. Verify the Windows OCR optional language feature. If the
   problem is reproducible, compare non-sensitive text and the Windows build/scale in both pipelines.
   If a large selected region exceeds the OCR bitmap cap, the OCR input copy may still be downscaled.
3. If Original is correct but the translation is different, compare the selected translation
   engines/languages separately. A Google image-translation result is not a direct measurement of
   Windows screen-capture quality.

Don't claim a Windows OS setting reduces the raw snapshot or that this changes the Windows OCR
engine itself. An alternative local OCR engine may be worth investigating with a reproducible fixture;
it is not added by this change.
