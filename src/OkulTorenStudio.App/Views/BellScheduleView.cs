using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Audio;

namespace OkulTorenStudio.App.Views;

public class BellScheduleView : UserControl
{
    private readonly AudioEngine _audio;
    private readonly BellScheduleEngine _bell;
    private readonly CheckBox _chkActive;
    private readonly NumericUpDown _periodCount;
    private readonly CheckBox[] _dayChecks = new CheckBox[7];
    private readonly TextBox _entryAudioBox, _exitAudioBox;
    private readonly StackPanel _periodsPanel = new() { Spacing = 6 };
    private readonly List<(TextBox Title, TextBox Entry, TextBox Exit, CheckBox Enabled)> _rowInputs = new();

    public BellScheduleView(AudioEngine audio, BellScheduleEngine bell)
    {
        _audio = audio;
        _bell = bell;
        var plan = _bell.Plan;

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var saveBtn = UiHelpers.MakeButton("Planı Kaydet ve Uygula", "primary", SavePlan);
        var stopBtn = UiHelpers.MakeButton("Sesi Durdur", "danger", () => _audio.StopAll());
        var rightTop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { stopBtn, saveBtn } };
        DockPanel.SetDock(rightTop, Dock.Right);

        _chkActive = new CheckBox { Content = "Otomatik Zil Takibi Etkin", IsChecked = plan.Active, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        var leftTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = "Ders ve Zil Planlayıcı", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center },
                _chkActive
            }
        };
        topDock.Children.Add(rightTop);
        topDock.Children.Add(leftTop);

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("360,*") };

        // Left settings card
        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(UiHelpers.SectionTitle("DERS SAYISI VE GÜNLER"));

        var pRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _periodCount = new NumericUpDown { Minimum = 1, Maximum = 16, Value = plan.Periods.Count, Width = 100 };
        var btnRebuild = UiHelpers.MakeButton("Saatleri Oluştur", null, () =>
        {
            var fresh = BellPlan.CreateDefault((int)(_periodCount.Value ?? 8));
            fresh.Active = _chkActive.IsChecked ?? false;
            fresh.EntryAudioPath = _entryAudioBox.Text ?? string.Empty;
            fresh.ExitAudioPath = _exitAudioBox.Text ?? string.Empty;
            _bell.SetPlan(fresh);
            RebuildPeriodRows(fresh);
        });
        pRow.Children.Add(new TextBlock { Text = "Günlük Ders:", VerticalAlignment = VerticalAlignment.Center });
        pRow.Children.Add(_periodCount);
        pRow.Children.Add(btnRebuild);
        left.Children.Add(pRow);

        string[] days = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
        var dayWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < 7; i++)
        {
            _dayChecks[i] = new CheckBox { Content = days[i], IsChecked = i < plan.ActiveWeekdays.Length && plan.ActiveWeekdays[i], Margin = new Thickness(0, 0, 10, 4) };
            dayWrap.Children.Add(_dayChecks[i]);
        }
        left.Children.Add(dayWrap);

        left.Children.Add(UiHelpers.SectionTitle("ZİL SES DOSYALARI (MP3 / WAV)"));
        _entryAudioBox = new TextBox { Text = plan.EntryAudioPath, Watermark = "Giriş zili ses dosyası..." };
        _exitAudioBox = new TextBox { Text = plan.ExitAudioPath, Watermark = "Çıkış zili ses dosyası..." };

        left.Children.Add(MakeAudioRow("Giriş Zili:", _entryAudioBox));
        left.Children.Add(MakeAudioRow("Çıkış Zili:", _exitAudioBox));

        var leftCard = UiHelpers.CreateCard(left, 16);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        // Right periods list
        var rightDock = new DockPanel();
        var rTitle = UiHelpers.SectionTitle("DERS GİRİŞ / ÇIKIŞ SAATLERİ (SS:DD)");
        rTitle.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(rTitle, Dock.Top);
        rightDock.Children.Add(rTitle);
        rightDock.Children.Add(new ScrollViewer { Content = _periodsPanel });

        var rightCard = UiHelpers.CreateCard(rightDock, 16);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

        root.Children.Add(grid);
        Content = root;

        RebuildPeriodRows(plan);
    }

    private StackPanel MakeAudioRow(string label, TextBox box)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var btnPick = UiHelpers.MakeButton("Seç...", null, async () =>
        {
            var path = await UiHelpers.PickOpenFileAsync(this, label, ("Ses Dosyaları", new[] { "*.mp3", "*.wav", "*.m4a", "*.ogg" }));
            if (!string.IsNullOrEmpty(path)) box.Text = path;
        });
        var btnTest = UiHelpers.MakeButton("▶", "success", () => _audio.PlayFile(box.Text ?? string.Empty, label));
        Grid.SetColumn(box, 0); Grid.SetColumn(btnPick, 1); Grid.SetColumn(btnTest, 2);
        row.Children.AddRange(new Control[] { box, btnPick, btnTest });
        return new StackPanel { Spacing = 4, Children = { new TextBlock { Text = label, FontSize = 12 }, row } };
    }

    private void RebuildPeriodRows(BellPlan plan)
    {
        _periodsPanel.Children.Clear();
        _rowInputs.Clear();
        foreach (var p in plan.Periods)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,100,100") };
            var chk = new CheckBox { IsChecked = p.Enabled, VerticalAlignment = VerticalAlignment.Center };
            var tBox = new TextBox { Text = p.Title };
            var eBox = new TextBox { Text = p.EntryTime, Watermark = "08:30" };
            var xBox = new TextBox { Text = p.ExitTime, Watermark = "09:10" };
            Grid.SetColumn(chk, 0); Grid.SetColumn(tBox, 1); Grid.SetColumn(eBox, 2); Grid.SetColumn(xBox, 3);
            g.Children.AddRange(new Control[] { chk, tBox, eBox, xBox });
            _periodsPanel.Children.Add(g);
            _rowInputs.Add((tBox, eBox, xBox, chk));
        }
    }

    private void SavePlan()
    {
        var plan = new BellPlan
        {
            Active = _chkActive.IsChecked ?? false,
            PeriodCount = _rowInputs.Count,
            ActiveWeekdays = _dayChecks.Select(c => c.IsChecked ?? false).ToArray(),
            EntryAudioPath = _entryAudioBox.Text ?? string.Empty,
            ExitAudioPath = _exitAudioBox.Text ?? string.Empty
        };
        for (int i = 0; i < _rowInputs.Count; i++)
        {
            var r = _rowInputs[i];
            plan.Periods.Add(new BellPeriod
            {
                Number = i + 1,
                Title = r.Title.Text ?? $"{i + 1}. Ders",
                EntryTime = (r.Entry.Text ?? "08:30").Trim(),
                ExitTime = (r.Exit.Text ?? "09:10").Trim(),
                Enabled = r.Enabled.IsChecked ?? true
            });
        }
        _bell.SetPlan(plan, persist: true);
    }
}
