using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.App.Views;

public class BellScheduleView : UserControl, IDisposable
{
    private sealed class PeriodRowRefs
    {
        public required BellPeriod Period { get; init; }
        public required TextBlock DurText { get; init; }
        public Border? GapBorder { get; set; }
        public VectorIcon? GapIcon { get; set; }
        public TextBlock? GapText { get; set; }
    }

    private static readonly string[] DayShorts = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private readonly AudioEngine _audio;
    private readonly BellScheduleEngine _bell;
    private readonly DispatcherTimer _clockTimer;
    private readonly Action<AppTheme> _themeChangedHandler;
    private BellPlan _plan = new();
    private string _selectedProfileId = string.Empty;
    private string _timelineTrackKey = string.Empty;
    private ColumnDefinition? _needleLeftCol;
    private ColumnDefinition? _needleRightCol;
    private bool _suppressUiEvents;
    private bool _isDirty;
    private bool _disposed;
    private readonly List<PeriodRowRefs> _periodRows = new();

    // Compact Header & Timeline controls
    private readonly TextBlock _clockText = new() { FontSize = 20, FontWeight = FontWeight.ExtraBold };
    private readonly TextBlock _dateProfileText = new() { FontSize = 11, Classes = { "muted" } };
    private readonly ToggleSwitch _activeSwitch = new() { OnContent = "Otomatik Zil", OffContent = "Kapalı", VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _dirtyBadge;
    private readonly Border _nextBox;
    private readonly TextBlock _nextTitleText = new() { FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _countdownText = new() { FontSize = 16.5, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _volumeSlider = new() { Minimum = 5, Maximum = 100, Width = 96, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _volumeLabel = new() { FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MinWidth = 36 };
    private readonly NumericUpDown _maxDurUpDown = new() { Minimum = 5, Maximum = 180, Increment = 5, Width = 122, FormatString = "0 sn" };
    private readonly TextBlock _audioStatusText = new() { FontSize = 12, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _timelineTrack = new() { Height = 18 };
    private readonly Grid _timelineNeedleGrid = new() { Height = 20, IsHitTestVisible = false };
    private readonly TextBlock _timelineSpanLabel = new() { FontSize = 11, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };

    // Tab 1: Daily periods
    private readonly ComboBox _dailyProfileCombo = new() { MinWidth = 195 };
    private readonly StackPanel _periodsPanel = new() { Spacing = 6 };
    private readonly TextBlock _dailySummaryLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Classes = { "muted" } };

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
    private readonly Button _setActiveProfileBtn;
    private readonly TextBlock _activeProfileHint = new() { FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };

    // Tab 3: Sounds & Special bells
    private readonly StackPanel _soundAssignHost = new() { Spacing = 8 };
    private readonly StackPanel _specialBellsHost = new() { Spacing = 8 };

    public BellScheduleView(AudioEngine audio, BellScheduleEngine bell)
    {
        _audio = audio;
        _bell = bell;

        var dirtyText = new TextBlock { Text = "Kaydedilmemiş değişiklik", FontSize = 11, FontWeight = FontWeight.SemiBold };
        dirtyText[!TextBlock.ForegroundProperty] = dirtyText.GetResourceObservable("WarningBrush").ToBinding();
        _dirtyBadge = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Child = dirtyText
        };
        _dirtyBadge[!Border.BackgroundProperty] = _dirtyBadge.GetResourceObservable("WarningSoftBrush").ToBinding();
        _dirtyBadge[!Border.BorderBrushProperty] = _dirtyBadge.GetResourceObservable("WarningBrush").ToBinding();

        _nextBox = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };

        _setActiveProfileBtn = UiHelpers.MakeIconButton(AppIconKey.Check, "Aktif Profil Yap", "secondary compact", SetSelectedAsActiveProfile, "Otomatik zil için bu profili varsayılan aktif profil olarak belirle", 13);

        var (headerBar, timelineStrip) = BuildCompactHeaderAndTimeline();

        var tabs = new TabControl { Margin = new Thickness(0, 6, 0, 0) };
        tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Clock, "Günlük Ders Saatleri"), Content = BuildDailyPeriodsTab() });
        tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Calendar, "Profiller & Sihirbaz"), Content = BuildProfilesWizardTab() });
        tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Volume, "Sesler & Özel Anonslar"), Content = BuildSoundsAndSpecialTab() });

        var root = new Grid
        {
            Margin = new Thickness(14, 10, 14, 12),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };
        Grid.SetRow(headerBar, 0);
        Grid.SetRow(timelineStrip, 1);
        Grid.SetRow(tabs, 2);
        root.Children.Add(headerBar);
        root.Children.Add(timelineStrip);
        root.Children.Add(tabs);

        Content = root;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) =>
        {
            if (IsEffectivelyVisible)
                UpdateLiveClockAndTimeline();
        };
        _themeChangedHandler = _ =>
        {
            if (_disposed) return;
            _timelineTrackKey = string.Empty;
            RebuildTimelineBar();
        };
        AttachedToVisualTree += (_, _) =>
        {
            _audio.StatusChanged -= OnAudioStatusChanged;
            _audio.StatusChanged += OnAudioStatusChanged;
            ThemeManager.ThemeChanged -= _themeChangedHandler;
            ThemeManager.ThemeChanged += _themeChangedHandler;
            if (!_clockTimer.IsEnabled) _clockTimer.Start();
            UpdateLiveClockAndTimeline();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _clockTimer.Stop();
            _audio.StatusChanged -= OnAudioStatusChanged;
            ThemeManager.ThemeChanged -= _themeChangedHandler;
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

        ClearDirty();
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

    private void MarkDirty()
    {
        if (_suppressUiEvents || _isDirty) return;
        _isDirty = true;
        _dirtyBadge.IsVisible = _isDirty;
    }

    private void ClearDirty()
    {
        _isDirty = false;
        _dirtyBadge.IsVisible = _isDirty;
    }

    // ─── Compact Header Band & Proportional Timeline ───

    private (Border HeaderBar, Border TimelineStrip) BuildCompactHeaderAndTimeline()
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
            MarkDirty();
        };

        _maxDurUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressUiEvents || !_maxDurUpDown.Value.HasValue) return;
            _plan.MaxBellDurationSeconds = (int)_maxDurUpDown.Value.Value;
            MarkDirty();
        };

        var clockGroup = new StackPanel
        {
            Spacing = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _clockText, _dateProfileText }
        };

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { clockGroup, _activeSwitch, _dirtyBadge }
        };

        var bellIcon = AppIcons.Create(AppIconKey.Bell, 15);
        bellIcon[!VectorIcon.IconBrushProperty] = bellIcon.GetResourceObservable("AccentTextBrush").ToBinding();
        _countdownText[!TextBlock.ForegroundProperty] = _countdownText.GetResourceObservable("AccentTextBrush").ToBinding();

        _nextBox.Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                bellIcon,
                new TextBlock { Text = "Sıradaki:", FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                _nextTitleText,
                new Border { Width = 1, Height = 16, Margin = new Thickness(2, 0) }.Also(b => b[!Border.BackgroundProperty] = b.GetResourceObservable("DividerBrush").ToBinding()),
                _countdownText
            }
        };
        _nextBox[!Border.BackgroundProperty] = _nextBox.GetResourceObservable("AccentSoftBrush").ToBinding();
        _nextBox[!Border.BorderBrushProperty] = _nextBox.GetResourceObservable("SelectedItemBorderBrush").ToBinding();

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.VolumeMute, "Sustur", "danger", () => _audio.StopAll(), "Çalan tüm zil ve sesleri durdur"),
                UiHelpers.MakeIconButton(AppIconKey.Save, "Kaydet", "primary", () => SavePlanToEngine(showPopup: true), "Tüm zil ayarlarını diske kaydet")
            }
        };

        var headerBar = UiHelpers.CreateModuleHeaderBar(headerLeft, _nextBox, headerRight);

        var timelineTop = new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 5),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "Ses:", FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                        _volumeSlider,
                        _volumeLabel,
                        new TextBlock { Text = "Maks:", FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) },
                        _maxDurUpDown
                    }
                }.Also(sp => DockPanel.SetDock(sp, Dock.Right)),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "Günlük Zaman Çizelgesi", FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                        _timelineSpanLabel
                    }
                }
            }
        };

        var timelineShell = new Border
        {
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                Children = { _timelineTrack, _timelineNeedleGrid }
            }
        };
        timelineShell[!Border.BackgroundProperty] = timelineShell.GetResourceObservable("SurfaceAltBrush").ToBinding();
        timelineShell[!Border.BorderBrushProperty] = timelineShell.GetResourceObservable("CardBorderBrush").ToBinding();

        var timelineStrip = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 2,
            Children = { timelineTop, timelineShell }
        }, 10);
        timelineStrip.Margin = new Thickness(0, 6, 0, 0);
        timelineStrip.Padding = new Thickness(12, 7);

        return (headerBar, timelineStrip);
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
                RefreshProfileSelectors();
                UpdateLiveClockAndTimeline();
            }
        };

        var shiftToolbar = UiHelpers.CreateToolbar(
            UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Düzenlenen Profil:", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    _dailyProfileCombo,
                    _dailySummaryLabel),
                UiHelpers.MakeWrapRow(5, 4,
                    UiHelpers.MakeButton("−5 dk", "compact", () => ShiftAllPeriods(-5)),
                    UiHelpers.MakeButton("+5 dk", "compact", () => ShiftAllPeriods(5)),
                    UiHelpers.MakeButton("+10 dk", "compact", () => ShiftAllPeriods(10)),
                    UiHelpers.MakeIconButton(AppIconKey.Plus, "Ders Ekle", "primary compact", AddNewPeriod, iconSize: 13),
                    UiHelpers.MakeButton("Tümünü Aç", "compact", () => SetAllPeriodsEnabled(true)),
                    UiHelpers.MakeButton("Tümünü Kapat", "compact", () => SetAllPeriodsEnabled(false)))));

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(0, 0, 4, 0),
            Content = _periodsPanel
        };

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(shiftToolbar, 0);
        Grid.SetRow(scroll, 1);
        grid.Children.Add(shiftToolbar);
        grid.Children.Add(scroll);
        return grid;
    }

    private void UpdateDailySummaryText()
    {
        var prof = SelectedProfile;
        if (prof is null)
        {
            _dailySummaryLabel.Text = string.Empty;
            return;
        }
        int enabledCount = prof.Periods.Count(p => p.Enabled);
        string firstStart = prof.Periods.FirstOrDefault()?.EntryTime ?? "--:--";
        string lastEnd = prof.Periods.LastOrDefault()?.ExitTime ?? "--:--";
        _dailySummaryLabel.Text = $"{enabledCount}/{prof.Periods.Count} ders aktif • {firstStart} – {lastEnd}";
    }

    private void RefreshRowChipsInPlace(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _periodRows.Count) return;

        void UpdateDuration(PeriodRowRefs r)
        {
            r.DurText.Text = FormatDurationText(r.Period);
        }

        void UpdateGapAfter(int idx)
        {
            if (idx < 0 || idx >= _periodRows.Count - 1) return;
            var cur = _periodRows[idx];
            var next = _periodRows[idx + 1];
            if (cur.GapBorder is null || cur.GapText is null || cur.GapIcon is null) return;

            if (BellTimeHelper.TryNormalizeHHmm(cur.Period.ExitTime, out _, out var curEnd) &&
                BellTimeHelper.TryNormalizeHHmm(next.Period.EntryTime, out _, out var nextStart) &&
                nextStart > curEnd)
            {
                int gapMin = (int)Math.Round((nextStart - curEnd).TotalMinutes);
                bool isLunch = gapMin >= 25;
                cur.GapBorder.IsVisible = true;
                cur.GapText.Text = isLunch
                    ? $"Öğle Arası • {gapMin} dk ({cur.Period.ExitTime} – {next.Period.EntryTime})"
                    : $"Teneffüs • {gapMin} dk";
                cur.GapText.FontWeight = isLunch ? FontWeight.SemiBold : FontWeight.Normal;
                cur.GapBorder[!Border.BackgroundProperty] = cur.GapBorder.GetResourceObservable(isLunch ? "WarningSoftBrush" : "SurfaceAltBrush").ToBinding();
                cur.GapText[!TextBlock.ForegroundProperty] = cur.GapText.GetResourceObservable(isLunch ? "WarningBrush" : "MutedTextBrush").ToBinding();
                cur.GapIcon[!VectorIcon.IconBrushProperty] = cur.GapIcon.GetResourceObservable(isLunch ? "WarningBrush" : "MutedTextBrush").ToBinding();
            }
            else
            {
                cur.GapBorder.IsVisible = false;
            }
        }

        UpdateDuration(_periodRows[rowIndex]);
        UpdateGapAfter(rowIndex - 1);
        UpdateGapAfter(rowIndex);
        UpdateDailySummaryText();
    }

    private void RebuildPeriodsList()
    {
        _periodsPanel.Children.Clear();
        _periodRows.Clear();
        var prof = SelectedProfile;
        if (prof is null) return;

        UpdateDailySummaryText();

        for (int i = 0; i < prof.Periods.Count; i++)
        {
            var period = prof.Periods[i];
            int idx = i;

            var enabledCb = new CheckBox { IsChecked = period.Enabled, VerticalAlignment = VerticalAlignment.Center };
            enabledCb.IsCheckedChanged += (_, _) =>
            {
                if (_suppressUiEvents) return;
                period.Enabled = enabledCb.IsChecked == true;
                MarkDirty();
                UpdateDailySummaryText();
                RebuildTimelineBar();
                UpdateLiveClockAndTimeline();
            };

            var titleTb = new TextBox { Text = period.Title, Width = 148, Watermark = "Ders Adı" };
            titleTb.LostFocus += (_, _) =>
            {
                var trimmed = titleTb.Text?.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed) && period.Title != trimmed)
                {
                    period.Title = trimmed;
                    MarkDirty();
                }
            };

            var entryTb = new TextBox { Text = period.EntryTime, Width = 78, HorizontalContentAlignment = HorizontalAlignment.Center };
            var teacherTb = new TextBox { Text = period.TeacherEntryTime, Width = 78, HorizontalContentAlignment = HorizontalAlignment.Center, IsEnabled = prof.UseTeacherBell };
            var exitTb = new TextBox { Text = period.ExitTime, Width = 78, HorizontalContentAlignment = HorizontalAlignment.Center };
            var (durBadge, durText) = MakeDurationChip(period);

            void SyncTimesInPlace()
            {
                bool changed = false;
                if (BellTimeHelper.TryNormalizeHHmm(entryTb.Text, out var ne, out _))
                {
                    if (period.EntryTime != ne) { period.EntryTime = ne; changed = true; }
                    if (entryTb.Text != ne) entryTb.Text = ne;
                }
                if (BellTimeHelper.TryNormalizeHHmm(teacherTb.Text, out var nt, out _))
                {
                    if (period.TeacherEntryTime != nt) { period.TeacherEntryTime = nt; changed = true; }
                    if (teacherTb.Text != nt) teacherTb.Text = nt;
                }
                if (BellTimeHelper.TryNormalizeHHmm(exitTb.Text, out var nx, out _))
                {
                    if (period.ExitTime != nx) { period.ExitTime = nx; changed = true; }
                    if (exitTb.Text != nx) exitTb.Text = nx;
                }
                if (changed) MarkDirty();
                RefreshRowChipsInPlace(idx);
                UpdateLiveClockAndTimeline();
            }

            entryTb.LostFocus += (_, _) => SyncTimesInPlace();
            teacherTb.LostFocus += (_, _) => SyncTimesInPlace();
            exitTb.LostFocus += (_, _) => SyncTimesInPlace();

            var numText = new TextBlock
            {
                Text = $"{period.Number}",
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            numText[!TextBlock.ForegroundProperty] = numText.GetResourceObservable("TextOnAccentBrush").ToBinding();
            var numBadge = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Child = numText
            };
            numBadge[!Border.BackgroundProperty] = numBadge.GetResourceObservable("AccentBrush").ToBinding();

            var delBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Trash, "Dersi Sil", () =>
            {
                prof.Periods.RemoveAt(idx);
                for (int n = 0; n < prof.Periods.Count; n++) prof.Periods[n].Number = n + 1;
                MarkDirty();
                RebuildPeriodsList();
                UpdateLiveClockAndTimeline();
            }, "ghost", 14, 28);
            delBtn[!ForegroundProperty] = delBtn.GetResourceObservable("DangerBrush").ToBinding();

            var controls = new List<Control>
            {
                enabledCb,
                numBadge,
                titleTb,
                new TextBlock { Text = "Öğrenci:", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                entryTb
            };
            if (prof.UseTeacherBell)
            {
                controls.Add(new TextBlock { Text = "Öğretmen:", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                controls.Add(teacherTb);
            }
            controls.Add(new TextBlock { Text = "Çıkış:", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            controls.Add(exitTb);
            controls.Add(durBadge);
            controls.Add(delBtn);

            var rowCard = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(12, 8),
                Child = UiHelpers.MakeWrapRow(8, 4, controls.ToArray())
            };
            _periodsPanel.Children.Add(rowCard);

            var rowRefs = new PeriodRowRefs { Period = period, DurText = durText };
            _periodRows.Add(rowRefs);

            if (i < prof.Periods.Count - 1)
            {
                var gapIcon = AppIcons.Create(AppIconKey.Clock, 12);
                var gapText = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                var gapChip = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(42, 0, 0, 0),
                    Padding = new Thickness(10, 3),
                    CornerRadius = new CornerRadius(12),
                    IsVisible = false,
                    Child = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 5,
                        Children = { gapIcon, gapText }
                    }
                };
                rowRefs.GapBorder = gapChip;
                rowRefs.GapIcon = gapIcon;
                rowRefs.GapText = gapText;
                _periodsPanel.Children.Add(gapChip);
            }
        }

        for (int i = 0; i < _periodRows.Count - 1; i++)
        {
            RefreshRowChipsInPlace(i);
        }
    }

    private static string FormatDurationText(BellPeriod p)
    {
        if (BellTimeHelper.TryNormalizeHHmm(p.EntryTime, out _, out var t1) &&
            BellTimeHelper.TryNormalizeHHmm(p.ExitTime, out _, out var t2) &&
            t2 > t1)
        {
            return $"{(int)Math.Round((t2 - t1).TotalMinutes)} dk";
        }
        return "-- dk";
    }

    private static (Border Badge, TextBlock Text) MakeDurationChip(BellPeriod p)
    {
        var tb = new TextBlock { Text = FormatDurationText(p), FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        tb[!TextBlock.ForegroundProperty] = tb.GetResourceObservable("AccentTextBrush").ToBinding();
        var b = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4),
            Child = tb
        };
        b[!Border.BackgroundProperty] = b.GetResourceObservable("AccentSoftBrush").ToBinding();
        return (b, tb);
    }

    // ─── Tab 2: Weekly Profiles & Fast Schedule Wizard ───

    private Control BuildProfilesWizardTab()
    {
        _autoSwitchCheck.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _plan.AutoSwitchProfileByWeekday = _autoSwitchCheck.IsChecked == true;
            MarkDirty();
        };

        _profileListBox.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_profileListBox.SelectedItem is ListBoxItem li && li.Tag is string id)
            {
                _selectedProfileId = id;
                LoadSelectedProfileToUi();
                RefreshProfileSelectors();
                UpdateLiveClockAndTimeline();
            }
        };

        var leftHeader = new TextBlock { Text = "Haftalık Zil Profilleri", Classes = { "sectionTitle" }, Margin = new Thickness(0, 0, 0, 6) };
        var leftBtns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var bNewP = UiHelpers.MakeIconButton(AppIconKey.Plus, "Yeni Profil", "primary compact", AddNewProfile, iconSize: 13);
        bNewP.HorizontalAlignment = HorizontalAlignment.Stretch;
        var bDelP = UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", () => _ = DeleteSelectedProfileAsync(), iconSize: 13);
        bDelP.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(bNewP, 0);
        Grid.SetColumn(bDelP, 2);
        leftBtns.Children.Add(bNewP);
        leftBtns.Children.Add(bDelP);

        var leftFooter = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 8, 0, 0),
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
        leftCol.Margin = new Thickness(0);

        // Right card: Active profile days + teacher bell + Fast Wizard
        var daysPanel = UiHelpers.MakeWrapRow(6, 4);
        for (int d = 0; d < 7; d++)
        {
            int dayIdx = d;
            var chip = new ToggleButton { Content = DayShorts[d], Padding = new Thickness(12, 6) };
            chip.IsCheckedChanged += (_, _) =>
            {
                if (_suppressUiEvents || SelectedProfile is not { } prof) return;
                if (dayIdx < prof.ActiveWeekdays.Length) prof.ActiveWeekdays[dayIdx] = chip.IsChecked == true;
                MarkDirty();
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
                var trimmed = _profileNameBox.Text.Trim();
                if (prof.Name != trimmed)
                {
                    prof.Name = trimmed;
                    MarkDirty();
                    RefreshProfileSelectors();
                }
            }
        };

        _useTeacherBellCheck.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || SelectedProfile is not { } prof) return;
            prof.UseTeacherBell = _useTeacherBellCheck.IsChecked == true;
            _teacherOffsetUpDown.IsEnabled = prof.UseTeacherBell;
            MarkDirty();
            RebuildPeriodsList();
            UpdateLiveClockAndTimeline();
        };

        _teacherOffsetUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressUiEvents || SelectedProfile is not { } prof || !_teacherOffsetUpDown.Value.HasValue) return;
            prof.TeacherBellOffsetMinutes = (int)_teacherOffsetUpDown.Value.Value;
            MarkDirty();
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

        var runWizBtn = UiHelpers.MakeIconButton(AppIconKey.Wizard, "Saatleri Otomatik Hesapla ve Oluştur", "primary", RunWizardForProfile);
        var presetsRow = UiHelpers.MakeWrapRow(6, 4,
            new TextBlock { Text = "Hızlı Hazır Şablon:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
            UiHelpers.MakeButton("Normal 8 Ders", "compact", () => LoadPresetIntoSelectedProfile(BellProfile.CreateNormalDay(8))),
            UiHelpers.MakeButton("Cuma (75 dk Öğle)", "compact", () => LoadPresetIntoSelectedProfile(BellProfile.CreateFridaySchedule(8))),
            UiHelpers.MakeButton("Sınav Günü (4 Oturum)", "compact", () => LoadPresetIntoSelectedProfile(BellProfile.CreateExamDay(4))),
            UiHelpers.MakeButton("İkili Öğretim (Sabah+Öğle)", "compact", () => LoadPresetIntoSelectedProfile(BellProfile.CreateDoubleShift())));

        var rightCol = new ScrollViewer
        {
            Padding = new Thickness(0, 0, 4, 0),
            Content = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new DockPanel
                            {
                                Children =
                                {
                                    new StackPanel
                                    {
                                        Orientation = Orientation.Horizontal,
                                        Spacing = 8,
                                        Children = { _activeProfileHint, _setActiveProfileBtn }
                                    }.Also(sp => DockPanel.SetDock(sp, Dock.Right)),
                                    new TextBlock { Text = "Profil Ayarları ve Aktif Günler", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center }
                                }
                            },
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
                    }).Also(c => c.Margin = new Thickness(0)),
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 6,
                                Children =
                                {
                                    AppIcons.Create(AppIconKey.Wizard, 15).Also(ic => ic[!VectorIcon.IconBrushProperty] = ic.GetResourceObservable("AccentTextBrush").ToBinding()),
                                    new TextBlock { Text = "Hızlı Saat Sihirbazı", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center }
                                }
                            },
                            new TextBlock { Text = "Başlangıç saatini ve süreleri girin; tüm giriş, öğretmen ve çıkış zilleri otomatik hesaplansın.", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap },
                            wizGrid,
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { runWizBtn } },
                            presetsRow
                        }
                    }).Also(c => c.Margin = new Thickness(0))
                }
            }
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("276,6,*") };
        grid.ColumnDefinitions[0].MinWidth = 220;
        grid.ColumnDefinitions[0].MaxWidth = 380;
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };

        Grid.SetColumn(leftCol, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(rightCol, 2);
        grid.Children.Add(leftCol);
        grid.Children.Add(splitter);
        grid.Children.Add(rightCol);
        return grid;
    }

    // ─── Tab 3: Sound Pads & Special Bells ───

    private Control BuildSoundsAndSpecialTab()
    {
        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds();

        var padGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*,8,*") };
        Button MakePad(AppIconKey icon, string title, string sub, string hex, Func<string> pathResolver)
        {
            var b = new Button
            {
                Padding = new Thickness(10, 12),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse(hex)),
                BorderBrush = new SolidColorBrush(Color.Parse(hex)),
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Spacing = 4,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        AppIcons.Create(icon, 20, Brushes.White),
                        new TextBlock { Text = title, FontWeight = FontWeight.Bold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White },
                        new TextBlock { Text = sub, FontSize = 11, Opacity = 0.88, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White }
                    }
                }
            };
            b.Click += (_, _) => _audio.PlayFile(pathResolver(), title, _plan.VolumePercent, _plan.MaxBellDurationSeconds);
            return b;
        }

        var pads = new[]
        {
            MakePad(AppIconKey.Bell, "Öğrenci Giriş", "Canlı Zil Çal", "#1D4ED8", () => _plan.EntryAudioPath),
            MakePad(AppIconKey.Users, "Öğretmen Zili", "Öğretmen Girişi", "#0369A1", () => string.IsNullOrWhiteSpace(_plan.TeacherAudioPath) ? _plan.EntryAudioPath : _plan.TeacherAudioPath),
            MakePad(AppIconKey.Clock, "Teneffüs / Çıkış", "Ders Bitiş Zili", "#15803D", () => _plan.ExitAudioPath),
            MakePad(AppIconKey.Flag, "Tören Sinyali", "Duyuru / Çağrı", "#B45309", () => sounds.Count > 3 ? sounds[3].RelativePath : _plan.EntryAudioPath)
        };
        for (int i = 0; i < pads.Length; i++)
        {
            Grid.SetColumn(pads[i], i * 2);
            padGrid.Children.Add(pads[i]);
        }

        var padCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new DockPanel
                {
                    Children =
                    {
                        _audioStatusText.Also(t => DockPanel.SetDock(t, Dock.Right)),
                        new TextBlock { Text = "Canlı Hızlı Çalma Pad'i (Manuel Tetikleme)", Classes = { "sectionTitle" } }
                    }
                },
                padGrid
            }
        });
        padCard.Margin = new Thickness(0);

        var assignCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Otomatik Zil Ses Dosyaları", Classes = { "sectionTitle" } },
                _soundAssignHost
            }
        });
        assignCard.Margin = new Thickness(0);

        var specialCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new DockPanel
                {
                    Children =
                    {
                        UiHelpers.MakeIconButton(AppIconKey.Plus, "Özel Zil / Marş Ekle", "primary compact", AddSpecialBell, iconSize: 13).Also(b => DockPanel.SetDock(b, Dock.Right)),
                        new TextBlock { Text = "Özel Ziller, İstiklal Marşı & Sabit Anonslar", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                _specialBellsHost
            }
        });
        specialCard.Margin = new Thickness(0);

        return new ScrollViewer
        {
            Padding = new Thickness(0, 0, 4, 0),
            Content = new StackPanel
            {
                Spacing = 10,
                Children = { padCard, assignCard, specialCard }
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
                FontWeight = FontWeight.Medium,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var builtInCombo = new ComboBox { PlaceholderText = "Dahili Ses Seç...", HorizontalAlignment = HorizontalAlignment.Stretch };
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
                    MarkDirty();
                }
            };

            var pickBtn = UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Dosya Seç", "compact", () => _ = PickCustomAudioAsync(setter, curText), iconSize: 13);
            var playBtn = UiHelpers.MakeIconButton(AppIconKey.Play, "Dinle", "success compact", () => _audio.PlayFile(getter(), label, _plan.VolumePercent, 10), iconSize: 13);

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("132,8,*,8,196,8,Auto,6,Auto") };
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, FontSize = 12.5 };

            Grid.SetColumn(lbl, 0);
            Grid.SetColumn(curText, 2);
            Grid.SetColumn(builtInCombo, 4);
            Grid.SetColumn(pickBtn, 6);
            Grid.SetColumn(playBtn, 8);
            row.Children.Add(lbl);
            row.Children.Add(curText);
            row.Children.Add(builtInCombo);
            row.Children.Add(pickBtn);
            row.Children.Add(playBtn);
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
            cb.IsCheckedChanged += (_, _) => { sb.Enabled = cb.IsChecked == true; MarkDirty(); };

            var titleTb = new TextBox { Text = sb.Title, Watermark = "Anons / Marş Adı" };
            titleTb.LostFocus += (_, _) =>
            {
                var trimmed = titleTb.Text?.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed) && sb.Title != trimmed)
                {
                    sb.Title = trimmed;
                    MarkDirty();
                }
            };

            var timeTb = new TextBox { Text = sb.Time, Width = 76, HorizontalContentAlignment = HorizontalAlignment.Center };
            timeTb.LostFocus += (_, _) =>
            {
                if (BellTimeHelper.TryNormalizeHHmm(timeTb.Text, out var norm, out _))
                {
                    if (sb.Time != norm) { sb.Time = norm; MarkDirty(); }
                    if (timeTb.Text != norm) timeTb.Text = norm;
                    UpdateLiveClockAndTimeline();
                }
            };

            var audioName = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(sb.AudioPath) ? "(Ses yok)" : Path.GetFileName(sb.AudioPath),
                Classes = { "muted" },
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 140,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var pickBtn = UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Ses Seç", "compact", () => _ = PickCustomAudioAsync(p => sb.AudioPath = p, audioName), iconSize: 13);
            var playBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Play, "Özel Zili Çal", () => _audio.PlayFile(sb.AudioPath, sb.Title, _plan.VolumePercent, _plan.MaxBellDurationSeconds), "success", 13, 28);
            var delBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Trash, "Sil", () =>
            {
                _plan.SpecialBells.RemoveAt(idx);
                MarkDirty();
                RebuildSpecialBells();
                UpdateLiveClockAndTimeline();
            }, "danger", 13, 28);

            var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,8,*,8,76,8,Auto,6,Auto,6,Auto,6,Auto") };
            Grid.SetColumn(cb, 0);
            Grid.SetColumn(titleTb, 2);
            Grid.SetColumn(timeTb, 4);
            Grid.SetColumn(audioName, 6);
            Grid.SetColumn(pickBtn, 8);
            Grid.SetColumn(playBtn, 10);
            Grid.SetColumn(delBtn, 12);
            topRow.Children.Add(cb);
            topRow.Children.Add(titleTb);
            topRow.Children.Add(timeTb);
            topRow.Children.Add(audioName);
            topRow.Children.Add(pickBtn);
            topRow.Children.Add(playBtn);
            topRow.Children.Add(delBtn);

            var daysRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, 0, 0, 0) };
            for (int d = 0; d < 7; d++)
            {
                int dayIdx = d;
                var tb = new ToggleButton
                {
                    Content = DayShorts[d],
                    Padding = new Thickness(8, 3),
                    MinHeight = 24,
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 5, 2),
                    IsChecked = dayIdx < sb.ActiveWeekdays.Length && sb.ActiveWeekdays[dayIdx]
                };
                tb.IsCheckedChanged += (_, _) =>
                {
                    if (dayIdx < sb.ActiveWeekdays.Length) sb.ActiveWeekdays[dayIdx] = tb.IsChecked == true;
                    MarkDirty();
                    UpdateLiveClockAndTimeline();
                };
                daysRow.Children.Add(tb);
            }

            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8),
                Child = new StackPanel { Spacing = 6, Children = { topRow, daysRow } }
            };
            card[!Border.BackgroundProperty] = card.GetResourceObservable("SurfaceAltBrush").ToBinding();
            card[!Border.BorderBrushProperty] = card.GetResourceObservable("CardBorderBrush").ToBinding();
            _specialBellsHost.Children.Add(card);
        }
    }

    // ─── Clock, Countdown & Live Proportional Daily Timeline ───

    private void UpdateLiveClockAndTimeline()
    {
        var now = DateTime.Now;
        _clockText.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

        var activeForToday = _bell.ResolveProfileForDay(now);
        string activeName = activeForToday?.Name ?? SelectedProfile?.Name ?? "Varsayılan";
        _dateProfileText.Text = $"{now.ToString("dd MMMM yyyy dddd", TrCulture)} • Bugün: {activeName}";

        var next = _bell.GetNextBell(now);
        if (!_plan.Active || next is null)
        {
            _nextTitleText.Text = _plan.Active ? "Yaklaşan zil yok" : "Sistem beklemede";
            _countdownText.Text = "--:--:--";
            ToolTip.SetTip(_nextBox, _plan.Active ? "Aktif gün veya ders saati ekleyin" : "Başlatmak için Otomatik Zil anahtarını açın");
        }
        else
        {
            _nextTitleText.Text = $"{next.Title} ({next.TriggerAt:HH:mm})";
            var rem = next.Remaining < TimeSpan.Zero ? TimeSpan.Zero : next.Remaining;
            _countdownText.Text = $"{(int)rem.TotalHours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";
            ToolTip.SetTip(_nextBox, $"{next.Title} ({next.KindLabel}) • {next.ProfileName} • Hedef: {next.TriggerAt:HH:mm}");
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
        _timelineSpanLabel.Text = $"({minT:hh\\:mm} – {maxT:hh\\:mm})";

        int activeIdx = -1;
        var sigBuilder = new System.Text.StringBuilder(prof.Id.Length + blocks.Count * 16);
        sigBuilder.Append((int)ThemeManager.CurrentTheme).Append(':').Append(prof.Id);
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
                    var gBorder = new Border();
                    gBorder[!Border.BackgroundProperty] = gBorder.GetResourceObservable(isLunch ? "WarningSoftBrush" : "SurfaceAltBrush").ToBinding();
                    ToolTip.SetTip(gBorder, isLunch ? $"Öğle Arası ({gap:0} dk)" : $"Teneffüs ({gap:0} dk)");
                    Grid.SetColumn(gBorder, col++);
                    _timelineTrack.Children.Add(gBorder);
                }

                double len = (b.End - b.Start).TotalMinutes;
                _timelineTrack.ColumnDefinitions.Add(new ColumnDefinition(len, GridUnitType.Star));
                bool isNowInside = i == activeIdx;
                var lText = new TextBlock
                {
                    Text = b.Label,
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                lText[!TextBlock.ForegroundProperty] = lText.GetResourceObservable("TextOnAccentBrush").ToBinding();
                var lBorder = new Border
                {
                    BorderThickness = new Thickness(0.5, 0),
                    Child = lText
                };
                lBorder[!Border.BackgroundProperty] = lBorder.GetResourceObservable(isNowInside ? "SuccessBrush" : "AccentBrush").ToBinding();
                lBorder[!Border.BorderBrushProperty] = lBorder.GetResourceObservable("CardBgBrush").ToBinding();
                ToolTip.SetTip(lBorder, $"{b.Label}. Ders: {b.Start:hh\\:mm} - {b.End:hh\\:mm}");
                Grid.SetColumn(lBorder, col++);
                _timelineTrack.Children.Add(lBorder);
                cursor = b.End;
            }
        }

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
                var needle = new Border { Width = 2 };
                needle[!Border.BackgroundProperty] = needle.GetResourceObservable("DangerBrush").ToBinding();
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
            bool isActive = string.Equals(p.Id, _plan.ActiveProfileId, StringComparison.Ordinal);

            var activeDays = string.Join(",", Enumerable.Range(0, 7).Where(d => d < p.ActiveWeekdays.Length && p.ActiveWeekdays[d]).Select(d => DayShorts[d]));
            string subtitle = string.IsNullOrEmpty(activeDays) ? "Manuel Profil" : activeDays;

            _dailyProfileCombo.Items.Add(new ComboBoxItem { Content = isActive ? $"{p.Name} ★ ({subtitle})" : $"{p.Name} ({subtitle})", Tag = p.Id });

            var titleRow = new DockPanel();
            if (isActive)
            {
                var badgeTxt = new TextBlock { Text = "Aktif", FontSize = 10, FontWeight = FontWeight.SemiBold };
                badgeTxt[!TextBlock.ForegroundProperty] = badgeTxt.GetResourceObservable("SuccessBrush").ToBinding();
                var activeBadge = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(6, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    Child = badgeTxt
                };
                activeBadge[!Border.BackgroundProperty] = activeBadge.GetResourceObservable("SuccessSoftBrush").ToBinding();
                DockPanel.SetDock(activeBadge, Dock.Right);
                titleRow.Children.Add(activeBadge);
            }
            titleRow.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

            _profileListBox.Items.Add(new ListBoxItem
            {
                Tag = p.Id,
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        titleRow,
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

        bool selectedIsActive = SelectedProfile is { } sp && string.Equals(sp.Id, _plan.ActiveProfileId, StringComparison.Ordinal);
        _setActiveProfileBtn.IsVisible = !selectedIsActive;
        _activeProfileHint.Text = selectedIsActive ? "Bu profil şu an varsayılan aktif profil." : string.Empty;

        _suppressUiEvents = false;
    }

    private void SetSelectedAsActiveProfile()
    {
        if (SelectedProfile is not { } sp) return;
        _plan.ActiveProfileId = sp.Id;
        MarkDirty();
        RefreshProfileSelectors();
        UpdateLiveClockAndTimeline();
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
        MarkDirty();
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
        MarkDirty();
        RebuildPeriodsList();
        UpdateLiveClockAndTimeline();
    }

    private void SetAllPeriodsEnabled(bool enabled)
    {
        if (SelectedProfile is not { } prof) return;
        foreach (var p in prof.Periods) p.Enabled = enabled;
        MarkDirty();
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
        MarkDirty();
        RefreshProfileSelectors();
        LoadSelectedProfileToUi();
    }

    private async Task DeleteSelectedProfileAsync()
    {
        if (_plan.Profiles.Count <= 1 || SelectedProfile is not { } prof) return;
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            var ans = await UiHelpers.ShowChoiceAsync(
                w,
                "Profili Sil",
                $"“{prof.Name}” zil profilini silmek istiyor musunuz?",
                "Sil",
                "Vazgeç");
            if (ans != "Sil") return;
        }
        _plan.Profiles.Remove(prof);
        _selectedProfileId = _plan.Profiles[0].Id;
        if (_plan.ActiveProfileId == prof.Id) _plan.ActiveProfileId = _selectedProfileId;
        MarkDirty();
        RefreshProfileSelectors();
        LoadSelectedProfileToUi();
        UpdateLiveClockAndTimeline();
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
        MarkDirty();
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
        MarkDirty();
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
        MarkDirty();
        RebuildSpecialBells();
        UpdateLiveClockAndTimeline();
    }

    private async Task PickCustomAudioAsync(Action<string> applyPath, TextBlock labelToUpdate)
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Ses Dosyası Seç", ("Ses Dosyaları", UiHelpers.AudioPatterns));
        if (string.IsNullOrEmpty(path)) return;
        applyPath(path);
        labelToUpdate.Text = Path.GetFileName(path);
        MarkDirty();
    }

    private void SavePlanToEngine(bool showPopup)
    {
        // Do NOT overwrite _plan.ActiveProfileId with the currently viewed profile.
        if (string.IsNullOrWhiteSpace(_plan.ActiveProfileId) || _plan.Profiles.All(p => p.Id != _plan.ActiveProfileId))
        {
            _plan.ActiveProfileId = _plan.Profiles.FirstOrDefault()?.Id ?? string.Empty;
        }
        var activeProf = _plan.Profiles.FirstOrDefault(p => p.Id == _plan.ActiveProfileId) ?? SelectedProfile;
        if (activeProf is not null)
        {
            _plan.Periods = activeProf.Periods.Select(p => p.Clone()).ToList();
            _plan.PeriodCount = activeProf.Periods.Count;
        }
        _bell.SetPlan(_plan, persist: true);
        _audio.VolumePercent = _plan.VolumePercent;
        _audio.MaxDurationSeconds = _plan.MaxBellDurationSeconds;
        ClearDirty();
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
        ThemeManager.ThemeChanged -= _themeChangedHandler;
        GC.SuppressFinalize(this);
    }
}
