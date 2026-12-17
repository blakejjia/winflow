using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace WinFlow.Core.Services;

// Only structured operational fields. Never include request/response bodies or exception messages.
internal static class PipelineLog
{
    private static readonly object Gate = new();
    private static string? _directory;
    private static DateTime _day;
    internal static readonly AsyncLocal<Guid?> Run = new();

    internal static void Initialize()
    {
        _directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinFlow", "Diagnostics");
        Write("app", "started");
    }

    internal static string Failure(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } status } => $"http-{(int)status}",
        HttpRequestException => "network",
        OperationCanceledException or TimeoutException => "timeout",
        InvalidDataException => "empty-response",
        _ => "invalid-response"
    };

    internal static void Write(string stage, string result, string? model = null,
        long? elapsedMs = null, int? attempt = null, double? retryAfterMs = null)
    {
        if (_directory == null) return;
        try
        {
            var utc = DateTime.UtcNow;
            lock (Gate)
            {
                if (_day != utc.Date)
                {
                    Directory.CreateDirectory(_directory);
                    foreach (var file in Directory.EnumerateFiles(_directory, "pipeline-????????.jsonl"))
                        if (File.GetLastWriteTimeUtc(file).Date < utc.Date.AddDays(-6)) File.Delete(file);
                    _day = utc.Date;
                }
                var line = JsonSerializer.Serialize(new { utc, run = Run.Value, stage, result, model, elapsedMs, attempt, retryAfterMs });
                File.AppendAllText(Path.Combine(_directory, $"pipeline-{utc:yyyyMMdd}.jsonl"), line + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
