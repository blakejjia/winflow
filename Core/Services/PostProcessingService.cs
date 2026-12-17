using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using WinFlow.Core.Models;
using WinFlow.Core.Prompts;

namespace WinFlow.Core.Services;

public class PostProcessingService : IPostProcessingService
{
    private readonly HttpClient _httpClient;
    private readonly ISettingsProvider _settingsProvider;

    public PostProcessingService(HttpClient httpClient, AppSettings settings)
        : this(httpClient, new FixedSettingsProvider(settings))
    {
    }

    public PostProcessingService(HttpClient httpClient, ISettingsProvider settingsProvider)
    {
        _httpClient = httpClient;
        _settingsProvider = settingsProvider;
    }

    public async Task<string> CleanupTranscriptAsync(
        string rawTranscript,
        string contextSummary,
        string customVocabulary,
        string? selectedText = null,
        CancellationToken ct = default, WritingStyle style = WritingStyle.Default, CleanupMetrics? metrics = null)
    {
        if (string.IsNullOrWhiteSpace(rawTranscript))
            return string.Empty;

        var settings = _settingsProvider.Current.ForInference();
        var apiKey = settings.GroqApiKey;
        if (!settings.Local.Enabled && string.IsNullOrWhiteSpace(apiKey))
            return rawTranscript;

        var baseUrl = settings.ApiBaseUrl.TrimEnd('/');
        var endpoint = $"{baseUrl}/chat/completions";

        bool isEditMode = !string.IsNullOrWhiteSpace(selectedText);
        string systemPrompt;
        string userMessage;

        if (isEditMode)
        {
            systemPrompt = PromptTemplates.CommandModePrompt;
            userMessage = $"""
SELECTED_TEXT: "{selectedText}"
VOICE_COMMAND: "{rawTranscript}"
CONTEXT: "{contextSummary}"
CUSTOM_VOCABULARY: "{customVocabulary}"
""";
        }
        else
        {
            systemPrompt = PromptTemplates.DefaultSystemPrompt;
            if (style != WritingStyle.Default)
                systemPrompt += "\n\nWriting preference (subject to the hard contract): " + AppWriting.Instruction(style);

            userMessage = $"""
RAW_TRANSCRIPTION: "{rawTranscript}"
CONTEXT: "{contextSummary}"
CUSTOM_VOCABULARY: "{customVocabulary}"
""";
        }

        var primaryModel = !string.IsNullOrWhiteSpace(settings.PostProcessingModel)
            ? settings.PostProcessingModel
            : "openai/gpt-oss-20b";

        var fallbackModel = !string.IsNullOrWhiteSpace(settings.PostProcessingFallbackModel)
            ? settings.PostProcessingFallbackModel
            : "qwen/qwen3.8-27b";

        var budget = TimeSpan.FromSeconds(metrics?.SpeechSeconds >= 30 || rawTranscript.Length >= 300 ? 8 : 5);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(budget);
        var total = System.Diagnostics.Stopwatch.StartNew();
        for (int attempt = 1; ; attempt++)
        {
            var model = attempt == 1 ? primaryModel : fallbackModel;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                deadline.Token.ThrowIfCancellationRequested();
                var text = await CallModelAsync(endpoint, apiKey, model, systemPrompt, userMessage, deadline.Token, metrics);
                deadline.Token.ThrowIfCancellationRequested();
                PipelineLog.Write("cleanup", text.Length == 0 ? "filtered" : "ok", model, timer.ElapsedMilliseconds, attempt);
                return text;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var retryAfter = (ex as CleanupRequestException)?.RetryAfter;
                PipelineLog.Write("cleanup", PipelineLog.Failure(ex), model, timer.ElapsedMilliseconds, attempt, retryAfter?.TotalMilliseconds);
                if (deadline.IsCancellationRequested) throw new TimeoutException("Cleanup timed out.", ex);
                if (attempt >= 2 || !IsTransient(ex)) throw;
                var delay = retryAfter is { TotalSeconds: > 1 } wait ? wait : TimeSpan.FromSeconds(1);
                if (delay + TimeSpan.FromMilliseconds(300) >= budget - total.Elapsed) throw;
                await Task.Delay(delay, deadline.Token);
            }
        }
    }

    private static bool IsTransient(Exception ex) => ex is InvalidDataException or TimeoutException or OperationCanceledException
        or HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
            or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout };

    private sealed class CleanupRequestException(HttpStatusCode status, TimeSpan? retryAfter)
        : HttpRequestException($"Text processing failed (HTTP {(int)status}).", null, status)
    {
        internal TimeSpan? RetryAfter { get; } = retryAfter;
    }

    private async Task<string> CallModelAsync(
        string endpoint,
        string apiKey,
        string model,
        string systemPrompt,
        string userMessage,
        CancellationToken ct, CleanupMetrics? metrics)
    {
        var payload = new
        {
            model,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userMessage }
            },
            temperature = 0.1,
            max_tokens = 2048
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (!string.IsNullOrWhiteSpace(apiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var retry = response.Headers.RetryAfter;
            throw new CleanupRequestException(response.StatusCode, retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow));
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            throw new InvalidDataException("No cleanup result.");
        var content = choices[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString()?.Trim();

        if (metrics != null)
        {
            metrics.Model = model;
            if (doc.RootElement.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                int? Tokens(string key) => usage.TryGetProperty(key, out var value) &&
                    value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count) && count >= 0 ? count : null;
                metrics.PromptTokens = Tokens("prompt_tokens");
                metrics.CompletionTokens = Tokens("completion_tokens");
            }
        }

        if (string.Equals(content, "EMPTY", StringComparison.OrdinalIgnoreCase))
        {
            if (metrics != null) metrics.Filtered = true;
            return string.Empty;
        }

        return string.IsNullOrWhiteSpace(content) ? throw new InvalidDataException("Empty cleanup result.") : content;
    }
}
