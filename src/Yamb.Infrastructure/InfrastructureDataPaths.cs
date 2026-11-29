namespace Yamb.Infrastructure;

/// <summary>
/// Shared data location. The environment variable override is used by the
/// WPF end-to-end tests so they never touch real player data.
/// </summary>
public static class InfrastructureDataPaths
{
    public const string DataDirectoryEnvironmentVariable = "YAMB_DATA_DIR";

    public static string DataDirectory
    {
        get
        {
            string? overridePath = Environment.GetEnvironmentVariable(DataDirectoryEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(overridePath))
                return overridePath;

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Yamb");
        }
    }
}
