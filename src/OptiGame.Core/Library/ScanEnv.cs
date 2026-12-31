using Microsoft.Win32;

namespace OptiGame.Core.Library;

/// <summary>What the launcher scans read from Windows, so tests can hand them a made-up registry and folders.</summary>
public interface IScanEnv
{
    /// <summary>The values of one key, empty when it does not exist. <paramref name="user"/>: HKCU, else HKLM.</summary>
    IReadOnlyDictionary<string, object> Values(bool user, string path);
    IReadOnlyList<string> SubKeys(bool user, string path);
    /// <summary>Roots of the fixed drives.</summary>
    IReadOnlyList<string> Drives { get; }
    string AppData { get; }
    string ProgramData { get; }
}

/// <summary>This PC, read only.</summary>
public sealed class WindowsScanEnv : IScanEnv
{
    static RegistryKey Hive(bool user) => user ? Registry.CurrentUser : Registry.LocalMachine;

    public IReadOnlyDictionary<string, object> Values(bool user, string path)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Hive(user).OpenSubKey(path);
            if (key is null) return values;
            foreach (var name in key.GetValueNames())
                if (key.GetValue(name) is { } value) values[name] = value;
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        return values;
    }

    public IReadOnlyList<string> SubKeys(bool user, string path)
    {
        try
        {
            using var key = Hive(user).OpenSubKey(path);
            return key?.GetSubKeyNames() ?? Array.Empty<string>();
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    public IReadOnlyList<string> Drives
    {
        get
        {
            var roots = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) roots.Add(d.RootDirectory.FullName); }
                catch (IOException) { }
            }
            return roots;
        }
    }

    public string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
}
