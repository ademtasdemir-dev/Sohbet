using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sohbet.Models;
using Sohbet.Services;

namespace Sohbet.UI;

public partial class RecordingOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;

    /// <summary>Abstand des Overlays (inkl. 16 px Schattenrand) zum Rand des Arbeitsbereichs (oberhalb der Taskleiste).</summary>
    private const double ScreenEdgeGap = 8;

    private static readonly System.Windows.Media.Color Orange = System.Windows.Media.Color.FromRgb(0xFF, 0x5A, 0x1F);
    private static readonly System.Windows.Media.Color Amber = System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B);
    private static readonly System.Windows.Media.Color Green = System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E);
    private static readonly System.Windows.Media.Color Red = System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44);
    private static readonly System.Windows.Media.Color Slate = System.Windows.Media.Color.FromRgb(0x94, 0xA3, 0xB8);

    private readonly DispatcherTimer _durationTimer;
    private readonly DispatcherTimer _autoHideTimer;
    private readonly DispatcherTimer _syntheticWaveTimer;
    private readonly Random _random = new();

    private DateTime _recordStartUtc;
    private DictationState _activeState = DictationState.Idle;
    private bool _isPreview;
    private double _syntheticPhase;

    private OverlayStyle _style = OverlayStyle.Standard;
    private string _position = OverlayPositions.TopCenter;
    private double _opacity = 1.0;

    public RecordingOverlayWindow()
    {
        InitializeComponent();

        _durationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _durationTimer.Tick += (_, _) => SetTimerText(DateTime.UtcNow - _recordStartUtc);

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            _isPreview = false;
            _syntheticWaveTimer?.Stop();
            Hide();
        };

        // Animierte Welle für "KI verarbeitet…" und für die Vorschau in den Einstellungen
        _syntheticWaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        _syntheticWaveTimer.Tick += (_, _) =>
        {
            _syntheticPhase += 0.35;
            var level = _activeState == DictationState.Transcribing && !_isPreview
                ? 0.004 + 0.006 * (1 + Math.Sin(_syntheticPhase))
                : 0.01 + _random.NextDouble() * 0.05 * (1 + Math.Sin(_syntheticPhase * 0.7));
            PushWaveLevel((float)level);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // KRITISCH: Fenster darf niemals den Eingabefokus von Word, Outlook, Discord etc. stehlen
        // und ist für Mausklicks durchlässig.
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, exStyle | WsExNoActivate | WsExToolWindow | WsExTransparent);
    }

    public void ApplySettings(AppSettings settings)
    {
        _style = settings.OverlayStyle;
        _position = OverlayPositions.Normalize(settings.OverlayPosition);
        _opacity = Math.Clamp(settings.OverlayOpacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity);
        Opacity = _opacity;

        if (IsVisible)
        {
            ApplyLayout(_style == OverlayStyle.Compact && _activeState != DictationState.Error);
            Reposition();
        }
    }

    /// <summary>Zeigt das Overlay für einige Sekunden als Vorschau mit den übergebenen (noch ungespeicherten) Optionen.</summary>
    public void ShowPreview(OverlayStyle style, string position, double opacity)
    {
        if (_activeState is DictationState.Recording or DictationState.Transcribing)
        {
            return; // Keine Vorschau während einer echten Aufnahme
        }

        _style = style;
        _position = OverlayPositions.Normalize(position);
        _opacity = Math.Clamp(opacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity);
        Opacity = _opacity;
        _isPreview = true;

        _autoHideTimer.Stop();
        ApplyVisual(
            StatusIcon.Recording,
            Orange,
            "Aufnahme läuft… (Vorschau)",
            "Hotkey erneut drücken zum Beenden · ESC = Abbruch",
            showWave: true,
            compactText: null);
        SetTimerText(TimeSpan.FromSeconds(14));
        _syntheticWaveTimer.Start();
        ShowPositioned(_style == OverlayStyle.Compact);

        _autoHideTimer.Interval = TimeSpan.FromMilliseconds(3500);
        _autoHideTimer.Start();
    }

    public void UpdateStatus(DictationState state, string message, string? detail, bool overlayEnabled)
    {
        _activeState = state;
        _isPreview = false;

        if (!overlayEnabled && state != DictationState.Error)
        {
            StopAnimations();
            Hide();
            return;
        }

        _autoHideTimer.Stop();
        var compact = _style == OverlayStyle.Compact;

        switch (state)
        {
            case DictationState.Recording:
                _syntheticWaveTimer.Stop();
                _recordStartUtc = DateTime.UtcNow;
                SetTimerText(TimeSpan.Zero);
                StdWaveform.Reset();
                CmpWaveform.Reset();
                ApplyVisual(StatusIcon.Recording, Orange, message, detail ?? "ESC = Abbruch", showWave: true, compactText: null);
                _durationTimer.Start();
                ShowPositioned(compact);
                break;

            case DictationState.Transcribing:
                _durationTimer.Stop();
                ApplyVisual(StatusIcon.Processing, Amber, message, detail ?? "Lokale Spracherkennung läuft…", showWave: true, compactText: null);
                _syntheticWaveTimer.Start();
                ShowPositioned(compact);
                break;

            case DictationState.Previewing:
                StopAnimations();
                Hide();
                break;

            case DictationState.Error:
                StopAnimations();
                // Fehler immer in der Standard-Ansicht, damit der Hinweistext lesbar ist
                ApplyVisual(StatusIcon.Paused, Red, message, detail ?? string.Empty, showWave: false, compactText: null);
                ShowPositioned(compact: false);
                _autoHideTimer.Interval = TimeSpan.FromMilliseconds(3200);
                _autoHideTimer.Start();
                break;

            case DictationState.Idle:
                StopAnimations();
                if (detail is "success" or "cancel" or "silence" or "ignored" or "empty")
                {
                    var isSuccess = detail == "success";
                    ApplyVisual(
                        StatusIcon.Paused,
                        isSuccess ? Green : Slate,
                        message,
                        isSuccess ? "Lokal offline transkribiert" : "Bereit",
                        showWave: false,
                        compactText: isSuccess ? "✓ Fertig" : detail == "cancel" ? "Abbruch" : "Kein Text");
                    ShowPositioned(compact);
                    _autoHideTimer.Interval = TimeSpan.FromMilliseconds(isSuccess ? 1400 : 1200);
                    _autoHideTimer.Start();
                }
                else
                {
                    Hide();
                }

                break;
        }
    }

    public void UpdateAudioLevel(float rmsLevel)
    {
        if (!IsVisible || _activeState != DictationState.Recording || _isPreview)
        {
            return;
        }

        PushWaveLevel(rmsLevel);
    }

    private void PushWaveLevel(float level)
    {
        if (StandardPill.Visibility == Visibility.Visible)
        {
            StdWaveform.PushLevel(level);
        }
        else
        {
            CmpWaveform.PushLevel(level);
        }
    }

    private enum StatusIcon
    {
        Recording,
        Paused,
        Processing
    }

    private void ApplyVisual(StatusIcon icon, System.Windows.Media.Color accent, string title, string subtitle, bool showWave, string? compactText)
    {
        var key = icon switch
        {
            StatusIcon.Recording => "Img.StatusRecording",
            StatusIcon.Processing => "Img.StatusProcessing",
            _ => "Img.StatusPaused"
        };

        if (TryFindResource(key) is ImageSource image)
        {
            StdStatusIcon.Source = image;
            CmpStatusIcon.Source = image;
        }

        StdDot.Fill = new SolidColorBrush(accent);
        StdDotGlow.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x55, accent.R, accent.G, accent.B));
        var border = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x99, accent.R, accent.G, accent.B));
        StandardPill.BorderBrush = border;
        CompactPill.BorderBrush = border;

        StdTitleText.Text = title;
        StdSubtitleText.Text = subtitle;
        StdSubtitleText.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;

        var waveVisibility = showWave ? Visibility.Visible : Visibility.Collapsed;
        StdWaveform.Visibility = waveVisibility;
        StdTimerText.Visibility = showWave ? Visibility.Visible : Visibility.Collapsed;

        CmpWaveform.Visibility = showWave ? Visibility.Visible : Visibility.Hidden;
        CmpStatusText.Text = compactText ?? string.Empty;
        CmpStatusText.Visibility = showWave || string.IsNullOrEmpty(compactText) ? Visibility.Collapsed : Visibility.Visible;
        CmpTimerText.Visibility = showWave ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetTimerText(TimeSpan elapsed)
    {
        var text = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        StdTimerText.Text = text;
        CmpTimerText.Text = text;
    }

    private void StopAnimations()
    {
        _durationTimer.Stop();
        _syntheticWaveTimer.Stop();
    }

    private void ApplyLayout(bool compact)
    {
        StandardPill.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        CompactPill.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowPositioned(bool compact)
    {
        ApplyLayout(compact);
        Opacity = _opacity;

        if (!IsVisible)
        {
            Show();
        }

        Reposition();
    }

    private void Reposition()
    {
        UpdateLayout();
        var (left, top) = CalculatePosition(_position, SystemParameters.WorkArea, ActualWidth, ActualHeight, ScreenEdgeGap);
        Left = left;
        Top = top;
    }

    internal static (double Left, double Top) CalculatePosition(string position, Rect workArea, double width, double height, double gap)
    {
        var centerLeft = workArea.Left + (workArea.Width - width) / 2.0;
        var leftEdge = workArea.Left + gap;
        var rightEdge = workArea.Right - width - gap;
        var topEdge = workArea.Top + gap;
        var bottomEdge = workArea.Bottom - height - gap; // WorkArea endet oberhalb der Taskleiste

        return OverlayPositions.Normalize(position) switch
        {
            OverlayPositions.TopLeft => (leftEdge, topEdge),
            OverlayPositions.TopRight => (rightEdge, topEdge),
            OverlayPositions.BottomLeft => (leftEdge, bottomEdge),
            OverlayPositions.BottomRight => (rightEdge, bottomEdge),
            _ => (centerLeft, topEdge)
        };
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
}
