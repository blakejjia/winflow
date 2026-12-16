using System.IO;
using WinFlow.Core.Models;
using WinFlow.Core.Services;
using Xunit;

namespace WinFlow.Tests.Services;

public class LocalHistoryStoreTests : IDisposable
{
    private readonly string _tempFile = Path.Combine(Path.GetTempPath(), $"winflow-test-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        try { File.Delete(_tempFile); } catch { }
    }

    [Fact]
    public void Search_IncludesOriginalAndPolishedText()
    {
        var item = new PipelineHistoryItem { RawTranscript = "um meet at five", CleanedText = "Meet at 5." };
        Assert.True(item.HasOriginal);
        Assert.True(item.Matches("FIVE"));
        Assert.True(item.Matches("5."));
        Assert.False(item.Matches("six"));
        item.CleanedText = item.RawTranscript;
        Assert.False(item.HasOriginal);
    }

    [Fact]
    public async Task RetentionPreservesTotals_ClearRemovesAllEvenWithPendingWrites()
    {
        var store = new LocalHistoryStore(_tempFile);
        store.Append(new PipelineHistoryItem { Timestamp = DateTime.UtcNow.AddDays(-8), CleanedText = "old" });
        store.Append(new PipelineHistoryItem { CleanedText = "one two", DurationSeconds = 60 });
        store.Append(new PipelineHistoryItem { Timestamp = DateTime.UtcNow.AddDays(-8), CleanedText = "failed", ErrorMessage = "paste failed" });
        await store.ApplyRetentionAsync(7);
        var check = new LocalHistoryStore(_tempFile);
        await check.LoadAsync();
        Assert.Equal("one two", Assert.Single(check.Recent).CleanedText);
        Assert.Equal(3, check.Stats.TotalWords);
        Assert.Equal(2, check.Stats.TotalRuns);
        Assert.Equal(2, check.Stats.DailyWords);
        Assert.Equal(0, check.Stats.EstimatedMinutesSaved);
        store.Append(new PipelineHistoryItem { CleanedText = "pending" });
        await store.ApplyRetentionAsync(0, clear: true);
        await check.LoadAsync();
        Assert.Empty(check.Recent);
        Assert.Equal(0, check.Stats.TotalWords);
    }

    [Fact]
    public async Task WeeklyReport_SurvivesEvictionAndReload_RespectsPrivacyAndPartialPrices()
    {
        var store = new LocalHistoryStore(_tempFile);
        await store.ConfigureReportsAsync(true);
        var today = DateOnly.FromDateTime(DateTime.Today);
        void Add(int age, bool local) => store.Append(new PipelineHistoryItem
        {
            Timestamp = DateTime.Today.AddDays(-age).AddHours(12), CleanedText = "confidential",
            DurationSeconds = 36, LatencyMs = 300,
            Usage = new DictationUsage { App = "Code", Mode = "Code", Local = local, Words = 1,
                Outcome = "Completed", CleanupModel = "test", PromptTokens = 1000, CompletionTokens = 100 }
        });
        Add(366, false);
        Add(8, false);
        Add(2, false);
        for (var i = 0; i < 200; i++) Add(0, true);
        await store.ApplyRetentionAsync(7);
        // Changing retention need not write if all expired raw entries were already evicted.
        Add(9, true);
        await store.ApplyRetentionAsync(7);
        var check = new LocalHistoryStore(_tempFile);
        await check.LoadAsync();
        var data = check.GetDailyUsage();
        Assert.Equal(203, data.Sum(r => r.Attempts));
        var prices = new UsagePrices { SpeechHour = 1, InputMillion = 2, OutputMillion = 5 };
        var report = new UsageReport(data, today.AddDays(-6), today, prices);
        Assert.Equal(201, report.Completed);
        Assert.Equal(0.0125m, report.EstimatedUsd);
        Assert.False(report.Partial);
        Assert.True(new UsageReport(data, report.Start, today, new UsagePrices()).Partial);
        await check.ConfigureReportsAsync(false);
        Assert.Equal(check.Recent.Count, check.GetDailyUsage().Sum(r => r.Attempts));
        await check.ConfigureReportsAsync(true);
        await check.ApplyRetentionAsync(0, clear: true);
        await check.LoadAsync();
        Assert.Empty(check.GetDailyUsage());
        Assert.DoesNotContain("confidential", await File.ReadAllTextAsync(_tempFile));
    }

    [Fact]
    public async Task LegacyLatency_DoesNotAffectNewSpeechRate()
    {
        await File.WriteAllTextAsync(_tempFile, """{"Stats":{"TotalWords":5000,"TotalSpeechSeconds":40}}""");
        var store = new LocalHistoryStore(_tempFile);
        await store.LoadAsync();
        Assert.Equal(0, store.Stats.WordsPerMinute);
        store.Append(new PipelineHistoryItem { CleanedText = "你好世界", DurationSeconds = 60, LatencyMs = 400 });
        Assert.Equal(4, store.Stats.WordsPerMinute);
        Assert.True(store.Stats.UsesCharacters);
        Assert.Equal(5004, store.Stats.TotalWords);
        await store.ApplyRetentionAsync(0, clear: true);
    }

    [Fact]
    public void CountWords_MixedCjkAndLatin()
    {
        Assert.Equal(0, LocalHistoryStore.CountWords(""));
        Assert.Equal(3, LocalHistoryStore.CountWords("hello brave world"));
        Assert.Equal(4, LocalHistoryStore.CountWords("你好世界")); // each CJK char is a word
        Assert.Equal(5, LocalHistoryStore.CountWords("你好 hello brave world"));
    }

    [Fact]
    public void Streak_CountsConsecutiveDaysEndingToday()
    {
        var stats = new UsageStats();
        var today = DateTime.Today;
        stats.ActiveDays.Add(today.ToString("yyyy-MM-dd"));
        stats.ActiveDays.Add(today.AddDays(-1).ToString("yyyy-MM-dd"));
        stats.ActiveDays.Add(today.AddDays(-2).ToString("yyyy-MM-dd"));
        Assert.Equal(3, stats.CurrentStreak);

        // A gap breaks the streak.
        stats.ActiveDays.Add(today.AddDays(-4).ToString("yyyy-MM-dd"));
        Assert.Equal(3, stats.CurrentStreak);
    }

    [Fact]
    public void Streak_YesterdayOnly_IsStillAlive()
    {
        var stats = new UsageStats();
        stats.ActiveDays.Add(DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"));
        Assert.Equal(1, stats.CurrentStreak); // today hasn't been used yet
    }

    [Fact]
    public void Wpm_RequiresEnoughSpeech()
    {
        var stats = new UsageStats { TotalWords = 100, TotalSpeechSeconds = 10 };
        Assert.Equal(0, stats.WordsPerMinute); // too little data to be meaningful

        stats.TotalSpeechSeconds = 120;
        Assert.Equal(50, stats.WordsPerMinute);
    }
}
