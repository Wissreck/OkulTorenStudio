using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.App.Views;

public enum ImportPreviewAction
{
    Cancel = 0,
    Replace = 1,
    Append = 2
}

public sealed record ImportPreviewResult(ImportPreviewAction Action, string? DefaultClassOverride);
public sealed record BulkClassDialogResult(ImportPreviewAction Action, List<string> Classes);

public static class ImportPreviewDialog
{
    public static async Task<ImportPreviewResult> ShowAsync(
        Window owner,
        string title,
        string summaryText,
        IReadOnlyList<string> previewLines,
        bool showDefaultClassInput = false,
        string defaultClassInitial = "")
    {
        var action = ImportPreviewAction.Cancel;
        var dlg = new Window
        {
            Title = title,
            Width = 580,
            Height = 480,
            MinWidth = 420,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };

        var summaryTb = new TextBlock
        {
            Text = summaryText,
            FontWeight = FontWeight.Bold,
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap
        };

        var previewStack = new StackPanel { Spacing = 4 };
        foreach (var line in previewLines.Take(80))
        {
            previewStack.Children.Add(new TextBlock
            {
                Text = line,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        if (previewLines.Count > 80)
        {
            previewStack.Children.Add(new TextBlock
            {
                Text = $"... ve {previewLines.Count - 80} kayıt daha.",
                FontSize = 11.5,
                Classes = { "muted" },
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        var previewBox = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new ScrollViewer { Content = previewStack }
        };
        previewBox.Bind(Border.BackgroundProperty, dlg.GetResourceObservable("SurfaceAltBrush"));
        previewBox.Bind(Border.BorderBrushProperty, dlg.GetResourceObservable("CardBorderBrush"));

        var defaultClsBox = new TextBox
        {
            Text = defaultClassInitial,
            Watermark = "Örn: 9-A (sınıf bilgisi algılanamayan satırlar için)"
        };

        var defaultClsPanel = new StackPanel
        {
            Spacing = 4,
            IsVisible = showDefaultClassInput,
            Children =
            {
                new TextBlock
                {
                    Text = "Bazı satırlarda sınıf algılanamadı. İsterseniz varsayılan şube yazın:",
                    FontSize = 11.5,
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                },
                defaultClsBox
            }
        };

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children =
            {
                UiHelpers.MakeButton("İptal", null, () => { action = ImportPreviewAction.Cancel; dlg.Close(); }),
                UiHelpers.MakeButton("Mevcut Listeye Ekle", null, () => { action = ImportPreviewAction.Append; dlg.Close(); }),
                UiHelpers.MakeButton("Mevcut Listeyi Değiştir", "primary", () => { action = ImportPreviewAction.Replace; dlg.Close(); })
            }
        };

        var grid = new Grid
        {
            Margin = new Thickness(18),
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto")
        };
        Grid.SetRow(summaryTb, 0);
        previewBox.Margin = new Thickness(0, 10, 0, 10);
        Grid.SetRow(previewBox, 1);
        defaultClsPanel.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(defaultClsPanel, 2);
        Grid.SetRow(btnRow, 3);

        grid.Children.Add(summaryTb);
        grid.Children.Add(previewBox);
        grid.Children.Add(defaultClsPanel);
        grid.Children.Add(btnRow);

        dlg.Content = grid;
        await dlg.ShowDialog(owner);

        var clsVal = showDefaultClassInput ? defaultClsBox.Text?.Trim() : null;
        return new ImportPreviewResult(action, string.IsNullOrWhiteSpace(clsVal) ? null : clsVal);
    }

    public static async Task<BulkClassDialogResult> ShowBulkClassGeneratorAsync(Window owner)
    {
        var action = ImportPreviewAction.Cancel;
        var generated = new List<string>();

        var dlg = new Window
        {
            Title = "Toplu Şube Oluştur / Yapıştır",
            Width = 540,
            Height = 460,
            MinWidth = 420,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };

        var startUp = new NumericUpDown { Minimum = 1, Maximum = 12, Value = 9, Width = 108, FormatString = "0" };
        var endUp = new NumericUpDown { Minimum = 1, Maximum = 12, Value = 12, Width = 108, FormatString = "0" };
        var secBox = new TextBox { Text = "A, B, C, D", Watermark = "A, B, C, D", MinWidth = 170 };
        var pasteBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 70,
            Watermark = "İsteğe bağlı: Virgülle veya satır satır şube yazın (ör. 9-A, 9-B, 10-MF-A)..."
        };
        var livePreviewTb = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };

        void RefreshPreview()
        {
            var list = new List<string>();
            if (!string.IsNullOrWhiteSpace(pasteBox.Text))
            {
                var rows = TabularImportHelper.ParseDelimitedText(pasteBox.Text);
                list = SchoolListImportParser.ParseClasses(rows);
                if (list.Count == 0)
                {
                    list = pasteBox.Text
                        .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => s.Trim())
                        .Where(s => s.Length > 0)
                        .Distinct(StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true))
                        .ToList();
                }
            }
            else
            {
                int s = (int)(startUp.Value ?? 9);
                int e = (int)(endUp.Value ?? 12);
                if (s > e) (s, e) = (e, s);
                var secs = (secBox.Text ?? string.Empty)
                    .Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim().ToUpper(CultureInfo.GetCultureInfo("tr-TR")))
                    .Where(x => x.Length > 0)
                    .Distinct()
                    .ToList();

                for (int g = s; g <= e; g++)
                {
                    foreach (var sec in secs)
                    {
                        list.Add($"{g}-{sec}");
                    }
                }
            }

            generated = list;
            livePreviewTb.Text = list.Count == 0
                ? "Henüz şube üretilmedi."
                : $"{list.Count} şube: " + string.Join(", ", list);
        }

        startUp.ValueChanged += (_, _) => RefreshPreview();
        endUp.ValueChanged += (_, _) => RefreshPreview();
        secBox.TextChanged += (_, _) => RefreshPreview();
        pasteBox.TextChanged += (_, _) => RefreshPreview();
        RefreshPreview();

        var genRow = UiHelpers.MakeWrapRow(10, 6,
            MakeLabeled("Başlangıç Sınıfı:", startUp),
            MakeLabeled("Bitiş Sınıfı:", endUp),
            MakeLabeled("Şube Harfleri:", secBox));

        var previewBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new ScrollViewer { MaxHeight = 90, Content = livePreviewTb }
        };
        previewBorder.Bind(Border.BackgroundProperty, dlg.GetResourceObservable("SurfaceAltBrush"));
        previewBorder.Bind(Border.BorderBrushProperty, dlg.GetResourceObservable("CardBorderBrush"));

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children =
            {
                UiHelpers.MakeButton("İptal", null, () => { action = ImportPreviewAction.Cancel; dlg.Close(); }),
                UiHelpers.MakeButton("Mevcutlara Ekle", null, () => { action = ImportPreviewAction.Append; dlg.Close(); }),
                UiHelpers.MakeButton("Şube Listesini Değiştir", "primary", () => { action = ImportPreviewAction.Replace; dlg.Close(); })
            }
        };

        var titleTb = new TextBlock { Text = "Hızlı Sınıf / Şube Matrisi", FontWeight = FontWeight.Bold, FontSize = 13.5, Margin = new Thickness(0, 0, 0, 8) };
        var pasteLbl = new TextBlock { Text = "Veya Liste Yapıştır (doluysa üstteki matris yerine kullanılır):", FontSize = 12, Classes = { "muted" }, Margin = new Thickness(0, 8, 0, 4) };
        previewBorder.Margin = new Thickness(0, 8, 0, 10);

        var root = new Grid
        {
            Margin = new Thickness(18),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto")
        };
        Grid.SetRow(titleTb, 0);
        Grid.SetRow(genRow, 1);
        Grid.SetRow(pasteLbl, 2);
        Grid.SetRow(pasteBox, 3);
        Grid.SetRow(previewBorder, 4);
        Grid.SetRow(btnRow, 5);
        root.Children.Add(titleTb);
        root.Children.Add(genRow);
        root.Children.Add(pasteLbl);
        root.Children.Add(pasteBox);
        root.Children.Add(previewBorder);
        root.Children.Add(btnRow);

        dlg.Content = root;
        await dlg.ShowDialog(owner);
        return new BulkClassDialogResult(action, generated);
    }

    private static StackPanel MakeLabeled(string label, Control ctrl) => new()
    {
        Spacing = 3,
        Children =
        {
            new TextBlock { Text = label, FontSize = 11.5, Classes = { "muted" } },
            ctrl
        }
    };
}
