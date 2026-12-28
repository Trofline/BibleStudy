namespace BibleStudy.Core;

/// <summary>
/// The shortcuts of the program as text ("Ctrl+Shift+K"). They are written for a PC; on a Mac "Ctrl" is the ⌘ key, and the few that belong to
/// the Mac itself get other keys. "Control" is the ⌃ key of a Mac (only there a key of its own).
/// </summary>
public static class KeyNames
{
    /// <summary>
    /// The default of an action on a Mac: ⌘Tab switches programs, ⌘Space opens Spotlight and F11 shows the desktop, so none of the three ever
    /// reached the program. Changing tabs is ⌃Tab there, as in every browser.
    /// </summary>
    public static string MacDefault(string id, string pc) => id switch
    {
        "tabnext" => "Control+Tab",
        "tabprev" => "Control+Shift+Tab",
        "loupe" => "Ctrl+Shift+L",
        "focus" => "Ctrl+Shift+F",
        _ => pc,
    };

    /// <summary>⌥← and ⌥→ move word by word in a text field of a Mac: while somebody writes they must not leave the chapter.</summary>
    public static bool MacWhenTyping(string id, bool pc) => pc && id is not ("back" or "forward");

    /// <summary>A shortcut as a Mac writes it: ⌃⌥⇧⌘ in this order and the key, without plus signs.</summary>
    public static string PrettyMac(string gesture)
    {
        if (gesture.Length == 0) return "";
        var parts = gesture.Split('+');
        var text = (parts.Contains("Control") ? "⌃" : "") + (parts.Contains("Alt") ? "⌥" : "") + (parts.Contains("Shift") ? "⇧" : "") + (parts.Contains("Ctrl") ? "⌘" : "");
        var key = parts.FirstOrDefault(p => p is not ("Control" or "Alt" or "Shift" or "Ctrl"));
        return text + key switch
        {
            null => "", "Left" => "←", "Right" => "→", "Up" => "↑", "Down" => "↓", "Home" => "↖", "End" => "↘", "Tab" => "⇥", "Plus" => "+", "Minus" => "−",
            "Return" or "Enter" => "↩", "Back" => "⌫",
            "Space" => Loc.L("Leertaste"),
            ['D', >= '0' and <= '9'] => key[1..],
            _ => key,
        };
    }
}
