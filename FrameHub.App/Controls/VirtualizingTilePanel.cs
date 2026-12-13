using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace FrameHub.App.Controls;

/// <summary>
/// Wraps equally sized tiles into rows and creates containers only for the rows in view (plus one row
/// above and below, so arrow-key navigation always has a neighbour). WPF's WrapPanel realizes every
/// item, which would keep the cover of every game in memory.
/// </summary>
public sealed class VirtualizingTilePanel : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
        nameof(ItemWidth), typeof(double), typeof(VirtualizingTilePanel),
        new FrameworkPropertyMetadata(178d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(VirtualizingTilePanel),
        new FrameworkPropertyMetadata(262d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private const double LineStep = 48;
    private int _columns = 1;
    private Size _extent;
    private Size _viewport;
    private double _offset;

    public double ItemWidth
    {
        get => (double)GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The children collection must be touched before the generator is usable.
        UIElementCollection children = InternalChildren;
        int count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        double width = double.IsInfinity(availableSize.Width) ? count * ItemWidth : availableSize.Width;
        _columns = Math.Max(1, (int)(width / ItemWidth));
        double extentHeight = Math.Ceiling(count / (double)_columns) * ItemHeight;
        double height = double.IsInfinity(availableSize.Height) ? extentHeight : availableSize.Height;
        UpdateScrollData(new Size(width, extentHeight), new Size(width, height));

        if (count == 0) return new Size(0, 0);

        int first = Math.Max(0, (int)(_offset / ItemHeight) - 1) * _columns;
        int lastRow = (int)Math.Ceiling((_offset + height) / ItemHeight) + 1;
        Range inView = first..Math.Min(count, lastRow * _columns);
        RemoveOutside(children, inView);
        Realize(children, inView);
        return new Size(width, Math.Min(extentHeight, height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        IItemContainerGenerator generator = ItemContainerGenerator;
        for (int child = 0; child < InternalChildren.Count; child++)
        {
            int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(child, 0));
            if (index < 0) continue;
            var origin = new Point(index % _columns * ItemWidth, index / _columns * ItemHeight - _offset);
            InternalChildren[child].Arrange(new Rect(origin, new Size(ItemWidth, ItemHeight)));
        }

        return finalSize;
    }

    private void Realize(UIElementCollection children, Range inView)
    {
        IItemContainerGenerator generator = ItemContainerGenerator;
        GeneratorPosition start = generator.GeneratorPositionFromIndex(inView.Start.Value);
        int childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
        var tile = new Size(ItemWidth, ItemHeight);
        using (generator.StartAt(start, GeneratorDirection.Forward, true))
        {
            for (int index = inView.Start.Value; index < inView.End.Value; index++, childIndex++)
            {
                if (generator.GenerateNext(out bool isNew) is not UIElement child) break;
                if (isNew) Adopt(children, childIndex, child);
                child.Measure(tile);
            }
        }
    }

    private void Adopt(UIElementCollection children, int childIndex, UIElement child)
    {
        if (childIndex >= children.Count) AddInternalChild(child);
        else InsertInternalChild(childIndex, child);
        ItemContainerGenerator.PrepareItemContainer(child);
    }

    private void RemoveOutside(UIElementCollection children, Range inView)
    {
        IItemContainerGenerator generator = ItemContainerGenerator;
        for (int child = children.Count - 1; child >= 0; child--)
        {
            var position = new GeneratorPosition(child, 0);
            int index = generator.IndexFromGeneratorPosition(position);
            bool visible = index >= inView.Start.Value && index < inView.End.Value;
            // The focused tile stays alive, otherwise scrolling with the wheel would drop keyboard focus.
            if (visible || children[child].IsKeyboardFocusWithin) continue;
            generator.Remove(position, 1);
            RemoveInternalChildRange(child, 1);
        }
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        bool drops = args.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace
            or NotifyCollectionChangedAction.Move;
        GeneratorPosition at = args.Action == NotifyCollectionChangedAction.Move ? args.OldPosition : args.Position;
        if (drops && args.ItemUICount > 0) RemoveInternalChildRange(at.Index, args.ItemUICount);

        base.OnItemsChanged(sender, args);
    }

    protected override void BringIndexIntoView(int index)
    {
        double top = index / _columns * ItemHeight;
        if (top < _offset) SetVerticalOffset(top);
        else if (top + ItemHeight > _offset + _viewport.Height) SetVerticalOffset(top + ItemHeight - _viewport.Height);
    }

    private void UpdateScrollData(Size extent, Size viewport)
    {
        double offset = Math.Max(0, Math.Min(_offset, extent.Height - viewport.Height));
        if ((extent, viewport, offset) == (_extent, _viewport, _offset)) return;
        _extent = extent;
        _viewport = viewport;
        _offset = offset;
        ScrollOwner?.InvalidateScrollInfo();
    }

    public bool CanVerticallyScroll { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _extent.Width;
    public double ExtentHeight => _extent.Height;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => _offset;
    public ScrollViewer? ScrollOwner { get; set; }

    public void SetVerticalOffset(double offset)
    {
        double clamped = Math.Max(0, Math.Min(offset, _extent.Height - _viewport.Height));
        if (clamped == _offset) return;
        _offset = clamped;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateMeasure();
    }

    public void SetHorizontalOffset(double offset) { }
    public void LineUp() => SetVerticalOffset(_offset - LineStep);
    public void LineDown() => SetVerticalOffset(_offset + LineStep);
    public void MouseWheelUp() => SetVerticalOffset(_offset - LineStep);
    public void MouseWheelDown() => SetVerticalOffset(_offset + LineStep);
    public void PageUp() => SetVerticalOffset(_offset - _viewport.Height);
    public void PageDown() => SetVerticalOffset(_offset + _viewport.Height);
    public void LineLeft() { }
    public void LineRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
    public void PageLeft() { }
    public void PageRight() { }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        for (int child = 0; child < InternalChildren.Count; child++)
        {
            if (!ReferenceEquals(InternalChildren[child], visual) && !InternalChildren[child].IsAncestorOf(visual)) continue;
            int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(child, 0));
            if (index >= 0) BringIndexIntoView(index);
            break;
        }

        return rectangle;
    }
}
