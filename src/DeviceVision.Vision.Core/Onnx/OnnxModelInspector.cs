using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace DeviceVision.Vision.Core.Onnx;

/// <summary>
/// Loads an ONNX classification-style model and returns the top class + confidence.
/// This adapter is intentionally small: it expects a single input tensor (1x3xHxW) and a
/// 1xN logits/probabilities output or a single sigmoid score. If the model file is missing,
/// IsAvailable is false and the traditional vision flow continues unaffected.
/// </summary>
public sealed class OnnxModelInspector : IModelInspector
{
    private readonly OnnxModelOptions _options;
    private readonly InferenceSession? _session;
    private readonly string _inputName = string.Empty;

    public bool IsAvailable => _session is not null;
    public string Status { get; }

    public OnnxModelInspector(OnnxModelOptions options, string baseDirectory)
    {
        _options = options;
        var path = Path.IsPathRooted(options.ModelPath)
            ? options.ModelPath
            : Path.Combine(baseDirectory, options.ModelPath);

        if (!File.Exists(path))
        {
            Status = $"未配置模型（{options.ModelPath} 不存在，跳过深度学习推理）";
            return;
        }

        try
        {
            _session = new InferenceSession(path);
            _inputName = _session.InputMetadata.Keys.First();
            Status = $"模型已加载：{Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            _session = null;
            Status = $"模型加载失败：{ex.Message}";
        }
    }

    public ModelPrediction? Predict(string imagePath)
    {
        if (_session is null || !File.Exists(imagePath)) return null;

        try
        {
            using var source = Cv2.ImRead(imagePath, ImreadModes.Color);
            if (source.Empty()) return null;

            using var resized = new Mat();
            Cv2.Resize(source, resized, new Size(_options.InputWidth, _options.InputHeight));
            using var rgb = new Mat();
            Cv2.CvtColor(resized, rgb, ColorConversionCodes.BGR2RGB);

            var tensor = new DenseTensor<float>(new[] { 1, 3, _options.InputHeight, _options.InputWidth });
            for (var y = 0; y < _options.InputHeight; y++)
            {
                for (var x = 0; x < _options.InputWidth; x++)
                {
                    var pixel = rgb.At<Vec3b>(y, x);
                    tensor[0, 0, y, x] = pixel.Item0 / 255f;
                    tensor[0, 1, y, x] = pixel.Item1 / 255f;
                    tensor[0, 2, y, x] = pixel.Item2 / 255f;
                }
            }

            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor(_inputName, tensor) };
            using var results = _session.Run(inputs);
            var raw = results.FirstOrDefault()?.AsEnumerable<float>().ToArray();
            if (raw is null || raw.Length == 0) return null;

            if (raw.Length == 1)
            {
                var probability = Sigmoid(raw[0]);
                var label = _options.Labels.Length > 0
                    ? _options.Labels[0]
                    : (probability >= 0.5 ? "NG" : "OK");
                return new ModelPrediction(label, Math.Round(probability, 4), Array.Empty<ModelBox>());
            }

            var sum = raw.Sum();
            var looksLikeProbabilities = sum > 0.99 && sum < 1.01 && raw.All(v => v >= 0 && v <= 1);
            var probabilities = looksLikeProbabilities ? raw : Softmax(raw);

            var bestIndex = 0;
            var bestScore = probabilities[0];
            for (var i = 1; i < probabilities.Length; i++)
            {
                if (probabilities[i] > bestScore)
                {
                    bestScore = probabilities[i];
                    bestIndex = i;
                }
            }

            var classLabel = bestIndex < _options.Labels.Length ? _options.Labels[bestIndex] : bestIndex.ToString();
            return new ModelPrediction(classLabel, Math.Round(bestScore, 4), Array.Empty<ModelBox>());
        }
        catch
        {
            return null;
        }
    }

    public void Dispose() => _session?.Dispose();

    private static double Sigmoid(float value) => 1.0 / (1.0 + Math.Exp(-value));

    private static float[] Softmax(float[] logits)
    {
        var max = logits.Max();
        var exp = logits.Select(v => Math.Exp(v - max)).ToArray();
        var sum = exp.Sum();
        return exp.Select(v => (float)(v / sum)).ToArray();
    }
}
