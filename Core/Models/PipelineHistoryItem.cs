namespace WinFlow.Core.Models;

public class PipelineHistoryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string RawTranscript { get; set; } = string.Empty;
    public string CleanedText { get; set; } = string.Empty;
    public string? SelectedText { get; set; }
    public string? ContextSummary { get; set; }
    public double DurationSeconds { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DictationUsage? Usage { get; set; }
    public long LatencyMs { get; set; }
    public bool NeedsPolish { get; set; }
    public bool IsCommandMode { get; set; }
    public string? ErrorMessage { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime LocalTime => Timestamp.ToLocalTime();

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasOriginal => !string.IsNullOrWhiteSpace(RawTranscript) && RawTranscript != DisplayText;

    [System.Text.Json.Serialization.JsonIgnore]
    public string StatusLabel
    {
        get
        {
            var status = HasError ? "Needs attention" : NeedsPolish ? "Raw transcript" : Usage is { Outcome: not "Completed" } ? "Recovered" :
                LatencyMs > 0 ? $"Completed   ·   {LatencyMs / 1000d:0.0} s processing" : "Completed";
            return Usage == null ? status : $"{status}   ·   {Usage.App}   ·   {Usage.Mode}";
        }
    }

    public bool Matches(string query) =>
        Usage?.App.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
        DisplayText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        RawTranscript.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>Full path of the saved WAV for a failed run, kept for manual retry.</summary>
    public string? AudioFilePath { get; set; }

    /// <summary>True when the run failed; drives the error/retry UI in History.</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>True when a failed run can be retried (saved audio or transcript exists).</summary>
    public bool CanRetry => !NeedsPolish && HasError &&
        (!string.IsNullOrWhiteSpace(CleanedText) ||
         !string.IsNullOrWhiteSpace(RawTranscript) ||
         !string.IsNullOrEmpty(AudioFilePath));

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowFull { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowOriginal { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLong => DisplayText.Length > 140 || DisplayText.Count(c => c == '\n') > 3;

    [System.Text.Json.Serialization.JsonIgnore]
    public string Preview => IsLong ? string.Join("\n", DisplayText[..Math.Min(DisplayText.Length, 140)].Split('\n').Take(4)) + "…" : DisplayText;

    /// <summary>The text shown in History: the cleaned result, or the raw transcript for failed runs.</summary>
    public string DisplayText => !string.IsNullOrWhiteSpace(CleanedText) ? CleanedText : RawTranscript;
}
