namespace WinFlow.Views;

internal static class UiStrings
{
    public static bool Chinese { get; private set; }

    public static string Mode(string mode) => !Chinese ? mode : mode switch
    {
        "Code" => "编程", "Chat" => "聊天", "Document" => "文档", "Email" => "邮件",
        "Notes" => "笔记", "Prompt" => "提示词", "Edit" => "编辑", "Snippet" => "快捷短语",
        "Default" => "通用", _ => mode
    };

    private static readonly (string Key, string English, string Chinese)[] Labels =
    [
        ("Ui.DictatedWords", "Words dictated", "听写字词数"),
        ("Ui.Home", "Home", "首页"),
        ("Ui.LastFive", "Last 5 days", "近 5 天"),
        ("Ui.AllHistory", "All history", "全部历史"),
        ("Ui.MoreHistory", "Load more", "加载更多"),
        ("Ui.FullText", "Full text", "查看全文"),
        ("Ui.History", "History", "历史记录"),
        ("Ui.Personalization", "Personalization", "个性化"),
        ("Ui.PersonalizationHint", "Choose how WinFlow spells names, expands phrases and writes in different apps.", "设置专有名词的拼写、语音快捷短语和不同应用的写作风格。"),
        ("Ui.Snippets", "Voice shortcuts", "语音快捷短语"),
        ("Ui.Words", "Personal dictionary", "个人词典"),
        ("Ui.Notes", "Notes", "会议笔记"),
        ("Ui.Insights", "Insights", "用量分析"),
        ("Ui.Settings", "Settings", "设置"),
        ("Ui.OpenMicrophoneOrAISettings", "Open microphone or AI settings", "打开麦克风或 AI 设置"),
        ("Ui.WelcomeBack", "Welcome back.", "欢迎回来。"),
        ("Ui.HistoryIsSavedOnThisPC", "History is saved on this PC. Your configured providers process audio and text.", "历史记录保存在本机，音频和文字由你配置的服务处理。"),
        ("Ui.HoldCapsLockToDictate", "Hold CapsLock to dictate", "按住 CapsLock 开始听写"),
        ("Ui.HandsFree", "hands-free", "免按键录音"),
        ("Ui.Discard", "discard", "取消"),
        ("Ui.NormalCapsLock", "normal CapsLock", "正常切换大小写"),
        ("Ui.WordsToday", "Words today", "今日字词数"),
        ("Ui.WordsPerMinute", "Words per minute", "每分钟词数"),
        ("Ui.TimeSaved", "Time saved", "节省时间"),
        ("Ui.EstimatedTypingTimeAt40Words", "Estimated typing time at 40 words per minute minus speaking time. Processing time is excluded.", "按每分钟输入 40 个词估算，减去说话时间，不含处理时间。"),
        ("Ui.ViewHistory", "View history  →", "查看历史记录  →"),
        ("Ui.RecentActivity", "Recent activity", "最近听写"),
        ("Ui.PolishAgain", "Polish again", "重新润色"),
        ("Ui.RetryFromTheSavedRecording", "Retry from the saved recording", "使用保存的录音重试"),
        ("Ui.CopyThisText", "Copy this text", "复制这段文字"),
        ("Ui.NoDictationsTodayYet", "No dictations today yet.", "今天还没有听写记录。"),
        ("Ui.HoldCapsLockAnywhereAndSaySomething", "Hold CapsLock anywhere and say something — it will show up here.", "在任意应用中按住 CapsLock 说话，结果会显示在这里。"),
        ("Ui.SpeedAndTimeSavedUseAll", "Speed and time saved use all timed dictations. Savings assume typing at 40 words per minute.", "语速和节省时间基于所有计时听写，按每分钟输入 40 个词估算。"),
        ("Ui.AllDictations", "All dictations", "全部听写"),
        ("Ui.Completed", "Completed", "已完成"),
        ("Ui.NeedsAttention", "Needs attention", "需处理"),
        ("Ui.SearchTextOrApp", "Search text or app", "搜索文字或应用"),
        ("Ui.OriginalTranscript", "Original transcript", "原始转写"),
        ("Ui.NothingHereYet", "Nothing here yet.", "暂无记录"),
        ("Ui.HoldCapsLockAndSaySomethingIt", "Hold CapsLock and say something — it will show up here.", "按住 CapsLock 开始听写。"),
        ("Ui.AddSnippet", "Add shortcut", "添加短语"),
        ("Ui.TheStuffYouShouldnTHave", "Say a short phrase on its own to insert longer text.", "单独说出一个短语，自动输入对应的完整文字。"),
        ("Ui.SAY", "SAY", "说出"),
        ("Ui.GET", "GET", "插入"),
        ("Ui.MyEmail", "my email", "我的邮箱"),
        ("Ui.RemoveThisSnippet", "Remove shortcut", "删除短语"),
        ("Ui.NoSnippetsYet", "No snippets yet.", "暂无快捷短语"),
        ("Ui.AddOneAboveSayMyEmail", "Example    “my email”    →    you@example.com", "示例    “我的邮箱”    →    you@example.com"),
        ("Ui.WinFlowSpellsTheWayYouDo", "Add names and technical terms like WinFlow or Groq. AI uses these spellings when polishing text.", "添加人名和专业术语，例如 WinFlow、Groq。AI 润色时会参考这些拼写。"),
        ("Ui.OneWordOrPhrasePerLine", "One word or phrase per line. Saved words apply to your next dictation.", "每行一个词或短语"),
        ("Ui.Start", "Start", "开始"),
        ("Ui.SearchNotes", "Search notes", "搜索笔记"),
        ("Ui.NoNotesYet", "No notes yet.", "暂无笔记"),
        ("Ui.StartARecordingDuringYourNext", "Start a recording during your next call — minutes and transcript land here.", "开始录音来创建第一条会议笔记。"),
        ("Ui.NoMatchingNotes", "No matching notes.", "没有匹配的笔记"),
        ("Ui.SearchCoversTitlesAndTheFull", "Search covers titles and the full transcript.", "可以搜索标题和完整转写。"),
        ("Ui.ClickToRename", "Click to rename", "点击重命名"),
        ("Ui.Retry", "Retry", "重试"),
        ("Ui.TranscribeAgainFromTheSavedRecording", "Transcribe again from the saved recording", "重新转写"),
        ("Ui.Copy", "Copy", "复制"),
        ("Ui.Export", "Export", "导出"),
        ("Ui.SaveAsAMarkdownFile", "Save as a Markdown file", "保存为 Markdown 文件"),
        ("Ui.Delete", "Delete", "删除"),
        ("Ui.MyThoughts", "My thoughts", "我的想法"),
        ("Ui.Transcript", "Transcript", "转写"),
        ("Ui.Summary", "Summary", "摘要"),
        ("Ui.YourSummaryIsReady", "Your summary is ready.", "摘要已生成"),
        ("Ui.CheckItOut", "Check it out →", "查看 →"),
        ("Ui.TypeWhatYouReThinkingPrivate", "Type what you're thinking — private to you, saved with the note.", "记录你的想法…"),
        ("Ui.MyThoughtsStayPrivateTheyRe", "My thoughts stay private — they're never included in exports or sent to the model.", "个人想法仅保存在本地，不会导出或发送给模型。"),
        ("Ui.PickANoteToReadIt", "Pick a note to read it.", "选择一条笔记阅读"),
        ("Ui.OrStartARecordingTheMinutes", "Or start a recording — the minutes will open here when they're ready.", "也可以开始录制新会议。"),
        ("Ui.AskAnythingAboutThisMeeting", "Ask anything about this meeting", "就这场会议提问"),
        ("Ui.AskEnter", "Ask (Enter)", "提问（回车）"),
        ("Ui.CopyReport", "Copy report", "复制周报"),
        ("Ui.Latest", "Latest", "最近一周"),
        ("Ui.MinutesSpoken", "Minutes spoken", "说话时长（分钟）"),
        ("Ui.FirstAttemptSuccess", "First attempt success", "首次成功率"),
        ("Ui.AppsAndWritingStyles", "Apps and writing styles", "应用与写作风格"),
        ("Ui.ModelUsageAndCost", "Model usage and cost", "模型用量与费用"),
        ("Ui.EstimatesUseRecordedAudioLengthAnd", "Estimates use recorded audio length and reported cleanup tokens at current rates. Vision, meetings, retries and provider minimums are excluded.", "按当前单价、录音时长和已报告的润色 Token 估算。不含视觉分析、会议、手动重试和服务商最低计费。"),
        ("Ui.ManageUsageAndPrices", "Manage usage and prices", "管理统计与单价"),
        ("Ui.ChooseACategorySaveChangesTo", "Choose a category. Save changes to apply them to the next dictation.", "选择一个类别，保存后将在下次听写时生效。"),
        ("Ui.General", "General", "常规"),
        ("Ui.ShortcutMicrophoneLanguageTheme", "Shortcut, microphone, language, theme", "快捷键、麦克风、语言、外观"),
        ("Ui.System", "System", "系统"),
        ("Ui.StartWithWindowsFullscreenGamesEnter", "Start with Windows, fullscreen games, Enter after pasting", "开机启动、全屏游戏、粘贴后回车"),
        ("Ui.AIModels", "AI & models", "AI 与模型"),
        ("Ui.APIKeyEndpointTranscriptionAndCleanup", "API key, endpoint, transcription and cleanup models", "API 密钥、服务地址、转写与润色模型"),
        ("Ui.AppWriting", "App writing", "应用写作"),
        ("Ui.MatchWritingStylesToAppsAnd", "Match writing styles to apps and review local usage", "为不同应用匹配写作风格，查看本地用量"),
        ("Ui.Privacy", "Privacy", "隐私"),
        ("Ui.ScreenPermissionsExcludedAppsClipboardAnd", "Screen permissions, excluded apps, clipboard and history retention", "屏幕权限、排除应用、剪贴板与历史记录"),
        ("Ui.WinFlowManageDataInPrivacy", "WinFlow · Manage data in Privacy", "WinFlow · 在隐私设置中管理数据"),
        ("Ui.SaveChanges", "Save changes", "保存更改"),
        ("Ui.TheBasicsHowYouTriggerWinFlow", "The basics: how you trigger WinFlow, what it hears, and how it looks.", "配置听写方式、音频输入和外观。"),
        ("Ui.Shortcut", "Shortcut", "快捷键"),
        ("Ui.HoldCapsLockAndSpeakDoubleTap", "Hold CapsLock and speak. Double-tap for hands-free. Shift+CapsLock stays normal.", "按住 CapsLock 说话，双击开启免按键录音。Shift + CapsLock 正常切换大小写。"),
        ("Ui.Microphone", "Microphone", "麦克风"),
        ("Ui.WhichInputToRecordFrom", "Which input to record from.", "选择录音设备。"),
        ("Ui.SpokenLanguage", "Spoken language", "口述语言"),
        ("Ui.EmptyDetectAutomaticallyOrACode", "Empty = detect automatically. Or a code like en or zh.", "留空自动识别，或输入 en、zh 等语言代码。"),
        ("Ui.Auto", "auto", "自动"),
        ("Ui.Theme", "Theme", "外观"),
        ("Ui.MatchWindowsOrPickOneYourself", "Match Windows, or pick one yourself.", "跟随 Windows 或自行选择。"),
        ("Ui.UseWindows", "Use Windows", "跟随系统"),
        ("Ui.Dark", "Dark", "深色"),
        ("Ui.Light", "Light", "浅色"),
        ("Ui.HowWinFlowBehavesAlongsideTheRest", "How WinFlow behaves alongside the rest of Windows.", "配置 WinFlow 与 Windows 的交互方式。"),
        ("Ui.StartWithWindows", "Start with Windows", "开机启动"),
        ("Ui.WinFlowStartsQuietlyInTheTray", "WinFlow starts quietly in the tray when you sign in.", "登录时在系统托盘中启动 WinFlow。"),
        ("Ui.StayOutOfFullscreenGames", "Stay out of fullscreen games", "全屏游戏时暂停"),
        ("Ui.WhileAGameOwnsTheScreen", "While a game owns the screen, CapsLock works normally and WinFlow keeps quiet.", "游戏全屏运行时，CapsLock 恢复正常功能。"),
        ("Ui.PressEnterAfterPasting", "Press Enter after pasting", "粘贴后按回车"),
        ("Ui.SendsTheMessageRightAfterDictating", "Sends the message right after dictating. You can also just say “press enter”.", "听写后立即发送消息，也可直接说“回车”。"),
        ("Ui.UseLocalModels", "Use local models", "使用本地模型"),
        ("Ui.UseRunningOpenAICompatibleServersOn", "Use running OpenAI-compatible servers on this PC. Cloud credentials stay saved and are not sent to local servers.", "连接本机已启动的兼容 OpenAI 的服务。云端密钥会保留，但不会发送给本地服务。"),
        ("Ui.TranscriptionServer", "Transcription server", "转写服务"),
        ("Ui.SpeechModelID", "Speech model ID", "语音模型 ID"),
        ("Ui.ChatServer", "Chat server", "聊天服务"),
        ("Ui.ChatModelID", "Chat model ID", "聊天模型 ID"),
        ("Ui.OptionalVisionModelID", "Optional vision model ID", "视觉模型 ID（可选）"),
        ("Ui.LeaveVisionBlankToDisableScreen", "Leave vision blank to disable screen context in local mode. Start both servers yourself. A local server may forward requests depending on its configuration.", "视觉模型留空会停用本地模式的屏幕上下文。请自行启动服务，本地服务也可能按其配置转发请求。"),
        ("Ui.CheckLocalModels", "Check local models", "检查本地模型"),
        ("Ui.GroqAPIKey", "Groq API key", "API 密钥"),
        ("Ui.StaysOnThisPCEncryptedWith", "Stays on this PC, encrypted with Windows DPAPI.", "保存在本机，使用 Windows DPAPI 加密。"),
        ("Ui.Test", "Test", "测试"),
        ("Ui.APIBaseURL", "API base URL", "API 基础地址"),
        ("Ui.AnyOpenAICompatibleEndpointOllamaLM", "Any OpenAI-compatible endpoint — Ollama, LM Studio, your own server.", "支持兼容 OpenAI 的服务地址。"),
        ("Ui.Models", "Models", "模型"),
        ("Ui.RefreshList", "Refresh list", "刷新列表"),
        ("Ui.Transcription", "Transcription", "语音转写"),
        ("Ui.HearsYourWords", "Hears your words", "将语音转成文字"),
        ("Ui.Cleanup", "Cleanup", "文字润色"),
        ("Ui.WritesThemProperly", "Writes them properly", "整理转写文字"),
        ("Ui.CleanupFallback", "Cleanup fallback", "备用润色模型"),
        ("Ui.TriedOnceIfCleanupFails", "Tried once if cleanup fails", "主模型失败后尝试一次"),
        ("Ui.ContextVision", "Context vision", "视觉上下文"),
        ("Ui.ReadsTheRoomWhileYouSpeak", "Reads the room while you speak", "说话时分析屏幕内容"),
        ("Ui.WinFlowMatchesTheActiveProcessLocally", "WinFlow matches the active process locally when dictation starts. No screenshots, window titles or browser tabs are needed. Privacy exclusions always win.", "听写开始时在本机匹配活动进程，无需截图、窗口标题或浏览器标签。隐私排除名单优先生效。"),
        ("Ui.AdaptWritingToEachApp", "Adapt writing to each app", "根据应用调整写作风格"),
        ("Ui.AddsAWritingPreferenceAndShows", "Adds a writing preference and shows the last detected process here until exit. Snippets and selection edits keep their own rules.", "添加写作偏好，并临时显示最近识别的进程。快捷短语和选中文字编辑不受影响。"),
        ("Ui.SaveAppUsageInHistory", "Save app usage in History", "在历史记录中保存应用用量"),
        ("Ui.SaveTheMatchedAppStyleOutcome", "Save the matched app, style, outcome, timing and cleanup model usage locally. Unlisted apps count as Other. Turning this off stops new entries. Clear existing data in Privacy.", "本机保存应用、风格、结果、耗时与润色模型用量。未列出的应用归入 Other。关闭后停止新增，可在隐私设置中清除。"),
        ("Ui.KeepDailyReportsFor365Days", "Keep daily reports for 365 days", "保留 365 天每日汇总"),
        ("Ui.KeepTotalsByAppStyleAnd", "Keep totals by app, style and model after history expires. No text or audio. Requires app usage for new entries. Turning this off deletes archived totals.", "历史过期后仍保留按应用、风格和模型汇总的数据，不含文本或录音。新增统计需要开启应用用量。关闭此项会删除归档汇总。"),
        ("Ui.WritingStyles", "Writing styles", "写作风格"),
        ("Ui.EnterProcessNamesSeparatedByCommas", "Enter process names separated by commas. The .exe suffix is optional. Browsers share one style across all sites.", "用英文逗号分隔进程名，可省略 .exe。同一浏览器中的所有网站共用一种风格。"),
        ("Ui.PreviewARuleEGCode", "Preview a rule, e.g. Code.exe", "预览规则，例如 Code.exe"),
        ("Ui.CloudPriceEstimatesUSD", "Cloud price estimates · USD", "云端费用估算 · 美元"),
        ("Ui.UseOneSetOfRatesFor", "Use one set of rates for all cloud models and dates. Leave unknown rates blank. Use a decimal point.", "所有云端模型和日期共用一组单价。未知单价请留空，使用小数点。"),
        ("Ui.AudioHour", "Audio / hour", "每小时音频"),
        ("Ui.Input1MTokens", "Input / 1M tokens", "每百万输入 Token"),
        ("Ui.Output1MTokens", "Output / 1M tokens", "每百万输出 Token"),
        ("Ui.RecentAppUsage", "Recent app usage", "近期应用用量"),
        ("Ui.TopFiveAppsFromRetainedHistory", "Top five apps from retained History, up to 200 entries. Counts reflect initial attempts, excluding retries.", "基于最多 200 条历史记录，展示使用最多的五个应用。仅统计首次尝试。"),
        ("Ui.YourConfiguredProvidersProcessDictationAnd", "Your configured providers process dictation and meeting audio, transcripts, vocabulary and AI requests. Provider retention policies apply.", "听写和会议音频、转写、词库和 AI 请求由你配置的服务处理，数据保留按其政策执行。"),
        ("Ui.UnderstandMyScreen", "Understand my screen", "理解屏幕内容"),
        ("Ui.AllowScreenshotsAppNamesWindowTitles", "Allow screenshots, app names, window titles and selected text to be sent to your AI provider during dictation. Required for editing a selection.", "允许听写时向 AI 服务发送截图、应用名称、窗口标题和选中文字。编辑选中文字需要此权限。"),
        ("Ui.ProtectMyClipboard", "Protect my clipboard", "保护剪贴板"),
        ("Ui.RestoreSupportedFormatsAfterPastingUnless", "Restore supported formats after pasting unless you copy something else. Some formats cannot be restored.", "粘贴后恢复支持的格式。若你复制了新内容则跳过恢复。部分格式无法恢复。"),
        ("Ui.ExcludeAppsFromScreenContextStyles", "Exclude apps from screen context, styles and app usage", "排除以下应用的屏幕上下文、写作风格和用量统计"),
        ("Ui.CommaSeparatedProcessNamesDictationAudio", "Comma-separated process names. Dictation audio and transcripts are still processed.", "输入进程名，以英文逗号分隔。音频和转写仍会正常处理。"),
        ("Ui.DictationHistory", "Dictation history", "听写历史"),
        ("Ui.KeepUpTo200EntriesOlder", "Keep up to 200 entries. Older entries are removed when the limit changes and at startup. Usage totals remain. Failed recordings are cleaned up at startup after 7 days.", "最多保留 200 条。启动或修改期限时清除过期记录，累计统计保留。失败录音超过 7 天后在启动时清理。"),
        ("Ui.NoAgeLimit", "No age limit", "不限时间"),
        ("Ui.7Days", "7 days", "7 天"),
        ("Ui.30Days", "30 days", "30 天"),
        ("Ui.90Days", "90 days", "90 天"),
        ("Ui.ClearDictationData", "Clear dictation data…", "清除听写数据…"),
        ("Ui.LocalFilesOnThisPC", "Local files on this PC", "本机文件"),
        ("Ui.YourAPIKeyEncryptedWithWindows", "• Your API key (encrypted with Windows DPAPI)\n• Dictation history and word counts\n• Meeting notes and transcripts\n\nClearing dictation data does not remove meeting notes or provider records. Delete meetings individually in Notes.", "• API 密钥（Windows DPAPI 加密）\n• 听写记录与字词统计\n• 会议笔记与转写\n\n清除听写数据不会删除会议笔记或服务商记录。请在会议笔记中单独删除会议。"),
    ];

    public static void Apply(bool chinese)
    {
        Chinese = chinese;
        var resources = System.Windows.Application.Current.Resources;
        foreach (var label in Labels)
            resources[label.Key] = chinese ? label.Chinese : label.English;
    }
}

public sealed class HistoryLabelConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is DateTime time)
        {
            var format = parameter as string == "date" || (parameter as string == "recent" && time.Date != DateTime.Today) ? (UiStrings.Chinese ? "M月d日" : "MMM d")
                : UiStrings.Chinese ? "HH:mm" : "h:mm tt";
            return time.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        }
        if (value is not Core.Models.PipelineHistoryItem item) return "";
        if (!UiStrings.Chinese) return item.StatusLabel;
        var status = item.HasError ? "需处理" : item.NeedsPolish ? "原文 · 未润色" : item.Usage is { Outcome: not "Completed" } ? "已恢复" :
            item.LatencyMs > 0 ? $"已完成   ·   处理耗时 {item.LatencyMs / 1000d:0.0} 秒" : "已完成";
        return item.Usage is { } usage ? $"{status}   ·   {usage.App}   ·   {UiStrings.Mode(usage.Mode)}" : status;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
