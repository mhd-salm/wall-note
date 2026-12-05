using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WallNote;

public partial class ShortcutsWindow : Window
{
    sealed record GlobalRow(string Name, string Args, string Label);

    static readonly GlobalRow[] Globals =
    {
        new("Edit wallpaper", "--edit", "Open the editor"),
        new("Apply notes", "--apply", "Put my notes on the current wallpaper"),
    };

    readonly Dictionary<ActionId, Button> _editorButtons = new();
    readonly Dictionary<string, Button> _globalButtons = new();
    Button? _capBtn;
    ActionId? _capAction;
    GlobalRow? _capGlobal;

    public ShortcutsWindow()
    {
        InitializeComponent();
        UiFx.AttachOpen(this);
        Build();
    }

    void Build()
    {
        Rows.Children.Clear();
        _editorButtons.Clear();
        _globalButtons.Clear();

        Rows.Children.Add(Heading("In the editor"));
        foreach (var action in Enum.GetValues<ActionId>())
            Rows.Children.Add(MakeRow(Shortcuts.Labels[action],
                b => BeginCapture(b, action, null), () => { Shortcuts.Set(action, null); Refresh(); }, out _));

        Rows.Children.Add(Heading("Windows hotkeys  (work even when WallNote is closed)", topGap: 16));
        Rows.Children.Add(new TextBlock
        {
            Text = "Use Ctrl+Alt or Ctrl+Shift plus a letter, number or F-key. Windows starts WallNote for you — nothing runs in the background.",
            Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x8E, 0x9C)),
            FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
        });
        foreach (var g in Globals)
        {
            var row = MakeRow(g.Label, b => BeginCapture(b, null, g), () => ClearGlobal(g), out var btn);
            _globalButtons[g.Name] = btn;
            Rows.Children.Add(row);
        }
        Refresh();
    }

    static TextBlock Heading(string text, double topGap = 0) => new()
    {
        Text = text, Foreground = Brushes.White,
        FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, topGap, 0, 6),
    };

    Grid MakeRow(string label, Action<Button> onCapture, Action onClear, out Button keyButton)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = label, Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xE5, 0xEA)),
            FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
        });

        var btn = new Button { Style = (Style)FindResource("KeyCap"), MinWidth = 130, Content = "" };
        btn.Click += (_, _) => onCapture(btn);
        Grid.SetColumn(btn, 1);
        grid.Children.Add(btn);

        var clear = new Button { Style = (Style)FindResource("PillBtn"), Content = "✕", ToolTip = "Remove shortcut", Padding = new Thickness(0) };
        clear.Click += (_, _) => onClear();
        Grid.SetColumn(clear, 2);
        grid.Children.Add(clear);

        keyButton = btn;
        return grid;
    }

    void Refresh()
    {
        _capBtn = null; _capAction = null; _capGlobal = null;

        // editor rows were built in enum order — rebuild the captions from the store
        int i = 0;
        foreach (var row in Rows.Children.OfType<Grid>())
        {
            if (i < Enum.GetValues<ActionId>().Length)
            {
                var action = Enum.GetValues<ActionId>()[i++];
                var btn = row.Children.OfType<Button>().First();
                _editorButtons[action] = btn;
                var d = Shortcuts.Display(action);
                btn.Content = d.Length > 0 ? d : "—";
            }
        }
        foreach (var g in Globals)
        {
            var hk = WindowsHotkeys.Read(g.Name);
            _globalButtons[g.Name].Content = hk ?? "—";
        }
    }

    void BeginCapture(Button btn, ActionId? action, GlobalRow? global)
    {
        if (_capBtn != null) Refresh();
        _capBtn = btn;
        _capAction = action;
        _capGlobal = global;
        btn.Content = "Press keys…";
        Status.Text = "";
    }

    void ClearGlobal(GlobalRow g)
    {
        try { WindowsHotkeys.Write(g.Name, g.Args, null); Status.Text = ""; }
        catch (Exception ex) { Status.Text = "Could not update the shortcut: " + ex.Message; }
        Refresh();
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_capBtn == null)
        {
            if (key == Key.Escape) this.CloseAnimated();
            return;
        }

        e.Handled = true;
        if (key == Key.Escape) { Refresh(); return; }
        if (Gesture.IsModifierKey(key)) return; // wait for the real key

        var gesture = new Gesture(key, Keyboard.Modifiers);
        if (_capAction is { } action)
        {
            Shortcuts.Set(action, gesture);
            Status.Text = "";
        }
        else if (_capGlobal is { } g)
        {
            var hk = WindowsHotkeys.ToHotkeyString(gesture);
            if (hk == null)
            {
                Status.Text = "Windows hotkeys need two of Ctrl / Alt / Shift plus a letter, number or F-key.";
            }
            else
            {
                try { WindowsHotkeys.Write(g.Name, g.Args, hk); Status.Text = ""; }
                catch (Exception ex) { Status.Text = "Could not set the hotkey: " + ex.Message; }
            }
        }
        Refresh();
    }

    void Reset_Click(object sender, RoutedEventArgs e)
    {
        Shortcuts.ResetAll();
        Status.Text = "";
        Refresh();
    }

    void Done_Click(object sender, RoutedEventArgs e) => this.CloseAnimated();

    void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button) DragMove();
    }
}
