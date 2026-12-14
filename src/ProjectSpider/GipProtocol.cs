namespace ProjectSpider;

/// <summary>
/// GIP command identifiers and the startup handshake used by the Ferrari 458 Spider.
/// Kept independent from USB transport so the protocol can be tested without hardware.
/// </summary>
public static class GipProtocol
{
    public const byte Announce = 0x02;
    public const byte PowerMode = 0x05;
    public const byte LedMode = 0x0A;
    public const byte SerialNumber = 0x1E;
    public const byte Input = 0x20;

    private const byte Request = 0x02;
    private const byte RequestWithAck = 0x03;

    public static bool IsAnnounce(ReadOnlySpan<byte> packet) =>
        packet.Length >= 4 && packet[0] == Announce;

    public static IReadOnlyList<byte[]> CreateStartupHandshake(byte deviceId)
    {
        byte TypeByte(byte type) =>
            (byte)(((type & 0x0F) << 4) | (deviceId & 0x0F));

        return
        [
            [PowerMode, TypeByte(Request), 0x01, 0x01, 0x00],
            [LedMode, TypeByte(Request), 0x02, 0x03, 0x00, 0x01, 0x14],
            [SerialNumber, TypeByte(RequestWithAck), 0x03, 0x01, 0x04]
        ];
    }
}
