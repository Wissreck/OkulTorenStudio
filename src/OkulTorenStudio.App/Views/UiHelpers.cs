using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public static class UiHelpers
{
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
        return files.FirstOrDefault()?.TryGetLocalPath();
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
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }
}
