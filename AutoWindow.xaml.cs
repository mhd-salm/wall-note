using System.Windows;
using System.Windows.Input;

namespace WallNote;

public partial class AutoWindow : Window
{
    public AutoWindow()
    {
        InitializeComponent();
        UiFx.AttachOpen(this);
        var s = AutoStore.Load();
        EnableBox.IsChecked = s.Enabled;
        RotateBox.IsChecked = s.Rotate;
        FolderBox.Text = s.Folder ?? "";
        MinutesBox.Text = s.RotateMinutes.ToString();
        Changed(this, new RoutedEventArgs());
    }

    void Changed(object sender, RoutedEventArgs e)
    {
        if (RotatePanel == null) return;
        bool on = RotateBox.IsChecked == true;
        RotatePanel.IsEnabled = on;
        RotatePanel.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(on ? 1 : 0.4, TimeSpan.FromMilliseconds(200)));
    }

    void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Folder with your wallpaper pictures" };
        if (!string.IsNullOrWhiteSpace(FolderBox.Text)) dlg.InitialDirectory = FolderBox.Text;
        if (dlg.ShowDialog(this) == true) FolderBox.Text = dlg.FolderName;
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = AutoStore.Load();
        bool rotate = RotateBox.IsChecked == true;
        bool enabled = EnableBox.IsChecked == true || rotate;

        if (rotate)
        {
            if (!AutoStore.FolderHasPictures(FolderBox.Text))
            {
                Status.Text = "Choose a folder that contains .jpg, .png or .bmp pictures.";
                return;
            }
            if (!int.TryParse(MinutesBox.Text, out var minutes) || minutes < 5)
            {
                Status.Text = "Pick a number of minutes: 5 or more.";
                return;
            }
            s.RotateMinutes = minutes;
            s.Folder = FolderBox.Text;
        }

        s.Enabled = enabled;
        s.Rotate = rotate;
        try
        {
            AutoStore.Save(s);
            AutoStore.ApplySchedule(s);
            Status.Foreground = System.Windows.Media.Brushes.LightGreen;
            Status.Text = enabled ? "Saved. Auto mode is on." : "Saved. Auto mode is off.";
        }
        catch (Exception ex)
        {
            Status.Foreground = System.Windows.Media.Brushes.Orange;
            Status.Text = ex.Message;
        }
    }

    void Close_Click(object sender, RoutedEventArgs e) => this.CloseAnimated();
    void Window_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) this.CloseAnimated(); }

    void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is System.Windows.Controls.Border) DragMove();
    }
}
