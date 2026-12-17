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
        NextButton.Content = nextButtonText;
        NextButton.IsEnabled = true;
    }

    public void SetCaptureText(string text)
    {
        CaptureText.Text = text;
    }

    public void UpdateLiveInputs(ushort throttle, ushort brake, ushort steering, ushort pedalMaximum)
    {
        var maximum = Math.Max(1, (int)pedalMaximum);
        ThrottleProgressBar.Value = Math.Clamp(throttle / (double)maximum * 100.0, 0.0, 100.0);
        BrakeProgressBar.Value = Math.Clamp(brake / (double)maximum * 100.0, 0.0, 100.0);
        ThrottleRawText.Text = $"{throttle} / {pedalMaximum}";
        BrakeRawText.Text = $"{brake} / {pedalMaximum}";
        SteeringRawText.Text = steering.ToString();
        SteeringProgressBar.Value = steering;
    }

    public void ShowComplete(string summary)
    {
        _completed = true;
        StepText.Text = "CALIBRATION COMPLETE";
        StepProgressBar.Value = 6;
        InstructionText.Text = "All six stages are complete. Your captured ranges have been saved and applied.";
        CaptureText.Text = summary;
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
