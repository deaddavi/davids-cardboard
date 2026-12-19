using DavidsCardboard.Server.Input;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Services;

/// <summary>Avvia e ferma gli hook globali di tastiera e mouse insieme al server.</summary>
public sealed class InputService : IHostedService
{
    private readonly KeyboardHook _keyboardHook;
    private readonly MouseHook _mouseHook;
    private readonly ServerOptions _options;
    private readonly ILogger<InputService> _logger;

    public InputService(
        KeyboardHook keyboardHook,
        MouseHook mouseHook,
        IOptions<ServerOptions> options,
        ILogger<InputService> logger)
    {
        _keyboardHook = keyboardHook;
        _mouseHook = mouseHook;
        _options = options.Value;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_options.EnableKeyboardHook)
        {
            _keyboardHook.Start();
        }
        else
        {
            _logger.LogInformation("Hook tastiera disattivato dalla configurazione.");
        }

        if (_options.EnableMouseHook)
        {
            _mouseHook.Start();
        }
        else
        {
            _logger.LogInformation("Hook mouse disattivato dalla configurazione.");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _mouseHook.Dispose();
        _keyboardHook.Dispose();
        return Task.CompletedTask;
    }
}
