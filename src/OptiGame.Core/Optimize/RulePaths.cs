using OptiGame.Core.Library;
using OptiGame.Core.Library.ConfigDiscovery;

namespace OptiGame.Core.Optimize;

public static partial class RuleSet
{
    internal static Func<string?> SteamRoot { get; set; } = LibraryScanner.SteamRoot;

    /// <summary>
    /// {steamid} and {steamuserdata} are filled in only when exactly one Steam account has signed in on this PC.
    /// Otherwise they stay in the path, and the rule file is skipped with a reason.
    /// </summary>
    static string ExpandSteam(string path)
    {
        if (path.Contains("{steamid}", StringComparison.OrdinalIgnoreCase) && SteamConfigAccount.SingleSteamId(SteamRoot) is { } id)
            path = path.Replace("{steamid}", id, StringComparison.OrdinalIgnoreCase);
        if (path.Contains("{steamuserdata}", StringComparison.OrdinalIgnoreCase) && SteamRoot() is { } root &&
            SteamConfigAccount.SingleUserdataId(root) is { } account)
            path = path.Replace("{steamuserdata}", System.IO.Path.Combine(root, "userdata", account), StringComparison.OrdinalIgnoreCase);
        return path;
    }

    internal static bool NeedsSteamAccount(string path) => path.Contains("{steam", StringComparison.OrdinalIgnoreCase);
}
