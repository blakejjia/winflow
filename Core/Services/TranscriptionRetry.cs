using System.Net;
using System.Net.Http;

namespace WinFlow.Core.Services;

internal sealed class TranscriptionException(string message, HttpStatusCode status, TimeSpan? retryAfter)
    : HttpRequestException(message, null, status)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>
/// Retries a transcription request up to three attempts with short backoffs
/// (0.5s after the first failure, 2s after the second). Cancellation is never
/// retried — Escape or a superseding run must stop immediately. After the third
/// failure the exception propagates so the caller can keep the audio for a
/// manual retry instead of losing the recording.
/// </summary>
public static class TranscriptionRetry
{
    public const int MaxAttempts = 3;

    /// <summary>Delays between attempts; internal setter exists for tests.</summary>
    internal static TimeSpan[] RetryDelays { get; set; } =
    {
        TimeSpan.FromMilliseconds(500),
        TimeSpan.FromSeconds(2)
    };

    public static async Task<string> RunAsync(
        Func<CancellationToken, Task<string>> attempt,
        CancellationToken ct = default)
    {
        for (int i = 0; ; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return await attempt(ct);
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested && ex.InnerException is TimeoutException)
            {
                if (i >= RetryDelays.Length) throw new TimeoutException("Transcription timed out.", ex);
                await Task.Delay(RetryDelays[i], ct);
            }
            catch (HttpRequestException ex) when (i < RetryDelays.Length &&
                (ex.StatusCode is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
                    or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway
                    or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
            {
                var delay = RetryDelays[i];
                if (ex is TranscriptionException { RetryAfter: { } wait } && wait > delay)
                {
                    if (wait > TimeSpan.FromSeconds(30)) throw;
                    delay = wait;
                }
                await Task.Delay(delay, ct);
            }
        }
    }
}
