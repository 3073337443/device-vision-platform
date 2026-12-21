using OpenCvSharp;

namespace DeviceVision.Vision.Core;

public sealed class VisionSettings
{
    /// <summary>Camera / image calibration factor: pixels per millimetre.</summary>
    public double PixelsPerMm { get; set; } = 10.0;

    /// <summary>Nominal part width in millimetres.</summary>
    public double StandardWidthMm { get; set; } = 30.0;

    /// <summary>Allowed absolute deviation from the nominal width.</summary>
    public double ToleranceMm { get; set; } = 0.10;

    /// <summary>Contours smaller than this area (pixels) are treated as noise / no object.</summary>
    public double MinObjectAreaPx { get; set; } = 500;

    /// <summary>Gaussian blur kernel size (odd, >= 3).</summary>
    public int BlurKernel { get; set; } = 3;
}

public sealed class InspectionOutcome : IDisposable
{
    public bool Ok { get; init; }
    public string Result => Ok ? "OK" : "NG";
    public string? DefectType { get; init; }
    public double MeasuredWidthMm { get; init; }
    public double MeasuredHeightMm { get; init; }
    public double StandardWidthMm { get; init; }
    public double ToleranceMm { get; init; }
    public int DurationMs { get; init; }
    public int ContourAreaPx { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string? ModelLabel { get; set; }
    public double? ModelConfidence { get; set; }
    public Mat? AnnotatedImage { get; init; }

    public void Dispose() => AnnotatedImage?.Dispose();
}
