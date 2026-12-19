using System.Text.Json;
using DavidsCardboard.Core;

namespace DavidsCardboard.Server.Services;

/// <summary>
/// Custodisce il layout SBS condiviso fra dashboard PC e visore (scala e distanza degli schermi),
/// lo salva su disco e notifica le modifiche in modo sincrono (il ClientHub le trasmette ai visori).
/// </summary>
public sealed class SbsSettingsStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<SbsSettingsStore> _logger;
    private SbsSettings _current;

    public event Action<SbsSettings>? Changed;

    public SbsSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public SbsSettingsStore(ILogger<SbsSettingsStore> logger)
        : this(logger, DefaultPath())
    {
    }

    /// <summary>Costruttore con percorso esplicito, usato dai test per non toccare i dati utente.</summary>
    internal SbsSettingsStore(ILogger<SbsSettingsStore> logger, string path)
    {
        _logger = logger;
        _path = path;
        _current = LoadOrDefault(_path);
    }

    private static string DefaultPath()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local, "DavidsCardboard", "sbs.json");
    }

    /// <summary>
    /// Applica i campi indicati (null = invariato), li limita all'intervallo valido, salva e
    /// notifica. Restituisce il layout effettivamente attivo.
    /// </summary>
    public SbsSettings Update(double? scale, double? distance)
    {
        SbsSettings updated;
        lock (_gate)
        {
            var next = _current;
            if (scale.HasValue)
            {
                next = next.WithScale(scale.Value);
            }

            if (distance.HasValue)
            {
                next = next.WithDistance(distance.Value);
            }

            if (next == _current)
            {
                return _current;
            }

            _current = next;
            Persist(next);
            updated = next;
        }

        _logger.LogInformation(
            "Layout SBS aggiornato: scala {Scale:P0}, distanza {Distance:+0%;-0%;0%}.",
            updated.Scale, updated.Distance);
        Changed?.Invoke(updated);
        return updated;
    }

    private SbsSettings LoadOrDefault(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                var json = File.ReadAllText(path);
                var stored = JsonSerializer.Deserialize<SbsSettings>(json, CardboardJson.Options);
                if (stored is not null)
                {
                    return stored.Normalized();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _logger.LogWarning(ex, "Impossibile leggere il layout SBS salvato; uso i valori predefiniti.");
            }
        }

        return new SbsSettings();
    }

    private void Persist(SbsSettings settings)
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, CardboardJson.Indented));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Impossibile salvare il layout SBS in {Path}. Resta attivo solo in memoria.", _path);
        }
    }
}
