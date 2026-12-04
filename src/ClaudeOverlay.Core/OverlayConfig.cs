namespace ClaudeOverlay.Core;

public static class OverlayConfig
{
    public const int Port = 47823;
    public static string EventUrl => $"http://localhost:{Port}/event";
}
