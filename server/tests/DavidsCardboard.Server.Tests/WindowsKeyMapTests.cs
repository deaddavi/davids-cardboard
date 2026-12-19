using DavidsCardboard.Core;
using DavidsCardboard.Server.Input;
using Xunit;

namespace DavidsCardboard.Server.Tests;

public class WindowsKeyMapTests
{
    [Theory]
    [InlineData(0x41u, "KeyA")]
    [InlineData(0x57u, "KeyW")]
    [InlineData(0x5Au, "KeyZ")]
    [InlineData(0x30u, "Digit0")]
    [InlineData(0x39u, "Digit9")]
    [InlineData(0x70u, "F1")]
    [InlineData(0x7Bu, "F12")]
    [InlineData(0x60u, "Numpad0")]
    [InlineData(0x69u, "Numpad9")]
    [InlineData(0x20u, "Space")]
    [InlineData(0x1Bu, "Escape")]
    [InlineData(0x09u, "Tab")]
    [InlineData(0x08u, "Backspace")]
    [InlineData(0x14u, "CapsLock")]
    [InlineData(0x6Au, "NumpadMultiply")]
    [InlineData(0x6Bu, "NumpadAdd")]
    [InlineData(0x6Du, "NumpadSubtract")]
    [InlineData(0x6Eu, "NumpadDecimal")]
    [InlineData(0x6Fu, "NumpadDivide")]
    [InlineData(0xDBu, "BracketLeft")]
    [InlineData(0xDDu, "BracketRight")]
    [InlineData(0xDCu, "Backslash")]
    [InlineData(0xBAu, "Semicolon")]
    [InlineData(0xDEu, "Quote")]
    [InlineData(0xC0u, "Backquote")]
    [InlineData(0xBCu, "Comma")]
    [InlineData(0xBEu, "Period")]
    [InlineData(0xBFu, "Slash")]
    public void Basic_keys_map_to_w3c_tokens(uint vk, string expected)
    {
        Assert.True(WindowsKeyMap.TryMap(vk, 0, extended: false, out var token));
        Assert.Equal(expected, token);
    }

    [Fact]
    public void Enter_distinguishes_main_keyboard_from_numpad_using_extended_flag()
    {
        Assert.True(WindowsKeyMap.TryMap(0x0D, 0x1C, extended: false, out var enter));
        Assert.Equal("Enter", enter);
        Assert.True(WindowsKeyMap.TryMap(0x0D, 0x1C, extended: true, out var numpadEnter));
        Assert.Equal("NumpadEnter", numpadEnter);
    }

    [Theory]
    [InlineData(0xA0u, 0, false, "ShiftLeft")]
    [InlineData(0xA1u, 0, false, "ShiftRight")]
    [InlineData(0x10u, 0x2A, false, "ShiftLeft")]
    [InlineData(0x10u, 0x36, false, "ShiftRight")]
    [InlineData(0xA2u, 0, false, "ControlLeft")]
    [InlineData(0xA3u, 0, false, "ControlRight")]
    [InlineData(0x11u, 0, false, "ControlLeft")]
    [InlineData(0x11u, 0, true, "ControlRight")]
    [InlineData(0xA4u, 0, false, "AltLeft")]
    [InlineData(0xA5u, 0, false, "AltRight")]
    [InlineData(0x12u, 0, false, "AltLeft")]
    [InlineData(0x12u, 0, true, "AltRight")]
    public void Modifiers_map_specific_and_generic_virtual_keys(uint vk, uint scan, bool extended, string expected)
    {
        Assert.True(WindowsKeyMap.TryMap(vk, scan, extended, out var token));
        Assert.Equal(expected, token);
    }

    [Theory]
    [InlineData(0x25u, true, "ArrowLeft")]
    [InlineData(0x26u, true, "ArrowUp")]
    [InlineData(0x27u, true, "ArrowRight")]
    [InlineData(0x28u, true, "ArrowDown")]
    [InlineData(0x2Du, true, "Insert")]
    [InlineData(0x2Eu, true, "Delete")]
    [InlineData(0x24u, true, "Home")]
    [InlineData(0x23u, true, "End")]
    [InlineData(0x21u, true, "PageUp")]
    [InlineData(0x22u, true, "PageDown")]
    [InlineData(0x2Eu, false, "NumpadDecimal")]
    [InlineData(0xBDu, false, "Minus")]
    [InlineData(0xBDu, true, "NumpadSubtract")]
    [InlineData(0xBBu, false, "Equal")]
    [InlineData(0xBBu, true, "NumpadAdd")]
    public void Extended_keys_map_only_with_extended_flag(uint vk, bool extended, string expected)
    {
        Assert.True(WindowsKeyMap.TryMap(vk, 0, extended, out var token));
        Assert.Equal(expected, token);
    }

    [Theory]
    [InlineData(0x25u)]
    [InlineData(0x26u)]
    [InlineData(0x27u)]
    [InlineData(0x28u)]
    [InlineData(0x2Du)]
    [InlineData(0x24u)]
    [InlineData(0x23u)]
    [InlineData(0x21u)]
    [InlineData(0x22u)]
    public void Navigation_cluster_without_extended_flag_is_ignored(uint vk)
    {
        Assert.False(WindowsKeyMap.TryMap(vk, 0, extended: false, out var token));
        Assert.Equal(string.Empty, token);
    }

    [Theory]
    [InlineData(0x00u)]
    [InlineData(0x5Bu)] // Left Windows
    [InlineData(0x5Cu)] // Right Windows
    [InlineData(0x5Du)] // Apps
    [InlineData(0xE2u)] // IntlBackslash (non in catalogo)
    [InlineData(0xFFu)]
    public void Unknown_virtual_keys_are_ignored_and_clear_the_token(uint vk)
    {
        Assert.False(WindowsKeyMap.TryMap(vk, 0x2A, extended: false, out var token));
        Assert.Equal(string.Empty, token);
    }

    [Fact]
    public void Every_mapped_token_belongs_to_the_shared_key_catalog()
    {
        // Invariante: un tasto che l'hook può produrre deve essere bindabile e conoscibile
        // da server, dashboard e app Android (stesso catalogo).
        uint[] scans = { 0, 0x1C, 0x2A, 0x36, 0x47, 0x48 };
        for (uint vk = 0; vk <= 0xFF; vk++)
        {
            foreach (var scan in scans)
            {
                foreach (var extended in new[] { false, true })
                {
                    if (WindowsKeyMap.TryMap(vk, scan, extended, out var token))
                    {
                        Assert.False(string.IsNullOrEmpty(token), $"Token vuoto per VK 0x{vk:X2}");
                        Assert.True(
                            KeyCatalog.IsKnown(token),
                            $"VK 0x{vk:X2} (scan 0x{scan:X2}, extended={extended}) produce il token sconosciuto {token}");
                    }
                    else
                    {
                        Assert.Equal(string.Empty, token);
                    }
                }
            }
        }
    }
}
