using System.Text.Json;
using DavidsCardboard.Core;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Services;

/// <summary>
/// Custodisce l'algoritmo di compressione dello streaming scelto dalla dashboard, lo salva su
/// disco e notifica le modifiche in modo sincrono (lo StreamBroadcaster cambia codec al volo).
/// </summary>
public sealed class StreamSettingsStore
{
    private sealed record StoredSettings(string Codec);

    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<StreamSettingsStore> _logger;
    private StreamCodec _current;

    public event Action<StreamCodec>? Changed;

    public StreamCodec Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public StreamSettingsStore(
        IOptions<ServerOptions> options,
        IHostEnvironment environment,
        ILogger<StreamSettingsStore> logger)
    {
        _logger = logger;
        var defaultCodec = StreamCodecInfo.ParseOrDefault(options.Value.StreamCodec);
        _path = ResolvePath(options.Value.StreamPath, environment.ContentRootPath);
        _current = LoadOrDefault(_path, defaultCodec);
    }

    /// <summary>Imposta il codec, lo salva su disco e notifica il nuovo valore se è cambiato.</summary>
    public StreamCodec Update(StreamCodec codec)
    {
        StreamCodec updated;
        lock (_gate)
        {
            if (codec == _current)
            {
                return _current;
            }

            _current = codec;
            Persist(codec);
            updated = codec;
        }

        _logger.LogInformation("Codec streaming aggiornato: {Codec}.", updated.ToToken());
        Changed?.Invoke(updated);
        return updated;
    }

    private static string ResolvePath(string configured, string contentRoot)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.IsPathRooted(configured)
                ? configured
                : Path.GetFullPath(Path.Combine(contentRoot, configured));
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local, "DavidsCardboard", "stream.json");
    }

    private StreamCodec LoadOrDefault(string path, StreamCodec fallback)
    {
        if (!File.Exists(path))
        {
            return fallback;
        }

        try
        {
            var json = File.ReadAllText(path);
            var stored = JsonSerializer.Deserialize<StoredSettings>(json, CardboardJson.Options);
            if (stored is not null && StreamCodecInfo.TryParse(stored.Codec, out var codec))
            {
                return codec;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Impossibile leggere il codec di streaming salvato; uso {Fallback}.", fallback.ToToken());
        }

        return fallback;
    }

    private void Persist(StreamCodec codec)
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new StoredSettings(codec.ToToken()), CardboardJson.Indented));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Impossibile salvare il codec di streaming in {Path}. Resta attivo solo in memoria.", _path);
        }
    }
}
