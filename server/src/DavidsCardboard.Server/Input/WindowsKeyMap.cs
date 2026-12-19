namespace DavidsCardboard.Server.Input;

/// <summary>
/// Traduce codici tasto Windows (VK + flag extended) nei token W3C usati dal profilo.
/// I tasti non presenti nel catalogo vengono ignorati (non possono essere bindati).
/// </summary>
public static class WindowsKeyMap
{
    public static bool TryMap(uint vkCode, uint scanCode, bool extended, out string token)
    {
        token = string.Empty;

        // Lettere (VK_A..VK_Z) e cifre della fila superiore.
        if (vkCode is >= 0x41 and <= 0x5A)
        {
            token = "Key" + (char)('A' + (vkCode - 0x41));
            return true;
        }

        if (vkCode is >= 0x30 and <= 0x39)
        {
            token = "Digit" + (char)('0' + (vkCode - 0x30));
            return true;
        }

        if (vkCode is >= 0x70 and <= 0x7B)
        {
            token = "F" + (vkCode - 0x70 + 1);
            return true;
        }

        if (vkCode is >= 0x60 and <= 0x69)
        {
            token = "Numpad" + (vkCode - 0x60);
            return true;
        }

        switch (vkCode)
        {
            case 0x0D: // VK_RETURN
                token = extended ? "NumpadEnter" : "Enter";
                return true;
            case 0x20:
                token = "Space";
                return true;
            case 0x1B:
                token = "Escape";
                return true;
            case 0x09:
                token = "Tab";
                return true;
            case 0x08:
                token = "Backspace";
                return true;
            case 0x14:
                token = "CapsLock";
                return true;

            // Modificatori: il low-level hook può riportare sia il VK specifico (L/R)
            // sia quello generico (VK_SHIFT, VK_CONTROL, VK_MENU).
            case 0xA0:
                token = "ShiftLeft";
                return true;
            case 0xA1:
                token = "ShiftRight";
                return true;
            case 0x10:
                token = scanCode == 0x36 ? "ShiftRight" : "ShiftLeft";
                return true;
            case 0xA2:
                token = "ControlLeft";
                return true;
            case 0xA3:
                token = "ControlRight";
                return true;
            case 0x11:
                token = extended ? "ControlRight" : "ControlLeft";
                return true;
            case 0xA4:
                token = "AltLeft";
                return true;
            case 0xA5:
                token = "AltRight";
                return true;
            case 0x12:
                token = extended ? "AltRight" : "AltLeft";
                return true;

            // Frecce e cluster di navigazione: solo nella variante "extended".
            case 0x25:
                if (!extended) return false;
                token = "ArrowLeft";
                return true;
            case 0x26:
                if (!extended) return false;
                token = "ArrowUp";
                return true;
            case 0x27:
                if (!extended) return false;
                token = "ArrowRight";
                return true;
            case 0x28:
                if (!extended) return false;
                token = "ArrowDown";
                return true;
            case 0x2D:
                if (!extended) return false;
                token = "Insert";
                return true;
            case 0x2E:
                token = extended ? "Delete" : "NumpadDecimal";
                return true;
            case 0x24:
                if (!extended) return false;
                token = "Home";
                return true;
            case 0x23:
                if (!extended) return false;
                token = "End";
                return true;
            case 0x21:
                if (!extended) return false;
                token = "PageUp";
                return true;
            case 0x22:
                if (!extended) return false;
                token = "PageDown";
                return true;

            // Tastierino numerico: operatori.
            case 0x6A:
                token = "NumpadMultiply";
                return true;
            case 0x6B:
                token = "NumpadAdd";
                return true;
            case 0x6D:
                token = "NumpadSubtract";
                return true;
            case 0x6E:
                token = "NumpadDecimal";
                return true;
            case 0x6F:
                token = "NumpadDivide";
                return true;

            // Punteggiatura (posizione fisica, layout-indipendente).
            case 0xBD:
                token = extended ? "NumpadSubtract" : "Minus";
                return true;
            case 0xBB:
                token = extended ? "NumpadAdd" : "Equal";
                return true;
            case 0xDB:
                token = "BracketLeft";
                return true;
            case 0xDD:
                token = "BracketRight";
                return true;
            case 0xDC:
                token = "Backslash";
                return true;
            case 0xBA:
                token = "Semicolon";
                return true;
            case 0xDE:
                token = "Quote";
                return true;
            case 0xC0:
                token = "Backquote";
                return true;
            case 0xBC:
                token = "Comma";
                return true;
            case 0xBE:
                token = "Period";
                return true;
            case 0xBF:
                token = "Slash";
                return true;

            default:
                return false;
        }
    }
}
