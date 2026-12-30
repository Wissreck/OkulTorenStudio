using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Ceremony;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public class CeremonyConsoleView : UserControl, IDisposable
{
    private readonly AudioEngine _audio = new();
    private readonly Func<List<SlideData>>? _activeDesignSlidesProvider;
    private readonly DispatcherTimer _uiTimer;
    private readonly Stopwatch _ceremonyWatch = new();

    private SchoolProfile _profile = SchoolProfileStore.Load();
    private CeremonyRundown _rundown;
    private string _currentPackagePath = string.Empty;
    private StageProjectionWindow? _stageWindow;
    private List<Screen> _detectedScreens = new();

    private int _liveCueIndex = -1;
    private int _selectedSlideIndex = 0;
    private int _prompterFontSize = 18;
    private bool _syncing;
    private bool _seekingVideo;
    private bool _disposed;
    private Bitmap? _previewBitmap;

    // Top controls
    private readonly TextBox _rundownTitleBox = new() { Width = 210, Watermark = "Tören adı..." };
    private readonly ComboBox _screenCombo = new() { MinWidth = 220, MaxWidth = 305 };
    private readonly Button _btnStageToggle;
    private readonly VectorIcon _stageToggleIcon = AppIcons.Create(AppIconKey.Play, 14);
    private readonly TextBlock _stageToggleText = new() { Text = "Sahneyi Başlat", VerticalAlignment = VerticalAlignment.Center };

    // Left column (Cue List, Go Controls & Overrides)
    private readonly TextBlock _cueCountLbl = new() { FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly ListBox _cueListBox = new() { ClipToBounds = true };
    private readonly Border _slideDeckBox;
    private readonly TextBlock _slidePosLabel = new() { FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _slideJumpCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };

    private readonly Button _btnBlackout;
    private readonly Button _btnWhiteout;
    private readonly Border _stageNoticeBanner;
    private readonly VectorIcon _stageNoticeIcon;
    private readonly TextBlock _stageNoticeText;
    private readonly Border _silenceBanner;
    private readonly TextBlock _silenceLbl = new() { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _silenceProgress = new() { Minimum = 0, Maximum = 100, Height = 10 };

    // Right column (Monitor, Contextual Video, 2-Tab Operator Panel)
    private readonly Border _onAirPill;
    private readonly VectorIcon _onAirDot = AppIcons.Create(AppIconKey.Dot, 10, Brushes.White);
    private readonly TextBlock _onAirPillText = new() { Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _liveClockLbl = new() { FontSize = 13.5, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _elapsedLbl = new() { FontSize = 13.5, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image _livePreviewImg = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _nextCueLabel = new() { Classes = { "muted" }, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };

    private readonly Border _videoCard;
    private readonly Button _btnVideoPlayPause;
    private readonly Slider _videoSeekSlider = new() { Minimum = 0, Maximum = 100, Value = 0, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _videoTimeLabel = new() { Text = "00:00 / 00:00", FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _videoVolSlider = new() { Minimum = 0, Maximum = 100, Value = 90, Width = 92, VerticalAlignment = VerticalAlignment.Center };

    private readonly TextBox _kjTitleBox = new() { Watermark = "Konuşmacı adı veya başlık" };
    private readonly TextBox _kjSubBox = new() { Watermark = "Unvan / Görev / Bölüm" };
    private Button _btnKjToggle = null!;
    private readonly TextBlock _kjToggleText = new() { Text = "KJ Göster", VerticalAlignment = VerticalAlignment.Center };

    private readonly TextBox _prompterBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 148, MaxHeight = 210, Watermark = "Sunucu ve sahne notları..." };
    private readonly TextBlock _mixerBadge = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _mainAudioTitle = new() { Text = "Hazır", FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _mainAudioTimeLbl = new() { Text = "00:00", FontSize = 11, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _mainVolSlider = new() { Minimum = 0, Maximum = 100, Value = 90, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _mainVolPctLbl = new() { Text = "%90", FontSize = 11, Classes = { "muted" }, MinWidth = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _bgAudioTitle = new() { Text = "Kapalı", FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Slider _bgVolSlider = new() { Minimum = 0, Maximum = 100, Value = 40, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _bgVolPctLbl = new() { Text = "%40", FontSize = 11, Classes = { "muted" }, MinWidth = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private Button _btnDuck = null!;

    private readonly TextBox _defSilenceBox = new() { Watermark = "Saygı duruşu / siren sesi..." };
    private readonly TextBox _defAnthemBox = new() { Watermark = "İstiklal Marşı ses dosyası..." };
    private readonly NumericUpDown _defSilenceSecSpin = new() { Minimum = 5, Maximum = 600, Value = 60, Width = 108, FormatString = "0" };

    public CeremonyConsoleView(Func<List<SlideData>>? activeDesignSlidesProvider = null)
    {
        _activeDesignSlidesProvider = activeDesignSlidesProvider;
        BellSoundSynthesizer.EnsureBuiltInSounds();
        _rundown = CeremonyRundown.CreatePreset("resmi_bayram", _profile);

        var root = new Grid
        {
            Margin = new Thickness(12, 8, 12, 10),
            RowDefinitions = new RowDefinitions("Auto,*")
        };

        // 1. SINGLE-ROW MODULE HEADER BAR
        var flowFlyout = new MenuFlyout();
        flowFlyout.Items.Add(UiHelpers.MakeMenuItem("Paket Aç (.torenpak)...", () => _ = OpenPackageAsync(), AppIconKey.FolderOpen));
        flowFlyout.Items.Add(UiHelpers.MakeMenuItem("Paket Kaydet (.torenpak)...", () => _ = SavePackageAsync(), AppIconKey.Save));
        flowFlyout.Items.Add(new Separator());
        flowFlyout.Items.Add(UiHelpers.MakeMenuItem("Resmî Bayram (29 Ekim / 23 Nisan / 19 Mayıs)", () => _ = LoadPresetWithConfirmAsync("resmi_bayram"), AppIconKey.Flag));
        flowFlyout.Items.Add(UiHelpers.MakeMenuItem("10 Kasım Atatürk'ü Anma (120 sn)", () => _ = LoadPresetWithConfirmAsync("10_kasim"), AppIconKey.Clock));
        flowFlyout.Items.Add(UiHelpers.MakeMenuItem("Konferans / Veli Bilgilendirme", () => _ = LoadPresetWithConfirmAsync("veli_konferans"), AppIconKey.Users));
        flowFlyout.Items.Add(UiHelpers.MakeMenuItem("Boş Tören Akışı", () => _ = LoadPresetWithConfirmAsync("bos"), AppIconKey.FileText));

        var headerIcon = AppIcons.Create(AppIconKey.Stage, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        _rundownTitleBox.Text = _rundown.Title;
        _rundownTitleBox.TextChanged += (_, _) => { if (!_syncing) _rundown.Title = _rundownTitleBox.Text ?? "Tören Akışı"; };

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                _rundownTitleBox,
                UiHelpers.MakeDropdownButton(AppIconKey.FolderOpen, "Akış", flowFlyout, tooltip: "Paket aç/kaydet veya hazır tören şablonu yükle")
            }
        };

        _btnStageToggle = new Button
        {
            Classes = { "success" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _stageToggleIcon, _stageToggleText }
            }
        };
        _btnStageToggle.Click += (_, _) => ToggleStageWindow();

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                _screenCombo,
                UiHelpers.MakeIconOnlyButton(AppIconKey.Refresh, "Ekranları yenile", RefreshScreens, styleClass: "ghost", iconSize: 15, buttonSize: 32),
                _btnStageToggle
            }
        };

        var topBar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);
        topBar.Margin = new Thickness(0, 0, 0, 8);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // 2. TWO-FOCUS RESIZABLE WORKSPACE
        var bodyGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions
            {
                new ColumnDefinition(420, GridUnitType.Pixel) { MinWidth = 340, MaxWidth = 540 },
                new ColumnDefinition(6, GridUnitType.Pixel),
                new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 460 }
            }
        };

        // 2A. LEFT FOCUS: CUE FLOW + GO + OVERRIDES
        var leftDock = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };

        var addCueFlyout = new MenuFlyout();
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("Logo Bekleme Ekranı", () => AddQuickCue(CeremonyCueType.LogoHold), AppIconKey.LogoHold));
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("Saygı Duruşu & İstiklal Marşı", () => AddQuickCue(CeremonyCueType.MomentOfSilenceAndAnthem), AppIconKey.Flag));
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("Aktif Tasarımdan Slayt Ekle", InsertFromActiveDesign, AppIconKey.Presentation));
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("PPTX / .toren Dosyasından Slayt Ekle...", () => _ = ImportSlidesFileAsync(), AppIconKey.Upload));
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("Video Ekle (MP4 / WEBM / MKV)...", () => _ = PickAndAddMediaCueAsync(isVideo: true), AppIconKey.VideoDownload));
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("Ses / Fon Müziği Ekle (MP3 / WAV)...", () => _ = PickAndAddMediaCueAsync(isVideo: false), AppIconKey.Music));
        addCueFlyout.Items.Add(UiHelpers.MakeMenuItem("Ekran Karartma", () => AddQuickCue(CeremonyCueType.Blackout), AppIconKey.Blackout));

        var btnAddCue = UiHelpers.MakeDropdownButton(AppIconKey.Plus, "Öğe Ekle", addCueFlyout, "primary compact");
        var cueHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(btnAddCue, Dock.Right);
        cueHeader.Children.Add(btnAddCue);
        cueHeader.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { UiHelpers.SectionTitle("TÖREN AKIŞI"), _cueCountLbl }
        });
        Grid.SetRow(cueHeader, 0);
        leftDock.Children.Add(cueHeader);

        _cueListBox.SelectionChanged += (_, _) => OnCueSelectionChanged();
        _cueListBox.DoubleTapped += (_, _) =>
        {
            if (_cueListBox.SelectedIndex >= 0) ActivateCueLive(_cueListBox.SelectedIndex);
        };
        Grid.SetRow(_cueListBox, 1);
        leftDock.Children.Add(_cueListBox);

        var leftBottom = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };

        // Clean edit row with zero clipping
        var editRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        var btnMoveUp = UiHelpers.MakeIconOnlyButton(AppIconKey.ArrowUp, "Seçili öğeyi yukarı taşı", () => MoveSelectedCue(-1), styleClass: "ghost", iconSize: 14, buttonSize: 30);
        var btnMoveDown = UiHelpers.MakeIconOnlyButton(AppIconKey.ArrowDown, "Seçili öğeyi aşağı taşı", () => MoveSelectedCue(+1), styleClass: "ghost", iconSize: 14, buttonSize: 30);
        var btnEditCue = UiHelpers.MakeIconButton(AppIconKey.Edit, "Düzenle", "compact", () => _ = EditSelectedCueAsync(), "Seçili öğeyi düzenle", 13);
        var btnDelCue = UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", DeleteSelectedCue, "Seçili öğeyi akıştan sil", 13);
        btnMoveDown.Margin = new Thickness(4, 0, 0, 0);
        btnEditCue.Margin = new Thickness(6, 0, 6, 0);
        btnEditCue.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnMoveUp, 0);
        Grid.SetColumn(btnMoveDown, 1);
        Grid.SetColumn(btnEditCue, 2);
        Grid.SetColumn(btnDelCue, 3);
        editRow.Children.AddRange(new Control[] { btnMoveUp, btnMoveDown, btnEditCue, btnDelCue });
        leftBottom.Children.Add(editRow);

        // Contextual Slide Sub-deck Bar
        var slideNavRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var btnPrevSlide = UiHelpers.MakeIconButton(AppIconKey.ArrowLeft, "Önceki", "compact", () => StepSlide(-1), "Önceki slayt", 13);
        var btnNextSlide = UiHelpers.MakeIconButton(AppIconKey.ArrowRight, "Sonraki", "compact", () => StepSlide(+1), "Sonraki slayt", 13);
        _slidePosLabel.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(btnPrevSlide, 0);
        Grid.SetColumn(_slidePosLabel, 1);
        Grid.SetColumn(btnNextSlide, 2);
        slideNavRow.Children.AddRange(new Control[] { btnPrevSlide, _slidePosLabel, btnNextSlide });

        _slideJumpCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            int idx = _slideJumpCombo.SelectedIndex;
            if (idx >= 0) JumpToSlide(idx);
        };

        _slideDeckBox = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8),
            IsVisible = false,
            Child = new StackPanel { Spacing = 6, Children = { slideNavRow, _slideJumpCombo } }
        };
        _slideDeckBox[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
        _slideDeckBox[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();
        leftBottom.Children.Add(_slideDeckBox);

        // Primary Live Go Row
        var goRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var btnPrevCue = UiHelpers.MakeIconButton(AppIconKey.SkipPrev, "Önceki", null, () => StepCue(-1), "Önceki öğeye veya slayta geç (Sol / PageUp)", 14);
        var btnNextCue = UiHelpers.MakeIconButton(AppIconKey.SkipNext, "Sıradakine Geç", "primary", () => StepCue(+1), "Sıradaki öğeyi veya slaytı canlıya al (Boşluk / Sağ / PageDown)", 15);
        btnPrevCue.Height = 40;
        btnPrevCue.MinWidth = 104;
        btnNextCue.Height = 40;
        btnNextCue.Margin = new Thickness(8, 0, 0, 0);
        btnNextCue.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnPrevCue, 0);
        Grid.SetColumn(btnNextCue, 1);
        goRow.Children.Add(btnPrevCue);
        goRow.Children.Add(btnNextCue);
        leftBottom.Children.Add(goRow);

        var divider = new Border { Height = 1, Margin = new Thickness(0, 2) };
        divider[!Border.BackgroundProperty] = divider.GetResourceObservable("DividerBrush").ToBinding();
        leftBottom.Children.Add(divider);

        leftBottom.Children.Add(UiHelpers.SectionTitle("ANLIK SAHNE MÜDAHALE"));

        // 2x2 Quick Override Grid
        _btnBlackout = UiHelpers.MakeIconButton(AppIconKey.Blackout, "Karart (B)", "compact", () => ToggleBlackout(1), "Sahneyi siyaha al (B)", 13);
        _btnWhiteout = UiHelpers.MakeIconButton(AppIconKey.Whiteout, "Beyaz (W)", "compact", () => ToggleBlackout(2), "Sahneyi beyaza al (W)", 13);
        var btnHold = UiHelpers.MakeIconButton(AppIconKey.LogoHold, "Logo Bekleme (L)", "compact", ShowInstantLogoHold, "Logo bekleme ekranını göster (L)", 13);
        var btnQuickSilence = UiHelpers.MakeIconButton(AppIconKey.Flag, "Saygı Duruşu & Marş", "secondary compact", StartInstantSilenceAndAnthem, "Hızlı Saygı Duruşu ve İstiklal Marşı başlat", 13);
        _btnBlackout.HorizontalAlignment = HorizontalAlignment.Stretch;
        _btnWhiteout.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnHold.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnQuickSilence.HorizontalAlignment = HorizontalAlignment.Stretch;

        var overrideGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,8,*"),
            RowDefinitions = new RowDefinitions("Auto,6,Auto")
        };
        Grid.SetRow(_btnBlackout, 0); Grid.SetColumn(_btnBlackout, 0);
        Grid.SetRow(_btnWhiteout, 0); Grid.SetColumn(_btnWhiteout, 2);
        Grid.SetRow(btnHold, 2); Grid.SetColumn(btnHold, 0);
        Grid.SetRow(btnQuickSilence, 2); Grid.SetColumn(btnQuickSilence, 2);
        overrideGrid.Children.AddRange(new Control[] { _btnBlackout, _btnWhiteout, btnHold, btnQuickSilence });
        leftBottom.Children.Add(overrideGrid);

        // Stage-closed warning notice (prevents silent no-op confusion)
        var btnStartFromNotice = UiHelpers.MakeIconButton(AppIconKey.Play, "Sahneyi Başlat", "success compact", ToggleStageWindow, iconSize: 12);
        (_stageNoticeBanner, _stageNoticeIcon, _stageNoticeText) = UiHelpers.CreateStatusBanner(btnStartFromNotice);
        _stageNoticeBanner.IsVisible = false;
        leftBottom.Children.Add(_stageNoticeBanner);

        // Active Moment of Silence Banner
        var silenceRow = new DockPanel();
        var btnCancelSilence = UiHelpers.MakeIconButton(AppIconKey.Close, "İptal", "danger compact", () => _audio.CancelMomentOfSilence(), iconSize: 12);
        DockPanel.SetDock(btnCancelSilence, Dock.Right);
        silenceRow.Children.Add(btnCancelSilence);
        silenceRow.Children.Add(_silenceLbl);

        _silenceBanner = new Border
        {
            IsVisible = false,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new StackPanel { Spacing = 6, Children = { silenceRow, _silenceProgress } }
        };
        _silenceBanner[!Border.BackgroundProperty] = this.GetResourceObservable("DangerSoftBrush").ToBinding();
        _silenceBanner[!Border.BorderBrushProperty] = this.GetResourceObservable("DangerBrush").ToBinding();
        leftBottom.Children.Add(_silenceBanner);

        Grid.SetRow(leftBottom, 2);
        leftDock.Children.Add(leftBottom);

        var leftCard = UiHelpers.CreateCard(leftDock, 12);
        leftCard.Margin = new Thickness(0, 0, 2, 0);
        Grid.SetColumn(leftCard, 0);
        bodyGrid.Children.Add(leftCard);

        var splitter = new GridSplitter { Width = 6, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        bodyGrid.Children.Add(splitter);

        // 2B. RIGHT FOCUS: LIVE MONITOR + CONTEXTUAL VIDEO + 2-TAB OPERATOR PANEL
        var rightGrid = new Grid
        {
            Margin = new Thickness(2, 0, 0, 0),
            RowDefinitions = new RowDefinitions("*,Auto,Auto")
        };

        // Monitor Card
        _onAirPillText.Text = "HAZIRLIK MODU (SAHNE KAPALI)";
        _onAirPill = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _onAirDot, _onAirPillText }
            }
        };
        _onAirPill.Background = new SolidColorBrush(Color.Parse("#475569"));

        var timerRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                _liveClockLbl,
                new TextBlock { Text = "|", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                _elapsedLbl,
                UiHelpers.MakeIconOnlyButton(AppIconKey.Clock, "Kronometreyi başlat / duraklat", ToggleStopwatch, styleClass: "ghost", iconSize: 14, buttonSize: 28),
                UiHelpers.MakeIconOnlyButton(AppIconKey.Refresh, "Kronometreyi sıfırla", ResetStopwatch, styleClass: "ghost", iconSize: 14, buttonSize: 28)
            }
        };
        var monitorTopDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(timerRow, Dock.Right);
        monitorTopDock.Children.Add(timerRow);
        monitorTopDock.Children.Add(_onAirPill);

        var previewFrame = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(8),
            MinHeight = 185,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ClipToBounds = true,
            Child = _livePreviewImg
        };

        _nextCueLabel.Margin = new Thickness(0, 6, 0, 0);

        var monitorLayout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetRow(monitorTopDock, 0);
        Grid.SetRow(previewFrame, 1);
        Grid.SetRow(_nextCueLabel, 2);
        monitorLayout.Children.AddRange(new Control[] { monitorTopDock, previewFrame, _nextCueLabel });

        var monitorCard = UiHelpers.CreateCard(monitorLayout, 12);
        monitorCard.Margin = new Thickness(0, 0, 0, 6);
        Grid.SetRow(monitorCard, 0);
        rightGrid.Children.Add(monitorCard);

        // Contextual Video Strip (hidden unless video cue is selected/active)
        _btnVideoPlayPause = UiHelpers.MakeIconButton(AppIconKey.Play, "Oynat / Duraklat", "compact", () => _stageWindow?.PauseOrResumeVideo(), "Videoyu oynat veya duraklat", 13);
        var btnVideoStop = UiHelpers.MakeIconButton(AppIconKey.Stop, "Durdur", "danger compact", () => _stageWindow?.StopVideo(), "Videoyu durdur", 12);
        _videoSeekSlider.AddHandler(PointerPressedEvent, (_, _) => _seekingVideo = true, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _videoSeekSlider.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _seekingVideo = false;
            _stageWindow?.SeekVideoMs((long)_videoSeekSlider.Value);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _videoVolSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
                _stageWindow?.SetVideoVolume((int)Math.Round(_videoVolSlider.Value));
        };

        var videoVolIcon = AppIcons.Create(AppIconKey.Volume, 14);
        videoVolIcon[!VectorIcon.IconBrushProperty] = videoVolIcon.GetResourceObservable("MutedTextBrush").ToBinding();

        var videoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto") };
        _btnVideoPlayPause.Margin = new Thickness(0, 0, 6, 0);
        btnVideoStop.Margin = new Thickness(0, 0, 10, 0);
        _videoTimeLabel.Margin = new Thickness(10, 0, 10, 0);
        videoVolIcon.Margin = new Thickness(0, 0, 6, 0);
        Grid.SetColumn(_btnVideoPlayPause, 0);
        Grid.SetColumn(btnVideoStop, 1);
        Grid.SetColumn(_videoSeekSlider, 2);
        Grid.SetColumn(_videoTimeLabel, 3);
        Grid.SetColumn(videoVolIcon, 4);
        Grid.SetColumn(_videoVolSlider, 5);
        videoRow.Children.AddRange(new Control[] { _btnVideoPlayPause, btnVideoStop, _videoSeekSlider, _videoTimeLabel, videoVolIcon, _videoVolSlider });

        _videoCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children = { UiHelpers.SectionTitle("SAHNE VİDEO KONTROLÜ"), videoRow }
        }, 10);
        _videoCard.Margin = new Thickness(0, 0, 0, 6);
        _videoCard.IsVisible = false;
        Grid.SetRow(_videoCard, 1);
        rightGrid.Children.Add(_videoCard);

        // 2-Tab Operator Panel (Ses Mikseri | Prompter & KJ)
        var operatorTabs = new TabControl { Margin = new Thickness(0, 2, 0, 0) };
        operatorTabs.Items.Add(new TabItem
        {
            Header = UiHelpers.MakeTabHeader(AppIconKey.Sliders, "Ses Mikseri"),
            Content = BuildAudioMixerTab()
        });
        operatorTabs.Items.Add(new TabItem
        {
            Header = UiHelpers.MakeTabHeader(AppIconKey.Subtitles, "Prompter & KJ"),
            Content = BuildPrompterKjTab()
        });

        var operatorCard = UiHelpers.CreateCard(operatorTabs, 10);
        operatorCard.Margin = new Thickness(0);
        Grid.SetRow(operatorCard, 2);
        rightGrid.Children.Add(operatorCard);

        Grid.SetColumn(rightGrid, 2);
        bodyGrid.Children.Add(rightGrid);

        Grid.SetRow(bodyGrid, 1);
        root.Children.Add(bodyGrid);
        Content = root;

        // Keyboard shortcuts (ignored while typing or adjusting input controls)
        KeyDown += OnConsoleKeyDown;

        // Wire AudioEngine events
        _audio.StatusChanged += (msg, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _mainAudioTitle.Text = string.IsNullOrWhiteSpace(_audio.ActiveMainTitle) ? msg : _audio.ActiveMainTitle;
            RefreshMixerUi();
        });
        _audio.MainPositionChanged += (pos, len) => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _mainAudioTimeLbl.Text = len > 0
                ? $"{FormatMs(pos)} / {FormatMs(len)}"
                : FormatMs(pos);
        });
        _audio.MixerStateChanged += () => Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) RefreshMixerUi();
        });
        _audio.SilenceStarted += total => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _silenceBanner.IsVisible = true;
            _silenceProgress.Value = 0;
            _silenceLbl.Text = $"Saygı Duruşu: {FormatSeconds(total)}";
            _stageWindow?.ShowSilenceAndAnthem(_profile, false, total, total);
            UpdatePreviewMonitor();
        });
        _audio.SilenceTick += (rem, tot) => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _silenceLbl.Text = $"Saygı Duruşu Kalan: {FormatSeconds(rem)}";
            _silenceProgress.Value = tot > 0 ? (double)(tot - rem) / tot * 100.0 : 100.0;
            _stageWindow?.ShowSilenceAndAnthem(_profile, false, rem, tot);
            UpdatePreviewMonitor();
        });
        _audio.SilenceFinished += launchingAnthem => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _silenceBanner.IsVisible = false;
            if (launchingAnthem)
            {
                _stageWindow?.ShowSilenceAndAnthem(_profile, isAnthemPhase: true, 0, 1);
            }
            UpdatePreviewMonitor();
        });

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _uiTimer.Tick += (_, _) => OnUiTick();

        AttachedToVisualTree += (_, _) =>
        {
            _profile = SchoolProfileStore.Load();
            RefreshScreens();
            _uiTimer.Start();
            UpdatePreviewMonitor();
        };
        DetachedFromVisualTree += (_, _) => _uiTimer.Stop();

        RebuildCueList();
        if (_rundown.Cues.Count > 0) _cueListBox.SelectedIndex = 0;
        RefreshMixerUi();
        UpdateVideoCardVisibility();
        UpdatePreviewMonitor();
    }

    private Control BuildAudioMixerTab()
    {
        bool nativeOk = AudioEngine.IsNativeMixerAvailable;
        var badgeDot = AppIcons.Create(AppIconKey.Dot, 9);
        badgeDot[!VectorIcon.IconBrushProperty] = badgeDot.GetResourceObservable(nativeOk ? "SuccessBrush" : "WarningBrush").ToBinding();
        _mixerBadge.Text = nativeOk ? "Yerleşik LibVLC" : "Sistem Oynatıcı";
        _mixerBadge[!TextBlock.ForegroundProperty] = _mixerBadge.GetResourceObservable(nativeOk ? "SuccessBrush" : "WarningBrush").ToBinding();
        var badgeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { badgeDot, _mixerBadge }
        };

        var mainBtns = UiHelpers.MakeWrapRow(5, 4,
            UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Seç & Çal", "primary compact", () => _ = PickAndPlayAudioAsync(isBg: false), iconSize: 12),
            UiHelpers.MakeIconOnlyButton(AppIconKey.Pause, "Ana sesi oynat / duraklat", () => _audio.PauseOrResumeMain(), styleClass: "ghost", iconSize: 13, buttonSize: 28),
            UiHelpers.MakeIconOnlyButton(AppIconKey.Stop, "Ana sesi durdur", () => _audio.StopMain(), styleClass: "danger", iconSize: 12, buttonSize: 28),
            UiHelpers.MakeIconButton(AppIconKey.VolumeMute, "Yumuşak Kıs", "compact", () => _ = _audio.FadeOutMainAsync(1500), "1.5 saniyede yumuşakça kıs", 12));

        _mainVolSlider.Value = _audio.VolumePercent;
        _mainVolPctLbl.Text = $"%{_audio.VolumePercent}";
        _mainVolSlider.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == Slider.ValueProperty)
            {
                int val = (int)Math.Round(_mainVolSlider.Value);
                _mainVolPctLbl.Text = $"%{val}";
                _audio.SetMainVolume(val);
            }
        };

        var mainVolIcon = AppIcons.Create(AppIconKey.Volume, 14);
        mainVolIcon[!VectorIcon.IconBrushProperty] = mainVolIcon.GetResourceObservable("MutedTextBrush").ToBinding();
        var mainVolRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        mainVolIcon.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(mainVolIcon, 0);
        Grid.SetColumn(_mainVolSlider, 1);
        Grid.SetColumn(_mainVolPctLbl, 2);
        mainVolRow.Children.AddRange(new Control[] { mainVolIcon, _mainVolSlider, _mainVolPctLbl });

        var mainTimeRow = new DockPanel();
        DockPanel.SetDock(_mainAudioTimeLbl, Dock.Right);
        mainTimeRow.Children.Add(_mainAudioTimeLbl);
        mainTimeRow.Children.Add(_mainAudioTitle);

        var mainPanel = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new DockPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "Ana Ses Kanalı", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Classes = { "muted" } }
                        }
                    },
                    mainTimeRow,
                    mainBtns,
                    mainVolRow
                }
            }
        };
        mainPanel[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
        mainPanel[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();

        _btnDuck = UiHelpers.MakeIconButton(AppIconKey.VolumeMute, "Kıs (Duck)", "compact", () => _audio.SetDuckingActive(!_audio.IsDuckingActive), "Konuşmacı mikrofonu için fon sesini geçici kıs", 12);

        var bgBtns = UiHelpers.MakeWrapRow(5, 4,
            UiHelpers.MakeIconButton(AppIconKey.Music, "Fon Seç", "compact", () => _ = PickAndPlayAudioAsync(isBg: true), iconSize: 12),
            UiHelpers.MakeIconOnlyButton(AppIconKey.Pause, "Fon müziğini oynat / duraklat", () => _audio.PauseOrResumeBackground(), styleClass: "ghost", iconSize: 13, buttonSize: 28),
            UiHelpers.MakeIconOnlyButton(AppIconKey.Stop, "Fon müziğini durdur", () => _audio.StopBackgroundMusic(), styleClass: "danger", iconSize: 12, buttonSize: 28),
            UiHelpers.MakeIconButton(AppIconKey.VolumeMute, "Kıs", "compact", () => _ = _audio.FadeOutBackgroundAsync(1800), "Fon müziğini yumuşakça kıs", 12),
            _btnDuck);

        _bgVolSlider.Value = _audio.BackgroundVolumePercent;
        _bgVolPctLbl.Text = $"%{_audio.BackgroundVolumePercent}";
        _bgVolSlider.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == Slider.ValueProperty)
            {
                int val = (int)Math.Round(_bgVolSlider.Value);
                _bgVolPctLbl.Text = $"%{val}";
                _audio.SetBackgroundVolume(val);
            }
        };

        var bgVolIcon = AppIcons.Create(AppIconKey.Music, 14);
        bgVolIcon[!VectorIcon.IconBrushProperty] = bgVolIcon.GetResourceObservable("MutedTextBrush").ToBinding();
        var bgVolRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        bgVolIcon.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(bgVolIcon, 0);
        Grid.SetColumn(_bgVolSlider, 1);
        Grid.SetColumn(_bgVolPctLbl, 2);
        bgVolRow.Children.AddRange(new Control[] { bgVolIcon, _bgVolSlider, _bgVolPctLbl });

        var bgHeader = new DockPanel();
        DockPanel.SetDock(badgeRow, Dock.Right);
        bgHeader.Children.Add(badgeRow);
        bgHeader.Children.Add(new TextBlock { Text = "Fon Müziği (Döngü)", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });

        var bgPanel = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { bgHeader, _bgAudioTitle, bgBtns, bgVolRow }
            }
        };
        bgPanel[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
        bgPanel[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();

        var mixerCols = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        Grid.SetColumn(mainPanel, 0);
        Grid.SetColumn(bgPanel, 2);
        mixerCols.Children.Add(mainPanel);
        mixerCols.Children.Add(bgPanel);

        // Collapsed-by-default default silence & anthem audio settings
        _defSilenceBox.Text = _rundown.DefaultSilenceAudioPath;
        _defSilenceBox.TextChanged += (_, _) => { if (!_syncing) _rundown.DefaultSilenceAudioPath = _defSilenceBox.Text ?? string.Empty; };
        _defAnthemBox.Text = _rundown.DefaultAnthemPath;
        _defAnthemBox.TextChanged += (_, _) => { if (!_syncing) _rundown.DefaultAnthemPath = _defAnthemBox.Text ?? string.Empty; };

        var defaultsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*,12,Auto") };
        var silenceRow = MakeAudioPickerRow("Siren / Ti Sesi", _defSilenceBox);
        var anthemRow = MakeAudioPickerRow("İstiklal Marşı", _defAnthemBox);
        var secRow = UiHelpers.MakeLabeled("Süre (sn)", _defSilenceSecSpin, 2);
        Grid.SetColumn(silenceRow, 0);
        Grid.SetColumn(anthemRow, 2);
        Grid.SetColumn(secRow, 4);
        defaultsGrid.Children.AddRange(new Control[] { silenceRow, anthemRow, secRow });

        var defaultsExpander = new Expander
        {
            Header = "Saygı Duruşu & İstiklal Marşı Varsayılan Sesleri",
            IsExpanded = false,
            Content = defaultsGrid
        };

        return new ScrollViewer
        {
            MaxHeight = 250,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Spacing = 8,
                Margin = new Thickness(0, 6, 0, 0),
                Children = { mixerCols, defaultsExpander }
            }
        };
    }

    private Control BuildPrompterKjTab()
    {
        var prompterHdr = new DockPanel();
        var fontBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                UiHelpers.MakeButton("A-", "compact", () => AdjustPrompterFont(-2)),
                UiHelpers.MakeButton("A+", "compact", () => AdjustPrompterFont(+2))
            }
        };
        DockPanel.SetDock(fontBtns, Dock.Right);
        prompterHdr.Children.Add(fontBtns);
        prompterHdr.Children.Add(new TextBlock { Text = "Sunucu Prompteri", FontSize = 12, FontWeight = FontWeight.SemiBold, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });

        _prompterBox.FontSize = _prompterFontSize;
        _prompterBox.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            var cue = SelectedOrLiveCue();
            if (cue is not null) cue.PrompterNotes = _prompterBox.Text ?? string.Empty;
        };

        var prompterPanel = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { prompterHdr, _prompterBox }
            }
        };
        prompterPanel[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
        prompterPanel[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();

        var btnFillKj = UiHelpers.MakeIconButton(AppIconKey.Download, "Öğeden Doldur", "compact", FillKjFromSelectedCue, "Seçili öğenin konuşmacı bilgisini al", 13);
        _btnKjToggle = new Button
        {
            Classes = { "primary", "compact" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { AppIcons.Create(AppIconKey.Subtitles, 13), _kjToggleText }
            }
        };
        _btnKjToggle.Click += (_, _) => ToggleKj();

        var kjPanel = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "Konuşmacı Alt Yazısı (KJ)", FontSize = 12, FontWeight = FontWeight.SemiBold, Classes = { "muted" } },
                    UiHelpers.MakeLabeled("Başlık / İsim", _kjTitleBox, 3),
                    UiHelpers.MakeLabeled("Unvan / Görev", _kjSubBox, 3),
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { btnFillKj, _btnKjToggle }
                    }
                }
            }
        };
        kjPanel[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
        kjPanel[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();

        var cols = new Grid { ColumnDefinitions = new ColumnDefinitions("1.35*,10,*"), Margin = new Thickness(0, 6, 0, 0) };
        Grid.SetColumn(prompterPanel, 0);
        Grid.SetColumn(kjPanel, 2);
        cols.Children.Add(prompterPanel);
        cols.Children.Add(kjPanel);
        return cols;
    }

    private void OnConsoleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None) return;
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (e.Source is TextBox or ComboBox or NumericUpDown or Slider ||
            focused is TextBox or ComboBox or NumericUpDown or Slider)
            return;

        switch (e.Key)
        {
            case Key.B:
                ToggleBlackout(1);
                e.Handled = true;
                break;
            case Key.W:
                ToggleBlackout(2);
                e.Handled = true;
                break;
            case Key.L:
                ShowInstantLogoHold();
                e.Handled = true;
                break;
            case Key.Space:
            case Key.Right:
            case Key.PageDown:
                StepCue(+1);
                e.Handled = true;
                break;
            case Key.Left:
            case Key.PageUp:
                StepCue(-1);
                e.Handled = true;
                break;
        }
    }

    public void LoadRundown(CeremonyRundown rundown, string? sourcePath = null)
    {
        _rundown = rundown;
        _currentPackagePath = sourcePath ?? string.Empty;
        _liveCueIndex = -1;
        _selectedSlideIndex = 0;

        _syncing = true;
        _rundownTitleBox.Text = _rundown.Title;
        _defSilenceBox.Text = _rundown.DefaultSilenceAudioPath;
        _defAnthemBox.Text = _rundown.DefaultAnthemPath;
        _syncing = false;

        RebuildCueList();
        if (_rundown.Cues.Count > 0) _cueListBox.SelectedIndex = 0;
        UpdateVideoCardVisibility();
        UpdatePreviewMonitor();
    }

    public void AddSlideDeckCue(string title, List<SlideData> slides)
    {
        var cue = new CeremonyCue
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Sunum" : title,
            Type = CeremonyCueType.SlideDeck,
            Slides = slides.Select(s => s.Clone(true)).ToList()
        };
        _rundown.Cues.Add(cue);
        RebuildCueList();
        _cueListBox.SelectedIndex = _rundown.Cues.Count - 1;
    }

    public void AddMediaCue(string filePath, bool isVideo)
    {
        var cue = new CeremonyCue
        {
            Title = Path.GetFileNameWithoutExtension(filePath),
            Type = isVideo ? CeremonyCueType.Video : CeremonyCueType.Audio,
            MediaPath = filePath
        };
        _rundown.Cues.Add(cue);
        RebuildCueList();
        _cueListBox.SelectedIndex = _rundown.Cues.Count - 1;
    }

    private StackPanel MakeAudioPickerRow(string label, TextBox box)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var btnPick = UiHelpers.MakeButton("Seç", "compact", async () =>
        {
            var path = await UiHelpers.PickOpenFileAsync(this, label, ("Ses Dosyaları", UiHelpers.ShortAudioPatterns));
            if (!string.IsNullOrEmpty(path)) box.Text = path;
        });
        var btnPlay = UiHelpers.MakeIconOnlyButton(AppIconKey.Play, $"{label} test çal", () => _audio.PlayFile(box.Text ?? string.Empty, label), styleClass: "success", iconSize: 12, buttonSize: 28);
        btnPick.Margin = new Thickness(4, 0, 4, 0);
        Grid.SetColumn(box, 0);
        Grid.SetColumn(btnPick, 1);
        Grid.SetColumn(btnPlay, 2);
        row.Children.AddRange(new Control[] { box, btnPick, btnPlay });
        return new StackPanel { Spacing = 2, Children = { new TextBlock { Text = label, FontSize = 11, Classes = { "muted" } }, row } };
    }

    private void RefreshScreens()
    {
        var top = TopLevel.GetTopLevel(this) as Window;
        _detectedScreens = top?.Screens.All.ToList() ?? new List<Screen>();

        var items = new List<string>();
        int defaultIdx = -1;
        for (int i = 0; i < _detectedScreens.Count; i++)
        {
            var s = _detectedScreens[i];
            var tag = s.IsPrimary ? "(Ana Ekran)" : "[Projeksiyon]";
            items.Add($"Ekran {i + 1}: {s.Bounds.Width}×{s.Bounds.Height} {tag}");
            if (!s.IsPrimary && defaultIdx < 0) defaultIdx = i;
        }
        items.Add("Pencere Modu (960×540 Test)");

        _screenCombo.ItemsSource = items;
        _screenCombo.SelectedIndex = defaultIdx >= 0 ? defaultIdx : items.Count - 1;
    }

    private void ShowStageClosedNotice(string actionName)
    {
        UiHelpers.ApplyStatusBanner(
            _stageNoticeBanner,
            _stageNoticeText,
            $"{actionName} için önce sahne ekranını başlatın.",
            StatusBannerKind.Warning,
            _stageNoticeIcon);
        _stageNoticeBanner.IsVisible = true;
    }

    private void ToggleStageWindow()
    {
        if (_stageWindow is not null)
        {
            _stageWindow.Close();
            return;
        }

        _stageNoticeBanner.IsVisible = false;
        _profile = SchoolProfileStore.Load();
        var win = new StageProjectionWindow();
        win.StageStateChanged += () => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            RefreshStageStatusUi();
            UpdatePreviewMonitor();
        });
        win.StageNavigationRequested += delta => Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) StepCue(delta);
        });
        win.VideoPositionChanged += (pos, len) => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || _seekingVideo) return;
            if (len > 0)
            {
                _videoSeekSlider.Maximum = len;
                _videoSeekSlider.Value = Math.Clamp(pos, 0, len);
                _videoTimeLabel.Text = $"{FormatMs(pos)} / {FormatMs(len)}";
            }
        });
        win.Closed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            _stageWindow = null;
            if (!_disposed)
            {
                RefreshStageStatusUi();
                UpdatePreviewMonitor();
            }
        });

        _stageWindow = win;

        int sel = _screenCombo.SelectedIndex;
        bool isWindowed = sel < 0 || sel >= _detectedScreens.Count;
        var screen = isWindowed ? null : _detectedScreens[sel];
        win.ShowOnScreen(screen, fullScreen: !isWindowed);

        if (_liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count)
            ActivateCueLive(_liveCueIndex);
        else
            win.ShowLogoHold(_profile, _rundown.Title, _profile.SchoolName);

        RefreshStageStatusUi();
        UpdateVideoCardVisibility();
        UpdatePreviewMonitor();
    }

    private void RefreshStageStatusUi()
    {
        bool open = _stageWindow is not null;
        if (open) _stageNoticeBanner.IsVisible = false;

        _stageToggleIcon.IconKey = open ? AppIconKey.Stop : AppIconKey.Play;
        _stageToggleText.Text = open ? "Sahneyi Kapat" : "Sahneyi Başlat";
        _btnStageToggle.Classes.Clear();
        _btnStageToggle.Classes.Add(open ? "danger" : "success");

        if (!open)
        {
            _onAirPillText.Text = "HAZIRLIK MODU (SAHNE KAPALI)";
            _onAirPill.Background = new SolidColorBrush(Color.Parse("#475569"));
        }
        else if (_stageWindow!.BlackoutMode == 1)
        {
            _onAirPillText.Text = "YAYINDA — KARARTMA (SİYAH)";
            _onAirPill.Background = new SolidColorBrush(Color.Parse("#111827"));
        }
        else if (_stageWindow.BlackoutMode == 2)
        {
            _onAirPillText.Text = "YAYINDA — BEYAZ EKRAN";
            _onAirPill.Background = new SolidColorBrush(Color.Parse("#475569"));
        }
        else
        {
            _onAirPillText.Text = "SAHNE YAYINDA (CANLI)";
            _onAirPill.Background = UiHelpers.GetBrush(this, "DangerBrush", "#DC2626");
        }

        _btnBlackout.Classes.Clear();
        _btnBlackout.Classes.Add("compact");
        if (_stageWindow?.BlackoutMode == 1) _btnBlackout.Classes.Add("danger");

        _btnWhiteout.Classes.Clear();
        _btnWhiteout.Classes.Add("compact");
        if (_stageWindow?.BlackoutMode == 2) _btnWhiteout.Classes.Add("primary");

        _kjToggleText.Text = (_stageWindow?.IsKjVisible ?? false) ? "KJ Gizle" : "KJ Göster";
    }

    private void UpdateVideoCardVisibility()
    {
        var activeCue = (_liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count)
            ? _rundown.Cues[_liveCueIndex]
            : SelectedOrLiveCue();
        _videoCard.IsVisible = activeCue?.Type == CeremonyCueType.Video;
    }

    private void RebuildCueList()
    {
        int prevSel = _cueListBox.SelectedIndex;
        bool prev = _syncing;
        _syncing = true;

        var items = new List<ListBoxItem>(_rundown.Cues.Count);
        for (int i = 0; i < _rundown.Cues.Count; i++)
        {
            var c = _rundown.Cues[i];
            bool isLive = i == _liveCueIndex;
            var badgeText = CeremonyCue.GetTypeShortBadge(c.Type);

            Control indexCtrl;
            if (isLive)
            {
                var liveIcon = AppIcons.Create(AppIconKey.Play, 12);
                liveIcon[!VectorIcon.IconBrushProperty] = liveIcon.GetResourceObservable("DangerBrush").ToBinding();
                indexCtrl = liveIcon;
            }
            else
            {
                indexCtrl = new TextBlock
                {
                    Text = $"{i + 1}.",
                    FontSize = 11.5,
                    Classes = { "muted" },
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }

            var (pillBgKey, pillFgKey) = c.Type switch
            {
                CeremonyCueType.MomentOfSilenceAndAnthem => ("DangerSoftBrush", "DangerBrush"),
                CeremonyCueType.SlideDeck => ("AccentSoftBrush", "AccentTextBrush"),
                CeremonyCueType.Video => ("WarningSoftBrush", "WarningBrush"),
                CeremonyCueType.Audio => ("SuccessSoftBrush", "SuccessBrush"),
                _ => ("SurfaceAltBrush", "MutedTextBrush")
            };

            var typePill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = badgeText,
                    FontSize = 9.5,
                    FontWeight = FontWeight.Bold
                }.Also(tb => tb[!TextBlock.ForegroundProperty] = tb.GetResourceObservable(pillFgKey).ToBinding())
            };
            typePill[!Border.BackgroundProperty] = typePill.GetResourceObservable(pillBgKey).ToBinding();

            var titleTb = new TextBlock
            {
                Text = c.Title,
                FontSize = 12.5,
                FontWeight = isLive ? FontWeight.Bold : FontWeight.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(titleTb, $"{i + 1}. {c.Title}");

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("22,Auto,*,Auto")
            };
            Grid.SetColumn(indexCtrl, 0);
            Grid.SetColumn(typePill, 1);
            Grid.SetColumn(titleTb, 2);
            row.Children.AddRange(new Control[] { indexCtrl, typePill, titleTb });

            if (c.Type == CeremonyCueType.SlideDeck && c.Slides.Count > 0)
            {
                var slideCountTb = new TextBlock
                {
                    Text = $"{c.Slides.Count} slayt",
                    FontSize = 10.5,
                    Classes = { "muted" },
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(slideCountTb, 3);
                row.Children.Add(slideCountTb);
            }

            items.Add(new ListBoxItem
            {
                Content = row,
                Padding = new Thickness(6, 6)
            });
        }

        _cueListBox.ItemsSource = items;
        if (prevSel >= 0 && prevSel < items.Count) _cueListBox.SelectedIndex = prevSel;
        _cueCountLbl.Text = $"({_rundown.Cues.Count})";
        _syncing = prev;

        UpdateNextCueSummary();
        UpdateVideoCardVisibility();
    }

    private CeremonyCue? SelectedOrLiveCue()
    {
        int idx = _cueListBox.SelectedIndex;
        if (idx >= 0 && idx < _rundown.Cues.Count) return _rundown.Cues[idx];
        if (_liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count) return _rundown.Cues[_liveCueIndex];
        return null;
    }

    private void OnCueSelectionChanged()
    {
        if (_syncing) return;
        var cue = SelectedOrLiveCue();
        _syncing = true;
        _prompterBox.Text = cue?.PrompterNotes ?? string.Empty;
        _syncing = false;

        RefreshSlideDeckControls(cue);
        UpdateNextCueSummary();
        UpdateVideoCardVisibility();
        if (_stageWindow is null) UpdatePreviewMonitor();
    }

    private void RefreshSlideDeckControls(CeremonyCue? cue)
    {
        if (cue is null || cue.Type != CeremonyCueType.SlideDeck || cue.Slides.Count == 0)
        {
            _slideDeckBox.IsVisible = false;
            return;
        }

        _slideDeckBox.IsVisible = true;
        _selectedSlideIndex = Math.Clamp(_selectedSlideIndex, 0, cue.Slides.Count - 1);
        _slidePosLabel.Text = $"Slayt {_selectedSlideIndex + 1} / {cue.Slides.Count}";

        bool prev = _syncing;
        _syncing = true;
        _slideJumpCombo.ItemsSource = cue.Slides.Select((s, i) => $"{i + 1}. {s.Title}").ToList();
        _slideJumpCombo.SelectedIndex = _selectedSlideIndex;
        _syncing = prev;
    }

    private void StepSlide(int delta)
    {
        var cue = (_liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count)
            ? _rundown.Cues[_liveCueIndex]
            : SelectedOrLiveCue();
        if (cue is null || cue.Type != CeremonyCueType.SlideDeck || cue.Slides.Count == 0) return;

        int next = _selectedSlideIndex + delta;
        if (next < 0) next = 0;
        if (next >= cue.Slides.Count) return;

        JumpToSlide(next);
    }

    private void JumpToSlide(int slideIdx)
    {
        var cue = (_liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count)
            ? _rundown.Cues[_liveCueIndex]
            : SelectedOrLiveCue();
        if (cue is null || cue.Type != CeremonyCueType.SlideDeck || cue.Slides.Count == 0) return;

        _selectedSlideIndex = Math.Clamp(slideIdx, 0, cue.Slides.Count - 1);
        RefreshSlideDeckControls(cue);

        if (_stageWindow is not null)
            _stageWindow.ShowSlide(cue.Slides[_selectedSlideIndex]);

        var notes = cue.Slides[_selectedSlideIndex].SpeakerNotes;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            _syncing = true;
            _prompterBox.Text = notes;
            _syncing = false;
        }
        UpdatePreviewMonitor();
    }

    private void StepCue(int delta)
    {
        if (_rundown.Cues.Count == 0) return;

        if (delta > 0 && _liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count)
        {
            var cur = _rundown.Cues[_liveCueIndex];
            if (cur.Type == CeremonyCueType.SlideDeck && _selectedSlideIndex + 1 < cur.Slides.Count)
            {
                JumpToSlide(_selectedSlideIndex + 1);
                return;
            }
        }
        else if (delta < 0 && _liveCueIndex >= 0 && _liveCueIndex < _rundown.Cues.Count)
        {
            var cur = _rundown.Cues[_liveCueIndex];
            if (cur.Type == CeremonyCueType.SlideDeck && _selectedSlideIndex > 0)
            {
                JumpToSlide(_selectedSlideIndex - 1);
                return;
            }
        }

        int target = _liveCueIndex < 0 ? 0 : Math.Clamp(_liveCueIndex + delta, 0, _rundown.Cues.Count - 1);
        ActivateCueLive(target);
    }

    private void ActivateCueLive(int index)
    {
        if (index < 0 || index >= _rundown.Cues.Count) return;

        _liveCueIndex = index;
        _selectedSlideIndex = 0;
        var cue = _rundown.Cues[index];

        _syncing = true;
        _cueListBox.SelectedIndex = index;
        _prompterBox.Text = cue.PrompterNotes;
        _syncing = false;

        RebuildCueList();
        RefreshSlideDeckControls(cue);

        if (_audio.IsSilenceActive && cue.Type != CeremonyCueType.MomentOfSilenceAndAnthem)
            _audio.CancelMomentOfSilence();

        if (!_ceremonyWatch.IsRunning && _stageWindow is not null)
            _ceremonyWatch.Start();

        if (cue.AutoShowKj && (!string.IsNullOrWhiteSpace(cue.SpeakerOrKjTitle) || !string.IsNullOrWhiteSpace(cue.SpeakerOrKjSubtitle)))
        {
            _kjTitleBox.Text = cue.SpeakerOrKjTitle;
            _kjSubBox.Text = cue.SpeakerOrKjSubtitle;
            _stageWindow?.SetLowerThird(cue.SpeakerOrKjTitle, cue.SpeakerOrKjSubtitle, visible: true);
        }

        switch (cue.Type)
        {
            case CeremonyCueType.LogoHold:
                _stageWindow?.SetBlackoutMode(0);
                _stageWindow?.ShowLogoHold(_profile,
                    string.IsNullOrWhiteSpace(cue.HoldHeading) ? cue.Title : cue.HoldHeading,
                    cue.HoldSubheading);
                break;

            case CeremonyCueType.MomentOfSilenceAndAnthem:
                _stageWindow?.SetBlackoutMode(0);
                var silPath = !string.IsNullOrWhiteSpace(cue.SilenceAudioPath)
                    ? cue.SilenceAudioPath
                    : _rundown.DefaultSilenceAudioPath;
                var antPath = !string.IsNullOrWhiteSpace(cue.AnthemAudioPath)
                    ? cue.AnthemAudioPath
                    : _rundown.DefaultAnthemPath;
                _audio.StartMomentOfSilence(Math.Clamp(cue.SilenceDurationSeconds, 5, 600), silPath, antPath);
                _stageWindow?.ShowSilenceAndAnthem(_profile, false, cue.SilenceDurationSeconds, cue.SilenceDurationSeconds);
                break;

            case CeremonyCueType.SlideDeck:
                _stageWindow?.SetBlackoutMode(0);
                if (cue.Slides.Count > 0)
                {
                    _stageWindow?.ShowSlide(cue.Slides[0]);
                    if (!string.IsNullOrWhiteSpace(cue.Slides[0].SpeakerNotes))
                    {
                        _syncing = true;
                        _prompterBox.Text = cue.Slides[0].SpeakerNotes;
                        _syncing = false;
                    }
                }
                else
                {
                    _stageWindow?.ShowLogoHold(_profile, cue.Title, "Bu sunum öğesinde henüz slayt yok");
                }
                break;

            case CeremonyCueType.Video:
                _stageWindow?.SetBlackoutMode(0);
                _stageWindow?.ShowVideo(cue.MediaPath, cue.Title, cue.LoopMedia, (int)Math.Round(_videoVolSlider.Value));
                break;

            case CeremonyCueType.Audio:
                if (!string.IsNullOrWhiteSpace(cue.MediaPath))
                {
                    if (cue.PlayAudioAsBackground)
                        _audio.PlayBackgroundMusic(cue.MediaPath, cue.Title, cue.LoopMedia);
                    else
                        _audio.PlayFile(cue.MediaPath, cue.Title);
                }
                break;

            case CeremonyCueType.Blackout:
                _stageWindow?.SetBlackoutMode(1);
                break;
        }

        RefreshStageStatusUi();
        UpdateVideoCardVisibility();
        UpdatePreviewMonitor();
    }

    private void UpdateNextCueSummary()
    {
        int nextIdx = _liveCueIndex >= 0 ? _liveCueIndex + 1 : Math.Max(0, _cueListBox.SelectedIndex);
        string msg;
        if (_rundown.Cues.Count == 0)
        {
            msg = "Akışta öğe yok.";
        }
        else if (_liveCueIndex < 0)
        {
            var first = _rundown.Cues[0];
            msg = $"Başlamaya Hazır  •  İlk Öğe: [{CeremonyCue.GetTypeDisplayName(first.Type)}] {first.Title}";
        }
        else if (nextIdx < _rundown.Cues.Count)
        {
            var next = _rundown.Cues[nextIdx];
            msg = $"Sıradaki ({nextIdx + 1}/{_rundown.Cues.Count}): [{CeremonyCue.GetTypeDisplayName(next.Type)}] {next.Title}";
        }
        else
        {
            msg = "Akışın son öğesi yayında.";
        }

        _nextCueLabel.Text = msg;
        ToolTip.SetTip(_nextCueLabel, msg);
    }

    private void ToggleBlackout(int targetMode)
    {
        if (_stageWindow is null)
        {
            ShowStageClosedNotice(targetMode == 1 ? "Ekranı karartmak" : "Beyaz ekran göstermek");
            return;
        }
        int next = _stageWindow.BlackoutMode == targetMode ? 0 : targetMode;
        _stageWindow.SetBlackoutMode(next);
        RefreshStageStatusUi();
        UpdatePreviewMonitor();
    }

    private void ShowInstantLogoHold()
    {
        if (_stageWindow is null)
        {
            ShowStageClosedNotice("Logo bekleme ekranı");
            return;
        }
        _stageWindow.SetBlackoutMode(0);
        _stageWindow.ShowLogoHold(_profile, _rundown.Title, _profile.SchoolName);
        RefreshStageStatusUi();
        UpdatePreviewMonitor();
    }

    private void StartInstantSilenceAndAnthem()
    {
        int sec = (int)(_defSilenceSecSpin.Value ?? 60);
        _stageWindow?.SetBlackoutMode(0);
        _audio.StartMomentOfSilence(sec, _defSilenceBox.Text, _defAnthemBox.Text);
    }

    private void FillKjFromSelectedCue()
    {
        var cue = SelectedOrLiveCue();
        if (cue is null) return;
        _kjTitleBox.Text = cue.SpeakerOrKjTitle;
        _kjSubBox.Text = cue.SpeakerOrKjSubtitle;
    }

    private void ToggleKj()
    {
        if (_stageWindow is null)
        {
            ShowStageClosedNotice("KJ alt yazısını göstermek");
            return;
        }
        bool next = !_stageWindow.IsKjVisible;
        _stageWindow.SetLowerThird(_kjTitleBox.Text ?? string.Empty, _kjSubBox.Text ?? string.Empty, next);
        RefreshStageStatusUi();
        UpdatePreviewMonitor();
    }

    private void AdjustPrompterFont(int delta)
    {
        _prompterFontSize = Math.Clamp(_prompterFontSize + delta, 12, 40);
        _prompterBox.FontSize = _prompterFontSize;
    }

    private void ToggleStopwatch()
    {
        if (_ceremonyWatch.IsRunning) _ceremonyWatch.Stop();
        else _ceremonyWatch.Start();
    }

    private void ResetStopwatch()
    {
        _ceremonyWatch.Reset();
        _elapsedLbl.Text = "00:00:00";
    }

    private void OnUiTick()
    {
        _liveClockLbl.Text = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var el = _ceremonyWatch.Elapsed;
        _elapsedLbl.Text = $"{(int)el.TotalHours:D2}:{el.Minutes:D2}:{el.Seconds:D2}";
    }

    private void RefreshMixerUi()
    {
        _syncing = true;
        _mainVolSlider.Value = _audio.VolumePercent;
        _mainVolPctLbl.Text = $"%{_audio.VolumePercent}";
        _bgVolSlider.Value = _audio.BackgroundVolumePercent;
        _bgVolPctLbl.Text = $"%{_audio.BackgroundVolumePercent}";
        _syncing = false;

        _bgAudioTitle.Text = _audio.IsBackgroundPlaying
            ? (_audio.IsBackgroundPaused ? $"Duraklatıldı: {_audio.ActiveBackgroundTitle}" : $"Döngüde: {_audio.ActiveBackgroundTitle}")
            : "Kapalı";

        _btnDuck.Classes.Clear();
        _btnDuck.Classes.Add("compact");
        if (_audio.IsDuckingActive) _btnDuck.Classes.Add("primary");
    }

    private void UpdatePreviewMonitor()
    {
        if (_disposed) return;

        SKBitmap bmp;
        if (_stageWindow is not null)
        {
            bmp = _stageWindow.RenderPreviewBitmap(640, 360);
        }
        else
        {
            var cue = SelectedOrLiveCue();
            if (cue is null)
            {
                bmp = StageRenderer.RenderLogoHoldBitmap(_profile, _rundown.Title, _profile.SchoolName, 640, 360);
            }
            else
            {
                bmp = cue.Type switch
                {
                    CeremonyCueType.SlideDeck when cue.Slides.Count > 0 =>
                        SlideRenderer.RenderSlideToBitmap(
                            cue.Slides[Math.Clamp(_selectedSlideIndex, 0, cue.Slides.Count - 1)],
                            640,
                            (int)Math.Max(1, Math.Round(640.0 * cue.Slides[0].Height / Math.Max(1.0, cue.Slides[0].Width)))),
                    CeremonyCueType.MomentOfSilenceAndAnthem =>
                        StageRenderer.RenderSilenceOrAnthemBitmap(_profile, false, cue.SilenceDurationSeconds, cue.SilenceDurationSeconds, 640, 360),
                    CeremonyCueType.Video =>
                        StageRenderer.RenderVideoPlaceholderBitmap(cue.Title, Path.GetFileName(cue.MediaPath), 640, 360),
                    CeremonyCueType.Blackout =>
                        CreateSolidPreview(640, 360, SKColors.Black),
                    _ =>
                        StageRenderer.RenderLogoHoldBitmap(_profile,
                            string.IsNullOrWhiteSpace(cue.HoldHeading) ? cue.Title : cue.HoldHeading,
                            cue.HoldSubheading, 640, 360)
                };
            }
        }

        using (bmp)
        {
            var nextBmp = UiHelpers.ToAvaloniaBitmap(bmp);
            var old = _previewBitmap;
            _previewBitmap = nextBmp;
            _livePreviewImg.Source = nextBmp;
            old?.Dispose();
        }
    }

    private static SKBitmap CreateSolidPreview(int w, int h, SKColor color)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Clear(color);
        return bmp;
    }

    private void AddQuickCue(CeremonyCueType type)
    {
        var cue = new CeremonyCue
        {
            Title = CeremonyCue.GetTypeDisplayName(type),
            Type = type,
            HoldHeading = type == CeremonyCueType.LogoHold ? _rundown.Title : string.Empty,
            HoldSubheading = type == CeremonyCueType.LogoHold ? _profile.SchoolName : string.Empty,
            SilenceAudioPath = type == CeremonyCueType.MomentOfSilenceAndAnthem ? _rundown.DefaultSilenceAudioPath : string.Empty,
            AnthemAudioPath = type == CeremonyCueType.MomentOfSilenceAndAnthem ? _rundown.DefaultAnthemPath : string.Empty
        };
        _rundown.Cues.Add(cue);
        RebuildCueList();
        _cueListBox.SelectedIndex = _rundown.Cues.Count - 1;
    }

    private async void InsertFromActiveDesign()
    {
        var slides = _activeDesignSlidesProvider?.Invoke();
        if (slides is null || slides.Count == 0)
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Aktif Tasarım Bulunamadı", "Açık bir Sunum / Tasarım sekmesi bulunamadı.");
            return;
        }
        AddSlideDeckCue("Aktif Tasarım Sunumu", slides);
    }

    private async Task ImportSlidesFileAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Sunum Dosyası Ekle (.toren / .pptx)",
            ("Sunumlar", UiHelpers.SlideDeckPatterns));
        if (string.IsNullOrEmpty(path)) return;

        if (CeremonyPackageSerializer.ImportSlidesIntoCue(path, out var cue, out var err))
        {
            _rundown.Cues.Add(cue);
            RebuildCueList();
            _cueListBox.SelectedIndex = _rundown.Cues.Count - 1;
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", err);
        }
    }

    private async Task PickAndAddMediaCueAsync(bool isVideo)
    {
        var filters = isVideo
            ? ("Video Dosyaları", UiHelpers.VideoPatterns)
            : ("Ses Dosyaları", UiHelpers.AudioPatterns);

        var path = await UiHelpers.PickOpenFileAsync(this, isVideo ? "Video Seç" : "Ses Dosyası Seç", filters);
        if (string.IsNullOrEmpty(path)) return;
        AddMediaCue(path, isVideo);
    }

    private async Task PickAndPlayAudioAsync(bool isBg)
    {
        var path = await UiHelpers.PickOpenFileAsync(this, isBg ? "Fon Müziği Seç" : "Ses Dosyası Seç",
            ("Ses Dosyaları", UiHelpers.AudioPatterns));
        if (string.IsNullOrEmpty(path)) return;

        if (isBg) _audio.PlayBackgroundMusic(path, Path.GetFileName(path), loop: true);
        else _audio.PlayFile(path, Path.GetFileName(path));
    }

    private void MoveSelectedCue(int delta)
    {
        int idx = _cueListBox.SelectedIndex;
        if (idx < 0 || idx >= _rundown.Cues.Count) return;
        int target = idx + delta;
        if (target < 0 || target >= _rundown.Cues.Count) return;

        (_rundown.Cues[idx], _rundown.Cues[target]) = (_rundown.Cues[target], _rundown.Cues[idx]);
        if (_liveCueIndex == idx) _liveCueIndex = target;
        else if (_liveCueIndex == target) _liveCueIndex = idx;

        RebuildCueList();
        _cueListBox.SelectedIndex = target;
    }

    private void DeleteSelectedCue()
    {
        int idx = _cueListBox.SelectedIndex;
        if (idx < 0 || idx >= _rundown.Cues.Count) return;
        _rundown.Cues.RemoveAt(idx);
        if (_liveCueIndex == idx) _liveCueIndex = -1;
        else if (_liveCueIndex > idx) _liveCueIndex--;

        RebuildCueList();
        if (_rundown.Cues.Count > 0) _cueListBox.SelectedIndex = Math.Clamp(idx, 0, _rundown.Cues.Count - 1);
        UpdateVideoCardVisibility();
        UpdatePreviewMonitor();
    }

    private async Task EditSelectedCueAsync()
    {
        int idx = _cueListBox.SelectedIndex;
        if (idx < 0 || idx >= _rundown.Cues.Count) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var cue = _rundown.Cues[idx];
        var dlg = new Window
        {
            Title = $"Öğe Düzenle — {cue.Title}",
            Width = 540,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => UiHelpers.ClampToWorkingArea(dlg, 360, 260, 28);
        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                dlg.Close();
            }
        };

        var titleBox = new TextBox { Text = cue.Title };
        var kjTitle = new TextBox { Text = cue.SpeakerOrKjTitle, Watermark = "Konuşmacı / Başlık" };
        var kjSub = new TextBox { Text = cue.SpeakerOrKjSubtitle, Watermark = "Unvan / Görev" };
        var chkAutoKj = new CheckBox { Content = "Bu öğe açıldığında KJ alt yazısını otomatik göster", IsChecked = cue.AutoShowKj };
        var mediaBox = new TextBox { Text = cue.MediaPath, Watermark = "Video veya ses dosyası yolu..." };
        var chkLoop = new CheckBox { Content = "Medyayı döngüde çal", IsChecked = cue.LoopMedia };
        var chkBg = new CheckBox { Content = "Ses dosyasını fon müziği kanalında çal", IsChecked = cue.PlayAudioAsBackground };
        var holdHead = new TextBox { Text = cue.HoldHeading, Watermark = "Bekleme ekranı ana başlık" };
        var holdSub = new TextBox { Text = cue.HoldSubheading, Watermark = "Bekleme ekranı alt başlık" };
        var silSec = new NumericUpDown { Minimum = 5, Maximum = 600, Value = Math.Clamp(cue.SilenceDurationSeconds, 5, 600), Width = 110 };
        var silAudio = new TextBox { Text = cue.SilenceAudioPath, Watermark = "Siren / Saygı duruşu sesi" };
        var antAudio = new TextBox { Text = cue.AnthemAudioPath, Watermark = "İstiklal Marşı dosyası" };
        var notesBox = new TextBox { Text = cue.PrompterNotes, AcceptsReturn = true, Height = 86, TextWrapping = TextWrapping.Wrap };

        var btnPickMedia = UiHelpers.MakeButton("Dosya Seç...", null, async () =>
        {
            var p = await UiHelpers.PickOpenFileAsync(dlg, "Medya Seç", ("Medya", UiHelpers.MediaPatterns));
            if (!string.IsNullOrEmpty(p)) mediaBox.Text = p;
        });
        btnPickMedia.Margin = new Thickness(6, 0, 0, 0);
        var mediaRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(mediaBox, 0);
        Grid.SetColumn(btnPickMedia, 1);
        mediaRow.Children.Add(mediaBox);
        mediaRow.Children.Add(btnPickMedia);

        var body = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
        body.Children.Add(UiHelpers.MakeLabeled("Öğe Başlığı", titleBox));
        body.Children.Add(UiHelpers.MakeLabeled("Konuşmacı / KJ Başlığı", kjTitle));
        body.Children.Add(kjSub);
        body.Children.Add(chkAutoKj);

        if (cue.Type is CeremonyCueType.Video or CeremonyCueType.Audio)
        {
            body.Children.Add(UiHelpers.MakeLabeled("Medya Dosyası", mediaRow));
            body.Children.Add(chkLoop);
            if (cue.Type == CeremonyCueType.Audio) body.Children.Add(chkBg);
        }
        else if (cue.Type == CeremonyCueType.LogoHold)
        {
            body.Children.Add(UiHelpers.MakeLabeled("Bekleme Ekranı Başlık / Alt Başlık", holdHead));
            body.Children.Add(holdSub);
        }
        else if (cue.Type == CeremonyCueType.MomentOfSilenceAndAnthem)
        {
            body.Children.Add(UiHelpers.MakeLabeled("Saygı Duruşu Süresi (sn)", silSec));
            body.Children.Add(UiHelpers.MakeLabeled("Siren / Saygı Duruşu Sesi", silAudio));
            body.Children.Add(UiHelpers.MakeLabeled("İstiklal Marşı Dosyası", antAudio));
        }

        body.Children.Add(UiHelpers.MakeLabeled("Sunucu Notları (Prompter)", notesBox));

        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        bool saved = false;
        actionRow.Children.Add(UiHelpers.MakeButton("İptal", null, () => dlg.Close()));
        actionRow.Children.Add(UiHelpers.MakeButton("Kaydet", "primary", () => { saved = true; dlg.Close(); }));
        body.Children.Add(actionRow);

        dlg.Content = new ScrollViewer { MaxHeight = 620, Content = body };
        await dlg.ShowDialog(owner);
        if (!saved) return;

        cue.Title = string.IsNullOrWhiteSpace(titleBox.Text) ? cue.Title : titleBox.Text.Trim();
        cue.SpeakerOrKjTitle = kjTitle.Text ?? string.Empty;
        cue.SpeakerOrKjSubtitle = kjSub.Text ?? string.Empty;
        cue.AutoShowKj = chkAutoKj.IsChecked ?? false;
        cue.MediaPath = mediaBox.Text ?? string.Empty;
        cue.LoopMedia = chkLoop.IsChecked ?? false;
        cue.PlayAudioAsBackground = chkBg.IsChecked ?? false;
        cue.HoldHeading = holdHead.Text ?? string.Empty;
        cue.HoldSubheading = holdSub.Text ?? string.Empty;
        cue.SilenceDurationSeconds = (int)(silSec.Value ?? 60);
        cue.SilenceAudioPath = silAudio.Text ?? string.Empty;
        cue.AnthemAudioPath = antAudio.Text ?? string.Empty;
        cue.PrompterNotes = notesBox.Text ?? string.Empty;

        RebuildCueList();
        _cueListBox.SelectedIndex = idx;
        _syncing = true;
        _prompterBox.Text = cue.PrompterNotes;
        _syncing = false;
        UpdatePreviewMonitor();
    }

    private async Task LoadPresetWithConfirmAsync(string key)
    {
        if (TopLevel.GetTopLevel(this) is Window owner && _rundown.Cues.Count > 1)
        {
            var choice = await UiHelpers.ShowChoiceAsync(owner, "Tören Şablonu Yükle",
                "Mevcut tören akışı seçilen şablonla değiştirilecek.\nDevam etmek istiyor musunuz?",
                "Şablonu Yükle", "İptal");
            if (choice != "Şablonu Yükle") return;
        }
        _profile = SchoolProfileStore.Load();
        LoadRundown(CeremonyRundown.CreatePreset(key, _profile));
    }

    private async Task OpenPackageAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Tören Paketi Aç",
            ("Tören Paketi", UiHelpers.PackagePatterns));
        if (string.IsNullOrEmpty(path)) return;

        if (CeremonyPackageSerializer.LoadPackage(path, out var loaded, out _, out var err))
        {
            LoadRundown(loaded, path);
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Paket Açma Hatası", err);
        }
    }

    private async Task SavePackageAsync()
    {
        var suggested = string.IsNullOrWhiteSpace(_rundown.Title) ? "TorenPaketi.torenpak" : _rundown.Title.Trim() + ".torenpak";
        var path = await UiHelpers.PickSaveFileAsync(this, "Taşınabilir Tören Paketi Kaydet", suggested, "torenpak",
            "Tören Paketi (.torenpak)", "*.torenpak");
        if (string.IsNullOrEmpty(path)) return;

        _rundown.Title = (_rundownTitleBox.Text ?? _rundown.Title).Trim();
        _rundown.DefaultSilenceAudioPath = _defSilenceBox.Text ?? string.Empty;
        _rundown.DefaultAnthemPath = _defAnthemBox.Text ?? string.Empty;

        if (TopLevel.GetTopLevel(this) is Window w)
        {
            if (CeremonyPackageSerializer.SavePackage(_rundown, path, out var err))
            {
                _currentPackagePath = path;
                await UiHelpers.ShowInfoAsync(w, "Paket Kaydedildi",
                    "Tören akışı ve tüm slayt/medya dosyaları tek taşınabilir pakete kaydedildi:\n" + path);
            }
            else
            {
                await UiHelpers.ShowInfoAsync(w, "Kaydetme Hatası", err);
            }
        }
    }

    private static string FormatMs(long ms)
    {
        if (ms <= 0) return "00:00";
        var ts = TimeSpan.FromMilliseconds(ms);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    private static string FormatSeconds(int sec)
    {
        int s = Math.Max(0, sec);
        return $"{s / 60:D2}:{s % 60:D2}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _uiTimer.Stop();
        _ceremonyWatch.Stop();
        try { _stageWindow?.Close(); } catch { }
        _stageWindow = null;
        _audio.Dispose();
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
