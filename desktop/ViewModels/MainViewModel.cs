
using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using DesktopApp.Models;
using DesktopApp.Services;

namespace DesktopApp.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly SerialPortService _serialService = new();
    private readonly SerialStreamParser _streamParser = new();

    // Host-side protocol state. Only one capture/packet transaction may be active.
    private bool _captureCommandPending;
    private bool _packetTransferPending;
    private int _expectedPacketSampleCount;
    private int _reportedCapturedSampleCount;
    private CancellationTokenSource? _packetTimeoutCts;

    // Timing measurements for each capture/packet/display cycle.
    private Stopwatch? _captureStopwatch;
    private Stopwatch? _packetTransferStopwatch;
    private Stopwatch? _cycleStopwatch;

    // A short inter-transaction pause prevents back-to-back command flooding.
    private static readonly TimeSpan ContinuousModePause = TimeSpan.FromMilliseconds(20);

    private static readonly TimeSpan PacketTransferTimeout = TimeSpan.FromSeconds(5);

    private const int UartBaudRate = 500000;
    private const double MaximumVerticalDivVolts = 2.0;
    private const int MaximumSampleCount = 500;

    // Maximum sustainable sampling rate (samples per second).
    private const decimal MaximumSamplingRate = 8400m;

    // Horizontal timebase (total acquisition window of the next capture).
    // The lower limit is 50 ms, but it rises with the sample count so the
    // sampling rate never exceeds MaximumSamplingRate (500 samples -> 60 ms).
    private const double MinimumTimebaseMs = 50.0;
    private const double MaximumTimebaseMs = 500.0;

    // Timer1 maximum period:
    // 65536 counts × 1024 prescaler at 16 MHz.
    private const decimal MaximumTimerPeriodUs = 4194304m;


    // =========================================
    // SERIAL PORT STATE
    // =========================================

    public ObservableCollection<string> AvailablePorts { get; } = new();

    [ObservableProperty]
    private string? selectedPort;

    [ObservableProperty]
    private string connectionStatus = "Disconnected";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    [NotifyPropertyChangedFor(nameof(CanDisconnect))]
    [NotifyPropertyChangedFor(nameof(CanStartAcquisition))]
    [NotifyPropertyChangedFor(nameof(CanStartContinuous))]
    private bool isConnected;

    public bool CanConnect => !IsConnected;

    public bool CanDisconnect => IsConnected;


    // =========================================
    // ACQUISITION CONFIGURATION
    // =========================================

    [ObservableProperty]
    private string sampleCountInput = "256";

    // Horizontal timebase slider value: total acquisition window in milliseconds.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RequestedTimeWindowSeconds))]
    private double scanDurationMs = 100.0;

    // Dynamic lower limit of the slider (depends on the sample count).
    [ObservableProperty]
    private double minimumScanDurationMs = MinimumTimebaseMs;

    [ObservableProperty]
    private string minimumTimebaseLabel = "50 ms";

    [ObservableProperty]
    private string horizontalTimebaseLabel = "100 ms total · 10 ms/div";

    // Used by the plot to draw the time axis before the first capture arrives.
    public double RequestedTimeWindowSeconds => ScanDurationMs / 1000.0;

    [ObservableProperty]
    private string samplingRateDisplay = "5,120 S/s";

    [ObservableProperty]
    private string acquisitionConfigStatus = "Configuration valid.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartAcquisition))]
    [NotifyPropertyChangedFor(nameof(CanStartContinuous))]
    private bool isAcquisitionConfigurationValid = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartAcquisition))]
    [NotifyPropertyChangedFor(nameof(CanStartContinuous))]
    [NotifyPropertyChangedFor(nameof(CanEditAcquisitionSettings))]
    private bool isAcquisitionBusy;

    [ObservableProperty]
    private string acquisitionStatus = "Ready for single capture.";

    [ObservableProperty]
    private string capturedSampleCountDisplay = "No capture yet";

    [ObservableProperty]
    private string packetStatusDisplay = "No binary packet received.";

    [ObservableProperty]
    private string actualSamplingRateDisplay = "—";

    // Automatic sequential acquisition mode.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartAcquisition))]
    [NotifyPropertyChangedFor(nameof(CanStartContinuous))]
    [NotifyPropertyChangedFor(nameof(CanStopContinuous))]
    [NotifyPropertyChangedFor(nameof(CanEditAcquisitionSettings))]
    private bool isContinuousMode;

    public bool CanStartContinuous =>
        IsConnected && IsAcquisitionConfigurationValid &&
        IsReferenceVoltageValid && !IsAcquisitionBusy && !IsContinuousMode;

    public bool CanStopContinuous => IsContinuousMode;

    public bool CanEditAcquisitionSettings => !IsAcquisitionBusy && !IsContinuousMode;

    [ObservableProperty]
    private string continuousModeStatus = "Continuous acquisition stopped.";

    // True oscilloscope sensitivity: volts per major vertical division.
    // The slider is quantized to exactly 0.1 V/div steps, from 0.1 to 5.0 V/div.
    // Eight vertical divisions are rendered, so the symmetric half-range is 4 × V/div.
    [ObservableProperty]
    private double verticalDivVolts = 1.0;

    [ObservableProperty]
    private string verticalScaleLabel = "1.0 V/div · ±4.00 V";

    [ObservableProperty]
    private double plotVerticalRangeVolts = 4.0;

    // Vertical position is the voltage shown at the graph centre. This is
    // display positioning only; it never changes ADC sampling or calibration.
    [ObservableProperty]
    private double plotVerticalOffsetVolts;

    [ObservableProperty]
    private string verticalOffsetLabel = "0.000 V";

    // AC coupling subtracts the captured batch mean for display. The ADC
    // input remains unipolar; this is a software display transform only.
    [ObservableProperty]
    private bool isAcCoupled = true;

    // Signal measurements for the latest verified batch.
    [ObservableProperty]
    private string maximumVoltageDisplay = "—";

    [ObservableProperty]
    private string minimumVoltageDisplay = "—";

    [ObservableProperty]
    private string peakToPeakVoltageDisplay = "—";

    [ObservableProperty]
    private string averageVoltageDisplay = "—";

    [ObservableProperty]
    private string frequencyDisplay = "—";

    // Live timing and graph window values. These refresh once per verified packet.
    [ObservableProperty]
    private string captureDurationDisplay = "—";

    [ObservableProperty]
    private string packetTransferDurationDisplay = "—";

    [ObservableProperty]
    private string displayUpdateDurationDisplay = "—";

    [ObservableProperty]
    private string cycleDurationDisplay = "—";

    [ObservableProperty]
    private string graphTimeWindowDisplay = "—";

    [ObservableProperty]
    private string sampleIntervalDisplay = "—";

    [ObservableProperty]
    private string plotStatusTitle = "WAITING FOR ACQUISITION";

    [ObservableProperty]
    private string plotStatusDetail = "Binary packet receiver ready";

    [ObservableProperty]
    private CapturePacket? lastCapturePacket;

    // Voltage samples prepared from the verified ADC packet for the plot.
    [ObservableProperty]
    private double[] plotVoltageSamples = Array.Empty<double>();

    [ObservableProperty]
    private double plotSampleIntervalNanoseconds = 125000.0;

    [ObservableProperty]
    private bool isPlotEmpty = true;



    // Parsed values ready for the acquisition controller.
    public ushort ConfiguredSampleCount { get; private set; } = 256;

    public uint ConfiguredScanDurationUs { get; private set; } = 60000;


    // =========================================
    // VREF CALIBRATION
    // =========================================

    [ObservableProperty]
    private string referenceVoltageInput = "5.000";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartAcquisition))]
    [NotifyPropertyChangedFor(nameof(CanStartContinuous))]
    private bool isReferenceVoltageValid = true;

    [ObservableProperty]
    private string referenceVoltageStatus =
        "Software calibration only; AVCC unchanged.";

    // This value will be used by the voltage converter.
    public decimal CalibratedReferenceVoltage { get; private set; } = 5.000m;


    // =========================================
    // ACQUISITION AVAILABILITY
    // =========================================

    public bool CanStartAcquisition =>
        IsConnected &&
        IsAcquisitionConfigurationValid &&
        IsReferenceVoltageValid &&
        !IsAcquisitionBusy &&
        !IsContinuousMode;


    // =========================================
    // DEBUG CONSOLE
    // =========================================

    // One entry per line so the view can colour the timestamp and message separately.
    public ObservableCollection<LogLine> LogLines { get; } = new();

    private const int MaximumLogLines = 400;


    // =========================================
    // CONSTRUCTOR
    // =========================================

    public MainViewModel()
    {
        _serialService.BytesReceived += OnBytesReceived;
        _serialService.MessageReceived += OnSerialMessage;
        _serialService.ErrorOccurred += OnSerialError;

        _streamParser.LineReceived += OnProtocolLineReceived;
        _streamParser.PacketReceived += OnPacketReceived;
        _streamParser.ProtocolError += OnProtocolParserError;

        UpdateAcquisitionConfiguration();
        UpdateReferenceVoltage();

        AppendLog("DIGITAL OSCILLOSCOPE INITIALIZED");
        AppendLog("Initializing serial communication...");

        RefreshPorts();
    }


    // =========================================
    // AUTOMATIC INPUT VALIDATION
    // =========================================

    partial void OnSampleCountInputChanged(string value)
    {
        UpdateAcquisitionConfiguration();
    }

    partial void OnScanDurationMsChanged(double value)
    {
        if (!double.IsFinite(value))
            return;

        // Keep the timebase on whole milliseconds inside [minimum, 500 ms].
        double clamped = Math.Round(
            Math.Clamp(value, MinimumScanDurationMs, MaximumTimebaseMs),
            MidpointRounding.AwayFromZero);

        if (Math.Abs(clamped - value) > 1e-9)
        {
            ScanDurationMs = clamped;
            return;
        }

        HorizontalTimebaseLabel =
            $"{value:0.###} ms total · {value / 10.0:0.###} ms/div";

        UpdateAcquisitionConfiguration();
    }

    partial void OnReferenceVoltageInputChanged(string value)
    {
        UpdateReferenceVoltage();
    }

    partial void OnVerticalDivVoltsChanged(double value)
    {
        if (!double.IsFinite(value))
            return;

        // Quantize every slider value to 0.1 V/div. This also protects the
        // ViewModel if a value is assigned programmatically rather than by UI.
        double quantized = Math.Round(
            Math.Clamp(value, 0.1, MaximumVerticalDivVolts) * 10.0,
            MidpointRounding.AwayFromZero) / 10.0;

        if (Math.Abs(quantized - value) > 1e-9)
        {
            VerticalDivVolts = quantized;
            return;
        }

        PlotVerticalRangeVolts = quantized * 4.0;
        VerticalScaleLabel =
            $"{quantized:0.0} V/div · ±{PlotVerticalRangeVolts:0.0} V";
    }

    partial void OnPlotVerticalOffsetVoltsChanged(double value)
    {
        if (!double.IsFinite(value))
            return;

        VerticalOffsetLabel = $"{value:+0.000;-0.000;0.000} V";
    }

    partial void OnIsAcCoupledChanged(bool value)
    {
        if (LastCapturePacket is not null)
            UpdateWaveformPlot(LastCapturePacket);
    }


    // =========================================
    // ACQUISITION CONFIGURATION CALCULATION
    // =========================================

    private static double CalculateMinimumTimebaseMs(int sampleCount)
    {
        double ms = Math.Ceiling(sampleCount * 1000.0 / (double)MaximumSamplingRate);
        return Math.Clamp(ms, MinimumTimebaseMs, MaximumTimebaseMs);
    }

    private void UpdateAcquisitionConfiguration()
    {
        // Validate sample count.
        if (!int.TryParse(
                SampleCountInput,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int sampleCount))
        {
            SetInvalidAcquisition("Enter a valid sample count.");
            return;
        }

        if (sampleCount < 1 || sampleCount > MaximumSampleCount)
        {
            SetInvalidAcquisition(
                $"Sample count must be between 1 and {MaximumSampleCount}.");
            return;
        }

        // The slider's lower limit follows the sample count so that
        // samples / duration never exceeds the maximum sampling rate.
        double minimumMs = CalculateMinimumTimebaseMs(sampleCount);

        if (Math.Abs(MinimumScanDurationMs - minimumMs) > 1e-9)
            MinimumScanDurationMs = minimumMs;

        MinimumTimebaseLabel = $"{minimumMs:0.###} ms";

        // If the window is now too short, move it up to the new minimum.
        // The change re-enters this method through OnScanDurationMsChanged.
        if (ScanDurationMs < minimumMs)
        {
            ScanDurationMs = minimumMs;
            return;
        }

        decimal durationUs = decimal.Round(
            (decimal)ScanDurationMs * 1000m,
            0,
            MidpointRounding.AwayFromZero);

        if (durationUs < 1 || durationUs > uint.MaxValue)
        {
            SetInvalidAcquisition("Timebase is outside the supported range.");
            return;
        }

        // Timer1 period limit.
        if (durationUs > sampleCount * MaximumTimerPeriodUs)
        {
            SetInvalidAcquisition("Requested duration exceeds the Timer1 period limit.");
            return;
        }

        decimal samplingRate = sampleCount * 1000000m / durationUs;

        if (samplingRate > MaximumSamplingRate)
        {
            SetInvalidAcquisition("Sampling rate exceeds the 8,400 S/s limit.");
            return;
        }

        ConfiguredSampleCount = (ushort)sampleCount;
        ConfiguredScanDurationUs = decimal.ToUInt32(durationUs);

        string rateText = samplingRate >= 1000m
            ? samplingRate.ToString("N0", CultureInfo.InvariantCulture)
            : samplingRate.ToString("N2", CultureInfo.InvariantCulture);

        SamplingRateDisplay = $"{rateText} S/s";
        AcquisitionConfigStatus = $"{ConfiguredScanDurationUs:N0} µs per capture";
        IsAcquisitionConfigurationValid = true;
    }


    private void SetInvalidAcquisition(string error)
    {
        SamplingRateDisplay = "—";
        AcquisitionConfigStatus = error;
        IsAcquisitionConfigurationValid = false;
    }


    // =========================================
    // VREF CALIBRATION VALIDATION
    // =========================================

    private void UpdateReferenceVoltage()
    {
        if (!decimal.TryParse(
                ReferenceVoltageInput,
                NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowLeadingWhite |
                NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture,
                out decimal referenceVoltage))
        {
            IsReferenceVoltageValid = false;
            ReferenceVoltageStatus = "Enter a valid reference voltage.";
            return;
        }

        if (referenceVoltage <= 0 || referenceVoltage > 5.5m)
        {
            IsReferenceVoltageValid = false;

            ReferenceVoltageStatus =
                "VREF must be greater than 0 and no more than 5.5 V.";

            return;
        }

        CalibratedReferenceVoltage = referenceVoltage;

        OnPropertyChanged(nameof(CalibratedReferenceVoltage));

        IsReferenceVoltageValid = true;

        ReferenceVoltageStatus =
            "Software calibration only; AVCC unchanged.";

        // A calibration edit must also update the displayed vertical range
        // and recalculate the currently displayed trace.
        if (LastCapturePacket is not null)
            UpdateWaveformPlot(LastCapturePacket);
    }


    // =========================================
    // GET VALIDATED ACQUISITION PARAMETERS
    // =========================================

    public bool TryGetAcquisitionSettings(
        out ushort sampleCount,
        out uint scanDurationUs)
    {
        sampleCount = 0;
        scanDurationUs = 0;

        if (!IsAcquisitionConfigurationValid)
            return false;

        sampleCount = ConfiguredSampleCount;
        scanDurationUs = ConfiguredScanDurationUs;

        return true;
    }


    // =========================================
    // SERIAL PORT DISCOVERY
    // =========================================

    [RelayCommand]
    private void RefreshPorts()
    {
        try
        {
            string? previousSelection = SelectedPort;

            AvailablePorts.Clear();

            string[] ports = SerialPortService.GetAvailablePorts();

            foreach (string port in ports)
            {
                AvailablePorts.Add(port);
            }

            if (previousSelection != null &&
                AvailablePorts.Contains(previousSelection))
            {
                SelectedPort = previousSelection;
            }
            else
            {
                SelectedPort = AvailablePorts.Count > 0
                    ? AvailablePorts[0]
                    : null;
            }

            AppendLog(
                $"Port scan completed. Found {ports.Length} port(s).");

            foreach (string port in ports)
            {
                AppendLog($"Available: {port}");
            }

            if (ports.Length == 0)
            {
                AppendLog("No serial devices detected.");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Port discovery error: {ex.Message}");
        }
    }


    // =========================================
    // CONNECT TO ARDUINO
    // =========================================

    [RelayCommand]
    private void Connect()
    {
        if (IsConnected)
            return;

        if (string.IsNullOrWhiteSpace(SelectedPort))
        {
            AppendLog("ERROR: Select a serial port first.");
            return;
        }

        try
        {
            _serialService.Open(SelectedPort, UartBaudRate);

            IsConnected = true;
            ConnectionStatus = $"Connected: {SelectedPort}";

            AppendLog("Serial connection established.");
            AppendLog($"Baud rate: {UartBaudRate}");
            AppendLog("Configuration: 8-N-1");
        }
        catch (Exception ex)
        {
            IsConnected = false;
            ConnectionStatus = "Connection failed";

            AppendLog($"CONNECTION ERROR: {ex.Message}");
        }
    }


    // =========================================
    // SINGLE AND CONTINUOUS ACQUISITION
    // =========================================

    [RelayCommand]
    private Task CaptureOnceAsync()
    {
        if (IsContinuousMode)
        {
            AppendLog("Single capture is disabled while continuous mode is running.");
            return Task.CompletedTask;
        }

        return CaptureCoreAsync();
    }

    [RelayCommand]
    private async Task StartContinuousAsync()
    {
        if (!CanStartContinuous)
            return;

        IsContinuousMode = true;
        ContinuousModeStatus = "Continuous mode active — capturing sequential batches.";
        AppendLog("CONTINUOUS MODE STARTED.");

        await CaptureCoreAsync();
    }

    [RelayCommand]
    private void StopContinuous()
    {
        if (!IsContinuousMode)
            return;

        IsContinuousMode = false;
        ContinuousModeStatus = IsAcquisitionBusy
            ? "Stop requested — current capture/packet will finish."
            : "Continuous acquisition stopped.";

        AppendLog("CONTINUOUS MODE STOP REQUESTED. No further capture will be queued.");
    }

    private async Task CaptureCoreAsync()
    {
        if (!IsConnected || IsAcquisitionBusy ||
            !IsAcquisitionConfigurationValid || !IsReferenceVoltageValid)
            return;

        if (!TryGetAcquisitionSettings(
                out ushort sampleCount,
                out uint scanDurationUs))
        {
            AppendLog("CAPTURE ABORTED: acquisition settings are invalid.");
            StopContinuousAfterFailure();
            return;
        }

        // Arm the protocol state before sending. The MCU can answer quickly.
        _streamParser.Reset();
        CancelPacketTimeout();

        _captureCommandPending = true;
        _packetTransferPending = false;
        _expectedPacketSampleCount = sampleCount;
        _reportedCapturedSampleCount = 0;
        IsAcquisitionBusy = true;

        _captureStopwatch = Stopwatch.StartNew();
        _cycleStopwatch = Stopwatch.StartNew();
        _packetTransferStopwatch = null;

        AcquisitionStatus = IsContinuousMode
            ? "Continuous mode: acquiring next batch..."
            : "Sending capture request...";
        CapturedSampleCountDisplay = "Capture in progress";
        PacketStatusDisplay = "Waiting for binary packet.";
        ActualSamplingRateDisplay = "—";

        if (LastCapturePacket is null)
        {
            IsPlotEmpty = true;
            PlotStatusTitle = "ACQUISITION IN PROGRESS";
            PlotStatusDetail = "Waiting for ATmega328P capture completion";
        }
        else
        {
            PlotStatusTitle = "ACQUIRING NEXT FRAME";
            PlotStatusDetail = "Previous verified waveform remains visible until the next packet arrives.";
        }

        string command = $"CAPTURE,{sampleCount},{scanDurationUs}";
        AppendLog($"TX: {command}");

        try
        {
            await _serialService.SendCommandAsync(command);
        }
        catch (Exception ex)
        {
            _captureCommandPending = false;
            _packetTransferPending = false;
            IsAcquisitionBusy = false;
            _captureStopwatch?.Stop();
            _cycleStopwatch?.Stop();
            AcquisitionStatus = "Capture request failed.";
            CapturedSampleCountDisplay = "No completed capture";
            AppendLog($"CAPTURE SEND ERROR: {ex.Message}");
            StopContinuousAfterFailure();
        }
    }

    private async Task QueueNextContinuousCaptureAsync()
    {
        try
        {
            await Task.Delay(ContinuousModePause);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        if (!IsContinuousMode || !IsConnected || IsAcquisitionBusy)
            return;

        await CaptureCoreAsync();
    }

    private void StopContinuousAfterFailure()
    {
        if (!IsContinuousMode)
            return;

        IsContinuousMode = false;
        ContinuousModeStatus = "Continuous mode stopped after an acquisition error.";
        AppendLog("Continuous acquisition halted because the previous transaction failed.");
    }

    // =========================================
    // DISCONNECT
    // =========================================

    [RelayCommand]
    private void Disconnect()
    {
        try
        {
            _serialService.Close();
        }
        catch (Exception ex)
        {
            AppendLog($"Disconnect error: {ex.Message}");
        }
        finally
        {
            _captureCommandPending = false;
            _packetTransferPending = false;
            IsContinuousMode = false;
            ContinuousModeStatus = "Disconnected.";
            IsAcquisitionBusy = false;
            _captureStopwatch?.Stop();
            _packetTransferStopwatch?.Stop();
            _cycleStopwatch?.Stop();
            CancelPacketTimeout();
            _streamParser.Reset();
            IsConnected = false;
            ConnectionStatus = "Disconnected";
            AcquisitionStatus = "Disconnected.";
        }
    }


    // =========================================
    // RECEIVE MIXED ASCII + BINARY SERIAL STREAM
    // =========================================

    private void OnBytesReceived(byte[] data)
    {
        // The parser understands ASCII status lines and binary A5 5A frames.
        // It preserves state across arbitrary DataReceived chunk boundaries.
        _streamParser.Feed(data);
    }

    private void OnProtocolLineReceived(string line)
    {
        Dispatcher.UIThread.Post(() => HandleProtocolLine(line));
    }

    private void OnPacketReceived(CapturePacket packet)
    {
        Dispatcher.UIThread.Post(() => HandlePacket(packet));
    }

    private void OnProtocolParserError(string error)
    {
        Dispatcher.UIThread.Post(() => HandlePacketError(error));
    }


    private void HandleProtocolLine(string line)
    {
        AppendLog($"RX: {line}");

        if (line == "ACQ:STARTED")
        {
            if (_captureCommandPending)
            {
                AcquisitionStatus = "Acquiring samples...";
                AppendLog("Acquisition started on the ATmega328P.");
            }
            else
            {
                AppendLog("NOTICE: received ACQ:STARTED without a pending host request.");
            }

            return;
        }

        const string completionPrefix = "ACQ:COMPLETE,SAMPLES=";
        if (line.StartsWith(completionPrefix, StringComparison.Ordinal))
        {
            string sampleText = line.Substring(completionPrefix.Length);

            if (!int.TryParse(sampleText, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int capturedSamples))
            {
                FailAcquisition("Malformed ACQ:COMPLETE sample count.");
                return;
            }

            if (!_captureCommandPending)
            {
                AppendLog("NOTICE: completion received without a pending capture request.");
                return;
            }

            if (capturedSamples != _expectedPacketSampleCount)
            {
                FailAcquisition(
                    $"Firmware reported {capturedSamples} samples; requested {_expectedPacketSampleCount}.");
                return;
            }

            _reportedCapturedSampleCount = capturedSamples;
            _captureStopwatch?.Stop();
            CaptureDurationDisplay = FormatMilliseconds(_captureStopwatch?.Elapsed.TotalMilliseconds ?? 0.0);
            _captureCommandPending = false;
            _packetTransferPending = true;

            CapturedSampleCountDisplay = $"{capturedSamples} samples acquired; transferring packet";
            AcquisitionStatus = "Capture complete — requesting binary packet...";
            PlotStatusTitle = "CAPTURE COMPLETE";
            PlotStatusDetail = "Requesting binary sample packet from the ATmega328P";

            AppendLog($"Capture completed: {capturedSamples} sample(s).");
            AppendLog("Requesting binary PACKET frame...");
            _ = RequestPacketAsync();
            return;
        }

        if (line.StartsWith("ERR:", StringComparison.Ordinal))
        {
            if (_captureCommandPending || _packetTransferPending)
            {
                FailAcquisition($"Device returned {line}");
            }
            else
            {
                AppendLog($"DEVICE ERROR: {line}");
            }

            return;
        }

        if (line == "OSCILLOSCOPE READY")
        {
            AppendLog("Firmware is ready to accept commands.");
        }
    }


    // =========================================
    // BINARY PACKET REQUEST AND VALIDATION
    // =========================================

    private async Task RequestPacketAsync()
    {
        if (!_packetTransferPending || !IsConnected)
            return;

        CancelPacketTimeout();
        _packetTimeoutCts = new CancellationTokenSource();
        CancellationToken timeoutToken = _packetTimeoutCts.Token;
        _ = MonitorPacketTimeoutAsync(timeoutToken);

        _packetTransferStopwatch = Stopwatch.StartNew();

        try
        {
            // The firmware sends the binary frame immediately after PACKET.
            // Do not append a text terminator or wait for an ASCII success line.
            await _serialService.SendCommandAsync("PACKET");
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(
                () => FailAcquisition($"Could not send PACKET command: {ex.Message}"));
        }
    }

    private async Task MonitorPacketTimeoutAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(PacketTransferTimeout, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_packetTransferPending && !token.IsCancellationRequested)
            {
                FailAcquisition("Timed out waiting for the binary capture packet.");
            }
        });
    }

    private void HandlePacket(CapturePacket packet)
    {
        var updateTimer = Stopwatch.StartNew();

        if (!_packetTransferPending)
        {
            AppendLog("NOTICE: a valid binary packet arrived without a pending packet request; ignored.");
            return;
        }

        if (packet.SampleCount != _expectedPacketSampleCount ||
            packet.SampleCount != _reportedCapturedSampleCount)
        {
            HandlePacketError(
                $"Packet sample count mismatch. Packet={packet.SampleCount}, " +
                $"requested={_expectedPacketSampleCount}, reported={_reportedCapturedSampleCount}.");
            return;
        }

        CancelPacketTimeout();
        _packetTransferStopwatch?.Stop();

        double transferMs = _packetTransferStopwatch?.Elapsed.TotalMilliseconds ?? 0.0;

        LastCapturePacket = packet;
        UpdateWaveformPlot(packet);

        double rate = packet.ActualSamplingRateHz;
        string rateText = rate.ToString("N2", CultureInfo.InvariantCulture) + " S/s";
        double windowSeconds = packet.SampleCount * packet.SampleIntervalNanoseconds / 1_000_000_000.0;

        ActualSamplingRateDisplay = rateText;
        PacketStatusDisplay = $"CRC VERIFIED · {packet.FrameLengthBytes} bytes · sequence {packet.SequenceNumber}";
        CapturedSampleCountDisplay = $"{packet.SampleCount} samples captured · CRC verified";
        AcquisitionStatus = IsContinuousMode
            ? "Frame verified — preparing next acquisition..."
            : "Capture and binary transfer complete.";
        PlotStatusTitle = "WAVEFORM DISPLAY ACTIVE";
        PlotStatusDetail = $"{packet.SampleCount} ADC samples · {rateText} · sequence {packet.SequenceNumber}";

        PacketTransferDurationDisplay = FormatMilliseconds(transferMs);
        GraphTimeWindowDisplay = $"{windowSeconds * 1000.0:0.000} ms";
        SampleIntervalDisplay = $"{packet.SampleIntervalNanoseconds:N0} ns";

        updateTimer.Stop();
        DisplayUpdateDurationDisplay = FormatMilliseconds(updateTimer.Elapsed.TotalMilliseconds);

        // Host cycle includes capture request, acquisition response, packet
        // reception/validation and preparation of the new plot data. Avalonia's
        // subsequent GPU/frame presentation time is not measured here.
        _cycleStopwatch?.Stop();
        CycleDurationDisplay = FormatMilliseconds(_cycleStopwatch?.Elapsed.TotalMilliseconds ?? 0.0);
        IsAcquisitionBusy = false;

        AppendLog($"RX: binary packet received ({packet.FrameLengthBytes} bytes).");
        AppendLog($"Packet sequence: {packet.SequenceNumber}; samples: {packet.SampleCount}.");
        AppendLog($"CRC-16/CCITT-FALSE verified: 0x{packet.ReceivedCrc:X4}.");
        AppendLog($"Actual sample interval: {packet.SampleIntervalNanoseconds:N0} ns.");
        AppendLog($"Actual sampling rate: {rateText}.");
        AppendLog($"Firmware ADC reference metadata: {packet.ReferenceVoltageMillivolts} mV.");

        if (IsContinuousMode)
            _ = QueueNextContinuousCaptureAsync();
        else
            ContinuousModeStatus = "Continuous acquisition stopped.";
    }

    private static string FormatMilliseconds(double milliseconds)
    {
        if (!double.IsFinite(milliseconds) || milliseconds < 0)
            return "—";

        return $"{milliseconds:0.000} ms";
    }

    // =========================================
    // ADC CODE TO VOLTAGE / WAVEFORM DATA
    // =========================================

    private void UpdateWaveformPlot(CapturePacket packet)
    {
        if (packet.SampleIntervalNanoseconds == 0 || packet.Samples.Length < 2)
        {
            PlotVoltageSamples = Array.Empty<double>();
            IsPlotEmpty = true;
            PlotStatusTitle = "NO PLOT DATA";
            PlotStatusDetail = "The packet did not contain enough timed samples.";
            MaximumVoltageDisplay = "—";
            MinimumVoltageDisplay = "—";
            PeakToPeakVoltageDisplay = "—";
            AverageVoltageDisplay = "—";
            FrequencyDisplay = "—";
            return;
        }

        double referenceVoltage = (double)CalibratedReferenceVoltage;
        if (!double.IsFinite(referenceVoltage) || referenceVoltage <= 0.0)
            referenceVoltage = packet.ReferenceVoltageMillivolts / 1000.0;

        var volts = new double[packet.Samples.Length];
        double sum = 0.0;
        double rawMaximum = double.NegativeInfinity;
        double rawMinimum = double.PositiveInfinity;

        // Convert every ADC code using the software-calibrated AVCC value.
        // Preserve raw extrema and mean before applying the display coupling.
        for (int i = 0; i < packet.Samples.Length; i++)
        {
            // ATmega328P ADC input is unipolar: 0..VREF.
            volts[i] = packet.Samples[i] * referenceVoltage / 1023.0;
            sum += volts[i];
            rawMaximum = Math.Max(rawMaximum, volts[i]);
            rawMinimum = Math.Min(rawMinimum, volts[i]);
        }

        double rawAverage = sum / volts.Length;
        double peakToPeak = rawMaximum - rawMinimum;
        double displayedMaximum = rawMaximum;
        double displayedMinimum = rawMinimum;
        double displayedAverage = rawAverage;

        if (IsAcCoupled)
        {
            // AC coupling is a software display transform. Subtract the raw
            // batch mean from the waveform; Vpp remains invariant to this shift.
            for (int i = 0; i < volts.Length; i++)
                volts[i] -= rawAverage;

            displayedMaximum = double.NegativeInfinity;
            displayedMinimum = double.PositiveInfinity;
            double displayedSum = 0.0;

            for (int i = 0; i < volts.Length; i++)
            {
                displayedMaximum = Math.Max(displayedMaximum, volts[i]);
                displayedMinimum = Math.Min(displayedMinimum, volts[i]);
                displayedSum += volts[i];
            }

            displayedAverage = displayedSum / volts.Length;
        }

        PlotVoltageSamples = volts;
        PlotSampleIntervalNanoseconds = packet.SampleIntervalNanoseconds;
        PlotVerticalRangeVolts = VerticalDivVolts * 4.0;
        VerticalScaleLabel = $"{VerticalDivVolts:0.0} V/div · ±{PlotVerticalRangeVolts:0.0} V";


        MaximumVoltageDisplay = $"{displayedMaximum:+0.000;-0.000;0.000} V";
        MinimumVoltageDisplay = $"{displayedMinimum:+0.000;-0.000;0.000} V";
        PeakToPeakVoltageDisplay = $"{peakToPeak:0.000} Vpp";
        AverageVoltageDisplay = $"{displayedAverage:+0.000;-0.000;0.000} V";

        double frequency = EstimateFrequencyHz(volts, packet.SampleIntervalNanoseconds);
        FrequencyDisplay = frequency > 0.0
            ? $"{frequency:0.00} Hz"
            : "—";

        IsPlotEmpty = false;
    }

    private static double EstimateFrequencyHz(double[] samples, uint sampleIntervalNs)
    {
        if (samples.Length < 8 || sampleIntervalNs == 0)
            return 0.0;

        double mean = 0.0;
        double min = double.PositiveInfinity;
        double max = double.NegativeInfinity;
        foreach (double value in samples)
        {
            mean += value;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }
        mean /= samples.Length;

        double peakToPeak = max - min;
        if (!double.IsFinite(peakToPeak) || peakToPeak < 0.02)
            return 0.0;

        // Hysteresis avoids counting small noisy recrossings near the mean.
        double lower = mean - peakToPeak * 0.05;
        double upper = mean + peakToPeak * 0.05;
        bool armed = samples[0] <= lower;
        var crossings = new System.Collections.Generic.List<double>();

        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i] <= lower)
                armed = true;

            if (armed && samples[i - 1] < upper && samples[i] >= upper)
            {
                double denominator = samples[i] - samples[i - 1];
                double fraction = Math.Abs(denominator) < 1e-12
                    ? 0.0
                    : (upper - samples[i - 1]) / denominator;
                fraction = Math.Clamp(fraction, 0.0, 1.0);
                crossings.Add((i - 1 + fraction) * sampleIntervalNs / 1_000_000_000.0);
                armed = false;
            }
        }

        if (crossings.Count < 2)
            return 0.0;

        double totalPeriod = 0.0;
        for (int i = 1; i < crossings.Count; i++)
            totalPeriod += crossings[i] - crossings[i - 1];

        double averagePeriod = totalPeriod / (crossings.Count - 1);
        return averagePeriod > 0.0 ? 1.0 / averagePeriod : 0.0;
    }

    private void HandlePacketError(string error)
    {
        AppendLog($"PACKET ERROR: {error}");

        if (_packetTransferPending)
            FailAcquisition(error);
    }

    private void FailAcquisition(string reason)
    {
        StopContinuousAfterFailure();
        _captureStopwatch?.Stop();
        _packetTransferStopwatch?.Stop();
        _cycleStopwatch?.Stop();
        _captureCommandPending = false;
        _packetTransferPending = false;
        IsAcquisitionBusy = false;
        CancelPacketTimeout();

        AcquisitionStatus = $"Acquisition failed: {reason}";
        PacketStatusDisplay = "Packet not verified.";
        CapturedSampleCountDisplay = "No verified capture";
        PlotVoltageSamples = Array.Empty<double>();
        IsPlotEmpty = true;
        MaximumVoltageDisplay = "—";
        MinimumVoltageDisplay = "—";
        PeakToPeakVoltageDisplay = "—";
        AverageVoltageDisplay = "—";
        FrequencyDisplay = "—";
        PlotStatusTitle = "PACKET TRANSFER FAILED";
        PlotStatusDetail = reason;
        AppendLog($"ACQUISITION FAILED: {reason}");
    }

    private void CancelPacketTimeout()
    {
        if (_packetTimeoutCts is null)
            return;

        _packetTimeoutCts.Cancel();
        _packetTimeoutCts.Dispose();
        _packetTimeoutCts = null;
    }


    // =========================================
    // SERIAL EVENTS
    // =========================================

    private void OnSerialMessage(string message)
    {
        Dispatcher.UIThread.Post(
            () => AppendLog(message));
    }

    private void OnSerialError(string error)
    {
        Dispatcher.UIThread.Post(() =>
        {
            AppendLog($"SERIAL ERROR: {error}");
            if (_captureCommandPending || _packetTransferPending)
                FailAcquisition(error);
        });
    }


    // =========================================
    // DEBUG LOG
    // =========================================

    private void AppendLog(string message)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");

        LogLines.Add(new LogLine($"[{timestamp}]", message));

        while (LogLines.Count > MaximumLogLines)
            LogLines.RemoveAt(0);
    }


    [RelayCommand]
    private void ClearLog()
    {
        LogLines.Clear();
    }


    // =========================================
    // RESOURCE CLEANUP
    // =========================================

    public void Dispose()
    {
        _serialService.BytesReceived -= OnBytesReceived;
        _serialService.MessageReceived -= OnSerialMessage;
        _serialService.ErrorOccurred -= OnSerialError;

        _streamParser.LineReceived -= OnProtocolLineReceived;
        _streamParser.PacketReceived -= OnPacketReceived;
        _streamParser.ProtocolError -= OnProtocolParserError;

        IsContinuousMode = false;
        _captureStopwatch?.Stop();
        _packetTransferStopwatch?.Stop();
        _cycleStopwatch?.Stop();
        CancelPacketTimeout();
        _streamParser.Reset();
        _serialService.Dispose();
    }
}


/// <summary>A single console line: timestamp and message are coloured separately.</summary>
public sealed record LogLine(string Time, string Text);
