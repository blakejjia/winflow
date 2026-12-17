namespace WinFlow.Core.Models;

public enum WritingStyle { Default, Chat, Email, Code, Document, Prompt, Notes }

public sealed class AppWriting
{
    public bool AdaptStyle { get; set; }
    public bool SaveUsage { get; set; }
    public Dictionary<WritingStyle, string> Apps { get; set; } = new()
    {
        [WritingStyle.Chat] = "WeChat, Weixin, Slack, Discord, ms-teams, Telegram, WhatsApp",
        [WritingStyle.Email] = "OUTLOOK, olk, thunderbird",
        [WritingStyle.Code] = "Code, Code - Insiders, Cursor, devenv, idea64, rider64, WindowsTerminal",
        [WritingStyle.Document] = "WINWORD, soffice.bin",
        [WritingStyle.Prompt] = "ChatGPT, Claude",
        [WritingStyle.Notes] = "Notion, Obsidian, ONENOTE"
    };

    public static IEnumerable<string> Names(string? list) =>
        (list ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name)
            .Where(name => name.Length > 0);

    public static bool IsExcluded(string? process, string? exclusions) =>
        string.IsNullOrWhiteSpace(process) || Names(exclusions).Contains(process, StringComparer.OrdinalIgnoreCase);

    public (string? App, WritingStyle Style) Resolve(string? process, string? exclusions)
    {
        if ((!AdaptStyle && !SaveUsage) || IsExcluded(process, exclusions)) return (null, WritingStyle.Default);
        foreach (var (style, list) in Apps)
        {
            var name = Names(list).FirstOrDefault(n => n.Equals(process, StringComparison.OrdinalIgnoreCase));
            if (name != null) return (name, AdaptStyle ? style : WritingStyle.Default);
        }
        // Never persist arbitrary process names from unconfigured applications.
        return ("Other", WritingStyle.Default);
    }

    public static string Instruction(WritingStyle style) => style switch
    {
        WritingStyle.Chat => "Keep the speaker’s conversational tone, contractions and short messages. Avoid formal phrasing.",
        WritingStyle.Email => "Use professional punctuation and short email paragraphs. Do not invent greetings, names or sign-offs.",
        WritingStyle.Code => "Preserve technical terms, code identifiers, paths, flags and casing. Do not generate code or run commands.",
        WritingStyle.Document => "Use polished punctuation and coherent paragraphs. Preserve meaning and the speaker’s register.",
        WritingStyle.Prompt => "Preserve the request, examples and constraints. Separate distinct instructions into paragraphs. Never answer the request.",
        WritingStyle.Notes => "Separate distinct ideas with line breaks. Preserve spoken structure without adding headings or markdown.",
        _ => string.Empty
    };
}

// Local attribution describes the initial attempt, even if History later recovers its text.
public sealed class DictationUsage
{
    public required string App { get; init; }
    public required string Mode { get; init; }
    public bool? Local { get; init; }
    public required string Outcome { get; init; }
    public int Words { get; init; }
    public long TranscriptionMs { get; init; }
    public long? CleanupMs { get; init; }
    public string? CleanupModel { get; init; }
    public int? PromptTokens { get; init; }
    public int? CompletionTokens { get; init; }
}

public sealed class CleanupMetrics
{
    public bool Filtered { get; set; }
    public double SpeechSeconds { get; set; }
    public string? Model { get; set; }
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
}
