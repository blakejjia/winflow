using System.Net;
using System.Net.Http;
using System.Text;
using WinFlow.Core.Models;
using WinFlow.Core.Services;
using Xunit;

namespace WinFlow.Tests.Services;

public class PostProcessingServiceTests
{
    private class MockChatHandler : HttpMessageHandler
    {
        public HttpResponseMessage? FirstResponse { get; set; }
        public int Calls { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }
        public string LastRequestBody { get; private set; } = string.Empty;
        public string ResponseContent { get; set; } = "Hello, world! This is cleaned.";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (++Calls == 1 && FirstResponse != null) return FirstResponse;
            LastRequest = request;
            if (request.Content != null)
            {
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                choices = new[] { new { message = new { content = ResponseContent } } },
                usage = new { prompt_tokens = 101, completion_tokens = 8 }
            });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }

    [Fact]
    public async Task Cleanup_RetriesTransientFailureButHonorsLongRateLimit()
    {
        var handler = new MockChatHandler { FirstResponse = new HttpResponseMessage(HttpStatusCode.BadGateway) };
        using var http = new HttpClient(handler);
        var settings = new AppSettings { GroqApiKey = "test", PostProcessingFallbackModel = "backup" };
        var service = new PostProcessingService(http, settings);
        Assert.Equal(handler.ResponseContent, await service.CleanupTranscriptAsync("hello", "", ""));
        Assert.Equal(2, handler.Calls);
        Assert.Contains("backup", handler.LastRequestBody);

        var busy = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        busy.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
        var limited = new MockChatHandler { FirstResponse = busy };
        using var limitedHttp = new HttpClient(limited);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() =>
            new PostProcessingService(limitedHttp, settings).CleanupTranscriptAsync("hello", "", ""));
        Assert.Equal(1, limited.Calls);
    }

    [Fact]
    public async Task CleanupTranscriptAsync_DictationMode_CallsModelWithStandardPrompt()
    {
        var mockHandler = new MockChatHandler { ResponseContent = "Cleaned transcript text." };
        using var httpClient = new HttpClient(mockHandler);
        var settings = new AppSettings
        {
            GroqApiKey = "gsk_test_key",
            PostProcessingModel = "openai/gpt-oss-20b"
        };

        var service = new PostProcessingService(httpClient, settings);
        var metrics = new CleanupMetrics();
        var result = await service.CleanupTranscriptAsync("um hello world", "", "WinFlow", null,
            CancellationToken.None, WritingStyle.Code, metrics);
        Assert.Equal(101, metrics.PromptTokens);
        Assert.Equal(8, metrics.CompletionTokens);
        Assert.Equal(settings.PostProcessingModel, metrics.Model);

        Assert.Equal("Cleaned transcript text.", result);
        Assert.Contains("RAW_TRANSCRIPTION", mockHandler.LastRequestBody);
        Assert.Contains("um hello world", mockHandler.LastRequestBody);
        Assert.Contains("code identifiers", mockHandler.LastRequestBody);
        Assert.Contains("WinFlow", mockHandler.LastRequestBody);
    }

    [Fact]
    public async Task CleanupTranscriptAsync_EditMode_UsesCommandModePrompt()
    {
        var mockHandler = new MockChatHandler { ResponseContent = "Shortened text" };
        using var httpClient = new HttpClient(mockHandler);
        var settings = new AppSettings
        {
            GroqApiKey = "gsk_test_key",
            PostProcessingModel = "openai/gpt-oss-20b"
        };

        var service = new PostProcessingService(httpClient, settings);
        var result = await service.CleanupTranscriptAsync("make this shorter", "User in editor", "", "A very long sentence here.", CancellationToken.None, WritingStyle.Chat);
        Assert.DoesNotContain("Writing preference", mockHandler.LastRequestBody);

        Assert.Equal("Shortened text", result);
        Assert.Contains("SELECTED_TEXT", mockHandler.LastRequestBody);
        Assert.Contains("A very long sentence here.", mockHandler.LastRequestBody);
        Assert.Contains("VOICE_COMMAND", mockHandler.LastRequestBody);
        Assert.Contains("make this shorter", mockHandler.LastRequestBody);
    }

    [Fact]
    public async Task CleanupTranscriptAsync_EmptyOutputModel_ReturnsEmpty()
    {
        var mockHandler = new MockChatHandler { ResponseContent = "EMPTY" };
        using var httpClient = new HttpClient(mockHandler);
        var settings = new AppSettings { GroqApiKey = "gsk_test_key" };

        var service = new PostProcessingService(httpClient, settings);
        var result = await service.CleanupTranscriptAsync("um uh yeah", "", "", null, CancellationToken.None);

        Assert.Equal(string.Empty, result);
    }
}
