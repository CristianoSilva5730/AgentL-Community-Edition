namespace AgentL.Core.Services;

public static class PathResolver
{
    public static string Expand(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return Environment.ExpandEnvironmentVariables(value);
    }

    public static void EnsureParentDirectory(string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
