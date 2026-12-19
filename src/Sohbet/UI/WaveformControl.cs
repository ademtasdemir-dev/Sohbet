using System.Windows;
using System.Windows.Media;

namespace Sohbet.UI;

/// <summary>
/// Gespiegelte Schallwellen-Anzeige im Sohbet-Stil: neue Pegel entstehen in der Mitte (orange)
/// und wandern nach außen (blau, zu den Rändern hin auslaufend).
/// </summary>
public sealed class WaveformControl : FrameworkElement
{
    public static readonly DependencyProperty BarCountProperty = DependencyProperty.Register(
        nameof(BarCount), typeof(int), typeof(WaveformControl),
        new FrameworkPropertyMetadata(41, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((WaveformControl)d).ResetBuffer()));

    public static readonly DependencyProperty BarWidthProperty = DependencyProperty.Register(
        nameof(BarWidth), typeof(double), typeof(WaveformControl),
        new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsDemoProperty = DependencyProperty.Register(
        nameof(IsDemo), typeof(bool), typeof(WaveformControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(WaveformControl),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PrimaryBrushProperty = DependencyProperty.Register(
        nameof(PrimaryBrush), typeof(System.Windows.Media.Brush), typeof(WaveformControl),
        new FrameworkPropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1E, 0x90, 0xFF)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightBrushProperty = DependencyProperty.Register(
        nameof(HighlightBrush), typeof(System.Windows.Media.Brush), typeof(WaveformControl),
        new FrameworkPropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x5A, 0x1F)), FrameworkPropertyMetadataOptions.AffectsRender));

    private float[] _history = new float[21];

    public int BarCount
    {
        get => (int)GetValue(BarCountProperty);
        set => SetValue(BarCountProperty, value);
    }

    public double BarWidth
    {
        get => (double)GetValue(BarWidthProperty);
        set => SetValue(BarWidthProperty, value);
    }

    /// <summary>Statisches Beispielmuster (z. B. für Vorschauen in den Einstellungen).</summary>
    public bool IsDemo
    {
        get => (bool)GetValue(IsDemoProperty);
        set => SetValue(IsDemoProperty, value);
    }

    /// <summary>Inaktiv = gedämpfte, flache Darstellung (z. B. wenn keine Aufnahme läuft).</summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public System.Windows.Media.Brush PrimaryBrush
    {
        get => (System.Windows.Media.Brush)GetValue(PrimaryBrushProperty);
        set => SetValue(PrimaryBrushProperty, value);
    }

    public System.Windows.Media.Brush HighlightBrush
    {
        get => (System.Windows.Media.Brush)GetValue(HighlightBrushProperty);
        set => SetValue(HighlightBrushProperty, value);
    }

    public WaveformControl()
    {
        SnapsToDevicePixels = true;
        ResetBuffer();
    }

    /// <summary>Neuen Pegel (RMS 0..1, typisch 0..0,15 für Sprache) einspeisen.</summary>
    public void PushLevel(float rms)
    {
        var normalized = Math.Clamp(Math.Sqrt(Math.Max(0, rms)) * 2.6, 0.0, 1.0);
        Array.Copy(_history, 0, _history, 1, _history.Length - 1);
        _history[0] = (float)normalized;
        InvalidateVisual();
    }

    public void Reset()
    {
        Array.Clear(_history);
        InvalidateVisual();
    }

    private void ResetBuffer()
    {
        var half = Math.Max(2, (BarCount + 1) / 2);
        _history = new float[half];
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        var count = Math.Max(3, BarCount);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, width, height));

        var barWidth = Math.Max(1.5, BarWidth);
        var step = width / count;
        barWidth = Math.Min(barWidth, step * 0.8);
        var center = (count - 1) / 2.0;
        var half = Math.Max(1.0, center);
        var minHeight = Math.Min(height, Math.Max(3.0, barWidth));
        var radius = barWidth / 2.0;

        for (var i = 0; i < count; i++)
        {
            var distance = Math.Abs(i - center);
            var rel = distance / half; // 0 = Mitte, 1 = Rand

            double level;
            if (IsDemo)
            {
                level = DemoLevel(i, count);
            }
            else
            {
                var idx = Math.Min(_history.Length - 1, (int)Math.Round(distance));
                // Leichte Variation pro Balken für einen natürlichen Look
                var jitter = 0.78 + 0.22 * Math.Abs(Math.Sin(i * 1.7 + idx * 0.9));
                level = _history[idx] * jitter;
            }

            var envelope = 1.0 - Math.Pow(rel, 1.6) * 0.72;
            var barHeight = Math.Max(minHeight, level * envelope * height);
            if (!IsActive)
            {
                barHeight = minHeight;
            }

            var x = (i * step) + (step - barWidth) / 2.0;
            var y = (height - barHeight) / 2.0;

            var isCore = rel <= 0.22;
            var brush = isCore ? HighlightBrush : PrimaryBrush;
            var opacity = IsActive ? Math.Clamp(1.0 - rel * 0.6, 0.35, 1.0) : 0.35;

            dc.PushOpacity(opacity);
            dc.DrawRoundedRectangle(brush, null, new Rect(x, y, barWidth, barHeight), radius, radius);
            dc.Pop();
        }
    }

    private static double DemoLevel(int i, int count)
    {
        var t = i / (double)Math.Max(1, count - 1);
        var wave = 0.55 * Math.Abs(Math.Sin(t * Math.PI * 3.2))
                   + 0.35 * Math.Abs(Math.Sin(t * Math.PI * 9.0 + 0.6))
                   + 0.1;
        var centerBoost = 1.0 - Math.Abs(t - 0.5) * 0.9;
        return Math.Clamp(wave * centerBoost * 1.15, 0.08, 1.0);
    }
}
