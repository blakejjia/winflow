namespace WinFlow.Core.Models;

public sealed class UsagePrices
{
    public decimal? SpeechHour { get; set; }
    public decimal? InputMillion { get; set; }
    public decimal? OutputMillion { get; set; }
}

// No transcript, audio, prompt, title, URL or credential belongs in a daily bucket.
public readonly record struct UsageKey(DateOnly Day, string App, string Mode, string? Model, bool? Local);

public sealed record DailyUsage(UsageKey Key)
{
    public int Attempts { get; init; }
    public int Completed { get; init; }
    public long Words { get; init; }
    public double SpeechSeconds { get; init; }
    public long ProcessingMs { get; init; }
    public long InputTokens { get; init; }
    public long OutputTokens { get; init; }
    public int MissingTokens { get; init; }

    public static void Add(Dictionary<UsageKey, DailyUsage> days, PipelineHistoryItem item)
    {
        if (item.Usage is not { } usage) return;
        var key = new UsageKey(DateOnly.FromDateTime(item.LocalTime), usage.App, usage.Mode, usage.CleanupModel, usage.Local);
        var current = days.GetValueOrDefault(key) ?? new DailyUsage(key);
        var missing = usage.CleanupMs.HasValue && (usage.PromptTokens == null || usage.CompletionTokens == null);
        days[key] = current with
        {
            Attempts = current.Attempts + 1,
            Completed = current.Completed + (usage.Outcome == "Completed" ? 1 : 0),
            Words = current.Words + usage.Words,
            SpeechSeconds = current.SpeechSeconds + Math.Max(0, item.DurationSeconds),
            ProcessingMs = current.ProcessingMs + item.LatencyMs,
            InputTokens = current.InputTokens + (usage.PromptTokens ?? 0),
            OutputTokens = current.OutputTokens + (usage.CompletionTokens ?? 0),
            MissingTokens = current.MissingTokens + (missing ? 1 : 0)
        };
    }
}

public sealed class UsageReport
{
    public DateOnly Start { get; }
    public DateOnly End { get; }
    public DailyUsage[] Rows { get; }
    public long Words => Rows.Sum(r => r.Words);
    public int Attempts => Rows.Sum(r => r.Attempts);
    public int Completed => Rows.Sum(r => r.Completed);
    public double Minutes => Rows.Sum(r => r.SpeechSeconds) / 60;
    public double AverageLatency => Attempts == 0 ? 0 : Rows.Sum(r => r.ProcessingMs) / 1000d / Attempts;
    public decimal? EstimatedUsd { get; }
    public bool Partial { get; }

    public UsageReport(IEnumerable<DailyUsage> days, DateOnly start, DateOnly end, UsagePrices prices)
    {
        Start = start;
        End = end;
        Rows = days.Where(r => r.Key.Day >= start && r.Key.Day <= end).ToArray();
        var cloud = Rows.Where(r => r.Key.Local == false).ToArray();
        var input = cloud.Sum(r => r.InputTokens);
        var output = cloud.Sum(r => r.OutputTokens);
        var seconds = (decimal)cloud.Sum(r => r.SpeechSeconds);
        Partial = Rows.Any(r => r.Key.Local == null) || cloud.Any(r => r.MissingTokens > 0 || r.Attempts > r.Completed)
            || (seconds > 0 && prices.SpeechHour == null)
            || (input > 0 && prices.InputMillion == null) || (output > 0 && prices.OutputMillion == null);
        if ((prices.SpeechHour.HasValue && seconds > 0) || (prices.InputMillion.HasValue && input > 0)
            || (prices.OutputMillion.HasValue && output > 0))
            EstimatedUsd = seconds / 3600m * (prices.SpeechHour ?? 0)
                + (input * (prices.InputMillion ?? 0) + output * (prices.OutputMillion ?? 0)) / 1_000_000m;
        else if (Rows.Length > 0 && Rows.All(r => r.Key.Local == true)) EstimatedUsd = 0;
    }
}
