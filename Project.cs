using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace WallNote;

public enum StartMode { Edit, Black, White }

public class ElementData
{
    public string Kind { get; set; } = "text";   // text | note | box | circle | line
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public string Text { get; set; } = "";
    public string Color { get; set; } = "#FFFFFF";
    public double Size { get; set; } = 28;       // font size or line thickness
    public bool Bold { get; set; }
    public string TextColor { get; set; } = ""; // notes only (the text colour; Color is the fill)
}

public class ProjectMeta
{
    public string Kind { get; set; } = "image";  // image | black | white
    public string? LastOutput { get; set; }
    public int Counter { get; set; }
    public string? RestoreFile { get; set; }
    public bool AutoPaused { get; set; }          // set by "restore"; cleared on the next save / apply
}

/// <summary>Everything the editor needs to start (and later save) one editing session.</summary>
public class EditorSession
{
    public ProjectMeta Meta = new();
    public BitmapSource? Original;      // background picture for "image" projects
    public BitmapSource? RestoreImage;  // wallpaper to keep for "restore" (new blank projects)
    public bool Continuing;             // true when re-opening a previous WallNote wallpaper
    public byte[] Strokes = Array.Empty<byte>();
    public List<ElementData> Elements = new();
}

public static class ProjectStore
{
    // WALLNOTE_DATA lets tests use a throw-away folder.
    public static readonly string Dir =
        Environment.GetEnvironmentVariable("WALLNOTE_DATA") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WallNote");

    static string P(string name) => Path.Combine(Dir, name);

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ProjectMeta? LoadMeta()
    {
        try
        {
            return File.Exists(P("meta.json"))
                ? JsonSerializer.Deserialize<ProjectMeta>(File.ReadAllText(P("meta.json")))
                : null;
        }
        catch { return null; }
    }

    static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the wallpaper currently on screen is the one WallNote produced last.</summary>
    public static bool IsCurrentWallNote(ProjectMeta? meta)
    {
        var cur = Wallpaper.GetCurrentPath();
        return meta?.LastOutput != null && cur != null && File.Exists(meta.LastOutput) && SamePath(cur, meta.LastOutput);
    }

    /// <summary>Full path of the wallpaper to restore, or null.</summary>
    public static string? RestorePath()
    {
        var meta = LoadMeta();
        if (meta?.RestoreFile == null) return null;
        var path = P(meta.RestoreFile);
        return File.Exists(path) ? path : null;
    }

    public static BitmapSource? LoadBitmap(string? path)
    {
        try
        {
            if (path == null || !File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapFrame.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }
        catch { return null; }
    }

    public static void SavePng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>Prepare a session: continue the previous WallNote wallpaper or start a fresh one.</summary>
    public static EditorSession Open(StartMode mode)
    {
        Directory.CreateDirectory(Dir);
        var meta = LoadMeta();
        bool ours = IsCurrentWallNote(meta);
        var s = new EditorSession();

        // Continue editing the previous WallNote wallpaper (strokes, text… all still editable).
        if (mode == StartMode.Edit && ours && meta != null)
        {
            BitmapSource? original = null;
            bool ok = true;
            if (meta.Kind == "image")
            {
                original = LoadBitmap(P("original.png"));
                ok = original != null;
            }
            if (ok)
            {
                s.Meta = meta;
                s.Continuing = true;
                s.Original = original;
                LoadNotes(s);
                return s;
            }
        }

        // Fresh project.
        s.Meta = new ProjectMeta
        {
            Counter = meta?.Counter ?? 0,
            LastOutput = meta?.LastOutput,
            RestoreFile = ours ? meta?.RestoreFile : null,
        };

        var curPath = Wallpaper.GetCurrentPath();
        if (mode == StartMode.Edit)
        {
            s.Original = LoadBitmap(curPath);
            s.Meta.Kind = s.Original != null ? "image" : "black"; // solid-colour desktop → blank page
            // The wallpaper changed since the last save: the saved notes follow onto the new picture.
            if (!ours && s.Original != null) LoadNotes(s);
        }
        else
        {
            s.Meta.Kind = mode == StartMode.White ? "white" : "black";
            if (!ours) s.RestoreImage = LoadBitmap(curPath);
        }
        return s;
    }

    static void LoadNotes(EditorSession s)
    {
        try
        {
            if (File.Exists(P("strokes.isf"))) s.Strokes = File.ReadAllBytes(P("strokes.isf"));
            if (File.Exists(P("elements.json")))
                s.Elements = JsonSerializer.Deserialize<List<ElementData>>(File.ReadAllText(P("elements.json"))) ?? new();
        }
        catch
        {
            s.Strokes = Array.Empty<byte>();
            s.Elements = new();
        }
    }

    /// <summary>True when there are saved strokes, text or shapes that could be placed on a wallpaper.</summary>
    public static bool HasNotes()
    {
        var tmp = new EditorSession();
        LoadNotes(tmp);
        return tmp.Strokes.Length > 0 || tmp.Elements.Count > 0;
    }

    /// <summary>Session for "put my notes on the wallpaper that is showing now" (no editor needed).</summary>
    public static (EditorSession? Session, string? Message) OpenForApply(string? forcedPicture = null)
    {
        var meta = LoadMeta();
        if (meta == null || !HasNotes()) return (null, "You haven't saved any notes yet. Open WallNote, add some, and save.");
        if (forcedPicture == null && IsCurrentWallNote(meta)) return (null, "Your notes are already on the current wallpaper.");

        var picture = LoadBitmap(forcedPicture ?? Wallpaper.GetCurrentPath());
        if (picture == null) return (null, "WallNote couldn't read the current wallpaper (is it a solid colour?).");

        var s = new EditorSession
        {
            Meta = new ProjectMeta { Kind = "image", Counter = meta.Counter, LastOutput = meta.LastOutput },
            Original = picture,
        };
        LoadNotes(s);
        return (s, null);
    }

    /// <summary>After "restore original": stop auto mode from putting notes back until the next save / apply.</summary>
    public static void PauseAuto()
    {
        var meta = LoadMeta();
        if (meta == null) return;
        meta.AutoPaused = true;
        File.WriteAllText(P("meta.json"), JsonSerializer.Serialize(meta, Json));
    }

    /// <summary>Write the finished wallpaper and the editable project. Returns the wallpaper file path.</summary>
    public static string Commit(EditorSession s, byte[] strokes, List<ElementData> elements, BitmapSource output)
    {
        Directory.CreateDirectory(Dir);

        s.Meta.Counter++;
        // Alternate between two file names so Windows always sees a *new* path.
        string outPath = P($"wallpaper_{s.Meta.Counter % 2}.png");
        SavePng(output, outPath);

        if (!s.Continuing)
        {
            if (s.Meta.Kind == "image" && s.Original != null)
            {
                SavePng(s.Original, P("original.png"));
                s.Meta.RestoreFile = "original.png";
            }
            else if (s.RestoreImage != null)
            {
                SavePng(s.RestoreImage, P("restore.png"));
                s.Meta.RestoreFile = "restore.png";
            }
        }

        File.WriteAllBytes(P("strokes.isf"), strokes);
        File.WriteAllText(P("elements.json"), JsonSerializer.Serialize(elements, Json));

        s.Meta.LastOutput = outPath;
        s.Meta.AutoPaused = false;
        File.WriteAllText(P("meta.json"), JsonSerializer.Serialize(s.Meta, Json));
        return outPath;
    }
}
