using System.Windows;

namespace ProjectSpider.Desktop;

public partial class CalibrationWindow : Window
{
    private bool _completed;

    public event EventHandler? NextRequested;
    public event EventHandler? DoneRequested;

    public CalibrationWindow()
    {
        InitializeComponent();
    }

    public void SetStep(int step, string title, string instruction,
        string captureText, string nextButtonText)
    {
        StepText.Text = $"STEP {step} OF 6  ·  {title.ToUpperInvariant()}";
        StepProgressBar.Value = Math.Clamp(step, 0, 6);
        InstructionText.Text = instruction;
        CaptureText.Text = captureText;
        ShowActiveGauge(step);
        NextButton.Content = nextButtonText;
        NextButton.IsEnabled = true;
    }

    public void SetCaptureText(string text)
    {
        CaptureText.Text = text;
    }

    private void ShowActiveGauge(int step)
    {
        ConnectionCheckPanel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        SteeringGaugePanel.Visibility = step >= 2 && step <= 4 ? Visibility.Visible : Visibility.Collapsed;
        ThrottleGaugePanel.Visibility = step == 5 ? Visibility.Visible : Visibility.Collapsed;
        BrakeGaugePanel.Visibility = step == 6 ? Visibility.Visible : Visibility.Collapsed;
        CompletionPanel.Visibility = Visibility.Collapsed;
    }

    public void UpdateLiveInputs(ushort throttle, ushort brake, ushort steering, ushort pedalMaximum)
    {
        var maximum = Math.Max(1, (int)pedalMaximum);
        var throttlePercent = Math.Clamp(throttle / (double)maximum * 100.0, 0.0, 100.0);
        var brakePercent = Math.Clamp(brake / (double)maximum * 100.0, 0.0, 100.0);
        var steeringPercent = Math.Clamp(steering / 65535.0 * 100.0, 0.0, 100.0);

        ThrottleProgressBar.Value = throttlePercent;
        BrakeProgressBar.Value = brakePercent;
        SteeringProgressBar.Value = steeringPercent;
        ThrottleValueText.Text = $"{throttlePercent:0.0}%";
        BrakeValueText.Text = $"{brakePercent:0.0}%";
        SteeringValueText.Text = steering.ToString();
    }

    public void ShowComplete(string summary)
    {
        _completed = true;
        StepText.Text = "CALIBRATION COMPLETE";
        StepProgressBar.Value = 6;
        InstructionText.Text = "All six stages are complete. Your captured ranges have been saved and applied.";
        CaptureText.Text = summary;
        ConnectionCheckPanel.Visibility = Visibility.Collapsed;
        SteeringGaugePanel.Visibility = Visibility.Collapsed;
        ThrottleGaugePanel.Visibility = Visibility.Collapsed;
        BrakeGaugePanel.Visibility = Visibility.Collapsed;
        CompletionPanel.Visibility = Visibility.Visible;
        NextButton.Content = "DONE";
        CancelButton.Visibility = Visibility.Collapsed;
    }

    private void NextButton_Click(object sender, RoutedEventArgs e)
    {
        if (_completed)
            DoneRequested?.Invoke(this, EventArgs.Empty);
        else
            NextRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
