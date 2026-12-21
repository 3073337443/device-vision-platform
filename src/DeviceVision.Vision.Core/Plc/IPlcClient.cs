namespace DeviceVision.Vision.Core.Plc;

public sealed record PlcWriteResult(bool Success, string Message, bool Simulated);

/// <summary>Writes the inspection verdict to a PLC. Implementations: simulated (demo) and Modbus TCP.</summary>
public interface IPlcClient
{
    string Name { get; }
    bool IsSimulated { get; }
    Task<PlcWriteResult> WriteResultAsync(bool ok, double measuredWidthMm, CancellationToken ct = default);
}

public sealed class ModbusPlcOptions
{
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 502;
    public byte UnitId { get; set; } = 1;

    /// <summary>Zero-based holding register address that receives 1 (OK) or 0 (NG).</summary>
    public int ResultRegister { get; set; } = 0;

    /// <summary>Zero-based holding register address that receives measured width * ValueScale.</summary>
    public int ValueRegister { get; set; } = 1;

    /// <summary>Scale applied to the measured width before writing (e.g. 100 => 0.01 mm resolution).</summary>
    public double ValueScale { get; set; } = 100.0;

    public int TimeoutMilliseconds { get; set; } = 1500;
}
