using HIDMaestro;

// Descriptor-only experiment. Deliberately do not construct HMContext,
// call CreateController, or call any driver installation API.

var descriptor = new HidDescriptorBuilder()
    .Joystick()
    .AddAxis(
        HMAxis.Steering,
        bits: 16,
        logicalMin: -32768,
        logicalMax: 32767)
    .AddAxis(
        HMAxis.Accelerator,
        bits: 16,
        logicalMin: 0,
        logicalMax: 65535)
    .AddAxis(
        HMAxis.Brake,
        bits: 16,
        logicalMin: 0,
        logicalMax: 65535)
    .AddButtons(8)
    .AddHat(8);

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
    HMAxis.Steering,
    HMAxis.Accelerator,
    HMAxis.Brake
};

var actualAxes = profile.AvailableAxes;

Console.WriteLine("Project Spider — HIDMaestro descriptor-only probe");
Console.WriteLine("No virtual device was created. No driver API was called.");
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
var profileMatches =
    profile.Type == "wheel" &&
    axesMatch &&
    profile.ButtonCount == 8 &&
    profile.HasHat &&
    profile.InputReportSize == 8;

Console.WriteLine();
Console.WriteLine(profileMatches
    ? "PASS: descriptor contains separate steering, accelerator, and brake axes, eight buttons, and a hat switch."
    : "FAIL: descriptor did not match the expected wheel layout.");

return profileMatches ? 0 : 1;
