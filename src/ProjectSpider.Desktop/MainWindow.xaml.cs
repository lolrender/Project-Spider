using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Text.Json;
using ProjectSpider;

namespace ProjectSpider.Desktop;

public partial class MainWindow : Window
{
    private readonly Ferrari458UsbInputService _input = new();
    private CancellationTokenSource? _cancellation;
    private Task? _inputTask;
    private HidMaestroControllerSession? _controllerSession;
    private WheelCalibration _calibration = WheelCalibration.Default;
    private bool _startingOrStopping;
    private bool _windowInitialized;
    private static readonly string SettingsDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectSpider");
    private static readonly string SettingsPath = System.IO.Path.Combine(SettingsDirectory, "settings.json");

    public MainWindow()
    {
        InitializeComponent();
        _windowInitialized = true;

        _input.StatusChanged += message =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ConnectionText.Text != "Connected")
                    StatusText.Text = message;
            }));

        _input.ConnectionChanged += connected =>
        {
            try
            {
                _controllerSession?.SetPhysicalWheelConnected(connected);
            }
            catch (Exception exception)
            {
                Dispatcher.BeginInvoke(new Action(() => StatusText.Text =
                    $"Virtual wheel connection update failed: {exception.Message}"));
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                ConnectionText.Text = connected ? "Connected" : "Waiting for wheel";
                ConnectionText.Foreground = connected
                    ? System.Windows.Media.Brushes.White
                    : System.Windows.Media.Brushes.Gray;
                if (connected)
                    StatusText.Text = "";
            }));
        };

        _input.ReportReceived += report => Dispatcher.BeginInvoke(new Action(() => UpdateInput(report)));
        SetCalibrationControlsEnabled(true);
        LoadSavedCalibration();
        UpdateResponseSettings();
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_startingOrStopping)
            return;

        _startingOrStopping = true;
        StartButton.IsEnabled = false;

        try
        {
            if (_inputTask is not null)
            {
                StatusText.Text = "Stopping wheel engine...";
                _cancellation?.Cancel();
                try
                {
                    await _inputTask;
                }
                catch (OperationCanceledException)
                {
                }

                _controllerSession?.Dispose();
                _controllerSession = null;
                _inputTask = null;
                _cancellation?.Dispose();
                _cancellation = null;
                StartButton.Content = "Start wheel";
                ConnectionText.Text = "Not connected";
                StatusText.Text = "Wheel engine stopped.";
                SetCalibrationControlsEnabled(true);
                return;
            }

            var session = await Task.Run(() =>
                HidMaestroVirtualWheelFactory.CreateAfterConsent(
                    message => Dispatcher.Invoke(() => MessageBox.Show(
                        this,
                        message,
                        "Project Spider — system-level setup",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) == MessageBoxResult.Yes),
                    message => Dispatcher.BeginInvoke(new Action(() => StatusText.Text = message)),
                    _calibration));

            if (session is null)
                return;

            _controllerSession = session;
            _cancellation = new CancellationTokenSource();
            _inputTask = Task.Run(() => _input.RunAsync(_cancellation.Token));
            StartButton.Content = "Stop wheel";
            ConnectionText.Text = "Waiting for wheel";
            StatusText.Text = "Wheel engine running. Connect the Ferrari 458 Spider.";
            SetCalibrationControlsEnabled(false);
        }
        catch (Exception exception)
        {
            _controllerSession?.Dispose();
            _controllerSession = null;
            StatusText.Text = exception.Message;
            MessageBox.Show(
                this,
                exception.Message,
                "Could not start Project Spider",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _startingOrStopping = false;
            StartButton.IsEnabled = true;
        }
    }

    private void ApplyCalibrationButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var next = new WheelCalibration(
                ParseUShort(SteeringMinBox, "Steering minimum"),
                ParseUShort(SteeringCenterBox, "Steering center"),
                ParseUShort(SteeringMaxBox, "Steering maximum"),
                SteeringDeadzoneSlider.Value,
                ParseUShort(ThrottleMinBox, "Throttle minimum"),
                ParseUShort(ThrottleMaxBox, "Throttle maximum"),
                ParseUShort(BrakeMinBox, "Brake minimum"),
                ParseUShort(BrakeMaxBox, "Brake maximum"),
                steeringSensitivity: SteeringSensitivitySlider.Value,
                steeringResponseCurve: SteeringCurveSlider.Value,
                invertSteering: InvertSteeringCheckBox.IsChecked == true,
                throttleDeadzone: ThrottleDeadzoneSlider.Value,
                throttleCurve: ThrottleCurveSlider.Value,
                brakeDeadzone: BrakeDeadzoneSlider.Value,
                brakeCurve: BrakeCurveSlider.Value);

            _calibration = next;
            SaveCalibration(next);
            StatusText.Text = "Settings saved. Restart the wheel engine to apply changes.";
            MessageBox.Show(
                this,
                $"Settings saved to {SettingsPath}. Stop and restart the wheel engine to apply them.",
                "Settings saved",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                exception.Message,
                "Invalid calibration",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void LoadSavedCalibration()
    {
        if (!File.Exists(SettingsPath))
            return;

        try
        {
            var saved = JsonSerializer.Deserialize<CalibrationSettings>(File.ReadAllText(SettingsPath));
            if (saved is null || saved.Version != 1)
                return;

            _calibration = saved.ToCalibration();
            SteeringMinBox.Text = _calibration.SteeringMinimum.ToString(CultureInfo.InvariantCulture);
            SteeringCenterBox.Text = _calibration.SteeringCenter.ToString(CultureInfo.InvariantCulture);
            SteeringMaxBox.Text = _calibration.SteeringMaximum.ToString(CultureInfo.InvariantCulture);
            DeadzoneBox.Text = _calibration.SteeringDeadzone.ToString(CultureInfo.InvariantCulture);
            ThrottleMinBox.Text = _calibration.ThrottleMinimum.ToString(CultureInfo.InvariantCulture);
            ThrottleMaxBox.Text = _calibration.ThrottleMaximum.ToString(CultureInfo.InvariantCulture);
            BrakeMinBox.Text = _calibration.BrakeMinimum.ToString(CultureInfo.InvariantCulture);
            BrakeMaxBox.Text = _calibration.BrakeMaximum.ToString(CultureInfo.InvariantCulture);
            SteeringSensitivitySlider.Value = _calibration.SteeringSensitivity;
            SteeringDeadzoneSlider.Value = _calibration.SteeringDeadzone;
            DeadzoneBox.Text = _calibration.SteeringDeadzone.ToString(CultureInfo.InvariantCulture);
            SteeringCurveSlider.Value = _calibration.SteeringResponseCurve;
            InvertSteeringCheckBox.IsChecked = _calibration.InvertSteering;
            ThrottleDeadzoneSlider.Value = _calibration.ThrottleDeadzone;
            ThrottleCurveSlider.Value = _calibration.ThrottleCurve;
            BrakeDeadzoneSlider.Value = _calibration.BrakeDeadzone;
            BrakeCurveSlider.Value = _calibration.BrakeCurve;
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Saved settings could not be loaded: {exception.Message}";
        }
    }

    private static void SaveCalibration(WheelCalibration calibration)
    {
        Directory.CreateDirectory(SettingsDirectory);
        var document = CalibrationSettings.FromCalibration(calibration);
        var temporaryPath = SettingsPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, SettingsPath, true);
    }

    private void RestoreDefaultsButton_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(this,
            "Restore all steering and pedal calibration settings to their defaults?",
            "Restore defaults", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes)
            return;

        var defaults = WheelCalibration.Default;
        SteeringMinBox.Text = defaults.SteeringMinimum.ToString(CultureInfo.InvariantCulture);
        SteeringCenterBox.Text = defaults.SteeringCenter.ToString(CultureInfo.InvariantCulture);
        SteeringMaxBox.Text = defaults.SteeringMaximum.ToString(CultureInfo.InvariantCulture);
        DeadzoneBox.Text = defaults.SteeringDeadzone.ToString(CultureInfo.InvariantCulture);
        ThrottleMinBox.Text = defaults.ThrottleMinimum.ToString(CultureInfo.InvariantCulture);
        ThrottleMaxBox.Text = defaults.ThrottleMaximum.ToString(CultureInfo.InvariantCulture);
        BrakeMinBox.Text = defaults.BrakeMinimum.ToString(CultureInfo.InvariantCulture);
        BrakeMaxBox.Text = defaults.BrakeMaximum.ToString(CultureInfo.InvariantCulture);
        SteeringSensitivitySlider.Value = defaults.SteeringSensitivity;
        SteeringDeadzoneSlider.Value = defaults.SteeringDeadzone;
        SteeringCurveSlider.Value = defaults.SteeringResponseCurve;
        InvertSteeringCheckBox.IsChecked = defaults.InvertSteering;
        ThrottleDeadzoneSlider.Value = defaults.ThrottleDeadzone;
        ThrottleCurveSlider.Value = defaults.ThrottleCurve;
        BrakeDeadzoneSlider.Value = defaults.BrakeDeadzone;
        BrakeCurveSlider.Value = defaults.BrakeCurve;
        _calibration = defaults;
        SaveCalibration(defaults);
        StatusText.Text = "Default calibration restored and saved.";
    }

    private sealed class CalibrationSettings
    {
        public int Version { get; set; } = 1;
        public ushort SteeringMinimum { get; set; }
        public ushort SteeringCenter { get; set; }
        public ushort SteeringMaximum { get; set; }
        public double SteeringDeadzone { get; set; }
        public double SteeringSensitivity { get; set; } = 1;
        public double SteeringResponseCurve { get; set; } = 1;
        public bool InvertSteering { get; set; }
        public ushort ThrottleMinimum { get; set; }
        public ushort ThrottleMaximum { get; set; }
        public double ThrottleDeadzone { get; set; }
        public double ThrottleCurve { get; set; } = 1;
        public ushort BrakeMinimum { get; set; }
        public ushort BrakeMaximum { get; set; }
        public double BrakeDeadzone { get; set; }
        public double BrakeCurve { get; set; } = 1;

        public WheelCalibration ToCalibration() => new(
            SteeringMinimum, SteeringCenter, SteeringMaximum, SteeringDeadzone,
            ThrottleMinimum, ThrottleMaximum, BrakeMinimum, BrakeMaximum,
            SteeringSensitivity, SteeringResponseCurve, InvertSteering,
            ThrottleDeadzone, ThrottleCurve, BrakeDeadzone, BrakeCurve);

        public static CalibrationSettings FromCalibration(WheelCalibration value) => new()
        {
            SteeringMinimum = value.SteeringMinimum,
            SteeringCenter = value.SteeringCenter,
            SteeringMaximum = value.SteeringMaximum,
            SteeringDeadzone = value.SteeringDeadzone,
            SteeringSensitivity = value.SteeringSensitivity,
            SteeringResponseCurve = value.SteeringResponseCurve,
            InvertSteering = value.InvertSteering,
            ThrottleMinimum = value.ThrottleMinimum,
            ThrottleMaximum = value.ThrottleMaximum,
            ThrottleDeadzone = value.ThrottleDeadzone,
            ThrottleCurve = value.ThrottleCurve,
            BrakeMinimum = value.BrakeMinimum,
            BrakeMaximum = value.BrakeMaximum,
            BrakeDeadzone = value.BrakeDeadzone,
            BrakeCurve = value.BrakeCurve
        };
    }

    private void ResponseSetting_ValueChanged(object sender, RoutedEventArgs e)
    {
        if (!_windowInitialized || SteeringGraph is null || DeadzoneBox is null)
            return;
        DeadzoneBox.Text = SteeringDeadzoneSlider.Value.ToString(CultureInfo.InvariantCulture);
        UpdateResponseSettings();
    }

    private void ResponseGraph_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_windowInitialized && SteeringGraph is not null)
            UpdateResponseSettings();
    }

    private void UpdateResponseSettings()
    {
        SteeringSensitivityValue.Text = $"{SteeringSensitivitySlider.Value:0.00}x";
        SteeringDeadzoneValue.Text = $"{SteeringDeadzoneSlider.Value:P0}";
        SteeringCurveValue.Text = $"{SteeringCurveSlider.Value:0.00}";
        ThrottleDeadzoneValue.Text = $"{ThrottleDeadzoneSlider.Value:P0}";
        ThrottleCurveValue.Text = $"{ThrottleCurveSlider.Value:0.00}";
        BrakeDeadzoneValue.Text = $"{BrakeDeadzoneSlider.Value:P0}";
        BrakeCurveValue.Text = $"{BrakeCurveSlider.Value:0.00}";
        DrawResponseGraph(SteeringGraph, SteeringCurveSlider.Value, SteeringDeadzoneSlider.Value,
            SteeringSensitivitySlider.Value, InvertSteeringCheckBox.IsChecked == true, true);
        DrawResponseGraph(ThrottleGraph, ThrottleCurveSlider.Value, ThrottleDeadzoneSlider.Value, 1, false, false);
        DrawResponseGraph(BrakeGraph, BrakeCurveSlider.Value, BrakeDeadzoneSlider.Value, 1, false, false);
    }

    private static void DrawResponseGraph(Canvas canvas, double curve, double deadzone,
        double sensitivity, bool invert, bool steering)
    {
        canvas.Children.Clear();
        var width = Math.Max(1, canvas.ActualWidth);
        var height = Math.Max(1, canvas.ActualHeight);
        var points = new PointCollection();
        for (var i = 0; i <= 64; i++)
        {
            var x = i / 64.0;
            var magnitude = x <= deadzone ? 0 : Math.Pow(
                Math.Clamp((x - deadzone) / (1 - deadzone) * sensitivity, 0, 1), curve);
            var y = steering && invert ? 0.5 + magnitude * 0.5 : 1 - magnitude;
            if (steering && !invert)
                y = 0.5 - magnitude * 0.5;
            points.Add(new Point(x * width, y * height));
        }
        canvas.Children.Add(new Polyline
        {
            Points = points,
            Stroke = Brushes.Gainsboro,
            StrokeThickness = 2
        });
    }

    private static ushort ParseUShort(System.Windows.Controls.TextBox box, string label)
    {
        if (!ushort.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"{label} must be a whole number from 0 to 65535.");
        return value;
    }

    private void UpdateInput(WheelReport report)
    {
        // Visualize the calibrated values that are actually sent to HIDMaestro,
        // rather than the uncalibrated physical sensor ranges.
        var encoded = HidWheelReportEncoder.Encode(report, _calibration);
        var steeringAxis = BinaryPrimitives.ReadInt16LittleEndian(encoded.AsSpan(0, 2));
        var throttleAxis = BinaryPrimitives.ReadInt16LittleEndian(encoded.AsSpan(2, 2));
        var brakeAxis = BinaryPrimitives.ReadUInt16LittleEndian(encoded.AsSpan(4, 2));

        var steering = steeringAxis < 0
            ? steeringAxis / 32768.0
            : steeringAxis / 32767.0;
        var throttle = ((int)throttleAxis - short.MinValue) / 65535.0 * 100.0;
        var brake = brakeAxis / 65535.0 * 100.0;

        SetValueWithRaw(SteeringValue, report.SteeringRaw,
            steering.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture));
        SteeringBar.Value = (steering + 1.0) * 50.0;
        SetValueWithRaw(ThrottleValue, report.ThrottleRaw, $"{throttle:0.0}%");
        ThrottleBar.Value = throttle;
        SetValueWithRaw(BrakeValue, report.BrakeRaw, $"{brake:0.0}%");
        BrakeBar.Value = brake;
        RawValuesText.Text =
            $"RAW  /  STEER {report.SteeringRaw}  /  THROTTLE {report.ThrottleRaw}  /  BRAKE {report.BrakeRaw}";

        UpdateButtonIndicators(report);
    }

    private static void SetValueWithRaw(System.Windows.Controls.TextBlock target, ushort raw, string value)
    {
        target.Inlines.Clear();
        target.Inlines.Add(new System.Windows.Documents.Run($"({raw}) ")
        {
            Foreground = System.Windows.Media.Brushes.Gray,
            FontSize = 10
        });
        target.Inlines.Add(new System.Windows.Documents.Run(value)
        {
            Foreground = System.Windows.Media.Brushes.White
        });
    }

    private void UpdateButtonIndicators(WheelReport report)
    {
        SetButtonIndicator(ButtonAIndicator, "A", report.A);
        SetButtonIndicator(ButtonBIndicator, "B", report.B);
        SetButtonIndicator(ButtonXIndicator, "X", report.X);
        SetButtonIndicator(ButtonYIndicator, "Y", report.Y);
        SetButtonIndicator(ButtonStartIndicator, "Start", report.Start);
        SetButtonIndicator(ButtonBackIndicator, "Back", report.Back);
        SetButtonIndicator(ButtonUpIndicator, "D-pad ↑", report.Up);
        SetButtonIndicator(ButtonDownIndicator, "D-pad ↓", report.Down);
        SetButtonIndicator(ButtonLeftIndicator, "D-pad ←", report.Left);
        SetButtonIndicator(ButtonRightIndicator, "D-pad →", report.Right);
        SetButtonIndicator(ButtonLeftPaddleIndicator, "Left paddle", report.LeftPaddle);
        SetButtonIndicator(ButtonRightPaddleIndicator, "Right paddle", report.RightPaddle);
    }

    private static void SetButtonIndicator(System.Windows.Controls.TextBlock indicator, string name, bool pressed)
    {
        indicator.Text = $"{name} · {(pressed ? "PRESSED" : "released")}";
        indicator.Foreground = pressed
            ? System.Windows.Media.Brushes.White
            : System.Windows.Media.Brushes.Gray;
    }

    private void SetCalibrationControlsEnabled(bool enabled)
    {
        SteeringMinBox.IsEnabled = enabled;
        SteeringCenterBox.IsEnabled = enabled;
        SteeringMaxBox.IsEnabled = enabled;
        DeadzoneBox.IsEnabled = enabled;
        ThrottleMinBox.IsEnabled = enabled;
        ThrottleMaxBox.IsEnabled = enabled;
        BrakeMinBox.IsEnabled = enabled;
        BrakeMaxBox.IsEnabled = enabled;
        ApplyCalibrationButton.IsEnabled = enabled;
    }

    protected override async void OnClosed(EventArgs e)
    {
        _cancellation?.Cancel();
        if (_inputTask is not null)
        {
            try { await _inputTask; }
            catch (OperationCanceledException) { }
        }

        _controllerSession?.Dispose();
        _cancellation?.Dispose();
        base.OnClosed(e);
    }
}