using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Timetable;

namespace OkulTorenStudio.App.Views;

public class TimetableView : UserControl
{
    private TimetableDataset _dataset = TimetableDataset.CreateSample();
    private TimetableSolution? _solution;
    private readonly ComboBox _classFilter = new() { MinWidth = 130 };
    private readonly TextBlock _statusLbl = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _outputBox = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = FontFamily.Parse("monospace"), FontSize = 12 };

    public TimetableView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                _classFilter,
                UiHelpers.MakeButton("Otomatik Dağıt (Çakışmasız)", "primary", SolveAndShow),
                UiHelpers.MakeButton("A4 PDF Dışa Aktar", "success", () => _ = ExportPdfAsync())
            }
        };
        DockPanel.SetDock(btns, Dock.Right);
        topDock.Children.Add(btns);
        topDock.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Sınıf Ders Programı Dağıtıcı", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center },
                _statusLbl
            }
        });

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        _classFilter.ItemsSource = _dataset.Classes;
        _classFilter.SelectedIndex = 0;
        _classFilter.SelectionChanged += (_, _) => RenderSelectedClass();

        root.Children.Add(UiHelpers.CreateCard(_outputBox, 16));
        Content = root;

        SolveAndShow();
    }

    private void SolveAndShow()
    {
        _solution = TimetableSolver.Solve(_dataset, Environment.TickCount);
        _statusLbl.Text = _solution.Message;
        RenderSelectedClass();
    }

    private void RenderSelectedClass()
    {
        if (_solution is null || !_solution.Success)
        {
            _outputBox.Text = _solution?.Message ?? "Çözüm bekleniyor...";
            return;
        }
        var cls = _classFilter.SelectedItem as string ?? _dataset.Classes.FirstOrDefault() ?? "9-A";
        _outputBox.Text = _solution.FormatForClass(cls, _dataset);
    }

    private async Task ExportPdfAsync()
    {
        if (_solution is null || !_solution.Success) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "Ders Programını PDF Kaydet", "DersProgrami.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        var fullText = string.Join("\n\n", _dataset.Classes.Select(c => _solution.FormatForClass(c, _dataset)));
        SlideRenderer.ExportA4TextDocumentToPdf("HAFTALIK SINIF DERS PROGRAMI", _solution.Message, fullText, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Ders programı A4 PDF olarak kaydedildi.");
    }
}
