namespace WinFlow.Core.Models;

public sealed class LocalModels
{
    public bool Enabled { get; set; }
    public string SpeechUrl { get; set; } = "http://127.0.0.1:8000/v1";
    public string ChatUrl { get; set; } = "http://127.0.0.1:1234/v1";
    public string SpeechModel { get; set; } = "whisper-large-v3";
    public string ChatModel { get; set; } = "";
    public string VisionModel { get; set; } = "";

    public static bool ValidEndpoint(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.IsLoopback &&
        uri.Host is "localhost" or "127.0.0.1" or "[::1]" &&
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    public bool Valid() => ValidEndpoint(SpeechUrl) && ValidEndpoint(ChatUrl)
        && !string.IsNullOrWhiteSpace(SpeechModel) && !string.IsNullOrWhiteSpace(ChatModel);
}
