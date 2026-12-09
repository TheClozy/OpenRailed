namespace OpenRailed.GameAdapter;

internal static class InstallationCleanup
{
    internal static void DeletePrevious(string path)
    {
        try { Directory.Delete(path, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
