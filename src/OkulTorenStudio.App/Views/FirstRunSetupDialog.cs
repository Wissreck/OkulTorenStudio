using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
        var originalThemeIndex = settings.ThemeIndex;
        bool initialAutostart = AutostartManager.IsEnabled();

        var dlg = new Window
        {
            Title = "OkulTorenStudio — İlk Kurulum Sihirbazı",
            Width = 760,
            Height = 560,
            MinWidth = 580,
            MinHeight = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = true
        };

        dlg.Opened += (_, _) =>
        {
            var screen = dlg.Screens.ScreenFromWindow(dlg) ?? dlg.Screens.Primary;
            if (screen is not null && screen.WorkingArea.Width > 0 && screen.WorkingArea.Height > 0)
            {
                double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
                double maxW = Math.Max(480, screen.WorkingArea.Width / scale - 32);
                double maxH = Math.Max(380, screen.WorkingArea.Height / scale - 32);
                if (dlg.MinWidth > maxW) dlg.MinWidth = maxW;
                if (dlg.MinHeight > maxH) dlg.MinHeight = maxH;
                if (dlg.Width > maxW) dlg.Width = maxW;
                if (dlg.Height > maxH) dlg.Height = maxH;
            }
        };

        // ─── Step Header Badges ───
        var stepBadges = new Border[3];
        var stepBadgeTexts = new TextBlock[3];
        var stepTitles = new[] { "1. Modül Seçimi", "2. Okul & Tema", "3. Sistem & Güncelleme" };
        var stepHeaderRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 10) };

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
                Padding = new Thickness(8, 6),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 2 ? 0 : 4, 0),
                BorderThickness = new Thickness(1),
                Child = tb
            };
            stepBadges[i] = bdr;
            stepBadgeTexts[i] = tb;
            stepHeaderRow.Children.Add(bdr);
        }

        // ─── Step 1 Controls: Module Selection ───
        var moduleChecks = new Dictionary<AppModuleId, CheckBox>();
        var moduleCountLabel = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var startupCombo = new ComboBox { MinWidth = 260 };

        void RefreshStartupOptions()
        {
            var prevTag = (startupCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? workingSettings.StartupPage;
            startupCombo.Items.Clear();
            startupCombo.Items.Add(new ComboBoxItem { Content = "🏠 Ana Menü (Tüm seçili modüller)", Tag = "Home" });
            int selIdx = 0;
            int idx = 1;
            foreach (var mod in AppModuleCatalog.All)
            {
                if (!AppModuleCatalog.IsEnabled(workingSettings, mod.Id)) continue;
                startupCombo.Items.Add(new ComboBoxItem { Content = $"{mod.Title}", Tag = mod.Key });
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
            UiHelpers.MakeButton("Tümü (11)", "primary", () => ApplyPresetAndSync("All")),
            UiHelpers.MakeButton("Okul İdaresi (6)", null, () => ApplyPresetAndSync("Admin")),
            UiHelpers.MakeButton("Konferans & Tören (5)", null, () => ApplyPresetAndSync("Auditorium")),
            UiHelpers.MakeButton("Hafif Paket (5)", null, () => ApplyPresetAndSync("Essential")),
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

            var pill = new Border
            {
                Background = new SolidColorBrush(Color.Parse(mod.ColorHex)),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = mod.Badge, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeight.Bold }
            };

            var cardBody = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Grid.SetColumn(chk, 0);
            var textCol = new StackPanel
            {
                Spacing = 2,
                Margin = new Thickness(6, 0, 6, 0),
                Children =
                {
                    new TextBlock { Text = mod.Title, FontWeight = FontWeight.SemiBold, FontSize = 12.5 },
                    new TextBlock { Text = mod.ShortDescription, Classes = { "muted" }, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                }
            };
            Grid.SetColumn(textCol, 1);
            Grid.SetColumn(pill, 2);
            cardBody.Children.Add(chk);
            cardBody.Children.Add(textCol);
            cardBody.Children.Add(pill);

            var modCard = new Border
            {
                Classes = { "card" },
                Margin = new Thickness(4),
                Padding = new Thickness(10, 8),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = cardBody
            };
            modCard.PointerPressed += (_, e) =>
            {
                if (e.Source is not CheckBox)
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
                new TextBlock
                {
                    Text = "Hangi modüllerle çalışmak istiyorsunuz?",
                    FontSize = 15,
                    FontWeight = FontWeight.Bold
                },
                new TextBlock
                {
                    Text = "Seçmediğiniz modüller Ana Menü ve sekme menülerinden gizlenir; ihtiyacınız oldukça Ayarlar'dan tek tıkla açıp kapatabilirsiniz.",
                    Classes = { "muted" },
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                },
                presetRow,
                modGrid
            }
        };

        // ─── Step 2 Controls: Optional School Info & Theme ───
        var schoolNameBox = new TextBox { Text = profile.SchoolName, Watermark = "Örn: Atatürk Anadolu Lisesi" };
        var provinceBox = new TextBox { Text = profile.Province, Watermark = "Örn: Ankara" };
        var districtBox = new TextBox { Text = profile.District, Watermark = "Örn: Çankaya" };
        var principalBox = new TextBox { Text = profile.PrincipalName, Watermark = "Örn: Ahmet Yılmaz" };

        var themeCombo = new ComboBox { MinWidth = 280 };
        for (int i = 0; i <= ThemeManager.MaxThemeIndex; i++)
            themeCombo.Items.Add(ThemeManager.GetDisplayName((AppTheme)i));
        themeCombo.SelectedIndex = Math.Clamp(workingSettings.ThemeIndex, 0, ThemeManager.MaxThemeIndex);
        themeCombo.SelectionChanged += (_, _) =>
        {
            if (themeCombo.SelectedIndex >= 0)
            {
                workingSettings.ThemeIndex = themeCombo.SelectedIndex;
                ThemeManager.ApplyTheme((AppTheme)themeCombo.SelectedIndex);
            }
        };

        var locGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var provCol = MakeLabeled("İl:", provinceBox);
        var distCol = MakeLabeled("İlçe:", districtBox);
        Grid.SetColumn(provCol, 0);
        Grid.SetColumn(distCol, 2);
        locGrid.Children.Add(provCol);
        locGrid.Children.Add(distCol);

        var step2Panel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Okul Bilgileri (İsteğe Bağlı) ve Görünüm", FontSize = 15, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = "Dilekçe, ders programı, kelebek sınav ve nöbet çıktılarında okul başlığının otomatik dolması için isterseniz şimdi girebilir veya boş bırakıp geçebilirsiniz.",
                    Classes = { "muted" },
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                },
                MakeLabeled("Okul / Kurum Adı:", schoolNameBox),
                locGrid,
                MakeLabeled("Okul Müdürü Adı Soyadı:", principalBox),
                new Separator { Margin = new Thickness(0, 6) },
                MakeLabeled("Uygulama Teması (Anlık Önizlenir):", themeCombo)
            }
        };

        // ─── Step 3 Controls: System, Updates & Behavior ───
        var chkUpdates = new CheckBox
        {
            Content = "Açılışta GitHub üzerinden yeni sürüm güncellemelerini sessizce kontrol et",
            IsChecked = workingSettings.CheckUpdatesOnStartup
        };
        var chkTray = new CheckBox
        {
            Content = "Zil sistemi aktifken pencere kapatıldığında sistem tepsisinde arka planda çalışmaya devam et",
            IsChecked = workingSettings.MinimizeToTrayWhenBellActive
        };
        var chkAutostart = new CheckBox
        {
            Content = "Bilgisayar açılışında sistem tepsisinde otomatik başlat",
            IsChecked = initialAutostart
        };
        var chkBounds = new CheckBox
        {
            Content = "Pencere boyutunu hatırla ve sonraki açılışta aynı boyutta aç",
            IsChecked = workingSettings.RememberWindowBounds
        };

        RefreshStartupOptions();

        var step3Panel = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Sistem, Güncelleme ve Başlangıç Tercihleri", FontSize = 15, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = "Uygulama içi güncelleme denetimi, arka plan zil çalışması ve başlangıç ekranını aşağıdan ayarlayabilirsiniz. Tüm ayarlara daha sonra '⚙ Ayarlar' sekmesinden ulaşabilirsiniz.",
                    Classes = { "muted" },
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                },
                MakeLabeled("Uygulama Açıldığında Başlangıç Ekranı:", startupCombo),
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
            Margin = new Thickness(0, 4, 0, 10),
            Content = step1Panel
        };

        // ─── Footer Navigation ───
        Button btnBack = UiHelpers.MakeButton("← Geri", null);
        Button btnNext = UiHelpers.MakeButton("İleri →", "primary");
        var btnSkip = UiHelpers.MakeButton("Hızlı Geç", null, () =>
        {
            AppModuleCatalog.ApplyPreset(workingSettings, "All");
            CommitAll(useQuickSkip: true);
        });
        btnBack.Click += (_, _) => ShowStep(step - 1);
        btnNext.Click += (_, _) =>
        {
            if (step < 2) ShowStep(step + 1);
            else CommitAll(useQuickSkip: false);
        };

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

            // Copy workingSettings back into caller's settings instance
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
            btnNext.Content = step == 2 ? "✓ Kurulumu Tamamla" : "İleri →";
            btnNext.Classes.Clear();
            btnNext.Classes.Add(step == 2 ? "success" : "primary");

            for (int i = 0; i < 3; i++)
            {
                bool active = i == step;
                bool done = i < step;
                stepBadges[i].Background = active
                    ? new SolidColorBrush(Color.Parse("#2563EB"))
                    : (done ? new SolidColorBrush(Color.Parse("#16A34A")) : Brushes.Transparent);
                stepBadges[i].BorderBrush = new SolidColorBrush(Color.Parse(active ? "#2563EB" : (done ? "#16A34A" : "#64748B")));
                stepBadgeTexts[i].Foreground = (active || done) ? Brushes.White : new SolidColorBrush(Color.Parse("#64748B"));
            }
        }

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
                ThemeManager.ApplyTheme((AppTheme)Math.Clamp(originalThemeIndex, 0, ThemeManager.MaxThemeIndex));
        };

        dlg.Content = rootGrid;
        await dlg.ShowDialog(owner);
        return completed;
    }

    private static StackPanel MakeLabeled(string label, Control input) => new()
    {
        Spacing = 4,
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold },
            input
        }
    };
}
