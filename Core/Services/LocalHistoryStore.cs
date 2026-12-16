using System.IO;
using System.Text.Json;
using WinFlow.Core.Models;

namespace WinFlow.Core.Services;

/// <summary>
/// Persists dictation history and lifetime usage stats locally (never uploaded).
/// History keeps the last 200 runs for the reading view; stats accumulate forever
/// so Home can show total words / wpm / streak like a personal writing journal.
/// </summary>
public interface IHistoryStore
{
    IReadOnlyList<PipelineHistoryItem> Recent { get; }
    UsageStats Stats { get; }
    void Append(PipelineHistoryItem item);
    /// <summary>Persists changes to an existing item (e.g. a manual retry recovered its text).</summary>
    void Update(PipelineHistoryItem item);
    Task LoadAsync();
    Task ConfigureReportsAsync(bool keep);
    IReadOnlyList<DailyUsage> GetDailyUsage();
    Task ApplyRetentionAsync(int days, bool clear = false);
}

public class UsageStats
{
    public long TotalWords { get; set; }
    public long TotalRuns { get; set; }
    public DateTime LastUsageDate { get; set; }
    public long DailyWords { get; set; }
    public double EstimatedMinutesSaved => Math.Max(0, (TimedWords ?? 0) / 40d - TotalSpeechSeconds / 60);
    public double TotalSpeechSeconds { get; set; }
    public List<string> ActiveDays { get; set; } = new(); // yyyy-MM-dd, local time

    public long? TimedWords { get; set; }
    public long ChineseCharacters { get; set; }
    public bool UsesCharacters => ChineseCharacters > (TimedWords ?? TotalWords) / 2;
    public int WordsPerMinute =>
        TotalSpeechSeconds > 30 ? (int)Math.Round((TimedWords ?? TotalWords) / (TotalSpeechSeconds / 60.0)) : 0;

    /// <summary>Consecutive days with at least one dictation, ending today or yesterday.</summary>
    public int CurrentStreak
    {
        get
        {
            var days = ActiveDays.ToHashSet();
            var day = DateTime.Today;
            if (!days.Contains(day.ToString("yyyy-MM-dd")))
            {
                day = day.AddDays(-1); // today not used yet: streak may still be alive from yesterday
            }
            int streak = 0;
            while (days.Contains(day.ToString("yyyy-MM-dd")))
            {
                streak++;
                day = day.AddDays(-1);
            }
            return streak;
        }
    }
}

public class LocalHistoryStore : IHistoryStore
{
    private const int MaxItems = 200;
    private readonly string _filePath;
    private readonly SemaphoreSlim _writes = new(1, 1);
    private readonly object _gate = new();
    private List<PipelineHistoryItem> _items = new();
    private UsageStats _stats = new();
    private Dictionary<UsageKey, DailyUsage>? _daily;

    private Dictionary<UsageKey, DailyUsage> SummarizeHistory()
    {
        var days = new Dictionary<UsageKey, DailyUsage>();
        foreach (var item in _items) DailyUsage.Add(days, item);
        return days;
    }

    public IReadOnlyList<DailyUsage> GetDailyUsage()
    {
        lock (_gate)
        {
            var cutoff = DateOnly.FromDateTime(DateTime.Today).AddDays(-364);
            return (_daily ?? SummarizeHistory()).Values.Where(r => r.Key.Day >= cutoff).ToArray();
        }
    }

    private int PruneReports()
    {
        if (_daily == null) return 0;
        var cutoff = DateOnly.FromDateTime(DateTime.Today).AddDays(-364);
        var expired = _daily.Keys.Where(k => k.Day < cutoff).ToArray();
        foreach (var key in expired) _daily.Remove(key);
        return expired.Length;
    }

    public async Task ConfigureReportsAsync(bool keep)
    {
        lock (_gate)
        {
            if (keep == (_daily != null) && PruneReports() == 0) return;
            _daily = keep ? _daily ?? SummarizeHistory() : null;
            PruneReports();
        }
        await SaveAsync(reportErrors: true);
    }
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public LocalHistoryStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WinFlow", "history.json");
    }

    public IReadOnlyList<PipelineHistoryItem> Recent
    {
        get { lock (_gate) return _items.ToList(); }
    }

    public UsageStats Stats
    {
        get { lock (_gate) return _stats; }
    }

    public async Task LoadAsync()
    {
        try
        {
            if (!File.Exists(_filePath)) return;
            var json = await File.ReadAllTextAsync(_filePath);
            var doc = JsonSerializer.Deserialize<StoredHistory>(json);
            if (doc == null) return;
            lock (_gate)
            {
                _items = doc.Items ?? new();
                _daily = doc.Daily?.ToDictionary(r => r.Key);
                _stats = doc.Stats ?? new();
                if (_stats.LastUsageDate == default)
                {
                    _stats.LastUsageDate = DateTime.Today;
                    _stats.DailyWords = _items.Where(i => !i.HasError && i.LocalTime.Date == DateTime.Today)
                        .Sum(i => CountWords(i.DisplayText));
                }
                // Older versions measured processing latency. Keep lifetime counts only.
                if (_stats.TimedWords == null)
                {
                    _stats.TimedWords = 0;
                    _stats.TotalSpeechSeconds = 0;
                }
            }
        }
        catch
        {
            // Corrupt store: start fresh rather than crash the app.
        }
    }

    public void Append(PipelineHistoryItem item)
    {
        lock (_gate)
        {
            if (_daily != null && item.Usage != null)
            {
                DailyUsage.Add(_daily, item);
                PruneReports();
            }
            _items.Insert(0, item);
            if (_items.Count > MaxItems) _items.RemoveRange(MaxItems, _items.Count - MaxItems);

            // Failed runs keep their audio for retry but must not count as dictation stats.
            if (string.IsNullOrEmpty(item.ErrorMessage))
            {
                _stats.TotalRuns++;
                var words = CountWords(item.CleanedText);
                _stats.TotalWords += words;
                var date = item.LocalTime.Date;
                if (date > _stats.LastUsageDate)
                {
                    _stats.DailyWords = 0;
                    _stats.LastUsageDate = date;
                }
                if (date == _stats.LastUsageDate) _stats.DailyWords += words;
                _stats.TimedWords ??= 0;
                if (item.DurationSeconds > 0)
                {
                    _stats.TimedWords += words;
                    _stats.ChineseCharacters += item.CleanedText.Count(c => c is >= '\u4e00' and <= '\u9fff');
                    _stats.TotalSpeechSeconds += item.DurationSeconds;
                }
                var today = item.Timestamp.ToLocalTime().ToString("yyyy-MM-dd");
                if (!_stats.ActiveDays.Contains(today))
                {
                    _stats.ActiveDays.Add(today);
                    if (_stats.ActiveDays.Count > 400) _stats.ActiveDays.RemoveAt(0);
                }
            }
        }
        _ = SaveAsync();
    }

    public void Update(PipelineHistoryItem item)
    {
        lock (_gate)
        {
            var idx = _items.FindIndex(i => i.Id == item.Id);
            if (idx < 0) return;
            _items[idx] = item;
        }
        _ = SaveAsync();
    }

    internal static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        int count = 0;
        bool inWord = false;
        foreach (var ch in text)
        {
            // CJK characters each count as a word; latin runs count per whitespace run.
            if (ch >= 0x4E00 && ch <= 0x9FFF)
            {
                count++;
                inWord = false;
            }
            else if (char.IsWhiteSpace(ch))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                count++;
                inWord = true;
            }
        }
        return count;
    }

    public async Task ApplyRetentionAsync(int days, bool clear = false)
    {
        lock (_gate)
        {
            if (clear)
            {
                _items.Clear();
                _daily?.Clear();
                _stats = new();
            }
            else
            {
                if (days is not (7 or 30 or 90)) return;
                var cutoff = DateTime.UtcNow.AddDays(-days);
                if (_items.RemoveAll(item => item.Timestamp.ToUniversalTime() < cutoff) == 0) return;
            }
        }
        await SaveAsync(reportErrors: true);
    }

    private async Task SaveAsync(bool reportErrors = false)
    {
        await _writes.WaitAsync();
        try
        {
            string json;
            lock (_gate)
            {
                json = JsonSerializer.Serialize(new StoredHistory { Items = _items, Stats = _stats, Daily = _daily?.Values.ToList() }, JsonOptions);
            }
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = _filePath + ".tmp";
            await File.WriteAllTextAsync(tmp, json);
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch when (!reportErrors)
        {
            // An automatic history write must not interrupt dictation.
        }
        finally
        {
            _writes.Release();
        }
    }

    private class StoredHistory
    {
        public List<PipelineHistoryItem>? Items { get; set; }
        public UsageStats? Stats { get; set; }
        public List<DailyUsage>? Daily { get; set; }
    }
}
