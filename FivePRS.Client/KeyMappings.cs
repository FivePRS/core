using System.Collections.Generic;
using CitizenFX.FiveM.Client;

namespace FivePRS.Client
{
    public static class KeyMappings
    {
        private const string TextButtonPrefix = "t_";

        private static readonly Dictionary<string, string> Defaults = new();

        private static readonly Dictionary<string, string> KeyNames = new()
        {
            ["LSHIFT"]   = "Left Shift",
            ["RSHIFT"]   = "Right Shift",
            ["LCONTROL"] = "Left Ctrl",
            ["RCONTROL"] = "Right Ctrl",
            ["LMENU"]    = "Left Alt",
            ["RMENU"]    = "Right Alt",
            ["RETURN"]   = "Enter",
            ["END"]      = "End",
            ["HOME"]     = "Home",
            ["DELETE"]   = "Delete",
            ["INSERT"]   = "Insert",
            ["PAGEUP"]   = "Page Up",
            ["PAGEDOWN"] = "Page Down",
            ["SPACE"]    = "Space",
            ["BACK"]     = "Backspace",
            ["TAB"]      = "Tab",
        };

        public static void Register(string command, string description, string defaultKey)
        {
            Defaults[command] = defaultKey;
            Native.RegisterKeyMapping(command, description, "keyboard", defaultKey);
        }

        public static string? Label(string command)
        {
            var button = Native.GetControlInstructionalButton(0, unchecked((int)((uint)Native.GetHashKey(command) | 0x80000000)), true);
            if (button is not null && button.StartsWith(TextButtonPrefix) && button.Length > TextButtonPrefix.Length)
                return button.Substring(TextButtonPrefix.Length);

            if (!Defaults.TryGetValue(command, out var key) || string.IsNullOrEmpty(key)) return null;
            return KeyNames.TryGetValue(key.ToUpperInvariant(), out var name) ? name : key.ToUpperInvariant();
        }
    }
}
