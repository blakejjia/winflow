namespace WinFlow.Core.Context;

public class AppContextSnapshot
{
    public IntPtr Hwnd { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;
    public string? SelectedText { get; set; }
    public bool IsElevated { get; set; }
    public string? ScreenshotBase64Jpeg { get; set; }

    public bool HasSelectedText => !string.IsNullOrWhiteSpace(SelectedText);
}

public interface IContextService
{
    Task<AppContextSnapshot> CaptureContextSnapshotAsync(bool captureScreenshot = false, int maxDimension = 1024);
}
