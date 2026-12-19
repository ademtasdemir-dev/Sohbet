using System.IO;
using System.Windows;
using Sohbet.Models;
using Sohbet.Services;
using Sohbet.UI;

namespace Sohbet;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Local\\Sohbet_SingleInstance_Mutex_v1";

    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private ModelManagerService? _modelManager;
    private AudioRecorderService? _audioRecorder;
    private WhisperTranscriptionService? _transcriptionService;
    private GlobalHotkeyService? _hotkeyService;
    private TextInjectorService? _textInjector;
    private SoundFeedbackService? _soundFeedback;
    private HistoryService? _historyService;
    private DictationCoordinator? _coordinator;
    private TrayIconManager? _trayIcon;
    private RecordingOverlayWindow? _overlayWindow;
    private MainWindow? _mainWindow;
    private readonly UpdateService _updateService = new();
    private AppTheme _appliedTheme;
    private bool _updateCheckRunning;
    private bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "Sohbet läuft bereits im Infobereich (System-Tray) rechts unten in der Taskleiste.",
                "Sohbet",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown();
            return;
        }

        // Optional: eigener Datenordner (portabler Betrieb / Tests), z. B. --data-dir="D:\SohbetDaten"
        var dataDirArg = e.Args.FirstOrDefault(a => a.StartsWith("--data-dir=", StringComparison.OrdinalIgnoreCase));
        var customDataDir = dataDirArg is null ? null : dataDirArg["--data-dir=".Length..].Trim('"');
        _settingsService = new SettingsService(string.IsNullOrWhiteSpace(customDataDir) ? null : customDataDir);
        _appliedTheme = _settingsService.Current.Theme;
        ThemeManager.Apply(_appliedTheme);

        _modelManager = new ModelManagerService(_settingsService.ModelsDirectory);
        _audioRecorder = new AudioRecorderService();
        _transcriptionService = new WhisperTranscriptionService();
        _hotkeyService = new GlobalHotkeyService();
        _textInjector = new TextInjectorService();
        _soundFeedback = new SoundFeedbackService();
        _historyService = new HistoryService(Path.Combine(_settingsService.AppDataDirectory, "history.json"));

        _coordinator = new DictationCoordinator(
            _settingsService,
            _modelManager,
            _audioRecorder,
            _transcriptionService,
            _hotkeyService,
            _textInjector,
            _soundFeedback);

        _overlayWindow = new RecordingOverlayWindow();
        _overlayWindow.ApplySettings(_settingsService.Current);

        _mainWindow = new MainWindow(
            _settingsService,
            _modelManager,
            _audioRecorder,
            _transcriptionService,
            _hotkeyService,
            _coordinator,
            _historyService,
            HardwareProbeService.Detect());

        _trayIcon = new TrayIconManager();
        _trayIcon.UpdateSettings(_settingsService.Current);

        WireEvents();

        try
        {
            _coordinator.Initialize();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Sohbet konnte den globalen Tastatur-Hook nicht starten:\n{ex.Message}",
                "Startfehler",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        var startedMinimizedArg = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        var hasInstalledModel = _modelManager.GetAnyInstalledModelId() is not null;

        if (!hasInstalledModel)
        {
            // Erster Start ohne Modell: Nutzer direkt freundlich zur einmaligen Modell-Einrichtung führen
            _mainWindow.ShowModelsTab();
        }
        else if (!startedMinimizedArg && !_settingsService.Current.StartMinimizedToTray)
        {
            _mainWindow.ShowAndActivate();
        }
        else
        {
            var hk = HotkeyFormatter.Format(
                _settingsService.Current.HotkeyModifiers,
                _settingsService.Current.HotkeyVirtualKey);
            _trayIcon.ShowBalloon("Sohbet bereit (Offline)", $"Drücke {hk} zum Diktieren.");
        }

        if (_settingsService.Current.CheckForUpdatesOnStartup)
        {
            // Asynchron im Hintergrund, leicht verzögert – offline oder bei Fehlern völlig still
            _ = Task.Delay(TimeSpan.FromSeconds(8)).ContinueWith(
                _ => Dispatcher.BeginInvoke(() => _ = CheckForUpdatesAsync(interactive: false)),
                TaskScheduler.Default);
        }
    }

    private void WireEvents()
    {
        _coordinator!.PreviewConfirmationHandler = (text, detectedLang) =>
        {
            var tcs = new TaskCompletionSource<string?>();
            Dispatcher.BeginInvoke(() =>
            {
                var dlg = new PreviewConfirmWindow(text, detectedLang);
                var accepted = dlg.ShowDialog() == true;
                tcs.SetResult(accepted ? dlg.ConfirmedText : null);
            });
            return tcs.Task;
        };

        _coordinator.StatusChanged += (_, args) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIcon?.UpdateState(args.State, args.Message);
                _overlayWindow?.UpdateStatus(
                    args.State,
                    args.Message,
                    args.Detail,
                    _settingsService?.Current.ShowRecordingOverlay ?? true);
                _mainWindow?.UpdateStatus(args.State, args.Message);
            });
        };

        _coordinator.AudioLevelChanged += (_, rms) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _overlayWindow?.UpdateAudioLevel(rms);
                _mainWindow?.UpdateAudioLevel(rms);
            });
        };

        _coordinator.TranscriptionCompleted += (_, record) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIcon?.SetLastTranscript(record.Text);
                _mainWindow?.AddHistoryRecord(record);
            });
        };

        _coordinator.MissingModelRequested += (_, _) =>
        {
            Dispatcher.BeginInvoke(() => _mainWindow?.ShowModelsTab());
        };

        _settingsService!.SettingsChanged += (_, settings) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (settings.Theme != _appliedTheme)
                {
                    _appliedTheme = settings.Theme;
                    ThemeManager.Apply(settings.Theme);
                }

                _trayIcon?.UpdateSettings(settings);
                _overlayWindow?.ApplySettings(settings);
            });
        };

        _mainWindow!.OverlayPreviewRequested += (_, request) =>
            _overlayWindow?.ShowPreview(request.Style, request.Position, request.Opacity);
        _mainWindow.CheckForUpdatesRequested += (_, _) => _ = CheckForUpdatesAsync(interactive: true);

        _trayIcon!.OpenSettingsRequested += (_, _) => Dispatcher.BeginInvoke(() => _mainWindow?.ShowAndActivate());
        _trayIcon.ToggleRecordingRequested += (_, _) => _coordinator.TriggerManualToggle();
        _trayIcon.RecordingModeChangeRequested += (_, mode) =>
        {
            var updated = _settingsService.Current.Clone();
            updated.RecordingMode = mode;
            _settingsService.Save(updated);
        };
        _trayIcon.CheckForUpdatesRequested += (_, _) => Dispatcher.BeginInvoke(() => _ = CheckForUpdatesAsync(interactive: true));
        _trayIcon.ExitRequested += (_, _) => Dispatcher.BeginInvoke(ShutdownApplication);
    }

    /// <summary>
    /// Prüft auf eine neuere Version. <paramref name="interactive"/> = vom Nutzer ausgelöst
    /// (dann Rückmeldung auch bei "aktuell" oder Fehlern); sonst völlig still im Hintergrund.
    /// </summary>
    private async Task CheckForUpdatesAsync(bool interactive)
    {
        if (_updateCheckRunning || _isShuttingDown)
        {
            return;
        }

        _updateCheckRunning = true;
        _trayIcon?.SetUpdateCheckRunning(true);
        if (interactive)
        {
            _mainWindow?.SetUpdateStatus("Suche nach Updates…", busy: true);
        }

        UpdateInfo? update;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            update = await _updateService.CheckForUpdateAsync(cts.Token);
        }
        catch
        {
            update = null;
            if (interactive)
            {
                _mainWindow?.SetUpdateStatus("Update-Prüfung nicht möglich (offline?). Sohbet funktioniert weiterhin vollständig offline.", busy: false);
            }
            else
            {
                _mainWindow?.SetUpdateStatus(null, busy: false);
            }

            FinishUpdateCheck();
            return;
        }

        if (update is null)
        {
            _mainWindow?.SetUpdateStatus(
                interactive ? $"Du verwendest die neueste Version ({UpdateService.CurrentVersionDisplay}). ✓" : null,
                busy: false);
            if (interactive && _mainWindow?.IsVisible != true)
            {
                _trayIcon?.ShowBalloon("Sohbet ist aktuell", $"Version {UpdateService.CurrentVersionDisplay} ist die neueste Version.");
            }

            FinishUpdateCheck();
            return;
        }

        var newVersion = $"{update.Version.Major}.{update.Version.Minor}.{update.Version.Build}";
        _mainWindow?.SetUpdateStatus($"Neue Version verfügbar: {newVersion}", busy: false);
        FinishUpdateCheck();

        var owner = _mainWindow is { IsVisible: true } ? _mainWindow : null;
        var message =
            $"Eine neue Version von Sohbet ist verfügbar: {newVersion}\n" +
            $"Installiert ist Version {UpdateService.CurrentVersionDisplay}.\n\n" +
            "Möchtest du jetzt aktualisieren? Das Update wird heruntergeladen und installiert; " +
            "Sohbet wird dafür kurz beendet. Einstellungen und Sprachmodelle bleiben erhalten.";

        var answer = owner is not null
            ? System.Windows.MessageBox.Show(owner, message, "Sohbet-Update verfügbar", MessageBoxButton.YesNo, MessageBoxImage.Information)
            : System.Windows.MessageBox.Show(message, "Sohbet-Update verfügbar", MessageBoxButton.YesNo, MessageBoxImage.Information);

        if (answer == MessageBoxResult.Yes)
        {
            await DownloadAndInstallUpdateAsync(update, newVersion);
        }
    }

    private void FinishUpdateCheck()
    {
        _updateCheckRunning = false;
        _trayIcon?.SetUpdateCheckRunning(false);
    }

    private async Task DownloadAndInstallUpdateAsync(UpdateInfo update, string newVersion)
    {
        var window = new UpdateDownloadWindow(newVersion);
        window.Show();
        var progress = new Progress<double>(window.ReportProgress);

        try
        {
            var installerPath = await _updateService.DownloadInstallerAsync(update, progress, window.CancellationToken);
            window.SetInstalling();
            UpdateService.LaunchInstaller(installerPath);
            window.Close();
            ShutdownApplication();
        }
        catch (OperationCanceledException)
        {
            _mainWindow?.SetUpdateStatus("Update abgebrochen.", busy: false);
        }
        catch (Exception ex)
        {
            if (window.IsVisible)
            {
                window.Close();
            }

            var result = System.Windows.MessageBox.Show(
                $"Das Update konnte nicht heruntergeladen werden:\n{ex.Message}\n\nMöchtest du stattdessen die Release-Seite im Browser öffnen?",
                "Update fehlgeschlagen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(update.ReleasePageUrl) { UseShellExecute = true });
                }
                catch
                {
                    // Ignorieren
                }
            }
        }
    }

    private void ShutdownApplication()
    {
        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;
        _mainWindow?.AllowCloseForExit();
        _mainWindow?.Close();
        _overlayWindow?.Close();
        DisposeServices();
        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch
        {
            // Ignorieren
        }

        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        Shutdown();
    }

    private void DisposeServices()
    {
        _trayIcon?.Dispose();
        _coordinator?.Dispose();
        _hotkeyService?.Dispose();
        _audioRecorder?.Dispose();
        _transcriptionService?.Dispose();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DisposeServices();
        base.OnExit(e);
    }
}
