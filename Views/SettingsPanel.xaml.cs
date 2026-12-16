using System.Net.Http;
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
                Text = style.ToString(), Width = 90, VerticalAlignment = VerticalAlignment.Center,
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
        if (tag == "Ai" && IsLoaded && _models.Count == 0 && !_modelsLoading)
            _ = RefreshModelsAsync(quiet: true);
    }

    private void OnPanelLoaded(object sender, RoutedEventArgs e)
    {
        LoadSettingsIntoUi();
        if (PaneAi.Visibility == Visibility.Visible && _models.Count == 0 && !_modelsLoading)
        {
            _ = RefreshModelsAsync(quiet: true);
        }
    }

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
            ? "Excluded" : rules.Resolve(process, ExclusionsBox.Text).Style.ToString();
    }

    internal void RefreshAppUsage()
    {
        LastAppText.Text = _appState.LastWritingProcess is { } process
            ? $"Last detected app  ·  {process}.exe"
            : "Enable style matching and dictate in an app to see its process name here.";
        var items = _appState.HistoryStore?.Recent ?? _appState.History;
        var rows = items.Select(i => i.Usage).OfType<DictationUsage>()
            .GroupBy(u => u.App, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).Take(5)
            .Select(g => $"{g.Key}    ·    {g.Count(u => u.Outcome == "Completed")} of {g.Count()} completed    ·    {g.Sum(u => u.Words):N0} words");
        var summary = string.Join(Environment.NewLine, rows);
        AppUsageSummary.Text = summary.Length > 0 ? summary : "No app usage saved yet.";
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
        MicComboBox.Items.Add(new ComboBoxItem { Content = "Default microphone", Tag = "" });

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
            "Permanently delete local dictation history, usage totals and pending dictation recordings? Meeting notes and settings will remain.",
            "Clear dictation data", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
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
        if ((!current.ContextCaptureEnabled || current.ApiBaseUrl != BaseUrlBox.Text.Trim()) && ContextCaptureCheckBox.IsChecked == true &&
            System.Windows.MessageBox.Show(Window.GetWindow(this),
                $"When dictation starts, WinFlow can send a screenshot, app name, window title and selected text to {BaseUrlBox.Text.Trim()}. This may include sensitive information. Allow screen context?",
                "Allow screen context", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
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
        RefreshAppUsage();
        HistoryChanged?.Invoke();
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

        ShowSnackbar("Saved", "Changes apply to your next dictation — no restart needed.", ControlAppearance.Success, SymbolRegular.CheckmarkCircle24);
    }

    // ---------- connection test ----------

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
