using System.IO;
using System.Threading;
using System.Windows;

namespace WallNote;

public partial class App : Application
{
    static Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _single = new Mutex(true, "WallNote.SingleInstance", out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        StartMode? mode = e.Args.FirstOrDefault()?.ToLowerInvariant() switch
        {
            "--edit" => StartMode.Edit,
            "--black" => StartMode.Black,
            "--white" => StartMode.White,
            _ => null
        };

        string? first = e.Args.FirstOrDefault()?.ToLowerInvariant();
        if (first == "--auto")
            AutoRun();
        else if (first == "--apply")
            ApplyNow(null);
        else if (mode == null)
            new LauncherWindow().Show();
        else
            Launch(mode.Value, null);
    }

    /// <summary>Quiet background job started by Task Scheduler: never shows a message.</summary>
    static void AutoRun()
    {
        try
        {
            var cfg = AutoStore.Load();
            var meta = ProjectStore.LoadMeta();
            if (!cfg.Enabled || meta?.AutoPaused == true)
            {
                Current.Shutdown();
                return;
            }

            string? picture = cfg.Rotate && AutoStore.RotationDue(cfg) ? AutoStore.NextPicture(cfg) : null;
            var (session, _) = ProjectStore.OpenForApply(picture);
            if (session == null)
            {
                if (picture != null) Wallpaper.Set(picture); // no notes yet: just change the picture
                Current.Shutdown();
                return;
            }
            new EditorWindow(session, headless: true).Show();
        }
        catch
        {
            Current.Shutdown();
        }
    }

    /// <summary>Puts the saved notes on the wallpaper that is showing right now, with no editor.</summary>
    public static void ApplyNow(Window? from)
    {
        try
        {
            var (session, message) = ProjectStore.OpenForApply();
            if (session == null)
            {
                MessageBox.Show(message, "WallNote", MessageBoxButton.OK, MessageBoxImage.Information);
                if (from == null) Current.Shutdown();
                return;
            }
            new EditorWindow(session, headless: true).Show();
            from?.CloseAnimated();
        }
        catch (Exception ex)
        {
            MessageBox.Show("WallNote could not apply your notes:\n\n" + ex.Message, "WallNote",
                MessageBoxButton.OK, MessageBoxImage.Error);
            if (from == null) Current.Shutdown();
        }
    }

    /// <summary>Opens the full-screen editor, then closes the launcher (if any).</summary>
    public static void Launch(StartMode mode, Window? from)
    {
        try
        {
            var session = ProjectStore.Open(mode);
            new EditorWindow(session).Show();
            from?.CloseAnimated();
        }
        catch (Exception ex)
        {
            MessageBox.Show("WallNote could not start the editor:\n\n" + ex.Message, "WallNote",
                MessageBoxButton.OK, MessageBoxImage.Error);
            if (from == null) Current.Shutdown();
        }
    }
}
