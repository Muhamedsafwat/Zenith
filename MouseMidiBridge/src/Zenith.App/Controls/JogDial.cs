using System.Windows;
using System.Windows.Media;

namespace Zenith.App.Controls;

/// <summary>
/// Lightweight circular jog dial. Rendering is pure geometry, so it stays cheap
/// even at a 20 Hz UI refresh and does not allocate visual children.
/// </summary>
public sealed class JogDial : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(
        nameof(Angle),
        typeof(double),
        typeof(JogDial),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsLiveProperty = DependencyProperty.Register(
        nameof(IsLive),
        typeof(bool),
        typeof(JogDial),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush),
        typeof(Brush),
        typeof(JogDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x2D, 0xE2, 0xC5)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush),
        typeof(Brush),
        typeof(JogDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x1B, 0x28, 0x3A)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FaceBrushProperty = DependencyProperty.Register(
        nameof(FaceBrush),
        typeof(Brush),
        typeof(JogDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x0A, 0x11, 0x1C)), FrameworkPropertyMetadataOptions.AffectsRender));

    public double Angle
    {
        get => (double)GetValue(AngleProperty);
        set => SetValue(AngleProperty, value);
    }

    public bool IsLive
    {
        get => (bool)GetValue(IsLiveProperty);
        set => SetValue(IsLiveProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush FaceBrush
    {
        get => (Brush)GetValue(FaceBrushProperty);
        set => SetValue(FaceBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 8)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = size / 2 - 6;
        var accent = AccentBrush ?? Brushes.Teal;
        var track = TrackBrush ?? Brushes.DimGray;
        var face = FaceBrush ?? Brushes.Black;

        dc.DrawEllipse(track, null, center, radius + 3, radius + 3);
        dc.DrawEllipse(face, new Pen(track, 1), center, radius - 7, radius - 7);

        var tickPen = new Pen(track, 1.2);
        var majorPen = new Pen(IsLive ? accent : track, 2.0);
        for (var i = 0; i < 40; i++)
        {
            var major = i % 5 == 0;
            var angle = i * Math.PI * 2 / 40 - Math.PI / 2;
            var outer = radius - 1;
            var inner = radius - (major ? 10 : 5);
            var p1 = new Point(center.X + Math.Cos(angle) * inner, center.Y + Math.Sin(angle) * inner);
            var p2 = new Point(center.X + Math.Cos(angle) * outer, center.Y + Math.Sin(angle) * outer);
            dc.DrawLine(major ? majorPen : tickPen, p1, p2);
        }

        var spokeAngle = (Angle - 90) * Math.PI / 180.0;
        var spokeEnd = new Point(
            center.X + Math.Cos(spokeAngle) * (radius - 14),
            center.Y + Math.Sin(spokeAngle) * (radius - 14));
        var spokeStart = new Point(
            center.X + Math.Cos(spokeAngle) * 12,
            center.Y + Math.Sin(spokeAngle) * 12);

        dc.DrawLine(new Pen(accent, 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, spokeStart, spokeEnd);
        dc.DrawEllipse(accent, null, spokeEnd, 4.2, 4.2);
        dc.DrawEllipse(null, new Pen(track, 1), center, 12, 12);
        dc.DrawEllipse(IsLive ? accent : track, null, center, 3.2, 3.2);
    }
}
