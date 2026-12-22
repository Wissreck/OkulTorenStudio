using Avalonia.Controls;

namespace OkulTorenStudio.App.Views;

internal sealed class WorkspaceTabEntry
{
    public WorkspaceTabEntry(Control content, string baseTitle, bool canDetach)
    {
        Content = content;
        BaseTitle = baseTitle;
        CanDetach = canDetach;
    }

    public Control Content { get; }
    public string BaseTitle { get; set; }
    public bool CanDetach { get; }
    public TabItem? DockedTabItem { get; set; }
    public TextBlock? DockedTitleBlock { get; set; }
    public DetachedTabWindow? DetachedWindow { get; set; }
    public bool IsDetached => DetachedWindow is not null;

    public string DisplayTitle => Content is SlideEditorView { IsModified: true }
        ? BaseTitle + " *"
        : BaseTitle;

    public void RefreshHeaderTitle()
    {
        var display = DisplayTitle;
        if (DockedTitleBlock is not null)
            DockedTitleBlock.Text = display;
        DetachedWindow?.UpdateTitle(display);
    }
}
