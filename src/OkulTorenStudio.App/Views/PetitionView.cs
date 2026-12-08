using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Petition;

namespace OkulTorenStudio.App.Views;

public class PetitionView : UserControl
{
    private List<PetitionTemplate> _templates = PetitionStore.LoadAll();
    private PetitionTemplate _active;
    private readonly ListBox _listBox = new();
    private readonly TextBox _nameBox = new();
    private readonly TextBox _headerBox = new() { AcceptsReturn = true, Height = 54 };
    private readonly TextBox _bodyBox = new() { AcceptsReturn = true, Height = 150 };
    private readonly StackPanel _fieldsPanel = new() { Spacing = 6 };
    private readonly Dictionary<string, TextBox> _fieldBoxes = new();
    private readonly TextBox _previewBox = new() { IsReadOnly = true, AcceptsReturn = true, FontSize = 13 };
    private bool _loading;

    public PetitionView()
    {
        _active = _templates[0];
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                UiHelpers.MakeButton("Hazır Şablonları Ekle", null, () => _ = MergeBuiltInTemplatesAsync()),
                UiHelpers.MakeButton("Profilden Doldur", null, FillFromSchoolProfile),
                UiHelpers.MakeButton("+ Yeni Taslak", null, AddNewTemplate),
                UiHelpers.MakeButton("Taslağı Kaydet", "primary", SaveActiveTemplate),
                UiHelpers.MakeButton("Sil", "danger", DeleteActiveTemplate),
                UiHelpers.MakeButton("Resmî A4 PDF İndir", "success", () => _ = ExportPdfAsync()),
                UiHelpers.MakeButton("Word (.docx) İndir", null, () => _ = ExportDocxAsync())
            }
        };
        DockPanel.SetDock(btns, Dock.Right);
        topDock.Children.Add(btns);
        topDock.Children.Add(new TextBlock { Text = "Dilekçe Taslağı Stüdyosu", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center });

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("230,*,*") };

        // Col 0: Saved templates list
        var listDock = new DockPanel();
        var lt = UiHelpers.SectionTitle("KAYITLI TASLAKLAR");
        lt.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(lt, Dock.Top);
        listDock.Children.Add(lt);
        listDock.Children.Add(_listBox);
        var listCard = UiHelpers.CreateCard(listDock, 12);
        Grid.SetColumn(listCard, 0);
        grid.Children.Add(listCard);

        // Col 1: Template editor + placeholder inputs
        var mid = new StackPanel { Spacing = 8 };
        mid.Children.Add(UiHelpers.SectionTitle("TASLAK DÜZENLEYİCİ ({{ALAN_ADI}})"));
        mid.Children.Add(_nameBox);
        mid.Children.Add(_headerBox);
        mid.Children.Add(_bodyBox);
        mid.Children.Add(UiHelpers.SectionTitle("OTOMATİK DOLDURMA ALANLARI"));
        mid.Children.Add(_fieldsPanel);
        var midCard = UiHelpers.CreateCard(new ScrollViewer { Content = mid }, 14);
        Grid.SetColumn(midCard, 1);
        grid.Children.Add(midCard);

        // Col 2: Live A4 Preview
        var rightDock = new DockPanel();
        var rt = UiHelpers.SectionTitle("CANLI DİLEKÇE ÖNİZLEME");
        rt.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(rt, Dock.Top);
        rightDock.Children.Add(rt);
        rightDock.Children.Add(_previewBox);
        var rightCard = UiHelpers.CreateCard(rightDock, 14);
        Grid.SetColumn(rightCard, 2);
        grid.Children.Add(rightCard);

        root.Children.Add(grid);
        Content = root;

        _listBox.SelectionChanged += (_, _) =>
        {
            if (_listBox.SelectedIndex >= 0 && _listBox.SelectedIndex < _templates.Count)
                LoadTemplate(_templates[_listBox.SelectedIndex]);
        };
        _headerBox.TextChanged += (_, _) => OnTemplateEdited();
        _bodyBox.TextChanged += (_, _) => OnTemplateEdited();

        RefreshList();
        LoadTemplate(_templates[0]);
    }

    private void RefreshList()
    {
        _listBox.ItemsSource = _templates.Select(t => t.Name).ToList();
        _listBox.SelectedIndex = _templates.IndexOf(_active);
    }

    private void LoadTemplate(PetitionTemplate tpl)
    {
        _loading = true;
        _active = tpl;
        _nameBox.Text = tpl.Name;
        _headerBox.Text = tpl.InstitutionHeader;
        _bodyBox.Text = tpl.BodyTemplate;
        _loading = false;
        RebuildFieldInputs();
        UpdatePreview();
    }

    private void OnTemplateEdited()
    {
        if (_loading) return;
        _active.InstitutionHeader = _headerBox.Text ?? string.Empty;
        _active.BodyTemplate = _bodyBox.Text ?? string.Empty;
        RebuildFieldInputs();
        UpdatePreview();
    }

    private void RebuildFieldInputs()
    {
        var existing = _fieldBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text ?? string.Empty);
        var profileDefaults = SchoolProfileStore.Load().BuildDefaultPetitionValues();
        _fieldsPanel.Children.Clear();
        _fieldBoxes.Clear();
        foreach (var key in _active.ExtractPlaceholders())
        {
            string initial = string.Empty;
            if (existing.TryGetValue(key, out var prev) && !string.IsNullOrWhiteSpace(prev))
                initial = prev;
            else if (profileDefaults.TryGetValue(key, out var profVal) && !string.IsNullOrWhiteSpace(profVal))
                initial = profVal;
            else if (key == "TARIH")
                initial = DateTime.Now.ToString("dd.MM.yyyy");

            var tb = new TextBox
            {
                Watermark = key,
                Text = initial
            };
            tb.TextChanged += (_, _) => UpdatePreview();
            _fieldBoxes[key] = tb;
            _fieldsPanel.Children.Add(new StackPanel { Spacing = 2, Children = { new TextBlock { Text = key, FontSize = 11, Classes = { "muted" } }, tb } });
        }
    }

    private void UpdatePreview()
    {
        var vals = _fieldBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text ?? string.Empty);
        _previewBox.Text = _active.Render(vals);
    }

    private void AddNewTemplate()
    {
        var tpl = new PetitionTemplate { Name = $"Yeni Dilekçe {_templates.Count + 1}" };
        _templates.Add(tpl);
        PetitionStore.SaveAll(_templates);
        _active = tpl;
        RefreshList();
        LoadTemplate(tpl);
    }

    private void SaveActiveTemplate()
    {
        _active.Name = string.IsNullOrWhiteSpace(_nameBox.Text) ? "İsimsiz Dilekçe" : _nameBox.Text.Trim();
        _active.InstitutionHeader = _headerBox.Text ?? string.Empty;
        _active.BodyTemplate = _bodyBox.Text ?? string.Empty;
        PetitionStore.SaveAll(_templates);
        RefreshList();
    }

    private void DeleteActiveTemplate()
    {
        if (_templates.Count <= 1) return;
        _templates.Remove(_active);
        PetitionStore.SaveAll(_templates);
        _active = _templates[0];
        RefreshList();
        LoadTemplate(_active);
    }

    private (string Header, string Body) BuildRenderedParts()
    {
        var values = _fieldBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text ?? string.Empty);
        var temp = new PetitionTemplate
        {
            Name = _nameBox.Text ?? _active.Name,
            InstitutionHeader = _headerBox.Text ?? _active.InstitutionHeader,
            BodyTemplate = _bodyBox.Text ?? _active.BodyTemplate
        };
        return temp.RenderParts(values);
    }

    private async Task MergeBuiltInTemplatesAsync()
    {
        int added = PetitionStore.MergeBuiltInTemplates(_templates);
        if (added > 0)
        {
            PetitionStore.SaveAll(_templates);
            RefreshList();
        }
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Hazır Şablonlar",
                added > 0 ? $"{added} adet yeni resmî MEB şablonu eklendi." : "Tüm hazır şablonlar zaten listenizde mevcut.");
        }
    }

    private void FillFromSchoolProfile()
    {
        var defaults = SchoolProfileStore.Load().BuildDefaultPetitionValues();
        foreach (var (key, box) in _fieldBoxes)
        {
            if (string.IsNullOrWhiteSpace(box.Text) && defaults.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                box.Text = val;
        }
        UpdatePreview();
    }

    private async Task ExportPdfAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Resmî Dilekçeyi A4 PDF Kaydet", _active.Name + ".pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;

        var profile = SchoolProfileStore.Load();
        var (hdr, body) = BuildRenderedParts();
        OkulTorenStudio.Core.IO.OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, _active.Name, hdr, body, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Okul logolu ve resmî başlıklı A4 dilekçe PDF olarak kaydedildi.");
    }

    private async Task ExportDocxAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Dilekçeyi Word (.docx) Kaydet", _active.Name + ".docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;

        var profile = SchoolProfileStore.Load();
        var (hdr, body) = BuildRenderedParts();
        if (OkulTorenStudio.Core.IO.DocxExporter.ExportPetitionDocx(profile, _active.Name, hdr, body, path, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Word (.docx) Hazır", "Düzenlenebilir Word belgesi kaydedildi.");
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Dışa Aktarma Hatası", err);
        }
    }
}
