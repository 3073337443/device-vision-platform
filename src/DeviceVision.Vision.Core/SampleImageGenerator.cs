using OpenCvSharp;

namespace DeviceVision.Vision.Core;

/// <summary>
/// Generates deterministic backlit sample images so the vision workstation can be demonstrated
/// without a physical camera. Bright rectangle on a dark background.
/// </summary>
public static class SampleImageGenerator
{
    public const int Width = 640;
    public const int Height = 480;

    public static Mat CreateSample(VisionSettings settings, double objectWidthMm, double objectHeightMm, bool empty = false, double offsetXMm = 0, int seed = 42)
    {
        var mat = new Mat(Height, Width, MatType.CV_8UC3, new Scalar(16, 16, 16));

        if (empty)
        {
            // A few dim specks only; should be rejected as "no object".
            Cv2.Rectangle(mat, new Rect(80, 360, 14, 10), new Scalar(90, 90, 90), -1);
            Cv2.Rectangle(mat, new Rect(540, 90, 12, 9), new Scalar(80, 80, 80), -1);
            return mat;
        }

        var pxPerMm = settings.PixelsPerMm;
        var widthPx = Math.Max(1, (int)Math.Round(objectWidthMm * pxPerMm));
        var heightPx = Math.Max(1, (int)Math.Round(objectHeightMm * pxPerMm));
        var centerX = Width / 2 + (int)Math.Round(offsetXMm * pxPerMm);
        var centerY = Height / 2 + 8;

        var rect = new Rect(centerX - widthPx / 2, centerY - heightPx / 2, widthPx, heightPx);
        Cv2.Rectangle(mat, rect, new Scalar(235, 235, 235), -1);

        // Slight illumination gradient inside the part to make the sample less synthetic.
        var gradient = mat.Clone();
        for (var y = rect.Top; y < rect.Bottom; y++)
        {
            var factor = 0.88 + 0.12 * (y - rect.Top) / Math.Max(1, rect.Height);
            Cv2.Rectangle(gradient, new Rect(rect.Left, y, rect.Width, 1), new Scalar(235 * factor, 235 * factor, 235 * factor), -1);
        }
        gradient.CopyTo(mat);
        gradient.Dispose();

        // Deterministic sensor noise (tiny dark/bright specks that must not confuse contour detection).
        var rng = new Random(seed);
        for (var i = 0; i < 120; i++)
        {
            var x = rng.Next(0, Width);
            var y = rng.Next(0, Height);
            var level = rng.Next(0, 60);
            mat.Set(y, x, new Vec3b((byte)level, (byte)level, (byte)level));
        }

        return mat;
    }

    public static string[] SaveSamples(string directory, VisionSettings settings)
    {
        Directory.CreateDirectory(directory);

        var okPath = Path.Combine(directory, "sample-ok.png");
        using (var ok = CreateSample(settings, settings.StandardWidthMm, 18.0, offsetXMm: -1.5))
        {
            Cv2.ImWrite(okPath, ok);
        }

        var ngPath = Path.Combine(directory, "sample-ng.png");
        using (var ng = CreateSample(settings, settings.StandardWidthMm + Math.Max(0.35, settings.ToleranceMm * 3), 18.0, offsetXMm: 1.0))
        {
            Cv2.ImWrite(ngPath, ng);
        }

        var emptyPath = Path.Combine(directory, "sample-empty.png");
        using (var empty = CreateSample(settings, 0, 0, empty: true))
        {
            Cv2.ImWrite(emptyPath, empty);
        }

        return new[] { okPath, ngPath, emptyPath };
    }
}
