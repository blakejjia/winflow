using System.IO;
using System.Text.Json;
using WinFlow.Core.Models;
using WinFlow.Core.Services;
using WinFlow.WindowsInterops.Context;
using Xunit;

namespace WinFlow.Tests.Services;

public class PrivacyTests
{
    [Fact]
    public void LegacyScreenDefault_IsNotConsent_ExplicitOptInPersists()
    {
        Assert.False(new AppSettings().ContextCaptureEnabled);
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"ContextCaptureEnabled":true}""")!;
        Assert.False(settings.ContextCaptureEnabled);
        settings.ContextCaptureEnabled = true;
        Assert.True(JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!.ContextCaptureEnabled);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("KeepassXC", true)]
    [InlineData("bitwarden", true)]
    [InlineData("editor", false)]
    public void ScreenExclusions_MatchWholeProcessNames(string name, bool expected)
    {
        Assert.Equal(expected, WindowsContextService.IsExcluded(name, " KeePassXC.exe, Bitwarden "));
    }

    [Fact]
    public void ClearPending_ProtectsMeetingAudioAndNewRecordings()
    {
        var dir = Directory.CreateTempSubdirectory("winflow-privacy-");
        try
        {
            var store = new PendingAudioStore(dir.FullName);
            var old = store.Save([1])!;
            var meeting = store.Save([2], "meeting")!;
            var recent = store.Save([3])!;
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(meeting, DateTime.UtcNow.AddDays(-2));
            store.ClearDictations(DateTime.UtcNow.AddDays(-1));
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(meeting));
            Assert.True(File.Exists(recent));
        }
        finally { dir.Delete(true); }
    }
}
