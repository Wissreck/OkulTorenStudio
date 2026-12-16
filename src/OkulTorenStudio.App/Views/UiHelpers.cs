using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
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

    public static Border CreateCard(Control child, double padding = 16) => new()
    {
        Classes = { "card" },
        Margin = new Thickness(5),
        Padding = new Thickness(padding),
        Child = child
    };

    public static Border CreateToolbar(Control child) => new()
    {
        Classes = { "toolbar" },
        Padding = new Thickness(12, 8),
        Child = child
    };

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
            Padding = new Thickness(12, 7),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrEmpty(styleClass)) btn.Classes.Add(styleClass);
        if (onClick is not null) btn.Click += (_, _) => onClick();
        return btn;
    }

    public static async Task ShowInfoAsync(Window? owner, string title, string message)
    {
        var dlg = new Window
        {
            Title = title,
            Width = 460,
            MaxHeight = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = owner is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            CanResize = false
        };
        var ok = MakeButton("Tamam", "primary", () => dlg.Close());
        ok.MinWidth = 96;
        ok.HorizontalAlignment = HorizontalAlignment.Right;

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children =
            {
                new ScrollViewer
                {
                    MaxHeight = 320,
                    Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13 }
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

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < buttons.Length; i++)
        {
            var label = buttons[i];
            var cls = i == 0 ? "primary" : null;
            row.Children.Add(MakeButton(label, cls, () => { result = label; dlg.Close(); }));
        }

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 13 },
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

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold },
                tb,
                row
            }
        };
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

    public static MenuItem MakeMenuItem(string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    public static StackPanel MakeLabeled(string label, Control field, double spacing = 3) => new()
    {
        Spacing = spacing,
        Children =
        {
            new TextBlock { Text = label, FontSize = 11.5, Classes = { "muted" } },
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

    public static void ApplyStatusBanner(Border banner, TextBlock label, string message, StatusBannerKind kind)
    {
        var (bgKey, bgFallback, borderKey, borderFallback) = kind switch
        {
            StatusBannerKind.Success => ("SuccessSoftBrush", "#1816A34A", "SuccessBrush", "#16A34A"),
            StatusBannerKind.Warning => ("WarningSoftBrush", "#18D97706", "WarningBrush", "#D97706"),
            StatusBannerKind.Error => ("DangerSoftBrush", "#18DC2626", "DangerBrush", "#DC2626"),
            _ => ("AccentSoftBrush", "#1A2563EB", "AccentBrush", "#2563EB")
        };

        label.Text = message;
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
