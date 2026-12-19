using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using DavidsCardboard.Server.Input;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Services;

/// <summary>
/// Icona minimale nella system tray di Windows, con la stessa grafica e lo stesso tema della
/// dashboard web (riquadro scuro #070b12 e visore ciano #39e6ff). Offre un menu con:
/// apri dashboard (anche doppio clic), stato dello streaming, pausa/ripresa del test binding
/// e uscita dal server. Gira su un thread STA dedicato con il message loop WinForms, perché
/// ASP.NET Core non ne ha uno.
/// </summary>
public sealed class TrayIconService : BackgroundService
{
    internal const string IconResourceName = "DavidsCardboard.Server.Assets.DavidsCardboard.ico";

    private static readonly Color ThemeBackground = Color.FromArgb(7, 11, 18);
    private static readonly Color ThemeText = Color.FromArgb(232, 241, 255);
    private static readonly Color ThemeAccent = Color.FromArgb(57, 230, 255);
    private static readonly Color ThemeSurface = Color.FromArgb(17, 27, 43);
    private static readonly Color ThemeBorder = Color.FromArgb(35, 48, 66);

    private readonly ServerOptions _options;
    private readonly GamepadRuntime _runtime;
    private readonly ClientHub _hub;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<TrayIconService> _logger;

    public TrayIconService(
        IOptions<ServerOptions> options,
        GamepadRuntime runtime,
        ClientHub hub,
        IHostApplicationLifetime lifetime,
        ILogger<TrayIconService> logger)
    {
        _options = options.Value;
        _runtime = runtime;
        _hub = hub;
        _lifetime = lifetime;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsWindows() || !_options.ShowTrayIcon)
        {
            _logger.LogInformation("Icona system tray disattivata.");
            return Task.CompletedTask;
        }

        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunTray(stoppingToken, completed))
        {
            IsBackground = true,
            Name = "DavidsCardboard System Tray",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completed.Task;
    }

    private void RunTray(CancellationToken stoppingToken, TaskCompletionSource completed)
    {
        NotifyIcon? notifyIcon = null;
        ContextMenuStrip? menu = null;
        System.Windows.Forms.Timer? timer = null;
        Control? pump = null;
        Icon? icon = null;

        try
        {
            using var stream = typeof(TrayIconService).Assembly.GetManifestResourceStream(IconResourceName)
                ?? throw new InvalidOperationException($"Risorsa icona mancante: {IconResourceName}.");
            icon = new Icon(stream, SystemInformation.SmallIconSize);

            menu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new TrayColorTable()),
                BackColor = ThemeBackground,
                ForeColor = ThemeText,
                ShowImageMargin = false,
                Padding = new Padding(4),
            };

            var header = new ToolStripMenuItem("David's Cardboard · Server")
            {
                Enabled = false,
                ForeColor = ThemeAccent,
                Font = new Font(menu.Font, FontStyle.Bold),
            };
            var openItem = new ToolStripMenuItem("Apri dashboard")
            {
                Font = new Font(menu.Font, FontStyle.Bold),
            };
            openItem.Click += (_, _) => OpenDashboard();

            var statusItem = new ToolStripMenuItem("Avvio in corso…") { Enabled = false };

            var pauseItem = new ToolStripMenuItem("Pausa test binding")
            {
                ShortcutKeyDisplayString = "Ctrl+Alt+P",
            };
            pauseItem.Click += (_, _) => TogglePause();

            var exitItem = new ToolStripMenuItem("Esci");
            exitItem.Click += (_, _) =>
            {
                // Prima si chiude il message loop su questo thread, poi si chiede l'arresto
                // all'host da un thread del pool: StopApplication attende la fine di
                // ExecuteAsync, che a sua volta aspetta l'uscita di Application.Run.
                // Chiamarlo qui in modo sincrono bloccherebbe il thread STA e il server
                // resterebbe appeso in chiusura.
                Application.ExitThread();
                ThreadPool.QueueUserWorkItem(_ => _lifetime.StopApplication());
            };

            menu.Items.Add(header);
            menu.Items.Add(openItem);
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            notifyIcon = new NotifyIcon
            {
                Icon = icon,
                Text = "David's Cardboard · Server",
                Visible = true,
                ContextMenuStrip = menu,
            };
            notifyIcon.DoubleClick += (_, _) => OpenDashboard();

            // Handle nascosto sul thread STA: serve a rientrare nel message loop quando il
            // server si arresta (Application.ExitThread deve girare su questo thread).
            // Leggere Handle forza la creazione dell'HWND anche se il controllo non è visibile
            // (CreateControl() da solo può non crearlo e BeginInvoke fallirebbe).
            pump = new Control();
            _ = pump.Handle;

            timer = new System.Windows.Forms.Timer { Interval = 2000 };
            timer.Tick += (_, _) => RefreshTray(notifyIcon, pauseItem, statusItem);
            timer.Start();
            RefreshTray(notifyIcon, pauseItem, statusItem);

            using var registration = stoppingToken.Register(() =>
            {
                try
                {
                    pump.BeginInvoke(new Action(() =>
                    {
                        notifyIcon.Visible = false;
                        Application.ExitThread();
                    }));
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                {
                    // Il message loop è già terminato.
                    _logger.LogDebug(ex, "Message loop della system tray già terminato.");
                }
            });

            _logger.LogInformation(
                "Icona system tray pronta (doppio clic: dashboard; tasto destro: menu).");
            Application.Run();
            _logger.LogInformation("Message loop della system tray terminato.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossibile avviare l'icona system tray; il server continua senza icona.");
        }
        finally
        {
            timer?.Stop();
            timer?.Dispose();
            if (notifyIcon is not null)
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
            }

            pump?.Dispose();
            menu?.Dispose();
            icon?.Dispose();
            _logger.LogInformation("Icona system tray rimossa.");
            completed.TrySetResult();
        }
    }

    private void RefreshTray(NotifyIcon notifyIcon, ToolStripMenuItem pauseItem, ToolStripMenuItem statusItem)
    {
        try
        {
            var status = _hub.BuildStatus();
            var codec = string.Equals(status.StreamCodec, "bmp", StringComparison.OrdinalIgnoreCase) ? "BMP" : "JPEG";

            string line;
            if (status.Paused)
            {
                line = "Test binding in pausa";
            }
            else if (!status.StreamingEnabled)
            {
                line = "Streaming disattivato";
            }
            else if (status.StreamClientCount == 0)
            {
                line = $"Nessun visore · {codec}";
            }
            else
            {
                var viewers = status.StreamClientCount == 1 ? "1 visore" : $"{status.StreamClientCount} visori";
                line = $"{status.StreamFps:0.0} fps · {codec} · {status.StreamBitrateMbps:0.0} Mbps · {viewers}";
            }

            pauseItem.Text = status.Paused ? "Riprendi input" : "Pausa test binding";
            statusItem.Text = line;
            notifyIcon.Text = Truncate($"David's Cardboard · {line}", 63);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Aggiornamento dello stato nella system tray non riuscito.");
        }
    }

    private void TogglePause()
    {
        try
        {
            var paused = _runtime.TogglePaused();
            _logger.LogInformation(
                "Test binding {State} dalla system tray.",
                paused ? "messo in pausa" : "ripreso");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossibile cambiare lo stato di pausa dalla system tray.");
        }
    }

    private void OpenDashboard()
    {
        var url = $"http://127.0.0.1:{_options.Port}/";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Impossibile aprire la dashboard nel browser ({Url}).", url);
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";

    /// <summary>Colori del menu contestuale allineati alla dashboard web (sfondo scuro, accento ciano).</summary>
    private sealed class TrayColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => ThemeBackground;
        public override Color ImageMarginGradientBegin => ThemeBackground;
        public override Color ImageMarginGradientMiddle => ThemeBackground;
        public override Color ImageMarginGradientEnd => ThemeBackground;
        public override Color MenuBorder => ThemeBorder;
        public override Color MenuItemBorder => ThemeAccent;
        public override Color MenuItemSelected => ThemeSurface;
        public override Color MenuItemSelectedGradientBegin => ThemeSurface;
        public override Color MenuItemSelectedGradientEnd => ThemeSurface;
        public override Color MenuItemPressedGradientBegin => ThemeSurface;
        public override Color MenuItemPressedGradientMiddle => ThemeSurface;
        public override Color MenuItemPressedGradientEnd => ThemeSurface;
        public override Color SeparatorDark => ThemeBorder;
        public override Color SeparatorLight => ThemeBorder;
    }
}
