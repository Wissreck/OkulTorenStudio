using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Petition;

namespace OkulTorenStudio.App.Views;

public class PetitionView : UserControl, IDisposable
{
    private List<PetitionTemplate> _templates = PetitionStore.LoadAll();
    private PetitionTemplate? _active;
    private readonly Dictionary<string, TextBox> _fieldBoxes = new(StringComparer.OrdinalIgnoreCase);
    private string _searchQuery = string.Empty;
    private double _zoom = 1.0;
    private bool _suppressUiEvents;
    private bool _previewDirty;
    private bool _disposed;
    private readonly DispatcherTimer _previewDebounceTimer;

    // Left column
    private readonly TextBox _searchBox = new() { Watermark = "Dilekçe veya yazı ara..." };
    private readonly ListBox _templateListBox = new() { MinHeight = 0, ClipToBounds = true };
    private bool _autoFitZoom = true;

    // Middle Tab 1: Form Fill
    private readonly CheckBox _showLogoCheck = new() { Content = "Makam üstünde okul logosu göster", IsChecked = true };
    private readonly StackPanel _formFieldsPanel = new() { Spacing = 8 };

    // Middle Tab 2: Template Structure
    private readonly TextBox _tplNameBox = new() { Watermark = "Şablon Adı" };
    private readonly TextBox _tplCatBox = new() { Watermark = "Kategori" };
    private readonly TextBox _tplHeaderBox = new() { AcceptsReturn = true, MinHeight = 56, Watermark = "Makam Başlığı (örn. {{OKUL_ADI}} MÜDÜRLÜĞÜNE)" };
    private readonly TextBox _tplSubjectBox = new() { Watermark = "Konu" };
    private readonly TextBox _tplDateBox = new() { Watermark = "{{TARIH}}" };
    private readonly TextBox _tplBodyBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 140, Watermark = "Dilekçe gövde metni ({{ALAN_ADI}} kullanabilirsiniz)" };
    private readonly TextBox _tplSignerNameBox = new() { Watermark = "{{AD_SOYAD}} veya {{MUDUR_ADI}}" };
    private readonly TextBox _tplSignerTitleBox = new() { Watermark = "Unvan (örn. Okul Müdürü / Öğretmen)" };
    private readonly TextBox _tplFooterLeftBox = new() { AcceptsReturn = true, MinHeight = 58, Watermark = "Sol alt adres / T.C. / telefon / ekler..." };

    // Right column: A4 Live Paper Preview
    private readonly TextBlock _zoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 44 };
    private readonly Image _a4PreviewImage = new() { Stretch = Stretch.Uniform };
    private Bitmap? _previewBitmap;

    public PetitionView()
    {
        _zoom = 0.78;
        if (_templates.Count > 0) _active = _templates[0];
        _previewDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _previewDebounceTimer.Tick += (_, _) =>
        {
            _previewDebounceTimer.Stop();
            RefreshA4Preview();
        };
        EffectiveViewportChanged += (_, _) =>
        {
            if (_previewDirty && IsEffectivelyVisible)
                RefreshA4Preview();
        };

        // ─── Left Column: Templates ───
        _searchBox.TextChanged += (_, _) =>
        {
            _searchQuery = _searchBox.Text?.Trim() ?? string.Empty;
            RebuildTemplateList();
        };

        _templateListBox.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_templateListBox.SelectedItem is ListBoxItem li && li.Tag is string id)
            {
                _active = _templates.FirstOrDefault(t => t.Id == id);
                LoadActiveTemplateToUi();
            }
        };

        var leftHeader = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 6),
            Children =
            {
                new TextBlock { Text = "Resmi Yazı & Dilekçe Şablonları", Classes = { "sectionTitle" }, TextWrapping = TextWrapping.Wrap },
                _searchBox
            }
        };

        var crudRow = new UniformGrid { Columns = 3 };
        var btnNew = UiHelpers.MakeButton("+ Yeni", "primary", AddNewTemplate);
        btnNew.Margin = new Thickness(0, 0, 3, 0);
        btnNew.FontSize = 11.5;
        btnNew.Padding = new Thickness(6, 5);
        var btnDup = UiHelpers.MakeButton("Çoğalt", null, DuplicateTemplate);
        btnDup.Margin = new Thickness(1, 0, 1, 0);
        btnDup.FontSize = 11.5;
        btnDup.Padding = new Thickness(6, 5);
        var btnDel = UiHelpers.MakeButton("Sil", "danger", DeleteTemplate);
        btnDel.Margin = new Thickness(3, 0, 0, 0);
        btnDel.FontSize = 11.5;
        btnDel.Padding = new Thickness(6, 5);
        crudRow.Children.Add(btnNew);
        crudRow.Children.Add(btnDup);
        crudRow.Children.Add(btnDel);

        var btnMerge = UiHelpers.MakeButton("Hazır Şablonları Tamamla (10)", null, MergeBuiltIns);
        btnMerge.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnMerge.FontSize = 11.5;
        btnMerge.Padding = new Thickness(8, 6);

        var leftFooter = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { crudRow, btnMerge }
        };

        var leftLayout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), ClipToBounds = true };
        Grid.SetRow(leftHeader, 0);
        Grid.SetRow(_templateListBox, 1);
        Grid.SetRow(leftFooter, 2);
        leftLayout.Children.Add(leftHeader);
        leftLayout.Children.Add(_templateListBox);
        leftLayout.Children.Add(leftFooter);

        var leftCard = UiHelpers.CreateCard(leftLayout, 10);
        leftCard.ClipToBounds = true;

        // ─── Middle Column: 2-Tab Form + Structure Editor ───
        _showLogoCheck.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _active is null) return;
            _active.ShowSchoolLogo = _showLogoCheck.IsChecked == true;
            RefreshA4Preview();
        };

        var formTab = new DockPanel
        {
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                new StackPanel
                {
                    Spacing = 8,
                    Margin = new Thickness(0, 0, 0, 8),
                    Children =
                    {
                        UiHelpers.MakeButton("🏫 Okul Profili Bilgilerini Doldur", "primary", FillFromSchoolProfile),
                        _showLogoCheck
                    }
                }.Also(s => DockPanel.SetDock(s, Dock.Top)),
                new ScrollViewer { Content = _formFieldsPanel }
            }
        };

        var structSaveBtn = UiHelpers.MakeButton("💾 Şablon Yapısını Kaydet", "primary", SaveStructureEdits);
        var structTab = new DockPanel
        {
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                structSaveBtn.Also(b => { b.Margin = new Thickness(0, 8, 0, 0); DockPanel.SetDock(b, Dock.Bottom); }),
                new ScrollViewer
                {
                    Content = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            UiHelpers.MakeLabeled("Şablon Adı:", _tplNameBox),
                            UiHelpers.MakeLabeled("Kategori:", _tplCatBox),
                            UiHelpers.MakeLabeled("Makam Başlığı (Üst Orta - Kalın):", _tplHeaderBox),
                            UiHelpers.MakeLabeled("Konu (Üst Sol):", _tplSubjectBox),
                            UiHelpers.MakeLabeled("Tarih (Sağ Üst & İmza Üstü):", _tplDateBox),
                            UiHelpers.MakeLabeled("Dilekçe Ana Gövde Metni:", _tplBodyBox),
                            UiHelpers.MakeLabeled("İmza Ad Soyad (Sağ Alt):", _tplSignerNameBox),
                            UiHelpers.MakeLabeled("İmza Unvanı (Sağ Alt):", _tplSignerTitleBox),
                            UiHelpers.MakeLabeled("Sol Alt İletişim / Adres / T.C. / Ekler:", _tplFooterLeftBox)
                        }
                    }
                }
            }
        };

        foreach (var box in new[] { _tplHeaderBox, _tplSubjectBox, _tplDateBox, _tplBodyBox, _tplSignerNameBox, _tplSignerTitleBox, _tplFooterLeftBox })
        {
            box.TextChanged += (_, _) => { if (!_suppressUiEvents) SchedulePreviewRefresh(); };
        }

        var middleTabs = new TabControl();
        middleTabs.Items.Add(new TabItem { Header = "✍ Formu Doldur", Padding = new Thickness(9, 5), Content = formTab });
        middleTabs.Items.Add(new TabItem { Header = "⚙ Şablon Düzeni", Padding = new Thickness(9, 5), Content = structTab });
        var middleCard = UiHelpers.CreateCard(middleTabs, 12);

        // ─── Right Column: WYSIWYG Shadowed A4 Paper Desk ───
        var a4PaperCard = new Border
        {
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(16),
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(2),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 24,
                Color = Color.FromArgb(48, 15, 23, 42)
            }),
            Child = _a4PreviewImage
        };

        var a4DeskScroll = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = a4PaperCard
        };
        a4DeskScroll.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));

        void FitPreviewToWidth()
        {
            double avail = a4DeskScroll.Bounds.Width - 52;
            if (avail > 200)
            {
                double next = Math.Clamp(avail / 660.0, 0.48, 1.10);
                if (Math.Abs(next - _zoom) > 0.03)
                {
                    _zoom = next;
                    RefreshA4Preview();
                }
            }
        }
        a4DeskScroll.SizeChanged += (_, _) => { if (_autoFitZoom) FitPreviewToWidth(); };

        var previewZoomGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "A4 Önizleme", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) },
                UiHelpers.MakeButton("−", null, () => { _autoFitZoom = false; SetZoom(_zoom - 0.12); }),
                _zoomLabel,
                UiHelpers.MakeButton("+", null, () => { _autoFitZoom = false; SetZoom(_zoom + 0.12); }),
                UiHelpers.MakeButton("Sığdır", null, () => { _autoFitZoom = true; FitPreviewToWidth(); })
            }
        };

        var previewExportGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeButton("📋 Kopyala", null, () => _ = CopyTextAsync()),
                UiHelpers.MakeButton("PDF İndir", "primary", () => _ = ExportPdfAsync()),
                UiHelpers.MakeButton("Word (.docx)", "success", () => _ = ExportDocxAsync())
            }
        };

        var previewToolbar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 7),
            Child = UiHelpers.MakeWrapRow(12, 6, previewZoomGroup, previewExportGroup)
        };

        var rightPane = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(previewToolbar, 0);
        Grid.SetRow(a4DeskScroll, 1);
        rightPane.Children.Add(previewToolbar);
        rightPane.Children.Add(a4DeskScroll);

        // Assemble 3 columns
        var mainGrid = new Grid
        {
            Margin = new Thickness(14, 8, 14, 14),
            ColumnDefinitions = new ColumnDefinitions("248,10,312,10,*")
        };
        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(middleCard, 2);
        Grid.SetColumn(rightPane, 4);
        mainGrid.Children.Add(leftCard);
        mainGrid.Children.Add(middleCard);
        mainGrid.Children.Add(rightPane);

        Content = mainGrid;

        RebuildTemplateList();
        LoadActiveTemplateToUi();
    }

    private void RebuildTemplateList()
    {
        _suppressUiEvents = true;
        _templateListBox.Items.Clear();

        foreach (var t in _templates)
        {
            if (!string.IsNullOrWhiteSpace(_searchQuery) &&
                !t.Name.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) &&
                !t.Category.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var item = new ListBoxItem
            {
                Tag = t.Id,
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = t.Category, FontSize = 11, Classes = { "muted" } }
                    }
                }
            };
            _templateListBox.Items.Add(item);
            if (_active is not null && t.Id == _active.Id)
            {
                _templateListBox.SelectedItem = item;
            }
        }
        _suppressUiEvents = false;
    }

    private void LoadActiveTemplateToUi()
    {
        if (_active is null)
        {
            _formFieldsPanel.Children.Clear();
            return;
        }

        _suppressUiEvents = true;
        _showLogoCheck.IsChecked = _active.ShowSchoolLogo;
        _tplNameBox.Text = _active.Name;
        _tplCatBox.Text = _active.Category;
        _tplHeaderBox.Text = _active.InstitutionHeader;
        _tplSubjectBox.Text = _active.SubjectTemplate;
        _tplDateBox.Text = _active.DateTemplate;
        _tplBodyBox.Text = _active.BodyTemplate;
        _tplSignerNameBox.Text = _active.SignerNameTemplate;
        _tplSignerTitleBox.Text = _active.SignerTitleTemplate;
        _tplFooterLeftBox.Text = _active.FooterLeftTemplate;
        _suppressUiEvents = false;

        RebuildFormInputs();
        RefreshA4Preview();
    }

    private void RebuildFormInputs()
    {
        _formFieldsPanel.Children.Clear();
        var oldValues = _fieldBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        _fieldBoxes.Clear();

        if (_active is null) return;
        var profile = SchoolProfileStore.Load();
        var defaults = profile.BuildDefaultPetitionValues();

        foreach (var key in _active.ExtractPlaceholders())
        {
            string val = defaults.TryGetValue(key, out var profVal) && !string.IsNullOrWhiteSpace(profVal)
                ? profVal
                : (oldValues.TryGetValue(key, out var prevVal) ? prevVal : string.Empty);

            var tb = new TextBox
            {
                Text = val,
                Watermark = FormatKeyDisplay(key)
            };
            tb.TextChanged += (_, _) => { if (!_suppressUiEvents) SchedulePreviewRefresh(); };
            _fieldBoxes[key] = tb;
            _formFieldsPanel.Children.Add(UiHelpers.MakeLabeled(FormatKeyDisplay(key) + $" ({{{{{key}}}}})", tb));
        }
    }

    private void SchedulePreviewRefresh()
    {
        if (_disposed) return;
        _previewDebounceTimer.Stop();
        _previewDebounceTimer.Start();
    }

    private void FillFromSchoolProfile()
    {
        var defaults = SchoolProfileStore.Load().BuildDefaultPetitionValues();
        _suppressUiEvents = true;
        try
        {
            foreach (var (key, tb) in _fieldBoxes)
            {
                if (defaults.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v))
                {
                    tb.Text = v;
                }
            }
        }
        finally
        {
            _suppressUiEvents = false;
        }
        RefreshA4Preview();
    }

    private Dictionary<string, string> CollectCurrentValues()
    {
        var dict = SchoolProfileStore.Load().BuildDefaultPetitionValues();
        foreach (var (k, tb) in _fieldBoxes)
        {
            dict[k] = tb.Text ?? string.Empty;
        }
        return dict;
    }

    private RenderedPetitionDocument BuildCurrentDocument()
    {
        var tpl = _active ?? new PetitionTemplate { Name = "Resmi Dilekçe" };
        var temp = new PetitionTemplate
        {
            Id = tpl.Id,
            Name = string.IsNullOrWhiteSpace(_tplNameBox.Text) ? tpl.Name : _tplNameBox.Text.Trim(),
            Category = _tplCatBox.Text?.Trim() ?? tpl.Category,
            InstitutionHeader = _tplHeaderBox.Text ?? tpl.InstitutionHeader,
            SubjectTemplate = _tplSubjectBox.Text ?? tpl.SubjectTemplate,
            DateTemplate = _tplDateBox.Text ?? tpl.DateTemplate,
            BodyTemplate = _tplBodyBox.Text ?? tpl.BodyTemplate,
            SignerNameTemplate = _tplSignerNameBox.Text ?? tpl.SignerNameTemplate,
            SignerTitleTemplate = _tplSignerTitleBox.Text ?? tpl.SignerTitleTemplate,
            FooterLeftTemplate = _tplFooterLeftBox.Text ?? tpl.FooterLeftTemplate,
            ShowSchoolLogo = _showLogoCheck.IsChecked == true
        };
        return temp.RenderStructured(CollectCurrentValues());
    }

    private void RefreshA4Preview()
    {
        if (_disposed) return;
        _previewDebounceTimer.Stop();
        if (!IsEffectivelyVisible)
        {
            _previewDirty = true;
            return;
        }
        _previewDirty = false;

        var profile = SchoolProfileStore.Load();
        var doc = BuildCurrentDocument();
        bool showLogo = _showLogoCheck.IsChecked == true;
        int renderW = (int)Math.Clamp(Math.Round(660 * _zoom), 380, 1400);
        _zoomLabel.Text = $"{(int)Math.Round(_zoom * 100)}%";

        using var sk = OfficialDocumentPdfRenderer.RenderPetitionA4PreviewBitmap(profile, doc, showLogo, renderW);
        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);
        var old = _previewBitmap;
        _previewBitmap = nextBmp;
        _a4PreviewImage.Source = nextBmp;
        _a4PreviewImage.Width = renderW;
        old?.Dispose();
    }

    private void SetZoom(double next)
    {
        _zoom = Math.Clamp(next, 0.55, 1.85);
        RefreshA4Preview();
    }

    private void SaveStructureEdits()
    {
        if (_active is null) return;
        _active.Name = string.IsNullOrWhiteSpace(_tplNameBox.Text) ? _active.Name : _tplNameBox.Text.Trim();
        _active.Category = string.IsNullOrWhiteSpace(_tplCatBox.Text) ? "Özel Şablon" : _tplCatBox.Text.Trim();
        _active.InstitutionHeader = _tplHeaderBox.Text ?? string.Empty;
        _active.SubjectTemplate = _tplSubjectBox.Text ?? string.Empty;
        _active.DateTemplate = _tplDateBox.Text ?? "{{TARIH}}";
        _active.BodyTemplate = _tplBodyBox.Text ?? string.Empty;
        _active.SignerNameTemplate = _tplSignerNameBox.Text ?? string.Empty;
        _active.SignerTitleTemplate = _tplSignerTitleBox.Text ?? string.Empty;
        _active.FooterLeftTemplate = _tplFooterLeftBox.Text ?? string.Empty;
        _active.ShowSchoolLogo = _showLogoCheck.IsChecked == true;

        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        RebuildFormInputs();
        RefreshA4Preview();
    }

    private void AddNewTemplate()
    {
        var t = new PetitionTemplate
        {
            Id = "custom_" + Guid.NewGuid().ToString("N")[..6],
            Name = $"Yeni Resmi Yazı {_templates.Count + 1}",
            Category = "Özel Yazı",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE\n{{ILCE}} / {{IL}}",
            SubjectTemplate = "{{KONU_OZETI}}",
            DateTemplate = "{{TARIH}}",
            BodyTemplate = "İlgi yazınız doğrultusunda {{ACIKLAMA}} hususunda gereğini arz ederim.",
            SignerNameTemplate = "{{AD_SOYAD}}",
            SignerTitleTemplate = "{{UNVAN}}",
            FooterLeftTemplate = "Adres: {{ADRES}}\nTel: {{TELEFON}}"
        };
        _templates.Add(t);
        _active = t;
        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        LoadActiveTemplateToUi();
    }

    private void DuplicateTemplate()
    {
        if (_active is null) return;
        var copy = new PetitionTemplate
        {
            Id = "custom_" + Guid.NewGuid().ToString("N")[..6],
            Name = _active.Name + " (Kopya)",
            Category = _active.Category,
            InstitutionHeader = _active.InstitutionHeader,
            SubjectTemplate = _active.SubjectTemplate,
            DateTemplate = _active.DateTemplate,
            BodyTemplate = _active.BodyTemplate,
            SignerNameTemplate = _active.SignerNameTemplate,
            SignerTitleTemplate = _active.SignerTitleTemplate,
            FooterLeftTemplate = _active.FooterLeftTemplate,
            ShowSchoolLogo = _active.ShowSchoolLogo
        };
        _templates.Add(copy);
        _active = copy;
        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        LoadActiveTemplateToUi();
    }

    private void DeleteTemplate()
    {
        if (_active is null || _templates.Count <= 1) return;
        _templates.Remove(_active);
        _active = _templates[0];
        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        LoadActiveTemplateToUi();
    }

    private void MergeBuiltIns()
    {
        int added = PetitionStore.MergeBuiltInTemplates(_templates);
        if (added > 0) PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            _ = UiHelpers.ShowInfoAsync(w, "Şablon Kütüphanesi", added > 0 ? $"{added} eksik resmi MEB şablonu eklendi." : "Tüm hazır şablonlar zaten mevcut.");
        }
    }

    private async Task CopyTextAsync()
    {
        var doc = BuildCurrentDocument();
        var full = $"{doc.InstitutionHeader}\n\nKonu: {doc.SubjectLine}   ({doc.DateLine})\n\n{doc.BodyText}\n\n{doc.SignerName}\n{doc.SignerTitle}\n\n{doc.FooterLeftText}";
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(full);
        }
    }

    private async Task ExportPdfAsync()
    {
        var doc = BuildCurrentDocument();
        var path = await UiHelpers.PickSaveFileAsync(this, "Dilekçeyi PDF Olarak Kaydet", SanitizeFileName(doc.DocumentTitle) + ".pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        var profile = SchoolProfileStore.Load();
        bool showLogo = _showLogoCheck.IsChecked == true;
        var res = await Task.Run(() => (Ok: OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, doc, path, showLogo, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "PDF Oluşturuldu" : "Hata", res.Ok ? $"Resmi dilekçe PDF olarak kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportDocxAsync()
    {
        var doc = BuildCurrentDocument();
        var path = await UiHelpers.PickSaveFileAsync(this, "Dilekçeyi Word (DOCX) Olarak Kaydet", SanitizeFileName(doc.DocumentTitle) + ".docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;
        var profile = SchoolProfileStore.Load();
        var res = await Task.Run(() => (Ok: DocxExporter.ExportStructuredPetitionDocx(profile, doc, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Word Oluşturuldu" : "Hata", res.Ok ? $"Word (DOCX) belgesi kaydedildi:\n{path}" : res.Err);
        }
    }

    private static string FormatKeyDisplay(string key) => key.Replace('_', ' ');

    private static string SanitizeFileName(string name)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        return string.Join("_", (name ?? "Dilekce").Split(invalid, StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _previewDebounceTimer.Stop();
        _a4PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
