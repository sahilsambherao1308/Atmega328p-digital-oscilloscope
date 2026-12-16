
using System;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopApp.Services;

public sealed class SerialPortService : IDisposable
{
    private SerialPort? _serialPort;

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly object _readLock = new();

    // Connection status
    public bool IsOpen => _serialPort?.IsOpen == true;

    public string? PortName => _serialPort?.PortName;

    // Events for communication with the UI
    public event Action<byte[]>? BytesReceived;

    public event Action<string>? MessageReceived;

    public event Action<string>? ErrorOccurred;


    // =========================================
    // GET AVAILABLE SERIAL PORTS
    // =========================================

    public static string[] GetAvailablePorts()
    {
        return SerialPort.GetPortNames()
            .OrderBy(port => port, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }


    // =========================================
    // OPEN SERIAL PORT
    // =========================================

    public void Open(string portName, int baudRate = 500000)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new ArgumentException("Invalid serial port name.");
        }

        Close();

        var port = new SerialPort(
            portName,
            baudRate,
            Parity.None,
            8,
            StopBits.One)
        {
            Handshake = Handshake.None,
            ReadTimeout = 500,
            WriteTimeout = 1000,
            DtrEnable = false,
            RtsEnable = false
        };

        port.DataReceived += OnDataReceived;

        try
        {
            port.Open();

            _serialPort = port;

            MessageReceived?.Invoke(
                $"Connected to {portName} at {baudRate} baud."
            );
        }
        catch
        {
            port.DataReceived -= OnDataReceived;
            port.Dispose();
            throw;
        }
    }


    // =========================================
    // RECEIVE SERIAL DATA
    // =========================================

    private void OnDataReceived(
        object sender,
        SerialDataReceivedEventArgs e)
    {
        if (sender is not SerialPort port)
            return;

        lock (_readLock)
        {
            try
            {
                while (port.IsOpen && port.BytesToRead > 0)
                {
                    int available = port.BytesToRead;

                    byte[] buffer = new byte[available];

                    int bytesRead = port.Read(
                        buffer,
                        0,
                        buffer.Length
                    );

                    if (bytesRead <= 0)
                        break;

                    if (bytesRead != buffer.Length)
                    {
                        Array.Resize(ref buffer, bytesRead);
                    }

                    // Forward raw bytes to the next module.
                    BytesReceived?.Invoke(buffer);
                }
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(
                    $"Serial receive error: {ex.Message}"
                );
            }
        }
    }


    // =========================================
    // TRANSMIT COMMAND
    // =========================================

    public async Task SendCommandAsync(
        string command,
        CancellationToken cancellationToken = default)
    {
        if (_serialPort == null || !_serialPort.IsOpen)
        {
            throw new InvalidOperationException(
                "Serial port is not connected."
            );
        }

        byte[] data = Encoding.ASCII.GetBytes(command + "\r\n");

        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            await _serialPort.BaseStream.WriteAsync(
                data.AsMemory(),
                cancellationToken
            );

            await _serialPort.BaseStream.FlushAsync(
                cancellationToken
            );

            MessageReceived?.Invoke($"TX: {command}");
        }
        finally
        {
            _writeLock.Release();
        }
    }


    // =========================================
    // CLOSE SERIAL PORT
    // =========================================

    public void Close()
    {
        SerialPort? port = _serialPort;

        _serialPort = null;

        if (port == null)
            return;

        port.DataReceived -= OnDataReceived;

        try
        {
            if (port.IsOpen)
                port.Close();
        }
        finally
        {
            port.Dispose();

            MessageReceived?.Invoke("Serial port disconnected.");
        }
    }


    // =========================================
    // DISPOSE RESOURCES
    // =========================================

    public void Dispose()
    {
        Close();
        _writeLock.Dispose();
    }
}
