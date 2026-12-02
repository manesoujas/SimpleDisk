using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SimpleDisk.Core.Analysis;
using SimpleDisk.Core.Formatting;
using SimpleDisk.Core.Indexing;
using SimpleDisk.Presentation.Themes;

namespace SimpleDisk.Presentation.Controls;

/// <summary>
/// High-performance WPF squarified treemap control rendered via <see cref="DrawingContext"/>.
/// Supports hover tooltips, single-click selection, double-click folder drill-down, and right-click context actions.
/// </summary>
public sealed class TreemapCanvas : FrameworkElement
{
    public static readonly DependencyProperty RootFolderProperty = DependencyProperty.Register(
        nameof(RootFolder),
        typeof(FolderNode),
        typeof(TreemapCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnLayoutInputChanged));

    public static readonly DependencyProperty ExtensionTableProperty = DependencyProperty.Register(
        nameof(ExtensionTable),
        typeof(ExtensionTable),
        typeof(TreemapCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnLayoutInputChanged));

    public static readonly DependencyProperty SelectedTileProperty = DependencyProperty.Register(
        nameof(SelectedTile),
        typeof(TreemapTile),
        typeof(TreemapCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FolderDrillDownCommandProperty = DependencyProperty.Register(
        nameof(FolderDrillDownCommand),
        typeof(ICommand),
        typeof(TreemapCanvas),
        new PropertyMetadata(null));

    public static readonly DependencyProperty OpenInExplorerCommandProperty = DependencyProperty.Register(
        nameof(OpenInExplorerCommand),
        typeof(ICommand),
        typeof(TreemapCanvas),
        new PropertyMetadata(null));

    public static readonly DependencyProperty CopyPathCommandProperty = DependencyProperty.Register(
        nameof(CopyPathCommand),
        typeof(ICommand),
        typeof(TreemapCanvas),
        new PropertyMetadata(null));

    public static readonly DependencyProperty AddToCleanupBasketCommandProperty = DependencyProperty.Register(
        nameof(AddToCleanupBasketCommand),
        typeof(ICommand),
        typeof(TreemapCanvas),
        new PropertyMetadata(null));

    private static readonly Typeface PrimaryTypeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface CaptionTypeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private IReadOnlyList<TreemapTile> _tiles = [];
    private TreemapTile? _hoveredTile;
    private double _lastLayoutWidth;
    private double _lastLayoutHeight;

    public TreemapCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ToolTipService.SetInitialShowDelay(this, 180);
        ToolTipService.SetShowDuration(this, 15000);
    }

    public FolderNode? RootFolder
    {
        get => (FolderNode?)GetValue(RootFolderProperty);
        set => SetValue(RootFolderProperty, value);
    }

    public ExtensionTable? ExtensionTable
    {
        get => (ExtensionTable?)GetValue(ExtensionTableProperty);
        set => SetValue(ExtensionTableProperty, value);
    }

    public TreemapTile? SelectedTile
    {
        get => (TreemapTile?)GetValue(SelectedTileProperty);
        set => SetValue(SelectedTileProperty, value);
    }

    public ICommand? FolderDrillDownCommand
    {
        get => (ICommand?)GetValue(FolderDrillDownCommandProperty);
        set => SetValue(FolderDrillDownCommandProperty, value);
    }

    public ICommand? OpenInExplorerCommand
    {
        get => (ICommand?)GetValue(OpenInExplorerCommandProperty);
        set => SetValue(OpenInExplorerCommandProperty, value);
    }

    public ICommand? CopyPathCommand
    {
        get => (ICommand?)GetValue(CopyPathCommandProperty);
        set => SetValue(CopyPathCommandProperty, value);
    }

    public ICommand? AddToCleanupBasketCommand
    {
        get => (ICommand?)GetValue(AddToCleanupBasketCommandProperty);
        set => SetValue(AddToCleanupBasketCommandProperty, value);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        RebuildLayout();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        base.OnRender(drawingContext);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (Math.Abs(width - _lastLayoutWidth) > 0.5 || Math.Abs(height - _lastLayoutHeight) > 0.5)
        {
            RebuildLayout();
        }

        var bgBrush = ResolveBrush("Background.App", Colors.Black);
        drawingContext.DrawRectangle(bgBrush, null, new Rect(0, 0, width, height));

        if (_tiles.Count == 0)
        {
            DrawEmptyMessage(drawingContext, width, height);
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var primaryTextBrush = ResolveBrush("Text.Primary", Colors.White);
        var secondaryTextBrush = ResolveBrush("Text.Secondary", Colors.LightGray);
        var borderBrush = ResolveBrush("Border.Subtle", Colors.DimGray);
        var accentBrush = ResolveBrush("Accent.Primary", Colors.DodgerBlue);
        var hoverBrush = ResolveBrush("Accent.Hover", Colors.LightSkyBlue);

        var baseBorderPen = new Pen(borderBrush, 1.0);
        var hoverBorderPen = new Pen(hoverBrush, 2.0);
        var selectedBorderPen = new Pen(accentBrush, 2.0);

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            var rect = new Rect(tile.X, tile.Y, tile.Width, tile.Height);
            var isHovered = ReferenceEquals(tile, _hoveredTile);
            var isSelected = SelectedTile is not null &&
                             string.Equals(tile.FullPath, SelectedTile.FullPath, StringComparison.OrdinalIgnoreCase) &&
                             tile.IsAggregatedOther == SelectedTile.IsAggregatedOther;

            var fillBrush = CreateTileFillBrush(tile, isHovered);
            var pen = isHovered
                ? hoverBorderPen
                : (isSelected ? selectedBorderPen : baseBorderPen);

            drawingContext.DrawRoundedRectangle(fillBrush, pen, rect, 4.0, 4.0);

            if (tile.Width >= 56 && tile.Height >= 26)
            {
                DrawTileLabel(drawingContext, tile, rect, dpi, primaryTextBrush, secondaryTextBrush);
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);

        var pos = e.GetPosition(this);
        var hit = HitTestTile(pos);

        if (!ReferenceEquals(hit, _hoveredTile))
        {
            _hoveredTile = hit;
            Cursor = hit is not null && !hit.IsAggregatedOther ? Cursors.Hand : Cursors.Arrow;
            ToolTip = hit is not null ? BuildToolTipText(hit) : null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredTile is not null)
        {
            _hoveredTile = null;
            Cursor = Cursors.Arrow;
            ToolTip = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonDown(e);

        var hit = HitTestTile(e.GetPosition(this));
        if (hit is null)
        {
            return;
        }

        SelectedTile = hit;
        InvalidateVisual();

        if (e.ClickCount >= 2 && hit.IsFolder && !hit.IsAggregatedOther &&
            FolderDrillDownCommand?.CanExecute(hit) == true)
        {
            FolderDrillDownCommand.Execute(hit);
            e.Handled = true;
        }
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseRightButtonUp(e);

        var hit = HitTestTile(e.GetPosition(this));
        if (hit is null || hit.IsAggregatedOther)
        {
            return;
        }

        SelectedTile = hit;
        InvalidateVisual();

        var menu = new ContextMenu();

        if (hit.IsFolder && FolderDrillDownCommand is not null)
        {
            menu.Items.Add(new MenuItem
            {
                Header = "Zoom Into Folder",
                Command = FolderDrillDownCommand,
                CommandParameter = hit
            });
        }

        if (OpenInExplorerCommand is not null)
        {
            menu.Items.Add(new MenuItem
            {
                Header = hit.IsFolder ? "Open Folder in Explorer" : "Reveal File in Explorer",
                Command = OpenInExplorerCommand,
                CommandParameter = hit
            });
        }

        if (CopyPathCommand is not null)
        {
            menu.Items.Add(new MenuItem
            {
                Header = "Copy Path",
                Command = CopyPathCommand,
                CommandParameter = hit
            });
        }

        if (!hit.IsFolder && AddToCleanupBasketCommand is not null)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem
            {
                Header = "Add File to Cleanup Basket",
                Command = AddToCleanupBasketCommand,
                CommandParameter = hit
            });
        }

        if (menu.Items.Count > 0)
        {
            menu.PlacementTarget = this;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }

    private static void OnLayoutInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TreemapCanvas canvas)
        {
            canvas._hoveredTile = null;
            canvas.RebuildLayout();
            canvas.InvalidateVisual();
        }
    }

    private void RebuildLayout()
    {
        _lastLayoutWidth = ActualWidth;
        _lastLayoutHeight = ActualHeight;

        if (RootFolder is null || ExtensionTable is null || ActualWidth <= 4 || ActualHeight <= 4)
        {
            _tiles = [];
            return;
        }

        _tiles = SquarifiedTreemapLayout.BuildLayout(
            RootFolder,
            ExtensionTable,
            ActualWidth,
            ActualHeight);
    }

    private TreemapTile? HitTestTile(Point point)
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            if (point.X >= tile.X && point.X <= tile.X + tile.Width &&
                point.Y >= tile.Y && point.Y <= tile.Y + tile.Height)
            {
                return tile;
            }
        }

        return null;
    }

    private static SolidColorBrush CreateTileFillBrush(TreemapTile tile, bool isHovered)
    {
        var sk = ChartPalette.GetCategoryColor(tile.Category);
        byte alpha = tile.IsAggregatedOther
            ? (byte)(isHovered ? 0x45 : 0x26)
            : tile.IsFolder
                ? (byte)(isHovered ? 0x6A : 0x42)
                : (byte)(isHovered ? 0x88 : 0x5E);

        var brush = new SolidColorBrush(Color.FromArgb(alpha, sk.Red, sk.Green, sk.Blue));
        brush.Freeze();
        return brush;
    }

    private static void DrawTileLabel(
        DrawingContext dc,
        TreemapTile tile,
        Rect rect,
        double dpi,
        Brush primaryBrush,
        Brush secondaryBrush)
    {
        var maxTextWidth = Math.Max(1.0, rect.Width - 12.0);
        var labelPrefix = tile.IsFolder ? "📁 " : string.Empty;
        var titleText = new FormattedText(
            labelPrefix + tile.DisplayName,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            PrimaryTypeface,
            12.0,
            primaryBrush,
            dpi)
        {
            MaxTextWidth = maxTextWidth,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis
        };

        dc.PushClip(new RectangleGeometry(rect));
        try
        {
            dc.DrawText(titleText, new Point(rect.X + 6.0, rect.Y + 5.0));

            if (rect.Height >= 42.0)
            {
                var subtitle = string.Create(
                    CultureInfo.CurrentCulture,
                    $"{ByteSizeFormatter.Format(tile.SizeBytes)} • {tile.PercentageOfRoot:F1}%");

                var sizeText = new FormattedText(
                    subtitle,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    CaptionTypeface,
                    11.0,
                    secondaryBrush,
                    dpi)
                {
                    MaxTextWidth = maxTextWidth,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis
                };

                dc.DrawText(sizeText, new Point(rect.X + 6.0, rect.Y + 22.0));
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    private void DrawEmptyMessage(DrawingContext dc, double width, double height)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var brush = ResolveBrush("Text.Secondary", Colors.Gray);
        var text = new FormattedText(
            "No sized files or subfolders in the selected directory.",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            CaptionTypeface,
            13.0,
            brush,
            dpi);

        dc.DrawText(text, new Point(Math.Max(12, (width - text.Width) / 2.0), Math.Max(12, (height - text.Height) / 2.0)));
    }

    private static string BuildToolTipText(TreemapTile tile)
    {
        var kindLine = tile.IsAggregatedOther
            ? $"Aggregated Group • {tile.ItemCount:N0} items"
            : tile.IsFolder
                ? $"Folder • {tile.ItemCount:N0} files • Double-click to zoom in"
                : $"File • {tile.Category} • Right-click for actions";

        return string.Create(
            CultureInfo.CurrentCulture,
            $"{tile.DisplayName}\n{ByteSizeFormatter.Format(tile.SizeBytes)} ({tile.PercentageOfRoot:F1}% of current view)\n{kindLine}\n{tile.FullPath}");
    }

    private Brush ResolveBrush(string resourceKey, Color fallback)
    {
        if (TryFindResource(resourceKey) is Brush brush)
        {
            return brush;
        }

        var fallbackBrush = new SolidColorBrush(fallback);
        fallbackBrush.Freeze();
        return fallbackBrush;
    }
}
