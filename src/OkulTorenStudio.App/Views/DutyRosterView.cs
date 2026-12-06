using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.App.Views;

public class DutyRosterView : UserControl
{
    private readonly DutyRosterDataset _dataset = DutyRosterDataset.CreateSample();
    private DutyRosterResult? _result;
    private readonly TextBlock _statusLbl = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _reportBox = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = FontFamily.Parse("monospace"), FontSize = 12 };

    public DutyRosterView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                UiHelpers.MakeButton("Adaletli Nöbet Dağıt", "primary", RunSolver),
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
                new TextBlock { Text = "Haftalık Öğretmen Nöbet Çizelgesi", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center },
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
        _result = DutyRosterSolver.Solve(_dataset, Environment.TickCount);
        _statusLbl.Text = _result.Message;
        _reportBox.Text = _result.FormatReport(_dataset);
    }

    private async Task ExportPdfAsync()
    {
        if (_result is null) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "Nöbet Çizelgesi PDF", "NobetCizelgesi.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        SlideRenderer.ExportA4TextDocumentToPdf("HAFTALIK ÖĞRETMEN NÖBET ÇİZELGESİ", _result.Message, _reportBox.Text ?? string.Empty, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Haftalık nöbet çizelgesi PDF olarak kaydedildi.");
    }
}
