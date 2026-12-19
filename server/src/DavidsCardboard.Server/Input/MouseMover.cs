using System.Runtime.InteropServices;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Input;

/// <summary>
/// Muove il puntatore del mouse in modo relativo (head tracking del telefono -> mouse look).
/// </summary>
public sealed class MouseMover
{
    private const uint InputMouse = 0;
    private const uint MouseEventMove = 0x0001;

    private readonly bool _enabled;
    private readonly double _gain;

    public MouseMover(IOptions<ServerOptions> options)
    {
        _enabled = options.Value.MouseLook && OperatingSystem.IsWindows();
        _gain = Math.Clamp(options.Value.MouseLookGain, 0.0, 5000.0);
    }

    public bool Enabled => _enabled;

    /// <summary>
    /// dx/dy sono variazioni di imbardatura e beccheggio in radianti (dx positivo = testa a destra,
    /// dy positivo = testa in alto). Il movimento mouse viene applicato solo se abilitato.
    /// </summary>
    public void ApplyLookRadians(double dx, double dy)
    {
        if (!_enabled)
        {
            return;
        }

        var pixelsX = Math.Clamp(dx * _gain, -350.0, 350.0);
        var pixelsY = Math.Clamp(-dy * _gain, -350.0, 350.0);

        var ix = (int)Math.Round(pixelsX, MidpointRounding.AwayFromZero);
        var iy = (int)Math.Round(pixelsY, MidpointRounding.AwayFromZero);
        if (ix == 0 && iy == 0)
        {
            return;
        }

        MoveRelative(ix, iy);
    }

    public static void MoveRelative(int dx, int dy)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var inputs = new[]
        {
            new Input
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MouseInput
                    {
                        Dx = dx,
                        Dy = dy,
                        Flags = MouseEventMove,
                    },
                },
            },
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputUnion
    {
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);
}
