using System.Diagnostics;
using WinFlow.Core.Audio;
using WinFlow.Core.Context;
using WinFlow.Core.Keyboard;
using WinFlow.Core.Models;
using WinFlow.Core.Services;
using WinFlow.Core.TextInsertion;

namespace WinFlow.Core.Pipeline;

public class AppState : IDisposable
{
    private readonly IAudioRecorder _audioRecorder;
    private readonly IKeyboardHook _keyboardHook;
    private readonly IContextService _contextService;
    private readonly ITranscriptionService _transcriptionService;
    private readonly IContextVisionService _contextVisionService;
    private readonly IPostProcessingService _postProcessingService;
    private readonly ITextInjector _textInjector;
    private readonly ISettingsService _settingsService;
    private readonly SettingsProvider _settingsProvider;
    private readonly IHistoryStore? _historyStore;
    private readonly PendingAudioStore _pendingAudio;

    private readonly List<PipelineHistoryItem> _history = new();
    private readonly object _historyLock = new();

    /// <summary>
    /// Serializes all state transitions. Keyboard actions arrive on thread-pool threads
    /// and the pipeline continuation runs concurrently; every read/write of the fields
    /// below happens under this gate so phases can never interleave.
    /// </summary>
    private readonly object _stateLock = new();

    private PipelinePhase _phase = PipelinePhase.Idle;
    private long _recordingStartTimestamp;

    /// <summary>
    /// Holds shorter than this are treated as accidental taps: the audio is
    /// discarded without transcription. Whisper hallucinates phrases like
    /// "Thank you" on near-silence, so a stray tap must never reach the model.
    /// Internal setter exists for tests.
    /// </summary>
    internal TimeSpan MinimumDictationDuration { get; set; } = TimeSpan.FromSeconds(1);
    private float _audioLevel;
    private int _runGeneration;
    private Guid _runId;
    public bool CheckCleanupKey { get; private set; }
    public bool UsedRawTranscript { get; private set; }
    private Task<AppContextSnapshot>? _contextSnapshotTask;
    private AppWriting _recordingWriting = new();
    // Used only by the local rule preview. Never serialize an unlisted process name.
    private volatile string? _lastWritingProcess;
    public string? LastWritingProcess => Settings.Writing.AdaptStyle ? _lastWritingProcess : null;
    private Task<string>? _contextVisionTask;
    private CancellationTokenSource? _currentCts;
    private TaskCompletionSource? _idleTcs;

    /// <summary>
    /// The live settings instance. Services share this through <see cref="SettingsProvider"/>
    /// so saved changes take effect on the next pipeline run without a restart.
    /// </summary>
    public AppSettings Settings => _settingsProvider.Current;

    public ISettingsProvider SettingsProvider => _settingsProvider;

    public PipelinePhase Phase
    {
        get { lock (_stateLock) return _phase; }
        private set
        {
            bool changed = false;
            lock (_stateLock)
            {
                if (_phase != value)
                {
                    _phase = value;
                    changed = true;
                    if (_phase == PipelinePhase.Idle)
                    {
                        _idleTcs?.TrySetResult();
                    }
                }
            }
            // Events fire outside the lock; subscribers marshal to their own threads.
            if (changed)
            {
                PhaseChanged?.Invoke(value);
            }
        }
    }

    public float AudioLevel
    {
        get => _audioLevel;
        private set
        {
            _audioLevel = value;
            AudioLevelChanged?.Invoke(_audioLevel);
        }
    }

    public IReadOnlyList<PipelineHistoryItem> History
    {
        get
        {
            lock (_historyLock) return _history.ToList();
        }
    }

    public event Action<PipelinePhase>? PhaseChanged;
    public event Action<float>? AudioLevelChanged;
    public event Action<PipelineHistoryItem>? RunCompleted;
    /// <summary>A run failed but its text/audio was kept in history; the UI should refresh.</summary>
    public event Action<PipelineHistoryItem>? RunFailed;
    public event Action<string>? ErrorOccurred;
    public event Action<PipelineNotice>? NoticeRaised;

    public AppState(
        IAudioRecorder audioRecorder,
        IKeyboardHook keyboardHook,
        IContextService contextService,
        ITranscriptionService transcriptionService,
        IContextVisionService contextVisionService,
        IPostProcessingService postProcessingService,
        ITextInjector textInjector,
        ISettingsService settingsService,
        SettingsProvider? settingsProvider = null,
        IHistoryStore? historyStore = null,
        PendingAudioStore? pendingAudioStore = null)
    {
        _audioRecorder = audioRecorder;
        _keyboardHook = keyboardHook;
        _contextService = contextService;
        _transcriptionService = transcriptionService;
        _contextVisionService = contextVisionService;
        _postProcessingService = postProcessingService;
        _textInjector = textInjector;
        _settingsService = settingsService;
        _settingsProvider = settingsProvider ?? new SettingsProvider();
        _historyStore = historyStore;
        _pendingAudio = pendingAudioStore ?? new PendingAudioStore();
    }

    /// <summary>Persistent local history + lifetime stats (null in unit tests).</summary>
    public IHistoryStore? HistoryStore => _historyStore;

    public async Task InitializeAsync()
    {
        _settingsProvider.Current = await _settingsService.LoadSettingsAsync();
        // Keep failed recordings for a week so a manual retry stays possible,
        // then let them go so %TEMP% cannot grow without bound.
        _pendingAudio.CleanupOlderThan(TimeSpan.FromDays(7));
        if (_historyStore != null)
        {
            await _historyStore.LoadAsync();
            try
            {
                await _historyStore.ConfigureReportsAsync(Settings.KeepDailyReports);
                await _historyStore.ApplyRetentionAsync(Settings.HistoryRetentionDays);
            }
            catch (System.IO.IOException) { /* Retry retention on the next launch. */ }
            catch (UnauthorizedAccessException) { /* Read-only profile. */ }
            lock (_historyLock)
            {
                _history.Clear();
                _history.AddRange(_historyStore.Recent.Take(20));
            }
        }

        _audioRecorder.AudioLevelUpdated += level => AudioLevel = level;
        _keyboardHook.ActionTriggered += OnKeyboardAction;
        ApplyShortcutSettings();
        _keyboardHook.Start();
    }

    /// <summary>Pushes the current shortcut settings into the keyboard hook.</summary>
    public void ApplyShortcutSettings()
    {
        _keyboardHook.UpdateSettings(Settings.DoubleTapLockEnabled, Settings.PauseInFullscreenGames);
    }

    private void OnKeyboardAction(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.HoldStarted:
            case ShortcutAction.ToggleLocked:
                StartDictation(action == ShortcutAction.ToggleLocked);
                break;

            case ShortcutAction.HoldReleased:
            case ShortcutAction.ToggleStopped:
                StopDictation();
                break;

            case ShortcutAction.EscapePressed:
                CancelDictation();
                break;
        }
    }

    public bool IsHandsFreeRecording { get; private set; }

    private void StartDictation(bool handsFree)
    {
        CancellationToken ct;
        lock (_stateLock)
        {
            if (_phase != PipelinePhase.Idle) return;

            _runGeneration++;
            _idleTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _currentCts?.Cancel();
            _currentCts?.Dispose();
            _currentCts = new CancellationTokenSource();
            ct = _currentCts.Token;
            _runId = Guid.NewGuid();
            CheckCleanupKey = false;
            UsedRawTranscript = false;
            IsHandsFreeRecording = handsFree;
            _phase = PipelinePhase.Recording;
            _recordingWriting = Settings.Writing;
            _lastWritingProcess = null;
            _recordingStartTimestamp = Stopwatch.GetTimestamp();
        }
        PhaseChanged?.Invoke(PipelinePhase.Recording);

        try
        {
            _audioRecorder.StartRecording(Settings.SelectedMicrophoneId);

            // Concurrent Stage 1: snapshot first (fast, local), then vision synthesis (slow,
            // network). The snapshot task is kept separate so Stop can await just the
            // snapshot without waiting on the vision LLM.
            var snapshotTask = _contextService.CaptureContextSnapshotAsync(
                Settings.ContextCaptureEnabled && (!Settings.Local.Enabled || !string.IsNullOrWhiteSpace(Settings.Local.VisionModel)),
                Settings.ContextScreenshotMaxDimension);

            lock (_stateLock)
            {
                _contextSnapshotTask = snapshotTask;
                _contextVisionTask = Settings.ContextCaptureEnabled ? ContinueWithVision(snapshotTask, ct, _runId) : Task.FromResult(string.Empty);
            }
        }
        catch (Exception ex)
        {
            HandleError($"Failed to start recording: {ex.Message}");
        }
    }

    private async Task<string> ContinueWithVision(Task<AppContextSnapshot> snapshotTask, CancellationToken ct, Guid runId)
    {
        PipelineLog.Run.Value = runId;
        try
        {
            var snapshot = await snapshotTask;
            if (ct.IsCancellationRequested || !Settings.ContextCaptureEnabled) return string.Empty;
            if (string.IsNullOrEmpty(snapshot.ScreenshotBase64Jpeg))
            {
                PipelineLog.Write("vision", Settings.Local.Enabled && string.IsNullOrWhiteSpace(Settings.Local.VisionModel)
                    ? "no-local-model" : AppWriting.IsExcluded(snapshot.ProcessName, Settings.ScreenExclusions) ? "excluded" : "no-capture");
                return string.Empty;
            }

            return await _contextVisionService.SynthesizeContextAsync(
                snapshot.ScreenshotBase64Jpeg,
                snapshot.ProcessName,
                snapshot.WindowTitle,
                ct);
        }
        catch
        {
            return string.Empty;
        }
    }

    private void StopDictation()
    {
        // Accidental tap: discard silently, exactly like Escape.
        if (Stopwatch.GetElapsedTime(_recordingStartTimestamp) < MinimumDictationDuration)
        {
            CancelDictation();
            return;
        }

        CancellationToken ct;
        AppWriting writing;
        Task<AppContextSnapshot>? snapshotTask;
        Task<string>? visionTask;
        int generation;
        Guid runId;

        lock (_stateLock)
        {
            if (_phase != PipelinePhase.Recording) return;
            _phase = PipelinePhase.Transcribing;
            ct = _currentCts?.Token ?? CancellationToken.None;
            writing = _recordingWriting;
            snapshotTask = _contextSnapshotTask;
            runId = _runId;
            visionTask = _contextVisionTask;
            generation = _runGeneration;
        }
        var speechSeconds = Stopwatch.GetElapsedTime(_recordingStartTimestamp).TotalSeconds;
        PhaseChanged?.Invoke(PipelinePhase.Transcribing);

        _ = Task.Run(async () =>
        {
            PipelineLog.Run.Value = runId;
            if (!Settings.ContextCaptureEnabled) PipelineLog.Write("vision", "disabled");
            var sw = Stopwatch.StartNew();
            string rawTranscript = string.Empty;
            string cleanedText = string.Empty;
            string contextSummary = string.Empty;
            AppContextSnapshot? snapshot = null;
            string? audioPath = null;
            bool keepAudio = false;
            var transcriptionTimer = new Stopwatch();
            var cleanupTimer = new Stopwatch();
            bool needsPolish = false;
            bool checkKey = false;
            var metrics = new CleanupMetrics { SpeechSeconds = speechSeconds };
            var mode = "Default";
            var outcome = "TranscriptionFailed";

            void Record(PipelineHistoryItem item)
            {
                item.Id = runId;
                item.NeedsPolish = needsPolish;
                item.DurationSeconds = speechSeconds;
                item.LatencyMs = sw.ElapsedMilliseconds;
                var process = snapshot?.ProcessName ??
                    (snapshotTask?.IsCompletedSuccessfully == true ? snapshotTask.Result.ProcessName : null);
                if (writing.AdaptStyle && Settings.Writing.AdaptStyle &&
                    !AppWriting.IsExcluded(process, Settings.ScreenExclusions))
                    _lastWritingProcess = process;
                if (writing.SaveUsage && Settings.Writing.SaveUsage &&
                    writing.Resolve(process, Settings.ScreenExclusions).App is { } app)
                {
                    item.Usage = new DictationUsage
                    {
                        App = app, Mode = mode, Outcome = outcome, Local = Settings.Local.Enabled,
                        Words = outcome == "Completed" ? LocalHistoryStore.CountWords(item.DisplayText) : 0,
                        TranscriptionMs = transcriptionTimer.ElapsedMilliseconds,
                        CleanupMs = cleanupTimer.ElapsedTicks > 0 ? cleanupTimer.ElapsedMilliseconds : null,
                        CleanupModel = metrics.Model, PromptTokens = metrics.PromptTokens,
                        CompletionTokens = metrics.CompletionTokens
                    };
                }
                AddHistory(item);
            }

            try
            {
                var wav = await _audioRecorder.StopRecordingAsync();
                if (wav == null || wav.Length <= 44 || ct.IsCancellationRequested)
                {
                    return;
                }

                // Persist before any network call: a server failure must never
                // eat the recording. Deleted below once the run fully succeeds.
                audioPath = _pendingAudio.Save(wav);

                // Audio Transcription (retries transient server failures internally)
                transcriptionTimer.Start();
                try { rawTranscript = await _transcriptionService.TranscribeAsync(wav, Settings.TranscriptionLanguage, ct); }
                finally { transcriptionTimer.Stop(); }
                if (ct.IsCancellationRequested)
                {
                    return;
                }
                if (string.IsNullOrWhiteSpace(rawTranscript))
                {
                    // Empty can mean silence, but also a missing key or a bad
                    // response. Keep the audio and leave a retryable trace.
                    keepAudio = true;
                    Record(new PipelineHistoryItem
                    {
                        ErrorMessage = "No transcript came back — check your API key in Settings, then retry.",
                        AudioFilePath = audioPath
                    });
                    var missingKey = !Settings.Local.Enabled && string.IsNullOrWhiteSpace(Settings.TranscriptionApiKey) && string.IsNullOrWhiteSpace(Settings.GroqApiKey);
                    HandleError((missingKey ? "Add a transcription API key in Settings." : "No transcript came back.") +
                        (audioPath != null ? " Recording saved in History for retry." : " Recording could not be saved."), generation);
                    return;
                }

                // Await the local context snapshot (bounded) so Edit Mode selection and
                // elevation info are deterministic, without waiting on the vision LLM.
                if (snapshotTask != null)
                {
                    var done = await Task.WhenAny(snapshotTask, Task.Delay(500, CancellationToken.None));
                    if (done == snapshotTask)
                    {
                        snapshot = await snapshotTask;
                    }
                }
                var selectedText = Settings.ContextCaptureEnabled ? snapshot?.SelectedText : null;

                if (snapshot?.IsElevated == true)
                {
                    NoticeRaised?.Invoke(PipelineNotice.TargetElevated);
                }

                outcome = "CleanupFailed";
                var style = Settings.Writing.AdaptStyle && string.IsNullOrWhiteSpace(selectedText)
                    ? writing.Resolve(snapshot?.ProcessName, Settings.ScreenExclusions).Style : WritingStyle.Default;
                mode = string.IsNullOrWhiteSpace(selectedText) ? style.ToString() : "Edit";
                bool pressEnterAfter = Settings.PressEnterAfterDictation;

                // Check Voice Macros (local bypass)
                var macroPayload = VoiceMacroMatcher.Match(rawTranscript, Settings.VoiceMacros);
                if (macroPayload != null)
                {
                    mode = "Snippet";
                    cleanedText = macroPayload;
                }
                else
                {
                    // Await concurrent vision synthesis with 2000ms timeout
                    if (visionTask != null)
                    {
                        var completed = await Task.WhenAny(visionTask, Task.Delay(2000, CancellationToken.None));
                        if (completed == visionTask)
                        {
                            contextSummary = await visionTask;
                        }
                        else PipelineLog.Write("vision", "wait-timeout");
                    }

                    if (!Settings.ContextCaptureEnabled)
                    {
                        contextSummary = string.Empty;
                        selectedText = null;
                    }

                    // Check for "press enter" voice command
                    if (rawTranscript.EndsWith("press enter", StringComparison.OrdinalIgnoreCase) ||
                        rawTranscript.EndsWith("回车", StringComparison.OrdinalIgnoreCase))
                    {
                        pressEnterAfter = true;
                    }

                    ct.ThrowIfCancellationRequested();
                    Phase = PipelinePhase.Polishing;
                    cleanupTimer.Start();
                    try
                    {
                        if (!Settings.Local.Enabled && string.IsNullOrWhiteSpace(Settings.GroqApiKey))
                            throw new InvalidOperationException("Missing cleanup key.");
                        cleanedText = await _postProcessingService.CleanupTranscriptAsync(
                            rawTranscript, contextSummary, Settings.CustomVocabulary, selectedText,
                            ct, style, metrics);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        checkKey = !Settings.Local.Enabled && (string.IsNullOrWhiteSpace(Settings.GroqApiKey) ||
                            ex is System.Net.Http.HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden });
                        PipelineLog.Write("cleanup-final", checkKey ? "check-key" : PipelineLog.Failure(ex));
                    }
                    finally { cleanupTimer.Stop(); }

                    ct.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(cleanedText) && !metrics.Filtered)
                    {
                        needsPolish = true;
                        if (!string.IsNullOrWhiteSpace(selectedText))
                        {
                            PipelineLog.Write("fallback", "selection-protected");
                            Record(new PipelineHistoryItem
                            {
                                RawTranscript = rawTranscript, SelectedText = selectedText, IsCommandMode = true,
                                ErrorMessage = Settings.ChineseInterface ? "润色失败，选区未修改。" : "Cleanup failed. Selection unchanged."
                            });
                            HandleError(Settings.ChineseInterface ? "选区未修改，请在历史记录重试。" : "Selection unchanged. Retry in History.", generation);
                            return;
                        }
                        cleanedText = rawTranscript;
                        pressEnterAfter = false;
                        PipelineLog.Write("fallback", "raw");
                    }
                }

                if (ct.IsCancellationRequested)
                {
                    return;
                }
                if (string.IsNullOrWhiteSpace(cleanedText))
                {
                    keepAudio = true;
                    Record(new PipelineHistoryItem
                    {
                        RawTranscript = rawTranscript,
                        ErrorMessage = "Cleanup returned no text — retry from here.",
                        AudioFilePath = audioPath
                    });
                    HandleError("Cleanup returned no text — your recording is saved in History for retry.", generation);
                    return;
                }

                // Text Injection
                outcome = "PasteFailed";
                Phase = PipelinePhase.Inserting;
                bool injected = await _textInjector.InjectTextAsync(cleanedText, pressEnterAfter, target: snapshot?.Hwnd ?? IntPtr.Zero, ct: ct);
                ct.ThrowIfCancellationRequested();
                PipelineLog.Write("paste", injected ? "sent" : "failed");
                if (!injected)
                {
                    Record(new PipelineHistoryItem
                    {
                        RawTranscript = rawTranscript,
                        CleanedText = cleanedText,
                        SelectedText = selectedText,
                        ContextSummary = contextSummary,
                        ErrorMessage = "Couldn't paste — copy the text from here."
                    });
                    HandleError("Couldn't paste — your words are safe in the run log.", generation);
                    return;
                }

                sw.Stop();

                var historyItem = new PipelineHistoryItem
                {
                    RawTranscript = rawTranscript,
                    CleanedText = cleanedText,
                    SelectedText = selectedText,
                    ContextSummary = contextSummary,
                    IsCommandMode = !string.IsNullOrWhiteSpace(selectedText)
                };

                outcome = "Completed";
                Record(historyItem);
                RunCompleted?.Invoke(historyItem);

                CheckCleanupKey = checkKey;
                UsedRawTranscript = needsPolish;
                Phase = PipelinePhase.Feedback;
                await Task.Delay(300);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // User pressed Escape or a new run superseded this one; not an error.
            }
            catch (Exception ex)
            {
                // Automatic retries are exhausted. Keep the audio on disk and leave
                // a history entry so the user can retry manually instead of re-speaking.
                keepAudio = true;
                Record(new PipelineHistoryItem
                {
                    RawTranscript = rawTranscript,
                    CleanedText = cleanedText,
                    ErrorMessage = ex.Message,
                    AudioFilePath = audioPath
                });
                HandleError(audioPath != null
                    ? $"{ex.Message} Recording saved in History for retry."
                    : $"Pipeline error: {ex.Message}", generation);
            }
            finally
            {
                if (!keepAudio)
                {
                    _pendingAudio.Delete(audioPath);
                }
                lock (_stateLock)
                {
                    // Only the newest run may return the pipeline to Idle; a superseded
                    // run must not yank a fresh recording back to Idle.
                    if (_runGeneration == generation && _phase != PipelinePhase.Error)
                    {
                        _phase = PipelinePhase.Idle;
                        _idleTcs?.TrySetResult();
                    }
                }
                if (Phase == PipelinePhase.Idle)
                {
                    PhaseChanged?.Invoke(PipelinePhase.Idle);
                }
            }
        });
    }

    private void CancelDictation()
    {
        lock (_stateLock)
        {
            _runGeneration++; // invalidate any in-flight run's finally block
            _currentCts?.Cancel();
            _contextSnapshotTask = null;
            _contextVisionTask = null;
            _phase = PipelinePhase.Idle;
            _idleTcs?.TrySetResult();
        }
        _ = Task.Run(async () =>
        {
            try { await _audioRecorder.StopRecordingAsync(); }
            catch { /* device may already be gone */ }
        });
        PhaseChanged?.Invoke(PipelinePhase.Idle);
    }

    private void HandleError(string message, int? generation = null)
    {
        int gen;
        lock (_stateLock)
        {
            gen = generation ?? _runGeneration;
            _phase = PipelinePhase.Error;
        }
        ErrorOccurred?.Invoke(message);
        PhaseChanged?.Invoke(PipelinePhase.Error);

        _ = Task.Run(async () =>
        {
            await Task.Delay(1500);
            bool becameIdle = false;
            lock (_stateLock)
            {
                // Reset only if no newer run started and we are still showing this error.
                if (_runGeneration == gen && _phase == PipelinePhase.Error)
                {
                    _phase = PipelinePhase.Idle;
                    _idleTcs?.TrySetResult();
                    becameIdle = true;
                }
            }
            if (becameIdle)
            {
                PhaseChanged?.Invoke(PipelinePhase.Idle);
            }
        });
    }

    private void AddHistory(PipelineHistoryItem item)
    {
        _historyStore?.Append(item);
        lock (_historyLock)
        {
            _history.Insert(0, item);
            if (_history.Count > 20)
            {
                _history.RemoveAt(_history.Count - 1);
            }
        }
        if (!string.IsNullOrEmpty(item.ErrorMessage))
        {
            RunFailed?.Invoke(item);
        }
    }

    /// <summary>
    /// Manually retries a failed dictation from its saved WAV. Never injects into
    /// the foreground app — the focus has long moved on — the recovered text lands
    /// in the history item for copying. Returns true when the text was recovered.
    /// </summary>
    public async Task<bool> RetryHistoryItemAsync(PipelineHistoryItem item, CancellationToken ct = default)
    {
        if (!item.HasError && !item.NeedsPolish) return false;
        PipelineLog.Run.Value = item.Id;
        PipelineLog.Write("manual", item.NeedsPolish ? "polish" : "retry");

        try
        {
            // A failed paste already has the final text; just clear the error.
            if (!item.NeedsPolish && !string.IsNullOrWhiteSpace(item.CleanedText))
            {
                item.ErrorMessage = null;
                _pendingAudio.Delete(item.AudioFilePath);
                item.AudioFilePath = null;
                _historyStore?.Update(item);
                RunCompleted?.Invoke(item);
                return true;
            }
            var raw = item.RawTranscript;
            if (string.IsNullOrWhiteSpace(raw))
            {
                var wav = _pendingAudio.Load(item.AudioFilePath);
                if (wav == null || wav.Length <= 44)
                {
                    // Recording is gone (temp cleaned); nothing left to retry from.
                    return false;
                }
                raw = await _transcriptionService.TranscribeAsync(wav, Settings.TranscriptionLanguage, ct);
            }
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned;
            if (item.IsCommandMode && (!Settings.ContextCaptureEnabled || string.IsNullOrWhiteSpace(item.SelectedText))) return false;
            var macroPayload = item.NeedsPolish ? null : VoiceMacroMatcher.Match(raw, Settings.VoiceMacros);
            if (macroPayload != null)
            {
                cleaned = macroPayload;
            }
            else if (Settings.Local.Enabled || !string.IsNullOrWhiteSpace(Settings.GroqApiKey))
            {
                cleaned = await _postProcessingService.CleanupTranscriptAsync(
                    raw, string.Empty, Settings.CustomVocabulary, item.IsCommandMode ? item.SelectedText : null, ct,
                    Settings.Writing.AdaptStyle && item.Usage is { } usage &&
                    !AppWriting.IsExcluded(usage.App, Settings.ScreenExclusions) &&
                    Enum.TryParse<WritingStyle>(usage.Mode, out var prior) ? prior : WritingStyle.Default,
                    new CleanupMetrics { SpeechSeconds = item.DurationSeconds });
                if (string.IsNullOrWhiteSpace(cleaned)) return false;
            }
            else
            {
                if (item.NeedsPolish) return false;
                cleaned = raw;
            }

            ct.ThrowIfCancellationRequested();
            PipelineLog.Write("manual", "recovered");
            item.NeedsPolish = false;
            item.RawTranscript = raw;
            item.CleanedText = cleaned;
            item.ErrorMessage = null;
            _pendingAudio.Delete(item.AudioFilePath);
            item.AudioFilePath = null;
            _historyStore?.Update(item);
            RunCompleted?.Invoke(item);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            PipelineLog.Write("manual", PipelineLog.Failure(ex));
            // Still failing: keep the error and the audio for the next attempt.
            return false;
        }
    }

    /// <summary>
    /// Persists settings and swaps the live instance atomically so all services
    /// observe the new values on their next request.
    /// </summary>
    public async Task ClearDictationsAsync()
    {
        if (Phase != PipelinePhase.Idle) throw new InvalidOperationException("Finish dictation before clearing history.");
        var cutoff = DateTime.UtcNow;
        _lastWritingProcess = null;
        lock (_historyLock) _history.Clear();
        if (_historyStore != null) await _historyStore.ApplyRetentionAsync(0, clear: true);
        _pendingAudio.ClearDictations(cutoff);
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        var previousRetention = Settings.HistoryRetentionDays;
        await _settingsService.SaveSettingsAsync(settings);
        _settingsProvider.Current = settings;
        if (_historyStore != null) await _historyStore.ConfigureReportsAsync(settings.KeepDailyReports);
        if (!settings.Writing.AdaptStyle || AppWriting.IsExcluded(_lastWritingProcess, settings.ScreenExclusions))
            _lastWritingProcess = null;
        if (_historyStore != null && previousRetention != settings.HistoryRetentionDays && settings.HistoryRetentionDays is 7 or 30 or 90)
        {
            await _historyStore.ApplyRetentionAsync(settings.HistoryRetentionDays);
            var cutoff = DateTime.UtcNow.AddDays(-settings.HistoryRetentionDays);
            lock (_historyLock) _history.RemoveAll(i => i.Timestamp.ToUniversalTime() < cutoff);
        }
    }

    public async Task WaitForIdleAsync(int timeoutMs = 5000)
    {
        Task? idleTask;
        lock (_stateLock)
        {
            if (_phase == PipelinePhase.Idle) return;
            idleTask = _idleTcs?.Task;
        }
        if (idleTask != null)
        {
            await Task.WhenAny(idleTask, Task.Delay(timeoutMs));
        }
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            _runGeneration++;
            _currentCts?.Cancel();
            _currentCts?.Dispose();
            _currentCts = null;
        }
        _keyboardHook.Dispose();
        _audioRecorder.Dispose();
    }
}
