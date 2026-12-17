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
    private bool _loadingProfiles;
    private bool _wizardActive;
    private int _wizardStep;
    private WheelReport? _latestReport;
    private string _activeProfile = "Default";
    private readonly Dictionary<string, WheelCalibration> _profiles = new(StringComparer.OrdinalIgnoreCase);
    private ushort _wizardCenter, _wizardSteeringMinimum, _wizardSteeringMaximum;
    private ushort _wizardThrottleMinimum, _wizardThrottleMaximum;
    private ushort _wizardBrakeMinimum, _wizardBrakeMaximum;
    private static readonly string SettingsDirectory = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectSpider");
    private static readonly string SettingsPath = System.IO.Path.Combine(SettingsDirectory, "settings.json");
    private static readonly string ProfilesPath = System.IO.Path.Combine(SettingsDirectory, "profiles.json");
    private static readonly string ActiveProfilePath = System.IO.Path.Combine(SettingsDirectory, "active-profile.txt");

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
        LoadSavedProfiles();
        UpdateResponseSettings();
        RefreshProfileSelector();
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

    private string _activeProfileName => _activeProfile;

    private void ApplyCalibrationButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _calibration = BuildCalibrationFromControls(
                _calibration.SteeringMinimum, _calibration.SteeringCenter, _calibration.SteeringMaximum,
                _calibration.ThrottleMinimum, _calibration.ThrottleMaximum,
                _calibration.BrakeMinimum, _calibration.BrakeMaximum);
            _profiles[_activeProfile] = _calibration;
            SaveProfiles();
            StatusText.Text = $"Response settings saved to '{_activeProfile}'. Restart the wheel engine to apply them.";
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Invalid settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private WheelCalibration BuildCalibrationFromControls(
        ushort steeringMinimum, ushort steeringCenter, ushort steeringMaximum,
        ushort throttleMinimum, ushort throttleMaximum, ushort brakeMinimum, ushort brakeMaximum) =>
        new(steeringMinimum, steeringCenter, steeringMaximum, SteeringDeadzoneSlider.Value,
            throttleMinimum, throttleMaximum, brakeMinimum, brakeMaximum,
            SteeringSensitivitySlider.Value, SteeringCurveSlider.Value,
            InvertSteeringCheckBox.IsChecked == true,
            ThrottleDeadzoneSlider.Value, ThrottleCurveSlider.Value,
            BrakeDeadzoneSlider.Value, BrakeCurveSlider.Value);

    private void LoadSavedProfiles()
    {
        _profiles.Clear();
        try
        {
            if (File.Exists(SettingsPath))
            {
                var legacy = JsonSerializer.Deserialize<CalibrationSettings>(File.ReadAllText(SettingsPath));
                if (legacy is not null && legacy.Version == 1)
                    _profiles["Default"] = legacy.ToCalibration();
            }

            if (File.Exists(ProfilesPath))
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, CalibrationSettings>>(File.ReadAllText(ProfilesPath));
                if (saved is not null)
                    foreach (var pair in saved)
                        try { _profiles[pair.Key] = pair.Value.ToCalibration(); } catch { }
            }
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Saved profiles could not be loaded: {exception.Message}";
        }

        if (_profiles.Count == 0)
            _profiles["Default"] = WheelCalibration.Default;

        var requestedProfile = File.Exists(ActiveProfilePath) ? File.ReadAllText(ActiveProfilePath).Trim() : "Default";
        _activeProfile = _profiles.ContainsKey(requestedProfile)
            ? requestedProfile
            : (_profiles.ContainsKey("Default") ? "Default" : _profiles.Keys.OrderBy(x => x).First());
        _calibration = _profiles[_activeProfile];
        ApplyCalibrationToControls(_calibration);
    }

    private void ApplyCalibrationToControls(WheelCalibration value)
    {
        SteeringSensitivitySlider.Value = value.SteeringSensitivity;
        SteeringDeadzoneSlider.Value = value.SteeringDeadzone;
        SteeringCurveSlider.Value = value.SteeringResponseCurve;
        InvertSteeringCheckBox.IsChecked = value.InvertSteering;
        ThrottleDeadzoneSlider.Value = value.ThrottleDeadzone;
        ThrottleCurveSlider.Value = value.ThrottleCurve;
        BrakeDeadzoneSlider.Value = value.BrakeDeadzone;
        BrakeCurveSlider.Value = value.BrakeCurve;
        UpdateResponseSettings();
    }

    private void RefreshProfileSelector()
    {
        _loadingProfiles = true;
        ProfileComboBox.ItemsSource = _profiles.Keys.OrderBy(x => x).ToList();
        ProfileComboBox.SelectedItem = _activeProfile;
        ProfileNameBox.Text = _activeProfile;
        _loadingProfiles = false;
    }

    private void ProfileComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_windowInitialized || _loadingProfiles ||
            ProfileComboBox.SelectedItem is not string name ||
            !_profiles.TryGetValue(name, out var profile))
            return;

        _activeProfile = name;
        _calibration = profile;
        ApplyCalibrationToControls(profile);
        StatusText.Text = $"Loaded profile '{name}'. Stop and restart the wheel engine to apply it.";
    }

    private void SaveProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Enter a profile name first.", "Save profile", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            _calibration = BuildCalibrationFromControls(
                _calibration.SteeringMinimum, _calibration.SteeringCenter, _calibration.SteeringMaximum,
                _calibration.ThrottleMinimum, _calibration.ThrottleMaximum,
                _calibration.BrakeMinimum, _calibration.BrakeMaximum);
            _profiles[name] = _calibration;
            _activeProfile = name;
            SaveProfiles();
            RefreshProfileSelector();
            StatusText.Text = $"Profile '{name}' saved.";
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Could not save profile", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NewProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || _profiles.ContainsKey(name))
        {
            MessageBox.Show(this, "Enter a profile name that is not already in use.", "New profile", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _profiles[name] = _calibration;
        _activeProfile = name;
        SaveProfiles();
        RefreshProfileSelector();
        StatusText.Text = $"Created profile '{name}'. Save changes to customize it.";
    }

    private void SaveProfiles()
    {
        Directory.CreateDirectory(SettingsDirectory);
        var data = _profiles.ToDictionary(pair => pair.Key,
            pair => CalibrationSettings.FromCalibration(pair.Value));
        var temporaryPath = ProfilesPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, ProfilesPath, true);
        File.WriteAllText(ActiveProfilePath, _activeProfile);
        SaveCalibration(_calibration);
    }

    private void SaveCalibration(WheelCalibration calibration)
    {
        Directory.CreateDirectory(SettingsDirectory);
        var document = CalibrationSettings.FromCalibration(calibration);
        var temporaryPath = SettingsPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, SettingsPath, true);
    }

    private void WizardStartButton_Click(object sender, RoutedEventArgs e)
    {
        if (ConnectionText.Text != "Connected" || _latestReport is null)
        {
            WizardStepText.Text = "WHEEL NOT CONNECTED";
            WizardInstructionText.Text = "Start the wheel engine and connect the Ferrari 458 Spider before beginning.";
            return;
        }

        _wizardActive = true;
        _wizardStep = 1;
        _wizardThrottleMinimum = WheelReport.PedalMaximum;
        _wizardThrottleMaximum = 0;
        _wizardBrakeMinimum = WheelReport.PedalMaximum;
        _wizardBrakeMaximum = 0;
        WizardStartButton.IsEnabled = false;
        WizardNextButton.IsEnabled = true;
        ShowWizardStep();
    }

    private void WizardNextButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_wizardActive || _latestReport is null)
            return;

        switch (_wizardStep)
        {
            case 1:
                _wizardStep = 2;
                break;
            case 2:
                _wizardCenter = _latestReport.SteeringRaw;
                _wizardStep = 3;
                break;
            case 3:
                _wizardSteeringMinimum = _latestReport.SteeringRaw;
                _wizardStep = 4;
                break;
            case 4:
                _wizardSteeringMaximum = _latestReport.SteeringRaw;
                _wizardThrottleMinimum = WheelReport.PedalMaximum;
                _wizardThrottleMaximum = 0;
                _wizardStep = 5;
                break;
            case 5:
                if (_wizardThrottleMaximum - _wizardThrottleMinimum < 50)
                {
                    WizardCaptureText.Text = "Not enough throttle movement detected. Fully press and release the pedal, then select Capture / Next.";
                    return;
                }
                _wizardBrakeMinimum = WheelReport.PedalMaximum;
                _wizardBrakeMaximum = 0;
                _wizardStep = 6;
                break;
            case 6:
                if (_wizardBrakeMaximum - _wizardBrakeMinimum < 50)
                {
                    WizardCaptureText.Text = "Not enough brake movement detected. Fully press and release the pedal, then select Finish.";
                    return;
                }
                FinishCalibrationWizard();
                return;
        }

        ShowWizardStep();
    }

    private void ShowWizardStep()
    {
        WizardProgressBar.Value = _wizardStep;
        WizardStepText.Text = $"STEP {_wizardStep} OF 6";
        WizardNextButton.Content = _wizardStep == 6 ? "FINISH CALIBRATION" : "CAPTURE / NEXT";
        WizardInstructionText.Text = _wizardStep switch
        {
            1 => "Confirm the wheel is connected and responding, then select Next.",
            2 => "Release the wheel and both pedals. Keep everything centered/resting, then select Capture / Next.",
            3 => "Turn the wheel fully LEFT and hold it there. Select Capture / Next.",
            4 => "Turn the wheel fully RIGHT and hold it there. Select Capture / Next.",
            5 => "Press the throttle fully, then release it fully. The wizard records the live minimum and maximum as you move it.",
            6 => "Press the brake fully, then release it fully. The wizard records the live minimum and maximum as you move it.",
            _ => ""
        };
        WizardCaptureText.Text = _wizardStep switch
        {
            1 => "Connection confirmed.",
            2 => "Ready to capture steering center.",
            3 => "Ready to capture full-left position.",
            4 => "Ready to capture full-right position.",
            5 => "Move throttle through its full travel.",
            6 => "Move brake through its full travel.",
            _ => ""
        };
    }

    private void FinishCalibrationWizard()
    {
        if (_wizardSteeringMinimum >= _wizardCenter || _wizardCenter >= _wizardSteeringMaximum)
        {
            WizardCaptureText.Text = "Steering values are not in left < center < right order. Restart calibration and repeat the steering steps.";
            return;
        }

        try
        {
            _calibration = BuildCalibrationFromControls(
                _wizardSteeringMinimum, _wizardCenter, _wizardSteeringMaximum,
                _wizardThrottleMinimum, _wizardThrottleMaximum,
                _wizardBrakeMinimum, _wizardBrakeMaximum);
            _profiles[_activeProfile] = _calibration;
            SaveProfiles();
            _wizardActive = false;
            WizardProgressBar.Value = 6;
            WizardStepText.Text = "CALIBRATION COMPLETE";
            WizardInstructionText.Text = "Captured ranges saved to the active profile. Stop and restart the wheel engine to apply them.";
            WizardCaptureText.Text =
                $"STEER  L {_wizardSteeringMinimum}  C {_wizardCenter}  R {_wizardSteeringMaximum}\n" +
                $"THROTTLE  MIN {_wizardThrottleMinimum}  MAX {_wizardThrottleMaximum}\n" +
                $"BRAKE  MIN {_wizardBrakeMinimum}  MAX {_wizardBrakeMaximum}";
            WizardNextButton.IsEnabled = false;
            WizardStartButton.IsEnabled = true;
            StatusText.Text = $"Calibration saved to '{_activeProfile}'. Restart the wheel engine to apply it.";
        }
        catch (Exception exception)
        {
            WizardCaptureText.Text = $"Calibration failed: {exception.Message}";
        }
    }

    private void RestoreDefaultsButton_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Restore the active profile's wheel and pedal settings to defaults?",
            "Restore defaults", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _calibration = WheelCalibration.Default;
        _profiles[_activeProfile] = _calibration;
        ApplyCalibrationToControls(_calibration);
        SaveProfiles();
        WizardProgressBar.Value = 0;
        WizardStepText.Text = "READY TO CALIBRATE";
        WizardInstructionText.Text = "Start the wheel engine and connect your Ferrari 458 Spider before beginning.";
        WizardCaptureText.Text = "No calibration data captured yet.";
        StatusText.Text = $"Defaults restored for '{_activeProfile}'.";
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
        if (!_windowInitialized || SteeringGraph is null)
            return;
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

        for (var i = 1; i < 4; i++)
        {
            var gx = width * i / 4.0;
            var gy = height * i / 4.0;
            canvas.Children.Add(new Line { X1 = gx, X2 = gx, Y1 = 0, Y2 = height,
                Stroke = new SolidColorBrush(Color.FromRgb(43, 47, 52)), StrokeThickness = 1 });
            canvas.Children.Add(new Line { X1 = 0, X2 = width, Y1 = gy, Y2 = gy,
                Stroke = new SolidColorBrush(Color.FromRgb(43, 47, 52)), StrokeThickness = 1 });
        }

        var baseline = new PointCollection();
        var response = new PointCollection();
        for (var i = 0; i <= 96; i++)
        {
            var x = i / 96.0;
            var input = steering ? x * 2.0 - 1.0 : x;
            var magnitude = Math.Abs(input);
            var shaped = magnitude <= deadzone ? 0 : Math.Pow(
                Math.Clamp((magnitude - deadzone) / (1.0 - deadzone) * sensitivity, 0, 1), curve);
            var output = Math.CopySign(shaped, input);
            if (steering && invert) output = -output;
            var y = steering ? (1.0 - (output + 1.0) / 2.0) * height : (1.0 - shaped) * height;
            response.Add(new Point(x * width, y));
            baseline.Add(new Point(x * width, (1.0 - x) * height));
        }

        canvas.Children.Add(new Polyline { Points = baseline,
            Stroke = new SolidColorBrush(Color.FromRgb(93, 99, 106)),
            StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 } });
        canvas.Children.Add(new Polyline { Points = response,
            Stroke = new SolidColorBrush(Color.FromRgb(92, 190, 170)),
            StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round });
    }

    private void UpdateInput(WheelReport report)
    {
        _latestReport = report;
        if (_wizardActive && _wizardStep == 5)
        {
            _wizardThrottleMinimum = Math.Min(_wizardThrottleMinimum, report.ThrottleRaw);
            _wizardThrottleMaximum = Math.Max(_wizardThrottleMaximum, report.ThrottleRaw);
            WizardCaptureText.Text = $"THROTTLE  MIN {_wizardThrottleMinimum}  MAX {_wizardThrottleMaximum}";
        }
        else if (_wizardActive && _wizardStep == 6)
        {
            _wizardBrakeMinimum = Math.Min(_wizardBrakeMinimum, report.BrakeRaw);
            _wizardBrakeMaximum = Math.Max(_wizardBrakeMaximum, report.BrakeRaw);
            WizardCaptureText.Text = $"BRAKE  MIN {_wizardBrakeMinimum}  MAX {_wizardBrakeMaximum}";
        }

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
        SteeringSensitivitySlider.IsEnabled = enabled;
        SteeringDeadzoneSlider.IsEnabled = enabled;
        SteeringCurveSlider.IsEnabled = enabled;
        InvertSteeringCheckBox.IsEnabled = enabled;
        ThrottleDeadzoneSlider.IsEnabled = enabled;
        ThrottleCurveSlider.IsEnabled = enabled;
        BrakeDeadzoneSlider.IsEnabled = enabled;
        BrakeCurveSlider.IsEnabled = enabled;
        ProfileComboBox.IsEnabled = enabled;
        ProfileNameBox.IsEnabled = enabled;
        WizardStartButton.IsEnabled = !_wizardActive;
        WizardNextButton.IsEnabled = _wizardActive;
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