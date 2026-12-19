using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Sohbet.Models;
using Sohbet.Services;

namespace Sohbet.UI;

public sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _toggleRecordItem;
    private readonly ToolStripMenuItem _modePushToTalkItem;
    private readonly ToolStripMenuItem _modeToggleItem;
    private readonly ToolStripMenuItem _copyLastItem;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _checkUpdatesItem;

    private readonly Icon _idleIcon;
    private readonly Icon _recordingIcon;
    private readonly Icon _transcribingIcon;
    private string? _lastTranscript;
    private bool _disposed;

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ToggleRecordingRequested;
    public event EventHandler<RecordingMode>? RecordingModeChangeRequested;
    public event EventHandler? CheckForUpdatesRequested;
    public event EventHandler? ExitRequested;

    public TrayIconManager()
    {
        var size = SystemInformation.SmallIconSize;
        _idleIcon = CreateStatusIcon(size, null);
        _recordingIcon = CreateStatusIcon(size, Color.FromArgb(0xFF, 0x5A, 0x1F)); // Sohbet-Orange
        _transcribingIcon = CreateStatusIcon(size, Color.FromArgb(0xF5, 0x9E, 0x0B));

        _statusItem = new ToolStripMenuItem("Status: Bereit (Offline)") { Enabled = false };
        _toggleRecordItem = new ToolStripMenuItem("Aufnahme starten");
        _toggleRecordItem.Click += (_, _) => ToggleRecordingRequested?.Invoke(this, EventArgs.Empty);

        var openSettingsItem = new ToolStripMenuItem("Sohbet öffnen");
        openSettingsItem.Font = new Font(openSettingsItem.Font, System.Drawing.FontStyle.Bold);
        openSettingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

        _copyLastItem = new ToolStripMenuItem("Letztes Diktat kopieren") { Enabled = false };
        _copyLastItem.Click += (_, _) => CopyLastTranscript();

        _modePushToTalkItem = new ToolStripMenuItem("Modus: Push-to-Talk (gedrückt halten)");
        _modePushToTalkItem.Click += (_, _) => RecordingModeChangeRequested?.Invoke(this, RecordingMode.PushToTalk);

        _modeToggleItem = new ToolStripMenuItem("Modus: Start / Stopp (umschalten)");
        _modeToggleItem.Click += (_, _) => RecordingModeChangeRequested?.Invoke(this, RecordingMode.Toggle);

        _checkUpdatesItem = new ToolStripMenuItem("Nach Updates suchen");
        _checkUpdatesItem.Click += (_, _) => CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);

        var versionItem = new ToolStripMenuItem($"Version {UpdateService.CurrentVersionDisplay}") { Enabled = false };

        var exitItem = new ToolStripMenuItem("Beenden");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _menu = new ContextMenuStrip();
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_toggleRecordItem);
        _menu.Items.Add(_copyLastItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_modePushToTalkItem);
        _menu.Items.Add(_modeToggleItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(openSettingsItem);
        _menu.Items.Add(_checkUpdatesItem);
        _menu.Items.Add(versionItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);

        ApplyMenuTheme(ThemeManager.IsDark);
        ThemeManager.ThemeChanged += OnThemeChanged;

        _notifyIcon = new NotifyIcon
        {
            Icon = _idleIcon,
            Text = "Sohbet – Lokales Offline-Diktat",
            Visible = true,
            ContextMenuStrip = _menu
        };

        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateSettings(AppSettings settings)
    {
        var hotkeyText = HotkeyFormatter.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        _modePushToTalkItem.Checked = settings.RecordingMode == RecordingMode.PushToTalk;
        _modeToggleItem.Checked = settings.RecordingMode == RecordingMode.Toggle;

        var tip = $"Sohbet ({hotkeyText})";
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    public void UpdateState(DictationState state, string statusText)
    {
        _statusItem.Text = $"Status: {statusText}";
        _toggleRecordItem.Text = state == DictationState.Recording ? "Aufnahme beenden" : "Aufnahme starten";
        _toggleRecordItem.Enabled = state != DictationState.Transcribing;

        _notifyIcon.Icon = state switch
        {
            DictationState.Recording => _recordingIcon,
            DictationState.Transcribing => _transcribingIcon,
            _ => _idleIcon
        };
    }

    public void SetUpdateCheckRunning(bool running)
    {
        _checkUpdatesItem.Enabled = !running;
        _checkUpdatesItem.Text = running ? "Suche nach Updates…" : "Nach Updates suchen";
    }

    public void SetLastTranscript(string text)
    {
        _lastTranscript = text;
        _copyLastItem.Enabled = !string.IsNullOrWhiteSpace(text);
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(3000, title, message, icon);
        }
        catch
        {
            // Ignorieren
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e) => ApplyMenuTheme(ThemeManager.IsDark);

    private void ApplyMenuTheme(bool dark)
    {
        _menu.Renderer = new ToolStripProfessionalRenderer(new SohbetMenuColors(dark)) { RoundedEdges = true };
        _menu.BackColor = dark ? Color.FromArgb(0x2C, 0x31, 0x3B) : Color.White;
        _menu.ForeColor = dark ? Color.FromArgb(0xF3, 0xF5, 0xF8) : Color.FromArgb(0x1A, 0x1D, 0x23);
        foreach (ToolStripItem item in _menu.Items)
        {
            item.ForeColor = _menu.ForeColor;
        }
    }

    private void CopyLastTranscript()
    {
        if (string.IsNullOrWhiteSpace(_lastTranscript))
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(_lastTranscript);
        }
        catch
        {
            // Ignorieren
        }
    }

    /// <summary>Sohbet-Logo (aus app.ico) – optional mit farbigem Status-Punkt unten rechts.</summary>
    private static Icon CreateStatusIcon(System.Drawing.Size size, Color? statusColor)
    {
        var baseIcon = LoadAppIcon(size);
        if (statusColor is null)
        {
            return baseIcon;
        }

        using (baseIcon)
        using (var bmp = new Bitmap(size.Width, size.Height))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);
                g.DrawIcon(baseIcon, new Rectangle(0, 0, size.Width, size.Height));

                var dot = Math.Max(6f, size.Width * 0.5f);
                var x = size.Width - dot;
                var y = size.Height - dot;
                using var ring = new SolidBrush(Color.White);
                using var fill = new SolidBrush(statusColor.Value);
                g.FillEllipse(ring, x, y, dot, dot);
                var inset = Math.Max(1.2f, dot * 0.16f);
                g.FillEllipse(fill, x + inset, y + inset, dot - 2 * inset, dot - 2 * inset);
            }

            var hIcon = bmp.GetHicon();
            using var tempIcon = Icon.FromHandle(hIcon);
            var cloned = (Icon)tempIcon.Clone();
            DestroyIcon(hIcon);
            return cloned;
        }
    }

    private static Icon LoadAppIcon(System.Drawing.Size size)
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (info?.Stream is not null)
            {
                using var stream = info.Stream;
                return new Icon(stream, size);
            }
        }
        catch
        {
            // Fallback unten
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _idleIcon.Dispose();
        _recordingIcon.Dispose();
        _transcribingIcon.Dispose();
    }

    private sealed class SohbetMenuColors(bool dark) : ProfessionalColorTable
    {
        private readonly Color _bg = dark ? Color.FromArgb(0x2C, 0x31, 0x3B) : Color.White;
        private readonly Color _hover = dark ? Color.FromArgb(0x3D, 0x44, 0x52) : Color.FromArgb(0xEA, 0xF0, 0xF7);
        private readonly Color _border = dark ? Color.FromArgb(0x4A, 0x51, 0x60) : Color.FromArgb(0xC9, 0xD1, 0xDC);
        private readonly Color _separator = dark ? Color.FromArgb(0x42, 0x49, 0x57) : Color.FromArgb(0xE0, 0xE5, 0xEC);

        public override Color ToolStripDropDownBackground => _bg;
        public override Color ImageMarginGradientBegin => _bg;
        public override Color ImageMarginGradientMiddle => _bg;
        public override Color ImageMarginGradientEnd => _bg;
        public override Color MenuBorder => _border;
        public override Color MenuItemBorder => _hover;
        public override Color MenuItemSelected => _hover;
        public override Color MenuItemSelectedGradientBegin => _hover;
        public override Color MenuItemSelectedGradientEnd => _hover;
        public override Color SeparatorDark => _separator;
        public override Color SeparatorLight => _bg;
        public override Color CheckBackground => _hover;
        public override Color CheckSelectedBackground => _hover;
        public override Color CheckPressedBackground => _hover;
    }
}
