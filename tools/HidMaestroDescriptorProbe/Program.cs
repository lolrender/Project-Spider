using HIDMaestro;
using ProjectSpider;

// Descriptor-only experiment. Deliberately do not construct HMContext,
// call CreateController, or call any driver installation API.

var descriptor = HidMaestroWheelDescriptor.Create();

var profile = new HMProfileBuilder()
    .Id("project-spider-ferrari-458-descriptor")
    .Name("Project Spider Ferrari 458")
    .Vendor("Project Spider")
    // Offline-only placeholders. This probe never creates or installs a device.
    .Vid(0xFFFF)
    .Pid(0xFFFF)
    .Type("wheel")
    .Connection("usb")
    .FromDescriptorBuilder(descriptor)
    .Build();

var expectedAxes = new[]
{
    HMAxis.X,
    HMAxis.Z,
    HMAxis.Rz
};

var actualAxes = profile.AvailableAxes;

Console.WriteLine("Project Spider — HIDMaestro descriptor and report-encoder probe");
Console.WriteLine("No virtual device was created. No driver API was called.");
Console.WriteLine();
// Resolve the backend and inspect driver presence only. These APIs are read-only
// and do not install a driver or create a virtual device.
using var context = new HMContext();
var resolvedBackend = context.ResolveBackend(profile);

Console.WriteLine($"Machine backend:    {HMContext.MachineBackend}");
Console.WriteLine($"Resolved backend:   {resolvedBackend}");
Console.WriteLine($"Driver installed:   {context.IsDriverInstalled}");
Console.WriteLine();
Console.WriteLine($"Profile type:       {profile.Type}");
Console.WriteLine($"Descriptor bytes:   {profile.GetDescriptorBytes()?.Length ?? 0}");
Console.WriteLine($"Input report bytes: {profile.InputReportSize}");
Console.WriteLine($"Analog axes:        {profile.AxisCount}");
Console.WriteLine($"Buttons:            {profile.ButtonCount}");
Console.WriteLine($"Hat switch:         {profile.HasHat}");
Console.WriteLine("Axis usages:");

foreach (var axis in actualAxes)
{
    Console.WriteLine($"  - {axis}");
}

Console.WriteLine();
Console.WriteLine($"Descriptor: {profile.DescriptorHex}");

var axesMatch = expectedAxes.All(actualAxes.Contains) &&
                actualAxes.Count == expectedAxes.Length;
var descriptorHex = profile.DescriptorHex?.ToLowerInvariant() ?? string.Empty;
var validPedalRanges =
    descriptorHex.Contains("0501093216008026ff7f950175108102") &&
    descriptorHex.Contains("0501093516008026ff7f950175108102");
var profileMatches =
    profile.Type == "wheel" &&
    axesMatch &&
    validPedalRanges &&
    profile.ButtonCount == 8 &&
    profile.HasHat &&
    profile.InputReportSize == HidWheelReportEncoder.ReportLength;

Console.WriteLine();
Console.WriteLine(profileMatches
    ? "PASS: descriptor matches the eight-byte wheel report layout."
    : "FAIL: descriptor did not match the expected wheel layout.");

var inputParserPassed = RunInputParserChecks();
var encoderChecksPassed = RunEncoderChecks();
var calibrationChecksPassed = RunCalibrationChecks();
var outputBoundaryPassed = RunOutputBoundaryCheck();
var lifecyclePassed = RunLifecycleCheck();

Console.WriteLine();
Console.WriteLine(profileMatches && inputParserPassed && encoderChecksPassed && calibrationChecksPassed && outputBoundaryPassed && lifecyclePassed
    ? "PASS: descriptor, parser, encoder, calibration, output-boundary, and lifecycle checks passed."
    : "FAIL: one or more descriptor, parser, encoder, calibration, output-boundary, or lifecycle checks failed.");

return profileMatches && inputParserPassed && encoderChecksPassed && calibrationChecksPassed && outputBoundaryPassed && lifecyclePassed ? 0 : 1;

static bool RunInputParserChecks()
{
    byte[] validPacket =
    [
        GipProtocol.Input, 0x00, 0x00, 0x00,
        0xFC, 0x30,
        0x00, 0x80,
        0xFF, 0x03,
        0xFF, 0x03
    ];

    var validPassed =
        WheelReport.TryParse(validPacket, out var parsed) &&
        parsed is not null &&
        parsed.SteeringRaw == WheelReport.SteeringCenter &&
        parsed.ThrottleRaw == WheelReport.PedalMaximum &&
        parsed.BrakeRaw == WheelReport.PedalMaximum &&
        parsed.ButtonBitsA == 0xFC &&
        parsed.ButtonBitsB == 0x30;

    var shortPacketRejected =
        !WheelReport.TryParse(validPacket.AsSpan(0, WheelReport.MinimumPacketLength - 1), out _);

    var wrongCommandPacket = validPacket.ToArray();
    wrongCommandPacket[0] = GipProtocol.Announce;
    var wrongCommandRejected = !WheelReport.TryParse(wrongCommandPacket, out _);

    Console.WriteLine("Input parser checks:");
    Console.WriteLine($"  {(validPassed ? "PASS" : "FAIL")}: valid GIP input packet is decoded correctly");
    Console.WriteLine($"  {(shortPacketRejected ? "PASS" : "FAIL")}: undersized input packet is rejected");
    Console.WriteLine($"  {(wrongCommandRejected ? "PASS" : "FAIL")}: non-input GIP packet is rejected");

    return validPassed && shortPacketRejected && wrongCommandRejected;
}

static bool RunEncoderChecks()
{
    var checks = new (string Name, WheelReport Input, string Expected)[]
    {
        (
            "Centered wheel and released pedals",
            new WheelReport(0x8000, 0, 0, 0, 0),
            "0000008000800008"
        ),
        (
            "Full steering and pedal ranges",
            new WheelReport(0x0000, 1023, 1023, 0, 0),
            "0080ff7fff7f0008"
        ),
        (
            "All eight physical buttons",
            new WheelReport(0x8000, 0, 0, 0xFC, 0x30),
            "000000800080ff08"
        ),
        (
            "Diagonal D-pad maps to hat direction",
            new WheelReport(0x8000, 0, 0, 0, 0x09),
            "0000008000800001"
        ),
        (
            "Opposing D-pad directions map to neutral",
            new WheelReport(0x8000, 0, 0, 0, 0x03),
            "0000008000800008"
        ),
        (
            "Out-of-range pedal values are clamped",
            new WheelReport(0xFFFF, ushort.MaxValue, ushort.MaxValue, 0, 0),
            "ff7fff7fff7f0008"
        )
    };

    var passed = 0;

    Console.WriteLine("Encoder checks:");

    foreach (var check in checks)
    {
        var actual = Convert.ToHexString(HidWheelReportEncoder.Encode(check.Input));
        var success = string.Equals(actual, check.Expected, StringComparison.OrdinalIgnoreCase);

        Console.WriteLine($"  {(success ? "PASS" : "FAIL")}: {check.Name}");

        if (!success)
        {
            Console.WriteLine($"    Expected: {check.Expected}");
            Console.WriteLine($"    Actual:   {actual}");
        }
        else
        {
            passed++;
        }
    }

    Console.WriteLine($"Encoder checks passed: {passed}/{checks.Length}");
    return passed == checks.Length;
}


static bool RunCalibrationChecks()
{
    var defaultCalibration = WheelCalibration.Default;
    var sample = new WheelReport(0x9234, 512, 256, 0x00, 0x00);
    var defaultMatchesLegacy = HidWheelReportEncoder.Encode(sample)
        .SequenceEqual(HidWheelReportEncoder.Encode(sample, defaultCalibration));

    var custom = new WheelCalibration(
        steeringMinimum: 10000,
        steeringCenter: 30000,
        steeringMaximum: 50000,
        steeringDeadzone: 0.1,
        throttleMinimum: 100,
        throttleMaximum: 900,
        brakeMinimum: 50,
        brakeMaximum: 950);

    var customEndpoints = Convert.ToHexString(HidWheelReportEncoder.Encode(
        new WheelReport(50000, 100, 950, 0, 0), custom)) == "FF7F0080FF7F0008";

    var deadzoneBoundary = Convert.ToHexString(HidWheelReportEncoder.Encode(
        new WheelReport(32000, 100, 50, 0, 0), custom)) == "0000008000800008";

    var deadzoneRescales = Convert.ToHexString(HidWheelReportEncoder.Encode(
        new WheelReport(34000, 500, 950, 0, 0), custom)) == "390E0000FF7F0008";

    var customEndpointActual = Convert.ToHexString(HidWheelReportEncoder.Encode(
        new WheelReport(50000, 100, 950, 0, 0), custom));
    var deadzoneBoundaryActual = Convert.ToHexString(HidWheelReportEncoder.Encode(
        new WheelReport(32000, 100, 50, 0, 0), custom));
    var deadzoneRescalesActual = Convert.ToHexString(HidWheelReportEncoder.Encode(
        new WheelReport(34000, 500, 950, 0, 0), custom));

    var invalidRangeRejected = false;
    try
    {
        _ = new WheelCalibration(steeringMinimum: 30000, steeringCenter: 30000);
    }
    catch (ArgumentOutOfRangeException)
    {
        invalidRangeRejected = true;
    }

    Console.WriteLine();
    Console.WriteLine("Calibration checks:");
    Console.WriteLine($"  {(defaultMatchesLegacy ? "PASS" : "FAIL")}: default calibration preserves existing encoder output");
    Console.WriteLine($"  {(customEndpoints ? "PASS" : "FAIL")}: custom steering and pedal endpoints map to full range");
    Console.WriteLine($"  {(deadzoneBoundary ? "PASS" : "FAIL")}: steering deadzone centers small input values");
    Console.WriteLine($"  {(deadzoneRescales ? "PASS" : "FAIL")}: steering input outside deadzone is rescaled smoothly");
    Console.WriteLine($"  {(invalidRangeRejected ? "PASS" : "FAIL")}: invalid calibration ranges are rejected");

    if (!customEndpoints)
        Console.WriteLine($"    Custom endpoints expected: ff7f0080ff7f0008; actual: {customEndpointActual}");
    if (!deadzoneBoundary)
        Console.WriteLine($"    Deadzone center expected: 0000008000000008; actual: {deadzoneBoundaryActual}");
    if (!deadzoneRescales)
        Console.WriteLine($"    Deadzone rescale expected: 390e0000ff7f0008; actual: {deadzoneRescalesActual}");

    return defaultMatchesLegacy && customEndpoints && deadzoneBoundary &&
           deadzoneRescales && invalidRangeRejected;
}


static bool RunOutputBoundaryCheck()
{
    byte[]? submitted = null;
    var output = new HidMaestroWheelOutput(report => submitted = report.ToArray());
    var input = new WheelReport(0x0000, 1023, 512, 0xFC, 0x30);
    var expected = HidWheelReportEncoder.Encode(input);

    output.Submit(input);

    var forwardingPassed = submitted is not null &&
                           submitted.SequenceEqual(expected) &&
                           submitted.Length == HidWheelReportEncoder.ReportLength;

    output.SubmitNeutral();
    var expectedNeutral = HidWheelReportEncoder.Encode(
        new WheelReport(WheelReport.SteeringCenter, 0, 0, 0, 0));
    var neutralPassed = submitted is not null &&
                        submitted.SequenceEqual(expectedNeutral) &&
                        submitted.Length == HidWheelReportEncoder.ReportLength;

    var customCalibration = new WheelCalibration(
        steeringMinimum: 10000,
        steeringCenter: 30000,
        steeringMaximum: 50000,
        throttleMinimum: 100,
        throttleMaximum: 900,
        brakeMinimum: 50,
        brakeMaximum: 950);
    byte[]? calibratedNeutral = null;
    var calibratedOutput = new HidMaestroWheelOutput(
        report => calibratedNeutral = report.ToArray(),
        customCalibration);
    calibratedOutput.SubmitNeutral();
    var expectedCalibratedNeutral = HidWheelReportEncoder.Encode(
        new WheelReport(30000, 100, 50, 0, 0),
        customCalibration);
    var calibratedNeutralPassed = calibratedNeutral is not null &&
                                  calibratedNeutral.SequenceEqual(expectedCalibratedNeutral);

    Console.WriteLine();
    Console.WriteLine("Output-boundary checks:");
    Console.WriteLine($"  {(forwardingPassed ? "PASS" : "FAIL")}: adapter submits the complete encoded eight-byte report");
    Console.WriteLine($"  {(neutralPassed ? "PASS" : "FAIL")}: shutdown neutral report releases axes, buttons, and hat");
    Console.WriteLine($"  {(calibratedNeutralPassed ? "PASS" : "FAIL")}: calibrated neutral report uses configured center and pedal release values");

    if (!forwardingPassed)
    {
        Console.WriteLine($"    Expected: {Convert.ToHexString(expected)}");
        Console.WriteLine($"    Actual:   {(submitted is null ? "<no report>" : Convert.ToHexString(submitted))}");
    }

    if (!neutralPassed)
    {
        Console.WriteLine($"    Expected neutral: {Convert.ToHexString(expectedNeutral)}");
        Console.WriteLine($"    Actual:           {(submitted is null ? "<no report>" : Convert.ToHexString(submitted))}");
    }

    return forwardingPassed && neutralPassed && calibratedNeutralPassed;
}


static bool RunLifecycleCheck()
{
    var submitted = new List<byte[]>();
    var owner = new ProbeControllerOwner();
    var output = new HidMaestroWheelOutput(report => submitted.Add(report.ToArray()));
    var session = new HidMaestroControllerSession(output, owner);
    var input = new WheelReport(0x7000, 800, 250, 0xFC, 0x30);
    var expectedInput = HidWheelReportEncoder.Encode(input);
    var expectedNeutral = HidWheelReportEncoder.Encode(
        new WheelReport(WheelReport.SteeringCenter, 0, 0, 0, 0));

    session.Submit(input);
    session.SetPhysicalWheelConnected(false);
    session.SetPhysicalWheelConnected(false);
    session.Submit(input);
    session.SetPhysicalWheelConnected(true);
    session.Submit(input);
    session.Dispose();
    session.Dispose();

    var disposedSubmitThrows = false;
    try
    {
        session.Submit(input);
    }
    catch (ObjectDisposedException)
    {
        disposedSubmitThrows = true;
    }

    var passed = submitted.Count == 4 &&
                 submitted[0].SequenceEqual(expectedInput) &&
                 submitted[1].SequenceEqual(expectedNeutral) &&
                 submitted[2].SequenceEqual(expectedInput) &&
                 submitted[3].SequenceEqual(expectedNeutral) &&
                 owner.DisposeCount == 1 &&
                 disposedSubmitThrows;

    Console.WriteLine();
    Console.WriteLine("Controller lifecycle checks:");
    Console.WriteLine($"  {(submitted.Count == 4 ? "PASS" : "FAIL")}: active reports forward; disconnected reports are ignored");
    Console.WriteLine($"  {(submitted.Count >= 2 && submitted[1].SequenceEqual(expectedNeutral) ? "PASS" : "FAIL")}: disconnect sends a neutral report exactly once");
    Console.WriteLine($"  {(submitted.Count == 4 && submitted[3].SequenceEqual(expectedNeutral) ? "PASS" : "FAIL")}: shutdown sends a final neutral report");
    Console.WriteLine($"  {(owner.DisposeCount == 1 ? "PASS" : "FAIL")}: controller owner is disposed exactly once");
    Console.WriteLine($"  {(disposedSubmitThrows ? "PASS" : "FAIL")}: submissions after disposal are rejected");

    return passed;
}

sealed class ProbeControllerOwner : IDisposable
{
    public int DisposeCount { get; private set; }

    public void Dispose() => DisposeCount++;
}
