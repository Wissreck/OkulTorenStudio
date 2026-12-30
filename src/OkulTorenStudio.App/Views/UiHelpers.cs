using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public enum StatusBannerKind
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Error = 3
}

public static class UiHelpers
{
    public static T Also<T>(this T control, Action<T> configure)
    {
        configure(control);
        return control;
    }

    public static bool IsInsideVisual<T>(object? source, Visual? stopAt = null) where T : Visual
    {
        var cur = source as Visual;
        while (cur is not null && !ReferenceEquals(cur, stopAt))
        {
            if (cur is T)
                return true;
            cur = cur.GetVisualParent();
        }
        return false;
    }

    public static Bitmap ToAvaloniaBitmap(SKBitmap skBitmap)
    {
        if (skBitmap.Width > 0 && skBitmap.Height > 0)
        {
            using var pixmap = skBitmap.PeekPixels();
            if (pixmap is not null)
            {
                var wb = new WriteableBitmap(
                    new PixelSize(skBitmap.Width, skBitmap.Height),
                    new Vector(96, 96),
                    Avalonia.Platform.PixelFormat.Bgra8888,
                    Avalonia.Platform.AlphaFormat.Premul);
                using var fb = wb.Lock();
                var dstInfo = new SKImageInfo(skBitmap.Width, skBitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                if (pixmap.ReadPixels(dstInfo, fb.Address, fb.RowBytes))
                {
                    return wb;
                }
                wb.Dispose();
            }
        }

        using var img = SKImage.FromBitmap(skBitmap);
        using var data = img.Encode(SKEncodedImageFormat.Png, 95);
        using var ms = new MemoryStream(data.ToArray());
        return new Bitmap(ms);
    }

    public static Border CreateCard(Control child, double padding = 14) => new()
    {
        Classes = { "card" },
        Margin = new Thickness(4),
        Padding = new Thickness(padding),
        Child = child
    };

    public static Border CreateToolbar(Control child) => new()
    {
        Classes = { "toolbar" },
        Padding = new Thickness(10, 7),
        Child = child
    };

    /// <summary>
    /// Standard single-row module header bar shared across modules (Title/File | Optional Center Tabs | Actions).
    /// </summary>
    public static Border CreateModuleHeaderBar(Control left, Control? center, Control right)
    {
        var grid = new Grid
        {
            ColumnDefinitions = center is not null
                ? new ColumnDefinitions("Auto,*,Auto")
                : new ColumnDefinitions("*,Auto"),
            VerticalAlignment = VerticalAlignment.Center
        };

        left.VerticalAlignment = VerticalAlignment.Center;
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        if (center is not null)
        {
            center.VerticalAlignment = VerticalAlignment.Center;
            center.HorizontalAlignment = HorizontalAlignment.Center;
            center.Margin = new Thickness(12, 0);
            Grid.SetColumn(center, 1);
            grid.Children.Add(center);
            Grid.SetColumn(right, 2);
        }
        else
        {
            left.Margin = new Thickness(left.Margin.Left, left.Margin.Top, left.Margin.Right + 10, left.Margin.Bottom);
            Grid.SetColumn(right, 1);
        }

        grid.Children.Add(right);

        return new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(12, 6),
            Child = grid
        };
    }

    public static (Border Overlay, HarmonicDotLoader Loader, TextBlock Message) CreateBusyOverlay(string initialMessage = "İşleniyor...")
    {
        var loader = new HarmonicDotLoader
        {
            Width = 34,
            Height = 34,
            PaletteMode = LoaderPaletteMode.ActiveTheme,
            IsActive = false,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var msg = new TextBlock
        {
            Text = initialMessage,
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        msg[!TextBlock.ForegroundProperty] = msg.GetResourceObservable("PrimaryTextBrush").ToBinding();

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(28, 22),
            BorderThickness = new Thickness(1),
            MaxWidth = 380,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Spacing = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { loader, msg }
            }
        };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("CardBgBrush").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("CardBorderBrush").ToBinding();

        var overlay = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = card
        };
        overlay[!Border.BackgroundProperty] = overlay.GetResourceObservable("OverlayScrimBrush").ToBinding();

        return (overlay, loader, msg);
    }

    public static Border MakeEmptyState(
        AppIconKey icon,
        string title,
        string subtitle,
        string? actionLabel = null,
        Action? onAction = null)
    {
        var iconHost = new Border
        {
            Width = 48,
            Height = 48,
            CornerRadius = new CornerRadius(12),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = AppIcons.Create(icon, 22)
        };
        iconHost[!Border.BackgroundProperty] = iconHost.GetResourceObservable("AccentSoftBrush").ToBinding();
        iconHost[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = iconHost.GetResourceObservable("AccentTextBrush").ToBinding();

        var stack = new StackPanel
        {
            Spacing = 8,
            MaxWidth = 420,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                iconHost,
                new TextBlock
                {
                    Text = title,
                    Classes = { "h2" },
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                new TextBlock
                {
                    Text = subtitle,
                    Classes = { "muted" },
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(actionLabel) && onAction is not null)
        {
            var btn = MakeButton(actionLabel, "primary", onAction);
            btn.HorizontalAlignment = HorizontalAlignment.Center;
            btn.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(btn);
        }

        return CreateCard(stack, 24);
    }

    public static TextBlock SectionTitle(string text) => new()
    {
        Text = text,
        Classes = { "sectionTitle" }
    };

    public static Button MakeButton(string text, string? styleClass = null, Action? onClick = null)
    {
        var btn = new Button
        {
            Content = text,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrEmpty(styleClass))
        {
            foreach (var cls in styleClass.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                btn.Classes.Add(cls);
        }
        if (onClick is not null) btn.Click += (_, _) => onClick();
        return btn;
    }

    public static Button MakeIconButton(
        AppIconKey icon,
        string label,
        string? styleClass = null,
        Action? onClick = null,
        string? tooltip = null,
        double iconSize = 15)
    {
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                AppIcons.Create(icon, iconSize),
                new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        var btn = new Button
        {
            Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrEmpty(styleClass))
        {
            foreach (var cls in styleClass.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                btn.Classes.Add(cls);
        }
        if (!string.IsNullOrEmpty(tooltip))
            ToolTip.SetTip(btn, tooltip);
        if (onClick is not null) btn.Click += (_, _) => onClick();
        return btn;
    }

    public static Button MakeIconOnlyButton(
        AppIconKey icon,
        string tooltip,
        Action? onClick = null,
        string styleClass = "ghost",
        double iconSize = 15,
        double buttonSize = 30)
    {
        var btn = new Button
        {
            Content = AppIcons.Create(icon, iconSize),
            Width = buttonSize,
            Height = buttonSize,
            MinWidth = buttonSize,
            MinHeight = buttonSize,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        btn.Classes.Add("icon");
        if (!string.IsNullOrEmpty(styleClass))
        {
            foreach (var cls in styleClass.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                btn.Classes.Add(cls);
        }
        ToolTip.SetTip(btn, tooltip);
        if (onClick is not null) btn.Click += (_, _) => onClick();
        return btn;
    }

    public static StackPanel MakeTabHeader(AppIconKey icon, string text) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            AppIcons.Create(icon, 14),
            new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
        }
    };

    public static Button MakeDropdownButton(
        AppIconKey icon,
        string label,
        Avalonia.Controls.Primitives.FlyoutBase flyout,
        string? styleClass = null,
        string? tooltip = null,
        double iconSize = 14)
    {
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                AppIcons.Create(icon, iconSize),
                new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center },
                AppIcons.Create(AppIconKey.ChevronDown, 12)
            }
        };

        var btn = new Button
        {
            Content = content,
            Flyout = flyout,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrEmpty(styleClass))
        {
            foreach (var cls in styleClass.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                btn.Classes.Add(cls);
        }
        if (!string.IsNullOrEmpty(tooltip))
            ToolTip.SetTip(btn, tooltip);
        return btn;
    }

    public static (Border Banner, VectorIcon Icon, TextBlock Text) CreateStatusBanner(Control? rightContent = null)
    {
        var icon = AppIcons.Create(AppIconKey.Info, 15);
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;

        var text = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        var grid = new Grid
        {
            ColumnDefinitions = rightContent is not null
                ? new ColumnDefinitions("Auto,*,Auto")
                : new ColumnDefinitions("Auto,*")
        };

        Grid.SetColumn(icon, 0);
        Grid.SetColumn(text, 1);
        grid.Children.Add(icon);
        grid.Children.Add(text);

        if (rightContent is not null)
        {
            rightContent.VerticalAlignment = VerticalAlignment.Center;
            rightContent.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(rightContent, 2);
            grid.Children.Add(rightContent);
        }

        var banner = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 6),
            BorderThickness = new Thickness(1),
            Child = grid
        };

        return (banner, icon, text);
    }

    public static void BindViewportMinWidth(ScrollViewer scroll, Control child)
    {
        scroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty)
                child.MinWidth = Math.Max(0, scroll.Viewport.Width - 2);
        };
    }

    public static async Task ShowInfoAsync(Window? owner, string title, string message)
    {
        var dlg = new Window
        {
            Title = title,
            Width = 460,
            MaxHeight = 520,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = owner is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            CanResize = false
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => ClampToWorkingArea(dlg, 320, 160, 28);

        var ok = MakeButton("Tamam", "primary", () => dlg.Close());
        ok.MinWidth = 96;
        ok.HorizontalAlignment = HorizontalAlignment.Right;

        dlg.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                e.Handled = true;
                dlg.Close();
            }
        };

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = title, Classes = { "h2" }, TextWrapping = TextWrapping.Wrap },
                new ScrollViewer
                {
                    MaxHeight = 320,
                    Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 20 }
                },
                ok
            }
        };
        if (owner is not null) await dlg.ShowDialog(owner);
        else dlg.Show();
    }

    public static async Task<string> ShowChoiceAsync(Window owner, string title, string message, params string[] buttons)
    {
        string result = string.Empty;
        var dlg = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => ClampToWorkingArea(dlg, 320, 160, 28);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < buttons.Length; i++)
        {
            var label = buttons[i];
            var cls = i == 0 ? "primary" : null;
            row.Children.Add(MakeButton(label, cls, () => { result = label; dlg.Close(); }));
        }

        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                result = string.Empty;
                dlg.Close();
            }
            else if (e.Key == Key.Enter && buttons.Length > 0)
            {
                e.Handled = true;
                result = buttons[0];
                dlg.Close();
            }
        };

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = title, Classes = { "h2" }, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 20 },
                row
            }
        };
        await dlg.ShowDialog(owner);
        return result;
    }

    public static async Task<string?> PromptTextAsync(Window owner, string title, string label, string initialValue = "", bool multiline = false)
    {
        string? result = null;
        var dlg = new Window
        {
            Title = title,
            Width = multiline ? 540 : 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = multiline
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => ClampToWorkingArea(dlg, 320, 180, 28);

        var tb = new TextBox
        {
            Text = initialValue,
            Watermark = label,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Height = multiline ? 180 : double.NaN
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(MakeButton("İptal", null, () => dlg.Close()));
        row.Children.Add(MakeButton("Tamam", "primary", () => { result = tb.Text; dlg.Close(); }));

        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                result = null;
                dlg.Close();
            }
            else if (e.Key == Key.Enter && !multiline)
            {
                e.Handled = true;
                result = tb.Text;
                dlg.Close();
            }
        };

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = title, Classes = { "h2" }, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } },
                tb,
                row
            }
        };
        dlg.Opened += (_, _) => tb.Focus();
        await dlg.ShowDialog(owner);
        return result;
    }

    public static WrapPanel MakeWrapRow(double hGap = 6, double vGap = 6, params Control[] children)
    {
        var wp = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var child in children)
        {
            var m = child.Margin;
            child.Margin = new Thickness(m.Left, m.Top, m.Right + hGap, m.Bottom + vGap);
            wp.Children.Add(child);
        }
        return wp;
    }

    public static Grid CreateResponsiveBar(Control left, Control right)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        left.Margin = new Thickness(left.Margin.Left, left.Margin.Top, left.Margin.Right + 8, left.Margin.Bottom);
        if (left.VerticalAlignment == VerticalAlignment.Stretch)
            left.VerticalAlignment = VerticalAlignment.Center;
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        g.Children.Add(left);
        g.Children.Add(right);
        return g;
    }

    public static MenuItem MakeMenuItem(string header, Action onClick, AppIconKey? icon = null, string? shortcutHint = null)
    {
        var mi = new MenuItem();
        if (icon is { } key)
            mi.Icon = AppIcons.Create(key, 14);

        if (!string.IsNullOrEmpty(shortcutHint))
        {
            var hint = new TextBlock
            {
                Text = shortcutHint,
                FontSize = 11,
                Classes = { "muted" },
                Margin = new Thickness(18, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var row = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(hint, Dock.Right);
            row.Children.Add(hint);
            row.Children.Add(new TextBlock { Text = header, VerticalAlignment = VerticalAlignment.Center });
            mi.Header = row;
        }
        else
        {
            mi.Header = header;
        }

        mi.Click += (_, _) => onClick();
        return mi;
    }

    public static StackPanel MakeLabeled(string label, Control field, double spacing = 4) => new()
    {
        Spacing = spacing,
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.Medium, Classes = { "muted" } },
            field
        }
    };

    public static IBrush GetBrush(Control? owner, string resourceKey, string fallbackHex)
    {
        if (owner is not null && owner.TryFindResource(resourceKey, out var ownerRes) && ownerRes is IBrush ownerBrush)
            return ownerBrush;
        if (Application.Current is { } app && app.TryFindResource(resourceKey, out var appRes) && appRes is IBrush appBrush)
            return appBrush;
        return new SolidColorBrush(Color.Parse(fallbackHex));
    }

    public static void ApplyStatusBanner(Border banner, TextBlock label, string message, StatusBannerKind kind, VectorIcon? icon = null)
    {
        var (bgKey, bgFallback, borderKey, borderFallback, iconKey) = kind switch
        {
            StatusBannerKind.Success => ("SuccessSoftBrush", "#1815803D", "SuccessBrush", "#15803D", AppIconKey.Check),
            StatusBannerKind.Warning => ("WarningSoftBrush", "#18B45309", "WarningBrush", "#B45309", AppIconKey.Warning),
            StatusBannerKind.Error => ("DangerSoftBrush", "#18B91C1C", "DangerBrush", "#B91C1C", AppIconKey.Error),
            _ => ("AccentSoftBrush", "#181D4ED8", "AccentBrush", "#1D4ED8", AppIconKey.Info)
        };

        label.Text = message;
        if (icon is not null)
        {
            icon.IconKey = iconKey;
            icon[!VectorIcon.IconBrushProperty] = icon.GetResourceObservable(borderKey).ToBinding();
        }

        if (Application.Current is { } app && app.Resources.ContainsKey(bgKey))
        {
            banner[!Border.BackgroundProperty] = banner.GetResourceObservable(bgKey).ToBinding();
            banner[!Border.BorderBrushProperty] = banner.GetResourceObservable(borderKey).ToBinding();
            label[!TextBlock.ForegroundProperty] = label.GetResourceObservable("PrimaryTextBrush").ToBinding();
        }
        else
        {
            banner.Background = GetBrush(banner, bgKey, bgFallback);
            banner.BorderBrush = GetBrush(banner, borderKey, borderFallback);
            label.Foreground = GetBrush(label, "PrimaryTextBrush", "#0F172A");
        }
    }

    public static void ClampToWorkingArea(Window win, double minW = 480, double minH = 380, double margin = 24)
    {
        var screen = win.Screens.ScreenFromWindow(win) ?? win.Screens.Primary;
        if (screen is null || screen.WorkingArea.Width <= 0 || screen.WorkingArea.Height <= 0)
            return;

        double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
        double maxW = Math.Max(minW, screen.WorkingArea.Width / scale - margin);
        double maxH = Math.Max(minH, screen.WorkingArea.Height / scale - margin);
        if (win.MinWidth > maxW) win.MinWidth = maxW;
        if (win.MinHeight > maxH) win.MinHeight = maxH;
        if (win.Width > maxW) win.Width = maxW;
        if (win.Height > maxH) win.Height = maxH;
    }

    public static bool OpenInShell(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var _ = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                return true;
            }
            var opener = OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            var psi = new ProcessStartInfo(opener)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(path);
            using var p = Process.Start(psi);
            return p is not null;
        }
        catch
        {
            return false;
        }
    }

    public static bool OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;
        return OpenInShell(uri.AbsoluteUri);
    }

    public static readonly string[] ImagePatterns = { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" };
    public static readonly string[] BasicImagePatterns = { "*.png", "*.jpg", "*.jpeg", "*.bmp" };
    public static readonly string[] BackgroundImagePatterns = { "*.png", "*.jpg", "*.jpeg", "*.webp" };
    public static readonly string[] AudioPatterns = { "*.mp3", "*.wav", "*.m4a", "*.ogg", "*.flac" };
    public static readonly string[] ShortAudioPatterns = { "*.wav", "*.mp3", "*.m4a", "*.ogg" };
    public static readonly string[] VideoPatterns = { "*.mp4", "*.webm", "*.mkv", "*.avi", "*.mov" };
    public static readonly string[] MediaPatterns = { "*.mp4", "*.webm", "*.mkv", "*.mp3", "*.wav", "*.m4a", "*.ogg" };
    public static readonly string[] TabularImportPatterns = { "*.pdf", "*.xlsx", "*.csv", "*.tsv", "*.txt" };
    public static readonly string[] SlideDeckPatterns = { "*.toren", "*.pptx" };
    public static readonly string[] PackagePatterns = { "*.torenpak", "*.zip", "*.json" };
    public static readonly string[] PptxOnlyPatterns = { "*.pptx" };
    public static readonly string[] ZipOnlyPatterns = { "*.zip" };
    public static readonly string[] TorenOnlyPatterns = { "*.toren" };
    public static readonly string[] AllSupportedProjectPatterns = { "*.toren", "*.torenpak", "*.pptx", "*.png", "*.jpg", "*.jpeg", "*.bmp" };

    public static async Task<string?> PickOpenFileAsync(Control anchor, string title, params (string Name, string[] Patterns)[] filters)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList()
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public static async Task<IReadOnlyList<string>> PickOpenFilesAsync(Control anchor, string title, params (string Name, string[] Patterns)[] filters)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null) return Array.Empty<string>();
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = filters.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns }).ToList()
        });
        return files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Cast<string>()
            .ToList();
    }

    public static string? DefaultExportDirectory { get; set; }

    public static async Task<string?> PickSaveFileAsync(Control anchor, string title, string suggestedFileName, string defaultExt, string filterName, params string[] patterns)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null) return null;
        IStorageFolder? startLoc = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(DefaultExportDirectory) && Directory.Exists(DefaultExportDirectory))
                startLoc = await top.StorageProvider.TryGetFolderFromPathAsync(DefaultExportDirectory);
        }
        catch { }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            DefaultExtension = defaultExt,
            SuggestedStartLocation = startLoc,
            FileTypeChoices = new[] { new FilePickerFileType(filterName) { Patterns = patterns } }
        });
        return file?.TryGetLocalPath();
    }

    public static async Task<string?> PickFolderAsync(Control anchor, string title)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null) return null;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
