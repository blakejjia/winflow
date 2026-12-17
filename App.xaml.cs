using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using WinFlow.Audio;
using WinFlow.Core.Pipeline;
using WinFlow.Core.Services;
using WinFlow.Tray;
using WinFlow.Views;
using WinFlow.WindowsInterops.Context;
using WinFlow.WindowsInterops.Keyboard;
using WinFlow.WindowsInterops.TextInsertion;

namespace WinFlow;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\WinFlow_SingleInstance_Mutex";
    private const string ShowMainEventName = @"Local\WinFlow_ShowMain_Event";

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _showMainEvent;
    private RegisteredWaitHandle? _showMainRegistration;

    private AppState? _appState;
    private OverlayWindow? _overlayWindow;
    private SystemTrayManager? _trayManager;
    private System.Windows.Interop.HwndSource? _clipboardOwner;
    private MainWindow? _mainWindow;
    private MeetingRecorder? _meetingRecorder;
    private MeetingNotesService? _notesService;
    private HttpClient? _httpClient;
    private bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        PipelineLog.Initialize();

        _mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out _ownsMutex);
        if (!_ownsMutex)
        {
            // Another instance owns the pipeline. Never run a second keyboard hook.
            // Ask the running instance to show its main window, then exit silently —
            // launching again means "bring WinFlow to me", not "report an error".
            Debug.WriteLine("[WinFlow] Another instance is already running; asking it to show itself.");
            try
            {
                using var showEvent = EventWaitHandle.OpenExisting(ShowMainEventName);
                showEvent.Set();
            }
            catch (Exception ex)
            {
                // The owner may be mid-startup or mid-shutdown; nothing to activate.
                Debug.WriteLine($"[WinFlow] Could not signal existing instance: {ex.Message}");
            }
            _mutex.Dispose();
            _mutex = null;
            Shutdown();
            return;
        }

        // Primary instance: listen for activation requests from would-be second instances.
        _showMainEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowMainEventName);
        _showMainRegistration = ThreadPool.RegisterWaitForSingleObject(
            _showMainEvent,
            (_, timedOut) =>
            {
                if (!timedOut)
                {
                    Dispatcher.BeginInvoke(() => ShowMain());
                }
            },
            state: null,
            timeout: Timeout.InfiniteTimeSpan,
            executeOnlyOnce: false);

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Debug.WriteLine($"[WinFlow Fatal] {args.ExceptionObject}");
        };

        DispatcherUnhandledException += (_, args) =>
        {
            Debug.WriteLine($"[WinFlow UI Error] {args.Exception}");
            _trayManager?.ShowNotification("WinFlow error", args.Exception.Message);
            args.Handled = true;
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Debug.WriteLine($"[WinFlow Task Error] {args.Exception}");
            args.SetObserved();
        };

        // Composition root: one pipeline for the whole app lifetime, independent of any window.
        // The settings provider is shared by AppState and every API service, so saving
        // settings takes effect immediately with no stale second instance.
        _httpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(90) };
        var settingsService = new LocalSettingsService();
        var settingsProvider = new SettingsProvider();
        var historyStore = new LocalHistoryStore();
        _clipboardOwner = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("WinFlow Clipboard")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0
        });
        var transcription = new TranscriptionService(_httpClient, settingsProvider);

        _appState = new AppState(
            new WasapiAudioRecorder(),
            new KeyboardHookManager(),
            new WindowsContextService(settingsProvider),
            transcription,
            new ContextVisionService(_httpClient, settingsProvider),
            new PostProcessingService(_httpClient, settingsProvider),
            new WindowsTextInjector(settingsProvider, _clipboardOwner.Handle),
            settingsService,
            settingsProvider,
            historyStore);

        _meetingRecorder = new MeetingRecorder();
        _notesService = new MeetingNotesService(transcription, _httpClient, settingsProvider);

        // Dev-only HUD preview: WinFlow.exe --preview-hud [seconds] presents the
        // overlay without any recording, for visual verification.
        // Dev-only: open straight on a page, e.g. --page Settings
        _startupPage = ArgValue(e.Args, "--page");

        var previewIdx = Array.IndexOf(e.Args, "--preview-hud");
        if (previewIdx >= 0)
        {
            // --preview-hud meeting previews the persistent meeting pill instead.
            bool meeting = previewIdx + 1 < e.Args.Length && e.Args[previewIdx + 1] == "meeting";
            int seconds = previewIdx + 1 < e.Args.Length && int.TryParse(e.Args[previewIdx + 1], out var s) ? s : 8;
            _ = PreviewHudAsync(seconds, meeting);
            return;
        }

        // Login autostart ("Start with Windows") lands in the tray only.
        bool startMinimized = Array.IndexOf(e.Args, "--minimized") >= 0;
        _ = InitializeAsync(startMinimized);
    }

    private async Task PreviewHudAsync(int seconds, bool meeting = false)
    {
        try
        {
            var overlay = new OverlayWindow(_appState!);
            if (meeting)
            {
                overlay.PreviewMeeting(true, TimeSpan.FromSeconds(65));
                await Task.Delay(seconds * 1000);
                overlay.PreviewMeeting(false);
            }
            else
            {
                overlay.PreviewPhase(Core.Pipeline.PipelinePhase.Recording);
                await Task.Delay(seconds * 1000);
                overlay.PreviewPhase(Core.Pipeline.PipelinePhase.Idle);
            }
            await Task.Delay(400);
            overlay.CloseForShutdown();
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(AppContext.BaseDirectory, "hud-preview-error.log"), ex.ToString());
        }
        await ShutdownAsync();
    }

    private string? _startupPage;

    private static string? ArgValue(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private async Task InitializeAsync(bool startMinimized = false)
    {
        try
        {
            await _appState!.InitializeAsync();

            try
            {
                Views.SettingsPanel.ApplyTheme(_appState.Settings.Theme);
                Views.WinFlowTheme.Initialize();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WinFlow] Theme initialization failed: {ex.Message}");
            }

            _overlayWindow = new OverlayWindow(_appState, _meetingRecorder);
            _trayManager = new SystemTrayManager(_appState);

            _trayManager.OpenSettingsRequested += () => ShowMain();
            _trayManager.OpenRunLogRequested += () => ShowMain(navigateToHistory: true);
            _trayManager.ExitRequested += () => _ = ShutdownAsync();

            if (!startMinimized)
            {
                ShowMain();
                if (_startupPage != null) _mainWindow?.ShowPage(_startupPage);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WinFlow] Initialization failed: {ex}");
            System.Windows.MessageBox.Show(
                $"WinFlow failed to initialize:\n{ex.Message}",
                "WinFlow",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            await ShutdownAsync();
        }
    }

    private void ShowMain(bool navigateToHistory = false)
    {
        if (_appState == null || _isShuttingDown) return;

        if (_mainWindow == null)
        {
            _mainWindow = new MainWindow(_appState, _httpClient!, _meetingRecorder!, _notesService!);
            _mainWindow.Closed += (_, _) => _mainWindow = null;
        }

        if (navigateToHistory)
        {
            _mainWindow.NavigateToHistory();
        }

        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }
        _mainWindow.Activate();
        _overlayWindow?.RecoverOverlay(recreate: false);
    }

    /// <summary>
    /// The single exit path: cancel the pipeline, unhook the keyboard, dispose everything,
    /// then shut the dispatcher down. Tray Exit and fatal init errors both land here.
    /// </summary>
    public async Task ShutdownAsync()
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;

        try
        {
            if (_appState != null)
            {
                await _appState.WaitForIdleAsync(1500);
            }

            _mainWindow?.CloseForShutdown();
            _overlayWindow?.CloseForShutdown();
            _trayManager?.Dispose();
            _meetingRecorder?.Dispose();
            _appState?.Dispose();
            _httpClient?.Dispose();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WinFlow] Shutdown cleanup error: {ex.Message}");
        }
        finally
        {
            DisposeActivationListener();
            if (_ownsMutex)
            {
                try { _mutex?.ReleaseMutex(); } catch (ApplicationException) { }
                _ownsMutex = false;
            }
            _mutex?.Dispose();
            _mutex = null;
            Shutdown();
        }
    }

    private void DisposeActivationListener()
    {
        _showMainRegistration?.Unregister(null);
        _showMainRegistration = null;
        _showMainEvent?.Dispose();
        _showMainEvent = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DisposeActivationListener();
        if (_ownsMutex)
        {
            try { _mutex?.ReleaseMutex(); } catch (ApplicationException) { }
            _ownsMutex = false;
        }
        _mutex?.Dispose();
        _mutex = null;
        _clipboardOwner?.Dispose();
        base.OnExit(e);
    }
}
