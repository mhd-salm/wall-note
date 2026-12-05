using System.Windows;
using System.Windows.Input;

namespace WallNote;

public partial class LauncherWindow : Window
{
    public LauncherWindow()
    {
        InitializeComponent();
        UiFx.AttachOpen(this);

        var meta = ProjectStore.LoadMeta();
        bool ours = ProjectStore.IsCurrentWallNote(meta);
        bool notes = ProjectStore.HasNotes();

        EditTitle.Text = ours ? "Continue editing my WallNote" : "Edit my current wallpaper";
        EditSub.Text = ours
            ? "Your notes and drawings are still editable."
            : notes
                ? "Your saved notes are placed on this wallpaper."
                : "Opens it full-screen so you can write and draw on it.";

        Hint.Text = meta?.AutoPaused == true && AutoStore.Load().Enabled
            ? "Auto mode is paused because you restored your wallpaper. It resumes when you save or apply notes."
            : "Esc closes this window.";

        ApplyBtn.Visibility = !ours && notes ? Visibility.Visible : Visibility.Collapsed;
        RestoreBtn.Visibility = ProjectStore.RestorePath() != null ? Visibility.Visible : Visibility.Collapsed;

        // everything rises into place, one after the other
        var items = new List<UIElement>();
        foreach (UIElement child in Sections.Children)
        {
            if (child == MoreList)
                foreach (UIElement row in MoreList.Children)
                {
                    if (row.Visibility == Visibility.Visible) items.Add(row);
                }
            else
                items.Add(child);
        }
        UiFx.Stagger(items);
    }

    void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not System.Windows.Controls.TextBlock) DragMove();
    }

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) this.CloseAnimated();
    }

    void Close_Click(object sender, RoutedEventArgs e) => this.CloseAnimated();
    void Edit_Click(object sender, RoutedEventArgs e) => App.Launch(StartMode.Edit, this);
    void Black_Click(object sender, RoutedEventArgs e) => App.Launch(StartMode.Black, this);
    void White_Click(object sender, RoutedEventArgs e) => App.Launch(StartMode.White, this);

    void Apply_Click(object sender, RoutedEventArgs e) => App.ApplyNow(this);

    void Auto_Click(object sender, RoutedEventArgs e)
    {
        new AutoWindow { Owner = this }.ShowDialog();
    }

    void Shortcuts_Click(object sender, RoutedEventArgs e)
    {
        new ShortcutsWindow { Owner = this }.ShowDialog();
    }

    void Restore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = ProjectStore.RestorePath();
            if (path != null)
            {
                Wallpaper.Set(path);
                ProjectStore.PauseAuto(); // keep auto mode from putting the notes straight back
            }
            this.CloseAnimated();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "WallNote", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
