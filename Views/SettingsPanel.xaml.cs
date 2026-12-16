using System.Net.Http;
using System.Globalization;
using System.Net.Http.Headers;
using System.Windows;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxResult = System.Windows.MessageBoxResult;
using System.Windows.Controls;
using WinFlow.Audio;
using WinFlow.Core.Models;
using WinFlow.Core.Pipeline;
using WinFlow.Core.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace WinFlow.Views;

/// <summary>
/// One settings pane (General / System / AI / Privacy), hosted inside
/// the main window under a breadcrumb. Pure view over the app-lifetime AppState.
/// </summary>
public partial class SettingsPanel : System.Windows.Controls.UserControl
{
    private readonly AppState _appState;
    private readonly HttpClient _httpClient;
    private string _currentApiKey = string.Empty;
    private bool _loadingSettings;
    private bool _autostartLoadedState;
    private IReadOnlyList<ModelInfo> _models = Array.Empty<ModelInfo>();
    private bool _modelsLoading;
    private readonly Dictionary<WritingStyle, System.Windows.Controls.TextBox> _styleBoxes = new();

    public SettingsPanel(AppState appState, HttpClient httpClient)
    {
        InitializeComponent();
        _appState = appState;
        _httpClient = httpClient;
        foreach (var style in Enum.GetValues<WritingStyle>().Where(s => s != WritingStyle.Default))
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = UiStrings.Mode(style.ToString()), Width = 90, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = AppWriting.Instruction(style)
            });
            var box = new Wpf.Ui.Controls.TextBox { TextWrapping = TextWrapping.Wrap, MinHeight = 34 };
            System.Windows.Automation.AutomationProperties.SetName(box, style + " applications");
            box.TextChanged += PreviewRule_Changed;
            _styleBoxes[style] = box;
            row.Children.Add(box);
            StyleRows.Children.Add(row);
        }
        Loaded += OnPanelLoaded;
    }

    /// <summary>Shows one pane by tag: General / System / Ai / Writing / Privacy.</summary>
    public void ShowPane(string tag)
    {
        foreach (var pane in new[] { PaneGeneral, PaneSystem, PaneAi, PaneWriting, PanePrivacy })
        {
            pane.Visibility = pane.Name == $"Pane{tag}" ? Visibility.Visible : Visibility.Collapsed;
        }
        if (tag == "Writing") RefreshAppUsage();
        if (tag == "Ai" && LocalMode.IsChecked != true && IsLoaded && _models.Count == 0 && !_modelsLoading)
            _ = RefreshModelsAsync(quiet: true);
    }

    private void OnPanelLoaded(object sender, RoutedEventArgs e)
    {
        LoadSettingsIntoUi();
        if (PaneAi.Visibility == Visibility.Visible && LocalMode.IsChecked != true && _models.Count == 0 && !_modelsLoading)
        {
            _ = RefreshModelsAsync(quiet: true);
        }
    }

    private string T(string en, string zh) => _appState.Settings.ChineseInterface ? zh : en;

    private AppWriting ReadWriting() => new()
    {
        AdaptStyle = AdaptStyleBox.IsChecked == true,
        SaveUsage = SaveUsageBox.IsChecked == true,
        Apps = _styleBoxes.ToDictionary(pair => pair.Key, pair => pair.Value.Text.Trim())
    };

    private void PreviewRule_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loadingSettings || MatchResult == null || ExclusionsBox == null) return;
        var process = AppWriting.Names(TestProcess.Text).FirstOrDefault();
        var rules = ReadWriting();
        rules.AdaptStyle = true; // Preview even before the user opts in.
        MatchResult.Text = process == null ? "" : AppWriting.IsExcluded(process, ExclusionsBox.Text)
            ? T("Excluded", "已排除") : UiStrings.Mode(rules.Resolve(process, ExclusionsBox.Text).Style.ToString());
    }

    internal void RefreshAppUsage()
    {
        foreach (var (style, box) in _styleBoxes)
            if (box.Parent is DockPanel row && row.Children[0] is System.Windows.Controls.TextBlock label)
                label.Text = UiStrings.Mode(style.ToString());
        LastAppText.Text = _appState.LastWritingProcess is { } process
            ? T($"Last detected app  ·  {process}.exe", $"最近识别的应用  ·  {process}.exe")
            : T("Enable style matching and dictate in an app to see its process name here.", "开启风格匹配后，在应用中听写即可查看其进程名。");
        var items = _appState.HistoryStore?.Recent ?? _appState.History;
        var rows = items.Select(i => i.Usage).OfType<DictationUsage>()
            .GroupBy(u => u.App, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).Take(5)
            .Select(g => T($"{g.Key}    ·    {g.Count(u => u.Outcome == "Completed")} of {g.Count()} completed    ·    {g.Sum(u => u.Words):N0} words",
                $"{g.Key}    ·    成功 {g.Count(u => u.Outcome == "Completed")} / {g.Count()} 次    ·    {g.Sum(u => u.Words):N0} 字词"));
        var summary = string.Join(Environment.NewLine, rows);
        AppUsageSummary.Text = summary.Length > 0 ? summary : T("No app usage saved yet.", "暂无应用用量记录。");
    }

    // ---------- load / save ----------

    private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeComboBox == null || _loadingSettings) return;

        var theme = ThemeComboBox.SelectedIndex switch
        {
            1 => "Dark",
            2 => "Light",
            _ => "System"
        };

        if (Window.GetWindow(this) is { } window && theme != _appState.Settings.Theme)
        {
            if (theme == "System") SystemThemeWatcher.Watch(window);
            else if (_appState.Settings.Theme == "System") SystemThemeWatcher.UnWatch(window);
        }
        _appState.Settings.Theme = theme;
        ApplyTheme(theme);
    }

    internal static void ApplyTheme(string theme)
    {
        switch (theme)
        {
            case "Dark":
                ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.Mica, updateAccent: true);
                break;
            case "Light":
                ApplicationThemeManager.Apply(ApplicationTheme.Light, WindowBackdropType.Mica, updateAccent: true);
                break;
            default:
                ApplicationThemeManager.ApplySystemTheme();
                break;
        }
        WinFlowTheme.Apply();
    }

    private void LoadSettingsIntoUi()
    {
        _loadingSettings = true;
        try
        {
            var s = _appState.Settings;

            UiLanguage.SelectedIndex = s.ChineseInterface ? 1 : 0;
            LocalMode.IsChecked = s.Local.Enabled;
            LocalSpeechUrl.Text = s.Local.SpeechUrl;
            LocalSpeechModel.Text = s.Local.SpeechModel;
            LocalChatUrl.Text = s.Local.ChatUrl;
            LocalChatModel.Text = s.Local.ChatModel;
            LocalVisionModel.Text = s.Local.VisionModel;
            KeepReports.IsChecked = s.KeepDailyReports;
            PriceAudio.Text = s.Prices.SpeechHour?.ToString(CultureInfo.InvariantCulture) ?? "";
            PriceInput.Text = s.Prices.InputMillion?.ToString(CultureInfo.InvariantCulture) ?? "";
            PriceOutput.Text = s.Prices.OutputMillion?.ToString(CultureInfo.InvariantCulture) ?? "";
            _currentApiKey = s.GroqApiKey;
            ApiKeyBox.Password = s.GroqApiKey;
            BaseUrlBox.Text = s.ApiBaseUrl;
            LanguageBox.Text = s.TranscriptionLanguage;
            PressEnterCheckBox.IsChecked = s.PressEnterAfterDictation;
            PreserveClipboardCheckBox.IsChecked = s.PreserveClipboard;
            ContextCaptureCheckBox.IsChecked = s.ContextCaptureEnabled;
            ExclusionsBox.Text = s.ScreenExclusions;
            AdaptStyleBox.IsChecked = s.Writing.AdaptStyle;
            SaveUsageBox.IsChecked = s.Writing.SaveUsage;
            foreach (var (style, box) in _styleBoxes)
                box.Text = s.Writing.Apps.GetValueOrDefault(style, "");
            RetentionBox.SelectedIndex = s.HistoryRetentionDays switch { 7 => 1, 30 => 2, 90 => 3, _ => 0 };
            PauseGamesCheckBox.IsChecked = s.PauseInFullscreenGames;

            // The registry Run value is the source of truth (installer task or in-app toggle).
            _autostartLoadedState = AutostartService.IsEnabled();
            AutostartCheckBox.IsChecked = _autostartLoadedState;

            ThemeComboBox.SelectedIndex = s.Theme switch { "Dark" => 1, "Light" => 2, _ => 0 };

            TranscriptionModelBox.Text = s.TranscriptionModel;
            PostProcessingModelBox.Text = s.PostProcessingModel;
            FallbackModelBox.Text = s.PostProcessingFallbackModel;
            ContextModelBox.Text = s.ContextModel;

            PopulateMicrophones(s.SelectedMicrophoneId);
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    private void PopulateMicrophones(string selectedId)
    {
        MicComboBox.Items.Clear();
        MicComboBox.Items.Add(new ComboBoxItem { Content = T("Default microphone", "默认麦克风"), Tag = "" });

        try
        {
            using var recorder = new WasapiAudioRecorder();
            var devices = recorder.GetAvailableDevices();
            int selectedIndex = 0;
            int idx = 1;

            foreach (var dev in devices)
            {
                var item = new ComboBoxItem { Content = dev.Name, Tag = dev.Id };
                MicComboBox.Items.Add(item);
                if (!string.IsNullOrEmpty(selectedId) && dev.Id == selectedId)
                {
                    selectedIndex = idx;
                }
                idx++;
            }

            MicComboBox.SelectedIndex = selectedIndex;
        }
        catch
        {
            MicComboBox.SelectedIndex = 0;
        }
    }

    private void ApiKeyBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        _currentApiKey = ApiKeyBox.Password;
    }

    internal event Action? HistoryChanged;

    private async void ClearDictations_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(Window.GetWindow(this),
            T("Permanently delete local dictation history, daily reports, usage totals and pending dictation recordings? Meeting notes and settings will remain.", "确定永久删除本机听写历史、每日汇总、累计统计和待重试录音吗？会议笔记与设置会保留。"),
            T("Clear dictation data", "清除听写数据"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            await _appState.ClearDictationsAsync();
            ShowSnackbar("Cleared", "Local dictation data removed.", ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not finish clearing data. " + ex.Message);
        }
        finally { RefreshAppUsage(); HistoryChanged?.Invoke(); }
    }

    /// <summary>Invoked by MainWindow's footer Save button while a settings pane is shown.</summary>
    internal async Task SaveAsync()
    {
        var current = _appState.Settings;
        var s = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(
            System.Text.Json.JsonSerializer.Serialize(current))!;
        s.ChineseInterface = UiLanguage.SelectedIndex == 1;
        s.Local = ReadLocal();
        if (s.Local.Enabled && !s.Local.Valid())
        {
            System.Windows.MessageBox.Show(T("Enter both model IDs and loopback base URLs (localhost, 127.0.0.1 or [::1]) in AI settings.", "请在 AI 设置中输入两个模型 ID 和本机回环地址（localhost、127.0.0.1 或 [::1]）。"));
            return;
        }
        s.KeepDailyReports = KeepReports.IsChecked == true;
        if (current.KeepDailyReports && !s.KeepDailyReports &&
            System.Windows.MessageBox.Show(Window.GetWindow(this), T("Delete archived daily reports? Recent History will remain.", "删除归档的每日汇总吗？近期历史记录将保留。"),
                T("Daily reports", "每日汇总"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        static decimal? Price(string text) => string.IsNullOrWhiteSpace(text) ? null :
            decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && value <= 1_000_000 ? value : -1;
        s.Prices = new UsagePrices { SpeechHour = Price(PriceAudio.Text), InputMillion = Price(PriceInput.Text), OutputMillion = Price(PriceOutput.Text) };
        if (s.Prices.SpeechHour < 0 || s.Prices.InputMillion < 0 || s.Prices.OutputMillion < 0)
        {
            System.Windows.MessageBox.Show(T("Enter prices between 0 and 1000000, or leave them blank.", "单价须介于 0 至 1000000 之间，也可以留空。"));
            return;
        }
        var days = RetentionBox.SelectedIndex switch { 1 => 7, 2 => 30, 3 => 90, _ => 0 };
        if (days > 0 && (current.HistoryRetentionDays == 0 || days < current.HistoryRetentionDays) &&
            System.Windows.MessageBox.Show(Window.GetWindow(this), $"Saving will permanently delete dictation entries older than {days} days. Continue?",
                "Shorten history retention", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        s.HistoryRetentionDays = days;
        s.ScreenExclusions = ExclusionsBox.Text.Trim();
        s.Writing = ReadWriting();
        var duplicate = s.Writing.Apps.Values.SelectMany(AppWriting.Names)
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        if (duplicate != null)
        {
            System.Windows.MessageBox.Show($"Use {duplicate.Key} only once in App writing.");
            return;
        }
        var destination = s.Local.Enabled ? s.Local.ChatUrl : BaseUrlBox.Text.Trim();
        var previous = current.Local.Enabled ? current.Local.ChatUrl : current.ApiBaseUrl;
        if ((!current.ContextCaptureEnabled || previous != destination || current.Local.Enabled != s.Local.Enabled) && ContextCaptureCheckBox.IsChecked == true &&
            System.Windows.MessageBox.Show(Window.GetWindow(this),
                T($"When dictation starts, WinFlow can send a screenshot, app name, window title and selected text to {destination}. This may include sensitive information. Allow screen context?",
                  $"听写开始时，WinFlow 可将截图、应用名称、窗口标题和选中文字发送到 {destination}，其中可能包含敏感信息。允许使用屏幕上下文吗？"),
                T("Allow screen context", "允许使用屏幕上下文"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            ContextCaptureCheckBox.IsChecked = false;

        s.GroqApiKey = _currentApiKey.Trim();
        s.ApiBaseUrl = BaseUrlBox.Text.Trim();
        s.TranscriptionLanguage = LanguageBox.Text.Trim();
        s.PressEnterAfterDictation = PressEnterCheckBox.IsChecked ?? false;
        s.PreserveClipboard = PreserveClipboardCheckBox.IsChecked ?? true;
        s.ContextCaptureEnabled = ContextCaptureCheckBox.IsChecked == true;
        s.PauseInFullscreenGames = PauseGamesCheckBox.IsChecked ?? true;

        s.TranscriptionModel = TranscriptionModelBox.Text.Trim();
        s.PostProcessingModel = PostProcessingModelBox.Text.Trim();
        s.PostProcessingFallbackModel = FallbackModelBox.Text.Trim();
        s.ContextModel = ContextModelBox.Text.Trim();

        var selectedMic = (MicComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
        s.SelectedMicrophoneId = selectedMic ?? string.Empty;

        try { await _appState.SaveSettingsAsync(s); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not finish saving settings or updating history. " + ex.Message);
            return;
        }
        HistoryChanged?.Invoke();
        RefreshAppUsage();
        _appState.ApplyShortcutSettings();

        // Only touch the registry when the toggle actually changed, so a Save from
        // another pane never rewrites the installer's Run value.
        var autostartWanted = AutostartCheckBox.IsChecked ?? false;
        if (autostartWanted != _autostartLoadedState)
        {
            try
            {
                AutostartService.SetEnabled(autostartWanted);
                _autostartLoadedState = autostartWanted;
            }
            catch (Exception ex)
            {
                AutostartCheckBox.IsChecked = _autostartLoadedState; // revert UI to actual state
                ShowSnackbar("Couldn't update startup setting", ex.Message, ControlAppearance.Danger, SymbolRegular.DismissCircle24);
                return; // settings are already saved; keep the failure visible
            }
        }

        ShowSnackbar(T("Saved", "已保存"), T("Changes apply to your next dictation — no restart needed.", "下次听写生效，无需重启。"), ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
    }

    // ---------- connection test ----------

    private LocalModels ReadLocal() => new()
    {
        Enabled = LocalMode.IsChecked == true,
        SpeechUrl = LocalSpeechUrl.Text.Trim(), SpeechModel = LocalSpeechModel.Text.Trim(),
        ChatUrl = LocalChatUrl.Text.Trim(), ChatModel = LocalChatModel.Text.Trim(),
        VisionModel = LocalVisionModel.Text.Trim()
    };

    private void LocalMode_Changed(object sender, RoutedEventArgs e)
    {
        if (LocalPanel == null || CloudPanel == null) return;
        LocalPanel.Visibility = LocalMode.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        CloudPanel.Visibility = LocalMode.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void LocalTest_Click(object sender, RoutedEventArgs e)
    {
        var local = ReadLocal();
        if (!local.Valid())
        {
            LocalResult.Text = T("Enter loopback URLs and both model IDs first.", "请先输入本机回环地址和两个模型 ID。");
            return;
        }
        LocalTest.IsEnabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            async Task<string> Check(string url, string id)
            {
                var provider = new FixedSettingsProvider(new AppSettings { ApiBaseUrl = url });
                var models = await new ModelCatalogService(_httpClient, provider).GetModelsAsync(timeout.Token);
                return models.Count == 0 ? T("catalog unavailable", "无法获取目录") : models.Any(m => m.Id == id) ? T("listed", "已列出") : T("not listed", "未列出");
            }
            var speech = Check(local.SpeechUrl, local.SpeechModel);
            var chat = Check(local.ChatUrl, local.ChatModel);
            var speechStatus = await speech;
            var chatStatus = await chat;
            LocalResult.Text = T($"Speech · {speechStatus}    Chat · {chatStatus}. Only model catalogs were checked.",
                $"转写 · {speechStatus}    聊天 · {chatStatus}。仅检查了模型目录。");
        }
        finally { LocalTest.IsEnabled = true; }
    }

    private async void TestApiKey_Click(object sender, RoutedEventArgs e)
    {
        var key = _currentApiKey.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            ShowSnackbar("Add your API key first", "Paste a Groq key above, then test the connection.", ControlAppearance.Caution, SymbolRegular.Key24);
            return;
        }

        var baseUrl = BaseUrlBox.Text.Trim().TrimEnd('/');
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            using var response = await _httpClient.SendAsync(request, cts.Token);
            if (response.IsSuccessStatusCode)
            {
                ShowSnackbar("Connected", "Model catalog reachable. Audio and chat requests were not tested.", ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
            }
            else
            {
                ShowSnackbar($"Connection failed ({(int)response.StatusCode})",
                    response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                        ? "The endpoint rejected this key. Check for typos or an expired key."
                        : "The endpoint answered with an error. Check the base URL.",
                    ControlAppearance.Danger, SymbolRegular.DismissCircle24);
            }
        }
        catch (Exception ex)
        {
            ShowSnackbar("Couldn't reach the endpoint", ex.Message, ControlAppearance.Danger, SymbolRegular.DismissCircle24);
        }
    }

    // ---------- model catalog ----------

    private async void RefreshModels_Click(object sender, RoutedEventArgs e)
    {
        await RefreshModelsAsync(quiet: false);
    }

    private async Task RefreshModelsAsync(bool quiet)
    {
        if (_modelsLoading) return;
        _modelsLoading = true;
        RefreshModelsButton.IsEnabled = false;
        ModelsStatusText.Text = "Fetching models from your endpoint…";

        try
        {
            var preview = new AppSettings
            {
                ApiBaseUrl = BaseUrlBox.Text.Trim(),
                GroqApiKey = _currentApiKey.Trim()
            };
            var catalog = new ModelCatalogService(_httpClient, new FixedSettingsProvider(preview));
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            _models = await catalog.GetModelsAsync(cts.Token);

            if (_models.Count > 0)
            {
                ModelsStatusText.Text = $"{_models.Count} models · {_models.Count(m => m.Kind == ModelKind.Transcription)} transcription · {_models.Count(m => m.Kind == ModelKind.Vision)} vision. Suggestions use metadata or model names.";
                PopulateModelSuggestions();
                if (!quiet)
                {
                    ShowSnackbar("Model list updated", $"{_models.Count} models loaded from your endpoint.", ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
                }
            }
            else
            {
                ModelsStatusText.Text = "Couldn't load the model list — check the API key and base URL. You can still type any model id.";
                if (!quiet)
                {
                    ShowSnackbar("No models loaded", "The endpoint didn't return a list. Check the key and URL, or type model ids manually.", ControlAppearance.Caution, SymbolRegular.Warning24);
                }
            }
        }
        finally
        {
            _modelsLoading = false;
            RefreshModelsButton.IsEnabled = true;
        }
    }

    private IEnumerable<string> SuggestionsFor(AutoSuggestBox box)
    {
        var slot = box == TranscriptionModelBox ? ModelKind.Transcription
            : box == ContextModelBox ? ModelKind.Vision
            : ModelKind.Chat;
        return ModelCatalogService.ForSlot(_models, slot).Select(m => m.Id);
    }

    private void PopulateModelSuggestions()
    {
        foreach (var box in new[] { TranscriptionModelBox, PostProcessingModelBox, FallbackModelBox, ContextModelBox })
        {
            box.OriginalItemsSource = SuggestionsFor(box).ToList();
            box.ItemsSource = box.OriginalItemsSource;
        }
    }

    private void ModelBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;

        var query = sender.Text?.Trim() ?? string.Empty;
        var candidates = SuggestionsFor(sender);
        sender.ItemsSource = query.Length == 0
            ? candidates.ToList()
            : candidates.Where(id => id.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        sender.IsSuggestionListOpen = sender.ItemsSource is ICollection<string> { Count: > 0 };
    }

    private void ModelBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is string id)
        {
            sender.Text = id;
        }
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
