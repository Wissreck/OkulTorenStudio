using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.App.Views;

public static class FirstRunSetupDialog
{
    public static async Task<bool> ShowAsync(Window owner, AppSettings settings, SchoolProfile profile)
    {
        bool completed = false;
        int step = 0;

        var workingSettings = settings.Clone();
        workingSettings.ThemeIndex = ThemeManager.NormalizeThemeIndex(workingSettings.ThemeIndex);
        var originalThemeIndex = workingSettings.ThemeIndex;
        bool initialAutostart = AutostartManager.IsEnabled();

        var dlg = new Window
        {
            Title = "Okul Stüdyo — İlk Kurulum",
            Width = 780,
            Height = 620,
            MinWidth = 600,
            MinHeight = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => UiHelpers.ClampToWorkingArea(dlg, 520, 420, 32);

        // ─── Step Header Badges ───
        var stepBadges = new Border[3];
        var stepBadgeTexts = new TextBlock[3];
        var stepTitles = new[] { "1. Modül Seçimi", "2. Okul & Tema", "3. Başlangıç & Sistem" };
        var stepHeaderRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 12) };

        for (int i = 0; i < 3; i++)
        {
            var tb = new TextBlock
            {
                Text = stepTitles[i],
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var bdr = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 2 ? 0 : 4, 0),
                BorderThickness = new Thickness(1),
                Child = tb
            };
            stepBadges[i] = bdr;
            stepBadgeTexts[i] = tb;
            stepHeaderRow.Children.Add(bdr);
        }

        // ─── Step 1: Module Selection ───
        var moduleChecks = new Dictionary<AppModuleId, CheckBox>();
        var moduleCountLabel = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var startupCombo = new ComboBox { MinWidth = 260 };

        void RefreshStartupOptions()
        {
            var prevTag = (startupCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? workingSettings.StartupPage;
            startupCombo.Items.Clear();
            startupCombo.Items.Add(new ComboBoxItem { Content = "Ana Menü (Seçili tüm modüller)", Tag = "Home" });
            int selIdx = 0;
            int idx = 1;
            foreach (var mod in AppModuleCatalog.All)
            {
                if (!AppModuleCatalog.IsEnabled(workingSettings, mod.Id)) continue;
                startupCombo.Items.Add(new ComboBoxItem { Content = mod.Title, Tag = mod.Key });
                if (string.Equals(mod.Key, prevTag, StringComparison.OrdinalIgnoreCase))
                    selIdx = idx;
                idx++;
            }
            startupCombo.SelectedIndex = selIdx;
        }

        void RefreshModuleCheckboxesFromWorking()
        {
            int enabledCount = 0;
            foreach (var kv in moduleChecks)
            {
                bool on = AppModuleCatalog.IsEnabled(workingSettings, kv.Key);
                kv.Value.IsChecked = on;
                if (on) enabledCount++;
            }
            moduleCountLabel.Text = $"{enabledCount} / {AppModuleCatalog.All.Count} modül seçili";
            RefreshStartupOptions();
        }

        void ApplyPresetAndSync(string presetKey)
        {
            AppModuleCatalog.ApplyPreset(workingSettings, presetKey);
            RefreshModuleCheckboxesFromWorking();
        }

        var presetRow = UiHelpers.MakeWrapRow(6, 4,
            UiHelpers.MakeButton("Tümü (11)", "primary compact", () => ApplyPresetAndSync("All")),
            UiHelpers.MakeButton("Okul İdaresi (6)", "compact", () => ApplyPresetAndSync("Admin")),
            UiHelpers.MakeButton("Konferans & Tören (5)", "compact", () => ApplyPresetAndSync("Auditorium")),
            UiHelpers.MakeButton("Hafif Paket (5)", "compact", () => ApplyPresetAndSync("Essential")),
            moduleCountLabel);

        var modGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", (AppModuleCatalog.All.Count + 1) / 2)))
        };

        for (int i = 0; i < AppModuleCatalog.All.Count; i++)
        {
            var mod = AppModuleCatalog.All[i];
            int row = i / 2;
            int col = i % 2;

            var chk = new CheckBox
            {
                IsChecked = AppModuleCatalog.IsEnabled(workingSettings, mod.Id),
                VerticalAlignment = VerticalAlignment.Center
            };
            chk.IsCheckedChanged += (_, _) =>
            {
                AppModuleCatalog.SetEnabled(workingSettings, mod.Id, chk.IsChecked == true);
                int cnt = moduleChecks.Values.Count(c => c.IsChecked == true);
                moduleCountLabel.Text = $"{cnt} / {AppModuleCatalog.All.Count} modül seçili";
                RefreshStartupOptions();
            };
            moduleChecks[mod.Id] = chk;

            var accent = Color.Parse(mod.ColorHex);
            var iconTile = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(30, accent.R, accent.G, accent.B)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = AppIcons.Create(AppIcons.ForModule(mod.Id), 15, new SolidColorBrush(accent))
            };

            var cardBody = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
            Grid.SetColumn(chk, 0);
            Grid.SetColumn(iconTile, 1);
            iconTile.Margin = new Thickness(6, 0, 8, 0);
            var textCol = new StackPanel
            {
                Spacing = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = mod.Title, FontWeight = FontWeight.SemiBold, FontSize = 12.5 },
                    new TextBlock { Text = mod.ShortDescription, Classes = { "muted" }, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                }
            };
            Grid.SetColumn(textCol, 2);
            cardBody.Children.Add(chk);
            cardBody.Children.Add(iconTile);
            cardBody.Children.Add(textCol);

            var modCard = new Border
            {
                Classes = { "cardInteractive" },
                Margin = new Thickness(col == 0 ? 0 : 4, row == 0 ? 0 : 4, col == 1 ? 0 : 4, 0),
                Padding = new Thickness(10, 8),
                Child = cardBody
            };
            modCard.PointerPressed += (_, e) =>
            {
                if (!UiHelpers.IsInsideVisual<CheckBox>(e.Source, modCard) && e.GetCurrentPoint(modCard).Properties.IsLeftButtonPressed)
                    chk.IsChecked = !(chk.IsChecked == true);
            };

            Grid.SetRow(modCard, row);
            Grid.SetColumn(modCard, col);
            modGrid.Children.Add(modCard);
        }

        var step1Panel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Hangi modüllerle çalışacaksınız?", Classes = { "h2" } },
                new TextBlock
                {
                    Text = "Seçmediğiniz modüller gizlenerek arayüz sadeleşir. İhtiyacınız oldukça Ayarlar'dan tek tıkla açabilirsiniz.",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                },
                presetRow,
                modGrid
            }
        };

        // ─── Step 2: Optional School Info & Visual Theme Cards ───
        var schoolNameBox = new TextBox { Text = profile.SchoolName, Watermark = "Örn: Atatürk Anadolu Lisesi" };
        var provinceBox = new TextBox { Text = profile.Province, Watermark = "Örn: Ankara" };
        var districtBox = new TextBox { Text = profile.District, Watermark = "Örn: Çankaya" };
        var principalBox = new TextBox { Text = profile.PrincipalName, Watermark = "Örn: Ahmet Yılmaz" };

        var themePicker = SettingsView.BuildThemePicker(
            (AppTheme)workingSettings.ThemeIndex,
            theme =>
            {
                workingSettings.ThemeIndex = (int)theme;
                ThemeManager.ApplyTheme(theme);
            },
            out _,
            compact: true);

        var locGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var provCol = UiHelpers.MakeLabeled("İl", provinceBox);
        var distCol = UiHelpers.MakeLabeled("İlçe", districtBox);
        Grid.SetColumn(provCol, 0);
        Grid.SetColumn(distCol, 2);
        locGrid.Children.Add(provCol);
        locGrid.Children.Add(distCol);

        var step2Panel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Okul Bilgileri (İsteğe Bağlı) ve Tema", Classes = { "h2" } },
                new TextBlock
                {
                    Text = "Resmi çıktılarda başlıkların otomatik dolması için şimdi girebilir veya boş bırakabilirsiniz.",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                },
                UiHelpers.MakeLabeled("Okul / Kurum Adı", schoolNameBox),
                locGrid,
                UiHelpers.MakeLabeled("Okul Müdürü Adı Soyadı", principalBox),
                new Separator { Margin = new Thickness(0, 4) },
                themePicker
            }
        };

        // ─── Step 3: System, Updates & Behavior ───
        var chkUpdates = new CheckBox
        {
            Content = "Açılışta yeni sürüm güncellemelerini sessizce kontrol et",
            IsChecked = workingSettings.CheckUpdatesOnStartup
        };
        var chkTray = new CheckBox
        {
            Content = "Zil aktifken pencere kapatıldığında sistem tepsisinde çalışmaya devam et",
            IsChecked = workingSettings.MinimizeToTrayWhenBellActive
        };
        var chkAutostart = new CheckBox
        {
            Content = "Bilgisayar açılışında sistem tepsisinde otomatik başlat",
            IsChecked = initialAutostart
        };
        var chkBounds = new CheckBox
        {
            Content = "Pencere boyutunu hatırla",
            IsChecked = workingSettings.RememberWindowBounds
        };

        RefreshStartupOptions();

        var step3Panel = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Başlangıç ve Sistem Tercihleri", Classes = { "h2" } },
                new TextBlock
                {
                    Text = "Bu ayarları istediğiniz zaman sağ üstteki Ayarlar butonundan değiştirebilirsiniz.",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                },
                UiHelpers.MakeLabeled("Açılış Sayfası", startupCombo),
                new Border
                {
                    Classes = { "card" },
                    Padding = new Thickness(14),
                    Child = new StackPanel
                    {
                        Spacing = 10,
                        Children = { chkUpdates, chkTray, chkAutostart, chkBounds }
                    }
                }
            }
        };

        var stepHost = new ScrollViewer
        {
            Margin = new Thickness(0, 4, 0, 12),
            Content = step1Panel
        };

        // ─── Footer Navigation ───
        var btnBack = UiHelpers.MakeIconButton(AppIconKey.ArrowLeft, "Geri", null, null, null, 14);
        var btnNext = UiHelpers.MakeIconButton(AppIconKey.ArrowRight, "İleri", "primary", null, null, 14);
        // Preserve existing customizations on quick skip instead of resetting to All
        var btnSkip = UiHelpers.MakeButton("Şimdilik Geç", "ghost", () => CommitAll(useQuickSkip: true));

        void CommitAll(bool useQuickSkip)
        {
            workingSettings.FirstRunCompleted = true;
            if (!useQuickSkip)
            {
                workingSettings.CheckUpdatesOnStartup = chkUpdates.IsChecked == true;
                workingSettings.MinimizeToTrayWhenBellActive = chkTray.IsChecked == true;
                workingSettings.RememberWindowBounds = chkBounds.IsChecked == true;
                if (startupCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string sp)
                    workingSettings.StartupPage = sp;

                if (!string.IsNullOrWhiteSpace(schoolNameBox.Text))
                    profile.SchoolName = schoolNameBox.Text.Trim();
                if (!string.IsNullOrWhiteSpace(provinceBox.Text))
                    profile.Province = provinceBox.Text.Trim();
                if (!string.IsNullOrWhiteSpace(districtBox.Text))
                    profile.District = districtBox.Text.Trim();
                if (!string.IsNullOrWhiteSpace(principalBox.Text))
                    profile.PrincipalName = principalBox.Text.Trim();
                SchoolProfileStore.Save(profile);

                bool wantAutostart = chkAutostart.IsChecked == true;
                if (wantAutostart != initialAutostart)
                {
                    AutostartManager.SetEnabled(wantAutostart, out _);
                }
            }

            settings.ThemeIndex = workingSettings.ThemeIndex;
            settings.RoleFilter = workingSettings.RoleFilter;
            settings.EnabledModules = workingSettings.EnabledModules;
            settings.FirstRunCompleted = true;
            settings.CheckUpdatesOnStartup = workingSettings.CheckUpdatesOnStartup;
            settings.MinimizeToTrayWhenBellActive = workingSettings.MinimizeToTrayWhenBellActive;
            settings.RememberWindowBounds = workingSettings.RememberWindowBounds;
            settings.StartupPage = workingSettings.StartupPage;
            AppSettingsStore.Save(settings);

            completed = true;
            dlg.Close();
        }

        void ShowStep(int nextStep)
        {
            step = Math.Clamp(nextStep, 0, 2);
            stepHost.Content = step switch
            {
                0 => step1Panel,
                1 => step2Panel,
                _ => step3Panel
            };
            btnBack.IsVisible = step > 0;
            btnNext.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    AppIcons.Create(step == 2 ? AppIconKey.Check : AppIconKey.ArrowRight, 14),
                    new TextBlock { Text = step == 2 ? "Kurulumu Tamamla" : "İleri", VerticalAlignment = VerticalAlignment.Center }
                }
            };
            btnNext.Classes.Clear();
            btnNext.Classes.Add(step == 2 ? "success" : "primary");

            for (int i = 0; i < 3; i++)
            {
                bool active = i == step;
                bool done = i < step;
                if (active)
                {
                    stepBadges[i][!Border.BackgroundProperty] = stepBadges[i].GetResourceObservable("AccentBrush").ToBinding();
                    stepBadges[i][!Border.BorderBrushProperty] = stepBadges[i].GetResourceObservable("AccentBrush").ToBinding();
                    stepBadgeTexts[i][!TextBlock.ForegroundProperty] = stepBadgeTexts[i].GetResourceObservable("TextOnAccentBrush").ToBinding();
                }
                else if (done)
                {
                    stepBadges[i][!Border.BackgroundProperty] = stepBadges[i].GetResourceObservable("SuccessSoftBrush").ToBinding();
                    stepBadges[i][!Border.BorderBrushProperty] = stepBadges[i].GetResourceObservable("SuccessBrush").ToBinding();
                    stepBadgeTexts[i][!TextBlock.ForegroundProperty] = stepBadgeTexts[i].GetResourceObservable("SuccessBrush").ToBinding();
                }
                else
                {
                    stepBadges[i].Background = Brushes.Transparent;
                    stepBadges[i][!Border.BorderBrushProperty] = stepBadges[i].GetResourceObservable("CardBorderBrush").ToBinding();
                    stepBadgeTexts[i][!TextBlock.ForegroundProperty] = stepBadgeTexts[i].GetResourceObservable("MutedTextBrush").ToBinding();
                }
            }
        }

        btnBack.Click += (_, _) => ShowStep(step - 1);
        btnNext.Click += (_, _) =>
        {
            if (step < 2) ShowStep(step + 1);
            else CommitAll(useQuickSkip: false);
        };

        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                dlg.Close();
            }
        };

        RefreshModuleCheckboxesFromWorking();
        ShowStep(0);

        var footerBar = UiHelpers.CreateResponsiveBar(
            btnSkip,
            UiHelpers.MakeWrapRow(8, 0, btnBack, btnNext));

        var rootGrid = new Grid
        {
            Margin = new Thickness(18),
            RowDefinitions = new RowDefinitions("Auto,*,Auto")
        };
        Grid.SetRow(stepHeaderRow, 0);
        Grid.SetRow(stepHost, 1);
        Grid.SetRow(footerBar, 2);
        rootGrid.Children.Add(stepHeaderRow);
        rootGrid.Children.Add(stepHost);
        rootGrid.Children.Add(footerBar);

        dlg.Closing += (_, _) =>
        {
            if (!completed)
                ThemeManager.ApplyTheme((AppTheme)ThemeManager.NormalizeThemeIndex(originalThemeIndex));
        };

        dlg.Content = rootGrid;
        await dlg.ShowDialog(owner);
        return completed;
    }
}
