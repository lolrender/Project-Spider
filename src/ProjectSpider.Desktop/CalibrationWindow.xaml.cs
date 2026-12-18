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
        ShowStepDiagram(step);
        NextButton.Content = nextButtonText;
        NextButton.IsEnabled = true;
    }

    public void SetCaptureText(string text)
    {
        CaptureText.Text = text;
    }

    private void ShowStepDiagram(int step)
    {
        ConnectionDiagram.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        SteeringDiagram.Visibility = step >= 2 && step <= 4 ? Visibility.Visible : Visibility.Collapsed;
        ThrottleDiagram.Visibility = step == 5 ? Visibility.Visible : Visibility.Collapsed;
        BrakeDiagram.Visibility = step == 6 ? Visibility.Visible : Visibility.Collapsed;
        CompletionDiagram.Visibility = Visibility.Collapsed;

        if (step >= 2 && step <= 4)
        {
            SteeringDiagramGuide.Text = step switch
            {
                2 => "KEEP THE WHEEL CENTERED",
                3 => "TURN FULLY LEFT",
                4 => "TURN FULLY RIGHT",
                _ => "STEERING"
            };
            LeftTurnArrow.Opacity = step == 3 ? 1.0 : 0.2;
            RightTurnArrow.Opacity = step == 4 ? 1.0 : 0.2;
        }

        ThrottleProgressBar.Opacity = step == 5 ? 1.0 : 0.55;
        BrakeProgressBar.Opacity = step == 6 ? 1.0 : 0.55;
        SteeringProgressBar.Opacity = step >= 2 && step <= 4 ? 1.0 : 0.55;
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
        ConnectionDiagram.Visibility = Visibility.Collapsed;
        SteeringDiagram.Visibility = Visibility.Collapsed;
        ThrottleDiagram.Visibility = Visibility.Collapsed;
        BrakeDiagram.Visibility = Visibility.Collapsed;
        CompletionDiagram.Visibility = Visibility.Visible;
        ThrottleProgressBar.Opacity = 0.55;
        BrakeProgressBar.Opacity = 0.55;
        SteeringProgressBar.Opacity = 0.55;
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
