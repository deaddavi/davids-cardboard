using System.Diagnostics;
using System.Text.Json;
using DavidsCardboard.Core;
using DavidsCardboard.Server;
using DavidsCardboard.Server.Input;
using DavidsCardboard.Server.Output;
using DavidsCardboard.Server.Services;
using DavidsCardboard.Server.Streaming;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ServerOptions>(builder.Configuration.GetSection(ServerOptions.SectionName));

var port = builder.Configuration.GetValue<int?>("Server:Port") ?? 8765;
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddSingleton<ProfileStore>();
builder.Services.AddSingleton<SbsSettingsStore>();
builder.Services.AddSingleton<StreamSettingsStore>();
builder.Services.AddSingleton<IGamepadSink>(sp =>
{
    var options = sp.GetRequiredService<IOptions<ServerOptions>>().Value;
    if (options.UseVirtualGamepad && OperatingSystem.IsWindows())
    {
        return new ViGEmGamepadSink(sp.GetRequiredService<ILogger<ViGEmGamepadSink>>());
    }

    return new NullGamepadSink("Gamepad virtuale disattivato dalla configurazione.");
});
builder.Services.AddSingleton<GamepadRuntime>();
builder.Services.AddSingleton<MouseMover>();
builder.Services.AddSingleton<StreamStats>();
builder.Services.AddSingleton<KeyboardHook>();
builder.Services.AddSingleton<MouseHook>();
builder.Services.AddSingleton<ClientHub>();
builder.Services.AddHostedService<InputService>();
builder.Services.AddHostedService<StreamBroadcaster>();
builder.Services.AddHostedService<TrayIconService>();

var app = builder.Build();

// Priorità alta al server: quando il gioco satura i core, il thread di streaming (Highest)
// e gli hook di input restano puntuali. Configurabile con Server:HighPriority.
if (OperatingSystem.IsWindows() && app.Services.GetRequiredService<IOptions<ServerOptions>>().Value.HighPriority)
{
    try
    {
        using var current = Process.GetCurrentProcess();
        current.PriorityClass = ProcessPriorityClass.High;
        app.Logger.LogInformation("Priorità del processo server impostata su High.");
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
    {
        app.Logger.LogWarning(ex, "Impossibile impostare la priorità High del server; resta quella normale.");
    }
}

var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.MapGet("/api/status", (ClientHub hub) =>
    Results.Json(hub.BuildStatus(), CardboardJson.Options));

// Favicon servito dall'icona incorporata: è la stessa usata dalla system tray di Windows.
app.MapGet("/favicon.ico", () =>
{
    var stream = typeof(TrayIconService).Assembly.GetManifestResourceStream(TrayIconService.IconResourceName);
    return stream is null ? Results.NotFound() : Results.Stream(stream, "image/x-icon");
});

// APK Android scaricabile dalla web UI: servito da wwwroot (bundle/publish) o, in sviluppo,
// dall'output della build Android. Il nome di download resta stabile.
app.MapGet("/DavidsCardboard.apk", (IHostEnvironment env) =>
{
    static string? FirstExisting(params string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    var baseDir = AppContext.BaseDirectory;
    var contentRoot = env.ContentRootPath;
    var apkPath = FirstExisting(
        Path.Combine(contentRoot, "wwwroot", "DavidsCardboard.apk"),
        Path.Combine(baseDir, "wwwroot", "DavidsCardboard.apk"),
        Path.Combine(baseDir, "DavidsCardboard.apk"),
        Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "..", "android", "app", "build", "outputs", "apk", "debug", "app-debug.apk")),
        Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "..", "android", "app", "build", "outputs", "apk", "debug", "app-debug.apk")));

    return apkPath is null
        ? Results.NotFound(new { error = "APK non trovato sul server. Compila l'app Android (android/gradlew assembleDebug) oppure usa la release GitHub." })
        : Results.File(apkPath, "application/vnd.android.package-archive", "DavidsCardboard.apk");
});

app.MapGet("/api/profile", (ProfileStore store) =>
    Results.Json(store.Current, CardboardJson.Options));

app.MapPut("/api/profile", async (HttpContext context, ProfileStore store) =>
{
    BindingProfile? candidate;
    try
    {
        candidate = await JsonSerializer.DeserializeAsync<BindingProfile>(
            context.Request.Body, CardboardJson.Options, context.RequestAborted);
    }
    catch (JsonException ex)
    {
        return Results.Json(
            new { error = "JSON del profilo non valido: " + ex.Message },
            CardboardJson.Options,
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (!store.TryUpdate(candidate, out var applied, out var errors))
    {
        return Results.Json(
            new { error = string.Join(" ", errors), errors },
            CardboardJson.Options,
            statusCode: StatusCodes.Status400BadRequest);
    }

    return Results.Json(applied, CardboardJson.Options);
});

app.MapPost("/api/profile/reset", (ProfileStore store) =>
    Results.Json(store.Reset(), CardboardJson.Options));

// Modalità ascolto dell'editor web: sospende per 15 s la soppressione dei tasti bindati.
app.MapPost("/api/capture", async (HttpContext context, GamepadRuntime runtime) =>
{
    bool active;
    try
    {
        using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        active = document.RootElement.TryGetProperty("active", out var value) && value.ValueKind == JsonValueKind.True;
    }
    catch (JsonException)
    {
        return Results.Json(new { error = "JSON non valido." }, statusCode: StatusCodes.Status400BadRequest);
    }

    runtime.SetCaptureMode(active);
    return Results.Json(new { active = runtime.IsCaptureModeActive });
});

// Pausa di emergenza del test dei binding: mentre è attiva i tasti tornano al PC senza essere
// soppressi né registrati, il gamepad virtuale resta neutro, il mouse look è sospeso e la
// modalità ascolto viene annullata. Body: {"paused": true|false}; senza "paused" inverte lo stato.
app.MapPost("/api/pause", async (HttpContext context, GamepadRuntime runtime) =>
{
    bool? requested = null;
    try
    {
        using var reader = new StreamReader(context.Request.Body, System.Text.Encoding.UTF8);
        var body = await reader.ReadToEndAsync(context.RequestAborted);
        if (!string.IsNullOrWhiteSpace(body))
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Results.Json(new { error = "Body atteso: {\"paused\": true|false}." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
            }

            if (document.RootElement.TryGetProperty("paused", out var value))
            {
                if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
                {
                    return Results.Json(new { error = "Il campo 'paused' deve essere un booleano." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
                }

                requested = value.GetBoolean();
            }
        }
    }
    catch (JsonException)
    {
        return Results.Json(new { error = "JSON non valido." }, statusCode: StatusCodes.Status400BadRequest);
    }

    var paused = requested.HasValue ? runtime.SetPaused(requested.Value) : runtime.TogglePaused();
    app.Logger.LogInformation("Test dei binding {State} da {Remote}.", paused ? "in pausa" : "ripreso", context.Connection.RemoteIpAddress);
    return Results.Json(new { paused });
});

// Layout SBS condiviso fra dashboard PC e visore: scala degli schermi (0.5–2.0, sopra 1.0
// zoom con ritaglio centrale) e distanza fra i due occhi (−0.25…+0.25), agganciate all'1%.
// Le modifiche vengono inoltrate ai visori collegati con un messaggio
// WebSocket {"type":"sbs","scale":…,"distance":…}.
app.MapGet("/api/sbs", (SbsSettingsStore store) =>
    Results.Json(store.Current, CardboardJson.Options));

app.MapPost("/api/sbs", async (HttpContext context, SbsSettingsStore store) =>
{
    double? scale = null;
    double? distance = null;
    try
    {
        using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Results.Json(new { error = "Body atteso: {\"scale\": 0.5..2.0, \"distance\": -0.25..0.25}." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
        }

        if (root.TryGetProperty("scale", out var scaleElement))
        {
            if (scaleElement.ValueKind != JsonValueKind.Number || !scaleElement.TryGetDouble(out var scaleValue) || !double.IsFinite(scaleValue))
            {
                return Results.Json(new { error = "Il campo 'scale' deve essere un numero tra 0.5 e 2.0." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
            }

            scale = scaleValue;
        }

        if (root.TryGetProperty("distance", out var distanceElement))
        {
            if (distanceElement.ValueKind != JsonValueKind.Number || !distanceElement.TryGetDouble(out var distanceValue) || !double.IsFinite(distanceValue))
            {
                return Results.Json(new { error = "Il campo 'distance' deve essere un numero tra -0.25 e 0.25." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
            }

            distance = distanceValue;
        }

        if (!scale.HasValue && !distance.HasValue)
        {
            return Results.Json(new { error = "Serve almeno un campo tra 'scale' e 'distance'." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
        }
    }
    catch (JsonException)
    {
        return Results.Json(new { error = "JSON non valido." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
    }

    var applied = store.Update(scale, distance);
    return Results.Json(applied, CardboardJson.Options);
});

// Algoritmo di compressione dei frame dello stream (jpeg | bmp). Il cambio è immediato:
// lo StreamBroadcaster ricodifica l'ultimo fotogramma col nuovo codec e lo stato aggiornato
// viene inviato via WebSocket a dashboard e visori.
app.MapGet("/api/stream", (StreamSettingsStore store, IOptions<ServerOptions> options) =>
    Results.Json(
        new StreamSettingsDto(store.Current.ToToken(), options.Value.JpegQuality, StreamCodecInfo.Available),
        CardboardJson.Options));

app.MapPost("/api/stream", async (HttpContext context, StreamSettingsStore store, IOptions<ServerOptions> options) =>
{
    string? token = null;
    try
    {
        using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Results.Json(new { error = "Body atteso: {\"codec\": \"jpeg\"|\"bmp\"}." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
        }

        if (root.TryGetProperty("codec", out var codecElement) && codecElement.ValueKind == JsonValueKind.String)
        {
            token = codecElement.GetString();
        }

        if (!StreamCodecInfo.TryParse(token, out var requested))
        {
            return Results.Json(new { error = "Codec non valido: usa 'jpeg' o 'bmp'." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
        }

        store.Update(requested);
    }
    catch (JsonException)
    {
        return Results.Json(new { error = "JSON non valido." }, CardboardJson.Options, statusCode: StatusCodes.Status400BadRequest);
    }

    return Results.Json(
        new StreamSettingsDto(store.Current.ToToken(), options.Value.JpegQuality, StreamCodecInfo.Available),
        CardboardJson.Options);
});

app.Map("/ws", async (HttpContext context, ClientHub hub) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("WebSocket richiesto su /ws?role=client|monitor");
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var role = context.Request.Query["role"].ToString();
    var remote = context.Connection.RemoteIpAddress?.ToString() ?? "sconosciuto";
    await hub.HandleSocketAsync(socket, role, remote, context.RequestAborted);
});

if (app.Configuration.GetValue<bool>("Server:EnableDevInputApi"))
{
    // Endpoint di sviluppo/test: simula la pressione fisica di un tasto (stesso percorso del hook).
    app.MapPost("/api/dev/input", async (HttpContext context, GamepadRuntime runtime) =>
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            var root = document.RootElement;
            var token = root.TryGetProperty("token", out var tokenElement) ? tokenElement.GetString() : null;
            var down = root.TryGetProperty("down", out var downElement) && downElement.ValueKind == JsonValueKind.True;
            if (token is null || !KeyCatalog.IsKnown(token))
            {
                return Results.Json(new { error = $"Token sconosciuto: {token}" }, statusCode: StatusCodes.Status400BadRequest);
            }

            runtime.SetInput(token, down);
            return Results.Json(runtime.Snapshot, CardboardJson.Options);
        }
        catch (JsonException)
        {
            return Results.Json(new { error = "JSON non valido." }, statusCode: StatusCodes.Status400BadRequest);
        }
    });

    app.Logger.LogWarning("Endpoint di sviluppo /api/dev/input attivo (solo per test).");
}

app.Logger.LogInformation("David's Cardboard Server in ascolto su http://0.0.0.0:{Port}", port);

app.Run();

public partial class Program
{
}
