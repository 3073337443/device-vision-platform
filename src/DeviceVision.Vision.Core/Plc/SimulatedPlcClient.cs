namespace DeviceVision.Vision.Core.Plc;

/// <summary>
/// In-memory PLC simulator used when no real PLC is connected. Keeps a short history so the UI
/// and tests can verify what would have been written to the holding registers.
/// </summary>
public sealed class SimulatedPlcClient : IPlcClient
{
    private readonly object _gate = new();
    private readonly List<PlcWriteResult> _history = new();

    public string Name => "模拟 PLC（内存寄存器）";
    public bool IsSimulated => true;

    public IReadOnlyList<PlcWriteResult> History
    {
        get
        {
            lock (_gate) return _history.ToList();
        }
    }

    public Task<PlcWriteResult> WriteResultAsync(bool ok, double measuredWidthMm, CancellationToken ct = default)
    {
        var scaled = (int)Math.Round(measuredWidthMm * 100);
        var result = new PlcWriteResult(
            true,
            $"模拟 PLC 已接收：{(ok ? "OK" : "NG")}（寄存器[0]={(ok ? 1 : 0)}，寄存器[1]={scaled}）",
            true);

        lock (_gate)
        {
            _history.Add(result);
            if (_history.Count > 100) _history.RemoveAt(0);
        }

        return Task.FromResult(result);
    }
}
