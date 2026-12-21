using System.IO;
using System.Text.Json;

namespace DeviceVision.Vision.App;

public sealed class VisionAppSettings
{
    public VisionSection Vision { get; set; } = new();
    public ApiSection Api { get; set; } = new();
    public PlcSection Plc { get; set; } = new();
    public OnnxSection Onnx { get; set; } = new();
    public string SamplesDirectory { get; set; } = "samples";
    public string PendingUploadFile { get; set; } = "data/pending-inspections.json";

    public sealed class VisionSection
    {
        public double PixelsPerMm { get; set; } = 10.0;
        public double StandardWidthMm { get; set; } = 30.0;
        public double ToleranceMm { get; set; } = 0.10;
        public double MinObjectAreaPx { get; set; } = 500;
        public int BlurKernel { get; set; } = 3;
    }

    public sealed class ApiSection
    {
        public string BaseUrl { get; set; } = "http://localhost:5080";
        public string UserName { get; set; } = "operator";
        public string Password { get; set; } = "Operator@12345";
    }

    public sealed class PlcSection
    {
        public string Mode { get; set; } = "Simulated";
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 502;
        public byte UnitId { get; set; } = 1;
        public int ResultRegister { get; set; } = 0;
        public int ValueRegister { get; set; } = 1;
        public double ValueScale { get; set; } = 100.0;
        public int TimeoutMilliseconds { get; set; } = 1500;
    }

    public sealed class OnnxSection
    {
        public string ModelPath { get; set; } = "models/defect.onnx";
        public int InputWidth { get; set; } = 224;
        public int InputHeight { get; set; } = 224;
        public string[] Labels { get; set; } = Array.Empty<string>();
    }

    public static VisionAppSettings Load(string baseDirectory)
    {
        var path = Path.Combine(baseDirectory, "appsettings.json");
        if (!File.Exists(path)) return new VisionAppSettings();

        try
        {
            var json = File.ReadAllText(path);
            var settings = JsonSerializer.Deserialize<VisionAppSettings>(
                json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return settings ?? new VisionAppSettings();
        }
        catch
        {
            return new VisionAppSettings();
        }
    }

    public string ResolvePath(string baseDirectory, string pathOrRelative) =>
        Path.IsPathRooted(pathOrRelative) ? pathOrRelative : Path.Combine(baseDirectory, pathOrRelative);
}
