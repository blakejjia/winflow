using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WinFlow.Audio;
using WinFlow.Core.Models;
using WinFlow.Core.Pipeline;
using WinFlow.Core.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace WinFlow.Views;

/// <summary>
/// Main workspace. Closing hides the window until the tray app exits.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly AppState _appState;
    private readonly HttpClient _httpClient;
    private readonly IMeetingRecorder _meetingRecorder;
    private readonly IMeetingNotesService _notesService;

    private readonly ObservableCollection<VoiceMacro> _macroRows = new();
    private readonly ObservableCollection<ChatTurn> _chatTurns = new();
    private INoteChatService? _noteChat;
    private CancellationTokenSource? _askCts;
    private MeetingNote? _selectedNote;
    private SettingsPanel? _settingsPanel;
    private string? _settingsCategory;
    private bool _allowClose;
    private bool _notesBusy;
    private readonly DispatcherTimer _recordClock = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow(AppState appState, HttpClient httpClient,
        IMeetingRecorder meetingRecorder, IMeetingNotesService notesService)
    {
        InitializeComponent();
        _appState = appState;
        ApplyLanguage();
        _httpClient = httpClient;
        _meetingRecorder = meetingRecorder;
        _notesService = notesService;

        if (_appState.Settings.Theme == "System") SystemThemeWatcher.Watch(this);
        WinFlowTheme.Apply();
        Loaded += OnWindowLoaded;

        _appState.PhaseChanged += phase => Dispatcher.BeginInvoke(() => UpdateHomePhase(phase));
        _meterTimer.Tick += (_, _) => InputMeter.Value = _appState.AudioLevel;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsLoaded) return;
            if (IsVisible)
            {
                if (PageHome.Visibility == Visibility.Visible) RefreshHome();
                if (PageHistory.Visibility == Visibility.Visible) RefreshHistory();
            }
            else _meterTimer.Stop();
        };
        _appState.RunCompleted += OnRunCompleted;
        _appState.RunFailed += OnRunCompleted;
        _notesService.NotesChanged += () => Dispatcher.BeginInvoke(RefreshNotesList);
        _recordClock.Tick += (_, _) =>
        {
            var e = _meetingRecorder.Elapsed;
            SetRecordStatus($"Recording {(int)e.TotalMinutes}:{e.Seconds:D2}");
        };
    }

    /// <summary>Slim status line under the Start button; empty text hides it.</summary>
    private void SetRecordStatus(string text)
    {
        RecordStatusText.Text = text;
        RecordStatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public void CloseForShutdown()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        RefreshHome();
        if (PageHistory.IsVisible) RefreshHistory();
        _historySearch.Tick += (_, _) => ResetHistory();
        LoadEditableContent();
        await _notesService.LoadAsync();
        RefreshNotesList();
    }

    // ---------- navigation ----------

    private FrameworkElement[] Pages => new FrameworkElement[]
    {
        PageHome, PageHistory, PageNotes, PagePersonalization, PageInsights, PageSettings
    };

    private NavigationViewItem[] NavItems => new[] { NavHome, NavHistory, NavNotes, NavPersonalization, NavInsights, NavSettings };

    private void NavItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is NavigationViewItem item && item.Tag is string tag)
        {
            ShowPage(tag);
        }
    }

    public void ShowPage(string tag)
    {
        if (tag is "Snippets" or "Words") tag = "Personalization";
        if (tag == "History" && PageHistory.Visibility != Visibility.Visible)
        {
            HistoryQuery.Clear();
            HistoryFilter.SelectedIndex = 0;
            HistoryScope.SelectedIndex = 0;
        }
        _meterTimer.Stop();
        foreach (var page in Pages)
        {
            page.Visibility = page.Name == $"Page{tag}" ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var item in NavItems)
        {
            item.IsActive = Equals(item.Tag, tag);
        }
        if (tag != "Settings") AnimatePageIn(Pages.First(p => p.Name == $"Page{tag}"));

        bool editable = tag == "Personalization"
            || (tag == "Settings" && _settingsCategory != null);
        SaveButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        SaveFooter.Visibility = SaveButton.Visibility;
        SaveHintText.Text = editable ? T("Changes apply after saving.", "保存后生效。") : "";

        switch (tag)
        {
            case "Home": RefreshHome(); break;
            case "History": ResetHistory(); break;
            case "Notes": RefreshNotesList(); break;
            case "Insights": RefreshInsights(); break;
            case "Settings": ShowSettingsHome(); break;
        }
    }

    public void NavigateToHistory() => ShowPage("History");

    private static void AnimatePageIn(FrameworkElement page)
    {
        if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast)
        {
            page.BeginAnimation(OpacityProperty, null);
            return;
        }

        page.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(
            0.78, 1, TimeSpan.FromMilliseconds(140))
        {
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop
        });
    }

    // ---------- home & history ----------

    private void OnRunCompleted(PipelineHistoryItem item)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (PageHome.IsVisible) RefreshHome();
            RefreshHistory();
            _settingsPanel?.RefreshAppUsage();
            if (PageInsights.IsVisible) RefreshInsights();
        });
    }

    private string CategoryName(string tag) => tag switch
    {
        "General" => T("General", "常规"),
        "System" => T("System", "系统"),
        "Ai" => T("AI & models", "AI 与模型"),
        "Writing" => T("App writing", "应用写作"),
        "Privacy" => T("Privacy", "隐私"),
        _ => tag
    };

    private void ApplyLanguage()
    {
        UiStrings.Apply(_appState.Settings.ChineseInterface);
        if (SaveFooter.Visibility == Visibility.Visible) SaveHintText.Text = T("Changes apply after saving.", "保存后生效。");
        if (_settingsCategory != null)
        {
            SettingsTitleCurrent.Text = CategoryName(_settingsCategory);
        }
    }

    private void RefreshHome()
    {
        var hour = DateTime.Now.Hour;
        GreetingText.Text = hour switch
        {
            < 5 => T("Still up.", "夜深了。"),
            < 12 => T("Good morning.", "早上好。"),
            < 18 => T("Good afternoon.", "下午好。"),
            _ => T("Good evening.", "晚上好。")
        };

        var store = _appState.HistoryStore;
        var recent = store?.Recent ?? _appState.History;
        var today = recent.Where(h => h.Timestamp.ToLocalTime().Date == DateTime.Today).ToList();
        UpdateHomePhase(_appState.Phase);
        HandsFreeTip.Visibility = _appState.Settings.DoubleTapLockEnabled ? Visibility.Visible : Visibility.Collapsed;
        TodayList.ItemsSource = recent.Take(5);
        TodayEmpty.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var stats = store?.Stats;
        var daily = stats == null ? today.Where(h => !h.HasError).Sum(h => LocalHistoryStore.CountWords(h.DisplayText))
            : stats.LastUsageDate == DateTime.Today ? stats.DailyWords : 0;
        StatWords.Text = daily.ToString("N0");
        SpeedLabel.Text = stats?.UsesCharacters == true ? T("Characters per minute", "每分钟字数") : T("Words per minute", "每分钟词数");
        StatWpm.Text = stats is { WordsPerMinute: > 0 } ? stats.WordsPerMinute.ToString() : "—";
        var minutes = stats?.EstimatedMinutesSaved ?? 0;
        SpeedStat.Visibility = stats is { WordsPerMinute: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        SavedStat.Visibility = minutes >= 0.5 ? Visibility.Visible : Visibility.Collapsed;
        StatSaved.Text = minutes < 60 ? $"{minutes:0} {T("min", "分钟")}" : $"{minutes / 60:0.#} {T("hr", "小时")}";
        StatWords.ToolTip = T($"{stats?.TotalWords ?? 0:N0} lifetime · {stats?.CurrentStreak ?? 0} day streak",
            $"累计 {stats?.TotalWords ?? 0:N0} 字词 · 已连续使用 {stats?.CurrentStreak ?? 0} 天");
    }

    private readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(66) };

    private void UpdateHomePhase(PipelinePhase phase)
    {
        var recording = phase == PipelinePhase.Recording;
        _meterTimer.IsEnabled = recording && IsVisible && PageHome.IsVisible;
        InputMeter.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        var configured = _appState.Settings.Local.Enabled ? _appState.Settings.Local.Valid() : !string.IsNullOrWhiteSpace(_appState.Settings.GroqApiKey);
        PrivacyHint.Visibility = configured ? Visibility.Collapsed : Visibility.Visible;
        HomeStatus.Content = configured ? T("Microphone settings", "麦克风设置") : T("Set up AI  →", "配置 AI →");
        HomeAction.Text = phase switch
        {
            PipelinePhase.Recording => T("Listening…", "正在听写…"),
            PipelinePhase.Transcribing => T("Transcribing…", "正在转写…"),
            PipelinePhase.Polishing => T("Polishing text…", "正在润色…"),
            PipelinePhase.Inserting => T("Pasting…", "正在粘贴…"),
            PipelinePhase.Feedback => T("Dictation complete", "听写完成"),
            PipelinePhase.Error => T("Check History for details", "请查看历史记录"),
            _ => configured ? T("Hold CapsLock to dictate", "按住 CapsLock 开始听写") : T("Add an API key to start dictating", "请先配置 AI 服务")
        };
    }

    private void HomeStatus_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("Settings");
        OpenSettingsCategory(!_appState.Settings.Local.Enabled && string.IsNullOrWhiteSpace(_appState.Settings.GroqApiKey) ? "Ai" : "General");
    }

    private void ViewHistory_Click(object sender, RoutedEventArgs e)
    {
        NavigateToHistory();
    }

    private const int PageSize = 40;
    private int _historyLimit = PageSize;
    private ObservableCollection<PipelineHistoryItem> _historyRows = new();
    private List<PipelineHistoryItem> _matches = new();
    private readonly DispatcherTimer _historySearch = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private void ResetHistory()
    {
        _historyLimit = PageSize;
        RefreshHistory();
        if (HistoryList.Items.Count > 0) HistoryList.ScrollIntoView(HistoryList.Items[0]);
    }

    private void MoreHistory_Click(object sender, RoutedEventArgs e)
    {
        _historyLimit += PageSize;
        AppendHistoryPage();
    }

    private void AppendHistoryPage()
    {
        while (_historyRows.Count < Math.Min(_historyLimit, _matches.Count))
            _historyRows.Add(_matches[_historyRows.Count]);
        MoreHistory.Visibility = _matches.Count > _historyRows.Count ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HistoryFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && PageHistory.IsVisible) ResetHistory();
    }

    private void HistoryQuery_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded || !PageHistory.IsVisible) return;
        _historySearch.Stop();
        _historySearch.Start();
    }

    private void RefreshHistory()
    {
        _historySearch.Stop();
        if (!PageHistory.IsVisible) return;
        var cutoff = HistoryScope.SelectedIndex == 0 ? DateTime.Today.AddDays(-4) : DateTime.MinValue;
        var items = _appState.HistoryStore?.Recent ?? _appState.History;
        var query = HistoryQuery.Text.Trim();
        _matches = items.Where(i => i.LocalTime >= cutoff && i.Matches(query) && HistoryFilter.SelectedIndex switch
        {
            1 => !i.HasError,
            2 => i.HasError,
            _ => true
        }).ToList();
        _historyRows = new ObservableCollection<PipelineHistoryItem>(_matches.Take(_historyLimit));
        var view = new System.Windows.Data.ListCollectionView(_historyRows);
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription("LocalTime.Date"));
        HistoryList.ItemsSource = view;
        MoreHistory.Visibility = _matches.Count > _historyRows.Count ? Visibility.Visible : Visibility.Collapsed;
        HistoryEmpty.Visibility = _matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryEmptyTitle.Text = items.Count == 0 ? T("Nothing here yet.", "暂无记录") : T("No matching dictations", "未找到相关听写");
        HistoryEmptyHint.Text = items.Count == 0 ? T("Hold CapsLock to dictate.", "按住 CapsLock 开始听写。") : T("Try a different search or status.", "请尝试其他搜索词或筛选条件。");
    }

    private async void CopyHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is PipelineHistoryItem item)
        {
            if (!TrySetClipboard(item.DisplayText)) return;
            if (sender is not Wpf.Ui.Controls.Button { Content: SymbolIcon icon } button) return;
            icon.Symbol = SymbolRegular.Checkmark24;
            await Task.Delay(1100);
            if (ReferenceEquals(button.Tag, item)) icon.Symbol = SymbolRegular.Copy24;
        }
    }

    private async void RetryHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PipelineHistoryItem item) return;
        if (sender is UIElement btn) btn.IsEnabled = false;
        try
        {
            var polish = item.NeedsPolish;
            var ok = await _appState.RetryHistoryItemAsync(item);
            RefreshHistory();
            RefreshHome();
            if (polish)
            {
                if (ok) ShowSnackbar(T("Polished", "已润色"), T("Copy the result from History.", "可从历史记录复制结果。"), ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
                else ShowSnackbar(T("Cleanup unavailable", "暂时无法润色"), T("The original is still saved.", "已保留原文。"), ControlAppearance.Danger, SymbolRegular.DismissCircle24);
            }
            else if (ok)
            {
                ShowSnackbar("Recovered", "Your words are back — copy them from History.", ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
            }
            else
            {
                ShowSnackbar("Still failing", "The server didn't respond. The recording is still saved — try again later.", ControlAppearance.Danger, SymbolRegular.DismissCircle24);
            }
        }
        finally
        {
            if (sender is UIElement b) b.IsEnabled = true;
        }
    }

    private bool TrySetClipboard(string text)
    {
        try
        {
            System.Windows.Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowSnackbar(T("Copy failed", "复制失败"), T("Clipboard busy. Try again.", "剪贴板被占用，请重试。"),
                ControlAppearance.Caution, SymbolRegular.DismissCircle24);
            return false;
        }
    }

    private void CopyButton_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button { Content: SymbolIcon icon }) icon.Symbol = SymbolRegular.Copy24;
    }

    // ---------- personalization ----------

    private void WritingPreferences_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("Settings");
        OpenSettingsCategory("Writing");
    }

    private void LoadEditableContent()
    {
        var s = _appState.Settings;
        _macroRows.Clear();
        foreach (var m in s.VoiceMacros)
        {
            _macroRows.Add(new VoiceMacro { Id = m.Id, Command = m.Command, Payload = m.Payload });
        }
        MacrosList.ItemsSource = _macroRows;
        SnippetsEmpty.Visibility = _macroRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        VocabularyBox.Text = s.CustomVocabulary;
    }

    private void AddMacro_Click(object sender, RoutedEventArgs e)
    {
        _macroRows.Add(new VoiceMacro());
        SnippetsEmpty.Visibility = Visibility.Collapsed;
    }

    private void DeleteMacro_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is VoiceMacro macro)
        {
            _macroRows.Remove(macro);
            SnippetsEmpty.Visibility = _macroRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        // A drilled-in settings pane owns saving while it is on screen.
        if (_settingsCategory != null && _settingsPanel != null
            && PageSettings.Visibility == Visibility.Visible)
        {
            await _settingsPanel.SaveAsync();
            return;
        }

        var s = _appState.Settings;
        s.CustomVocabulary = VocabularyBox.Text.Trim();
        s.VoiceMacros = _macroRows
            .Where(m => !string.IsNullOrWhiteSpace(m.Command))
            .Select(m => new VoiceMacro { Id = m.Id, Command = m.Command.Trim(), Payload = m.Payload })
            .ToList();

        await _appState.SaveSettingsAsync(s);
        _appState.ApplyShortcutSettings();
        ShowSnackbar(T("Saved", "已保存"), T("Your dictionary and voice shortcuts apply from the next dictation.", "个人词典和语音快捷短语将在下次听写时生效。"), ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
    }

    // ---------- notes ----------

    private async void RecordToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_notesBusy) return;

        if (!_meetingRecorder.IsRecording)
        {
            try
            {
                _meetingRecorder.Start(_appState.Settings.SelectedMicrophoneId);
                RecordButton.Content = T("Stop", "停止");
                RecordButton.Appearance = ControlAppearance.Danger;
                SetRecordStatus("Recording 0:00");
                _recordClock.Start();
            }
            catch (Exception ex)
            {
                ShowSnackbar("Couldn't start recording", ex.Message, ControlAppearance.Danger, SymbolRegular.DismissCircle24);
            }
            return;
        }

        // Stop and process.
        _notesBusy = true;
        _recordClock.Stop();
        RecordButton.IsEnabled = false;
        RecordButton.Content = T("Working…", "处理中…");
        SetRecordStatus("Transcribing and writing minutes");

        try
        {
            var audio = await _meetingRecorder.StopAsync();
            SetRecordStatus("Writing your note…");
            var progress = new Progress<string>(msg => Dispatcher.BeginInvoke(() => SetRecordStatus(msg)));
            var note = await _notesService.CreateNoteAsync(audio, progress);
            RefreshNotesList();
            SelectNote(note);
            if (note.HasError)
            {
                ShowSnackbar("Recording saved", "The server failed after 3 tries. Your recording is kept — click Retry on the note.", ControlAppearance.Danger, SymbolRegular.DismissCircle24);
            }
            else
            {
                ShowSnackbar("Note ready", "Minutes and transcript saved on this PC.", ControlAppearance.Success, SymbolRegular.Notepad24);
            }
        }
        catch (Exception ex)
        {
            ShowSnackbar("Note failed", ex.Message, ControlAppearance.Danger, SymbolRegular.DismissCircle24);
        }
        finally
        {
            _notesBusy = false;
            RecordButton.IsEnabled = true;
            RecordButton.Content = T("Start", "开始");
            RecordButton.Appearance = ControlAppearance.Primary;
            SetRecordStatus("");
        }
    }

    private void RefreshNotesList()
    {
        var all = _notesService.Notes;
        var query = NotesSearchBox?.Text?.Trim() ?? "";
        var filtered = query.Length == 0
            ? all
            : all.Where(n =>
                n.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.Transcript.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.Summary.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        var view = new System.Windows.Data.CollectionViewSource { Source = filtered };
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(MeetingNote.DateGroup)));
        // Notes arrive newest-first; keep that order inside and across groups.
        NotesList.ItemsSource = view.View;
        NotesEmpty.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NotesNoMatches.Visibility = all.Count > 0 && _matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NotesSearch_TextChanged(object sender, TextChangedEventArgs e) => RefreshNotesList();

    private async void RetryNote_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedNote is not { CanRetry: true } note || _notesBusy) return;

        _notesBusy = true;
        RetryNoteButton.IsEnabled = false;
        RetryNoteButton.Content = T("Retrying…", "正在重试…");
        try
        {
            var progress = new Progress<string>(msg => Dispatcher.BeginInvoke(() => SetRecordStatus(msg)));
            var updated = await _notesService.RetryNoteAsync(note, progress);
            RefreshNotesList();
            SelectNote(updated);
            ShowSnackbar("Note ready", "Minutes and transcript saved on this PC.", ControlAppearance.Success, SymbolRegular.Notepad24);
        }
        catch (Exception ex)
        {
            ShowSnackbar("Still failing", ex.Message, ControlAppearance.Danger, SymbolRegular.DismissCircle24);
        }
        finally
        {
            _notesBusy = false;
            RetryNoteButton.IsEnabled = true;
            RetryNoteButton.Content = T("Retry", "重试");
            SetRecordStatus("");
        }
    }

    private void NoteItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is MeetingNote note)
        {
            SelectNote(note);
        }
    }

    private void SelectNote(MeetingNote note)
    {
        FlushThoughtsSave();
        _selectedNote = note;
        NotePlaceholder.Visibility = Visibility.Collapsed;
        NoteTitleText.Text = note.Title;
        NoteTitleText.Visibility = Visibility.Visible;
        NoteTitleBox.Visibility = Visibility.Collapsed;
        NoteDateChip.Visibility = Visibility.Visible;
        NoteDateText.Text = note.CreatedAt.ToString("MMM d, yyyy · h:mm tt", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        NoteTabs.Visibility = Visibility.Visible;
        NoteTabsDivider.Visibility = Visibility.Visible;
        NoteSummaryMarkdown.Markdown = note.Summary;
        NoteReadingTimeText.Text = Controls.MarkdownView.ReadingTime(note.Summary);
        NoteTranscriptBubbles.ItemsSource = SplitTranscript(note.Transcript);
        NoteTranscriptMeta.Text =
            $"{(int)note.Duration.TotalHours}:{note.Duration.Minutes:D2}:{note.Duration.Seconds:D2}" +
            $" · {CountWords(note.Transcript):N0} WORDS";
        _suppressThoughtsChange = true;
        NoteThoughtsBox.Text = note.MyThoughts;
        _suppressThoughtsChange = false;
        CopyNoteButton.Visibility = Visibility.Visible;
        ExportNoteButton.Visibility = Visibility.Visible;
        DeleteNoteButton.Visibility = Visibility.Visible;
        RetryNoteButton.Visibility = note.CanRetry ? Visibility.Visible : Visibility.Collapsed;
        _askCts?.Cancel();
        _chatTurns.Clear();
        NoteChatList.ItemsSource = _chatTurns;
        NoteAskBox.Text = "";
        NoteAskArea.Visibility = Visibility.Visible;
        TabSummary.IsChecked = true;
        UpdateNoteTabPanes(); // IsChecked may already be true -> Checked wouldn't fire
    }

    /// <summary>One Q/A pair in the note chat. Answer streams in via PropertyChanged.</summary>
    public sealed class ChatTurn : INotifyPropertyChanged
    {
        private string _answer = "";
        public string Question { get; init; } = "";
        public string Answer
        {
            get => _answer;
            set { _answer = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Answer))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private void NoteAskBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter && !System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))
        {
            e.Handled = true;
            _ = AskNoteAsync();
        }
    }

    private void NoteAsk_Click(object sender, RoutedEventArgs e) => _ = AskNoteAsync();

    private async Task AskNoteAsync()
    {
        if (_selectedNote == null) return;
        var question = NoteAskBox.Text.Trim();
        if (question.Length == 0) return;
        if (_askCts is { IsCancellationRequested: false }) return; // one question at a time

        _noteChat ??= new NoteChatService(_httpClient, new FixedSettingsProvider(_appState.Settings));
        var history = _chatTurns.Select(t => (t.Question, t.Answer)).ToList();
        var turn = new ChatTurn { Question = question, Answer = "…" };
        _chatTurns.Add(turn);
        NoteAskBox.Text = "";
        NoteAskBox.IsEnabled = false;
        NoteAskButton.IsEnabled = false;
        NoteChatScroll.ScrollToEnd();

        _askCts?.Dispose();
        _askCts = new CancellationTokenSource();
        var answer = new System.Text.StringBuilder();
        try
        {
            await foreach (var delta in _noteChat.AskAsync(_selectedNote, history, question, _askCts.Token))
            {
                answer.Append(delta);
                turn.Answer = answer.ToString();
                NoteChatScroll.ScrollToEnd();
            }
            if (answer.Length == 0) turn.Answer = "(No answer came back — try again.)";
        }
        catch (OperationCanceledException)
        {
            if (answer.Length > 0) turn.Answer = answer.ToString();
            else _chatTurns.Remove(turn);
        }
        catch (Exception ex)
        {
            turn.Answer = $"Something went wrong: {ex.Message}";
        }
        finally
        {
            NoteAskBox.IsEnabled = true;
            NoteAskButton.IsEnabled = true;
            NoteAskBox.Focus();
        }
    }

    private void ClearNoteDetail()
    {
        FlushThoughtsSave();
        _askCts?.Cancel();
        _chatTurns.Clear();
        NoteAskArea.Visibility = Visibility.Collapsed;
        _selectedNote = null;
        NoteTitleText.Text = "";
        NoteDateChip.Visibility = Visibility.Collapsed;
        NoteTabs.Visibility = Visibility.Collapsed;
        NoteTabsDivider.Visibility = Visibility.Collapsed;
        NoteSummaryPane.Visibility = Visibility.Collapsed;
        NoteTranscriptPane.Visibility = Visibility.Collapsed;
        NoteThoughtsPane.Visibility = Visibility.Collapsed;
        NoteSummaryMarkdown.Markdown = "";
        NoteTranscriptBubbles.ItemsSource = null;
        _suppressThoughtsChange = true;
        NoteThoughtsBox.Text = "";
        _suppressThoughtsChange = false;
        CopyNoteButton.Visibility = Visibility.Collapsed;
        ExportNoteButton.Visibility = Visibility.Collapsed;
        DeleteNoteButton.Visibility = Visibility.Collapsed;
        NotePlaceholder.Visibility = Visibility.Visible;
    }

    private void NoteTab_Checked(object sender, RoutedEventArgs e)
    {
        if (NoteSummaryPane == null) return; // early Checked during InitializeComponent
        UpdateNoteTabPanes();
        if (TabThoughts.IsChecked != true) FlushThoughtsSave();
    }

    private void UpdateNoteTabPanes()
    {
        NoteSummaryPane.Visibility = TabSummary.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        NoteTranscriptPane.Visibility = TabTranscript.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        NoteThoughtsPane.Visibility = TabThoughts.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ThoughtsToSummary_Click(object sender, RoutedEventArgs e) => TabSummary.IsChecked = true;

    /// <summary>
    /// Splits the merged transcript into readable bubbles: speaker labels start
    /// a new bubble, and long runs are broken on paragraph boundaries or every
    /// few sentences. Purely visual — the stored transcript is untouched.
    /// </summary>
    internal static List<string> SplitTranscript(string transcript)
    {
        var bubbles = new List<string>();
        if (string.IsNullOrWhiteSpace(transcript)) return bubbles;

        foreach (var rawLine in transcript.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith('[')) // "[You]" / "[Others]" speaker label
            {
                bubbles.Add(line);
                continue;
            }

            // Break long runs into ~2-3 sentence bubbles.
            var sentences = System.Text.RegularExpressions.Regex.Split(line, @"(?<=[.!?。！？])\s+");
            var current = new System.Text.StringBuilder();
            int count = 0;
            foreach (var s in sentences)
            {
                if (current.Length > 0) current.Append(' ');
                current.Append(s);
                if (++count >= 3 || current.Length >= 400)
                {
                    bubbles.Add(current.ToString());
                    current.Clear();
                    count = 0;
                }
            }
            if (current.Length > 0) bubbles.Add(current.ToString());
        }
        return bubbles;
    }

    private static int CountWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    // ----- title rename -----

    private void NoteTitle_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_selectedNote == null) return;
        NoteTitleBox.Text = _selectedNote.Title;
        NoteTitleText.Visibility = Visibility.Collapsed;
        NoteTitleBox.Visibility = Visibility.Visible;
        NoteTitleBox.Focus();
        NoteTitleBox.SelectAll();
    }

    private void NoteTitleBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { CommitTitleRename(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape) { EndTitleRename(); e.Handled = true; }
    }

    private void NoteTitleBox_LostFocus(object sender, RoutedEventArgs e) => CommitTitleRename();

    private async void CommitTitleRename()
    {
        if (_selectedNote == null || NoteTitleBox.Visibility != Visibility.Visible) return;
        var title = NoteTitleBox.Text.Trim();
        EndTitleRename();
        if (title.Length == 0 || title == _selectedNote.Title) return;
        _selectedNote.Title = title;
        NoteTitleText.Text = title;
        await _notesService.UpdateNoteAsync(_selectedNote);
    }

    private void EndTitleRename()
    {
        NoteTitleBox.Visibility = Visibility.Collapsed;
        NoteTitleText.Visibility = Visibility.Visible;
    }

    // ----- my thoughts (debounced autosave) -----

    private bool _suppressThoughtsChange;
    private readonly DispatcherTimer _thoughtsSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private bool _thoughtsHooked;

    private void NoteThoughts_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressThoughtsChange || _selectedNote == null) return;
        if (!_thoughtsHooked)
        {
            _thoughtsHooked = true;
            _thoughtsSaveTimer.Tick += async (_, _) => await SaveThoughtsAsync();
        }
        _thoughtsSaveTimer.Stop();
        _thoughtsSaveTimer.Start();
    }

    private void FlushThoughtsSave()
    {
        if (_thoughtsSaveTimer.IsEnabled) _ = SaveThoughtsAsync();
    }

    private async Task SaveThoughtsAsync()
    {
        _thoughtsSaveTimer.Stop();
        if (_selectedNote == null) return;
        var text = NoteThoughtsBox.Text;
        if (text == _selectedNote.MyThoughts) return;
        _selectedNote.MyThoughts = text;
        await _notesService.UpdateNoteAsync(_selectedNote);
    }

    private void CopyNote_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedNote == null) return;
        if (!TrySetClipboard($"{_selectedNote.Title}\n\n{_selectedNote.Summary}\n\n---\n\n{_selectedNote.Transcript}")) return;
        ShowSnackbar("Copied", "Minutes and transcript are on your clipboard.", ControlAppearance.Success, SymbolRegular.Copy24);
    }

    private void ExportNote_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedNote == null) return;
        var note = _selectedNote;
        var safeName = string.Join("_", note.Title.Split(System.IO.Path.GetInvalidFileNameChars())).Trim();
        if (safeName.Length == 0) safeName = "meeting-note";

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export note",
            Filter = "Markdown (*.md)|*.md|Text file (*.txt)|*.txt",
            FileName = safeName + ".md",
            DefaultExt = ".md"
        };
        if (dialog.ShowDialog(this) != true) return;

        // My thoughts are intentionally excluded from exports.
        var content = $"# {note.Title}\n\n{note.CreatedAt:MMM d, yyyy · h:mm tt} · {(int)note.Duration.TotalMinutes} min\n\n{note.Summary}\n\n---\n\n## Transcript\n\n{note.Transcript}\n";
        try
        {
            System.IO.File.WriteAllText(dialog.FileName, content);
            ShowSnackbar("Exported", "The note was saved as Markdown.", ControlAppearance.Success, SymbolRegular.ArrowDownload24);
        }
        catch (Exception ex)
        {
            ShowSnackbar("Export failed", ex.Message, ControlAppearance.Danger, SymbolRegular.DismissCircle24);
        }
    }

    private async void DeleteNote_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedNote == null) return;
        var id = _selectedNote.Id;
        ClearNoteDetail();
        await _notesService.DeleteNoteAsync(id);
        RefreshNotesList();
    }

    // ---------- settings (in-navigation, breadcrumb drill-in) ----------

    private void ShowSettingsHome()
    {
        _settingsCategory = null;
        SettingsTitleHome.Visibility = Visibility.Visible;
        SettingsTitleParentLink.Visibility = Visibility.Collapsed;
        SettingsTitleChevron.Visibility = Visibility.Collapsed;
        SettingsTitleCurrent.Visibility = Visibility.Collapsed;
        SettingsHome.Visibility = Visibility.Visible;
        SettingsDetail.Visibility = Visibility.Collapsed;
        SaveButton.Visibility = Visibility.Collapsed;
        SaveFooter.Visibility = Visibility.Collapsed;
        SaveHintText.Text = "";
        AnimatePageIn(SettingsHome);
    }

    private void SettingsCategory_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string tag)
        {
            OpenSettingsCategory(tag);
        }
    }

    private void OpenSettingsCategory(string tag)
    {
        _settingsCategory = tag;
        var label = CategoryName(tag);
        SettingsTitleHome.Visibility = Visibility.Collapsed;
        SettingsTitleParentLink.Visibility = Visibility.Visible;
        SettingsTitleChevron.Visibility = Visibility.Visible;
        SettingsTitleCurrent.Text = label;
        SettingsTitleCurrent.Visibility = Visibility.Visible;

        if (_settingsPanel == null)
        {
            _settingsPanel = new SettingsPanel(_appState, _httpClient);
            _settingsPanel.HistoryChanged += () => { ApplyLanguage(); RefreshHistory(); RefreshHome(); RefreshInsights(); };
            SettingsDetailHost.Children.Add(_settingsPanel);
        }
        foreach (var tab in SettingTabs.Children.OfType<Wpf.Ui.Controls.Button>())
            tab.Appearance = Equals(tab.Tag, tag) ? ControlAppearance.Primary : ControlAppearance.Transparent;
        _settingsPanel.ShowPane(tag);

        SettingsHome.Visibility = Visibility.Collapsed;
        SettingsDetail.Visibility = Visibility.Visible;
        SaveButton.Visibility = Visibility.Visible;
        SaveFooter.Visibility = Visibility.Visible;
        SaveHintText.Text = T("Changes apply after saving.", "保存后生效。");
        AnimatePageIn(SettingsDetailHost);
    }

    private void SettingsTitleParent_Click(object sender, RoutedEventArgs e)
    {
        ShowSettingsHome();
    }

    private System.Windows.Threading.DispatcherTimer? _infoBarTimer;

    internal void ShowSnackbar(string title, string message, ControlAppearance appearance, SymbolRegular icon)
    {
        StatusInfoBar.Severity = appearance switch
        {
            ControlAppearance.Success => InfoBarSeverity.Success,
            ControlAppearance.Danger => InfoBarSeverity.Error,
            ControlAppearance.Caution => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Informational
        };
        StatusInfoBar.Title = title;
        StatusInfoBar.Message = message;
        StatusInfoBar.IsOpen = true;

        _infoBarTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _infoBarTimer.Stop();
        _infoBarTimer.Tick -= CloseInfoBar;
        _infoBarTimer.Tick += CloseInfoBar;
        _infoBarTimer.Start();
    }

    private void CloseInfoBar(object? sender, EventArgs e)
    {
        _infoBarTimer?.Stop();
        StatusInfoBar.IsOpen = false;
    }
}
