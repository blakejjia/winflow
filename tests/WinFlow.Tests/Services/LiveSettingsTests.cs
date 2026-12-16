using System.Net;
using System.Net.Http;
using System.Text;
using WinFlow.Core.Models;
using WinFlow.Core.Services;
using Xunit;

namespace WinFlow.Tests.Services;

public class LiveSettingsTests
{
    private class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath.EndsWith("/chat/completions")
                    ? """{"choices":[{"message":{"content":"local response"}}]}""" : "{\"text\": \"ok\"}", Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task TranscriptionService_ReadsUpdatedApiKey_WithoutRestart()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler);
        var provider = new SettingsProvider(new AppSettings { GroqApiKey = "old-key" });
        var service = new TranscriptionService(http, provider);

        await service.TranscribeAsync(new byte[100]);
        Assert.Equal("old-key", handler.LastRequest!.Headers.Authorization?.Parameter);

        // Simulate the user saving a new key: the provider swaps the live instance.
        provider.Current = new AppSettings { GroqApiKey = "new-key" };

        await service.TranscribeAsync(new byte[100]);
        Assert.Equal("new-key", handler.LastRequest!.Headers.Authorization?.Parameter);

        var profile = provider.Current;
        profile.TranscriptionApiKey = "separate-cloud-key";
        profile.Local = new LocalModels { Enabled = true, ChatModel = "local-chat" };
        Assert.Equal("ok", await service.TranscribeAsync(new byte[100]));
        Assert.Equal("http://127.0.0.1:8000/v1/audio/transcriptions", handler.LastRequest!.RequestUri!.AbsoluteUri);
        Assert.Null(handler.LastRequest.Headers.Authorization);
        var chat = new PostProcessingService(http, provider);
        Assert.Equal("local response", await chat.CleanupTranscriptAsync("hello", "", ""));
        Assert.Equal("http://127.0.0.1:1234/v1/chat/completions", handler.LastRequest!.RequestUri!.AbsoluteUri);
        Assert.Null(handler.LastRequest.Headers.Authorization);
        profile.Local.ChatUrl = "http://localhost.example.com/v1";
        await Assert.ThrowsAsync<InvalidOperationException>(() => chat.CleanupTranscriptAsync("hello", "", ""));
        profile.Local.Enabled = false;
        await service.TranscribeAsync(new byte[100]);
        Assert.Equal("separate-cloud-key", handler.LastRequest!.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task TranscriptionService_EmptyKeyThenSavedKey_StartsWorking()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler);
        var provider = new SettingsProvider(new AppSettings()); // no key at startup
        var service = new TranscriptionService(http, provider);

        var before = await service.TranscribeAsync(new byte[100]);
        Assert.Equal(string.Empty, before);
        Assert.Null(handler.LastRequest); // no request sent without a key

        provider.Current = new AppSettings { GroqApiKey = "entered-later" };
        var after = await service.TranscribeAsync(new byte[100]);
        Assert.Equal("ok", after);
        Assert.Equal("entered-later", handler.LastRequest!.Headers.Authorization?.Parameter);
    }
}
