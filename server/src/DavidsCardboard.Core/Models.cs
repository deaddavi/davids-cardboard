using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace DavidsCardboard.Core;

/// <summary>
/// Azioni semantiche del gioco. I tasti fisici vengono mappati su queste azioni;
/// gli assi e i pulsanti del gamepad virtuale vengono derivati da esse.
/// </summary>
public enum GameAction
{
    MoveForward,
    MoveBack,
    MoveLeft,
    MoveRight,
    LookUp,
    LookDown,
    LookLeft,
    LookRight,
    Jump,
    Crouch,
    Interact,
    Reload,
    Fire,
    Aim,
    Sprint,
    Pause,
}

public sealed record ActionDefinition(
    GameAction Action,
    string Label,
    string Group,
    string GamepadTarget);

public static class ActionCatalog
{
    public static IReadOnlyList<ActionDefinition> All { get; } = new ActionDefinition[]
    {
        new(GameAction.MoveForward, "Avanti", "movimento", "Stick sinistro ↑"),
        new(GameAction.MoveBack, "Indietro", "movimento", "Stick sinistro ↓"),
        new(GameAction.MoveLeft, "Sinistra", "movimento", "Stick sinistro ←"),
        new(GameAction.MoveRight, "Destra", "movimento", "Stick sinistro →"),
        new(GameAction.LookUp, "Guarda su", "visuale", "Stick destro ↑"),
        new(GameAction.LookDown, "Guarda giù", "visuale", "Stick destro ↓"),
        new(GameAction.LookLeft, "Guarda a sinistra", "visuale", "Stick destro ←"),
        new(GameAction.LookRight, "Guarda a destra", "visuale", "Stick destro →"),
        new(GameAction.Jump, "Salto", "azioni", "A"),
        new(GameAction.Crouch, "Accovacciati", "azioni", "B"),
        new(GameAction.Interact, "Interagisci", "azioni", "X"),
        new(GameAction.Reload, "Ricarica", "azioni", "Y"),
        new(GameAction.Fire, "Spara", "azioni", "Grilletto destro (RT)"),
        new(GameAction.Aim, "Mira", "azioni", "Grilletto sinistro (LT)"),
        new(GameAction.Sprint, "Corsa", "azioni", "Spalla sinistra (LB)"),
        new(GameAction.Pause, "Pausa", "azioni", "Start"),
    };

    private static readonly Dictionary<GameAction, ActionDefinition> ByAction =
        All.ToDictionary(d => d.Action);

    public static ActionDefinition Get(GameAction action) => ByAction[action];

    public static bool TryParse(string name, out GameAction action)
    {
        // Solo nomi canonici: evitiamo che "moveforward" e "MoveForward" creino azioni duplicate.
        if (Enum.TryParse<GameAction>(name, ignoreCase: false, out action) && Enum.IsDefined(action))
        {
            return true;
        }

        action = default;
        return false;
    }
}

public sealed class ProfileSettings
{
    public double Deadzone { get; set; } = 0.12;
    public double LookSensitivity { get; set; } = 1.0;
    public bool InvertY { get; set; } = false;
    public bool SuppressBoundKeys { get; set; } = true;

    public ProfileSettings Clone() => new()
    {
        Deadzone = Deadzone,
        LookSensitivity = LookSensitivity,
        InvertY = InvertY,
        SuppressBoundKeys = SuppressBoundKeys,
    };
}

public sealed class BindingProfile
{
    public int SchemaVersion { get; set; } = 1;
    public string Name { get; set; } = "WASD Classico";
    public Dictionary<string, List<string>> Bindings { get; set; } = new();
    public ProfileSettings Settings { get; set; } = new();

    public BindingProfile Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Name = Name,
        Bindings = Bindings.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.Ordinal),
        Settings = Settings.Clone(),
    };

    /// <summary>Token fisici associati a un'azione, oppure lista vuota.</summary>
    public IReadOnlyList<string> KeysFor(GameAction action) =>
        Bindings.TryGetValue(action.ToString(), out var keys) ? keys : Array.Empty<string>();
}

/// <summary>Stato del gamepad virtuale normalizzato. Assi in [-1, 1], grilletti in [0, 1].</summary>
public sealed class GamepadState
{
    /// <summary>Stick sinistro: +1 = destra.</summary>
    public double LeftStickX { get; set; }

    /// <summary>Stick sinistro: +1 = avanti (su).</summary>
    public double LeftStickY { get; set; }

    /// <summary>Stick destro: +1 = destra.</summary>
    public double RightStickX { get; set; }

    /// <summary>Stick destro: +1 = su (già influenzato da InvertY).</summary>
    public double RightStickY { get; set; }

    public double LeftTrigger { get; set; }
    public double RightTrigger { get; set; }

    public bool A { get; set; }
    public bool B { get; set; }
    public bool X { get; set; }
    public bool Y { get; set; }
    public bool LeftShoulder { get; set; }
    public bool RightShoulder { get; set; }
    public bool Back { get; set; }
    public bool Start { get; set; }
    public bool LeftThumb { get; set; }
    public bool RightThumb { get; set; }
    public bool DPadUp { get; set; }
    public bool DPadDown { get; set; }
    public bool DPadLeft { get; set; }
    public bool DPadRight { get; set; }

    public static GamepadState Neutral() => new();
}

public sealed class InputSnapshot
{
    public IReadOnlyList<string> ActiveActions { get; init; } = Array.Empty<string>();
    public GamepadState Gamepad { get; init; } = GamepadState.Neutral();

    public static InputSnapshot Neutral() => new();
}

public static class CardboardJson
{
    public static JsonSerializerOptions Options { get; } = Create(indented: false);

    public static JsonSerializerOptions Indented { get; } = Create(indented: true);

    private static JsonSerializerOptions Create(bool indented) => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
        PropertyNameCaseInsensitive = true,
        WriteIndented = indented,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}
