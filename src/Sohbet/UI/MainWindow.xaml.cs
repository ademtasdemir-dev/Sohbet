using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sohbet.Models;
using Sohbet.Services;

namespace Sohbet.UI;

public sealed class ModelListItemViewModel
{
    public required WhisperModelInfo Info { get; init; }
    public required bool IsInstalled { get; init; }
    public required bool IsSelected { get; init; }
    public required bool IsRecommended { get; init; }
    public required long InstalledBytes { get; init; }

    public string StatusText
    {
        get
        {
            var size = InstalledBytes > 0
                ? WhisperModelInfo.FormatSize(InstalledBytes / (1024.0 * 1024.0))
                : Info.SizeDisplay;

            if (IsSelected)
            {
                return $"Aktiv • {size} • {Info.Trait}";
            }

            return IsInstalled ? $"Installiert • {size}" : $"{size} • {Info.Trait}";
        }
    }

    public Visibility SelectVisibility => IsInstalled && !IsSelected ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DownloadVisibility => !IsInstalled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DeleteVisibility => IsInstalled ? Visibility.Visible : Visibility.Collapsed;
}

public sealed record OverlayPreviewRequest(OverlayStyle Style, string Position, double Opacity);

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly ModelManagerService _modelManager;
    private readonly AudioRecorderService _audioRecorder;
    private readonly WhisperTranscriptionService _transcriptionService;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly DictationCoordinator _coordinator;
    private readonly HistoryService _historyService;
    private readonly HardwareProfile _hardware;
    private readonly ModelRecommendation _recommendation;

    private readonly ObservableCollection<TranscriptionRecord> _history = [];
    private readonly ICollectionView _historyView;
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly DispatcherTimer _recordingTimer;
    private readonly DispatcherTimer _footerHintTimer;

    private HotkeyModifiers _pendingModifiers;
    private int _pendingVirtualKey;
    private CancellationTokenSource? _downloadCts;
    private bool _allowRealClose;
    private bool _isLoadingUi;
    private DateTime _recordingStartedUtc;
    private DictationState _currentState = DictationState.Idle;

    public event EventHandler<OverlayPreviewRequest>? OverlayPreviewRequested;
    public event EventHandler? CheckForUpdatesRequested;

    public MainWindow(
        SettingsService settingsService,
        ModelManagerService modelManager,
        AudioRecorderService audioRecorder,
        WhisperTranscriptionService transcriptionService,
        GlobalHotkeyService hotkeyService,
        DictationCoordinator coordinator,
        HistoryService historyService,
        HardwareProfile hardware)
    {
        InitializeComponent();

        _settingsService = settingsService;
        _modelManager = modelManager;
        _audioRecorder = audioRecorder;
        _transcriptionService = transcriptionService;
        _hotkeyService = hotkeyService;
        _coordinator = coordinator;
        _historyService = historyService;
        _hardware = hardware;
        _recommendation = HardwareProbeService.Recommend(hardware);

        _historyView = CollectionViewSource.GetDefaultView(_history);
        _historyView.Filter = FilterHistory;
        HistoryListBox.ItemsSource = _historyView;

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _saveDebounceTimer.Tick += (_, _) => FlushPendingSave();

        _recordingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _recordingTimer.Tick += (_, _) =>
        {
            var elapsed = DateTime.UtcNow - _recordingStartedUtc;
            RecordingTimerText.Text = $"• {(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        };

        _footerHintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _footerHintTimer.Tick += (_, _) =>
        {
            _footerHintTimer.Stop();
            FooterHintText.Text = string.Empty;
        };

        _hotkeyService.HotkeyCaptured += OnHotkeyCaptured;
        _hotkeyService.HotkeyCaptureCancelled += OnHotkeyCaptureCancelled;
        _audioRecorder.AudioLevelChanged += OnAudioLevelChanged;
        _transcriptionService.BackendStatusChanged += (_, backend) =>
            Dispatcher.BeginInvoke(() => HeaderBackendText.Text = $"Engine: {backend}");

        var version = UpdateService.CurrentVersionDisplay;
        VersionText.Text = $"Version {version}";
        FooterStatusText.Text = $"Offline-Modus aktiv • Version {version}";

        LoadSettingsIntoUi(_settingsService.Current);
        RefreshMicrophoneList();
        LoadHistory();
        RefreshModelsList();
        UpdateHardwareInfo();
        UpdateStatus(DictationState.Idle, "Bereit");

        AttachAutoSaveHandlers();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeManager.ApplyTitleBar(this);
    }

    // ===================================================================
    // Öffentliche API (von App.xaml.cs)
    // ===================================================================

    public void AllowCloseForExit() => _allowRealClose = true;

    public void ShowModelsTab()
    {
        MainTabs.SelectedIndex = 2;
        ShowAndActivate();
    }

    public void ShowSettingsTab()
    {
        MainTabs.SelectedIndex = 3;
        ShowAndActivate();
    }

    public void ShowAndActivate()
    {
        RefreshModelsList();
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public void UpdateStatus(DictationState state, string message)
    {
        var previous = _currentState;
        _currentState = state;
        HeaderBackendText.Text = $"Engine: {_transcriptionService.ActiveBackendDescription}";

        switch (state)
        {
            case DictationState.Recording:
                SetBadge("Orange.Soft", "Orange", "Orange", "Orange.Text", "Aufnahme läuft • Offline-Modus aktiv");
                RecordingDot.SetResourceReference(Shape.FillProperty, "Orange");
                RecordingTitleText.Text = "Aufnahme aktiv…";
                RecordingCard.SetResourceReference(Border.BorderBrushProperty, "Accent");
                MainWaveform.IsActive = true;
                MainWaveform.Reset();
                RecordButtonText.Text = "Diktat beenden";
                RecordButtonIcon.Text = "\uEC54";
                RecordButton.IsEnabled = true;
                if (previous != DictationState.Recording)
                {
                    _recordingStartedUtc = DateTime.UtcNow;
                    RecordingTimerText.Text = "• 00:00";
                    _recordingTimer.Start();
                    LiveTextBox.Text = string.Empty;
                    LiveLanguagePill.Visibility = Visibility.Collapsed;
                }

                LivePlaceholder.Text = "Sprich jetzt … der Text erscheint, sobald du das Diktat beendest.";
                break;

            case DictationState.Transcribing:
            case DictationState.Previewing:
                _recordingTimer.Stop();
                SetBadge("Warning.Soft", "Warning.SoftBorder", "Orange", "Warning.Text",
                    state == DictationState.Previewing ? "Vorschau bestätigen…" : "KI verarbeitet lokal…");
                RecordingDot.SetResourceReference(Shape.FillProperty, "Orange");
                RecordingTitleText.Text = state == DictationState.Previewing ? "Vorschau bestätigen…" : "KI verarbeitet deine Aufnahme…";
                MainWaveform.IsActive = false;
                RecordButtonText.Text = "Bitte warten…";
                RecordButton.IsEnabled = false;
                LivePlaceholder.Text = "Die lokale KI transkribiert deine Aufnahme …";
                break;

            case DictationState.Error:
                _recordingTimer.Stop();
                SetBadge("Danger.Soft", "Danger", "Danger", "Danger.Text", message);
                RecordingDot.SetResourceReference(Shape.FillProperty, "Danger");
                RecordingTitleText.Text = message;
                RecordingTimerText.Text = string.Empty;
                RecordingCard.SetResourceReference(Border.BorderBrushProperty, "Border.Subtle");
                MainWaveform.IsActive = false;
                RecordButtonText.Text = "Diktat starten";
                RecordButtonIcon.Text = "\uE720";
                RecordButton.IsEnabled = true;
                break;

            default:
                _recordingTimer.Stop();
                ApplyIdleBadge();
                RecordingDot.SetResourceReference(Shape.FillProperty, "Text.Muted");
                RecordingTitleText.Text = "Bereit zur Aufnahme";
                RecordingTimerText.Text = string.Empty;
                RecordingCard.SetResourceReference(Border.BorderBrushProperty, "Border.Subtle");
                MainWaveform.IsActive = false;
                RecordButtonText.Text = "Diktat starten";
                RecordButtonIcon.Text = "\uE720";
                RecordButton.IsEnabled = true;
                LivePlaceholder.Text = "Hier erscheint dein transkribierter Text. Starte ein Diktat mit dem Button unten oder mit deiner Tastenkombination – in jeder App.";
                if (previous != DictationState.Idle && !string.IsNullOrWhiteSpace(message) && message != "Bereit für Diktat")
                {
                    ShowFooterHint(message);
                }

                break;
        }
    }

    public void UpdateAudioLevel(float rms)
    {
        if (IsVisible && _currentState == DictationState.Recording)
        {
            MainWaveform.PushLevel(rms);
        }
    }

    public void AddHistoryRecord(TranscriptionRecord record)
    {
        LiveTextBox.Text = record.Text;
        LiveLanguageText.Text = record.LanguageDisplay;
        LiveLanguagePill.Visibility = string.IsNullOrWhiteSpace(record.DetectedLanguage) ? Visibility.Collapsed : Visibility.Visible;
        LiveLanguagePill.SetResourceReference(Border.BackgroundProperty, record.LanguageDisplay == "TR" ? "Orange" : "Accent");

        _history.Insert(0, record);
        while (_history.Count > HistoryService.DefaultMaxEntries)
        {
            _history.RemoveAt(_history.Count - 1);
        }

        PersistHistory();
        UpdateHistoryCount();
        HeaderBackendText.Text = $"Engine: {record.BackendUsed}";
    }

    public void SetUpdateStatus(string? text, bool busy)
    {
        CheckUpdatesButton.IsEnabled = !busy;
        CheckUpdatesButtonText.Text = busy ? "Suche läuft…" : "Nach Updates suchen";
        UpdateStatusText.Text = text ?? string.Empty;
        UpdateStatusText.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    // ===================================================================
    // Status-Badge
    // ===================================================================

    private void ApplyIdleBadge()
    {
        if (_modelManager.GetAnyInstalledModelId() is null)
        {
            SetBadge("Warning.Soft", "Warning.SoftBorder", "Orange", "Warning.Text", "Kein Sprachmodell installiert");
        }
        else
        {
            SetBadge("Success.Soft", "Success.SoftBorder", "Success", "Success.Text", "Bereit • Offline-Modus aktiv");
        }
    }

    private void SetBadge(string backgroundKey, string borderKey, string dotKey, string textKey, string text)
    {
        StatusBadge.SetResourceReference(Border.BackgroundProperty, backgroundKey);
        StatusBadge.SetResourceReference(Border.BorderBrushProperty, borderKey);
        StatusBadgeDot.SetResourceReference(Shape.FillProperty, dotKey);
        StatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, textKey);
        StatusBadgeText.Text = text;
    }

    private void ShowFooterHint(string text)
    {
        FooterHintText.Text = text;
        _footerHintTimer.Stop();
        _footerHintTimer.Start();
    }

    // ===================================================================
    // Einstellungen laden / automatisch speichern
    // ===================================================================

    private void AttachAutoSaveHandlers()
    {
        SettingsRoot.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnSettingChanged));
        SettingsRoot.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnSettingChanged));
        SettingsRoot.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(OnSettingChanged));
        SettingsRoot.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler(OnSettingChanged));
        SettingsRoot.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>(OnSettingChanged));

        MinDurationBox.LostFocus += (_, _) => NormalizeNumericBoxes();
        ClipboardDelayBox.LostFocus += (_, _) => NormalizeNumericBoxes();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi)
        {
            return;
        }

        if (ReferenceEquals(e.OriginalSource, ShowOverlayCheckBox))
        {
            OverlayOptionsPanel.IsEnabled = ShowOverlayCheckBox.IsChecked == true;
        }

        if (ReferenceEquals(e.OriginalSource, RestoreClipboardCheckBox))
        {
            ClipboardDelayBox.IsEnabled = RestoreClipboardCheckBox.IsChecked == true;
        }

        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void FlushPendingSave()
    {
        _saveDebounceTimer.Stop();
        if (_isLoadingUi)
        {
            return;
        }

        var updated = BuildSettingsFromUi();
        if (System.Text.Json.JsonSerializer.Serialize(updated) == System.Text.Json.JsonSerializer.Serialize(_settingsService.Current))
        {
            return; // Nichts geändert (z. B. nur Dropdown geöffnet)
        }

        _settingsService.Save(updated);
        UpdateHotkeyDisplay();
        ShowFooterHint("Einstellungen gespeichert ✓");
    }

    private void NormalizeNumericBoxes()
    {
        if (_saveDebounceTimer.IsEnabled)
        {
            FlushPendingSave();
        }

        _isLoadingUi = true;
        MinDurationBox.Text = _settingsService.Current.MinRecordingDurationMs.ToString();
        ClipboardDelayBox.Text = _settingsService.Current.ClipboardRestoreDelayMs.ToString();
        _isLoadingUi = false;
    }

    private void LoadSettingsIntoUi(AppSettings s)
    {
        _isLoadingUi = true;
        try
        {
            _pendingModifiers = s.HotkeyModifiers;
            _pendingVirtualKey = s.HotkeyVirtualKey;
            UpdateHotkeyDisplay();

            PushToTalkRadio.IsChecked = s.RecordingMode == RecordingMode.PushToTalk;
            ToggleModeRadio.IsChecked = s.RecordingMode == RecordingMode.Toggle;

            MinDurationBox.Text = s.MinRecordingDurationMs.ToString();
            PlaySoundsCheckBox.IsChecked = s.PlayFeedbackSounds;

            ShowOverlayCheckBox.IsChecked = s.ShowRecordingOverlay;
            OverlayOptionsPanel.IsEnabled = s.ShowRecordingOverlay;
            OverlayStandardRadio.IsChecked = s.OverlayStyle == OverlayStyle.Standard;
            OverlayCompactRadio.IsChecked = s.OverlayStyle == OverlayStyle.Compact;
            SelectComboByTag(OverlayPositionCombo, s.OverlayPosition);
            OverlayOpacitySlider.Value = Math.Round(s.OverlayOpacity * 100);
            OverlayOpacityText.Text = $"{Math.Round(s.OverlayOpacity * 100)} %";

            SelectComboByTag(LanguageComboBox, s.LanguageMode);
            InitialPromptBox.Text = s.InitialPrompt;
            UseGpuCheckBox.IsChecked = s.UseGpuAcceleration;
            KeepInMemoryCheckBox.IsChecked = s.KeepModelInMemory;
            SelectComboByTag(AutoUnloadComboBox, s.AutoUnloadMinutes.ToString());

            ClipboardPasteRadio.IsChecked = s.InjectionMethod == TextInjectionMethod.ClipboardPaste;
            DirectUnicodeRadio.IsChecked = s.InjectionMethod == TextInjectionMethod.DirectUnicodeTyping;
            RestoreClipboardCheckBox.IsChecked = s.RestoreClipboard;
            ClipboardDelayBox.Text = s.ClipboardRestoreDelayMs.ToString();
            ClipboardDelayBox.IsEnabled = s.RestoreClipboard;
            PreviewBeforeInsertCheckBox.IsChecked = s.ShowPreviewBeforeInsert;
            AppendSpaceCheckBox.IsChecked = s.AppendTrailingSpace;

            SelectComboByTag(ThemeComboBox, s.Theme.ToString());
            StartWithWindowsCheckBox.IsChecked = s.StartWithWindows;
            StartMinimizedCheckBox.IsChecked = s.StartMinimizedToTray;
            SaveHistoryCheckBox.IsChecked = s.SaveHistory;
            CheckUpdatesOnStartupCheckBox.IsChecked = s.CheckForUpdatesOnStartup;
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private AppSettings BuildSettingsFromUi()
    {
        var s = _settingsService.Current.Clone();

        s.HotkeyModifiers = _pendingModifiers;
        s.HotkeyVirtualKey = _pendingVirtualKey;
        s.RecordingMode = ToggleModeRadio.IsChecked == true ? RecordingMode.Toggle : RecordingMode.PushToTalk;

        if (MicrophoneComboBox.SelectedItem is MicrophoneDeviceInfo mic)
        {
            s.SelectedMicrophoneIndex = mic.DeviceNumber;
            s.SelectedMicrophoneName = mic.DeviceNumber < 0 ? string.Empty : mic.Name;
        }

        if (int.TryParse(MinDurationBox.Text, out var minDur))
        {
            s.MinRecordingDurationMs = minDur;
        }

        s.PlayFeedbackSounds = PlaySoundsCheckBox.IsChecked == true;
        s.ShowRecordingOverlay = ShowOverlayCheckBox.IsChecked == true;
        s.OverlayStyle = OverlayCompactRadio.IsChecked == true ? OverlayStyle.Compact : OverlayStyle.Standard;
        s.OverlayPosition = GetSelectedComboTag(OverlayPositionCombo) ?? OverlayPositions.TopCenter;
        s.OverlayOpacity = OverlayOpacitySlider.Value / 100.0;

        s.LanguageMode = GetSelectedComboTag(LanguageComboBox) ?? "auto";
        s.InitialPrompt = InitialPromptBox.Text?.Trim() ?? string.Empty;
        s.UseGpuAcceleration = UseGpuCheckBox.IsChecked == true;
        s.KeepModelInMemory = KeepInMemoryCheckBox.IsChecked == true;
        if (int.TryParse(GetSelectedComboTag(AutoUnloadComboBox), out var unloadMins))
        {
            s.AutoUnloadMinutes = unloadMins;
        }

        s.InjectionMethod = DirectUnicodeRadio.IsChecked == true
            ? TextInjectionMethod.DirectUnicodeTyping
            : TextInjectionMethod.ClipboardPaste;
        s.RestoreClipboard = RestoreClipboardCheckBox.IsChecked == true;
        if (int.TryParse(ClipboardDelayBox.Text, out var delayMs))
        {
            s.ClipboardRestoreDelayMs = delayMs;
        }

        s.ShowPreviewBeforeInsert = PreviewBeforeInsertCheckBox.IsChecked == true;
        s.AppendTrailingSpace = AppendSpaceCheckBox.IsChecked == true;

        if (Enum.TryParse<AppTheme>(GetSelectedComboTag(ThemeComboBox), out var theme))
        {
            s.Theme = theme;
        }

        s.StartWithWindows = StartWithWindowsCheckBox.IsChecked == true;
        s.StartMinimizedToTray = StartMinimizedCheckBox.IsChecked == true;

        var saveHistory = SaveHistoryCheckBox.IsChecked == true;
        if (s.SaveHistory && !saveHistory)
        {
            _historyService.Delete(); // Datenschutz: gespeicherte Datei sofort entfernen
        }
        else if (!s.SaveHistory && saveHistory)
        {
            _historyService.Save(_history);
        }

        s.SaveHistory = saveHistory;
        s.CheckForUpdatesOnStartup = CheckUpdatesOnStartupCheckBox.IsChecked == true;

        return s;
    }

    private void UpdateHotkeyDisplay()
    {
        var formatted = HotkeyFormatter.Format(_pendingModifiers, _pendingVirtualKey);
        HotkeyDisplayText.Text = $"[ {formatted} ]";
        HeaderHotkeyText.Text = formatted;
        DictationHintText.Text = $"Tipp: Drücke {formatted} in Word, Outlook, Browser oder Discord – der Text wird direkt am Cursor eingefügt. ESC bricht ab.";
    }

    private void RefreshMicrophoneList()
    {
        _isLoadingUi = true;
        try
        {
            var devices = AudioRecorderService.GetInputDevices();
            MicrophoneComboBox.ItemsSource = devices;

            var current = _settingsService.Current;
            var match = devices.FirstOrDefault(d =>
                            !string.IsNullOrWhiteSpace(current.SelectedMicrophoneName)
                            && d.Name.Equals(current.SelectedMicrophoneName, StringComparison.OrdinalIgnoreCase))
                        ?? devices.FirstOrDefault(d => d.DeviceNumber == current.SelectedMicrophoneIndex)
                        ?? devices.FirstOrDefault();

            MicrophoneComboBox.SelectedItem = match;
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    // ===================================================================
    // Diktat-Tab
    // ===================================================================

    private void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        // Diktat aus dem Sohbet-Fenster: Text nur in der Live-Vorschau anzeigen, nicht in ein anderes Fenster einfügen
        _coordinator.TriggerManualToggle(insertIntoTarget: false);
    }

    private void CopyTextButton_Click(object sender, RoutedEventArgs e)
    {
        var text = LiveTextBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowFooterHint("Noch kein Text zum Kopieren vorhanden.");
            return;
        }

        if (TrySetClipboard(text))
        {
            ShowFooterHint("Text in die Zwischenablage kopiert ✓");
        }
    }

    private void LiveTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        LivePlaceholder.Visibility = string.IsNullOrEmpty(LiveTextBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void JumpToModelsButton_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 2;

    // ===================================================================
    // Verlauf-Tab
    // ===================================================================

    private void LoadHistory()
    {
        _history.Clear();
        if (_settingsService.Current.SaveHistory)
        {
            foreach (var record in _historyService.Load())
            {
                _history.Add(record);
            }
        }

        UpdateHistoryCount();
    }

    private void PersistHistory()
    {
        if (!_settingsService.Current.SaveHistory)
        {
            return;
        }

        var snapshot = _history.ToList();
        _ = Task.Run(() => _historyService.Save(snapshot));
    }

    private bool FilterHistory(object item)
    {
        var query = HistorySearchBox?.Text?.Trim();
        if (string.IsNullOrEmpty(query) || item is not TranscriptionRecord record)
        {
            return true;
        }

        return record.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || record.LanguageDisplay.Equals(query, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateHistoryCount()
    {
        var total = _history.Count;
        var visible = _historyView.Cast<object>().Count();
        var hasQuery = !string.IsNullOrWhiteSpace(HistorySearchBox.Text);

        HistoryCountText.Text = hasQuery
            ? $"{visible} von {total} Diktaten"
            : _settingsService.Current.SaveHistory
                ? $"Offline-Modus aktiv • {total} {(total == 1 ? "Diktat" : "Diktate")} gespeichert"
                : $"{total} {(total == 1 ? "Diktat" : "Diktate")} in dieser Sitzung (Speichern deaktiviert)";

        HistoryEmptyState.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryEmptyText.Text = total == 0 ? "Noch keine Diktate vorhanden." : "Keine Treffer für deine Suche.";
    }

    private void HistorySearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrEmpty(HistorySearchBox.Text);
        HistorySearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        _historyView.Refresh();
        UpdateHistoryCount();
    }

    private void ClearSearchButton_Click(object sender, RoutedEventArgs e)
    {
        HistorySearchBox.Text = string.Empty;
        HistorySearchBox.Focus();
    }

    private void ClearHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_history.Count == 0)
        {
            return;
        }

        var confirm = System.Windows.MessageBox.Show(
            this,
            "Soll der gesamte Diktat-Verlauf gelöscht werden?",
            "Verlauf löschen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        _history.Clear();
        _historyService.Delete();
        UpdateHistoryCount();
        ShowFooterHint("Verlauf gelöscht.");
    }

    private void CopyHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string text } && !string.IsNullOrEmpty(text) && TrySetClipboard(text))
        {
            ShowFooterHint("Text in die Zwischenablage kopiert ✓");
        }
    }

    // ===================================================================
    // Hotkey & Mikrofon
    // ===================================================================

    private void CaptureHotkeyButton_Click(object sender, RoutedEventArgs e)
    {
        HotkeyDisplayText.Text = "Jetzt neue Tastenkombination drücken … (ESC = Abbruch)";
        CaptureHotkeyButton.IsEnabled = false;
        _hotkeyService.BeginHotkeyCapture();
    }

    private void OnHotkeyCaptured(object? sender, CapturedHotkeyEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _pendingModifiers = e.Modifiers;
            _pendingVirtualKey = e.VirtualKey;
            CaptureHotkeyButton.IsEnabled = true;
            _settingsService.Save(BuildSettingsFromUi());
            UpdateHotkeyDisplay();
            ShowFooterHint($"Neue Tastenkombination aktiv: {HotkeyFormatter.Format(e.Modifiers, e.VirtualKey)}");
        });
    }

    private void OnHotkeyCaptureCancelled(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            CaptureHotkeyButton.IsEnabled = true;
            UpdateHotkeyDisplay();
        });
    }

    private void PresetHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string preset })
        {
            return;
        }

        (_pendingModifiers, _pendingVirtualKey) = preset switch
        {
            "AltSpace" => (HotkeyModifiers.Alt, 0x20),
            "F9" => (HotkeyModifiers.None, 0x78),
            _ => (HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x20)
        };

        _settingsService.Save(BuildSettingsFromUi());
        UpdateHotkeyDisplay();
        ShowFooterHint($"Tastenkombination umgestellt auf {HotkeyFormatter.Format(_pendingModifiers, _pendingVirtualKey)}.");
    }

    private void RefreshMicsButton_Click(object sender, RoutedEventArgs e)
    {
        StopMicTestIfRunning();
        RefreshMicrophoneList();
        ShowFooterHint("Mikrofonliste aktualisiert.");
    }

    private void MicTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (_audioRecorder.IsMicTesting)
        {
            StopMicTestIfRunning();
            return;
        }

        try
        {
            var mic = MicrophoneComboBox.SelectedItem as MicrophoneDeviceInfo;
            _audioRecorder.StartMicTest(mic?.DeviceNumber ?? -1, mic?.Name);
            MicTestButton.Content = "Test beenden";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Mikrofonfehler", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StopMicTestIfRunning()
    {
        if (_audioRecorder.IsMicTesting)
        {
            _audioRecorder.StopMicTest();
            MicTestButton.Content = "Mikrofon testen";
            MicLevelBar.Value = 0;
        }
    }

    private void OnAudioLevelChanged(object? sender, float rms)
    {
        if (!_audioRecorder.IsMicTesting)
        {
            return;
        }

        Dispatcher.BeginInvoke(() => MicLevelBar.Value = Math.Clamp(Math.Sqrt(rms) * 260.0, 0, 100));
    }

    // ===================================================================
    // Overlay & Updates
    // ===================================================================

    private void OverlayOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OverlayOpacityText is not null)
        {
            OverlayOpacityText.Text = $"{Math.Round(e.NewValue)} %";
        }
    }

    private void PreviewOverlayButton_Click(object sender, RoutedEventArgs e)
    {
        OverlayPreviewRequested?.Invoke(this, new OverlayPreviewRequest(
            OverlayCompactRadio.IsChecked == true ? OverlayStyle.Compact : OverlayStyle.Standard,
            GetSelectedComboTag(OverlayPositionCombo) ?? OverlayPositions.TopCenter,
            OverlayOpacitySlider.Value / 100.0));
    }

    private void CheckUpdatesButton_Click(object sender, RoutedEventArgs e) =>
        CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);

    private void OpenGitHubButton_Click(object sender, RoutedEventArgs e) => OpenUrl(UpdateService.RepositoryUrl);

    // ===================================================================
    // KI-Modelle
    // ===================================================================

    private void UpdateHardwareInfo()
    {
        var recommended = WhisperModelInfo.FindById(_recommendation.ModelId);
        HardwareSummaryText.Text = $"Erkannte Hardware: {_hardware.Summary}";
        HardwareRecommendationText.Text = recommended is null
            ? "Alle Modelle sind frei wählbar."
            : $"Empfohlen für diesen PC: {recommended.DisplayName}. {_recommendation.Reason} Die Empfehlung ist unverbindlich – du kannst jedes Modell wählen.";
        MissingModelHint.Text = recommended is null
            ? "Lade einmalig ein Whisper-Modell herunter. Danach arbeitet Sohbet vollständig offline."
            : $"Empfohlen für diesen PC: {recommended.DisplayName} (~{recommended.SizeDisplay}). Danach arbeitet Sohbet vollständig offline.";
    }

    private void RefreshModelsList()
    {
        var selectedId = _settingsService.Current.SelectedModelId;
        var effectiveId = _modelManager.GetInstalledModelPath(selectedId) is not null
            ? selectedId
            : _modelManager.GetAnyInstalledModelId();

        var items = WhisperModelInfo.Catalog.Select(model =>
        {
            var installed = _modelManager.IsModelInstalled(model);
            return new ModelListItemViewModel
            {
                Info = model,
                IsInstalled = installed,
                IsSelected = installed && model.Id.Equals(effectiveId, StringComparison.OrdinalIgnoreCase),
                IsRecommended = model.Id.Equals(_recommendation.ModelId, StringComparison.OrdinalIgnoreCase),
                InstalledBytes = _modelManager.GetInstalledSizeBytes(model)
            };
        }).ToList();

        ModelsItemsControl.ItemsSource = items;
        MissingModelBanner.Visibility = effectiveId is null ? Visibility.Visible : Visibility.Collapsed;

        var free = _modelManager.GetFreeDiskSpaceBytes();
        var freeText = free is > 0 ? $" • {free.Value / (1024.0 * 1024 * 1024):0.0} GB frei" : string.Empty;
        ModelStorageText.Text = $"Speicherort: {ShortenPath(_modelManager.ModelsDirectory)}{freeText}";
        ModelStorageText.ToolTip = _modelManager.ModelsDirectory;

        if (_currentState == DictationState.Idle)
        {
            ApplyIdleBadge();
        }
    }

    private static string ShortenPath(string path)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return path.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase)
            ? "%LocalAppData%" + path[localAppData.Length..]
            : path;
    }

    private async void UnloadModelButton_Click(object sender, RoutedEventArgs e)
    {
        await _transcriptionService.UnloadModelAsync();
        ShowFooterHint("Modell aus VRAM/RAM entladen (Gaming-Modus).");
    }

    private void ActivateModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var updated = BuildSettingsFromUi();
        updated.SelectedModelId = modelId;
        _settingsService.Save(updated);
        RefreshModelsList();
        ShowFooterHint($"Aktives Sprachmodell: {WhisperModelInfo.FindById(modelId)?.DisplayName ?? modelId}");
    }

    private async void DownloadModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadCts is not null)
        {
            System.Windows.MessageBox.Show(this, "Es läuft bereits ein Modell-Download.", "Hinweis", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var model = WhisperModelInfo.FindById(modelId);
        if (model is null)
        {
            return;
        }

        var free = _modelManager.GetFreeDiskSpaceBytes();
        if (free is > 0 && free.Value < (model.ExpectedSizeMb + 200) * 1024L * 1024L)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Auf dem Laufwerk ist nicht genug Speicherplatz frei (benötigt: ~{model.SizeDisplay}).",
                "Zu wenig Speicherplatz",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _downloadCts = new CancellationTokenSource();
        DownloadProgressCard.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 0;
        DownloadStatusText.Text = $"Verbinde für {model.DisplayName}…";

        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            DownloadProgressBar.Value = p.ProgressPercent;
            var mbDone = p.BytesDownloaded / (1024.0 * 1024.0);
            var mbTotal = p.TotalBytes.HasValue ? $"{p.TotalBytes.Value / (1024.0 * 1024.0):F0} MB" : $"~{model.ExpectedSizeMb} MB";
            DownloadStatusText.Text = $"Lade {model.DisplayName}: {mbDone:F0} / {mbTotal} ({p.ProgressPercent:F0} %) · {p.SpeedMbps:F1} MB/s";
        });

        try
        {
            await _modelManager.DownloadModelAsync(model, progress, _downloadCts.Token);

            var updated = BuildSettingsFromUi();
            updated.SelectedModelId = model.Id;
            _settingsService.Save(updated);
            RefreshModelsList();
            ShowFooterHint($"{model.DisplayName} lokal gespeichert und aktiviert – 100 % offline bereit.");
        }
        catch (OperationCanceledException)
        {
            ShowFooterHint("Modell-Download abgebrochen.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Download fehlgeschlagen:\n{ex.Message}\n\nTipp: Ohne Internet kannst du eine vorhandene .bin-Datei über „.bin importieren“ einbinden.",
                "Download-Fehler",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _downloadCts.Dispose();
            _downloadCts = null;
            DownloadProgressCard.Visibility = Visibility.Collapsed;
        }
    }

    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => _downloadCts?.Cancel();

    private async void DeleteModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var model = WhisperModelInfo.FindById(modelId);
        if (model is null)
        {
            return;
        }

        var confirm = System.Windows.MessageBox.Show(
            this,
            $"Soll das lokale Modell „{model.DisplayName}“ gelöscht werden?",
            "Modell löschen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        await _transcriptionService.UnloadModelAsync();
        try
        {
            _modelManager.DeleteModel(model);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Löschen fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_settingsService.Current.SelectedModelId.Equals(model.Id, StringComparison.OrdinalIgnoreCase))
        {
            var nextInstalled = _modelManager.GetAnyInstalledModelId();
            if (nextInstalled is not null)
            {
                var updated = _settingsService.Current.Clone();
                updated.SelectedModelId = nextInstalled;
                _settingsService.Save(updated);
            }
        }

        RefreshModelsList();
        ShowFooterHint($"{model.DisplayName} gelöscht.");
    }

    private void ImportModelButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Lokales Whisper-GGML-Modell auswählen",
            Filter = "Whisper GGML Modell (*.bin)|*.bin|Alle Dateien (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var fileName = System.IO.Path.GetFileName(dialog.FileName);
            var catalogMatch = WhisperModelInfo.Catalog.FirstOrDefault(
                m => m.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));

            _modelManager.ImportLocalModelFile(dialog.FileName, catalogMatch);

            var updated = BuildSettingsFromUi();
            updated.SelectedModelId = catalogMatch?.Id ?? fileName;
            _settingsService.Save(updated);
            RefreshModelsList();
            ShowFooterHint($"Lokales Modell importiert und aktiviert: {fileName}");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Import-Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenModelsFolderButton_Click(object sender, RoutedEventArgs e) => OpenUrl(_modelManager.ModelsDirectory);

    // ===================================================================
    // Fenster
    // ===================================================================

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        StopMicTestIfRunning();
        if (_saveDebounceTimer.IsEnabled)
        {
            FlushPendingSave();
        }

        if (!_allowRealClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    // ===================================================================
    // Hilfsfunktionen
    // ===================================================================

    private static bool TrySetClipboard(string text)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch
            {
                Thread.Sleep(40); // Zwischenablage kurzzeitig von anderer App belegt
            }
        }

        return false;
    }

    private static void OpenUrl(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch
        {
            // Ignorieren
        }
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }

        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private static string? GetSelectedComboTag(System.Windows.Controls.ComboBox combo) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
}
