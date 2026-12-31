using System.Runtime.InteropServices;

namespace MedievalChess.Input;

[Flags]
internal enum XInputButtons : ushort
{
    None = 0x0000,
    DPadUp = 0x0001,
    DPadDown = 0x0002,
    DPadLeft = 0x0004,
    DPadRight = 0x0008,
    Start = 0x0010,
    Back = 0x0020,
    LeftThumb = 0x0040,
    RightThumb = 0x0080,
    LeftShoulder = 0x0100,
    RightShoulder = 0x0200,
    A = 0x1000,
    B = 0x2000,
    X = 0x4000,
    Y = 0x8000
}

[StructLayout(LayoutKind.Sequential)]
internal struct XInputGamepad
{
    public ushort Buttons;
    public byte LeftTrigger;
    public byte RightTrigger;
    public short ThumbLX;
    public short ThumbLY;
    public short ThumbRX;
    public short ThumbRY;
}

[StructLayout(LayoutKind.Sequential)]
internal struct XInputState
{
    public uint PacketNumber;
    public XInputGamepad Gamepad;
}

[StructLayout(LayoutKind.Sequential)]
internal struct XInputVibration
{
    public ushort LeftMotorSpeed;
    public ushort RightMotorSpeed;
}

internal static class XInputNative
{
    private const uint ErrorSuccess = 0;
    private static bool _useLegacyDll;

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState14(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState910(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
    private static extern uint XInputSetState14(uint dwUserIndex, ref XInputVibration pVibration);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState")]
    private static extern uint XInputSetState910(uint dwUserIndex, ref XInputVibration pVibration);

    public static bool TryGetFirstConnectedState(out uint userIndex, out XInputState state)
    {
        for (uint i = 0; i < 4; i++)
        {
            if (TryGetState(i, out state))
            {
                userIndex = i;
                return true;
            }
        }

        userIndex = 0;
        state = default;
        return false;
    }

    public static bool TryGetState(uint userIndex, out XInputState state)
    {
        try
        {
            uint result = _useLegacyDll
                ? XInputGetState910(userIndex, out state)
                : XInputGetState14(userIndex, out state);
            return result == ErrorSuccess;
        }
        catch (DllNotFoundException) when (!_useLegacyDll)
        {
            _useLegacyDll = true;
            try
            {
                return XInputGetState910(userIndex, out state) == ErrorSuccess;
            }
            catch
            {
                state = default;
                return false;
            }
        }
        catch
        {
            state = default;
            return false;
        }
    }

    public static void SetVibration(uint userIndex, ushort leftMotor, ushort rightMotor)
    {
        var vibration = new XInputVibration
        {
            LeftMotorSpeed = leftMotor,
            RightMotorSpeed = rightMotor
        };

        try
        {
            if (_useLegacyDll)
                _ = XInputSetState910(userIndex, ref vibration);
            else
                _ = XInputSetState14(userIndex, ref vibration);
        }
        catch
        {
            // Ignoruj brak wsparcia wibracji
        }
    }
}