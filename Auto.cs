using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace WallNote;

public class AutoSettings
{
    public bool Enabled { get; set; }                 // keep notes on new wallpapers automatically
    public bool Rotate { get; set; }                  // WallNote itself changes the wallpaper from a folder
    public string? Folder { get; set; }
    public int RotateMinutes { get; set; } = 60;
    public DateTime LastRotation { get; set; } = DateTime.MinValue;
    public int Index { get; set; }
}

/// <summary>
/// Auto mode runs "WallNote --auto" from Windows Task Scheduler every few minutes. Each run takes a
/// moment and exits, so nothing stays in memory between runs.
/// </summary>
public static class AutoStore
{
    const string TaskName = "WallNote Auto";
    static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp" };
    static string FilePath => Path.Combine(ProjectStore.Dir, "auto.json");

    public static AutoSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AutoSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* defaults */ }
        return new AutoSettings();
    }

    public static void Save(AutoSettings s)
    {
        Directory.CreateDirectory(ProjectStore.Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static bool FolderHasPictures(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder) && Pictures(folder).Any();

    static IEnumerable<string> Pictures(string folder) =>
        Directory.EnumerateFiles(folder)
                 .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                 .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

    public static bool RotationDue(AutoSettings s) =>
        DateTime.Now - s.LastRotation >= TimeSpan.FromMinutes(Math.Max(5, s.RotateMinutes));

    /// <summary>Next picture of the rotation folder (and remembers where we are).</summary>
    public static string? NextPicture(AutoSettings s)
    {
        if (!FolderHasPictures(s.Folder)) return null;
        var list = Pictures(s.Folder!).ToList();
        string pick = list[s.Index % list.Count];
        s.Index = (s.Index + 1) % list.Count;
        s.LastRotation = DateTime.Now;
        Save(s);
        return pick;
    }

    /// <summary>Create or remove the scheduled task so it matches the settings.</summary>
    public static void ApplySchedule(AutoSettings s)
    {
        if (!s.Enabled)
        {
            RunSchtasks($"/Delete /TN \"{TaskName}\" /F", ignoreFailure: true);
            return;
        }

        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown program path.");
        int minutes = s.Rotate ? 5 : 15;
        RunSchtasks($"/Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --auto\" /SC MINUTE /MO {minutes} /F", ignoreFailure: false);
    }

    static void RunSchtasks(string args, bool ignoreFailure)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start schtasks.");
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 && !ignoreFailure)
            throw new InvalidOperationException("Windows Task Scheduler said: " + err.Trim());
    }
}
