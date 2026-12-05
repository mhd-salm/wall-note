using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace WallNote;

public enum ActionId
{
    Pen, Marker, Eraser, Select, Text, Note, Box, Circle, Line,
    Undo, Redo, Delete, Save, FontUp, FontDown, Bold, EditText, ToggleToolbar,
}

public readonly record struct Gesture(Key Key, ModifierKeys Mods)
{
    public static bool IsModifierKey(Key k) =>
        k is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.DeadCharProcessed or Key.ImeProcessed;

    /// <summary>Stable text form used in the settings file, e.g. "Ctrl+Shift+Z".</summary>
    public string Serialize()
    {
        var parts = new List<string>();
        if (Mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }

    public static bool TryParse(string? s, out Gesture g)
    {
        g = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var parts = s.Split('+');
        var mods = ModifierKeys.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i])
            {
                case "Ctrl": mods |= ModifierKeys.Control; break;
                case "Alt": mods |= ModifierKeys.Alt; break;
                case "Shift": mods |= ModifierKeys.Shift; break;
                case "Win": mods |= ModifierKeys.Windows; break;
                default: return false;
            }
        }
        if (!Enum.TryParse<Key>(parts[^1], out var key)) return false;
        g = new Gesture(key, mods);
        return true;
    }

    /// <summary>Human-friendly text, e.g. "Ctrl+Z" or "Del".</summary>
    public string Display()
    {
        string k = Key switch
        {
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Delete => "Del",
            Key.Escape => "Esc",
            >= Key.D0 and <= Key.D9 => ((int)Key - (int)Key.D0).ToString(),
            _ => Key.ToString(),
        };
        var parts = new List<string>();
        if (Mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(k);
        return string.Join("+", parts);
    }
}

/// <summary>User-editable keyboard shortcuts for the editor.</summary>
public static class Shortcuts
{
    static readonly Dictionary<ActionId, string> Defaults = new()
    {
        [ActionId.Pen] = "P", [ActionId.Marker] = "M", [ActionId.Eraser] = "E", [ActionId.Select] = "V",
        [ActionId.Text] = "T", [ActionId.Note] = "N", [ActionId.Box] = "B", [ActionId.Circle] = "C",
        [ActionId.Line] = "L", [ActionId.Undo] = "Ctrl+Z", [ActionId.Redo] = "Ctrl+Y",
        [ActionId.Delete] = "Delete", [ActionId.Save] = "Ctrl+S", [ActionId.FontUp] = "Ctrl+OemPlus",
        [ActionId.FontDown] = "Ctrl+OemMinus", [ActionId.Bold] = "Ctrl+B", [ActionId.EditText] = "Return", [ActionId.ToggleToolbar] = "Tab",
    };

    public static readonly Dictionary<ActionId, string> Labels = new()
    {
        [ActionId.Pen] = "Pen tool", [ActionId.Marker] = "Marker tool", [ActionId.Eraser] = "Eraser tool",
        [ActionId.Select] = "Select / move tool", [ActionId.Text] = "Text tool", [ActionId.Note] = "Sticky note tool",
        [ActionId.Box] = "Box tool", [ActionId.Circle] = "Circle tool", [ActionId.Line] = "Line tool",
        [ActionId.Undo] = "Undo", [ActionId.Redo] = "Redo", [ActionId.Delete] = "Delete selected",
        [ActionId.Save] = "Save as wallpaper", [ActionId.FontUp] = "Bigger font", [ActionId.FontDown] = "Smaller font", [ActionId.Bold] = "Bold text",
        [ActionId.EditText] = "Edit selected text", [ActionId.ToggleToolbar] = "Show / hide toolbar",
    };

    static readonly Dictionary<ActionId, Gesture?> Map = new();
    static string FilePath => Path.Combine(ProjectStore.Dir, "shortcuts.json");

    static Shortcuts() => Load();

    static void Load()
    {
        Dictionary<string, string>? saved = null;
        try
        {
            if (File.Exists(FilePath))
                saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath));
        }
        catch { /* use defaults */ }

        foreach (var (action, def) in Defaults)
        {
            string? text = saved != null && saved.TryGetValue(action.ToString(), out var v) ? v : def;
            Map[action] = Gesture.TryParse(text, out var g) ? g : null;
        }
    }

    static void Save()
    {
        try
        {
            Directory.CreateDirectory(ProjectStore.Dir);
            var dict = Map.ToDictionary(p => p.Key.ToString(), p => p.Value?.Serialize() ?? "");
            File.WriteAllText(FilePath, JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* not fatal */ }
    }

    public static Gesture? Get(ActionId a) => Map.TryGetValue(a, out var g) ? g : null;

    public static string Display(ActionId a) => Get(a)?.Display() ?? "";

    /// <summary>Assign (or clear, with null). A key combo can only belong to one action.</summary>
    public static void Set(ActionId a, Gesture? g)
    {
        if (g != null)
            foreach (var other in Map.Keys.ToList())
                if (other != a && Map[other] == g) Map[other] = null;
        Map[a] = g;
        Save();
    }

    public static void ResetAll()
    {
        foreach (var (action, def) in Defaults)
            Map[action] = Gesture.TryParse(def, out var g) ? g : null;
        Save();
    }

    public static ActionId? Match(Key key, ModifierKeys mods, bool typing)
    {
        foreach (var (action, g) in Map)
        {
            if (g == null || g.Value.Key != key || g.Value.Mods != mods) continue;
            if (typing)
            {
                // while typing in a text box only Ctrl/Alt combos for these actions stay active
                bool combo = (mods & (ModifierKeys.Control | ModifierKeys.Alt)) != 0;
                if (!(combo && action is ActionId.Save or ActionId.FontUp or ActionId.FontDown or ActionId.Bold)) continue;
            }
            return action;
        }
        return null;
    }
}

/// <summary>
/// Global hotkeys that work even when WallNote isn't running: they are stored on Start-menu
/// shortcuts, so Windows itself launches the app (no background process needed).
/// </summary>
public static class WindowsHotkeys
{
    public static string LinkPath(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), $"WallNote - {name}.lnk");

    public static string? Read(string name)
    {
        var path = LinkPath(name);
        if (!File.Exists(path)) return null;
        object? shell = null, lnk = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            dynamic sh = shell!;
            lnk = sh.CreateShortcut(path);
            string hk = ((dynamic)lnk).Hotkey;
            return string.IsNullOrWhiteSpace(hk) ? null : hk.Replace(" ", "");
        }
        catch { return null; }
        finally
        {
            if (lnk != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lnk);
            if (shell != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    public static void Write(string name, string args, string? hotkey)
    {
        var path = LinkPath(name);
        if (!File.Exists(path) && hotkey == null) return;
        object? shell = null, lnk = null;
        try
        {
            string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown program path.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            dynamic sh = shell!;
            lnk = sh.CreateShortcut(path);
            dynamic l = lnk!;
            l.TargetPath = exe;
            l.Arguments = args;
            l.WorkingDirectory = Path.GetDirectoryName(exe)!;
            l.IconLocation = exe + ",0";
            l.Description = "WallNote - " + name;
            l.Hotkey = hotkey ?? "";
            l.Save();
        }
        finally
        {
            if (lnk != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lnk);
            if (shell != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>Windows needs two modifiers and a letter, digit or F-key. Returns null if the combo is not allowed.</summary>
    public static string? ToHotkeyString(Gesture g)
    {
        int mods = (g.Mods.HasFlag(ModifierKeys.Control) ? 1 : 0)
                 + (g.Mods.HasFlag(ModifierKeys.Alt) ? 1 : 0)
                 + (g.Mods.HasFlag(ModifierKeys.Shift) ? 1 : 0);
        if (mods < 2 || g.Mods.HasFlag(ModifierKeys.Windows)) return null;

        string? key = g.Key switch
        {
            >= Key.A and <= Key.Z => g.Key.ToString(),
            >= Key.D0 and <= Key.D9 => ((int)g.Key - (int)Key.D0).ToString(),
            >= Key.F1 and <= Key.F12 => g.Key.ToString(),
            _ => null,
        };
        if (key == null) return null;

        var parts = new List<string>();
        if (g.Mods.HasFlag(ModifierKeys.Control)) parts.Add("CTRL");
        if (g.Mods.HasFlag(ModifierKeys.Alt)) parts.Add("ALT");
        if (g.Mods.HasFlag(ModifierKeys.Shift)) parts.Add("SHIFT");
        parts.Add(key);
        return string.Join("+", parts);
    }
}
