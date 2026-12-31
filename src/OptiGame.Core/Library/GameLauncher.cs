using System.Diagnostics;
using System.Text.RegularExpressions;

namespace OptiGame.Core.Library;

/// <summary>How to start a game: a launcher's own address ("uri") or the exe its records name ("exe").</summary>
public sealed record LaunchAction(string Kind, string Target);

/// <summary>Turns a stored action into a start command, and refuses anything it does not recognise.</summary>
public static partial class GameLauncher
{
    [GeneratedRegex(@"\Asteam://rungameid/\d{1,19}\z|\Auplay://launch/\d{1,10}/0\z|" +
        @"\Acom\.epicgames\.launcher://apps/[A-Za-z0-9._%-]+\?action=launch&silent=true\z|" +
        @"\Ashell:AppsFolder\\[A-Za-z0-9._-]+![A-Za-z0-9._-]+\z")]
    private static partial Regex Known();

    /// <summary>Null when there is no safe, known way to start this copy.</summary>
    public static ProcessStartInfo? Command(GameInfo game)
    {
        if (game.Launch is not { } action) return null;
        if (action.Kind == "uri")
            return Known().IsMatch(action.Target) ? new ProcessStartInfo(action.Target) { UseShellExecute = true } : null;
        if (action.Kind != "exe") return null;
        try
        {
            var exe = Path.GetFullPath(action.Target);
            var folder = Path.GetFullPath(game.InstallDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return exe.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe)
                ? new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }
                : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    internal static LaunchAction? Epic(string? ns, string? catalogItem, string? app) =>
        string.IsNullOrEmpty(ns) || string.IsNullOrEmpty(catalogItem) || string.IsNullOrEmpty(app) ? null
            : new("uri", $"com.epicgames.launcher://apps/{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(catalogItem)}%3A{Uri.EscapeDataString(app)}?action=launch&silent=true");
}
