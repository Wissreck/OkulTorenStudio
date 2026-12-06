using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.App.Views;

public class ExamSeatingView : UserControl
{
    private List<ExamHall> _halls;
    private List<ExamStudent> _students;
    private ExamSeatingResult? _result;
    private readonly TextBlock _statusLbl = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _reportBox = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = FontFamily.Parse("monospace"), FontSize = 12 };

    public ExamSeatingView()
    {
        (_halls, _students) = ExamSeatingSolver.CreateSample();

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                UiHelpers.MakeButton("Kelebek Dağıtım Oluştur", "primary", RunSolver),
                UiHelpers.MakeButton("A4 PDF İndir", "success", () => _ = ExportPdfAsync())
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
                new TextBlock { Text = "MEB Kelebek Sınav Oturma Planı", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center },
                _statusLbl
            }
        });

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        root.Children.Add(UiHelpers.CreateCard(_reportBox, 16));
        Content = root;

        RunSolver();
    }

    private void RunSolver()
    {
        _result = ExamSeatingSolver.Solve(_halls, _students, Environment.TickCount);
        _statusLbl.Text = _result.Message;
        _reportBox.Text = _result.FormatReport(_halls);
    }

    private async Task ExportPdfAsync()
    {
        if (_result is null || !_result.Success) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "Kelebek Sınav Planı PDF", "KelebekSinavPlani.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        SlideRenderer.ExportA4TextDocumentToPdf("MEB KELEBEK ORTAK SINAV OTURMA PLANI", _result.Message, _reportBox.Text ?? string.Empty, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Kelebek sınav salon planı PDF olarak kaydedildi.");
    }
}
