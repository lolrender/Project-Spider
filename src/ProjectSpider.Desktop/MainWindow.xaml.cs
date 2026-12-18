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
    private bool _updatingCalibrationControls;
    private bool _loadingProfiles;
    private bool _wizardActive;
    private CalibrationWindow? _calibrationWindow;
    private int _wizardStep;
    private WheelReport? _latestReport;
    private readonly WheelTelemetryBuffer _telemetry = new(360);
    private readonly Queue<DateTimeOffset> _recentInputReports = new();
    private readonly System.Windows.Threading.DispatcherTimer _telemetryTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };
    private double _telemetrySteering, _telemetryThrottle, _telemetryBrake;
    private bool _hasTelemetryValue;
    private int _telemetryUiCounter;
    private DateTimeOffset? _lastPhysicalInputAt;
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

        _input.ReportReceived += report =>
        {
            try
            {
                _controllerSession?.Submit(report);
            }
            catch (Exception exception)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                    StatusText.Text = $"Virtual wheel report failed: {exception.Message}"));
            }

            Dispatcher.BeginInvoke(new Action(() => UpdateInput(report)));
        };
        SetCalibrationControlsEnabled(true);
        LoadSavedProfiles();
        UpdateResponseSettings();
        RefreshProfileSelector();

        // Keep the oscilloscope on a steady 30 Hz sampling clock instead of
        // tying its animation cadence to the wheel's variable report stream.
        _telemetryTimer.Tick += TelemetryTimer_Tick;
        _telemetryTimer.Start();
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
            _controllerSession?.UpdateCalibration(_calibration);
            SaveProfiles();
            StatusText.Text = $"Response settings saved to '{_activeProfile}' and applied live.";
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
        _updatingCalibrationControls = true;
        try
        {
            SteeringSensitivitySlider.Value = value.SteeringSensitivity;
            SteeringDeadzoneSlider.Value = value.SteeringDeadzone;
            SteeringCurveSlider.Value = value.SteeringResponseCurve;
            InvertSteeringCheckBox.IsChecked = value.InvertSteering;
            ThrottleDeadzoneSlider.Value = value.ThrottleDeadzone;
            ThrottleCurveSlider.Value = value.ThrottleCurve;
            BrakeDeadzoneSlider.Value = value.BrakeDeadzone;
            BrakeCurveSlider.Value = value.BrakeCurve;
        }
        finally
        {
            _updatingCalibrationControls = false;
        }

        UpdateResponseSettings();
        _controllerSession?.UpdateCalibration(value);
    }

    private void RefreshProfileSelector()
    {
        _loadingProfiles = true;
        ProfileComboBox.ItemsSource = _profiles.Keys.OrderBy(x => x).ToList();
        ProfileComboBox.SelectedItem = _activeProfile;
        DeleteProfileButton.IsEnabled = _profiles.Count > 1;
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
        StatusText.Text = $"Loaded profile '{name}' and applied it live.";
    }

    private void SaveProfileButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _calibration = BuildCalibrationFromControls(
                _calibration.SteeringMinimum, _calibration.SteeringCenter, _calibration.SteeringMaximum,
                _calibration.ThrottleMinimum, _calibration.ThrottleMaximum,
                _calibration.BrakeMinimum, _calibration.BrakeMaximum);
            _profiles[_activeProfile] = _calibration;
            _controllerSession?.UpdateCalibration(_calibration);
            SaveProfiles();
            StatusText.Text = $"Saved changes to '{_activeProfile}'.";
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Could not save profile",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NewProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NewProfileNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Enter a name for the new profile first.",
                "Create profile", MessageBoxButton.OK, MessageBoxImage.Information);
            NewProfileNameBox.Focus();
            return;
        }

        if (_profiles.ContainsKey(name))
        {
            MessageBox.Show(this, "A profile with that name already exists. Choose a different name.",
                "Create profile", MessageBoxButton.OK, MessageBoxImage.Information);
            NewProfileNameBox.SelectAll();
            NewProfileNameBox.Focus();
            return;
        }

        _profiles[name] = _calibration;
        _activeProfile = name;
        _controllerSession?.UpdateCalibration(_calibration);
        SaveProfiles();
        RefreshProfileSelector();
        NewProfileNameBox.Clear();
        StatusText.Text = $"Created '{name}' from the current settings. It is now the active profile.";
    }

    private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (_profiles.Count <= 1)
        {
            MessageBox.Show(this, "Project Spider needs at least one profile. Create another profile before deleting this one.",
                "Cannot delete profile", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var name = _activeProfile;
        if (MessageBox.Show(this, $"Delete the profile '{name}'? This cannot be undone.",
            "Delete profile", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _profiles.Remove(name);
        _activeProfile = _profiles.Keys.OrderBy(value => value).First();
        _calibration = _profiles[_activeProfile];
        ApplyCalibrationToControls(_calibration);
        RefreshProfileSelector();
        SaveProfiles();
        StatusText.Text = $"Deleted '{name}'. Switched to '{_activeProfile}'.";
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
        if (_wizardActive)
            return;

        if (ConnectionText.Text != "Connected" || _latestReport is null)
        {
            MessageBox.Show(this,
                "Start the wheel engine and connect the Ferrari 458 Spider before beginning calibration.",
                "Wheel not connected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _wizardActive = true;
        _wizardStep = 1;
        _wizardThrottleMinimum = WheelReport.PedalMaximum;
        _wizardThrottleMaximum = 0;
        _wizardBrakeMinimum = WheelReport.PedalMaximum;
        _wizardBrakeMaximum = 0;

        var window = new CalibrationWindow { Owner = this };
        _calibrationWindow = window;
        window.NextRequested += CalibrationWizard_NextRequested;
        window.DoneRequested += (_, _) => window.Close();
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_calibrationWindow, window))
                _calibrationWindow = null;
            _wizardActive = false;
            SetCalibrationControlsEnabled(true);
        };

        SetCalibrationControlsEnabled(true);
        window.UpdateLiveInputs(_latestReport.ThrottleRaw, _latestReport.BrakeRaw,
            _latestReport.SteeringRaw, WheelReport.PedalMaximum);
        ShowWizardStep();
        window.Show();
        window.Activate();
    }

    private void CalibrationWizard_NextRequested(object? sender, EventArgs e)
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
                    _calibrationWindow?.SetCaptureText(
                        "Not enough throttle movement detected. Fully press and release the pedal, then select Capture / Next.");
                    return;
                }
                _wizardBrakeMinimum = WheelReport.PedalMaximum;
                _wizardBrakeMaximum = 0;
                _wizardStep = 6;
                break;
            case 6:
                if (_wizardBrakeMaximum - _wizardBrakeMinimum < 50)
                {
                    _calibrationWindow?.SetCaptureText(
                        "Not enough brake movement detected. Fully press and release the pedal, then select Finish Calibration.");
                    return;
                }
                FinishCalibrationWizard();
                return;
        }

        ShowWizardStep();
    }

    private void ShowWizardStep()
    {
        if (_calibrationWindow is null)
            return;

        string title;
        string instruction;
        string capture;

        switch (_wizardStep)
        {
            case 1:
                title = "Connection check";
                instruction = "Your wheel is connected and sending input. Select Next to begin.";
                capture = "Wheel connection is confirmed. Continue to the steering center step.";
                break;
            case 2:
                title = "Center the wheel";
                instruction = "Release the wheel and both pedals. Keep the wheel centered and pedals fully released, then select Capture / Next.";
                capture = "Ready to capture the steering center position.";
                break;
            case 3:
                title = "Full-left steering";
                instruction = "Turn the wheel fully LEFT and hold it there. Select Capture / Next.";
                capture = "Ready to capture the full-left steering limit.";
                break;
            case 4:
                title = "Full-right steering";
                instruction = "Turn the wheel fully RIGHT and hold it there. Select Capture / Next.";
                capture = "Ready to capture the full-right steering limit.";
                break;
            case 5:
                title = "Throttle range";
                instruction = "Press the throttle fully, then release it fully. The live bar should move through its full range before you select Capture / Next.";
                capture = $"THROTTLE RAW RANGE  {_wizardThrottleMinimum} - {_wizardThrottleMaximum}";
                break;
            case 6:
                title = "Brake range";
                instruction = "Press the brake fully, then release it fully. The live bar should move through its full range before you select Finish Calibration.";
                capture = $"BRAKE RAW RANGE  {_wizardBrakeMinimum} - {_wizardBrakeMaximum}";
                break;
            default:
                title = "Calibration";
                instruction = "";
                capture = "";
                break;
        }

        _calibrationWindow.SetStep(_wizardStep, title, instruction, capture,
            _wizardStep == 6 ? "FINISH CALIBRATION" : (_wizardStep == 1 ? "NEXT" : "CAPTURE / NEXT"));
    }

    private void FinishCalibrationWizard()
    {
        if (_wizardSteeringMinimum >= _wizardCenter || _wizardCenter >= _wizardSteeringMaximum)
        {
            _calibrationWindow?.SetCaptureText(
                "Steering readings were not in left < center < right order. Close this window and restart calibration.");
            return;
        }

        try
        {
            _calibration = BuildCalibrationFromControls(
                _wizardSteeringMinimum, _wizardCenter, _wizardSteeringMaximum,
                _wizardThrottleMinimum, _wizardThrottleMaximum,
                _wizardBrakeMinimum, _wizardBrakeMaximum);
            _profiles[_activeProfile] = _calibration;
            _controllerSession?.UpdateCalibration(_calibration);
            SaveProfiles();
            _wizardActive = false;
            SetCalibrationControlsEnabled(true);

            var summary =
                $"ACTIVE PROFILE  {_activeProfile}\n" +
                $"STEERING  LEFT {_wizardSteeringMinimum}  CENTER {_wizardCenter}  RIGHT {_wizardSteeringMaximum}\n" +
                $"THROTTLE  MIN {_wizardThrottleMinimum}  MAX {_wizardThrottleMaximum}\n" +
                $"BRAKE  MIN {_wizardBrakeMinimum}  MAX {_wizardBrakeMaximum}\n\n" +
                "Saved and applied to the active virtual wheel.";
            _calibrationWindow?.ShowComplete(summary);
            StatusText.Text = $"Calibration saved to '{_activeProfile}' and applied live.";
        }
        catch (Exception exception)
        {
            _calibrationWindow?.SetCaptureText($"Calibration could not be saved: {exception.Message}");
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
        _controllerSession?.UpdateCalibration(_calibration);
        SaveProfiles();
        StatusText.Text = $"Defaults restored for '{_activeProfile}' and applied live.";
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
        if (!_windowInitialized || _updatingCalibrationControls || SteeringGraph is null)
            return;

        UpdateResponseSettings();
        try
        {
            _calibration = BuildCalibrationFromControls(
                _calibration.SteeringMinimum, _calibration.SteeringCenter, _calibration.SteeringMaximum,
                _calibration.ThrottleMinimum, _calibration.ThrottleMaximum,
                _calibration.BrakeMinimum, _calibration.BrakeMaximum);
            _controllerSession?.UpdateCalibration(_calibration);
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Settings could not be applied: {exception.Message}";
        }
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

        const double left = 9;
        const double right = 9;
        const double top = 8;
        const double bottom = 8;
        var plotWidth = Math.Max(1, width - left - right);
        var plotHeight = Math.Max(1, height - top - bottom);

        var gridBrush = new SolidColorBrush(Color.FromRgb(39, 43, 51));
        for (var i = 1; i < 4; i++)
        {
            var gx = left + plotWidth * i / 4.0;
            var gy = top + plotHeight * i / 4.0;
            canvas.Children.Add(new Line
            {
                X1 = gx, X2 = gx, Y1 = top, Y2 = top + plotHeight,
                Stroke = gridBrush, StrokeThickness = i == 2 && steering ? 1.2 : 0.8
            });
            canvas.Children.Add(new Line
            {
                X1 = left, X2 = left + plotWidth, Y1 = gy, Y2 = gy,
                Stroke = gridBrush, StrokeThickness = 0.8
            });
        }

        var response = new PointCollection();
        var defaultResponse = new PointCollection();
        for (var i = 0; i <= 128; i++)
        {
            var x = i / 128.0;
            var input = steering ? x * 2.0 - 1.0 : x;
            var magnitude = Math.Abs(input);
            var shaped = magnitude <= deadzone
                ? 0
                : Math.Pow(Math.Clamp(
                    (magnitude - deadzone) / (1.0 - deadzone) * sensitivity, 0, 1), curve);
            var output = Math.CopySign(shaped, input);
            if (steering && invert)
                output = -output;

            var currentY = steering
                ? top + (1.0 - (output + 1.0) / 2.0) * plotHeight
                : top + (1.0 - shaped) * plotHeight;
            var defaultY = top + (1.0 - x) * plotHeight;
            var graphX = left + x * plotWidth;
            response.Add(new Point(graphX, currentY));
            defaultResponse.Add(new Point(graphX, defaultY));
        }

        // Draw the fixed stock/linear reference first so the tuned response
        // is layered over it, keeping the dashed guide behind the active curve.
        canvas.Children.Add(new Polyline
        {
            Points = defaultResponse,
            Stroke = new SolidColorBrush(Color.FromRgb(168, 173, 184)),
            StrokeThickness = 1.25,
            Opacity = 0.82,
            StrokeDashArray = new DoubleCollection { 3.5, 3 },
            StrokeLineJoin = PenLineJoin.Round
        });

        // Dark under-stroke gives the active response a little depth without
        // changing the graph's values or the response sent to the wheel.
        canvas.Children.Add(new Polyline
        {
            Points = response,
            Stroke = new SolidColorBrush(Color.FromRgb(112, 20, 32)),
            StrokeThickness = 5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
        canvas.Children.Add(new Polyline
        {
            Points = response,
            Stroke = new SolidColorBrush(Color.FromRgb(240, 68, 82)),
            StrokeThickness = 2.5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });

        canvas.Children.Add(new Rectangle
        {
            Width = plotWidth,
            Height = plotHeight,
            Stroke = new SolidColorBrush(Color.FromRgb(51, 56, 66)),
            StrokeThickness = 0.8,
            IsHitTestVisible = false
        });
        Canvas.SetLeft(canvas.Children[^1], left);
        Canvas.SetTop(canvas.Children[^1], top);
    }
    private void UpdateInput(WheelReport report)
    {
        _latestReport = report;
        _calibrationWindow?.UpdateLiveInputs(report.ThrottleRaw, report.BrakeRaw,
            report.SteeringRaw, WheelReport.PedalMaximum);

        if (_wizardActive && _wizardStep == 5)
        {
            _wizardThrottleMinimum = Math.Min(_wizardThrottleMinimum, report.ThrottleRaw);
            _wizardThrottleMaximum = Math.Max(_wizardThrottleMaximum, report.ThrottleRaw);
            _calibrationWindow?.SetCaptureText($"THROTTLE RAW RANGE  {_wizardThrottleMinimum} - {_wizardThrottleMaximum}");
        }
        else if (_wizardActive && _wizardStep == 6)
        {
            _wizardBrakeMinimum = Math.Min(_wizardBrakeMinimum, report.BrakeRaw);
            _wizardBrakeMaximum = Math.Max(_wizardBrakeMaximum, report.BrakeRaw);
            _calibrationWindow?.SetCaptureText($"BRAKE RAW RANGE  {_wizardBrakeMinimum} - {_wizardBrakeMaximum}");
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

        _telemetrySteering = steering;
        _telemetryThrottle = throttle;
        _telemetryBrake = brake;
        _hasTelemetryValue = true;
        _lastPhysicalInputAt = DateTimeOffset.UtcNow;
        _recentInputReports.Enqueue(_lastPhysicalInputAt.Value);

        SetValueWithRaw(SteeringValue, report.SteeringRaw,
            steering.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture));
        SteeringBar.Value = (steering + 1.0) * 50.0;
        SetValueWithRaw(ThrottleValue, report.ThrottleRaw, $"{throttle:0.0}%");
        ThrottleBar.Value = throttle;
        SetValueWithRaw(BrakeValue, report.BrakeRaw, $"{brake:0.0}%");
        BrakeBar.Value = brake;
        UpdateButtonIndicators(report);
    }

    private void TelemetryTimer_Tick(object? sender, EventArgs e)
    {
        var now = DateTimeOffset.UtcNow;
        while (_recentInputReports.Count > 0 && now - _recentInputReports.Peek() > TimeSpan.FromSeconds(1))
            _recentInputReports.Dequeue();

        if (_hasTelemetryValue)
            _telemetry.Add(_telemetrySteering, _telemetryThrottle, _telemetryBrake);

        // Render at 15 Hz while sampling at 30 Hz: smooth motion without
        // rebuilding the graph for every individual USB report.
        if (++_telemetryUiCounter >= 2)
        {
            _telemetryUiCounter = 0;
            RefreshTelemetryDiagnostics();
        }
    }

    private void TelemetryGraph_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_windowInitialized)
            DrawTelemetryGraph();
    }

    private void RefreshTelemetryDiagnostics()
    {
        var samples = _telemetry.Snapshot();
        var reportsPerSecond = _recentInputReports.Count;
        TelemetrySampleCountText.Text = $"{samples.Length} samples";
        TelemetryRateText.Text = $"{reportsPerSecond} reports/sec";
        TelemetryAgeText.Text = _lastPhysicalInputAt is null
            ? "Waiting for input"
            : $"{(DateTimeOffset.UtcNow - _lastPhysicalInputAt.Value).TotalMilliseconds:0} ms ago";
        TelemetryBufferText.Text = $"{samples.Length} / 360 samples";
        DrawTelemetryGraph();
    }

    private void DrawTelemetryGraph()
    {
        if (TelemetryGraph is null)
            return;

        TelemetryGraph.Children.Clear();
        var samples = _telemetry.Snapshot();
        var width = Math.Max(1, TelemetryGraph.ActualWidth);
        var height = Math.Max(1, TelemetryGraph.ActualHeight);
        const double left = 8;
        const double right = 8;
        var plotWidth = Math.Max(1, width - left - right);
        var laneHeight = height / 3.0;
        var gridBrush = new SolidColorBrush(Color.FromRgb(43, 48, 58));

        for (var lane = 0; lane <= 3; lane++)
        {
            var y = lane * laneHeight;
            TelemetryGraph.Children.Add(new Line
            {
                X1 = left, X2 = left + plotWidth, Y1 = y, Y2 = y,
                Stroke = gridBrush, StrokeThickness = 0.8
            });
        }

        for (var division = 1; division < 8; division++)
        {
            var x = left + plotWidth * division / 8.0;
            TelemetryGraph.Children.Add(new Line
            {
                X1 = x, X2 = x, Y1 = 0, Y2 = height,
                Stroke = gridBrush, StrokeThickness = 0.6,
                Opacity = 0.7
            });
        }

        if (samples.Length < 2)
            return;

        var steeringPoints = new PointCollection();
        var throttlePoints = new PointCollection();
        var brakePoints = new PointCollection();
        for (var i = 0; i < samples.Length; i++)
        {
            var x = left + i / (double)(samples.Length - 1) * plotWidth;
            var steeringY = laneHeight * 0.5 - samples[i].Steering * laneHeight * 0.42;
            var throttleY = laneHeight + laneHeight * (1.0 - samples[i].Throttle / 100.0) * 0.84 + laneHeight * 0.08;
            var brakeY = laneHeight * 2 + laneHeight * (1.0 - samples[i].Brake / 100.0) * 0.84 + laneHeight * 0.08;
            steeringPoints.Add(new Point(x, steeringY));
            throttlePoints.Add(new Point(x, throttleY));
            brakePoints.Add(new Point(x, brakeY));
        }

        AddTelemetryTrace(steeringPoints, Color.FromRgb(240, 68, 82), 2.0);
        AddTelemetryTrace(throttlePoints, Color.FromRgb(230, 230, 230), 1.6);
        AddTelemetryTrace(brakePoints, Color.FromRgb(140, 150, 168), 1.6);
    }

    private void AddTelemetryTrace(PointCollection points, Color color, double thickness)
    {
        TelemetryGraph.Children.Add(new Polyline
        {
            Points = points,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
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
        // Calibration and response controls now update the live output safely,
        // so the wheel can remain running while settings or profiles are edited.
        SteeringSensitivitySlider.IsEnabled = true;
        SteeringDeadzoneSlider.IsEnabled = true;
        SteeringCurveSlider.IsEnabled = true;
        InvertSteeringCheckBox.IsEnabled = true;
        ThrottleDeadzoneSlider.IsEnabled = true;
        ThrottleCurveSlider.IsEnabled = true;
        BrakeDeadzoneSlider.IsEnabled = true;
        BrakeCurveSlider.IsEnabled = true;
        ProfileComboBox.IsEnabled = true;
        NewProfileNameBox.IsEnabled = true;
        DeleteProfileButton.IsEnabled = _profiles.Count > 1;
        WizardStartButton.IsEnabled = _calibrationWindow is null;
    }

    protected override async void OnClosed(EventArgs e)
    {
        _calibrationWindow?.Close();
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