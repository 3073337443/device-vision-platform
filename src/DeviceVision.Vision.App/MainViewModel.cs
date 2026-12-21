using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeviceVision.Vision.Core;
using DeviceVision.Vision.Core.Api;
using DeviceVision.Vision.Core.Onnx;
using DeviceVision.Vision.Core.Plc;
using Microsoft.Win32;
using OpenCvSharp;

namespace DeviceVision.Vision.App;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly string _baseDirectory = AppContext.BaseDirectory;
    private readonly VisionAppSettings _settings;
    private readonly VisionSettings _visionSettings;
    private readonly VisionInspector _inspector = new();
    private readonly OnnxModelInspector _modelInspector;
    private readonly InspectionApiClient _apiClient;
    private readonly PendingUploadQueue _pendingQueue;
    private readonly SimulatedPlcClient _simulatedPlc = new();
    private readonly HttpClient _httpClient;

    private InspectionOutcome? _lastOutcome;
    private BitmapSource? _originalBitmap;
    private BitmapSource? _annotatedBitmap;
    private string? _currentImagePath;
    private string? _token;

    private BitmapSource? _displayImage;
    private bool _showResult;
    private string _resultText = "待检测";
    private Brush _resultBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
    private string _summaryText = "请打开一张图片，或点击「生成样例图」后运行检测。";
    private string _measuredText = "-";
    private string _heightText = "-";
    private string _standardText = "-";
    private string _defectText = "-";
    private string _durationText = "-";
    private string _modelText = "-";
    private string _imagePathText = "尚未选择图片";
    private string _station = "视觉工位-A";
    private string _productCode = "PRD-1001";
    private string _batchNo = string.Empty;
    private string _uploadStatus = "尚未上传";
    private string _pendingText = "待上传队列：0 条";
    private string _plcStatus = "尚未发送";
    private string _statusMessage = "就绪";
    private string _apiStatus = string.Empty;
    private bool _useSimulatedPlc;
    private bool _autoSendPlc = true;

    public MainViewModel()
    {
        _settings = VisionAppSettings.Load(_baseDirectory);
        _visionSettings = new VisionSettings
        {
            PixelsPerMm = _settings.Vision.PixelsPerMm,
            StandardWidthMm = _settings.Vision.StandardWidthMm,
            ToleranceMm = _settings.Vision.ToleranceMm,
            MinObjectAreaPx = _settings.Vision.MinObjectAreaPx,
            BlurKernel = _settings.Vision.BlurKernel
        };

        _modelInspector = new OnnxModelInspector(
            new OnnxModelOptions
            {
                ModelPath = _settings.Onnx.ModelPath,
                InputWidth = _settings.Onnx.InputWidth,
                InputHeight = _settings.Onnx.InputHeight,
                Labels = _settings.Onnx.Labels
            },
            _baseDirectory);

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(_settings.Api.BaseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(8)
        };
        _apiClient = new InspectionApiClient(_httpClient);
        _pendingQueue = new PendingUploadQueue(_settings.ResolvePath(_baseDirectory, _settings.PendingUploadFile));

        _useSimulatedPlc = !_settings.Plc.Mode.Equals("ModbusTcp", StringComparison.OrdinalIgnoreCase);
        _batchNo = DateTime.Now.ToString("yyyyMMdd");

        OpenImageCommand = new AsyncRelayCommand(OpenImageAsync);
        GenerateSamplesCommand = new AsyncRelayCommand(GenerateSamplesAsync);
        InspectCommand = new AsyncRelayCommand(InspectAsync);
        UploadCommand = new AsyncRelayCommand(UploadAsync);
        SendPlcCommand = new AsyncRelayCommand(SendPlcAsync);

        ModelText = _modelInspector.Status;
        ApiStatus = $"API：{_settings.Api.BaseUrl}（未登录）";
        RefreshPendingText();
        InitializeSamples();
    }

    public ObservableCollection<string> Records { get; } = new();

    public AsyncRelayCommand OpenImageCommand { get; }
    public AsyncRelayCommand GenerateSamplesCommand { get; }
    public AsyncRelayCommand InspectCommand { get; }
    public AsyncRelayCommand UploadCommand { get; }
    public AsyncRelayCommand SendPlcCommand { get; }

    public BitmapSource? DisplayImage
    {
        get => _displayImage;
        private set { _displayImage = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasImage)); }
    }

    public bool HasImage => _displayImage is not null;

    public bool ShowResult
    {
        get => _showResult;
        set
        {
            if (_showResult == value) return;
            _showResult = value;
            OnPropertyChanged();
            UpdateDisplayedImage();
        }
    }

    public string ResultText { get => _resultText; private set { _resultText = value; OnPropertyChanged(); } }
    public Brush ResultBrush { get => _resultBrush; private set { _resultBrush = value; OnPropertyChanged(); } }
    public string SummaryText { get => _summaryText; private set { _summaryText = value; OnPropertyChanged(); } }
    public string MeasuredText { get => _measuredText; private set { _measuredText = value; OnPropertyChanged(); } }
    public string HeightText { get => _heightText; private set { _heightText = value; OnPropertyChanged(); } }
    public string StandardText { get => _standardText; private set { _standardText = value; OnPropertyChanged(); } }
    public string DefectText { get => _defectText; private set { _defectText = value; OnPropertyChanged(); } }
    public string DurationText { get => _durationText; private set { _durationText = value; OnPropertyChanged(); } }
    public string ModelText { get => _modelText; private set { _modelText = value; OnPropertyChanged(); } }
    public string ImagePathText { get => _imagePathText; private set { _imagePathText = value; OnPropertyChanged(); } }
    public string Station { get => _station; set { _station = value; OnPropertyChanged(); } }
    public string ProductCode { get => _productCode; set { _productCode = value; OnPropertyChanged(); } }
    public string BatchNo { get => _batchNo; set { _batchNo = value; OnPropertyChanged(); } }
    public string UploadStatus { get => _uploadStatus; private set { _uploadStatus = value; OnPropertyChanged(); } }
    public string PendingText { get => _pendingText; private set { _pendingText = value; OnPropertyChanged(); } }
    public string PlcStatus { get => _plcStatus; private set { _plcStatus = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public string ApiStatus { get => _apiStatus; private set { _apiStatus = value; OnPropertyChanged(); } }

    public bool UseSimulatedPlc
    {
        get => _useSimulatedPlc;
        set { _useSimulatedPlc = value; OnPropertyChanged(); }
    }

    public bool AutoSendPlc
    {
        get => _autoSendPlc;
        set { _autoSendPlc = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private string SamplesDirectory => _settings.ResolvePath(_baseDirectory, _settings.SamplesDirectory);

    private void InitializeSamples()
    {
        try
        {
            var okSample = Path.Combine(SamplesDirectory, "sample-ok.png");
            if (!File.Exists(okSample))
            {
                SampleImageGenerator.SaveSamples(SamplesDirectory, _visionSettings);
            }
            if (File.Exists(okSample))
            {
                LoadImage(okSample);
                StatusMessage = "已加载样例图；点击「运行检测」体验 OK/NG 判定，或「打开图片」选择自己的图片。";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"初始化样例图失败：{ex.Message}";
        }
    }

    private async Task OpenImageAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择检测图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|所有文件|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        LoadImage(dialog.FileName);
        await Task.CompletedTask;
    }

    private void LoadImage(string path)
    {
        using var mat = Cv2.ImRead(path, ImreadModes.Color);
        if (mat.Empty())
        {
            StatusMessage = $"无法读取图片：{path}";
            return;
        }

        _currentImagePath = path;
        _originalBitmap = ToBitmapSource(mat);
        _annotatedBitmap = null;
        ShowResult = false;
        ImagePathText = path;
        ResetOutcome();
        UpdateDisplayedImage();
        StatusMessage = $"已加载图片：{Path.GetFileName(path)}";
    }

    private void ResetOutcome()
    {
        _lastOutcome?.Dispose();
        _lastOutcome = null;
        ResultText = "待检测";
        ResultBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
        SummaryText = "点击「运行检测」开始检测。";
        MeasuredText = "-";
        HeightText = "-";
        StandardText = "-";
        DefectText = "-";
        DurationText = "-";
        ModelText = _modelInspector.Status;
    }

    private async Task GenerateSamplesAsync()
    {
        var paths = SampleImageGenerator.SaveSamples(SamplesDirectory, _visionSettings);
        var okPath = paths.FirstOrDefault();
        if (okPath is not null) LoadImage(okPath);
        StatusMessage = $"已生成样例图：{string.Join("、", paths.Select(Path.GetFileName))}";
        await Task.CompletedTask;
    }

    private async Task InspectAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentImagePath))
        {
            StatusMessage = "请先打开图片或生成样例图。";
            return;
        }

        using var mat = Cv2.ImRead(_currentImagePath, ImreadModes.Color);
        if (mat.Empty())
        {
            StatusMessage = "当前图片无法读取，请重新选择。";
            return;
        }

        var outcome = _inspector.Inspect(mat, _visionSettings);

        if (_modelInspector.IsAvailable)
        {
            var prediction = _modelInspector.Predict(_currentImagePath);
            if (prediction is not null)
            {
                outcome.ModelLabel = prediction.Label;
                outcome.ModelConfidence = prediction.Confidence;
            }
        }

        _lastOutcome?.Dispose();
        _lastOutcome = outcome;

        _annotatedBitmap = outcome.AnnotatedImage is not null ? ToBitmapSource(outcome.AnnotatedImage) : null;
        ShowResult = _annotatedBitmap is not null;

        ResultText = outcome.Result;
        ResultBrush = outcome.Ok
            ? new SolidColorBrush(Color.FromRgb(21, 128, 61))
            : new SolidColorBrush(Color.FromRgb(185, 28, 28));
        SummaryText = outcome.Summary;
        MeasuredText = $"{outcome.MeasuredWidthMm:0.###} mm";
        HeightText = $"{outcome.MeasuredHeightMm:0.###} mm";
        StandardText = $"{outcome.StandardWidthMm:0.###} ± {outcome.ToleranceMm:0.###} mm";
        DefectText = outcome.DefectType ?? "无";
        DurationText = $"{outcome.DurationMs} ms（轮廓面积 {outcome.ContourAreaPx} px）";
        ModelText = outcome.ModelLabel is not null
            ? $"深度学习模型：{outcome.ModelLabel}（置信度 {outcome.ModelConfidence:P1}）"
            : _modelInspector.Status;

        Records.Insert(0, $"{DateTime.Now:HH:mm:ss}  {outcome.Result,-2}  W={outcome.MeasuredWidthMm:0.###}mm  {outcome.DefectType ?? "合格"}");
        while (Records.Count > 30) Records.RemoveAt(Records.Count - 1);

        StatusMessage = $"检测完成：{outcome.Result}，耗时 {outcome.DurationMs} ms。";

        if (AutoSendPlc)
        {
            await SendPlcCoreAsync();
        }
    }

    private async Task SendPlcAsync()
    {
        await SendPlcCoreAsync();
    }

    private async Task SendPlcCoreAsync()
    {
        if (_lastOutcome is null)
        {
            StatusMessage = "请先运行检测，再发送结果到 PLC。";
            return;
        }

        IPlcClient client = UseSimulatedPlc
            ? _simulatedPlc
            : new ModbusTcpPlcClient(new ModbusPlcOptions
            {
                Host = _settings.Plc.Host,
                Port = _settings.Plc.Port,
                UnitId = _settings.Plc.UnitId,
                ResultRegister = _settings.Plc.ResultRegister,
                ValueRegister = _settings.Plc.ValueRegister,
                ValueScale = _settings.Plc.ValueScale,
                TimeoutMilliseconds = _settings.Plc.TimeoutMilliseconds
            });

        var result = await client.WriteResultAsync(_lastOutcome.Ok, _lastOutcome.MeasuredWidthMm);
        PlcStatus = $"[{DateTime.Now:HH:mm:ss}] {result.Message}";
        StatusMessage = result.Success ? "检测结果已发送到 PLC。" : "PLC 发送失败，请检查连接配置。";
    }

    private async Task UploadAsync()
    {
        if (_lastOutcome is null)
        {
            StatusMessage = "请先运行检测，再上传结果。";
            return;
        }

        var outcome = _lastOutcome;
        var request = new InspectionUploadRequest
        {
            Station = string.IsNullOrWhiteSpace(Station) ? "视觉工位-A" : Station.Trim(),
            ProductCode = string.IsNullOrWhiteSpace(ProductCode) ? null : ProductCode.Trim(),
            BatchNo = string.IsNullOrWhiteSpace(BatchNo) ? null : BatchNo.Trim(),
            Result = outcome.Result,
            DefectType = outcome.DefectType,
            Confidence = outcome.ModelConfidence,
            MeasuredWidthMm = outcome.MeasuredWidthMm,
            MeasuredHeightMm = outcome.MeasuredHeightMm,
            StandardWidthMm = outcome.StandardWidthMm,
            ToleranceMm = outcome.ToleranceMm,
            DurationMs = outcome.DurationMs,
            ImagePath = _currentImagePath,
            Source = "Vision",
            Notes = outcome.Summary,
            InspectedAtUtc = DateTime.UtcNow
        };

        try
        {
            var result = await UploadWithReloginAsync(request);
            if (result.Success)
            {
                UploadStatus = $"[{DateTime.Now:HH:mm:ss}] 已上传：记录 #{result.Id}";
                StatusMessage = $"检测结果已上传到平台（记录 #{result.Id}）。";
                await FlushPendingAsync();
            }
            else if (result.Retryable)
            {
                await _pendingQueue.EnqueueAsync(request);
                UploadStatus = $"[{DateTime.Now:HH:mm:ss}] 网络或服务不可用，已加入待上传队列：{result.Message}";
                StatusMessage = "上传失败：结果已暂存本地，下次上传时自动重试。";
            }
            else
            {
                UploadStatus = $"[{DateTime.Now:HH:mm:ss}] 上传失败：{result.Message}";
                StatusMessage = "上传失败，请检查填写内容或登录配置。";
            }
        }
        catch (VisionApiException ex)
        {
            UploadStatus = $"[{DateTime.Now:HH:mm:ss}] 登录失败：{ex.Message}";
            StatusMessage = "无法登录平台，请检查 API 地址和账号配置（appsettings.json）。";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            await _pendingQueue.EnqueueAsync(request);
            UploadStatus = $"[{DateTime.Now:HH:mm:ss}] 网络不可用，已加入待上传队列：{ex.Message}";
            StatusMessage = "网络不可用：结果已暂存本地，稍后重试。";
        }
        finally
        {
            RefreshPendingText();
        }
    }

    private async Task<UploadResult> UploadWithReloginAsync(InspectionUploadRequest request)
    {
        await EnsureLoginAsync();
        var result = await _apiClient.UploadInspectionAsync(_token!, request);
        if (result.StatusCode == 401)
        {
            _token = null;
            await EnsureLoginAsync();
            result = await _apiClient.UploadInspectionAsync(_token!, request);
        }
        return result;
    }

    private async Task EnsureLoginAsync()
    {
        if (!string.IsNullOrEmpty(_token)) return;
        var login = await _apiClient.LoginAsync(_settings.Api.UserName, _settings.Api.Password);
        _token = login.Token;
        ApiStatus = $"API：{_settings.Api.BaseUrl} · 已登录 {login.DisplayName}（{login.Role}）";
    }

    private async Task FlushPendingAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            var items = await _pendingQueue.PeekAsync(1);
            if (items.Count == 0) break;

            UploadResult result;
            try
            {
                result = await UploadWithReloginAsync(items[0]);
            }
            catch (VisionApiException)
            {
                break;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                break;
            }

            if (!result.Success) break;
            await _pendingQueue.RemoveFirstAsync(1);
        }
    }

    private void RefreshPendingText()
    {
        PendingText = $"待上传队列：{_pendingQueue.Count} 条";
    }

    private void UpdateDisplayedImage()
    {
        DisplayImage = ShowResult && _annotatedBitmap is not null ? _annotatedBitmap : _originalBitmap;
    }

    private static BitmapSource ToBitmapSource(Mat source)
    {
        using var bgr = new Mat();
        switch (source.Channels())
        {
            case 1:
                Cv2.CvtColor(source, bgr, ColorConversionCodes.GRAY2BGR);
                break;
            case 4:
                Cv2.CvtColor(source, bgr, ColorConversionCodes.BGRA2BGR);
                break;
            default:
                source.CopyTo(bgr);
                break;
        }

        using var continuous = bgr.Clone();
        var stride = (int)continuous.Step();
        var bufferSize = stride * continuous.Height;
        var bitmap = BitmapSource.Create(
            continuous.Width,
            continuous.Height,
            96,
            96,
            PixelFormats.Bgr24,
            null,
            continuous.Data,
            bufferSize,
            stride);
        bitmap.Freeze();
        return bitmap;
    }
}
