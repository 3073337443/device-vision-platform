using System.Diagnostics;
using OpenCvSharp;

namespace DeviceVision.Vision.Core;

/// <summary>
/// Traditional machine-vision inspector: thresholds the brightest object, measures its
/// minimum-area bounding rectangle and judges OK/NG against the configured tolerance.
/// Assumes a dark background with a bright, roughly rectangular part (standard backlight setup).
/// </summary>
public sealed class VisionInspector
{
    public InspectionOutcome Inspect(Mat source, VisionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(settings);

        if (source.Empty())
        {
            throw new ArgumentException("图像为空。", nameof(source));
        }

        if (settings.PixelsPerMm <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "PixelsPerMm 必须大于 0。");
        }

        var stopwatch = Stopwatch.StartNew();

        using var gray = ToGray(source);
        using var blurred = new Mat();
        var kernel = settings.BlurKernel >= 3 && settings.BlurKernel % 2 == 1 ? settings.BlurKernel : 3;
        Cv2.GaussianBlur(gray, blurred, new Size(kernel, kernel), 0);

        using var binary = new Mat();
        Cv2.Threshold(blurred, binary, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);

        using var morphKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 3));
        Cv2.MorphologyEx(binary, binary, MorphTypes.Open, morphKernel);

        Cv2.FindContours(binary, out Point[][] contours, out _, RetrievalModes.External, ContourApproximationModes.ApproxSimple);

        Point[]? largest = null;
        var largestArea = 0d;
        foreach (var contour in contours)
        {
            var area = Cv2.ContourArea(contour);
            if (area > largestArea)
            {
                largestArea = area;
                largest = contour;
            }
        }

        var annotated = PrepareAnnotated(source);
        stopwatch.Stop();

        if (largest is null || largestArea < settings.MinObjectAreaPx)
        {
            var elapsedNoObject = (int)stopwatch.ElapsedMilliseconds;
            DrawOverlay(annotated, null, false, "NG", $"No object detected (area={largestArea:0} px)", elapsedNoObject);
            return new InspectionOutcome
            {
                Ok = false,
                DefectType = "未检测到目标",
                MeasuredWidthMm = 0,
                MeasuredHeightMm = 0,
                StandardWidthMm = settings.StandardWidthMm,
                ToleranceMm = settings.ToleranceMm,
                DurationMs = elapsedNoObject,
                ContourAreaPx = (int)Math.Round(largestArea),
                Summary = "未检测到有效目标",
                AnnotatedImage = annotated
            };
        }

        var rect = Cv2.MinAreaRect(largest);
        // Contour points sit on pixel centres, so the extent is one pixel smaller than the physical
        // edge-to-edge size. Add one pixel to compensate for the pixel-centre convention.
        var widthPx = Math.Max(rect.Size.Width, rect.Size.Height) + 1.0;
        var heightPx = Math.Min(rect.Size.Width, rect.Size.Height) + 1.0;
        var widthMm = Math.Round(widthPx / settings.PixelsPerMm, 3);
        var heightMm = Math.Round(heightPx / settings.PixelsPerMm, 3);

        var delta = widthMm - settings.StandardWidthMm;
        var ok = Math.Abs(delta) <= settings.ToleranceMm + 1e-9;
        string? defectType = null;
        if (!ok)
        {
            defectType = delta > 0 ? "尺寸超差（偏大）" : "尺寸超差（偏小）";
        }

        stopwatch.Stop();
        var elapsed = (int)stopwatch.ElapsedMilliseconds;
        DrawOverlay(annotated, rect, ok, ok ? "OK" : "NG", $"W={widthMm:0.###}mm  H={heightMm:0.###}mm", elapsed);

        var summary = ok
            ? $"尺寸合格：实测 {widthMm:0.###} mm，标准 {settings.StandardWidthMm:0.###} ± {settings.ToleranceMm:0.###} mm"
            : $"{defectType}：实测 {widthMm:0.###} mm，标准 {settings.StandardWidthMm:0.###} ± {settings.ToleranceMm:0.###} mm";

        return new InspectionOutcome
        {
            Ok = ok,
            DefectType = defectType,
            MeasuredWidthMm = widthMm,
            MeasuredHeightMm = heightMm,
            StandardWidthMm = settings.StandardWidthMm,
            ToleranceMm = settings.ToleranceMm,
            DurationMs = elapsed,
            ContourAreaPx = (int)Math.Round(largestArea),
            Summary = summary,
            AnnotatedImage = annotated
        };
    }

    private static Mat ToGray(Mat source)
    {
        var gray = new Mat();
        switch (source.Channels())
        {
            case 1:
                source.CopyTo(gray);
                break;
            case 3:
                Cv2.CvtColor(source, gray, ColorConversionCodes.BGR2GRAY);
                break;
            case 4:
                Cv2.CvtColor(source, gray, ColorConversionCodes.BGRA2GRAY);
                break;
            default:
                gray.Dispose();
                throw new NotSupportedException($"不支持的图像通道数：{source.Channels()}");
        }
        return gray;
    }

    private static Mat PrepareAnnotated(Mat source)
    {
        var output = new Mat();
        switch (source.Channels())
        {
            case 1:
                Cv2.CvtColor(source, output, ColorConversionCodes.GRAY2BGR);
                break;
            case 4:
                Cv2.CvtColor(source, output, ColorConversionCodes.BGRA2BGR);
                break;
            default:
                source.CopyTo(output);
                break;
        }
        return output;
    }

    private static void DrawOverlay(Mat annotated, RotatedRect? rect, bool ok, string label, string info, long elapsedMs)
    {
        var color = ok ? new Scalar(0, 200, 0) : new Scalar(0, 0, 230);

        if (rect.HasValue)
        {
            var box = rect.Value.Points()
                .Select(p => new Point((int)Math.Round(p.X), (int)Math.Round(p.Y)))
                .ToArray();
            Cv2.Polylines(annotated, new[] { box }, true, color, 2, LineTypes.AntiAlias);
            var center = rect.Value.Center;
            Cv2.Circle(annotated, new Point((int)Math.Round(center.X), (int)Math.Round(center.Y)), 4, color, -1, LineTypes.AntiAlias);
        }

        var headerHeight = Math.Min(72, annotated.Height);
        Cv2.Rectangle(annotated, new Rect(0, 0, annotated.Width, headerHeight), new Scalar(24, 24, 24), -1);
        Cv2.PutText(annotated, label, new Point(14, 34), HersheyFonts.HersheySimplex, 1.0, color, 2, LineTypes.AntiAlias);
        Cv2.PutText(annotated, $"{info}  |  {elapsedMs} ms", new Point(90, 32), HersheyFonts.HersheySimplex, 0.55, new Scalar(230, 230, 230), 1, LineTypes.AntiAlias);
        Cv2.PutText(annotated, "Traditional vision: threshold -> contour -> minAreaRect", new Point(14, 58), HersheyFonts.HersheySimplex, 0.45, new Scalar(180, 180, 180), 1, LineTypes.AntiAlias);
    }
}
