using DeviceVision.Vision.Core;
using DeviceVision.Vision.Core.Onnx;
using OpenCvSharp;
using Xunit;

namespace DeviceVision.Tests;

public sealed class VisionTests
{
    private static readonly VisionSettings Settings = new()
    {
        PixelsPerMm = 10.0,
        StandardWidthMm = 30.0,
        ToleranceMm = 0.10,
        MinObjectAreaPx = 500,
        BlurKernel = 3
    };

    private readonly VisionInspector _inspector = new();

    [Fact]
    public void Ok_Sample_Is_Judged_Ok_And_Produces_Annotated_Image()
    {
        using var sample = SampleImageGenerator.CreateSample(Settings, 30.0, 18.0, offsetXMm: -1.5);
        using var outcome = _inspector.Inspect(sample, Settings);

        Assert.True(outcome.Ok, outcome.Summary);
        Assert.Equal("OK", outcome.Result);
        Assert.Null(outcome.DefectType);
        Assert.InRange(outcome.MeasuredWidthMm, 29.9, 30.1);
        Assert.InRange(outcome.MeasuredHeightMm, 17.9, 18.1);
        Assert.NotNull(outcome.AnnotatedImage);
        Assert.False(outcome.AnnotatedImage!.Empty());

        var outputPath = Path.Combine(Path.GetTempPath(), $"dv-annotated-{Guid.NewGuid():N}.png");
        try
        {
            Assert.True(Cv2.ImWrite(outputPath, outcome.AnnotatedImage));
            Assert.True(new FileInfo(outputPath).Length > 0);
        }
        finally
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public void Oversized_Sample_Is_Judged_Ng_As_Too_Large()
    {
        using var sample = SampleImageGenerator.CreateSample(Settings, 30.4, 18.0, offsetXMm: 1.0);
        using var outcome = _inspector.Inspect(sample, Settings);

        Assert.False(outcome.Ok);
        Assert.Equal("NG", outcome.Result);
        Assert.NotNull(outcome.DefectType);
        Assert.Contains("偏大", outcome.DefectType);
        Assert.InRange(outcome.MeasuredWidthMm, 30.35, 30.45);
    }

    [Fact]
    public void Undersized_Sample_Is_Judged_Ng_As_Too_Small()
    {
        using var sample = SampleImageGenerator.CreateSample(Settings, 29.6, 18.0);
        using var outcome = _inspector.Inspect(sample, Settings);

        Assert.False(outcome.Ok);
        Assert.NotNull(outcome.DefectType);
        Assert.Contains("偏小", outcome.DefectType);
        Assert.InRange(outcome.MeasuredWidthMm, 29.55, 29.65);
    }

    [Fact]
    public void Empty_Sample_Is_Judged_Ng_As_No_Object()
    {
        using var sample = SampleImageGenerator.CreateSample(Settings, 0, 0, empty: true);
        using var outcome = _inspector.Inspect(sample, Settings);

        Assert.False(outcome.Ok);
        Assert.Equal("未检测到目标", outcome.DefectType);
        Assert.Equal(0, outcome.MeasuredWidthMm);
        Assert.NotNull(outcome.AnnotatedImage);
    }

    [Fact]
    public void Empty_Mat_Throws_ArgumentException()
    {
        using var empty = new Mat();
        Assert.Throws<ArgumentException>(() => _inspector.Inspect(empty, Settings));
    }

    [Fact]
    public void SaveSamples_Writes_Three_Images_That_Reload_Correctly()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"dv-samples-{Guid.NewGuid():N}");
        try
        {
            var paths = SampleImageGenerator.SaveSamples(directory, Settings);
            Assert.Equal(3, paths.Length);
            Assert.All(paths, path => Assert.True(File.Exists(path)));

            using var okImage = Cv2.ImRead(paths[0], ImreadModes.Color);
            using var outcome = _inspector.Inspect(okImage, Settings);
            Assert.True(outcome.Ok, outcome.Summary);

            using var ngImage = Cv2.ImRead(paths[1], ImreadModes.Color);
            using var ngOutcome = _inspector.Inspect(ngImage, Settings);
            Assert.False(ngOutcome.Ok);

            using var emptyImage = Cv2.ImRead(paths[2], ImreadModes.Color);
            using var emptyOutcome = _inspector.Inspect(emptyImage, Settings);
            Assert.False(emptyOutcome.Ok);
            Assert.Equal("未检测到目标", emptyOutcome.DefectType);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void OnnxModelInspector_Without_Model_Is_Unavailable_And_Returns_Null()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"dv-onnx-{Guid.NewGuid():N}");
        using var inspector = new OnnxModelInspector(new OnnxModelOptions { ModelPath = "missing.onnx" }, directory);

        Assert.False(inspector.IsAvailable);
        Assert.Contains("未配置", inspector.Status);
        Assert.Null(inspector.Predict(Path.Combine(directory, "sample-ok.png")));
    }
}
