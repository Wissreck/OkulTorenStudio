using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.App.Views;

public class BellScheduleView : UserControl
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] DayNamesShort = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
    private static readonly string[] DayNamesTiny = { "P", "S", "Ç", "P", "C", "Ct", "Pz" };

    private sealed class PeriodRowInput
    {
        public int Number { get; set; }
        public CheckBox Enabled { get; init; } = new();
        public TextBox Title { get; init; } = new();
        public TextBox Entry { get; init; } = new();
        public TextBox TeacherEntry { get; init; } = new();
        public TextBox Exit { get; init; } = new();
    }

    private sealed class SpecialBellRowInput
    {
        public string Id { get; init; } = string.Empty;
        public CheckBox Enabled { get; init; } = new();
        public TextBox Title { get; init; } = new();
        public TextBox Time { get; init; } = new();
        public ToggleButton[] Days { get; init; } = new ToggleButton[7];
        public TextBox AudioPath { get; init; } = new();
    }

    private readonly AudioEngine _audio;
    private readonly BellScheduleEngine _bell;
    private readonly DispatcherTimer _clockTimer;
    private IReadOnlyList<BuiltInSoundInfo> _builtInSounds;

    private BellPlan _workingPlan = new();
    private BellProfile _activeProfile = new();
    private bool _syncing;

    private readonly CheckBox _chkActive;
    private readonly TextBlock _liveClockLabel = new() { FontSize = 24, FontWeight = FontWeight.ExtraBold };
    private readonly TextBlock _liveDateLabel = new() { Classes = { "muted" }, FontSize = 12 };
    private readonly TextBlock _activeProfileBadge = new() { FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _nextBellTitleLabel = new() { FontSize = 13, FontWeight = FontWeight.Bold };
    private readonly TextBlock _nextBellCountdownLabel = new() { FontSize = 18, FontWeight = FontWeight.ExtraBold };
    private readonly TextBlock _saveFeedbackLabel = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    private readonly ComboBox _profileCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _chkAutoSwitch = new() { Content = "Güne göre otomatik profil seç" };
    private readonly CheckBox[] _dayChecks = new CheckBox[7];

    private readonly TextBox _genStartBox = new() { Text = "08:30", Watermark = "08:30" };
    private readonly NumericUpDown _genCountSpin = new() { Minimum = 1, Maximum = 16, Value = 8 };
    private readonly NumericUpDown _genLessonMin = new() { Minimum = 10, Maximum = 120, Value = 40 };
    private readonly NumericUpDown _genBreakMin = new() { Minimum = 1, Maximum = 60, Value = 10 };
    private readonly NumericUpDown _genLunchAfter = new() { Minimum = 0, Maximum = 15, Value = 4 };
    private readonly NumericUpDown _genLunchMin = new() { Minimum = 10, Maximum = 180, Value = 45 };
    private readonly CheckBox _chkTeacherBell = new() { Content = "3 Kademeli Öğretmen Zili (Öğrenci → Öğretmen → Çıkış)" };
    private readonly NumericUpDown _teacherOffsetSpin = new() { Minimum = 1, Maximum = 15, Value = 2, Width = 96 };

    private readonly TextBox _entryAudioBox = new() { Watermark = "Öğrenci giriş zili..." };
    private readonly TextBox _teacherAudioBox = new() { Watermark = "Öğretmen giriş zili..." };
    private readonly TextBox _exitAudioBox = new() { Watermark = "Teneffüs / çıkış zili..." };
    private readonly Slider _volSlider = new() { Minimum = 0, Maximum = 100, Value = 90 };
    private readonly TextBlock _volValueLabel = new() { Text = "%90", FontWeight = FontWeight.Bold, FontSize = 12 };
    private readonly NumericUpDown _maxDurSpin = new() { Minimum = 5, Maximum = 180, Value = 20, Width = 100 };
    private readonly CheckBox _chkAutostart = new() { Content = "Bilgisayar açılışında sistem tepsisinde başlat" };

    private readonly StackPanel _periodsPanel = new() { Spacing = 6 };
    private readonly List<PeriodRowInput> _rowInputs = new();

    private readonly StackPanel _specialPanel = new() { Spacing = 6 };
    private readonly List<SpecialBellRowInput> _specialInputs = new();

    public BellScheduleView(AudioEngine audio, BellScheduleEngine bell)
    {
        _audio = audio;
        _bell = bell;
        _builtInSounds = BellSoundSynthesizer.EnsureBuiltInSounds();
        _bell.Plan.EnsureInitializedWithDefaults();

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        // 1. TOP TOOLBAR
        var topDock = new DockPanel();
        var saveBtn = UiHelpers.MakeButton("Planı Kaydet ve Uygula", "primary", () => _ = SavePlanInteractiveAsync());
        var stopBtn = UiHelpers.MakeButton("Sesi Durdur", "danger", () => _audio.StopAll());
        var rightTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _saveFeedbackLabel, stopBtn, saveBtn }
        };
        DockPanel.SetDock(rightTop, Dock.Right);

        _chkActive = new CheckBox
        {
            Content = "Otomatik Zil Takibi Etkin",
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _chkActive.IsCheckedChanged += (_, _) => OnActiveToggled();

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
        topBar.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        // 2. LIVE CLOCK & COUNTDOWN BANNER
        var clockGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var clockStack = new StackPanel
        {
            Spacing = 2,
            Children = { _liveClockLabel, _liveDateLabel }
        };
        var midStatus = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 2,
            Children = { _activeProfileBadge }
        };
        var nextStack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = "SIRADAKİ ZİL", Classes = { "sectionTitle" }, HorizontalAlignment = HorizontalAlignment.Right },
                _nextBellTitleLabel,
                _nextBellCountdownLabel
            }
        };
        _nextBellTitleLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _nextBellCountdownLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _nextBellCountdownLabel.Foreground = new SolidColorBrush(Color.Parse("#2563EB"));

        Grid.SetColumn(clockStack, 0);
        Grid.SetColumn(midStatus, 1);
        Grid.SetColumn(nextStack, 2);
        clockGrid.Children.AddRange(new Control[] { clockStack, midStatus, nextStack });
        var clockCard = UiHelpers.CreateCard(clockGrid, 12);
        clockCard.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(clockCard, Dock.Top);
        root.Children.Add(clockCard);

        // 3. MAIN WORKSPACE
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("420,*") };

        // 3A. Left Configuration Panel (Scrollable)
        var left = new StackPanel { Spacing = 8 };

        left.Children.Add(UiHelpers.SectionTitle("1. ZİL PROFİLİ VE AKTİF GÜNLER"));
        _profileCombo.SelectionChanged += (_, _) => OnProfileComboChanged();
        left.Children.Add(_profileCombo);

        var btnNewProfile = UiHelpers.MakeButton("+ Yeni ▾", "primary");
        var newProfMenu = new ContextMenu();
        newProfMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Normal Gün Şablonu", () => AddProfileFromTemplate("normal")),
            MakeMenuItem("Cuma (Uzun Öğle Arası)", () => AddProfileFromTemplate("cuma")),
            MakeMenuItem("Sınav Günü Şablonu", () => AddProfileFromTemplate("sinav")),
            MakeMenuItem("İkili Öğretim (Sabah + Öğle)", () => AddProfileFromTemplate("ikili")),
            MakeMenuItem("Boş Profil Oluştur...", () => _ = AddCustomProfileAsync())
        };
        btnNewProfile.Click += (_, _) => newProfMenu.Open(btnNewProfile);

        var profBtnRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 2) };
        profBtnRow.Children.Add(btnNewProfile);
        profBtnRow.Children.Add(UiHelpers.MakeButton("Ad Değiştir", null, () => _ = RenameActiveProfileAsync()));
        profBtnRow.Children.Add(UiHelpers.MakeButton("Profili Sil", "danger", DeleteActiveProfile));
        left.Children.Add(profBtnRow);

        _chkAutoSwitch.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing) _workingPlan.AutoSwitchProfileByWeekday = _chkAutoSwitch.IsChecked ?? true;
        };
        left.Children.Add(_chkAutoSwitch);

        var dayWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < 7; i++)
        {
            int idx = i;
            _dayChecks[i] = new CheckBox
            {
                Content = DayNamesShort[i],
                Margin = new Thickness(0, 0, 8, 2)
            };
            _dayChecks[i].IsCheckedChanged += (_, _) =>
            {
                if (!_syncing && idx < _activeProfile.ActiveWeekdays.Length)
                    _activeProfile.ActiveWeekdays[idx] = _dayChecks[idx].IsChecked ?? false;
            };
            dayWrap.Children.Add(_dayChecks[i]);
        }
        left.Children.Add(dayWrap);

        left.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        left.Children.Add(UiHelpers.SectionTitle("2. HIZLI SAAT ÜRETİCİ VE 3 KADEMELİ ZİL"));

        var genGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto")
        };
        void AddGenCell(int row, int col, string lbl, Control ctrl)
        {
            var box = new StackPanel
            {
                Spacing = 2,
                Margin = new Thickness(col == 0 ? 0 : 4, 2, col == 2 ? 0 : 4, 2),
                Children = { new TextBlock { Text = lbl, FontSize = 11, Classes = { "muted" } }, ctrl }
            };
            Grid.SetRow(box, row);
            Grid.SetColumn(box, col);
            genGrid.Children.Add(box);
        }
        AddGenCell(0, 0, "İlk Ders (SS:DD)", _genStartBox);
        AddGenCell(0, 1, "Ders Sayısı", _genCountSpin);
        AddGenCell(0, 2, "Ders (dk)", _genLessonMin);
        AddGenCell(1, 0, "Teneffüs (dk)", _genBreakMin);
        AddGenCell(1, 1, "Öğle (Ders Sonu)", _genLunchAfter);
        AddGenCell(1, 2, "Öğle Süresi (dk)", _genLunchMin);
        left.Children.Add(genGrid);

        _chkTeacherBell.IsCheckedChanged += (_, _) => OnTeacherBellToggled();
        left.Children.Add(_chkTeacherBell);

        var tOffRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Öğretmen zili farkı (dk):", FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                _teacherOffsetSpin,
                UiHelpers.MakeButton("Saatleri Oluştur", null, () => _ = RebuildScheduleWithConfirmAsync())
            }
        };
        left.Children.Add(tOffRow);

        left.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        left.Children.Add(UiHelpers.SectionTitle("3. ZİL SESLERİ VE OYNATMA"));
        left.Children.Add(MakeAudioRow("Öğrenci Giriş Zili:", _entryAudioBox));
        left.Children.Add(MakeAudioRow("Öğretmen Giriş Zili:", _teacherAudioBox));
        left.Children.Add(MakeAudioRow("Teneffüs / Çıkış Zili:", _exitAudioBox));

        var volRow = new DockPanel();
        DockPanel.SetDock(_volValueLabel, Dock.Right);
        volRow.Children.Add(_volValueLabel);
        volRow.Children.Add(new TextBlock { Text = "Zil Ses Seviyesi:", FontSize = 12 });
        left.Children.Add(volRow);

        _volSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                int v = (int)Math.Round(_volSlider.Value);
                _volValueLabel.Text = $"%{v}";
                _audio.VolumePercent = v;
            }
        };
        left.Children.Add(_volSlider);

        var durRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Maks. Çalma Süresi (sn):", FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                _maxDurSpin
            }
        };
        left.Children.Add(durRow);

        _chkAutostart.IsCheckedChanged += (_, _) => OnAutostartToggled();
        left.Children.Add(_chkAutostart);

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Content = left }, 14);
        Grid.SetColumn(leftCard, 0);
        mainGrid.Children.Add(leftCard);

        // 3B. Right Panel: Lesson Periods + Special Bells
        var rightGrid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };

        // Top: Periods Table
        var periodsDock = new DockPanel();
        var pHeaderBar = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var btnAddPeriod = UiHelpers.MakeButton("+ Ders Ekle", null, AddPeriodRow);
        DockPanel.SetDock(btnAddPeriod, Dock.Right);
        pHeaderBar.Children.Add(btnAddPeriod);
        pHeaderBar.Children.Add(UiHelpers.SectionTitle("DERS GİRİŞ / ÖĞRETMEN / ÇIKIŞ SAATLERİ (SS:DD)"));
        DockPanel.SetDock(pHeaderBar, Dock.Top);
        periodsDock.Children.Add(pHeaderBar);

        var colHdr = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("36,*,96,96,96,38"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        void AddHdr(int c, string txt)
        {
            var tb = new TextBlock { Text = txt, FontSize = 11, FontWeight = FontWeight.Bold, Classes = { "muted" }, Margin = new Thickness(2, 0) };
            Grid.SetColumn(tb, c);
            colHdr.Children.Add(tb);
        }
        AddHdr(0, "Aktif");
        AddHdr(1, "Ders Adı");
        AddHdr(2, "Öğrenci");
        AddHdr(3, "Öğretmen");
        AddHdr(4, "Çıkış");
        AddHdr(5, "Sil");
        DockPanel.SetDock(colHdr, Dock.Top);
        periodsDock.Children.Add(colHdr);

        periodsDock.Children.Add(new ScrollViewer { Content = _periodsPanel });
        var periodsCard = UiHelpers.CreateCard(periodsDock, 14);
        Grid.SetRow(periodsCard, 0);
        rightGrid.Children.Add(periodsCard);

        // Bottom: Special Bells (İstiklal Marşı / Tören / Duyuru)
        var specDock = new DockPanel();
        var sHeaderBar = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var btnAddSpecial = UiHelpers.MakeButton("+ Özel Zil / Marş Ekle", null, AddSpecialBellRow);
        DockPanel.SetDock(btnAddSpecial, Dock.Right);
        sHeaderBar.Children.Add(btnAddSpecial);
        sHeaderBar.Children.Add(UiHelpers.SectionTitle("ÖZEL ZİL, İSTİKLAL MARŞI VE DUYURU SAATLERİ"));
        DockPanel.SetDock(sHeaderBar, Dock.Top);
        specDock.Children.Add(sHeaderBar);

        specDock.Children.Add(new ScrollViewer { MaxHeight = 175, Content = _specialPanel });
        var specCard = UiHelpers.CreateCard(specDock, 12);
        Grid.SetRow(specCard, 1);
        rightGrid.Children.Add(specCard);

        Grid.SetColumn(rightGrid, 1);
        mainGrid.Children.Add(rightGrid);

        root.Children.Add(mainGrid);
        Content = root;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateLiveClock();
        AttachedToVisualTree += (_, _) =>
        {
            UpdateLiveClock();
            _clockTimer.Start();
        };
        DetachedFromVisualTree += (_, _) => _clockTimer.Stop();

        ReloadFromEngine();
    }

    public void ReloadFromEngine()
    {
        _builtInSounds = BellSoundSynthesizer.EnsureBuiltInSounds();
        _bell.Plan.EnsureInitializedWithDefaults();
        _workingPlan = DeepClonePlan(_bell.Plan);

        _syncing = true;
        _chkActive.IsChecked = _workingPlan.Active;
        _chkAutoSwitch.IsChecked = _workingPlan.AutoSwitchProfileByWeekday;
        _entryAudioBox.Text = _workingPlan.EntryAudioPath;
        _teacherAudioBox.Text = _workingPlan.TeacherAudioPath;
        _exitAudioBox.Text = _workingPlan.ExitAudioPath;
        _volSlider.Value = Math.Clamp(_workingPlan.VolumePercent, 0, 100);
        _volValueLabel.Text = $"%{(int)Math.Round(_volSlider.Value)}";
        _maxDurSpin.Value = Math.Clamp(_workingPlan.MaxBellDurationSeconds, 5, 180);
        _chkAutostart.IsChecked = AutostartManager.IsEnabled();

        RebuildProfileCombo();
        RebuildSpecialBellRows();
        _syncing = false;

        LoadActiveProfileToUi();
        UpdateLiveClock();
    }

    public void AssignAudioFromExternal(string audioPath, string slotKind)
    {
        if (string.IsNullOrWhiteSpace(audioPath) || !File.Exists(audioPath)) return;

        var fullSrc = Path.GetFullPath(audioPath);
        var dataDir = Path.GetFullPath(AppStoragePaths.GetDataDirectory());
        string targetPath = fullSrc;

        if (!fullSrc.StartsWith(dataDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            var soundsDir = AppStoragePaths.GetSoundsDirectory();
            Directory.CreateDirectory(soundsDir);
            var baseName = Path.GetFileNameWithoutExtension(fullSrc);
            var ext = Path.GetExtension(fullSrc);
            targetPath = Path.Combine(soundsDir, baseName + ext);
            int dup = 1;
            while (File.Exists(targetPath))
            {
                targetPath = Path.Combine(soundsDir, $"{baseName}_{dup++}{ext}");
            }
            try { File.Copy(fullSrc, targetPath, overwrite: false); }
            catch { targetPath = fullSrc; }
        }

        var portable = AppStoragePaths.ToPortablePath(targetPath);
        string slotLabel;

        switch (slotKind)
        {
            case "teacher":
                _teacherAudioBox.Text = portable;
                if (_chkTeacherBell.IsChecked != true)
                    _chkTeacherBell.IsChecked = true;
                slotLabel = "Öğretmen Giriş Zili";
                break;
            case "exit":
                _exitAudioBox.Text = portable;
                slotLabel = "Teneffüs / Çıkış Zili";
                break;
            case "special":
                var sb = new ScheduledSpecialBell
                {
                    Title = Path.GetFileNameWithoutExtension(fullSrc),
                    Time = "09:05",
                    ActiveWeekdays = new[] { true, true, true, true, true, false, false },
                    AudioPath = portable,
                    Enabled = true
                };
                _workingPlan.SpecialBells.Add(sb);
                AddSpecialBellRowControl(sb);
                slotLabel = "Özel Zil / Duyuru";
                break;
            default:
                _entryAudioBox.Text = portable;
                slotLabel = "Öğrenci Giriş Zili";
                break;
        }

        _saveFeedbackLabel.Text = $"{slotLabel} atandı — uygulamak için 'Planı Kaydet ve Uygula'ya tıklayın.";
        _saveFeedbackLabel.Foreground = new SolidColorBrush(Color.Parse("#059669"));
    }

    private static MenuItem MakeMenuItem(string header, Action act)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => act();
        return mi;
    }

    private StackPanel MakeAudioRow(string label, TextBox box)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
        var btnPick = UiHelpers.MakeButton("Seç...", null, async () =>
        {
            var path = await UiHelpers.PickOpenFileAsync(this, label, ("Ses Dosyaları", new[] { "*.wav", "*.mp3", "*.m4a", "*.ogg" }));
            if (!string.IsNullOrEmpty(path)) box.Text = AppStoragePaths.ToPortablePath(path);
        });

        var btnBuiltIn = UiHelpers.MakeButton("♫", null);
        ToolTip.SetTip(btnBuiltIn, "Dahili zil seslerinden seç");
        btnBuiltIn.Click += (_, _) =>
        {
            var menu = new ContextMenu();
            menu.ItemsSource = _builtInSounds.Select(s => MakeMenuItem(s.DisplayName, () => box.Text = s.RelativePath)).ToList();
            menu.Open(btnBuiltIn);
        };

        var btnTest = UiHelpers.MakeButton("▶", "success", () =>
            _audio.PlayFile(box.Text ?? string.Empty, label, (int)Math.Round(_volSlider.Value), (int)(_maxDurSpin.Value ?? 20)));

        Grid.SetColumn(box, 0);
        Grid.SetColumn(btnPick, 1);
        Grid.SetColumn(btnBuiltIn, 2);
        Grid.SetColumn(btnTest, 3);
        row.Children.AddRange(new Control[] { box, btnPick, btnBuiltIn, btnTest });
        return new StackPanel { Spacing = 3, Children = { new TextBlock { Text = label, FontSize = 12 }, row } };
    }

    private void RebuildProfileCombo()
    {
        bool prev = _syncing;
        _syncing = true;
        _profileCombo.ItemsSource = _workingPlan.Profiles.Select(p => p.Name).ToList();
        int idx = _workingPlan.Profiles.FindIndex(p => p.Id == _workingPlan.ActiveProfileId);
        if (idx < 0) idx = 0;
        _activeProfile = _workingPlan.Profiles[idx];
        _workingPlan.ActiveProfileId = _activeProfile.Id;
        _profileCombo.SelectedIndex = idx;
        _syncing = prev;
    }

    private void LoadActiveProfileToUi()
    {
        _syncing = true;
        for (int i = 0; i < 7; i++)
        {
            _dayChecks[i].IsChecked = i < _activeProfile.ActiveWeekdays.Length && _activeProfile.ActiveWeekdays[i];
        }
        _genStartBox.Text = _activeProfile.FirstLessonStart;
        _genCountSpin.Value = Math.Clamp(_activeProfile.Periods.Count, 1, 16);
        _genLessonMin.Value = Math.Clamp(_activeProfile.LessonDurationMinutes, 10, 120);
        _genBreakMin.Value = Math.Clamp(_activeProfile.BreakDurationMinutes, 1, 60);
        _genLunchAfter.Value = Math.Clamp(_activeProfile.LunchAfterPeriod, 0, 15);
        _genLunchMin.Value = Math.Clamp(_activeProfile.LunchDurationMinutes, 10, 180);
        _chkTeacherBell.IsChecked = _activeProfile.UseTeacherBell;
        _teacherOffsetSpin.Value = Math.Clamp(_activeProfile.TeacherBellOffsetMinutes, 1, 15);
        _teacherOffsetSpin.IsEnabled = _activeProfile.UseTeacherBell;
        _syncing = false;

        RebuildPeriodRows();
    }

    private void SyncCurrentProfileRowsFromUi()
    {
        _activeProfile.FirstLessonStart = _genStartBox.Text ?? "08:30";
        _activeProfile.LessonDurationMinutes = (int)(_genLessonMin.Value ?? 40);
        _activeProfile.BreakDurationMinutes = (int)(_genBreakMin.Value ?? 10);
        _activeProfile.LunchAfterPeriod = (int)(_genLunchAfter.Value ?? 4);
        _activeProfile.LunchDurationMinutes = (int)(_genLunchMin.Value ?? 45);
        _activeProfile.UseTeacherBell = _chkTeacherBell.IsChecked ?? false;
        _activeProfile.TeacherBellOffsetMinutes = (int)(_teacherOffsetSpin.Value ?? 2);
        for (int i = 0; i < 7; i++)
            _activeProfile.ActiveWeekdays[i] = _dayChecks[i].IsChecked ?? false;

        _activeProfile.Periods.Clear();
        for (int i = 0; i < _rowInputs.Count; i++)
        {
            var r = _rowInputs[i];
            _activeProfile.Periods.Add(new BellPeriod
            {
                Number = i + 1,
                Title = string.IsNullOrWhiteSpace(r.Title.Text) ? $"{i + 1}. Ders" : r.Title.Text.Trim(),
                EntryTime = (r.Entry.Text ?? "").Trim(),
                TeacherEntryTime = (r.TeacherEntry.Text ?? "").Trim(),
                ExitTime = (r.Exit.Text ?? "").Trim(),
                Enabled = r.Enabled.IsChecked ?? true
            });
        }
    }

    private void OnProfileComboChanged()
    {
        if (_syncing) return;
        int idx = _profileCombo.SelectedIndex;
        if (idx < 0 || idx >= _workingPlan.Profiles.Count) return;

        SyncCurrentProfileRowsFromUi();
        _activeProfile = _workingPlan.Profiles[idx];
        _workingPlan.ActiveProfileId = _activeProfile.Id;
        LoadActiveProfileToUi();
    }

    private void AddProfileFromTemplate(string kind)
    {
        SyncCurrentProfileRowsFromUi();
        var prof = kind switch
        {
            "cuma" => BellProfile.CreateFridaySchedule((int)(_genCountSpin.Value ?? 8)),
            "sinav" => BellProfile.CreateExamDay(4),
            "ikili" => BellProfile.CreateDoubleShift(),
            _ => BellProfile.CreateNormalDay((int)(_genCountSpin.Value ?? 8))
        };
        prof.Id = Guid.NewGuid().ToString("N")[..8];
        if (kind is "cuma" or "normal")
        {
            prof.ActiveWeekdays = new bool[7];
        }
        int dup = _workingPlan.Profiles.Count(p => p.Name.StartsWith(prof.Name, StringComparison.OrdinalIgnoreCase));
        if (dup > 0) prof.Name += $" ({dup + 1})";

        _workingPlan.Profiles.Add(prof);
        _workingPlan.ActiveProfileId = prof.Id;
        RebuildProfileCombo();
        LoadActiveProfileToUi();
    }

    private async Task AddCustomProfileAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var name = await UiHelpers.PromptTextAsync(owner, "Yeni Zil Profili", "Profil adı:", "Özel Program");
        if (string.IsNullOrWhiteSpace(name)) return;

        SyncCurrentProfileRowsFromUi();
        var prof = BellProfile.CreateNormalDay((int)(_genCountSpin.Value ?? 8));
        prof.Id = Guid.NewGuid().ToString("N")[..8];
        prof.Name = name.Trim();
        prof.ActiveWeekdays = new bool[7];

        _workingPlan.Profiles.Add(prof);
        _workingPlan.ActiveProfileId = prof.Id;
        RebuildProfileCombo();
        LoadActiveProfileToUi();
    }

    private async Task RenameActiveProfileAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var name = await UiHelpers.PromptTextAsync(owner, "Profil Adını Değiştir", "Yeni profil adı:", _activeProfile.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        _activeProfile.Name = name.Trim();
        RebuildProfileCombo();
    }

    private void DeleteActiveProfile()
    {
        if (_workingPlan.Profiles.Count <= 1) return;
        _workingPlan.Profiles.Remove(_activeProfile);
        _workingPlan.ActiveProfileId = _workingPlan.Profiles[0].Id;
        RebuildProfileCombo();
        LoadActiveProfileToUi();
    }

    private void OnTeacherBellToggled()
    {
        if (_syncing) return;
        bool useTeacher = _chkTeacherBell.IsChecked ?? false;
        _activeProfile.UseTeacherBell = useTeacher;
        _teacherOffsetSpin.IsEnabled = useTeacher;
        int off = (int)(_teacherOffsetSpin.Value ?? 2);
        foreach (var r in _rowInputs)
        {
            r.TeacherEntry.IsEnabled = useTeacher;
            if (useTeacher && string.IsNullOrWhiteSpace(r.TeacherEntry.Text) &&
                BellTimeHelper.TryNormalizeHHmm(r.Entry.Text, out var normE, out _))
            {
                r.TeacherEntry.Text = BellTimeHelper.AddMinutes(normE, off);
            }
            ValidateTimeBox(r.TeacherEntry, allowEmpty: !useTeacher);
        }
    }

    private async Task RebuildScheduleWithConfirmAsync()
    {
        if (TopLevel.GetTopLevel(this) is Window owner && _rowInputs.Count > 0)
        {
            var choice = await UiHelpers.ShowChoiceAsync(owner, "Saatleri Oluştur",
                $"“{_activeProfile.Name}” profilinin mevcut ders saatleri yeni ayarlarla yeniden oluşturulacak.\nDevam etmek istiyor musunuz?",
                "Saatleri Oluştur", "İptal");
            if (choice != "Saatleri Oluştur") return;
        }

        if (!BellTimeHelper.TryNormalizeHHmm(_genStartBox.Text, out var normStart, out _))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Geçersiz Başlangıç Saati", "İlk ders saati SS:DD biçiminde olmalıdır (ör. 08:30).");
            return;
        }

        _genStartBox.Text = normStart;
        _activeProfile.FirstLessonStart = normStart;
        _activeProfile.LessonDurationMinutes = (int)(_genLessonMin.Value ?? 40);
        _activeProfile.BreakDurationMinutes = (int)(_genBreakMin.Value ?? 10);
        _activeProfile.LunchAfterPeriod = (int)(_genLunchAfter.Value ?? 4);
        _activeProfile.LunchDurationMinutes = (int)(_genLunchMin.Value ?? 45);
        _activeProfile.UseTeacherBell = _chkTeacherBell.IsChecked ?? false;
        _activeProfile.TeacherBellOffsetMinutes = (int)(_teacherOffsetSpin.Value ?? 2);
        _activeProfile.GeneratePeriods((int)(_genCountSpin.Value ?? 8));

        RebuildPeriodRows();
    }

    private void RebuildPeriodRows()
    {
        _periodsPanel.Children.Clear();
        _rowInputs.Clear();
        bool useTeacher = _chkTeacherBell.IsChecked ?? false;

        foreach (var p in _activeProfile.Periods)
        {
            AddPeriodRowControl(p, useTeacher);
        }
    }

    private void AddPeriodRow()
    {
        SyncCurrentProfileRowsFromUi();
        int num = _activeProfile.Periods.Count + 1;
        string prevExit = _activeProfile.Periods.LastOrDefault()?.ExitTime ?? "08:30";
        string entry = BellTimeHelper.AddMinutes(prevExit, _activeProfile.BreakDurationMinutes);
        string teacher = BellTimeHelper.AddMinutes(entry, _activeProfile.TeacherBellOffsetMinutes);
        string exit = BellTimeHelper.AddMinutes(entry, _activeProfile.LessonDurationMinutes);

        var p = new BellPeriod
        {
            Number = num,
            Title = $"{num}. Ders",
            EntryTime = entry,
            TeacherEntryTime = teacher,
            ExitTime = exit,
            Enabled = true
        };
        _activeProfile.Periods.Add(p);
        AddPeriodRowControl(p, _chkTeacherBell.IsChecked ?? false);
        _genCountSpin.Value = Math.Clamp(_activeProfile.Periods.Count, 1, 16);
    }

    private void AddPeriodRowControl(BellPeriod p, bool useTeacher)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("36,*,96,96,96,38") };
        var chk = new CheckBox { IsChecked = p.Enabled, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var tBox = new TextBox { Text = p.Title, Margin = new Thickness(2, 0) };
        var eBox = new TextBox { Text = p.EntryTime, Watermark = "08:30", Margin = new Thickness(2, 0) };
        var teBox = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(p.TeacherEntryTime) ? BellTimeHelper.AddMinutes(p.EntryTime, 2) : p.TeacherEntryTime,
            Watermark = "08:32",
            IsEnabled = useTeacher,
            Margin = new Thickness(2, 0)
        };
        var xBox = new TextBox { Text = p.ExitTime, Watermark = "09:10", Margin = new Thickness(2, 0) };

        eBox.TextChanged += (_, _) => ValidateTimeBox(eBox, allowEmpty: false);
        teBox.TextChanged += (_, _) => ValidateTimeBox(teBox, allowEmpty: !(_chkTeacherBell.IsChecked ?? false));
        xBox.TextChanged += (_, _) => ValidateTimeBox(xBox, allowEmpty: false);
        ValidateTimeBox(eBox, allowEmpty: false);
        ValidateTimeBox(teBox, allowEmpty: !useTeacher);
        ValidateTimeBox(xBox, allowEmpty: false);

        var input = new PeriodRowInput
        {
            Number = p.Number,
            Enabled = chk,
            Title = tBox,
            Entry = eBox,
            TeacherEntry = teBox,
            Exit = xBox
        };
        var btnDel = UiHelpers.MakeButton("×", "danger", () =>
        {
            _rowInputs.Remove(input);
            _periodsPanel.Children.Remove(g);
            for (int i = 0; i < _rowInputs.Count; i++) _rowInputs[i].Number = i + 1;
        });
        btnDel.Padding = new Thickness(0);
        btnDel.Margin = new Thickness(2, 0, 0, 0);

        Grid.SetColumn(chk, 0);
        Grid.SetColumn(tBox, 1);
        Grid.SetColumn(eBox, 2);
        Grid.SetColumn(teBox, 3);
        Grid.SetColumn(xBox, 4);
        Grid.SetColumn(btnDel, 5);
        g.Children.AddRange(new Control[] { chk, tBox, eBox, teBox, xBox, btnDel });

        _periodsPanel.Children.Add(g);
        _rowInputs.Add(input);
    }

    private void RebuildSpecialBellRows()
    {
        _specialPanel.Children.Clear();
        _specialInputs.Clear();
        foreach (var sb in _workingPlan.SpecialBells)
        {
            AddSpecialBellRowControl(sb);
        }
    }

    private void AddSpecialBellRow()
    {
        var defSound = _builtInSounds.LastOrDefault()?.RelativePath ?? string.Empty;
        var sb = new ScheduledSpecialBell
        {
            Title = "İstiklal Marşı / Tören",
            Time = "08:25",
            ActiveWeekdays = new[] { true, false, false, false, true, false, false },
            AudioPath = defSound,
            Enabled = true
        };
        _workingPlan.SpecialBells.Add(sb);
        AddSpecialBellRowControl(sb);
    }

    private void AddSpecialBellRowControl(ScheduledSpecialBell sb)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,145,74,Auto,*,Auto,Auto,Auto,Auto") };
        var chk = new CheckBox { IsChecked = sb.Enabled, VerticalAlignment = VerticalAlignment.Center };
        var titleBox = new TextBox { Text = sb.Title, Watermark = "Duyuru / Marş adı", Margin = new Thickness(2, 0) };
        var timeBox = new TextBox { Text = sb.Time, Watermark = "08:25", Margin = new Thickness(2, 0) };
        timeBox.TextChanged += (_, _) => ValidateTimeBox(timeBox, allowEmpty: false);
        ValidateTimeBox(timeBox, allowEmpty: false);

        var dayStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(2, 0) };
        var dayBtns = new ToggleButton[7];
        for (int i = 0; i < 7; i++)
        {
            dayBtns[i] = new ToggleButton
            {
                Content = DayNamesTiny[i],
                IsChecked = i < sb.ActiveWeekdays.Length && sb.ActiveWeekdays[i],
                FontSize = 10,
                Padding = new Thickness(5, 3),
                MinWidth = 22
            };
            dayStrip.Children.Add(dayBtns[i]);
        }

        var audioBox = new TextBox { Text = sb.AudioPath, Watermark = "Ses dosyası...", Margin = new Thickness(2, 0) };
        var btnPick = UiHelpers.MakeButton("Seç", null, async () =>
        {
            var p = await UiHelpers.PickOpenFileAsync(this, "Özel Zil Sesi Seç", ("Ses Dosyaları", new[] { "*.wav", "*.mp3", "*.m4a", "*.ogg" }));
            if (!string.IsNullOrEmpty(p)) audioBox.Text = AppStoragePaths.ToPortablePath(p);
        });
        btnPick.Padding = new Thickness(8, 5);

        var btnBuiltIn = UiHelpers.MakeButton("♫", null);
        btnBuiltIn.Padding = new Thickness(8, 5);
        btnBuiltIn.Click += (_, _) =>
        {
            var menu = new ContextMenu();
            menu.ItemsSource = _builtInSounds.Select(s => MakeMenuItem(s.DisplayName, () => audioBox.Text = s.RelativePath)).ToList();
            menu.Open(btnBuiltIn);
        };

        var btnPlay = UiHelpers.MakeButton("▶", "success", () =>
            _audio.PlayFile(audioBox.Text ?? string.Empty, titleBox.Text, (int)Math.Round(_volSlider.Value), (int)(_maxDurSpin.Value ?? 20)));
        btnPlay.Padding = new Thickness(8, 5);

        var input = new SpecialBellRowInput
        {
            Id = sb.Id,
            Enabled = chk,
            Title = titleBox,
            Time = timeBox,
            Days = dayBtns,
            AudioPath = audioBox
        };

        var btnDel = UiHelpers.MakeButton("×", "danger", () =>
        {
            _specialInputs.Remove(input);
            _specialPanel.Children.Remove(row);
        });
        btnDel.Padding = new Thickness(8, 5);
        btnDel.Margin = new Thickness(2, 0, 0, 0);

        Grid.SetColumn(chk, 0);
        Grid.SetColumn(titleBox, 1);
        Grid.SetColumn(timeBox, 2);
        Grid.SetColumn(dayStrip, 3);
        Grid.SetColumn(audioBox, 4);
        Grid.SetColumn(btnPick, 5);
        Grid.SetColumn(btnBuiltIn, 6);
        Grid.SetColumn(btnPlay, 7);
        Grid.SetColumn(btnDel, 8);
        row.Children.AddRange(new Control[] { chk, titleBox, timeBox, dayStrip, audioBox, btnPick, btnBuiltIn, btnPlay, btnDel });

        _specialPanel.Children.Add(row);
        _specialInputs.Add(input);
    }

    private static bool ValidateTimeBox(TextBox box, bool allowEmpty)
    {
        var txt = (box.Text ?? string.Empty).Trim();
        bool valid = (allowEmpty && string.IsNullOrEmpty(txt)) || BellTimeHelper.TryNormalizeHHmm(txt, out _, out _);
        if (valid)
            box.ClearValue(TemplatedControl.BorderBrushProperty);
        else
            box.BorderBrush = Brushes.Red;
        return valid;
    }

    private async Task SavePlanInteractiveAsync()
    {
        await TrySavePlanAsync(showDialogOnError: true);
    }

    private async void OnActiveToggled()
    {
        if (_syncing) return;
        _workingPlan.Active = _chkActive.IsChecked ?? false;
        await TrySavePlanAsync(showDialogOnError: false);
    }

    private async Task<bool> TrySavePlanAsync(bool showDialogOnError)
    {
        SyncCurrentProfileRowsFromUi();
        bool useTeacher = _chkTeacherBell.IsChecked ?? false;
        var invalidMessages = new List<string>();

        for (int i = 0; i < _rowInputs.Count; i++)
        {
            var r = _rowInputs[i];
            bool enabled = r.Enabled.IsChecked ?? true;
            var name = string.IsNullOrWhiteSpace(r.Title.Text) ? $"{i + 1}. Ders" : r.Title.Text.Trim();

            if (BellTimeHelper.TryNormalizeHHmm(r.Entry.Text, out var normE, out _))
            {
                r.Entry.Text = normE;
                _activeProfile.Periods[i].EntryTime = normE;
            }
            else if (enabled)
            {
                ValidateTimeBox(r.Entry, false);
                invalidMessages.Add($"{name} — Öğrenci Giriş ({r.Entry.Text})");
            }

            if (BellTimeHelper.TryNormalizeHHmm(r.TeacherEntry.Text, out var normT, out _))
            {
                r.TeacherEntry.Text = normT;
                _activeProfile.Periods[i].TeacherEntryTime = normT;
            }
            else if (enabled && useTeacher)
            {
                ValidateTimeBox(r.TeacherEntry, false);
                invalidMessages.Add($"{name} — Öğretmen Giriş ({r.TeacherEntry.Text})");
            }

            if (BellTimeHelper.TryNormalizeHHmm(r.Exit.Text, out var normX, out _))
            {
                r.Exit.Text = normX;
                _activeProfile.Periods[i].ExitTime = normX;
            }
            else if (enabled)
            {
                ValidateTimeBox(r.Exit, false);
                invalidMessages.Add($"{name} — Çıkış ({r.Exit.Text})");
            }
        }

        _workingPlan.SpecialBells.Clear();
        foreach (var s in _specialInputs)
        {
            bool enabled = s.Enabled.IsChecked ?? true;
            string normTime = (s.Time.Text ?? string.Empty).Trim();
            if (BellTimeHelper.TryNormalizeHHmm(normTime, out var okTime, out _))
            {
                s.Time.Text = okTime;
                normTime = okTime;
            }
            else if (enabled)
            {
                ValidateTimeBox(s.Time, false);
                invalidMessages.Add($"Özel Zil ({s.Title.Text}) ({s.Time.Text})");
            }

            _workingPlan.SpecialBells.Add(new ScheduledSpecialBell
            {
                Id = string.IsNullOrWhiteSpace(s.Id) ? Guid.NewGuid().ToString("N")[..8] : s.Id,
                Title = string.IsNullOrWhiteSpace(s.Title.Text) ? "Özel Zil" : s.Title.Text.Trim(),
                Time = normTime,
                ActiveWeekdays = s.Days.Select(b => b.IsChecked ?? false).ToArray(),
                AudioPath = AppStoragePaths.ToPortablePath(s.AudioPath.Text),
                Enabled = enabled
            });
        }

        if (invalidMessages.Count > 0)
        {
            var errSummary = "Geçersiz saat formatı (SS:DD olmalı):\n• " + string.Join("\n• ", invalidMessages.Take(6));
            _saveFeedbackLabel.Text = "✕ Geçersiz saat(ler) var";
            _saveFeedbackLabel.Foreground = new SolidColorBrush(Color.Parse("#DC2626"));
            if (showDialogOnError && TopLevel.GetTopLevel(this) is Window owner)
                await UiHelpers.ShowInfoAsync(owner, "Saat Doğrulama Hatası", errSummary);
            return false;
        }

        _workingPlan.Active = _chkActive.IsChecked ?? false;
        _workingPlan.AutoSwitchProfileByWeekday = _chkAutoSwitch.IsChecked ?? true;
        _workingPlan.EntryAudioPath = AppStoragePaths.ToPortablePath(_entryAudioBox.Text);
        _workingPlan.TeacherAudioPath = AppStoragePaths.ToPortablePath(_teacherAudioBox.Text);
        _workingPlan.ExitAudioPath = AppStoragePaths.ToPortablePath(_exitAudioBox.Text);
        _workingPlan.VolumePercent = (int)Math.Round(_volSlider.Value);
        _workingPlan.MaxBellDurationSeconds = (int)(_maxDurSpin.Value ?? 20);

        // Keep legacy mirrors aligned with active profile
        _workingPlan.PeriodCount = _activeProfile.Periods.Count;
        _workingPlan.ActiveWeekdays = (bool[])_activeProfile.ActiveWeekdays.Clone();
        _workingPlan.Periods = _activeProfile.Periods.Select(p => p.Clone()).ToList();

        _audio.VolumePercent = _workingPlan.VolumePercent;
        _bell.SetPlan(DeepClonePlan(_workingPlan), persist: true);

        _saveFeedbackLabel.Text = $"✓ Kaydedildi ({DateTime.Now:HH:mm:ss})";
        _saveFeedbackLabel.Foreground = new SolidColorBrush(Color.Parse("#16A34A"));
        UpdateLiveClock();
        return true;
    }

    private async void OnAutostartToggled()
    {
        if (_syncing) return;
        bool target = _chkAutostart.IsChecked ?? false;
        if (!AutostartManager.SetEnabled(target, out var err))
        {
            _syncing = true;
            _chkAutostart.IsChecked = !target;
            _syncing = false;
            if (TopLevel.GetTopLevel(this) is Window owner)
                await UiHelpers.ShowInfoAsync(owner, "Otomatik Başlatma Hatası", err);
        }
    }

    private void UpdateLiveClock()
    {
        var now = DateTime.Now;
        _liveClockLabel.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        _liveDateLabel.Text = now.ToString("dddd, d MMMM yyyy", TrCulture);

        if (!_bell.Plan.Active)
        {
            _activeProfileBadge.Text = "Zil Takibi Duraklatıldı (Devre Dışı)";
            _activeProfileBadge.Foreground = new SolidColorBrush(Color.Parse("#D97706"));
            _nextBellTitleLabel.Text = "Takip kapalı";
            _nextBellCountdownLabel.Text = "--:--:--";
            return;
        }

        var todayProf = _bell.ResolveProfileForDay(now);
        _activeProfileBadge.Text = todayProf is not null
            ? $"Bugün Aktif Profil: {todayProf.Name}"
            : "Bugün için aktif ders zili yok";
        _activeProfileBadge.Foreground = new SolidColorBrush(Color.Parse(todayProf is not null ? "#16A34A" : "#64748B"));

        var next = _bell.GetNextBell(now);
        if (next is null)
        {
            _nextBellTitleLabel.Text = "Planlı zil bulunamadı";
            _nextBellCountdownLabel.Text = "--:--:--";
        }
        else
        {
            var dayTag = next.TriggerAt.Date == now.Date ? "Bugün" : next.TriggerAt.ToString("ddd", TrCulture);
            _nextBellTitleLabel.Text = $"{next.Title} ({next.KindLabel}) • {dayTag} {next.TriggerAt:HH:mm}";
            int totalHours = (int)Math.Floor(next.Remaining.TotalHours);
            _nextBellCountdownLabel.Text = $"{totalHours:D2}:{next.Remaining.Minutes:D2}:{next.Remaining.Seconds:D2}";
        }
    }

    private static BellPlan DeepClonePlan(BellPlan src) => new()
    {
        Active = src.Active,
        PeriodCount = src.PeriodCount,
        ActiveWeekdays = src.ActiveWeekdays is { Length: 7 } ? (bool[])src.ActiveWeekdays.Clone() : new bool[7],
        EntryAudioPath = src.EntryAudioPath,
        TeacherAudioPath = src.TeacherAudioPath,
        ExitAudioPath = src.ExitAudioPath,
        VolumePercent = src.VolumePercent,
        MaxBellDurationSeconds = src.MaxBellDurationSeconds,
        AutoSwitchProfileByWeekday = src.AutoSwitchProfileByWeekday,
        ActiveProfileId = src.ActiveProfileId,
        Periods = src.Periods.Select(p => p.Clone()).ToList(),
        Profiles = src.Profiles.Select(pr => new BellProfile
        {
            Id = pr.Id,
            Name = pr.Name,
            ActiveWeekdays = pr.ActiveWeekdays is { Length: 7 } ? (bool[])pr.ActiveWeekdays.Clone() : new bool[7],
            UseTeacherBell = pr.UseTeacherBell,
            TeacherBellOffsetMinutes = pr.TeacherBellOffsetMinutes,
            FirstLessonStart = pr.FirstLessonStart,
            LessonDurationMinutes = pr.LessonDurationMinutes,
            BreakDurationMinutes = pr.BreakDurationMinutes,
            LunchAfterPeriod = pr.LunchAfterPeriod,
            LunchDurationMinutes = pr.LunchDurationMinutes,
            Periods = pr.Periods.Select(p => p.Clone()).ToList()
        }).ToList(),
        SpecialBells = src.SpecialBells.Select(sb => new ScheduledSpecialBell
        {
            Id = sb.Id,
            Title = sb.Title,
            Time = sb.Time,
            ActiveWeekdays = sb.ActiveWeekdays is { Length: 7 } ? (bool[])sb.ActiveWeekdays.Clone() : new bool[7],
            AudioPath = sb.AudioPath,
            Enabled = sb.Enabled
        }).ToList()
    };
}
