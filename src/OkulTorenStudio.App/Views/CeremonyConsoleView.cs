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
    private readonly TextBox _rundownTitleBox = new() { MinWidth = 220, Watermark = "Tören adı..." };
    private readonly ComboBox _screenCombo = new() { MinWidth = 240 };
    private readonly Button _btnStageToggle;

    // Left column (Cue List & Navigation)
    private readonly ListBox _cueListBox = new();
    private readonly Border _slideDeckBox;
    private readonly TextBlock _slidePosLabel = new() { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _slideJumpCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };

    // Center column (Preview, Clock, Stage Overrides, Video, KJ)
    private readonly Border _onAirPill;
    private readonly TextBlock _onAirPillText = new() { Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 11 };
    private readonly TextBlock _liveClockLbl = new() { FontSize = 14, FontWeight = FontWeight.Bold };
    private readonly TextBlock _elapsedLbl = new() { FontSize = 14, FontWeight = FontWeight.ExtraBold };
    private readonly Image _livePreviewImg = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _nextCueLabel = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };

    private readonly Button _btnBlackout;
    private readonly Button _btnWhiteout;
    private readonly Border _silenceBanner;
    private readonly TextBlock _silenceLbl = new() { FontWeight = FontWeight.Bold, FontSize = 12 };
    private readonly ProgressBar _silenceProgress = new() { Minimum = 0, Maximum = 100, Height = 12 };

    private readonly Border _videoCard;
    private readonly Button _btnVideoPlayPause;
    private readonly Slider _videoSeekSlider = new() { Minimum = 0, Maximum = 100, Value = 0 };
    private readonly TextBlock _videoTimeLabel = new() { Text = "00:00 / 00:00", FontSize = 11, Classes = { "muted" } };
    private readonly Slider _videoVolSlider = new() { Minimum = 0, Maximum = 100, Value = 90, Width = 100 };

    private readonly TextBox _kjTitleBox = new() { Watermark = "Konuşmacı adı veya başlık" };
    private readonly TextBox _kjSubBox = new() { Watermark = "Unvan / Görev / Bölüm" };
    private readonly Button _btnKjToggle;

    // Right column (Prompter, Dual Mixer, Default Silence/Anthem)
    private readonly TextBox _prompterBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 135, Watermark = "Sunucu ve sahne notları..." };
    private readonly TextBlock _mixerBadge = new() { FontSize = 11, FontWeight = FontWeight.Bold };
    private readonly TextBlock _mainAudioTitle = new() { Text = "Hazır", FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _mainAudioTimeLbl = new() { Text = "00:00", FontSize = 11, Classes = { "muted" } };
    private readonly Slider _mainVolSlider = new() { Minimum = 0, Maximum = 100, Value = 90 };
    private readonly TextBlock _bgAudioTitle = new() { Text = "Kapalı", FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Slider _bgVolSlider = new() { Minimum = 0, Maximum = 100, Value = 40 };
    private readonly Button _btnDuck;

    private readonly TextBox _defSilenceBox = new() { Watermark = "Saygı duruşu / siren sesi..." };
    private readonly TextBox _defAnthemBox = new() { Watermark = "İstiklal Marşı ses dosyası..." };
    private readonly NumericUpDown _defSilenceSecSpin = new() { Minimum = 5, Maximum = 600, Value = 60, Width = 112, FormatString = "0" };

    public CeremonyConsoleView(Func<List<SlideData>>? activeDesignSlidesProvider = null)
    {
        _activeDesignSlidesProvider = activeDesignSlidesProvider;
        BellSoundSynthesizer.EnsureBuiltInSounds();
        _rundown = CeremonyRundown.CreatePreset("resmi_bayram", _profile);

        var root = new DockPanel { Margin = new Thickness(12, 8, 12, 12) };

        // 1. TOP TOOLBAR
        var leftTop = UiHelpers.MakeWrapRow(8, 4);
        leftTop.Children.Add(new TextBlock
        {
            Text = "Tören & Sahne Masası",
            FontSize = 15,
            FontWeight = FontWeight.ExtraBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 4)
        });

        _rundownTitleBox.Text = _rundown.Title;
        _rundownTitleBox.TextChanged += (_, _) => { if (!_syncing) _rundown.Title = _rundownTitleBox.Text ?? "Tören Akışı"; };
        _rundownTitleBox.Margin = new Thickness(0, 0, 8, 4);
        leftTop.Children.Add(_rundownTitleBox);

        var btnPreset = UiHelpers.MakeButton("Şablon ▾");
        btnPreset.Margin = new Thickness(0, 0, 6, 4);
        var presetMenu = new ContextMenu();
        presetMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Resmî Bayram (29 Ekim / 23 Nisan / 19 Mayıs)", () => _ = LoadPresetWithConfirmAsync("resmi_bayram")),
            MakeMenuItem("10 Kasım Atatürk'ü Anma (120 sn)", () => _ = LoadPresetWithConfirmAsync("10_kasim")),
            MakeMenuItem("Konferans / Veli Bilgilendirme", () => _ = LoadPresetWithConfirmAsync("veli_konferans")),
            MakeMenuItem("Boş Tören Akışı", () => _ = LoadPresetWithConfirmAsync("bos"))
        };
        btnPreset.Click += (_, _) => presetMenu.Open(btnPreset);
        leftTop.Children.Add(btnPreset);
        var btnOpenPkg = UiHelpers.MakeButton("Paket Aç (.torenpak)", null, () => _ = OpenPackageAsync());
        btnOpenPkg.Margin = new Thickness(0, 0, 6, 4);
        leftTop.Children.Add(btnOpenPkg);
        var btnSavePkg = UiHelpers.MakeButton("Paket Kaydet (.torenpak)", "primary", () => _ = SavePackageAsync());
        btnSavePkg.Margin = new Thickness(0, 0, 6, 4);
        leftTop.Children.Add(btnSavePkg);

        var rightTop = UiHelpers.MakeWrapRow(6, 4,
            _screenCombo,
            UiHelpers.MakeButton("🔄", null, RefreshScreens),
            _btnStageToggle = UiHelpers.MakeButton("▶ Sahne Ekranını Başlat", "success", ToggleStageWindow));

        var topBar = UiHelpers.CreateToolbar(UiHelpers.CreateResponsiveBar(leftTop, rightTop));
        topBar.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        // 2. THREE-COLUMN WORKSPACE
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("268,*,310") };

        // 2A. LEFT: CUE LIST
        var leftDock = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };

        var cueHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var btnAddCue = UiHelpers.MakeButton("+ Öğe Ekle ▾", "primary");
        var addCueMenu = new ContextMenu();
        addCueMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Logo Bekleme Ekranı", () => AddQuickCue(CeremonyCueType.LogoHold)),
            MakeMenuItem("Saygı Duruşu & İstiklal Marşı", () => AddQuickCue(CeremonyCueType.MomentOfSilenceAndAnthem)),
            MakeMenuItem("Aktif Tasarımdan Slayt Ekle", InsertFromActiveDesign),
            MakeMenuItem("PPTX / .toren Dosyasından Slayt Ekle...", () => _ = ImportSlidesFileAsync()),
            MakeMenuItem("Video Ekle (MP4 / WEBM / MKV)...", () => _ = PickAndAddMediaCueAsync(isVideo: true)),
            MakeMenuItem("Ses / Fon Müziği Ekle (MP3 / WAV)...", () => _ = PickAndAddMediaCueAsync(isVideo: false)),
            MakeMenuItem("Ekran Karartma", () => AddQuickCue(CeremonyCueType.Blackout))
        };
        btnAddCue.Click += (_, _) => addCueMenu.Open(btnAddCue);
        DockPanel.SetDock(btnAddCue, Dock.Right);
        cueHeader.Children.Add(btnAddCue);
        cueHeader.Children.Add(UiHelpers.SectionTitle("SIRALI TÖREN AKIŞI"));
        Grid.SetRow(cueHeader, 0);
        leftDock.Children.Add(cueHeader);

        // Bottom controls in Left Column
        var leftBottom = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };

        var editRow = new UniformGrid { Columns = 4 };
        editRow.Children.Add(UiHelpers.MakeButton("↑", null, () => MoveSelectedCue(-1)));
        editRow.Children.Add(UiHelpers.MakeButton("↓", null, () => MoveSelectedCue(+1)));
        editRow.Children.Add(UiHelpers.MakeButton("Düzenle", null, () => _ = EditSelectedCueAsync()));
        editRow.Children.Add(UiHelpers.MakeButton("Sil", "danger", DeleteSelectedCue));
        leftBottom.Children.Add(editRow);

        // Slide sub-deck box
        var slideNavRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var btnPrevSlide = UiHelpers.MakeButton("◀ Slayt", null, () => StepSlide(-1));
        var btnNextSlide = UiHelpers.MakeButton("Slayt ▶", null, () => StepSlide(+1));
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
        _slideDeckBox[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();
        leftBottom.Children.Add(_slideDeckBox);

        var goRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var btnPrevCue = UiHelpers.MakeButton("◀ Önceki", null, () => StepCue(-1));
        var btnNextCue = UiHelpers.MakeButton("▶ Sıradakine Geç (Canlı)", "primary", () => StepCue(+1));
        btnPrevCue.Height = 40;
        btnNextCue.Height = 40;
        btnNextCue.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(btnPrevCue, 0);
        Grid.SetColumn(btnNextCue, 1);
        goRow.Children.Add(btnPrevCue);
        goRow.Children.Add(btnNextCue);
        leftBottom.Children.Add(goRow);

        Grid.SetRow(leftBottom, 2);
        leftDock.Children.Add(leftBottom);

        _cueListBox.ClipToBounds = true;
        _cueListBox.SelectionChanged += (_, _) => OnCueSelectionChanged();
        _cueListBox.DoubleTapped += (_, _) =>
        {
            if (_cueListBox.SelectedIndex >= 0) ActivateCueLive(_cueListBox.SelectedIndex);
        };
        Grid.SetRow(_cueListBox, 1);
        leftDock.Children.Add(_cueListBox);

        var leftCard = UiHelpers.CreateCard(leftDock, 12);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        // 2B. CENTER: LIVE STAGE MONITOR & CONTROLS
        var centerStack = new StackPanel { Spacing = 8 };

        // Status & Timer header
        _onAirPillText.Text = "HAZIRLIK MODU";
        _onAirPill = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#64748B")),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _onAirPillText
        };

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
                UiHelpers.MakeButton("⏱", null, ToggleStopwatch),
                UiHelpers.MakeButton("↺", null, ResetStopwatch)
            }
        };
        var monitorTopDock = new DockPanel();
        DockPanel.SetDock(timerRow, Dock.Right);
        monitorTopDock.Children.Add(timerRow);
        monitorTopDock.Children.Add(_onAirPill);

        var previewFrame = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(8),
            Height = 300,
            ClipToBounds = true,
            Child = _livePreviewImg
        };

        var monitorCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children = { monitorTopDock, previewFrame, _nextCueLabel }
        }, 12);
        centerStack.Children.Add(monitorCard);

        // Quick Stage Overrides
        _btnBlackout = UiHelpers.MakeButton("■ Karart (B)", null, () => ToggleBlackout(1));
        _btnWhiteout = UiHelpers.MakeButton("□ Beyaz (W)", null, () => ToggleBlackout(2));
        var btnHold = UiHelpers.MakeButton("🏛 Logo Bekleme (L)", null, ShowInstantLogoHold);
        var btnQuickSilence = UiHelpers.MakeButton("🇹🇷 Hızlı Saygı Duruşu & Marş", "primary", StartInstantSilenceAndAnthem);

        var overrideGrid = new UniformGrid { Columns = 2 };
        _btnBlackout.Margin = new Thickness(0, 0, 4, 4);
        _btnWhiteout.Margin = new Thickness(4, 0, 0, 4);
        btnHold.Margin = new Thickness(0, 4, 4, 0);
        btnQuickSilence.Margin = new Thickness(4, 4, 0, 0);
        overrideGrid.Children.Add(_btnBlackout);
        overrideGrid.Children.Add(_btnWhiteout);
        overrideGrid.Children.Add(btnHold);
        overrideGrid.Children.Add(btnQuickSilence);

        var silenceRow = new DockPanel();
        var btnCancelSilence = UiHelpers.MakeButton("İptal", "danger", () => _audio.CancelMomentOfSilence());
        DockPanel.SetDock(btnCancelSilence, Dock.Right);
        silenceRow.Children.Add(btnCancelSilence);
        silenceRow.Children.Add(_silenceLbl);

        _silenceBanner = new Border
        {
            IsVisible = false,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8),
            Margin = new Thickness(0, 6, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(30, 220, 38, 38)),
            Child = new StackPanel { Spacing = 6, Children = { silenceRow, _silenceProgress } }
        };

        var overrideCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children = { UiHelpers.SectionTitle("ANLIK SAHNE MÜDAHALE"), overrideGrid, _silenceBanner }
        }, 12);
        centerStack.Children.Add(overrideCard);

        // Video Playback Strip
        _btnVideoPlayPause = UiHelpers.MakeButton("▶/⏸", null, () => _stageWindow?.PauseOrResumeVideo());
        var btnVideoStop = UiHelpers.MakeButton("■ Durdur", "danger", () => _stageWindow?.StopVideo());
        _videoSeekSlider.AddHandler(PointerPressedEvent, (_, _) => _seekingVideo = true, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _videoSeekSlider.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _seekingVideo = false;
            _stageWindow?.SeekVideoMs((long)_videoSeekSlider.Value);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        KeyDown += (_, e) =>
        {
            if (e.Source is TextBox || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return;
            if (e.KeyModifiers != KeyModifiers.None) return;
            if (e.Key == Key.B) { ToggleBlackout(1); e.Handled = true; }
            else if (e.Key == Key.W) { ToggleBlackout(2); e.Handled = true; }
            else if (e.Key == Key.L) { ShowInstantLogoHold(); e.Handled = true; }
        };
        _videoVolSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
                _stageWindow?.SetVideoVolume((int)Math.Round(_videoVolSlider.Value));
        };

        var videoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto") };
        _btnVideoPlayPause.Margin = new Thickness(0, 0, 4, 0);
        btnVideoStop.Margin = new Thickness(0, 0, 8, 0);
        _videoTimeLabel.VerticalAlignment = VerticalAlignment.Center;
        _videoTimeLabel.Margin = new Thickness(8, 0, 8, 0);
        Grid.SetColumn(_btnVideoPlayPause, 0);
        Grid.SetColumn(btnVideoStop, 1);
        Grid.SetColumn(_videoSeekSlider, 2);
        Grid.SetColumn(_videoTimeLabel, 3);
        Grid.SetColumn(_videoVolSlider, 4);
        videoRow.Children.AddRange(new Control[] { _btnVideoPlayPause, btnVideoStop, _videoSeekSlider, _videoTimeLabel, _videoVolSlider });

        _videoCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children = { UiHelpers.SectionTitle("SAHNE VİDEO KONTROLÜ"), videoRow }
        }, 12);
        centerStack.Children.Add(_videoCard);

        // Lower-Third (KJ) Control Card
        var kjInputs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _kjTitleBox.Margin = new Thickness(0, 0, 4, 0);
        _kjSubBox.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_kjTitleBox, 0);
        Grid.SetColumn(_kjSubBox, 1);
        kjInputs.Children.Add(_kjTitleBox);
        kjInputs.Children.Add(_kjSubBox);

        var btnFillKj = UiHelpers.MakeButton("Öğeden Doldur", null, FillKjFromSelectedCue);
        _btnKjToggle = UiHelpers.MakeButton("KJ Alt Yazıyı Göster", "primary", ToggleKj);
        var kjBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { btnFillKj, _btnKjToggle }
        };

        var kjCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children = { UiHelpers.SectionTitle("KONUŞMACI ALT YAZISI (KJ)"), kjInputs, kjBtns }
        }, 12);
        centerStack.Children.Add(kjCard);

        var centerScroll = new ScrollViewer { Content = centerStack };
        Grid.SetColumn(centerScroll, 1);
        grid.Children.Add(centerScroll);

        // 2C. RIGHT: PROMPTER & DUAL-CHANNEL MIXER
        var rightStack = new StackPanel { Spacing = 8 };

        // Prompter Card
        var prompterHdr = new DockPanel();
        var fontBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                UiHelpers.MakeButton("A-", null, () => AdjustPrompterFont(-2)),
                UiHelpers.MakeButton("A+", null, () => AdjustPrompterFont(+2))
            }
        };
        DockPanel.SetDock(fontBtns, Dock.Right);
        prompterHdr.Children.Add(fontBtns);
        prompterHdr.Children.Add(UiHelpers.SectionTitle("SUNUCU / KONUŞMACI PROMPTERI"));

        _prompterBox.FontSize = _prompterFontSize;
        _prompterBox.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            var cue = SelectedOrLiveCue();
            if (cue is not null) cue.PrompterNotes = _prompterBox.Text ?? string.Empty;
        };

        rightStack.Children.Add(UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children = { prompterHdr, _prompterBox }
        }, 12));

        // Dual Audio Mixer Card
        bool nativeOk = _audio.IsNativeMixerAvailable;
        _mixerBadge.Text = nativeOk ? "● LibVLC Yerleşik Mikser Etkin" : "● Yedek Sistem Ses Oynatıcı";
        _mixerBadge.Foreground = new SolidColorBrush(Color.Parse(nativeOk ? "#16A34A" : "#D97706"));

        var mainAudioBtns = new WrapPanel { Orientation = Orientation.Horizontal };
        void AddMixBtn(WrapPanel host, Button b) { b.Margin = new Thickness(0, 0, 5, 4); host.Children.Add(b); }
        AddMixBtn(mainAudioBtns, UiHelpers.MakeButton("Seç & Çal", "primary", () => _ = PickAndPlayAudioAsync(isBg: false)));
        AddMixBtn(mainAudioBtns, UiHelpers.MakeButton("▶/⏸", null, () => _audio.PauseOrResumeMain()));
        AddMixBtn(mainAudioBtns, UiHelpers.MakeButton("■", "danger", () => _audio.StopMain()));
        AddMixBtn(mainAudioBtns, UiHelpers.MakeButton("↘ Yumuşak Kıs", null, () => _ = _audio.FadeOutMainAsync(1500)));

        _mainVolSlider.Value = _audio.VolumePercent;
        _mainVolSlider.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == Slider.ValueProperty)
                _audio.SetMainVolume((int)Math.Round(_mainVolSlider.Value));
        };

        var mainTimeRow = new DockPanel();
        DockPanel.SetDock(_mainAudioTimeLbl, Dock.Right);
        mainTimeRow.Children.Add(_mainAudioTimeLbl);
        mainTimeRow.Children.Add(_mainAudioTitle);

        var bgAudioBtns = new WrapPanel { Orientation = Orientation.Horizontal };
        AddMixBtn(bgAudioBtns, UiHelpers.MakeButton("Fon Seç & Başlat", null, () => _ = PickAndPlayAudioAsync(isBg: true)));
        AddMixBtn(bgAudioBtns, UiHelpers.MakeButton("▶/⏸", null, () => _audio.PauseOrResumeBackground()));
        AddMixBtn(bgAudioBtns, UiHelpers.MakeButton("■", "danger", () => _audio.StopBackgroundMusic()));
        AddMixBtn(bgAudioBtns, UiHelpers.MakeButton("↘ Yumuşak Kıs", null, () => _ = _audio.FadeOutBackgroundAsync(1800)));
        _btnDuck = UiHelpers.MakeButton("🔇 Kıs (Duck)", null, () => _audio.SetDuckingActive(!_audio.IsDuckingActive));
        AddMixBtn(bgAudioBtns, _btnDuck);

        _bgVolSlider.Value = _audio.BackgroundVolumePercent;
        _bgVolSlider.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == Slider.ValueProperty)
                _audio.SetBackgroundVolume((int)Math.Round(_bgVolSlider.Value));
        };

        rightStack.Children.Add(UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                UiHelpers.SectionTitle("ÇİFT KANALLI CANLI SES MİKSERİ"),
                _mixerBadge,
                new TextBlock { Text = "Ana Ses Kanalı:", FontSize = 11, Classes = { "muted" } },
                mainTimeRow,
                mainAudioBtns,
                _mainVolSlider,
                new Separator { Margin = new Thickness(0, 4) },
                new TextBlock { Text = "Fon Müziği Kanalı (Döngü):", FontSize = 11, Classes = { "muted" } },
                _bgAudioTitle,
                bgAudioBtns,
                _bgVolSlider
            }
        }, 12));

        // Default Silence & Anthem Settings Card
        _defSilenceBox.Text = _rundown.DefaultSilenceAudioPath;
        _defSilenceBox.TextChanged += (_, _) => { if (!_syncing) _rundown.DefaultSilenceAudioPath = _defSilenceBox.Text ?? string.Empty; };
        _defAnthemBox.Text = _rundown.DefaultAnthemPath;
        _defAnthemBox.TextChanged += (_, _) => { if (!_syncing) _rundown.DefaultAnthemPath = _defAnthemBox.Text ?? string.Empty; };

        rightStack.Children.Add(UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                UiHelpers.SectionTitle("SAYGI DURUŞU & İSTİKLAL MARŞI VARSAYILANLARI"),
                MakeAudioPickerRow("Siren / Ti Sesi:", _defSilenceBox),
                MakeAudioPickerRow("İstiklal Marşı:", _defAnthemBox),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "Hızlı Saygı Duruşu (sn):", FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                        _defSilenceSecSpin
                    }
                }
            }
        }, 12));

        var rightScroll = new ScrollViewer { Content = rightStack };
        Grid.SetColumn(rightScroll, 2);
        grid.Children.Add(rightScroll);

        root.Children.Add(grid);
        Content = root;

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
        UpdatePreviewMonitor();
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

    private static MenuItem MakeMenuItem(string header, Action act)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => act();
        return mi;
    }

    private StackPanel MakeAudioPickerRow(string label, TextBox box)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var btnPick = UiHelpers.MakeButton("Seç", null, async () =>
        {
            var path = await UiHelpers.PickOpenFileAsync(this, label, ("Ses Dosyaları", new[] { "*.wav", "*.mp3", "*.m4a", "*.ogg" }));
            if (!string.IsNullOrEmpty(path)) box.Text = path;
        });
        var btnPlay = UiHelpers.MakeButton("▶", "success", () => _audio.PlayFile(box.Text ?? string.Empty, label));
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

    private void ToggleStageWindow()
    {
        if (_stageWindow is not null)
        {
            _stageWindow.Close();
            return;
        }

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
        UpdatePreviewMonitor();
    }

    private void RefreshStageStatusUi()
    {
        bool open = _stageWindow is not null;
        _btnStageToggle.Content = open ? "■ Sahneyi Kapat" : "▶ Sahne Ekranını Başlat";
        _btnStageToggle.Classes.Clear();
        _btnStageToggle.Classes.Add(open ? "danger" : "success");

        if (!open)
        {
            _onAirPillText.Text = "HAZIRLIK MODU (SAHNE KAPALI)";
            _onAirPill.Background = new SolidColorBrush(Color.Parse("#64748B"));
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
            _onAirPillText.Text = "● SAHNE YAYINDA (CANLI)";
            _onAirPill.Background = new SolidColorBrush(Color.Parse("#DC2626"));
        }

        _btnBlackout.Classes.Clear();
        if (_stageWindow?.BlackoutMode == 1) _btnBlackout.Classes.Add("danger");
        _btnWhiteout.Classes.Clear();
        if (_stageWindow?.BlackoutMode == 2) _btnWhiteout.Classes.Add("primary");

        _btnKjToggle.Content = (_stageWindow?.IsKjVisible ?? false) ? "KJ Alt Yazıyı Gizle" : "KJ Alt Yazıyı Göster";
    }

    private void RebuildCueList()
    {
        int prevSel = _cueListBox.SelectedIndex;
        bool prev = _syncing;
        _syncing = true;

        var items = new List<string>(_rundown.Cues.Count);
        for (int i = 0; i < _rundown.Cues.Count; i++)
        {
            var c = _rundown.Cues[i];
            var badge = CeremonyCue.GetTypeShortBadge(c.Type);
            var liveMark = i == _liveCueIndex ? "▶ " : "";
            var extra = c.Type == CeremonyCueType.SlideDeck ? $" ({c.Slides.Count} slayt)" : string.Empty;
            items.Add($"{liveMark}{i + 1}. [{badge}] {c.Title}{extra}");
        }
        _cueListBox.ItemsSource = items;
        if (prevSel >= 0 && prevSel < items.Count) _cueListBox.SelectedIndex = prevSel;
        _syncing = prev;

        UpdateNextCueSummary();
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
        {
            _stageWindow.ShowSlide(cue.Slides[_selectedSlideIndex]);
        }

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
        {
            _audio.CancelMomentOfSilence();
        }

        if (!_ceremonyWatch.IsRunning && _stageWindow is not null)
        {
            _ceremonyWatch.Start();
        }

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
        UpdatePreviewMonitor();
    }

    private void UpdateNextCueSummary()
    {
        int nextIdx = _liveCueIndex >= 0 ? _liveCueIndex + 1 : Math.Max(0, _cueListBox.SelectedIndex);
        if (_rundown.Cues.Count == 0)
        {
            _nextCueLabel.Text = "Akışta öğe yok.";
        }
        else if (_liveCueIndex < 0)
        {
            var first = _rundown.Cues[0];
            _nextCueLabel.Text = $"Başlamaya Hazır  •  İlk Öğe: [{CeremonyCue.GetTypeDisplayName(first.Type)}] {first.Title}";
        }
        else if (nextIdx < _rundown.Cues.Count)
        {
            var next = _rundown.Cues[nextIdx];
            _nextCueLabel.Text = $"Sıradaki ({nextIdx + 1}/{_rundown.Cues.Count}): [{CeremonyCue.GetTypeDisplayName(next.Type)}] {next.Title}";
        }
        else
        {
            _nextCueLabel.Text = "Akışın son öğesi yayında.";
        }
    }

    private void ToggleBlackout(int targetMode)
    {
        if (_stageWindow is null) return;
        int next = _stageWindow.BlackoutMode == targetMode ? 0 : targetMode;
        _stageWindow.SetBlackoutMode(next);
        RefreshStageStatusUi();
        UpdatePreviewMonitor();
    }

    private void ShowInstantLogoHold()
    {
        if (_stageWindow is null) return;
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
        if (_stageWindow is null) return;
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
        _bgVolSlider.Value = _audio.BackgroundVolumePercent;
        _syncing = false;

        _bgAudioTitle.Text = _audio.IsBackgroundPlaying
            ? (_audio.IsBackgroundPaused ? $"Duraklatıldı: {_audio.ActiveBackgroundTitle}" : $"Döngüde: {_audio.ActiveBackgroundTitle}")
            : "Kapalı";

        _btnDuck.Classes.Clear();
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
            ("Sunumlar", new[] { "*.toren", "*.pptx" }));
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
            ? ("Video Dosyaları", new[] { "*.mp4", "*.webm", "*.mkv", "*.avi", "*.mov" })
            : ("Ses Dosyaları", new[] { "*.mp3", "*.wav", "*.m4a", "*.ogg", "*.flac" });

        var path = await UiHelpers.PickOpenFileAsync(this, isVideo ? "Video Seç" : "Ses Dosyası Seç", filters);
        if (string.IsNullOrEmpty(path)) return;
        AddMediaCue(path, isVideo);
    }

    private async Task PickAndPlayAudioAsync(bool isBg)
    {
        var path = await UiHelpers.PickOpenFileAsync(this, isBg ? "Fon Müziği Seç" : "Ses Dosyası Seç",
            ("Ses Dosyaları", new[] { "*.mp3", "*.wav", "*.m4a", "*.ogg", "*.flac" }));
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
        var notesBox = new TextBox { Text = cue.PrompterNotes, AcceptsReturn = true, Height = 80, TextWrapping = TextWrapping.Wrap };

        var btnPickMedia = UiHelpers.MakeButton("Dosya Seç...", null, async () =>
        {
            var p = await UiHelpers.PickOpenFileAsync(dlg, "Medya Seç", ("Medya", new[] { "*.mp4", "*.webm", "*.mkv", "*.mp3", "*.wav", "*.m4a", "*.ogg" }));
            if (!string.IsNullOrEmpty(p)) mediaBox.Text = p;
        });
        var mediaRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(mediaBox, 0);
        Grid.SetColumn(btnPickMedia, 1);
        mediaRow.Children.Add(mediaBox);
        mediaRow.Children.Add(btnPickMedia);

        var body = new StackPanel { Margin = new Thickness(18), Spacing = 8 };
        body.Children.Add(new TextBlock { Text = "Öğe Başlığı:", FontSize = 12, FontWeight = FontWeight.SemiBold });
        body.Children.Add(titleBox);
        body.Children.Add(new TextBlock { Text = "Konuşmacı / KJ Alt Yazısı:", FontSize = 12, FontWeight = FontWeight.SemiBold });
        body.Children.Add(kjTitle);
        body.Children.Add(kjSub);
        body.Children.Add(chkAutoKj);

        if (cue.Type is CeremonyCueType.Video or CeremonyCueType.Audio)
        {
            body.Children.Add(new TextBlock { Text = "Medya Dosyası:", FontSize = 12, FontWeight = FontWeight.SemiBold });
            body.Children.Add(mediaRow);
            body.Children.Add(chkLoop);
            if (cue.Type == CeremonyCueType.Audio) body.Children.Add(chkBg);
        }
        else if (cue.Type == CeremonyCueType.LogoHold)
        {
            body.Children.Add(new TextBlock { Text = "Bekleme Ekranı Başlık / Alt Başlık:", FontSize = 12, FontWeight = FontWeight.SemiBold });
            body.Children.Add(holdHead);
            body.Children.Add(holdSub);
        }
        else if (cue.Type == CeremonyCueType.MomentOfSilenceAndAnthem)
        {
            body.Children.Add(new TextBlock { Text = "Saygı Duruşu Süresi (sn):", FontSize = 12, FontWeight = FontWeight.SemiBold });
            body.Children.Add(silSec);
            body.Children.Add(silAudio);
            body.Children.Add(antAudio);
        }

        body.Children.Add(new TextBlock { Text = "Sunucu Notları (Prompter):", FontSize = 12, FontWeight = FontWeight.SemiBold });
        body.Children.Add(notesBox);

        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        bool saved = false;
        actionRow.Children.Add(UiHelpers.MakeButton("İptal", null, () => dlg.Close()));
        actionRow.Children.Add(UiHelpers.MakeButton("Kaydet", "primary", () => { saved = true; dlg.Close(); }));
        body.Children.Add(actionRow);

        dlg.Content = new ScrollViewer { MaxHeight = 640, Content = body };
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
            ("Tören Paketi", new[] { "*.torenpak", "*.zip", "*.json" }));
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
    }
}
