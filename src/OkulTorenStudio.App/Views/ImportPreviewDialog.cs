using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.App.Styling;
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
    private static readonly char[] LineAndDelimiterChars = { '\r', '\n', ',', ';' };
    private static readonly char[] SectionDelimiterChars = { ',', ';', ' ', '\t' };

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
            Height = 490,
            MinWidth = 420,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => UiHelpers.ClampToWorkingArea(dlg, 420, 340, 28);

        var headerIcon = AppIcons.Create(AppIconKey.Upload, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var countText = new TextBlock { Text = $"{previewLines.Count} kayıt", FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        countText[!TextBlock.ForegroundProperty] = countText.GetResourceObservable("AccentTextBrush").ToBinding();
        var countPill = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = countText
        };
        countPill[!Border.BackgroundProperty] = countPill.GetResourceObservable("AccentSoftBrush").ToBinding();

        var headerRow = new DockPanel
        {
            Children =
            {
                countPill.Also(p => DockPanel.SetDock(p, Dock.Right)),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        headerIcon,
                        new TextBlock { Text = summaryText, FontWeight = FontWeight.SemiBold, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            }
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
            Padding = new Thickness(12, 10),
            Margin = new Thickness(0, 10, 0, 10),
            Child = new ScrollViewer { Content = previewStack }
        };
        previewBox[!Border.BackgroundProperty] = previewBox.GetResourceObservable("SurfaceAltBrush").ToBinding();
        previewBox[!Border.BorderBrushProperty] = previewBox.GetResourceObservable("CardBorderBrush").ToBinding();

        var defaultClsBox = new TextBox
        {
            Text = defaultClassInitial,
            Watermark = "Örn: 9-A (sınıf bilgisi algılanamayan satırlar için)"
        };

        var defaultClsPanel = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(0, 0, 0, 10),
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
                UiHelpers.MakeIconButton(AppIconKey.Plus, "Mevcut Listeye Ekle", null, () => { action = ImportPreviewAction.Append; dlg.Close(); }, iconSize: 13),
                UiHelpers.MakeIconButton(AppIconKey.Check, "Mevcut Listeyi Değiştir", "primary", () => { action = ImportPreviewAction.Replace; dlg.Close(); }, iconSize: 13)
            }
        };

        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                action = ImportPreviewAction.Cancel;
                dlg.Close();
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                action = ImportPreviewAction.Replace;
                dlg.Close();
            }
        };

        var grid = new Grid
        {
            Margin = new Thickness(18),
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto")
        };
        Grid.SetRow(headerRow, 0);
        Grid.SetRow(previewBox, 1);
        Grid.SetRow(defaultClsPanel, 2);
        Grid.SetRow(btnRow, 3);

        grid.Children.Add(headerRow);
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
            Height = 470,
            MinWidth = 420,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => UiHelpers.ClampToWorkingArea(dlg, 420, 340, 28);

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
            FontWeight = FontWeight.Medium
        };
        var countText = new TextBlock { FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        countText[!TextBlock.ForegroundProperty] = countText.GetResourceObservable("AccentTextBrush").ToBinding();
        var countPill = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = countText
        };
        countPill[!Border.BackgroundProperty] = countPill.GetResourceObservable("AccentSoftBrush").ToBinding();

        var btnAppend = UiHelpers.MakeIconButton(AppIconKey.Plus, "Mevcutlara Ekle", null, () => { action = ImportPreviewAction.Append; dlg.Close(); }, iconSize: 13);
        var btnReplace = UiHelpers.MakeIconButton(AppIconKey.Check, "Şube Listesini Değiştir", "primary", () => { action = ImportPreviewAction.Replace; dlg.Close(); }, iconSize: 13);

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
                        .Split(LineAndDelimiterChars, StringSplitOptions.RemoveEmptyEntries)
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
                    .Split(SectionDelimiterChars, StringSplitOptions.RemoveEmptyEntries)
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
            countText.Text = $"{list.Count} şube";
            livePreviewTb.Text = list.Count == 0
                ? "Henüz şube üretilmedi."
                : string.Join(", ", list);
            btnAppend.IsEnabled = list.Count > 0;
            btnReplace.IsEnabled = list.Count > 0;
        }

        startUp.ValueChanged += (_, _) => RefreshPreview();
        endUp.ValueChanged += (_, _) => RefreshPreview();
        secBox.TextChanged += (_, _) => RefreshPreview();
        pasteBox.TextChanged += (_, _) => RefreshPreview();
        RefreshPreview();

        var headerIcon = AppIcons.Create(AppIconKey.Users, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();
        var titleRow = new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                countPill.Also(p => DockPanel.SetDock(p, Dock.Right)),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        headerIcon,
                        new TextBlock { Text = "Hızlı Sınıf / Şube Matrisi", FontWeight = FontWeight.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            }
        };

        var genRow = UiHelpers.MakeWrapRow(10, 6,
            UiHelpers.MakeLabeled("Başlangıç Sınıfı", startUp),
            UiHelpers.MakeLabeled("Bitiş Sınıfı", endUp),
            UiHelpers.MakeLabeled("Şube Harfleri", secBox));

        var previewBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9),
            Margin = new Thickness(0, 8, 0, 10),
            Child = new ScrollViewer { MaxHeight = 96, Content = livePreviewTb }
        };
        previewBorder[!Border.BackgroundProperty] = previewBorder.GetResourceObservable("SurfaceAltBrush").ToBinding();
        previewBorder[!Border.BorderBrushProperty] = previewBorder.GetResourceObservable("CardBorderBrush").ToBinding();

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children =
            {
                UiHelpers.MakeButton("İptal", null, () => { action = ImportPreviewAction.Cancel; dlg.Close(); }),
                btnAppend,
                btnReplace
            }
        };

        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                action = ImportPreviewAction.Cancel;
                dlg.Close();
            }
        };

        var pasteLbl = new TextBlock { Text = "Veya Liste Yapıştır (doluysa üstteki matris yerine kullanılır):", FontSize = 12, Classes = { "muted" }, Margin = new Thickness(0, 8, 0, 4) };

        var root = new Grid
        {
            Margin = new Thickness(18),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto")
        };
        Grid.SetRow(titleRow, 0);
        Grid.SetRow(genRow, 1);
        Grid.SetRow(pasteLbl, 2);
        Grid.SetRow(pasteBox, 3);
        Grid.SetRow(previewBorder, 4);
        Grid.SetRow(btnRow, 5);
        root.Children.Add(titleRow);
        root.Children.Add(genRow);
        root.Children.Add(pasteLbl);
        root.Children.Add(pasteBox);
        root.Children.Add(previewBorder);
        root.Children.Add(btnRow);

        dlg.Content = root;
        await dlg.ShowDialog(owner);
        return new BulkClassDialogResult(action, generated);
    }
}
