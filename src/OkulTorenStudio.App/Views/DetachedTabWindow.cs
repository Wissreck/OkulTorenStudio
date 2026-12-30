using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Views;

internal sealed class DetachedTabWindow : Window
{
    private readonly WorkspaceTabEntry _entry;
    private readonly MainWindow _host;
    private readonly TexturedGradientBackdrop _themeBackdrop = new() { IsVisible = false };
    private readonly Action<AppTheme> _themeChangedHandler;
    private readonly TextBlock _titleText;
    private readonly StackPanel _dockHintBadge;
    private readonly Border _gripArea;
    private readonly Border _contentHost;

    private bool _isRedocking;
    private bool _forceClose;
    private bool _closingConfirmed;
    private bool _contentDisposed;
    private bool _isDraggingWindow;
    private PixelPoint _dragStartScreen;
    private PixelPoint _windowStartPos;

    public DetachedTabWindow(WorkspaceTabEntry entry, MainWindow host)
    {
        _entry = entry;
        _host = host;

        Width = 1360;
        Height = 840;
        MinWidth = 760;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.Manual;
        this[!BackgroundProperty] = this.GetResourceObservable("WindowBgBrush").ToBinding();

        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            Icon = new WindowIcon(s);
        }
        catch { }

        SyncThemeBackdrop(ThemeManager.CurrentTheme);
        _themeChangedHandler = SyncThemeBackdrop;
        ThemeManager.ThemeChanged += _themeChangedHandler;

        _titleText = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var hintIcon = AppIcons.Create(AppIconKey.DockIn, 13);
        hintIcon[!VectorIcon.IconBrushProperty] = hintIcon.GetResourceObservable("AccentTextBrush").ToBinding();
        var hintLabel = new TextBlock
        {
            Text = "Ana pencereye eklemek için bırakın",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        hintLabel[!TextBlock.ForegroundProperty] = hintLabel.GetResourceObservable("AccentTextBrush").ToBinding();

        _dockHintBadge = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Margin = new Thickness(10, 0, 0, 0),
            Children = { hintIcon, hintLabel }
        };

        var gripIcon = AppIcons.Create(AppIconKey.Grip, 14);
        gripIcon[!VectorIcon.IconBrushProperty] = gripIcon.GetResourceObservable("MutedTextBrush").ToBinding();

        var tabIcon = AppIcons.Create(_entry.IconKey, 14);
        tabIcon[!VectorIcon.IconBrushProperty] = tabIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        _gripArea = new Border
        {
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Padding = new Thickness(8, 6),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { gripIcon, tabIcon, _titleText, _dockHintBadge }
            }
        };
        ToolTip.SetTip(_gripArea, "Pencereyi taşımak veya ana pencerenin sekme şeridine sürükleyip geri bırakmak için sürükleyin");

        var actionsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0)
        };

        if (_entry.Content is SlideEditorView ed)
        {
            var saveBtn = UiHelpers.MakeIconButton(AppIconKey.Save, "Kaydet", "ghost compact",
                () => _ = _host.SaveDesignFromWindowAsync(ed, false, this), "Kaydet (Ctrl+S)", 14);
            var presentBtn = UiHelpers.MakeIconButton(AppIconKey.Play, "Sunum", "primary compact",
                () => MainWindow.LaunchPresentationFromWindow(ed, ed.CurrentSlideIndex), "Sunumu Başlat (F5)", 13);

            actionsRow.Children.Add(saveBtn);
            actionsRow.Children.Add(presentBtn);
        }

        var redockBtn = UiHelpers.MakeIconButton(AppIconKey.DockIn, "Ana Pencereye Al", "ghost compact",
            () => _host.RedockEntry(_entry), "Sekmeyi ana pencereye geri taşı", 14);
        actionsRow.Children.Add(redockBtn);

        var topStripInner = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(actionsRow, Dock.Right);
        topStripInner.Children.Add(actionsRow);
        topStripInner.Children.Add(_gripArea);

        var topStrip = new Border
        {
            Height = 38,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = topStripInner
        };
        topStrip[!Border.BackgroundProperty] = topStrip.GetResourceObservable("ChromeBgBrush").ToBinding();
        topStrip[!Border.BorderBrushProperty] = topStrip.GetResourceObservable("DividerBrush").ToBinding();

        _contentHost = new Border { Child = _entry.Content };

        var root = new DockPanel();
        DockPanel.SetDock(topStrip, Dock.Top);
        root.Children.Add(topStrip);
        root.Children.Add(_contentHost);

        var hostGrid = new Grid();
        hostGrid.Children.Add(_themeBackdrop);
        hostGrid.Children.Add(root);
        Content = hostGrid;

        UpdateTitle(_entry.DisplayTitle);

        _gripArea.PointerPressed += OnGripPointerPressed;
        _gripArea.PointerMoved += OnGripPointerMoved;
        _gripArea.PointerReleased += OnGripPointerReleased;
        _gripArea.PointerCaptureLost += OnGripPointerCaptureLost;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.W && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                e.Handled = true;
                Close();
                return;
            }

            if (_entry.Content is SlideEditorView slideEd)
            {
                if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    bool saveAs = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
                    _ = _host.SaveDesignFromWindowAsync(slideEd, saveAs, this);
                    e.Handled = true;
                }
                else if (e.Key == Key.F5)
                {
                    MainWindow.LaunchPresentationFromWindow(slideEd, slideEd.CurrentSlideIndex);
                    e.Handled = true;
                }
            }
        };

        Activated += (_, _) => _host.NotifyDetachedWindowActivated(_entry);
        Closing += OnWindowClosing;
        Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= _themeChangedHandler;
            _host.HideDockPreview();
        };
    }

    public void UpdateTitle(string displayTitle)
    {
        _titleText.Text = displayTitle;
        Title = $"{displayTitle} — Okul Stüdyo";
    }

    public void DetachContentForRedock()
    {
        _isRedocking = true;
        _contentHost.Child = null;
        Close();
    }

    public void ForceCloseWithoutPrompt()
    {
        _forceClose = true;
        _closingConfirmed = true;
        Close();
    }

    private void SyncThemeBackdrop(AppTheme theme)
    {
        var preset = ThemeManager.GetGradientPreset(theme);
        _themeBackdrop.Preset = preset;
        _themeBackdrop.IsVisible = preset != TexturedGradientPreset.None;
    }

    private void OnGripPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_gripArea);
        if (!point.Properties.IsLeftButtonPressed)
            return;

        _dragStartScreen = _gripArea.PointToScreen(e.GetPosition(_gripArea));
        _windowStartPos = Position;
        _isDraggingWindow = true;
        e.Pointer.Capture(_gripArea);
        e.Handled = true;
    }

    private void OnGripPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isDraggingWindow)
            return;

        var curScreen = _gripArea.PointToScreen(e.GetPosition(_gripArea));
        Position = new PixelPoint(
            _windowStartPos.X + (curScreen.X - _dragStartScreen.X),
            _windowStartPos.Y + (curScreen.Y - _dragStartScreen.Y));

        bool overDock = _host.UpdateDockPreviewFromScreenPoint(curScreen);
        _dockHintBadge.IsVisible = overDock;
        e.Handled = true;
    }

    private void OnGripPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDraggingWindow)
            return;

        var curScreen = _gripArea.PointToScreen(e.GetPosition(_gripArea));
        _isDraggingWindow = false;
        e.Pointer.Capture(null);
        _dockHintBadge.IsVisible = false;

        _host.CompleteDockDropIfOver(curScreen, _entry);
        _host.HideDockPreview();
        e.Handled = true;
    }

    private void OnGripPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (!_isDraggingWindow)
            return;

        _isDraggingWindow = false;
        _dockHintBadge.IsVisible = false;
        _host.HideDockPreview();
    }

    private void DisposeContentOnce()
    {
        if (_contentDisposed)
            return;

        _contentDisposed = true;
        _contentHost.Child = null;
        if (_entry.Content is IDisposable disp)
        {
            try { disp.Dispose(); } catch { }
        }
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_isRedocking)
            return;

        if (_forceClose || _closingConfirmed)
        {
            DisposeContentOnce();
            _host.UnregisterClosedDetachedEntry(_entry);
            return;
        }

        if (_entry.Content is SlideEditorView ed && ed.IsModified && _host.ShouldConfirmUnsavedOnClose)
        {
            e.Cancel = true;
            try
            {
                bool ok = await _host.ConfirmCloseDesignFromWindowAsync(ed, this);
                if (!ok) return;
                MainWindow.RemoveRecoveryFileFor(ed);
                _closingConfirmed = true;
                Close();
            }
            catch
            {
                _closingConfirmed = true;
                Close();
            }
            return;
        }

        if (_entry.Content is SlideEditorView edClean)
            MainWindow.RemoveRecoveryFileFor(edClean);

        DisposeContentOnce();
        _host.UnregisterClosedDetachedEntry(_entry);
    }
}
