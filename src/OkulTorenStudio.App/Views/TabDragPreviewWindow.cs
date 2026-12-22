using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace OkulTorenStudio.App.Views;

internal sealed class TabDragPreviewWindow : Window
{
    private readonly TextBlock _titleBlock;

    public TabDragPreviewWindow(string title)
    {
        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        IsHitTestVisible = false;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _titleBlock = new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13
        };
        _titleBlock[!TextBlock.ForegroundProperty] = _titleBlock.GetResourceObservable("PrimaryTextBrush").ToBinding();

        var iconBlock = new TextBlock
        {
            Text = "↗",
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        iconBlock[!TextBlock.ForegroundProperty] = iconBlock.GetResourceObservable("AccentBrush").ToBinding();

        var subtitleBlock = new TextBlock
        {
            Text = "Yeni pencerede açmak için bırakın",
            FontSize = 11,
            Classes = { "muted" }
        };

        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 9),
            BorderThickness = new Thickness(1.5),
            Opacity = 0.94,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    iconBlock,
                    new StackPanel
                    {
                        Spacing = 1,
                        Children = { _titleBlock, subtitleBlock }
                    }
                }
            }
        };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("CardBgBrush").ToBinding();
        card[!Border.BorderBrushProperty] = card.GetResourceObservable("AccentBrush").ToBinding();

        Content = card;
    }

    public void UpdateTitle(string title)
    {
        _titleBlock.Text = title;
    }

    public void MoveNear(PixelPoint screenPoint)
    {
        Position = new PixelPoint(screenPoint.X + 14, screenPoint.Y + 14);
    }
}
