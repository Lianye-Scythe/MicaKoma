using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MicaKoma.Views;

// Scroll in device-independent pixels. Moving the page canvas does not require arranging it again.
public sealed class ReaderViewport : Decorator, IScrollInfo
{
    private readonly TranslateTransform translation = new();
    private Size viewport;
    private Size extent;

    public ReaderViewport() => ClipToBounds = true;

    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public ScrollViewer? ScrollOwner { get; set; }
    public double ExtentWidth => extent.Width;
    public double ExtentHeight => extent.Height;
    public double ViewportWidth => viewport.Width;
    public double ViewportHeight => viewport.Height;
    public double HorizontalOffset => -translation.X;
    public double VerticalOffset => -translation.Y;

    protected override Size MeasureOverride(Size constraint)
    {
        Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(Math.Min(constraint.Width, Child.DesiredSize.Width),
                        Math.Min(constraint.Height, Child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var content = new Size(Math.Max(size.Width, Child.DesiredSize.Width),
                               Math.Max(size.Height, Child.DesiredSize.Height));
        bool changed = viewport != size || extent != content;
        viewport = size;
        extent = content;
        if (Child.RenderTransform != translation) Child.RenderTransform = translation;
        Child.Arrange(new Rect(content));
        if (changed)
        {
            translation.X = -Math.Clamp(HorizontalOffset, 0, extent.Width - viewport.Width);
            translation.Y = -Math.Clamp(VerticalOffset, 0, extent.Height - viewport.Height);
            ScrollOwner?.InvalidateScrollInfo();
        }
        return size;
    }

    // The reader knows the new book extent before WPF measures a zoom or a jump.
    internal void MoveTo(double y) => translation.Y = -y;
    internal void PublishOffset() => ScrollOwner?.InvalidateScrollInfo();

    public void SetVerticalOffset(double offset)
    {
        MoveTo(Math.Clamp(offset, 0, ExtentHeight - ViewportHeight));
        PublishOffset();
    }
    public void SetHorizontalOffset(double offset)
    {
        translation.X = -Math.Clamp(offset, 0, ExtentWidth - ViewportWidth);
        PublishOffset();
    }
    public void LineUp() => SetVerticalOffset(VerticalOffset - 16);
    public void LineDown() => SetVerticalOffset(VerticalOffset + 16);
    public void LineLeft() => SetHorizontalOffset(HorizontalOffset - 16);
    public void LineRight() => SetHorizontalOffset(HorizontalOffset + 16);
    public void PageUp() => SetVerticalOffset(VerticalOffset - ViewportHeight);
    public void PageDown() => SetVerticalOffset(VerticalOffset + ViewportHeight);
    public void PageLeft() => SetHorizontalOffset(HorizontalOffset - ViewportWidth);
    public void PageRight() => SetHorizontalOffset(HorizontalOffset + ViewportWidth);
    public void MouseWheelUp() => SetVerticalOffset(VerticalOffset - WheelStep(ViewportHeight));
    public void MouseWheelDown() => SetVerticalOffset(VerticalOffset + WheelStep(ViewportHeight));
    public void MouseWheelLeft() => SetHorizontalOffset(HorizontalOffset - WheelStep(ViewportWidth));
    public void MouseWheelRight() => SetHorizontalOffset(HorizontalOffset + WheelStep(ViewportWidth));
    private static double WheelStep(double span) =>
        SystemParameters.WheelScrollLines < 0 ? span : 16 * SystemParameters.WheelScrollLines;

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        if (rectangle.IsEmpty || !IsAncestorOf(visual)) return Rect.Empty;
        var bounds = visual.TransformToAncestor(this).TransformBounds(rectangle);
        static double Shift(double start, double end, double span) =>
            start < 0 && end < span ? Math.Max(start, end - span) :
            end > span && start > 0 ? Math.Min(start, end - span) : 0;
        double x = HorizontalOffset, y = VerticalOffset;
        SetHorizontalOffset(x + Shift(bounds.Left, bounds.Right, ViewportWidth));
        SetVerticalOffset(y + Shift(bounds.Top, bounds.Bottom, ViewportHeight));
        bounds.Offset(x - HorizontalOffset, y - VerticalOffset);
        bounds.Intersect(new Rect(viewport));
        return bounds;
    }
}
