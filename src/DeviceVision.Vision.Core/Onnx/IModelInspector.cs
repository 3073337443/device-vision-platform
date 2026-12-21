namespace DeviceVision.Vision.Core.Onnx;

public sealed record ModelBox(float X, float Y, float Width, float Height, string Label, double Confidence);

public sealed record ModelPrediction(string Label, double Confidence, IReadOnlyList<ModelBox> Boxes);

/// <summary>Optional deep-learning model adapter. The workstation works without a model.</summary>
public interface IModelInspector : IDisposable
{
    bool IsAvailable { get; }
    string Status { get; }
    ModelPrediction? Predict(string imagePath);
}

public sealed class OnnxModelOptions
{
    public string ModelPath { get; set; } = "models/defect.onnx";
    public int InputWidth { get; set; } = 224;
    public int InputHeight { get; set; } = 224;

    /// <summary>Class labels in model output order. For a single sigmoid output, the first label is the positive class.</summary>
    public string[] Labels { get; set; } = Array.Empty<string>();
}
