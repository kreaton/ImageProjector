using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ImageProjector.Wpf;

/// <summary>The line in the tray that shows where dropped slides will go.</summary>
internal sealed class InsertionAdorner : Adorner
{
    private static readonly Brush Dot = new SolidColorBrush(Color.FromRgb(0xF4, 0xC4, 0x6E));
    private static readonly Pen Line = CreatePen();
    private double _y = -1;

    public InsertionAdorner(UIElement adorned) : base(adorned)
    {
        IsHitTestVisible = false;
    }

    public double Y
    {
        get => _y;
        set
        {
            if (Math.Abs(_y - value) < 0.5) return;
            _y = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_y < 0) return;
        var width = AdornedElement.RenderSize.Width;
        dc.DrawLine(Line, new Point(10, _y), new Point(width - 18, _y));
        dc.DrawEllipse(Dot, null, new Point(10, _y), 4, 4);
    }

    private static Pen CreatePen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xF4, 0xC4, 0x6E)), 2.5);
        pen.Freeze();
        return pen;
    }
}
