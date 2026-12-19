using DavidsCardboard.Core;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace DavidsCardboard.Server.Output;

/// <summary>
/// Espone un controller Xbox 360 virtuale tramite ViGEmBus. I giochi lo vedono come un
/// normale gamepad XInput, quindi non serve che conoscano i tasti WASD.
/// </summary>
public sealed class ViGEmGamepadSink : IGamepadSink
{
    private readonly ILogger<ViGEmGamepadSink> _logger;
    private ViGEmClient? _client;
    private IXbox360Controller? _controller;

    public ViGEmGamepadSink(ILogger<ViGEmGamepadSink> logger)
    {
        _logger = logger;

        try
        {
            _client = new ViGEmClient();
            _controller = _client.CreateXbox360Controller();
            _controller.AutoSubmitReport = false;
            _controller.Connect();
            IsAvailable = true;
            _logger.LogInformation("Gamepad virtuale Xbox 360 collegato tramite ViGEmBus.");
        }
        catch (Exception ex)
        {
            Error = DescribeError(ex);
            IsAvailable = false;
            _logger.LogWarning(
                "Gamepad virtuale non disponibile: {Reason}. Il server parte comunque in modalità diagnostica.",
                Error);
            SafeDispose();
        }
    }

    public string Name => "Xbox 360 virtuale (ViGEmBus)";
    public bool IsAvailable { get; }
    public string? Error { get; }

    public void Apply(GamepadState state)
    {
        var controller = _controller;
        if (!IsAvailable || controller is null)
        {
            return;
        }

        try
        {
            controller.SetAxisValue(Xbox360Axis.LeftThumbX, ToAxis(state.LeftStickX));
            controller.SetAxisValue(Xbox360Axis.LeftThumbY, ToAxis(state.LeftStickY));
            controller.SetAxisValue(Xbox360Axis.RightThumbX, ToAxis(state.RightStickX));
            controller.SetAxisValue(Xbox360Axis.RightThumbY, ToAxis(state.RightStickY));
            controller.SetSliderValue(Xbox360Slider.LeftTrigger, ToTrigger(state.LeftTrigger));
            controller.SetSliderValue(Xbox360Slider.RightTrigger, ToTrigger(state.RightTrigger));

            controller.SetButtonState(Xbox360Button.A, state.A);
            controller.SetButtonState(Xbox360Button.B, state.B);
            controller.SetButtonState(Xbox360Button.X, state.X);
            controller.SetButtonState(Xbox360Button.Y, state.Y);
            controller.SetButtonState(Xbox360Button.LeftShoulder, state.LeftShoulder);
            controller.SetButtonState(Xbox360Button.RightShoulder, state.RightShoulder);
            controller.SetButtonState(Xbox360Button.Back, state.Back);
            controller.SetButtonState(Xbox360Button.Start, state.Start);
            controller.SetButtonState(Xbox360Button.LeftThumb, state.LeftThumb);
            controller.SetButtonState(Xbox360Button.RightThumb, state.RightThumb);
            controller.SetButtonState(Xbox360Button.Up, state.DPadUp);
            controller.SetButtonState(Xbox360Button.Down, state.DPadDown);
            controller.SetButtonState(Xbox360Button.Left, state.DPadLeft);
            controller.SetButtonState(Xbox360Button.Right, state.DPadRight);

            controller.SubmitReport();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Errore durante l'invio del report al gamepad virtuale.");
        }
    }

    public void Dispose()
    {
        try
        {
            _controller?.Disconnect();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Disconnessione del gamepad virtuale fallita.");
        }

        SafeDispose();
    }

    private void SafeDispose()
    {
        try
        {
            _client?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Dispose del client ViGEm fallito.");
        }

        _client = null;
        _controller = null;
    }

    private static short ToAxis(double value)
    {
        var clamped = Math.Clamp(value, -1.0, 1.0);
        return (short)Math.Round(clamped * short.MaxValue, MidpointRounding.AwayFromZero);
    }

    private static byte ToTrigger(double value)
    {
        var clamped = Math.Clamp(value, 0.0, 1.0);
        return (byte)Math.Round(clamped * byte.MaxValue, MidpointRounding.AwayFromZero);
    }

    private static string DescribeError(Exception ex)
    {
        var text = ex.Message;
        if (text.Contains("bus", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("vigem", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("driver", StringComparison.OrdinalIgnoreCase) ||
            ex.GetType().Name.Contains("BusNotFound", StringComparison.OrdinalIgnoreCase))
        {
            return "Driver ViGEmBus non installato o non raggiungibile. Installa ViGEmBus e riavvia il server.";
        }

        return text;
    }
}
