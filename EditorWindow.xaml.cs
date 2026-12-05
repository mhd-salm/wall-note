using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

namespace WallNote;

public partial class EditorWindow : Window
{
    enum Tool { Pen, Marker, Eraser, Select, Text, Note, Box, Circle, Line }

    /// <summary>Per-element UI bookkeeping, stored in the host Grid's Tag.</summary>
    sealed class ItemInfo
    {
        public string Kind = "";
        public FrameworkElement Content = null!;
        public Border Overlay = null!, Outline = null!;
        public readonly List<Border> Handles = new();
        public bool Bold;
        public string TextColor = "#222222";
        public string Color = "#FFFFFF";
        public double Size = 4;
    }

    sealed record Snap(byte[] Isf, string Json);

    static readonly string[] Palette =
        { "#FFFFFF", "#111111", "#FF4D4D", "#FF9F1C", "#FFD60A", "#32D74B", "#0A84FF", "#BF5AF2", "#FF6EB4" };
    const string NoteColor = "#FFF3A3";

    readonly EditorSession _s;
    readonly Dictionary<Tool, double> _size = new()
    {
        [Tool.Pen] = 4, [Tool.Marker] = 18, [Tool.Eraser] = 24, [Tool.Select] = 4,
        [Tool.Text] = 30, [Tool.Note] = 20, [Tool.Box] = 4, [Tool.Circle] = 4, [Tool.Line] = 4,
    };
    readonly List<Button> _swatchButtons = new();
    readonly List<Snap> _undo = new();
    readonly List<Snap> _redo = new();

    Tool _tool = Tool.Pen;
    Color _color;
    Grid? _selected;
    Grid? _drawHost;
    Point _drawStart;
    bool _boldDefault;
    bool _toolbarShown = true;
    bool _indicatorPlaced;
    TranslateTransform? _toolbarSlide;
    readonly Dictionary<UIElement, bool> _wanted = new();
    string _noteFill = NoteColor, _noteText = "#222222";
    bool _ready, _restoring, _saving, _suppress;
    int _pxW, _pxH;
    readonly bool _headless;
    readonly Dictionary<Tool, RadioButton> _toolButtons = new();

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    /// <param name="headless">Invisible, click-through window that only renders the wallpaper and closes.</param>
    public EditorWindow(EditorSession session, bool headless = false)
    {
        _s = session;
        _headless = headless;
        InitializeComponent();

        if (headless)
        {
            Topmost = false;
            ShowActivated = false;
        }

        foreach (var rb in Bar.Children.OfType<RadioButton>())
            _toolButtons[Enum.Parse<Tool>((string)rb.Tag)] = rb;

        if (_s.Meta.Kind == "image" && _s.Original != null)
        {
            BgImage.Source = _s.Original;
            BgRect.Fill = Brushes.Black;
        }
        else
        {
            BgRect.Fill = _s.Meta.Kind == "white" ? Brushes.White : Brushes.Black;
        }

        _color = Parse(_s.Meta.Kind == "white" ? "#111111" : "#FFFFFF");
        BuildSwatches();
        HighlightSwatch(Hex(_color));

        Ink.StrokeCollected += (_, _) => QueueCommit();
        Ink.StrokeErased += (_, _) => QueueCommit();
        Ink.PreviewMouseLeftButtonUp += (_, _) => QueueCommit();
        Ink.PreviewStylusUp += (_, _) => QueueCommit();
        Ink.PreviewMouseLeftButtonDown += (_, _) => { Keyboard.ClearFocus(); Select(null); };
        Ink.SelectionMoved += (_, _) => QueueCommit();
        Ink.SelectionResized += (_, _) => QueueCommit();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    // ---------------------------------------------------------------- start-up

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Cover the whole primary screen exactly (physical pixels → DIPs).
        (_pxW, _pxH) = Wallpaper.PrimaryScreenPixels();
        var src = PresentationSource.FromVisual(this);
        var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        Left = 0;
        Top = 0;
        Width = _pxW * m.M11;
        Height = _pxH * m.M22;

        if (_headless)
        {
            // never intercept the mouse, never take focus, stay out of Alt+Tab
            var hwnd = new WindowInteropHelper(this).Handle;
            const int GWL_EXSTYLE = -20;
            SetWindowLong(hwnd, GWL_EXSTYLE,
                GetWindowLong(hwnd, GWL_EXSTYLE) | 0x20 /*TRANSPARENT*/ | 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/);
        }
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        Toolbar.MaxWidth = Math.Max(420, ActualWidth * 0.94);

        LoadStrokes(_s.Strokes);
        foreach (var d in _s.Elements) AddElement(d);

        _ready = true;

        if (_headless)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(HeadlessApply));
            return;
        }

        _undo.Add(Take());
        SetTool(Tool.Pen);
        UpdateUndoButtons();
        ApplyTooltips();

        Activate();

        // Smooth open: the editor fades in over the desktop, the toolbar glides down.
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(460)) { EasingFunction = UiFx.Out });

        _toolbarSlide = new TranslateTransform(0, -34);
        Toolbar.RenderTransform = _toolbarSlide;
        Toolbar.Opacity = 0;
        _toolbarSlide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-34, 0, TimeSpan.FromMilliseconds(520)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = UiFx.Soft });
        Toolbar.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = UiFx.Out });
    }

    // ----------------------------------------------------------------- helpers

    static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    void BuildSwatches()
    {
        foreach (var hex in Palette)
        {
            var b = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Width = 22, Height = 22, Margin = new Thickness(3, 0, 3, 0),
                Background = new SolidColorBrush(Parse(hex)), Tag = hex,
            };
            b.Click += Swatch_Click;
            _swatchButtons.Add(b);
            Swatches.Children.Add(b);
        }
    }

    void HighlightSwatch(string? hex)
    {
        foreach (var b in _swatchButtons)
        {
            bool on = hex != null && string.Equals((string)b.Tag, hex, StringComparison.OrdinalIgnoreCase);
            b.BorderBrush = on ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x88, 255, 255, 255));
            b.BorderThickness = new Thickness(on ? 3 : 1.5);
        }
    }

    void UpdateInkAttrs()
    {
        bool marker = _tool == Tool.Marker;
        double w = _size[marker ? Tool.Marker : Tool.Pen];
        Ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = _color,
            Width = w,
            Height = w,
            FitToCurve = true,
            IsHighlighter = marker,
            StylusTip = marker ? StylusTip.Rectangle : StylusTip.Ellipse,
        };
    }

    void SetTool(Tool t)
    {
        _tool = t;
        Keyboard.ClearFocus();
        Ink.Select(new StrokeCollection());

        switch (t)
        {
            case Tool.Pen:
            case Tool.Marker:
            case Tool.Eraser:
                Select(null);
                Layer.IsHitTestVisible = false;
                Ink.IsHitTestVisible = true;
                Ink.EditingMode = t == Tool.Eraser ? InkCanvasEditingMode.EraseByPoint : InkCanvasEditingMode.Ink;
                if (t == Tool.Eraser) Ink.EraserShape = new EllipseStylusShape(_size[t], _size[t]);
                else UpdateInkAttrs();
                break;

            case Tool.Select:
                // Empty space reaches the ink layer (lasso-select strokes); items on top handle themselves.
                Ink.IsHitTestVisible = true;
                Ink.EditingMode = InkCanvasEditingMode.Select;
                Layer.Background = null;
                Layer.IsHitTestVisible = true;
                Layer.Cursor = Cursors.Arrow;
                break;

            default: // Text, Note, Box, Circle, Line: click / drag on empty space creates something
                Ink.EditingMode = InkCanvasEditingMode.None;
                Ink.IsHitTestVisible = false;
                Layer.Background = Brushes.Transparent;
                Layer.IsHitTestVisible = true;
                Layer.Cursor = t == Tool.Text ? Cursors.IBeam : Cursors.Cross;
                break;
        }

        if (_selected == null)
        {
            _suppress = true;
            SizeSlider.Value = Math.Clamp(_size[t], SizeSlider.Minimum, SizeSlider.Maximum);
            _suppress = false;
        }
        UpdateSizeUi();
        MoveIndicator(t);
    }

    // ------------------------------------------------------------- font size

    bool TextContext =>
        _selected != null
            ? ((ItemInfo)_selected.Tag).Content is TextBox
            : _tool is Tool.Text or Tool.Note;

    void UpdateSizeUi()
    {
        bool text = TextContext;
        bool eraser = _selected == null && _tool == Tool.Eraser;
        bool nothing = _selected == null && _tool == Tool.Select;
        bool colors = !eraser && !nothing;
        bool size = !text && !nothing;

        SetVisible(ColorsPanel, colors);
        SetVisible(SizeSlider, size);
        SetVisible(FontPanel, text);
        SetVisible(Inspector, colors || size || text);

        if (text && !FontBox.IsKeyboardFocused)
            FontBox.Text = ((int)Math.Round(CurrentFontSize())).ToString();

        bool bold = _selected != null ? ((ItemInfo)_selected.Tag).Bold : _boldDefault;
        BoldBtn.IsChecked = bold;
        NoteTextBtn.Visibility = NoteContext ? Visibility.Visible : Visibility.Collapsed;
        if (!NoteContext) NoteTextBtn.IsChecked = false;
    }

    // ------------------------------------------------------------- animation helpers

    /// <summary>Show or hide a part of the toolbar with a soft fade + slide.</summary>
    void SetVisible(FrameworkElement el, bool show)
    {
        _wanted[el] = show;
        if (!_ready || _headless)
        {
            el.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        if (show)
        {
            if (el.Visibility == Visibility.Visible && el.Opacity >= 0.99) return;
            el.Visibility = Visibility.Visible;
            if (el.RenderTransform is not TranslateTransform slide)
            {
                slide = new TranslateTransform();
                el.RenderTransform = slide;
            }
            el.BeginAnimation(OpacityProperty,
                new DoubleAnimation(el.Opacity, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = UiFx.Out });
            slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = UiFx.Out });
        }
        else
        {
            if (el.Visibility != Visibility.Visible) return;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)) { EasingFunction = UiFx.Out };
            fade.Completed += (_, _) =>
            {
                if (_wanted.TryGetValue(el, out var wanted) && !wanted) el.Visibility = Visibility.Collapsed;
            };
            el.BeginAnimation(OpacityProperty, fade);
        }
    }

    /// <summary>The blue highlight glides (with a tiny overshoot) to the chosen tool.</summary>
    void MoveIndicator(Tool t)
    {
        if (!_toolButtons.TryGetValue(t, out var rb) || !ToolsGrid.IsLoaded) return;
        double x = rb.TranslatePoint(new Point(0, 0), ToolsGrid).X;
        var dur = _indicatorPlaced ? TimeSpan.FromMilliseconds(340) : TimeSpan.Zero;
        _indicatorPlaced = true;
        IndicatorMove.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(x, dur) { EasingFunction = new BackEase { Amplitude = 0.32, EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>New items pop in.</summary>
    void PopIn(FrameworkElement el)
    {
        if (!_ready || _restoring || _headless) return;
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        var sc = new ScaleTransform(0.86, 0.86);
        el.RenderTransform = sc;
        var d = TimeSpan.FromMilliseconds(260);
        sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, d) { EasingFunction = UiFx.Soft });
        sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, d) { EasingFunction = UiFx.Soft });
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    }

    /// <summary>Resize handles and the selection outline appear with a little spring.</summary>
    void PopHandles(ItemInfo info)
    {
        if (!_ready || _restoring || _headless) return;
        info.Outline.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        int i = 0;
        foreach (var h in info.Handles)
        {
            h.RenderTransformOrigin = new Point(0.5, 0.5);
            var sc = new ScaleTransform(0.2, 0.2);
            h.RenderTransform = sc;
            var begin = TimeSpan.FromMilliseconds(i++ * 25);
            var d = TimeSpan.FromMilliseconds(240);
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.2, 1, d) { BeginTime = begin, EasingFunction = UiFx.Soft });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.2, 1, d) { BeginTime = begin, EasingFunction = UiFx.Soft });
        }
    }

    /// <summary>Deleted items shrink and fade away.</summary>
    void RemoveAnimated(Grid host)
    {
        if (_selected == host) Select(null);
        host.IsHitTestVisible = false;
        host.RenderTransformOrigin = new Point(0.5, 0.5);
        var sc = new ScaleTransform(1, 1);
        host.RenderTransform = sc;
        var d = TimeSpan.FromMilliseconds(170);
        sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, d));
        sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, d));
        var fade = new DoubleAnimation(0, d);
        fade.Completed += (_, _) =>
        {
            Layer.Children.Remove(host);
            QueueCommit();
        };
        host.BeginAnimation(OpacityProperty, fade);
    }

    Grid AddElementAnimated(ElementData d)
    {
        var host = AddElement(d);
        PopIn(host);
        return host;
    }

    double CurrentFontSize() =>
        _selected != null ? ((ItemInfo)_selected.Tag).Size : _size[_tool is Tool.Note ? Tool.Note : Tool.Text];

    void SetFontSize(double v)
    {
        v = Math.Clamp(Math.Round(v), 8, 400);
        if (_selected != null && (ItemInfo)_selected.Tag is { Content: TextBox tb } info)
        {
            info.Size = v;
            tb.FontSize = v;
            _size[info.Kind == "note" ? Tool.Note : Tool.Text] = v;
            QueueCommit();
        }
        else if (_tool is Tool.Text or Tool.Note)
        {
            _size[_tool] = v;
        }
        FontBox.Text = ((int)v).ToString();
    }

    void ChangeFont(int direction)
    {
        double cur = CurrentFontSize();
        double step = Math.Max(2, Math.Round(cur * 0.1));
        SetFontSize(cur + direction * step);
    }

    void FontUp_Click(object sender, RoutedEventArgs e) => ChangeFont(+1);
    void FontDown_Click(object sender, RoutedEventArgs e) => ChangeFont(-1);

    void FontBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplyFontBox();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    void FontBox_LostFocus(object sender, RoutedEventArgs e) => ApplyFontBox();

    void ApplyFontBox()
    {
        if (double.TryParse(FontBox.Text, out var v) && v > 0) SetFontSize(v);
        else UpdateSizeUi();
    }

    // ----------------------------------------------------------- toolbar events

    void Tool_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        SetTool(Enum.Parse<Tool>((string)((RadioButton)sender).Tag));
    }

    void Swatch_Click(object sender, RoutedEventArgs e) => ApplyPaletteColor((string)((Button)sender).Tag);

    void HexBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var text = HexBox.Text.Trim();
        if (!text.StartsWith('#')) text = "#" + text;
        try
        {
            var c = Parse(text);
            ApplyPaletteColor(Hex(c));
            HexBox.Text = Hex(c);
        }
        catch { HexBox.Text = ""; }
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    bool NoteContext =>
        _selected != null ? ((ItemInfo)_selected.Tag).Kind == "note" : _tool == Tool.Note;

    void ApplyPaletteColor(string hex)
    {
        // Notes have two colours: the paper and the writing. The "Text colour" toggle picks which one.
        if (NoteContext && NoteTextBtn.IsChecked == true)
        {
            if (_selected != null) ApplyNoteTextColor(_selected, hex);
            else _noteText = hex;
            HighlightSwatch(hex);
            QueueCommit();
            return;
        }

        if (_selected == null && _tool == Tool.Note)
        {
            _noteFill = hex;
            HighlightSwatch(hex);
            return;
        }

        _color = Parse(hex);
        HighlightSwatch(hex);
        UpdateInkAttrs();
        if (_selected != null)
        {
            ApplyColor(_selected, hex);
            QueueCommit();
        }
    }

    void ApplyNoteTextColor(Grid host, string hex)
    {
        var info = (ItemInfo)host.Tag;
        info.TextColor = hex;
        if (info.Content is TextBox tb)
        {
            var brush = new SolidColorBrush(Parse(hex));
            tb.Foreground = brush;
            tb.CaretBrush = brush;
        }
    }

    // ----------------------------------------------------------------- bold

    void ApplyBold(bool on)
    {
        if (_selected != null && (ItemInfo)_selected.Tag is { Content: TextBox tb } info)
        {
            info.Bold = on;
            tb.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            QueueCommit();
        }
        else
        {
            _boldDefault = on;
        }
        _suppress = true;
        BoldBtn.IsChecked = on;
        _suppress = false;
    }

    void Bold_Click(object sender, RoutedEventArgs e) => ApplyBold(BoldBtn.IsChecked == true);

    void ToggleBold()
    {
        if (!TextContext) return;
        ApplyBold(!(BoldBtn.IsChecked == true));
    }

    void Size_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _suppress) return;
        double v = e.NewValue;
        if (_selected != null)
        {
            var info = (ItemInfo)_selected.Tag;
            info.Size = v;
            if (info.Content is TextBox tb) tb.FontSize = v;
            else if (info.Content is Shapes.Shape sh) sh.StrokeThickness = v;
        }
        else
        {
            _size[_tool] = v;
            if (_tool == Tool.Eraser) Ink.EraserShape = new EllipseStylusShape(v, v);
            else UpdateInkAttrs();
        }
    }

    void Size_Done(object sender, MouseButtonEventArgs e) => QueueCommit();

    void Undo_Click(object sender, RoutedEventArgs e) => Undo();
    void Redo_Click(object sender, RoutedEventArgs e) => Redo();

    void Clear_Click(object sender, RoutedEventArgs e)
    {
        Keyboard.ClearFocus();
        Ink.Strokes.Clear();
        Layer.Children.Clear();
        _selected = null;
        QueueCommit();
    }

    void Save_Click(object sender, RoutedEventArgs e) => SaveAndSet();
    void Cancel_Click(object sender, RoutedEventArgs e) => CancelEditing();

    void Hide_Click(object sender, RoutedEventArgs e)
    {
        if (!_toolbarShown) return;
        _toolbarShown = false;
        var d = TimeSpan.FromMilliseconds(240);
        _toolbarSlide?.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-30, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        var fade = new DoubleAnimation(0, d);
        fade.Completed += (_, _) => { if (!_toolbarShown) Toolbar.Visibility = Visibility.Collapsed; };
        Toolbar.BeginAnimation(OpacityProperty, fade);

        ShowBar.Visibility = Visibility.Visible;
        ShowBar.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = TimeSpan.FromMilliseconds(160) });
    }

    void ShowBar_Click(object sender, RoutedEventArgs e)
    {
        if (_toolbarShown) return;
        _toolbarShown = true;
        Toolbar.Visibility = Visibility.Visible;
        _toolbarSlide?.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-30, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = UiFx.Soft });
        Toolbar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => { if (_toolbarShown) ShowBar.Visibility = Visibility.Collapsed; };
        ShowBar.BeginAnimation(OpacityProperty, fade);
    }

    void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelection();

    void Keys_Click(object sender, RoutedEventArgs e)
    {
        new ShortcutsWindow { Owner = this }.ShowDialog();
        ApplyTooltips();
        Activate();
    }

    void DeleteSelection()
    {
        if (_selected != null)
        {
            RemoveAnimated(_selected);
            return;
        }
        var picked = Ink.GetSelectedStrokes();
        if (picked.Count > 0)
        {
            var toRemove = new StrokeCollection(picked);
            Ink.Select(new StrokeCollection());
            Ink.Strokes.Remove(toRemove);
            QueueCommit();
        }
    }

    void ApplyTooltips()
    {
        foreach (var (tool, rb) in _toolButtons)
            rb.ToolTip = Tip(tool.ToString(), Enum.Parse<ActionId>(tool.ToString()));
        DeleteBtn.ToolTip = Tip("Delete the selected item", ActionId.Delete);
        UndoBtn.ToolTip = Tip("Undo", ActionId.Undo);
        RedoBtn.ToolTip = Tip("Redo", ActionId.Redo);
        SaveBtn.ToolTip = Tip("Save and set as wallpaper", ActionId.Save);
        HideBtn.ToolTip = Tip("Hide toolbar", ActionId.ToggleToolbar);
        FontUpBtn.ToolTip = Tip("Bigger font", ActionId.FontUp);
        FontDownBtn.ToolTip = Tip("Smaller font", ActionId.FontDown);
        BoldBtn.ToolTip = Tip("Bold", ActionId.Bold);
    }

    static string Tip(string text, ActionId a)
    {
        var d = Shortcuts.Display(a);
        return d.Length > 0 ? $"{text}  ({d})" : text;
    }

    void RunAction(ActionId a)
    {
        switch (a)
        {
            case ActionId.Pen: case ActionId.Marker: case ActionId.Eraser: case ActionId.Select:
            case ActionId.Text: case ActionId.Note: case ActionId.Box: case ActionId.Circle: case ActionId.Line:
                _toolButtons[Enum.Parse<Tool>(a.ToString())].IsChecked = true;
                break;
            case ActionId.Undo: Undo(); break;
            case ActionId.Redo: Redo(); break;
            case ActionId.Delete: DeleteSelection(); break;
            case ActionId.Save: SaveAndSet(); break;
            case ActionId.FontUp: if (TextContext) ChangeFont(+1); break;
            case ActionId.FontDown: if (TextContext) ChangeFont(-1); break;
            case ActionId.Bold: ToggleBold(); break;
            case ActionId.EditText:
                if (_selected != null && ((ItemInfo)_selected.Tag).Content is TextBox) BeginEdit(_selected);
                break;
            case ActionId.ToggleToolbar:
                if (_toolbarShown) Hide_Click(this, new RoutedEventArgs());
                else ShowBar_Click(this, new RoutedEventArgs());
                break;
        }
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_headless || _saving) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.ImeProcessed) key = e.ImeProcessedKey;
        if (Gesture.IsModifierKey(key)) return;

        bool typing = Keyboard.FocusedElement is TextBox;

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (typing) Keyboard.ClearFocus();
            else CancelEditing();
            e.Handled = true;
            return;
        }

        // Arrow keys move the selected item (Shift = fine, Ctrl = resize)
        if (!typing && key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            if (NudgeSelected(key, Keyboard.Modifiers)) e.Handled = true;
            return;
        }

        // Backspace also deletes the selection (fixed, only when not typing)
        if (!typing && key == Key.Back && Keyboard.Modifiers == ModifierKeys.None)
        {
            DeleteSelection();
            e.Handled = true;
            return;
        }

        if (Shortcuts.Match(key, Keyboard.Modifiers, typing) is { } action)
        {
            RunAction(action);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------- text / shape items

    Grid AddElement(ElementData d)
    {
        var info = new ItemInfo
        {
            Kind = d.Kind, Color = d.Color, Size = d.Size, Bold = d.Bold,
            TextColor = string.IsNullOrEmpty(d.TextColor) ? "#222222" : d.TextColor,
        };
        var host = new Grid { Tag = info, Width = d.W, Height = d.H > 0 ? d.H : double.NaN };
        var brush = new SolidColorBrush(Parse(d.Color));

        switch (d.Kind)
        {
            case "text":
            case "note":
            {
                bool note = d.Kind == "note";
                var tb = new TextBox
                {
                    Text = d.Text,
                    FontSize = d.Size,
                    FontWeight = d.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontFamily = new FontFamily("Segoe UI"),
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    BorderThickness = new Thickness(0),
                    Background = note ? brush : Brushes.Transparent,
                    Foreground = note ? new SolidColorBrush(Parse(info.TextColor)) : brush,
                    CaretBrush = note ? new SolidColorBrush(Parse(info.TextColor)) : brush,
                    Padding = new Thickness(note ? 12 : 4),
                    VerticalContentAlignment = VerticalAlignment.Top,
                };
                if (note)
                    host.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.35 };
                tb.IsKeyboardFocusWithinChanged += (_, args) =>
                {
                    if (!(bool)args.NewValue) EndEdit(host);
                };
                info.Content = tb;
                break;
            }
            case "box":
                info.Content = new Shapes.Rectangle { Stroke = brush, StrokeThickness = d.Size, IsHitTestVisible = false };
                break;
            case "circle":
                info.Content = new Shapes.Ellipse { Stroke = brush, StrokeThickness = d.Size, IsHitTestVisible = false };
                break;
            default: // line
                info.Content = new Shapes.Line
                {
                    X1 = 0, Y1 = 0, X2 = 1, Y2 = 1, Stretch = Stretch.Fill,
                    Stroke = brush, StrokeThickness = d.Size, IsHitTestVisible = false,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                };
                break;
        }

        info.Overlay = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        info.Outline = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x5A, 0x8C, 0xFF)),
            BorderThickness = new Thickness(1.5),
            Margin = new Thickness(-3),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        var corners = new List<(Border Box, bool Left, bool Top)>();
        foreach (var (ha, va, left, top) in new[]
        {
            (HorizontalAlignment.Left, VerticalAlignment.Top, true, true),
            (HorizontalAlignment.Right, VerticalAlignment.Top, false, true),
            (HorizontalAlignment.Left, VerticalAlignment.Bottom, true, false),
            (HorizontalAlignment.Right, VerticalAlignment.Bottom, false, false),
        })
        {
            var box = new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
                HorizontalAlignment = ha, VerticalAlignment = va,
                Margin = new Thickness(left ? -8 : 0, top ? -8 : 0, left ? 0 : -8, top ? 0 : -8),
                Cursor = left == top ? Cursors.SizeNWSE : Cursors.SizeNESW,
                Visibility = Visibility.Collapsed,
            };
            info.Handles.Add(box);
            corners.Add((box, left, top));
        }

        host.Children.Add(info.Content);
        host.Children.Add(info.Overlay);
        host.Children.Add(info.Outline);
        foreach (var (box, left, top) in corners)
        {
            host.Children.Add(box);
            WireResize(host, info, box, left, top);
        }

        WireDrag(host, info);

        Canvas.SetLeft(host, d.X);
        Canvas.SetTop(host, d.Y);
        Layer.Children.Add(host);
        return host;
    }

    void WireDrag(Grid host, ItemInfo info)
    {
        Point start = default, origin = default;
        bool moved = false;

        info.Overlay.MouseLeftButtonDown += (_, e) =>
        {
            Select(host);
            e.Handled = true;
            if (e.ClickCount == 2 && info.Content is TextBox)
            {
                BeginEdit(host);
                return;
            }
            start = e.GetPosition(Layer);
            origin = new Point(Canvas.GetLeft(host), Canvas.GetTop(host));
            moved = false;
            info.Overlay.CaptureMouse();
        };
        info.Overlay.MouseMove += (_, e) =>
        {
            if (!info.Overlay.IsMouseCaptured) return;
            var p = e.GetPosition(Layer);
            Canvas.SetLeft(host, origin.X + p.X - start.X);
            Canvas.SetTop(host, origin.Y + p.Y - start.Y);
            moved = true;
        };
        info.Overlay.MouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            Select(host);
            ScaleItem(host, e.Delta > 0 ? 1.06 : 1 / 1.06);
            e.Handled = true;
        };
        info.Overlay.MouseLeftButtonUp += (_, _) =>
        {
            if (!info.Overlay.IsMouseCaptured) return;
            info.Overlay.ReleaseMouseCapture();
            if (moved) QueueCommit();
        };
    }

    void WireResize(Grid host, ItemInfo info, Border handle, bool left, bool top)
    {
        Point start = default;
        double w0 = 0, h0 = 0, l0 = 0, t0 = 0;

        handle.MouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(Layer);
            w0 = host.ActualWidth;
            h0 = host.ActualHeight;
            l0 = Canvas.GetLeft(host);
            t0 = Canvas.GetTop(host);
            handle.CaptureMouse();
            e.Handled = true;
        };
        handle.MouseMove += (_, e) =>
        {
            if (!handle.IsMouseCaptured) return;
            var p = e.GetPosition(Layer);
            double dx = p.X - start.X, dy = p.Y - start.Y;

            double w = Math.Max(30, left ? w0 - dx : w0 + dx);
            host.Width = w;
            if (left) Canvas.SetLeft(host, l0 + (w0 - w));

            if (info.Kind != "text") // text keeps its own height (it grows with the words)
            {
                double h = Math.Max(30, top ? h0 - dy : h0 + dy);
                host.Height = h;
                if (top) Canvas.SetTop(host, t0 + (h0 - h));
            }
        };
        handle.MouseLeftButtonUp += (_, _) =>
        {
            if (!handle.IsMouseCaptured) return;
            handle.ReleaseMouseCapture();
            QueueCommit();
        };
    }

    /// <summary>Grow / shrink an item around its centre (Ctrl + mouse wheel).</summary>
    void ScaleItem(Grid host, double factor)
    {
        var info = (ItemInfo)host.Tag;
        double w = host.ActualWidth, h = host.ActualHeight;
        double nw = Math.Max(30, w * factor);
        double l = Canvas.GetLeft(host), t = Canvas.GetTop(host);
        host.Width = nw;
        Canvas.SetLeft(host, l - (nw - w) / 2);

        if (info.Kind != "text")
        {
            double nh = Math.Max(30, h * factor);
            host.Height = nh;
            Canvas.SetTop(host, t - (nh - h) / 2);
        }
        if (info.Content is TextBox tb)
        {
            info.Size = Math.Clamp(Math.Round(info.Size * factor), 8, 400);
            tb.FontSize = info.Size;
            if (host == _selected && !FontBox.IsKeyboardFocused) FontBox.Text = ((int)info.Size).ToString();
        }
        QueueCommit();
    }

    /// <summary>Move (arrows) or resize (Ctrl+arrows) the selected item with the keyboard.</summary>
    bool NudgeSelected(Key key, ModifierKeys mods)
    {
        if (_selected == null) return false;
        double step = (mods & ModifierKeys.Shift) != 0 ? 1 : 10;
        double dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
        double dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
        if (dx == 0 && dy == 0) return false;

        var info = (ItemInfo)_selected.Tag;
        if ((mods & ModifierKeys.Control) != 0)
        {
            _selected.Width = Math.Max(30, _selected.ActualWidth + dx);
            if (info.Kind != "text") _selected.Height = Math.Max(30, _selected.ActualHeight + dy);
        }
        else
        {
            Canvas.SetLeft(_selected, Canvas.GetLeft(_selected) + dx);
            Canvas.SetTop(_selected, Canvas.GetTop(_selected) + dy);
        }
        QueueCommit();
        return true;
    }

    void Select(Grid? host)
    {
        if (_selected != null)
        {
            var old = (ItemInfo)_selected.Tag;
            old.Outline.Visibility = Visibility.Collapsed;
            foreach (var hd in old.Handles) hd.Visibility = Visibility.Collapsed;
        }
        _selected = host;
        if (host == null)
        {
            HighlightSwatch(Hex(_color));
            if (_ready) UpdateSizeUi();
            return;
        }
        Ink.Select(new StrokeCollection());

        var info = (ItemInfo)host.Tag;
        info.Outline.Visibility = Visibility.Visible;
        foreach (var hd in info.Handles) hd.Visibility = Visibility.Visible;
        PopHandles(info);
        _suppress = true;
        SizeSlider.Value = Math.Clamp(info.Size, SizeSlider.Minimum, SizeSlider.Maximum);
        _suppress = false;
        HighlightSwatch(info.Color);
        UpdateSizeUi();
    }

    void ApplyColor(Grid host, string hex)
    {
        var info = (ItemInfo)host.Tag;
        info.Color = hex;
        var brush = new SolidColorBrush(Parse(hex));
        switch (info.Content)
        {
            case TextBox tb when info.Kind == "note":
                tb.Background = brush;
                break;
            case TextBox tb:
                tb.Foreground = brush;
                tb.CaretBrush = brush;
                break;
            case Shapes.Shape sh:
                sh.Stroke = brush;
                break;
        }
    }

    void BeginEdit(Grid host)
    {
        var info = (ItemInfo)host.Tag;
        if (info.Content is not TextBox tb) return;
        info.Overlay.Visibility = Visibility.Collapsed;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            tb.Focus();
            Keyboard.Focus(tb);
            tb.CaretIndex = tb.Text.Length;
        });
    }

    void EndEdit(Grid host)
    {
        if (_restoring || !Layer.Children.Contains(host)) return;
        var info = (ItemInfo)host.Tag;
        info.Overlay.Visibility = Visibility.Visible;
        if (info.Content is TextBox tb && string.IsNullOrWhiteSpace(tb.Text))
            RemoveElement(host);
        QueueCommit();
    }

    void RemoveElement(Grid host)
    {
        if (_selected == host) _selected = null;
        Layer.Children.Remove(host);
    }

    // Clicking / dragging on empty space creates new items.
    void Layer_Down(object sender, MouseButtonEventArgs e)
    {
        Keyboard.ClearFocus();
        Select(null);
        var p = e.GetPosition(Layer);

        switch (_tool)
        {
            case Tool.Text:
            {
                var host = AddElementAnimated(new ElementData
                {
                    Kind = "text", X = p.X, Y = p.Y, W = 380, Color = Hex(_color), Size = _size[Tool.Text], Bold = _boldDefault,
                });
                Select(host);
                BeginEdit(host);
                break;
            }
            case Tool.Note:
            {
                var host = AddElementAnimated(new ElementData
                {
                    Kind = "note", X = p.X, Y = p.Y, W = 260, H = 200, Color = _noteFill, TextColor = _noteText,
                    Size = _size[Tool.Note], Bold = _boldDefault,
                });
                Select(host);
                BeginEdit(host);
                break;
            }
            case Tool.Box:
            case Tool.Circle:
            case Tool.Line:
            {
                string kind = _tool == Tool.Box ? "box" : _tool == Tool.Circle ? "circle" : "line";
                _drawStart = p;
                _drawHost = AddElement(new ElementData
                {
                    Kind = kind, X = p.X, Y = p.Y, W = 1, H = 1, Color = Hex(_color), Size = _size[_tool],
                });
                Layer.CaptureMouse();
                break;
            }
        }
    }

    void Layer_Move(object sender, MouseEventArgs e)
    {
        if (_drawHost == null || !Layer.IsMouseCaptured) return;
        var p = e.GetPosition(Layer);
        Canvas.SetLeft(_drawHost, Math.Min(_drawStart.X, p.X));
        Canvas.SetTop(_drawHost, Math.Min(_drawStart.Y, p.Y));
        _drawHost.Width = Math.Max(1, Math.Abs(p.X - _drawStart.X));
        _drawHost.Height = Math.Max(1, Math.Abs(p.Y - _drawStart.Y));
    }

    void Layer_Up(object sender, MouseButtonEventArgs e)
    {
        if (_drawHost == null) return;
        Layer.ReleaseMouseCapture();
        if (_drawHost.Width < 10 && _drawHost.Height < 10)
        {
            _drawHost.Width = 160;
            _drawHost.Height = 100;
        }
        Select(_drawHost);
        _drawHost = null;
        QueueCommit();
    }

    // -------------------------------------------------------------- undo / redo

    byte[] StrokesBytes()
    {
        if (Ink.Strokes.Count == 0) return Array.Empty<byte>();
        using var ms = new MemoryStream();
        Ink.Strokes.Save(ms);
        return ms.ToArray();
    }

    void LoadStrokes(byte[] bytes)
    {
        Ink.Strokes = bytes.Length == 0 ? new StrokeCollection() : new StrokeCollection(new MemoryStream(bytes));
    }

    ElementData ReadData(Grid g)
    {
        var info = (ItemInfo)g.Tag;
        return new ElementData
        {
            Kind = info.Kind,
            X = Canvas.GetLeft(g),
            Y = Canvas.GetTop(g),
            W = double.IsNaN(g.Width) ? g.ActualWidth : g.Width,
            H = double.IsNaN(g.Height) ? 0 : g.Height,
            Text = (info.Content as TextBox)?.Text ?? "",
            Color = info.Color,
            Size = info.Size,
            Bold = info.Bold,
            TextColor = info.Kind == "note" ? info.TextColor : "",
        };
    }

    List<ElementData> ReadElements() => Layer.Children.OfType<Grid>().Select(ReadData).ToList();

    Snap Take() => new(StrokesBytes(), JsonSerializer.Serialize(ReadElements()));

    void QueueCommit() => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CommitChange));

    void CommitChange()
    {
        if (!_ready || _restoring || _saving) return;
        var now = Take();
        if (_undo.Count > 0)
        {
            var last = _undo[^1];
            if (last.Json == now.Json && last.Isf.AsSpan().SequenceEqual(now.Isf)) return;
        }
        _undo.Add(now);
        _redo.Clear();
        UpdateUndoButtons();
    }

    void Restore(Snap snap)
    {
        _restoring = true;
        try
        {
            Select(null);
            LoadStrokes(snap.Isf);
            Layer.Children.Clear();
            foreach (var d in JsonSerializer.Deserialize<List<ElementData>>(snap.Json) ?? new()) AddElement(d);
        }
        finally { _restoring = false; }
        UpdateUndoButtons();
    }

    void Undo()
    {
        Keyboard.ClearFocus();
        CommitChange();
        if (_undo.Count <= 1) return;
        _redo.Add(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        Restore(_undo[^1]);
    }

    void Redo()
    {
        if (_redo.Count == 0) return;
        var s = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(s);
        Restore(s);
    }

    void UpdateUndoButtons()
    {
        UndoBtn.Opacity = _undo.Count > 1 ? 1 : 0.4;
        RedoBtn.Opacity = _redo.Count > 0 ? 1 : 0.4;
    }

    // -------------------------------------------------------- save / cancel

    BitmapSource RenderWallpaper()
    {
        double w = Stage.ActualWidth, h = Stage.ActualHeight;
        var rtb = new RenderTargetBitmap(_pxW, _pxH, 96.0 * _pxW / w, 96.0 * _pxH / h, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawRectangle(new VisualBrush(Stage), null, new Rect(0, 0, w, h));
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    void FadeOutAndClose()
    {
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(260));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    async void SaveAndSet()
    {
        if (_saving) return;
        try
        {
            Keyboard.ClearFocus();
            Select(null);
            Ink.Select(new StrokeCollection());
            CommitChange();
            _saving = true;
            Toolbar.Visibility = Visibility.Hidden;
            ShowBar.Visibility = Visibility.Collapsed;
            // let the selection outline / caret disappear before we take the picture
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

            var picture = RenderWallpaper();
            string path = ProjectStore.Commit(_s, StrokesBytes(), ReadElements(), picture);

            if (Environment.GetEnvironmentVariable("WALLNOTE_NO_SET") != "1")
                Wallpaper.Set(path);

            FadeOutAndClose();
        }
        catch (Exception ex)
        {
            _saving = false;
            Toolbar.Visibility = Visibility.Visible;
            MessageBox.Show(this, "Could not save the wallpaper:\n\n" + ex.Message, "WallNote",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void HeadlessApply()
    {
        try
        {
            _saving = true;
            var picture = RenderWallpaper();
            string path = ProjectStore.Commit(_s, StrokesBytes(), ReadElements(), picture);
            if (Environment.GetEnvironmentVariable("WALLNOTE_NO_SET") != "1")
                Wallpaper.Set(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show("WallNote could not apply your notes:\n\n" + ex.Message, "WallNote",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        Close();
    }

    void CancelEditing()
    {
        if (_saving) return;
        Keyboard.ClearFocus();
        CommitChange();
        bool dirty = _undo.Count > 1;
        if (dirty)
        {
            var r = MessageBox.Show(this, "Discard your changes?", "WallNote",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }
        _saving = true;
        FadeOutAndClose();
    }
}
