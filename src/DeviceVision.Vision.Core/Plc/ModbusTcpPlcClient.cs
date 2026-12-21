using System.Buffers.Binary;
using System.Net.Sockets;

namespace DeviceVision.Vision.Core.Plc;

/// <summary>
/// Minimal Modbus TCP client implementing function code 06 (Write Single Register).
/// Two registers are written per inspection: result (1=OK, 0=NG) and scaled width.
/// </summary>
public sealed class ModbusTcpPlcClient : IPlcClient
{
    private readonly ModbusPlcOptions _options;
    private int _transactionCounter;

    public ModbusTcpPlcClient(ModbusPlcOptions options)
    {
        _options = options;
    }

    public string Name => $"Modbus TCP ({_options.Host}:{_options.Port})";
    public bool IsSimulated => false;

    public async Task<PlcWriteResult> WriteResultAsync(bool ok, double measuredWidthMm, CancellationToken ct = default)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(Math.Max(100, _options.TimeoutMilliseconds));

            using var client = new TcpClient();
            await client.ConnectAsync(_options.Host, _options.Port, timeoutCts.Token);
            await using var stream = client.GetStream();

            var resultRegister = ClampRegister(_options.ResultRegister);
            var valueRegister = ClampRegister(_options.ValueRegister);
            var resultValue = ok ? (ushort)1 : (ushort)0;
            var scaled = (ushort)Math.Clamp((int)Math.Round(measuredWidthMm * _options.ValueScale), 0, ushort.MaxValue);

            await WriteSingleRegisterAsync(stream, resultRegister, resultValue, timeoutCts.Token);
            await WriteSingleRegisterAsync(stream, valueRegister, scaled, timeoutCts.Token);

            return new PlcWriteResult(
                true,
                $"Modbus TCP 写入成功：{_options.Host}:{_options.Port} 寄存器[{resultRegister}]={resultValue}，寄存器[{valueRegister}]={scaled}",
                false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var message = ex is OperationCanceledException ? "连接或响应超时" : ex.Message;
            return new PlcWriteResult(false, $"Modbus TCP 写入失败：{message}", false);
        }
    }

    private async Task WriteSingleRegisterAsync(NetworkStream stream, ushort address, ushort value, CancellationToken ct)
    {
        var transactionId = unchecked((ushort)Interlocked.Increment(ref _transactionCounter));

        Span<byte> request = stackalloc byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(request[0..2], transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(request[2..4], 0); // protocol id
        BinaryPrimitives.WriteUInt16BigEndian(request[4..6], 6); // remaining length
        request[6] = _options.UnitId;
        request[7] = 0x06; // Write Single Register
        BinaryPrimitives.WriteUInt16BigEndian(request[8..10], address);
        BinaryPrimitives.WriteUInt16BigEndian(request[10..12], value);

        await stream.WriteAsync(request.ToArray(), ct);

        var response = new byte[12];
        await stream.ReadExactlyAsync(response, ct);

        var responseTx = BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(0, 2));
        var responseFunction = response[7];
        if (responseTx != transactionId || responseFunction != 0x06)
        {
            throw new IOException($"Modbus 响应异常（tx={responseTx}, function=0x{responseFunction:X2}）");
        }

        var responseAddress = BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(8, 2));
        var responseValue = BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(10, 2));
        if (responseAddress != address || responseValue != value)
        {
            throw new IOException("Modbus 写寄存器回显校验失败");
        }
    }

    private static ushort ClampRegister(int address) =>
        (ushort)Math.Clamp(address, 0, ushort.MaxValue);
}
