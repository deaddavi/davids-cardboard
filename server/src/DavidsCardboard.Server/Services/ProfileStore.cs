using System.Text.Json;
using DavidsCardboard.Core;
using Microsoft.Extensions.Options;

namespace DavidsCardboard.Server.Services;

/// <summary>
/// Custodisce il profilo di binding attivo, lo valida e lo salva su disco.
/// Le modifiche vengono notificate in modo sincrono (il runtime le applica subito).
/// </summary>
public sealed class ProfileStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<ProfileStore> _logger;
    private BindingProfile _current;

    public event Action<BindingProfile>? Changed;

    public BindingProfile Current => Volatile.Read(ref _current);

    public string StoragePath => _path;

    public ProfileStore(IOptions<ServerOptions> options, IHostEnvironment environment, ILogger<ProfileStore> logger)
    {
        _logger = logger;

        var configured = options.Value.ProfilePath;
        _path = ResolvePath(configured, environment.ContentRootPath);
        _current = LoadOrDefault(_path);
    }

    public bool TryUpdate(BindingProfile? candidate, out BindingProfile applied, out List<string> errors)
    {
        if (!ProfileValidator.TryNormalize(candidate, out var normalized, out errors))
        {
            applied = Current;
            return false;
        }

        lock (_gate)
        {
            _current = normalized;
            Persist(normalized);
        }

        applied = normalized;
        Changed?.Invoke(normalized);
        return true;
    }

    public BindingProfile Reset()
    {
        var defaults = DefaultProfile.Create();
        lock (_gate)
        {
            _current = defaults;
            Persist(defaults);
        }

        Changed?.Invoke(defaults);
        return defaults;
    }

    private BindingProfile LoadOrDefault(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                var json = File.ReadAllText(path);
                var stored = JsonSerializer.Deserialize<BindingProfile>(json, CardboardJson.Options);
                if (ProfileValidator.TryNormalize(stored, out var normalized, out var errors))
                {
                    _logger.LogInformation("Profilo caricato da {Path}: {Name}", path, normalized.Name);
                    return normalized;
                }

                _logger.LogWarning(
                    "Il profilo salvato non è valido ({Errors}); uso il profilo predefinito.",
                    string.Join(" ", errors));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _logger.LogWarning(ex, "Impossibile leggere il profilo salvato; uso il profilo predefinito.");
            }
        }

        var defaults = DefaultProfile.Create();
        Persist(defaults);
        return defaults;
    }

    private void Persist(BindingProfile profile)
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(profile, CardboardJson.Indented));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Impossibile salvare il profilo in {Path}. Il profilo resta attivo solo in memoria.", _path);
        }
    }

    private static string ResolvePath(string configured, string contentRoot)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, "DavidsCardboard", "profile.json");
        }

        return Path.IsPathRooted(configured) ? configured : Path.GetFullPath(Path.Combine(contentRoot, configured));
    }
}
