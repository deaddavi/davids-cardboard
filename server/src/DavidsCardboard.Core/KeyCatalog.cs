namespace DavidsCardboard.Core;

/// <summary>
/// Token dei tasti fisici. Usiamo i codici W3C KeyboardEvent.code (indipendenti dal layout:
/// "KeyW" è il tasto fisico che su una tastiera italiana produce W, su una francese produce Z).
/// Lo stesso formato viene usato dal client Android e dal server.
/// </summary>
public static class KeyCatalog
{
    private static readonly Dictionary<string, string> Labels = BuildLabels();
    private static readonly HashSet<string> Known = new(Labels.Keys, StringComparer.Ordinal);
    private static readonly HashSet<string> MouseTokens = new(StringComparer.Ordinal)
    {
        "MouseLeft", "MouseRight", "MouseMiddle", "MouseBack", "MouseForward",
        "WheelUp", "WheelDown", "WheelLeft", "WheelRight",
    };

    public static IReadOnlyCollection<string> AllTokens => Labels.Keys;
    public static IReadOnlyCollection<string> MouseTokenList => MouseTokens;
    public static bool IsKnown(string token) => Known.Contains(token);

    /// <summary>Vero per i token generati dal mouse (pulsanti e rotellina) invece che dalla tastiera.</summary>
    public static bool IsMouseToken(string token) => MouseTokens.Contains(token);

    public static string Label(string token) => Labels.TryGetValue(token, out var label) ? label : token;

    public static string ActionLabel(string action) =>
        ActionCatalog.TryParse(action, out var parsed) ? ActionCatalog.Get(parsed).Label : action;

    private static Dictionary<string, string> BuildLabels()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var c = 'A'; c <= 'Z'; c++)
        {
            map[$"Key{c}"] = c.ToString();
        }

        for (var d = '0'; d <= '9'; d++)
        {
            map[$"Digit{d}"] = d.ToString();
            map[$"Numpad{d}"] = $"Num {d}";
        }

        for (var f = 1; f <= 12; f++)
        {
            map[$"F{f}"] = $"F{f}";
        }

        map["ArrowUp"] = "↑";
        map["ArrowDown"] = "↓";
        map["ArrowLeft"] = "←";
        map["ArrowRight"] = "→";
        map["Space"] = "Spazio";
        map["Enter"] = "Invio";
        map["NumpadEnter"] = "Invio num.";
        map["Escape"] = "Esc";
        map["Tab"] = "Tab";
        map["Backspace"] = "Backspace";
        map["CapsLock"] = "Bloc Maiusc";
        map["ShiftLeft"] = "Shift sx";
        map["ShiftRight"] = "Shift dx";
        map["ControlLeft"] = "Ctrl sx";
        map["ControlRight"] = "Ctrl dx";
        map["AltLeft"] = "Alt sx";
        map["AltRight"] = "Alt dx";
        map["Minus"] = "-";
        map["Equal"] = "=";
        map["BracketLeft"] = "[";
        map["BracketRight"] = "]";
        map["Backslash"] = "\\";
        map["Semicolon"] = ";";
        map["Quote"] = "'";
        map["Backquote"] = "`";
        map["Comma"] = ",";
        map["Period"] = ".";
        map["Slash"] = "/";
        map["Insert"] = "Ins";
        map["Delete"] = "Canc";
        map["Home"] = "Home";
        map["End"] = "Fine";
        map["PageUp"] = "Pag su";
        map["PageDown"] = "Pag giù";
        map["NumpadAdd"] = "Num +";
        map["NumpadSubtract"] = "Num -";
        map["NumpadMultiply"] = "Num *";
        map["NumpadDivide"] = "Num /";
        map["NumpadDecimal"] = "Num .";

        // Mouse: pulsanti fisici e rotellina (hook WH_MOUSE_LL lato server).
        map["MouseLeft"] = "Mouse sx";
        map["MouseRight"] = "Mouse dx";
        map["MouseMiddle"] = "Mouse centrale";
        map["MouseBack"] = "Mouse X1";
        map["MouseForward"] = "Mouse X2";
        map["WheelUp"] = "Rotellina ↑";
        map["WheelDown"] = "Rotellina ↓";
        map["WheelLeft"] = "Rotellina ←";
        map["WheelRight"] = "Rotellina →";

        return map;
    }
}
