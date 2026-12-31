using System.Text;

namespace OptiGame.Core.Safety;

/// <summary>
/// Writes that survive a crash or power loss. File.WriteAllBytes leaves the data in Windows' cache, so a crash
/// soon after can leave a file of the right length holding only zero bytes. Everything written here is flushed
/// to the disk before the call returns, and a replaced file is written beside the target first.
/// </summary>
internal static class DurableFile
{
    /// <summary>Raised with the path of each file once it is on disk, so tests can check the order of writes.</summary>
    internal static event Action<string>? Flushed;

    /// <summary>Writes a new file, such as a backup. Use Replace for a file that already holds something.</summary>
    public static void Write(string path, byte[] data)
    {
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            stream.Write(data);
            stream.Flush(flushToDisk: true);
        }
        Flushed?.Invoke(path);
    }

    /// <summary>Replaces a file. The new contents are on disk under a temporary name before the move.</summary>
    public static void Replace(string path, byte[] data, string tmpSuffix = ".tmp")
    {
        var tmp = path + tmpSuffix;
        Write(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Text as UTF-8 without a byte order mark, like File.WriteAllText.</summary>
    public static void Replace(string path, string text) => Replace(path, Encoding.UTF8.GetBytes(text));

    /// <summary>Only zero bytes: what a crash during an unflushed write leaves behind. An empty file is not blank.</summary>
    public static bool IsBlank(ReadOnlySpan<byte> data) => data.Length > 0 && data.IndexOfAnyExcept((byte)0) < 0;
}
