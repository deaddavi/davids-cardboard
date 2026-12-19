using System.Reflection;
using System.Text.Json;

namespace DavidsCardboard.Core;

/// <summary>
/// Cuore del sistema di binding: trasforma (profilo, tasti fisici premuti) in
/// (azioni attive, stato gamepad). È puro e deterministico, quindi testabile senza
/// tastiera, gamepad o driver.
/// </summary>
public static class BindingEngine
{
    private const double DiagonalScale = 0.7071067811865476;

    public static InputSnapshot Evaluate(BindingProfile profile, IReadOnlySet<string> activeInputs)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(activeInputs);

        var active = new HashSet<GameAction>();
        foreach (var action in Enum.GetValues<GameAction>())
        {
            var keys = profile.KeysFor(action);
            for (var i = 0; i < keys.Count; i++)
            {
                if (activeInputs.Contains(keys[i]))
                {
                    active.Add(action);
                    break;
                }
            }
        }

        var s = profile.Settings ?? new ProfileSettings();
        var deadzone = Math.Clamp(s.Deadzone, 0.0, 0.5);
        var lookSensitivity = Math.Clamp(s.LookSensitivity, 0.1, 3.0);

        // --- Stick sinistro: WASD -> vettore di movimento ---
        var moveX = (active.Contains(GameAction.MoveRight) ? 1.0 : 0.0)
                    - (active.Contains(GameAction.MoveLeft) ? 1.0 : 0.0);
        var moveY = (active.Contains(GameAction.MoveForward) ? 1.0 : 0.0)
                    - (active.Contains(GameAction.MoveBack) ? 1.0 : 0.0);

        // W+D produce (1, 1): normalizziamo a (0.7071, 0.7071) così il diagonale non è più veloce.
        NormalizeStick(ref moveX, ref moveY, deadzone);

        // --- Stick destro: azioni di sguardo ---
        var lookX = (active.Contains(GameAction.LookRight) ? 1.0 : 0.0)
                    - (active.Contains(GameAction.LookLeft) ? 1.0 : 0.0);
        var lookY = (active.Contains(GameAction.LookUp) ? 1.0 : 0.0)
                    - (active.Contains(GameAction.LookDown) ? 1.0 : 0.0);
        NormalizeStick(ref lookX, ref lookY, deadzone);
        lookX = Math.Clamp(lookX * lookSensitivity, -1.0, 1.0);
        lookY = Math.Clamp(lookY * lookSensitivity, -1.0, 1.0);
        if (s.InvertY)
        {
            lookY = -lookY;
        }

        var pad = new GamepadState
        {
            LeftStickX = Round(moveX),
            LeftStickY = Round(moveY),
            RightStickX = Round(lookX),
            RightStickY = Round(lookY),
            LeftTrigger = active.Contains(GameAction.Aim) ? 1.0 : 0.0,
            RightTrigger = active.Contains(GameAction.Fire) ? 1.0 : 0.0,
            A = active.Contains(GameAction.Jump),
            B = active.Contains(GameAction.Crouch),
            X = active.Contains(GameAction.Interact),
            Y = active.Contains(GameAction.Reload),
            LeftShoulder = active.Contains(GameAction.Sprint),
            Start = active.Contains(GameAction.Pause),
        };

        var activeActions = new List<string>(active.Count);
        foreach (var definition in ActionCatalog.All)
        {
            if (active.Contains(definition.Action))
            {
                activeActions.Add(definition.Action.ToString());
            }
        }

        return new InputSnapshot { ActiveActions = activeActions, Gamepad = pad };
    }

    private static void NormalizeStick(ref double x, ref double y, double deadzone)
    {
        if (x == 0.0 && y == 0.0)
        {
            return;
        }

        var magnitude = Math.Sqrt(x * x + y * y);
        if (magnitude <= deadzone)
        {
            x = 0.0;
            y = 0.0;
            return;
        }

        if (magnitude > 1.0)
        {
            x /= magnitude;
            y /= magnitude;
        }
    }

    private static double Round(double value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}

public static class DefaultProfile
{
    private const string ResourceName = "DavidsCardboard.Core.default-profile.json";

    private static readonly Lazy<BindingProfile> Template = new(LoadTemplate, isThreadSafe: true);

    /// <summary>Restituisce una copia nuova del profilo WASD predefinito.</summary>
    public static BindingProfile Create() => Template.Value.Clone();

    private static BindingProfile LoadTemplate()
    {
        using var stream = typeof(DefaultProfile).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Risorsa incorporata mancante: {ResourceName}");

        var profile = JsonSerializer.Deserialize<BindingProfile>(stream, CardboardJson.Options)
            ?? throw new InvalidOperationException("Profilo predefinito non deserializzabile.");

        if (!ProfileValidator.TryNormalize(profile, out var normalized, out var errors))
        {
            throw new InvalidOperationException("Profilo predefinito non valido: " + string.Join("; ", errors));
        }

        return normalized;
    }
}

public static class ProfileValidator
{
    public const int MaxKeysPerAction = 4;

    /// <summary>
    /// Valida e normalizza un profilo: azioni canoniche, token noti, nessun tasto duplicato,
    /// limiti numerici. Restituisce messaggi d'errore in italiano pronti per l'utente.
    /// </summary>
    public static bool TryNormalize(BindingProfile? input, out BindingProfile normalized, out List<string> errors)
    {
        errors = new List<string>();
        normalized = new BindingProfile();

        if (input is null)
        {
            errors.Add("Profilo mancante.");
            return false;
        }

        if (input.SchemaVersion != 1)
        {
            errors.Add($"Versione schema non supportata: {input.SchemaVersion} (attesa 1).");
        }

        var name = (input.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            name = "Profilo personalizzato";
        }

        if (name.Length > 48)
        {
            errors.Add("Il nome del profilo non può superare 48 caratteri.");
        }

        var settings = input.Settings ?? new ProfileSettings();
        if (!double.IsFinite(settings.Deadzone) || settings.Deadzone < 0.0 || settings.Deadzone > 0.5)
        {
            errors.Add("La deadzone deve essere compresa tra 0 e 0.5.");
        }

        if (!double.IsFinite(settings.LookSensitivity) || settings.LookSensitivity < 0.1 || settings.LookSensitivity > 3.0)
        {
            errors.Add("La sensibilità dello sguardo deve essere compresa tra 0.1 e 3.0.");
        }

        var rawBindings = input.Bindings ?? new Dictionary<string, List<string>>();

        foreach (var key in rawBindings.Keys)
        {
            if (!ActionCatalog.TryParse(key, out _))
            {
                errors.Add($"Azione sconosciuta: \"{key}\".");
            }
        }

        var normalizedBindings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var definition in ActionCatalog.All)
        {
            var actionKey = definition.Action.ToString();
            rawBindings.TryGetValue(actionKey, out var rawKeys);
            rawKeys ??= new List<string>();

            if (rawKeys.Count > MaxKeysPerAction)
            {
                errors.Add($"\"{definition.Label}\" ha troppi tasti (massimo {MaxKeysPerAction}).");
            }

            var keys = new List<string>();
            foreach (var token in rawKeys)
            {
                if (string.IsNullOrEmpty(token) || !KeyCatalog.IsKnown(token))
                {
                    errors.Add($"Tasto sconosciuto per \"{definition.Label}\": \"{token}\".");
                    continue;
                }

                if (keys.Contains(token, StringComparer.Ordinal))
                {
                    errors.Add($"Il tasto {KeyCatalog.Label(token)} è ripetuto su \"{definition.Label}\".");
                    continue;
                }

                if (owners.TryGetValue(token, out var otherAction))
                {
                    errors.Add(
                        $"Il tasto {KeyCatalog.Label(token)} è assegnato sia a \"{KeyCatalog.ActionLabel(otherAction)}\" sia a \"{definition.Label}\".");
                    continue;
                }

                keys.Add(token);
                owners[token] = actionKey;
            }

            normalizedBindings[actionKey] = keys;
        }

        normalized = new BindingProfile
        {
            SchemaVersion = 1,
            Name = name,
            Bindings = normalizedBindings,
            Settings = settings.Clone(),
        };

        return errors.Count == 0;
    }
}

/// <summary>Operazioni di modifica del profilo usate dall'editor (dashboard e app Android).</summary>
public static class BindingEditor
{
    /// <summary>
    /// Aggiunge un tasto a un'azione. Se il tasto era assegnato a un'altra azione viene
    /// spostato (un tasto fisico può avere un solo significato alla volta).
    /// </summary>
    public static BindingProfile AddBinding(
        BindingProfile profile,
        GameAction action,
        string token,
        out GameAction? movedFrom)
    {
        ArgumentNullException.ThrowIfNull(profile);
        movedFrom = null;

        if (!KeyCatalog.IsKnown(token))
        {
            throw new ArgumentException($"Tasto sconosciuto: {token}", nameof(token));
        }

        var result = profile.Clone();
        var targetKey = action.ToString();
        var targetKeys = result.KeysFor(action).ToList();

        if (targetKeys.Contains(token, StringComparer.Ordinal))
        {
            return result;
        }

        if (targetKeys.Count >= ProfileValidator.MaxKeysPerAction)
        {
            throw new InvalidOperationException(
                $"\"{ActionCatalog.Get(action).Label}\" ha già {ProfileValidator.MaxKeysPerAction} tasti. Rimuovine uno prima.");
        }

        foreach (var definition in ActionCatalog.All)
        {
            if (definition.Action == action)
            {
                continue;
            }

            var otherKey = definition.Action.ToString();
            if (!result.Bindings.TryGetValue(otherKey, out var otherKeys))
            {
                continue;
            }

            if (otherKeys.Remove(token))
            {
                movedFrom = definition.Action;
            }
        }

        targetKeys.Add(token);
        result.Bindings[targetKey] = targetKeys;
        return result;
    }

    public static BindingProfile RemoveBinding(BindingProfile profile, GameAction action, string token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var result = profile.Clone();
        var actionKey = action.ToString();
        var keys = result.KeysFor(action).ToList();
        keys.Remove(token);
        result.Bindings[actionKey] = keys;
        return result;
    }

    public static BindingProfile ReplaceActionBindings(BindingProfile profile, GameAction action, string token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!KeyCatalog.IsKnown(token))
        {
            throw new ArgumentException($"Tasto sconosciuto: {token}", nameof(token));
        }

        var result = profile.Clone();
        foreach (var definition in ActionCatalog.All)
        {
            if (result.Bindings.TryGetValue(definition.Action.ToString(), out var keys))
            {
                keys.Remove(token);
            }
        }

        result.Bindings[action.ToString()] = new List<string> { token };
        return result;
    }
}
