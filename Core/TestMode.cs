namespace Scrapbook.Core;

/// <summary>Whether headless test mode is on (enabled by the local test runner in the Tests\ folder). Always false in the shipped build.</summary>
public static class TestMode
{
    public static bool Active;
}
