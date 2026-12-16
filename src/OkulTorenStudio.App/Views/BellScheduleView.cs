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

public class BellScheduleView : UserControl, IDisposable
{
    private static readonly string[] DayShorts = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private readonly AudioEngine _audio;
    private readonly BellScheduleEngine _bell;
    private readonly DispatcherTimer _clockTimer;
    private BellPlan _plan = new();
    private string _selectedProfileId = string.Empty;
    private string _timelineTrackKey = string.Empty;
    private ColumnDefinition? _needleLeftCol;
    private ColumnDefinition? _needleRightCol;
    private bool _suppressUiEvents;
    private bool _disposed;

    // Hero controls
    private readonly TextBlock _clockText = new() { FontSize = 28, FontWeight = FontWeight.ExtraBold };
    private readonly TextBlock _dateProfileText = new() { FontSize = 11.5 };
    private readonly ToggleSwitch _activeSwitch = new() { OnContent = "Otomatik Zil AKTİF", OffContent = "Otomatik Zil KAPALI" };
    private readonly TextBlock _nextTitleText = new() { FontSize = 14, FontWeight = FontWeight.Bold };
    private readonly TextBlock _nextSubText = new() { FontSize = 11.5 };
    private readonly TextBlock _countdownText = new() { FontSize = 22, FontWeight = FontWeight.ExtraBold };
    private readonly Slider _volumeSlider = new() { Minimum = 5, Maximum = 100, Width = 115 };
    private readonly TextBlock _volumeLabel = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, MinWidth = 40 };
    private readonly NumericUpDown _maxDurUpDown = new() { Minimum = 5, Maximum = 180, Increment = 5, Width = 120, FormatString = "0 sn" };
    private readonly TextBlock _audioStatusText = new() { FontSize = 12 };
    private readonly Grid _timelineTrack = new() { Height = 22 };
    private readonly Grid _timelineNeedleGrid = new() { Height = 26, IsHitTestVisible = false };
    private readonly TextBlock _timelineSpanLabel = new() { FontSize = 11 };

    // Tab 1: Daily periods
    private readonly ComboBox _dailyProfileCombo = new() { MinWidth = 185 };
    private readonly StackPanel _periodsPanel = new() { Spacing = 6 };
    private readonly TextBlock _dailySummaryLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };

    // Tab 2: Profiles & Wizard
    private readonly ListBox _profileListBox = new() { MinHeight = 0, ClipToBounds = true };
    private readonly CheckBox _autoSwitchCheck = new() { Content = "Haftanın gününe göre aktif profili otomatik seç" };
    private readonly TextBox _profileNameBox = new() { Watermark = "Profil Adı" };
    private readonly ToggleButton[] _profileDayChips = new ToggleButton[7];
    private readonly CheckBox _useTeacherBellCheck = new() { Content = "Öğretmen Zili (öğrenciden önce/sonra)" };
    private readonly NumericUpDown _teacherOffsetUpDown = new() { Minimum = 1, Maximum = 15, Width = 108, FormatString = "0" };
    private readonly TextBox _wizStartBox = new() { Text = "08:30", Width = 84 };
    private readonly NumericUpDown _wizCountUpDown = new() { Minimum = 1, Maximum = 16, Value = 8, Width = 108, FormatString = "0" };
    private readonly NumericUpDown _wizLessonMinUpDown = new() { Minimum = 10, Maximum = 120, Value = 40, Width = 108, FormatString = "0" };
    private readonly NumericUpDown _wizBreakMinUpDown = new() { Minimum = 1, Maximum = 60, Value = 10, Width = 108, FormatString = "0" };
    private readonly NumericUpDown _wizLunchAfterUpDown = new() { Minimum = 0, Maximum = 12, Value = 4, Width = 108, FormatString = "0" };
    private readonly NumericUpDown _wizLunchMinUpDown = new() { Minimum = 10, Maximum = 180, Value = 45, Width = 108, FormatString = "0" };

    // Tab 3: Sounds & Special bells
    private readonly StackPanel _soundAssignHost = new() { Spacing = 10 };
    private readonly StackPanel _specialBellsHost = new() { Spacing = 8 };

    public BellScheduleView(AudioEngine audio, BellScheduleEngine bell)
    {
        _audio = audio;
        _bell = bell;

        var root = new Grid
        {
            Margin = new Thickness(14, 6, 14, 10),
            RowDefinitions = new RowDefinitions("Auto,*")
        };

        var heroCard = BuildHeroCard();
        Grid.SetRow(heroCard, 0);
        root.Children.Add(heroCard);

        var tabs = new TabControl { Margin = new Thickness(0, 6, 0, 0) };
        tabs.Items.Add(new TabItem { Header = "📅 Günlük Ders Saatleri", Content = BuildDailyPeriodsTab() });
        tabs.Items.Add(new TabItem { Header = "🗓 Haftalık Profiller & Sihirbaz", Content = BuildProfilesWizardTab() });
        tabs.Items.Add(new TabItem { Header = "🔊 Sesler & Özel Anonslar", Content = BuildSoundsAndSpecialTab() });
        Grid.SetRow(tabs, 1);
        root.Children.Add(tabs);

        Content = root;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) =>
        {
            if (IsEffectivelyVisible)
                UpdateLiveClockAndTimeline();
        };
        AttachedToVisualTree += (_, _) =>
        {
            _audio.StatusChanged -= OnAudioStatusChanged;
            _audio.StatusChanged += OnAudioStatusChanged;
            if (!_clockTimer.IsEnabled) _clockTimer.Start();
            UpdateLiveClockAndTimeline();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _clockTimer.Stop();
            _audio.StatusChanged -= OnAudioStatusChanged;
        };

        ReloadFromEngine();
    }

    public void ReloadFromEngine()
    {
        _plan = ClonePlan(_bell.Plan);
        _plan.EnsureInitializedWithDefaults();
        if (string.IsNullOrWhiteSpace(_selectedProfileId) || _plan.Profiles.All(p => p.Id != _selectedProfileId))
        {
            _selectedProfileId = _plan.ActiveProfileId;
        }

        _suppressUiEvents = true;
        _activeSwitch.IsChecked = _plan.Active;
        _volumeSlider.Value = Math.Clamp(_plan.VolumePercent, 5, 100);
        _volumeLabel.Text = $"%{_plan.VolumePercent}";
        _maxDurUpDown.Value = Math.Clamp(_plan.MaxBellDurationSeconds, 5, 180);
        _autoSwitchCheck.IsChecked = _plan.AutoSwitchProfileByWeekday;
        _suppressUiEvents = false;

        RefreshProfileSelectors();
        LoadSelectedProfileToUi();
        RebuildSoundAssignments();
        RebuildSpecialBells();
        UpdateLiveClockAndTimeline();
    }

    public void AssignAudioFromExternal(string audioPath, string slotKind)
    {
        if (string.IsNullOrWhiteSpace(audioPath) || !File.Exists(audioPath)) return;

        var fullSrc = Path.GetFullPath(audioPath);
        var soundsDir = AppStoragePaths.GetSoundsDirectory();
        var dataDir = Path.GetFullPath(AppStoragePaths.GetDataDirectory());
        string targetPath;

        if (fullSrc.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase))
        {
            targetPath = AppStoragePaths.ToPortablePath(fullSrc);
        }
        else
        {
            var dest = Path.Combine(soundsDir, Path.GetFileName(fullSrc));
            if (!string.Equals(fullSrc, dest, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(fullSrc, dest, overwrite: true);
            }
            targetPath = AppStoragePaths.ToPortablePath(dest);
        }

        string kind = (slotKind ?? "entry").Trim().ToLowerInvariant();
        if (kind.Contains("special") || kind.Contains("özel") || kind.Contains("ozel") || kind.Contains("duyuru"))
        {
            _plan.SpecialBells.Add(new ScheduledSpecialBell
            {
                Title = Path.GetFileNameWithoutExtension(fullSrc),
                Time = DateTime.Now.AddMinutes(5).ToString("HH:mm"),
                AudioPath = targetPath,
                Enabled = true
            });
            SavePlanToEngine(showPopup: false);
            RebuildSpecialBells();
            return;
        }
        if (kind.Contains("teacher") || kind.Contains("öğretmen") || kind.Contains("ogretmen"))
            _plan.TeacherAudioPath = targetPath;
        else if (kind.Contains("exit") || kind.Contains("çıkış") || kind.Contains("cikis"))
            _plan.ExitAudioPath = targetPath;
        else
            _plan.EntryAudioPath = targetPath;

        SavePlanToEngine(showPopup: false);
        RebuildSoundAssignments();
    }

    // ─── Hero Card & Timeline ───

    private Border BuildHeroCard()
    {
        _activeSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _plan.Active = _activeSwitch.IsChecked == true;
            SavePlanToEngine(showPopup: false);
            UpdateLiveClockAndTimeline();
        };

        _volumeSlider.PropertyChanged += (_, e) =>
        {
            if (_suppressUiEvents || e.Property != RangeBase.ValueProperty) return;
            int v = (int)Math.Round(_volumeSlider.Value);
            _plan.VolumePercent = v;
            _volumeLabel.Text = $"%{v}";
            _audio.VolumePercent = v;
        };

        _maxDurUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressUiEvents || !_maxDurUpDown.Value.HasValue) return;
            _plan.MaxBellDurationSeconds = (int)_maxDurUpDown.Value.Value;
        };

        var leftClock = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                _clockText,
                _dateProfileText,
                _activeSwitch
            }
        };

        var nextBox = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 8),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(10, 0),
            ClipToBounds = true,
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,12,Auto"),
                Children =
                {
                    new StackPanel
                    {
                        Spacing = 2,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock { Text = "SIRADAKİ ZİL", FontSize = 10, FontWeight = FontWeight.Bold, Classes = { "muted" } },
                            _nextTitleText.Also(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.FontSize = 14; }),
                            _nextSubText.Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis)
                        }
                    }.Also(sp => Grid.SetColumn(sp, 0)),
                    new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children =
                        {
                            new TextBlock { Text = "KALAN SÜRE", FontSize = 10, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Right, Classes = { "muted" } },
                            _countdownText.Also(t => t.FontSize = 22)
                        }
                    }.Also(sp => Grid.SetColumn(sp, 2))
                }
            }
        };
        nextBox.Bind(Border.BackgroundProperty, this.GetResourceObservable("AccentSoftBrush"));
        nextBox.Bind(Border.BorderBrushProperty, this.GetResourceObservable("SelectedItemBorderBrush"));
        _countdownText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("AccentBrush"));

        var rightControls = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "Ses:", VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } },
                        _volumeSlider,
                        _volumeLabel,
                        new TextBlock { Text = "Maks:", VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } },
                        _maxDurUpDown
                    }
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children =
                    {
                        UiHelpers.MakeButton("⏹ Sesi Sustur", "danger", () => _audio.StopAll()),
                        UiHelpers.MakeButton("💾 Değişiklikleri Kaydet", "primary", () => SavePlanToEngine(showPopup: true))
                    }
                }
            }
        };

        var heroTop = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(leftClock, 0);
        Grid.SetColumn(nextBox, 1);
        Grid.SetColumn(rightControls, 2);
        heroTop.Children.Add(leftClock);
        heroTop.Children.Add(nextBox);
        heroTop.Children.Add(rightControls);

        var timelineHeader = new DockPanel
        {
            Margin = new Thickness(0, 10, 0, 4),
            Children =
            {
                _timelineSpanLabel.Also(tb => { tb.Classes.Add("muted"); DockPanel.SetDock(tb, Dock.Right); }),
                new TextBlock { Text = "Günlük Zaman Çizelgesi", FontSize = 12, FontWeight = FontWeight.SemiBold }
            }
        };

        var timelineShell = new Border
        {
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                Children = { _timelineTrack, _timelineNeedleGrid }
            }
        };
        timelineShell.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));
        timelineShell.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        return UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 2,
            Children = { heroTop, timelineHeader, timelineShell }
        });
    }

    // ─── Tab 1: Daily Periods ───

    private Control BuildDailyPeriodsTab()
    {
        _dailyProfileCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_dailyProfileCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string id)
            {
                _selectedProfileId = id;
                LoadSelectedProfileToUi();
                UpdateLiveClockAndTimeline();
            }
        };

        var shiftToolbar = new Border
        {
            Classes = { "toolbar" },
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Düzenlenen Profil:", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    _dailyProfileCombo,
                    _dailySummaryLabel),
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeButton("−5 dk Kaydır", null, () => ShiftAllPeriods(-5)),
                    UiHelpers.MakeButton("+5 dk Kaydır", null, () => ShiftAllPeriods(5)),
                    UiHelpers.MakeButton("+10 dk Kaydır", null, () => ShiftAllPeriods(10)),
                    UiHelpers.MakeButton("+ Ders Ekle", "primary", AddNewPeriod),
                    UiHelpers.MakeButton("Tümünü Aç", null, () => SetAllPeriodsEnabled(true)),
                    UiHelpers.MakeButton("Tümünü Kapat", null, () => SetAllPeriodsEnabled(false))))
        };

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            Content = _periodsPanel
        };

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(shiftToolbar, 0);
        Grid.SetRow(scroll, 1);
        grid.Children.Add(shiftToolbar);
        grid.Children.Add(scroll);
        return grid;
    }

    private void RebuildPeriodsList()
    {
        _periodsPanel.Children.Clear();
        var prof = SelectedProfile;
        if (prof is null) return;

        int enabledCount = prof.Periods.Count(p => p.Enabled);
        string firstStart = prof.Periods.FirstOrDefault()?.EntryTime ?? "--:--";
        string lastEnd = prof.Periods.LastOrDefault()?.ExitTime ?? "--:--";
        _dailySummaryLabel.Text = $"{enabledCount}/{prof.Periods.Count} ders aktif  •  {firstStart} – {lastEnd}";

        for (int i = 0; i < prof.Periods.Count; i++)
        {
            var period = prof.Periods[i];
            int idx = i;

            var enabledCb = new CheckBox { IsChecked = period.Enabled, VerticalAlignment = VerticalAlignment.Center };
            enabledCb.IsCheckedChanged += (_, _) =>
            {
                if (_suppressUiEvents) return;
                period.Enabled = enabledCb.IsChecked == true;
                RebuildTimelineBar();
                UpdateLiveClockAndTimeline();
            };

            var titleTb = new TextBox { Text = period.Title, Width = 152, Watermark = "Ders Adı" };
            titleTb.LostFocus += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(titleTb.Text)) period.Title = titleTb.Text.Trim();
            };

            var entryTb = new TextBox { Text = period.EntryTime, Width = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            var teacherTb = new TextBox { Text = period.TeacherEntryTime, Width = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = prof.UseTeacherBell };
            var exitTb = new TextBox { Text = period.ExitTime, Width = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            var durBadge = MakeDurationChip(period);

            void SyncTimes()
            {
                if (BellTimeHelper.TryNormalizeHHmm(entryTb.Text, out var ne, out _))
                {
                    period.EntryTime = ne;
                    entryTb.Text = ne;
                }
                if (BellTimeHelper.TryNormalizeHHmm(teacherTb.Text, out var nt, out _))
                {
                    period.TeacherEntryTime = nt;
                    teacherTb.Text = nt;
                }
                if (BellTimeHelper.TryNormalizeHHmm(exitTb.Text, out var nx, out _))
                {
                    period.ExitTime = nx;
                    exitTb.Text = nx;
                }
                RebuildPeriodsList();
                UpdateLiveClockAndTimeline();
            }

            entryTb.LostFocus += (_, _) => SyncTimes();
            teacherTb.LostFocus += (_, _) => SyncTimes();
            exitTb.LostFocus += (_, _) => SyncTimes();

            var delBtn = UiHelpers.MakeButton("Sil", "ghost", () =>
            {
                prof.Periods.RemoveAt(idx);
                for (int n = 0; n < prof.Periods.Count; n++) prof.Periods[n].Number = n + 1;
                RebuildPeriodsList();
                UpdateLiveClockAndTimeline();
            });
            delBtn.Foreground = new SolidColorBrush(Color.Parse("#DC2626"));

            var row = UiHelpers.MakeWrapRow(8, 4,
                enabledCb,
                new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
                    Child = new TextBlock { Text = $"{period.Number}", Foreground = Brushes.White, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                },
                titleTb,
                new TextBlock { Text = "Öğrenci:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                entryTb,
                new TextBlock { Text = "Öğretmen:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, IsVisible = prof.UseTeacherBell },
                teacherTb.Also(tb => tb.IsVisible = prof.UseTeacherBell),
                new TextBlock { Text = "Çıkış:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                exitTb,
                durBadge,
                delBtn);

            var rowCard = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(12, 8),
                Child = row
            };
            _periodsPanel.Children.Add(rowCard);

            // Show break chip between consecutive periods
            if (i < prof.Periods.Count - 1 &&
                BellTimeHelper.TryNormalizeHHmm(period.ExitTime, out _, out var curEnd) &&
                BellTimeHelper.TryNormalizeHHmm(prof.Periods[i + 1].EntryTime, out _, out var nextStart) &&
                nextStart > curEnd)
            {
                int gapMin = (int)Math.Round((nextStart - curEnd).TotalMinutes);
                bool isLunch = gapMin >= 25;
                var gapChip = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(42, 0, 0, 0),
                    Padding = new Thickness(10, 3),
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(Color.Parse(isLunch ? "#FEF3C7" : "#F1F5F9")),
                    Child = new TextBlock
                    {
                        Text = isLunch ? $"🍽 Öğle Arası • {gapMin} dk ({period.ExitTime} – {prof.Periods[i + 1].EntryTime})"
                                       : $"☕ Teneffüs • {gapMin} dk",
                        FontSize = 11,
                        FontWeight = isLunch ? FontWeight.SemiBold : FontWeight.Normal,
                        Foreground = new SolidColorBrush(Color.Parse(isLunch ? "#92400E" : "#475569"))
                    }
                };
                _periodsPanel.Children.Add(gapChip);
            }
        }
    }

    private Border MakeDurationChip(BellPeriod p)
    {
        string text = "-- dk";
        if (BellTimeHelper.TryNormalizeHHmm(p.EntryTime, out _, out var t1) &&
            BellTimeHelper.TryNormalizeHHmm(p.ExitTime, out _, out var t2) &&
            t2 > t1)
        {
            text = $"{(int)Math.Round((t2 - t1).TotalMinutes)} dk";
        }
        var b = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4),
            Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeight.SemiBold }
        };
        b.Bind(Border.BackgroundProperty, this.GetResourceObservable("AccentSoftBrush"));
        return b;
    }

    // ─── Tab 2: Weekly Profiles & Fast Schedule Wizard ───

    private Control BuildProfilesWizardTab()
    {
        _autoSwitchCheck.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _plan.AutoSwitchProfileByWeekday = _autoSwitchCheck.IsChecked == true;
        };

        _profileListBox.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_profileListBox.SelectedItem is ListBoxItem li && li.Tag is string id)
            {
                _selectedProfileId = id;
                LoadSelectedProfileToUi();
                UpdateLiveClockAndTimeline();
            }
        };

        var leftHeader = new TextBlock { Text = "Haftalık Zil Profilleri", Classes = { "sectionTitle" }, Margin = new Thickness(0, 0, 0, 6) };
        var leftBtns = new UniformGrid { Columns = 2 };
        var bNewP = UiHelpers.MakeButton("+ Yeni Profil", "primary", AddNewProfile);
        bNewP.Margin = new Thickness(0, 0, 3, 0);
        var bDelP = UiHelpers.MakeButton("Sil", "danger", DeleteSelectedProfile);
        bDelP.Margin = new Thickness(3, 0, 0, 0);
        leftBtns.Children.Add(bNewP);
        leftBtns.Children.Add(bDelP);

        var leftFooter = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { _autoSwitchCheck, leftBtns }
        };

        var leftLayout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetRow(leftHeader, 0);
        Grid.SetRow(_profileListBox, 1);
        Grid.SetRow(leftFooter, 2);
        leftLayout.Children.Add(leftHeader);
        leftLayout.Children.Add(_profileListBox);
        leftLayout.Children.Add(leftFooter);

        var leftCol = UiHelpers.CreateCard(leftLayout, 12);

        // Right card: Active profile days + teacher bell + Fast Wizard
        var daysPanel = UiHelpers.MakeWrapRow(6, 4);
        for (int d = 0; d < 7; d++)
        {
            int dayIdx = d;
            var chip = new ToggleButton { Content = DayShorts[d], Padding = new Thickness(12, 6), Margin = new Thickness(0, 0, 6, 4) };
            chip.IsCheckedChanged += (_, _) =>
            {
                if (_suppressUiEvents || SelectedProfile is not { } prof) return;
                if (dayIdx < prof.ActiveWeekdays.Length) prof.ActiveWeekdays[dayIdx] = chip.IsChecked == true;
                RefreshProfileSelectors();
                UpdateLiveClockAndTimeline();
            };
            _profileDayChips[d] = chip;
            daysPanel.Children.Add(chip);
        }

        _profileNameBox.LostFocus += (_, _) =>
        {
            if (SelectedProfile is { } prof && !string.IsNullOrWhiteSpace(_profileNameBox.Text))
            {
                prof.Name = _profileNameBox.Text.Trim();
                RefreshProfileSelectors();
            }
        };

        _useTeacherBellCheck.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || SelectedProfile is not { } prof) return;
            prof.UseTeacherBell = _useTeacherBellCheck.IsChecked == true;
            _teacherOffsetUpDown.IsEnabled = prof.UseTeacherBell;
            RebuildPeriodsList();
            UpdateLiveClockAndTimeline();
        };

        _teacherOffsetUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressUiEvents || SelectedProfile is not { } prof || !_teacherOffsetUpDown.Value.HasValue) return;
            prof.TeacherBellOffsetMinutes = (int)_teacherOffsetUpDown.Value.Value;
        };

        StackPanel MakeWizField(string lbl, Control input) => new()
        {
            Spacing = 3,
            Margin = new Thickness(0, 0, 12, 6),
            Children =
            {
                new TextBlock { Text = lbl, Classes = { "muted" }, FontSize = 11.5 },
                input
            }
        };

        var wizGrid = UiHelpers.MakeWrapRow(4, 4,
            MakeWizField("İlk Ders (SS:dd)", _wizStartBox),
            MakeWizField("Ders Sayısı", _wizCountUpDown),
            MakeWizField("Ders Süresi (dk)", _wizLessonMinUpDown),
            MakeWizField("Teneffüs (dk)", _wizBreakMinUpDown),
            MakeWizField("Öğle Arası (Ders)", _wizLunchAfterUpDown),
            MakeWizField("Öğle Süresi (dk)", _wizLunchMinUpDown));

        var runWizBtn = UiHelpers.MakeButton("⚡ Saatleri Otomatik Hesapla ve Oluştur", "primary", RunWizardForProfile);
        var presetsRow = UiHelpers.MakeWrapRow(6, 4,
            new TextBlock { Text = "Hızlı Hazır Şablon:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
            UiHelpers.MakeButton("Normal 8 Ders", null, () => LoadPresetIntoSelectedProfile(BellProfile.CreateNormalDay(8))),
            UiHelpers.MakeButton("Cuma (75 dk Öğle)", null, () => LoadPresetIntoSelectedProfile(BellProfile.CreateFridaySchedule(8))),
            UiHelpers.MakeButton("Sınav Günü (4 Oturum)", null, () => LoadPresetIntoSelectedProfile(BellProfile.CreateExamDay(4))),
            UiHelpers.MakeButton("İkili Öğretim (Sabah+Öğle)", null, () => LoadPresetIntoSelectedProfile(BellProfile.CreateDoubleShift())));

        var rightCol = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Profil Ayarları ve Aktif Günler", Classes = { "sectionTitle" } },
                            new DockPanel
                            {
                                Children =
                                {
                                    new TextBlock { Text = "Profil Adı:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) },
                                    _profileNameBox
                                }
                            },
                            new TextBlock { Text = "Uygulandığı Günler:", Classes = { "muted" } },
                            daysPanel,
                            UiHelpers.MakeWrapRow(8, 4,
                                _useTeacherBellCheck,
                                new TextBlock { Text = "Gecikme/Fark (dk):", VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } },
                                _teacherOffsetUpDown)
                        }
                    }),
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "⚡ Hızlı Saat Sihirbazı", Classes = { "sectionTitle" } },
                            new TextBlock { Text = "Başlangıç saatini ve süreleri girin; tüm giriş, öğretmen ve çıkış zilleri otomatik hesaplansın.", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap },
                            wizGrid,
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { runWizBtn } },
                            presetsRow
                        }
                    })
                }
            }
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("274,12,*") };
        Grid.SetColumn(leftCol, 0);
        Grid.SetColumn(rightCol, 2);
        grid.Children.Add(leftCol);
        grid.Children.Add(rightCol);
        return grid;
    }

    // ─── Tab 3: Sound Pads & Special Bells ───

    private Control BuildSoundsAndSpecialTab()
    {
        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds();

        var padGrid = new UniformGrid { Columns = 4 };
        Button MakePad(string emoji, string title, string sub, string hex, Func<string> pathResolver)
        {
            var b = new Button
            {
                Margin = new Thickness(4),
                Padding = new Thickness(12, 14),
                Background = new SolidColorBrush(Color.Parse(hex)),
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = emoji, FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = title, FontWeight = FontWeight.Bold, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = sub, FontSize = 11, Opacity = 0.88, HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            b.Click += (_, _) => _audio.PlayFile(pathResolver(), title, _plan.VolumePercent, _plan.MaxBellDurationSeconds);
            return b;
        }

        padGrid.Children.Add(MakePad("🔔", "Öğrenci Giriş", "Canlı Zil Çal", "#2563EB", () => _plan.EntryAudioPath));
        padGrid.Children.Add(MakePad("👩‍🏫", "Öğretmen Zili", "Öğretmen Girişi", "#0284C7", () => string.IsNullOrWhiteSpace(_plan.TeacherAudioPath) ? _plan.EntryAudioPath : _plan.TeacherAudioPath));
        padGrid.Children.Add(MakePad("🚶", "Teneffüs / Çıkış", "Ders Bitiş Zili", "#16A34A", () => _plan.ExitAudioPath));
        padGrid.Children.Add(MakePad("🎺", "Tören Sinyali", "Duyuru / Çağrı", "#D97706", () => sounds.Count > 3 ? sounds[3].RelativePath : _plan.EntryAudioPath));

        var padCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new DockPanel
                {
                    Children =
                    {
                        _audioStatusText.Also(t => { t.Classes.Add("muted"); t.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(t, Dock.Right); }),
                        new TextBlock { Text = "Canlı Hızlı Çalma Pad'i (Manuel Tetikleme)", Classes = { "sectionTitle" } }
                    }
                },
                padGrid
            }
        });

        var specialCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new DockPanel
                {
                    Children =
                    {
                        UiHelpers.MakeButton("+ Özel Zil / Marş Ekle", "primary", AddSpecialBell).Also(b => DockPanel.SetDock(b, Dock.Right)),
                        new TextBlock { Text = "Özel Ziller, İstiklal Marşı & Sabit Anonslar", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                _specialBellsHost
            }
        });

        return new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    padCard,
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Otomatik Zil Ses Dosyaları", Classes = { "sectionTitle" } },
                            _soundAssignHost
                        }
                    }),
                    specialCard
                }
            }
        };
    }

    private void RebuildSoundAssignments()
    {
        _soundAssignHost.Children.Clear();
        var builtIns = BellSoundSynthesizer.EnsureBuiltInSounds();

        void AddSlotRow(string label, Func<string> getter, Action<string> setter)
        {
            var initialPath = getter();
            var curText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(initialPath) ? "(Atanmadı)" : Path.GetFileName(initialPath),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 220,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var builtInCombo = new ComboBox { PlaceholderText = "Dahili Ses Seç...", Width = 230 };
            foreach (var s in builtIns)
            {
                builtInCombo.Items.Add(new ComboBoxItem { Content = s.DisplayName, Tag = s.RelativePath });
            }
            builtInCombo.SelectionChanged += (_, _) =>
            {
                if (builtInCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string rp)
                {
                    setter(rp);
                    curText.Text = Path.GetFileName(rp);
                }
            };

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = label, Width = 140, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium },
                    curText,
                    builtInCombo,
                    UiHelpers.MakeButton("Dosya Seç...", null, () => _ = PickCustomAudioAsync(setter, curText)),
                    UiHelpers.MakeButton("▶ Dinle", "success", () => _audio.PlayFile(getter(), label, _plan.VolumePercent, 10))
                }
            };
            _soundAssignHost.Children.Add(row);
        }

        AddSlotRow("Öğrenci Giriş:", () => _plan.EntryAudioPath, p => _plan.EntryAudioPath = p);
        AddSlotRow("Öğretmen Giriş:", () => _plan.TeacherAudioPath, p => _plan.TeacherAudioPath = p);
        AddSlotRow("Teneffüs / Çıkış:", () => _plan.ExitAudioPath, p => _plan.ExitAudioPath = p);
    }

    private void RebuildSpecialBells()
    {
        _specialBellsHost.Children.Clear();
        if (_plan.SpecialBells.Count == 0)
        {
            _specialBellsHost.Children.Add(new TextBlock { Text = "Henüz özel zil / İstiklal Marşı eklenmedi.", Classes = { "muted" } });
            return;
        }

        for (int i = 0; i < _plan.SpecialBells.Count; i++)
        {
            var sb = _plan.SpecialBells[i];
            int idx = i;

            var cb = new CheckBox { IsChecked = sb.Enabled, VerticalAlignment = VerticalAlignment.Center };
            cb.IsCheckedChanged += (_, _) => sb.Enabled = cb.IsChecked == true;

            var titleTb = new TextBox { Text = sb.Title, Width = 180 };
            titleTb.LostFocus += (_, _) => sb.Title = titleTb.Text?.Trim() ?? sb.Title;

            var timeTb = new TextBox { Text = sb.Time, Width = 78, HorizontalContentAlignment = HorizontalAlignment.Center };
            timeTb.LostFocus += (_, _) =>
            {
                if (BellTimeHelper.TryNormalizeHHmm(timeTb.Text, out var norm, out _))
                {
                    sb.Time = norm;
                    timeTb.Text = norm;
                    UpdateLiveClockAndTimeline();
                }
            };

            var daysRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
            for (int d = 0; d < 7; d++)
            {
                int dayIdx = d;
                var tb = new ToggleButton
                {
                    Content = DayShorts[d][..2],
                    Padding = new Thickness(6, 4),
                    FontSize = 11,
                    IsChecked = dayIdx < sb.ActiveWeekdays.Length && sb.ActiveWeekdays[dayIdx]
                };
                tb.IsCheckedChanged += (_, _) =>
                {
                    if (dayIdx < sb.ActiveWeekdays.Length) sb.ActiveWeekdays[dayIdx] = tb.IsChecked == true;
                    UpdateLiveClockAndTimeline();
                };
                daysRow.Children.Add(tb);
            }

            var audioName = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(sb.AudioPath) ? "(Ses yok)" : Path.GetFileName(sb.AudioPath),
                Classes = { "muted" },
                VerticalAlignment = VerticalAlignment.Center,
                Width = 130,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var row = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(10, 8),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        cb,
                        titleTb,
                        timeTb,
                        daysRow,
                        audioName,
                        UiHelpers.MakeButton("Ses Seç", null, () => _ = PickCustomAudioAsync(p => sb.AudioPath = p, audioName)),
                        UiHelpers.MakeButton("▶", "success", () => _audio.PlayFile(sb.AudioPath, sb.Title, _plan.VolumePercent, _plan.MaxBellDurationSeconds)),
                        UiHelpers.MakeButton("Sil", "danger", () => { _plan.SpecialBells.RemoveAt(idx); RebuildSpecialBells(); UpdateLiveClockAndTimeline(); })
                    }
                }
            };
            _specialBellsHost.Children.Add(row);
        }
    }

    // ─── Clock, Countdown & Live Proportional Daily Timeline ───

    private void UpdateLiveClockAndTimeline()
    {
        var now = DateTime.Now;
        _clockText.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

        var activeForToday = _bell.ResolveProfileForDay(now);
        string activeName = activeForToday?.Name ?? SelectedProfile?.Name ?? "Varsayılan";
        _dateProfileText.Text = $"{now.ToString("dd MMMM yyyy dddd", TrCulture)}  •  Aktif Profil: {activeName}";

        var next = _bell.GetNextBell(now);
        if (!_plan.Active || next is null)
        {
            _nextTitleText.Text = _plan.Active ? "Yaklaşan zil bulunamadı" : "Zil Sistemi Beklemede (Kapalı)";
            _nextSubText.Text = _plan.Active ? "Aktif gün veya ders saati ekleyin" : "Başlatmak için üstteki anahtarı açın";
            _countdownText.Text = "--:--:--";
        }
        else
        {
            _nextTitleText.Text = $"{next.Title} ({next.KindLabel})";
            _nextSubText.Text = $"{next.ProfileName} • Hedef Saat: {next.TriggerAt:HH:mm}";
            var rem = next.Remaining < TimeSpan.Zero ? TimeSpan.Zero : next.Remaining;
            _countdownText.Text = $"{(int)rem.TotalHours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";
        }

        RebuildTimelineBar(now);
    }

    private void RebuildTimelineBar(DateTime? nowOpt = null)
    {
        var now = nowOpt ?? DateTime.Now;
        var prof = SelectedProfile;

        if (prof is null || prof.Periods.Count == 0)
        {
            if (_timelineTrackKey != "EMPTY")
            {
                _timelineTrackKey = "EMPTY";
                _timelineTrack.Children.Clear();
                _timelineTrack.ColumnDefinitions.Clear();
            }
            _timelineNeedleGrid.IsVisible = false;
            _timelineSpanLabel.Text = "Ders saati tanımlı değil";
            return;
        }

        var blocks = new List<(TimeSpan Start, TimeSpan End, string Label)>();
        foreach (var p in prof.Periods.OrderBy(x => x.Number))
        {
            if (!p.Enabled) continue;
            if (BellTimeHelper.TryNormalizeHHmm(p.EntryTime, out _, out var s) &&
                BellTimeHelper.TryNormalizeHHmm(p.ExitTime, out _, out var e) &&
                e > s)
            {
                blocks.Add((s, e, $"{p.Number}"));
            }
        }
        if (blocks.Count == 0)
        {
            if (_timelineTrackKey != "NO_ACTIVE")
            {
                _timelineTrackKey = "NO_ACTIVE";
                _timelineTrack.Children.Clear();
                _timelineTrack.ColumnDefinitions.Clear();
            }
            _timelineNeedleGrid.IsVisible = false;
            _timelineSpanLabel.Text = "Aktif ders yok";
            return;
        }

        var minT = blocks.Min(b => b.Start);
        var maxT = blocks.Max(b => b.End);
        double totalMin = Math.Max(1.0, (maxT - minT).TotalMinutes);
        _timelineSpanLabel.Text = $"{minT:hh\\:mm} – {maxT:hh\\:mm}";

        int activeIdx = -1;
        var sigBuilder = new System.Text.StringBuilder(prof.Id.Length + blocks.Count * 16);
        sigBuilder.Append(prof.Id);
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            bool inside = now.TimeOfDay >= b.Start && now.TimeOfDay <= b.End;
            if (inside) activeIdx = i;
            sigBuilder.Append('|').Append(b.Label).Append(':').Append(b.Start.Ticks).Append('-').Append(b.End.Ticks);
        }
        sigBuilder.Append('#').Append(activeIdx);
        string trackKey = sigBuilder.ToString();

        if (!string.Equals(_timelineTrackKey, trackKey, StringComparison.Ordinal))
        {
            _timelineTrackKey = trackKey;
            _timelineTrack.Children.Clear();
            _timelineTrack.ColumnDefinitions.Clear();

            var cursor = minT;
            int col = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.Start > cursor)
                {
                    double gap = (b.Start - cursor).TotalMinutes;
                    bool isLunch = gap >= 25;
                    _timelineTrack.ColumnDefinitions.Add(new ColumnDefinition(gap, GridUnitType.Star));
                    var gBorder = new Border
                    {
                        Background = new SolidColorBrush(Color.Parse(isLunch ? "#FDE68A" : "#E2E8F0"))
                    };
                    ToolTip.SetTip(gBorder, isLunch ? $"Öğle Arası ({gap:0} dk)" : $"Teneffüs ({gap:0} dk)");
                    Grid.SetColumn(gBorder, col++);
                    _timelineTrack.Children.Add(gBorder);
                }

                double len = (b.End - b.Start).TotalMinutes;
                _timelineTrack.ColumnDefinitions.Add(new ColumnDefinition(len, GridUnitType.Star));
                bool isNowInside = i == activeIdx;
                var lBorder = new Border
                {
                    Background = new SolidColorBrush(Color.Parse(isNowInside ? "#16A34A" : "#2563EB")),
                    BorderBrush = Brushes.White,
                    BorderThickness = new Thickness(0.5, 0),
                    Child = new TextBlock
                    {
                        Text = b.Label,
                        Foreground = Brushes.White,
                        FontSize = 10.5,
                        FontWeight = FontWeight.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                ToolTip.SetTip(lBorder, $"{b.Label}. Ders: {b.Start:hh\\:mm} - {b.End:hh\\:mm}");
                Grid.SetColumn(lBorder, col++);
                _timelineTrack.Children.Add(lBorder);
                cursor = b.End;
            }
        }

        // Update current-time needle overlay in place
        if (now.TimeOfDay >= minT && now.TimeOfDay <= maxT)
        {
            double frac = Math.Clamp((now.TimeOfDay - minT).TotalMinutes / totalMin, 0.0, 1.0);
            if (_needleLeftCol is null || _needleRightCol is null || _timelineNeedleGrid.Children.Count == 0)
            {
                _timelineNeedleGrid.Children.Clear();
                _timelineNeedleGrid.ColumnDefinitions.Clear();
                _needleLeftCol = new ColumnDefinition(Math.Max(0.001, frac), GridUnitType.Star);
                _needleRightCol = new ColumnDefinition(Math.Max(0.001, 1.0 - frac), GridUnitType.Star);
                _timelineNeedleGrid.ColumnDefinitions.Add(_needleLeftCol);
                _timelineNeedleGrid.ColumnDefinitions.Add(new ColumnDefinition(2, GridUnitType.Pixel));
                _timelineNeedleGrid.ColumnDefinitions.Add(_needleRightCol);
                var needle = new Border { Background = new SolidColorBrush(Color.Parse("#EF4444")), Width = 2 };
                Grid.SetColumn(needle, 1);
                _timelineNeedleGrid.Children.Add(needle);
            }
            else
            {
                _needleLeftCol.Width = new GridLength(Math.Max(0.001, frac), GridUnitType.Star);
                _needleRightCol.Width = new GridLength(Math.Max(0.001, 1.0 - frac), GridUnitType.Star);
            }
            _timelineNeedleGrid.IsVisible = true;
        }
        else
        {
            _timelineNeedleGrid.IsVisible = false;
        }
    }

    // ─── Profile & Period Operations ───

    private BellProfile? SelectedProfile =>
        _plan.Profiles.FirstOrDefault(p => p.Id == _selectedProfileId) ?? _plan.Profiles.FirstOrDefault();

    private void RefreshProfileSelectors()
    {
        _suppressUiEvents = true;
        _dailyProfileCombo.Items.Clear();
        _profileListBox.Items.Clear();

        int selIdx = 0;
        for (int i = 0; i < _plan.Profiles.Count; i++)
        {
            var p = _plan.Profiles[i];
            if (p.Id == _selectedProfileId) selIdx = i;

            var activeDays = string.Join(",", Enumerable.Range(0, 7).Where(d => d < p.ActiveWeekdays.Length && p.ActiveWeekdays[d]).Select(d => DayShorts[d]));
            string subtitle = string.IsNullOrEmpty(activeDays) ? "Manuel Profil" : activeDays;

            _dailyProfileCombo.Items.Add(new ComboBoxItem { Content = $"{p.Name} ({subtitle})", Tag = p.Id });
            _profileListBox.Items.Add(new ListBoxItem
            {
                Tag = p.Id,
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = p.Name, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = $"{p.Periods.Count} ders • {subtitle}", FontSize = 11, Classes = { "muted" } }
                    }
                }
            });
        }

        if (_plan.Profiles.Count > 0)
        {
            _dailyProfileCombo.SelectedIndex = selIdx;
            _profileListBox.SelectedIndex = selIdx;
            _selectedProfileId = _plan.Profiles[selIdx].Id;
        }
        _suppressUiEvents = false;
    }

    private void LoadSelectedProfileToUi()
    {
        var prof = SelectedProfile;
        if (prof is null) return;

        _suppressUiEvents = true;
        _profileNameBox.Text = prof.Name;
        for (int d = 0; d < 7; d++)
        {
            _profileDayChips[d].IsChecked = d < prof.ActiveWeekdays.Length && prof.ActiveWeekdays[d];
        }
        _useTeacherBellCheck.IsChecked = prof.UseTeacherBell;
        _teacherOffsetUpDown.Value = Math.Clamp(prof.TeacherBellOffsetMinutes, 1, 15);
        _teacherOffsetUpDown.IsEnabled = prof.UseTeacherBell;

        _wizStartBox.Text = string.IsNullOrWhiteSpace(prof.FirstLessonStart) ? "08:30" : prof.FirstLessonStart;
        _wizCountUpDown.Value = Math.Clamp(prof.Periods.Count > 0 ? prof.Periods.Count : 8, 1, 16);
        _wizLessonMinUpDown.Value = Math.Clamp(prof.LessonDurationMinutes, 10, 120);
        _wizBreakMinUpDown.Value = Math.Clamp(prof.BreakDurationMinutes, 1, 60);
        _wizLunchAfterUpDown.Value = Math.Clamp(prof.LunchAfterPeriod, 0, 12);
        _wizLunchMinUpDown.Value = Math.Clamp(prof.LunchDurationMinutes, 10, 180);
        _suppressUiEvents = false;

        RebuildPeriodsList();
    }

    private void ShiftAllPeriods(int deltaMin)
    {
        if (SelectedProfile is not { } prof) return;
        foreach (var p in prof.Periods)
        {
            p.EntryTime = BellTimeHelper.AddMinutes(p.EntryTime, deltaMin);
            if (!string.IsNullOrWhiteSpace(p.TeacherEntryTime))
                p.TeacherEntryTime = BellTimeHelper.AddMinutes(p.TeacherEntryTime, deltaMin);
            p.ExitTime = BellTimeHelper.AddMinutes(p.ExitTime, deltaMin);
        }
        RebuildPeriodsList();
        UpdateLiveClockAndTimeline();
    }

    private void AddNewPeriod()
    {
        if (SelectedProfile is not { } prof) return;
        int nextNum = prof.Periods.Count + 1;
        string lastExit = prof.Periods.LastOrDefault()?.ExitTime ?? "08:30";
        string entry = BellTimeHelper.AddMinutes(lastExit, prof.Periods.Count == 0 ? 0 : Math.Max(1, prof.BreakDurationMinutes));
        string exit = BellTimeHelper.AddMinutes(entry, Math.Max(10, prof.LessonDurationMinutes));
        prof.Periods.Add(new BellPeriod
        {
            Number = nextNum,
            Title = $"{nextNum}. Ders",
            EntryTime = entry,
            TeacherEntryTime = BellTimeHelper.AddMinutes(entry, Math.Max(1, prof.TeacherBellOffsetMinutes)),
            ExitTime = exit,
            Enabled = true
        });
        RebuildPeriodsList();
        UpdateLiveClockAndTimeline();
    }

    private void SetAllPeriodsEnabled(bool enabled)
    {
        if (SelectedProfile is not { } prof) return;
        foreach (var p in prof.Periods) p.Enabled = enabled;
        RebuildPeriodsList();
        UpdateLiveClockAndTimeline();
    }

    private void AddNewProfile()
    {
        var np = BellProfile.CreateNormalDay(8);
        np.Id = "prof_" + Guid.NewGuid().ToString("N")[..6];
        np.Name = $"Özel Profil {_plan.Profiles.Count + 1}";
        np.ActiveWeekdays = new bool[7];
        _plan.Profiles.Add(np);
        _selectedProfileId = np.Id;
        RefreshProfileSelectors();
        LoadSelectedProfileToUi();
    }

    private void DeleteSelectedProfile()
    {
        if (_plan.Profiles.Count <= 1 || SelectedProfile is not { } prof) return;
        _plan.Profiles.Remove(prof);
        _selectedProfileId = _plan.Profiles[0].Id;
        if (_plan.ActiveProfileId == prof.Id) _plan.ActiveProfileId = _selectedProfileId;
        RefreshProfileSelectors();
        LoadSelectedProfileToUi();
    }

    private void RunWizardForProfile()
    {
        if (SelectedProfile is not { } prof) return;
        prof.FirstLessonStart = _wizStartBox.Text?.Trim() ?? "08:30";
        prof.LessonDurationMinutes = (int)(_wizLessonMinUpDown.Value ?? 40);
        prof.BreakDurationMinutes = (int)(_wizBreakMinUpDown.Value ?? 10);
        prof.LunchAfterPeriod = (int)(_wizLunchAfterUpDown.Value ?? 4);
        prof.LunchDurationMinutes = (int)(_wizLunchMinUpDown.Value ?? 45);
        prof.GeneratePeriods((int)(_wizCountUpDown.Value ?? 8));
        LoadSelectedProfileToUi();
        UpdateLiveClockAndTimeline();
    }

    private void LoadPresetIntoSelectedProfile(BellProfile template)
    {
        if (SelectedProfile is not { } prof) return;
        prof.FirstLessonStart = template.FirstLessonStart;
        prof.LessonDurationMinutes = template.LessonDurationMinutes;
        prof.BreakDurationMinutes = template.BreakDurationMinutes;
        prof.LunchAfterPeriod = template.LunchAfterPeriod;
        prof.LunchDurationMinutes = template.LunchDurationMinutes;
        prof.Periods = template.Periods.Select(p => p.Clone()).ToList();
        LoadSelectedProfileToUi();
        UpdateLiveClockAndTimeline();
    }

    private void AddSpecialBell()
    {
        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds();
        _plan.SpecialBells.Add(new ScheduledSpecialBell
        {
            Title = "İstiklal Marşı / Özel Zil",
            Time = "08:25",
            AudioPath = sounds.Count > 3 ? sounds[3].RelativePath : _plan.EntryAudioPath,
            Enabled = true
        });
        RebuildSpecialBells();
        UpdateLiveClockAndTimeline();
    }

    private async Task PickCustomAudioAsync(Action<string> applyPath, TextBlock labelToUpdate)
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Ses Dosyası Seç", ("Ses Dosyaları", UiHelpers.AudioPatterns));
        if (string.IsNullOrEmpty(path)) return;
        applyPath(path);
        labelToUpdate.Text = Path.GetFileName(path);
    }

    private void SavePlanToEngine(bool showPopup)
    {
        if (SelectedProfile is { } sp)
        {
            _plan.ActiveProfileId = sp.Id;
            _plan.Periods = sp.Periods.Select(p => p.Clone()).ToList();
            _plan.PeriodCount = sp.Periods.Count;
        }
        _bell.SetPlan(_plan, persist: true);
        _audio.VolumePercent = _plan.VolumePercent;
        _audio.MaxDurationSeconds = _plan.MaxBellDurationSeconds;
        RefreshProfileSelectors();

        if (showPopup && TopLevel.GetTopLevel(this) is Window w)
        {
            _ = UiHelpers.ShowInfoAsync(w, "Zil Planı Kaydedildi", "Tüm zil profilleri, ders saatleri ve ses ayarları diske kaydedildi.");
        }
    }

    private void OnAudioStatusChanged(string msg, bool active)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _audioStatusText.Text = string.IsNullOrWhiteSpace(msg) ? string.Empty : $"Durum: {msg}";
        });
    }

    private static BellPlan ClonePlan(BellPlan src) => new()
    {
        Active = src.Active,
        PeriodCount = src.PeriodCount,
        ActiveWeekdays = (bool[])src.ActiveWeekdays.Clone(),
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
            ActiveWeekdays = (bool[])pr.ActiveWeekdays.Clone(),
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
            ActiveWeekdays = (bool[])sb.ActiveWeekdays.Clone(),
            AudioPath = sb.AudioPath,
            Enabled = sb.Enabled
        }).ToList()
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _clockTimer.Stop();
        _audio.StatusChanged -= OnAudioStatusChanged;
        GC.SuppressFinalize(this);
    }
}
