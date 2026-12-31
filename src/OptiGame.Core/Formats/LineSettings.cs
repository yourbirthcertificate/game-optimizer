using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OptiGame.Core.Optimize;
using static OptiGame.Core.Optimize.Planner;

namespace OptiGame.Core.Formats;

/// <summary>
/// Settings written one to a line, as "name = value;" (libconfig) or "name: value," (RON). Only a name that
/// appears once in the whole file, with a plain true, false or number after it, can be changed. Nothing else moves.
/// </summary>
internal sealed class LineSettingsHandler : IRuleFormatHandler
{
    internal const string Format = "line";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public ISettingsDocument Read(byte[] bytes) => new LineSettings(bytes);

    public void EditRule(GamePlan plan, OptimizeRequest req, FileEdit edit, IReadOnlyList<RuleValue> values)
    {
        var document = new LineSettings(edit.Original);
        foreach (var rv in values)
        {
            var locator = Format + "|" + rv.Key;
            var old = document.GetRaw(locator);
            if (old is null)
            {
                plan.Skipped.Add($"Kept: {rv.Key} (not in {Path.GetFileName(edit.Path)} once, with a plain value)");
                continue;
            }
            var val = Written(rv.Value, old);
            if (val is null) { plan.Skipped.Add($"Kept: {rv.Key} (rule value does not match its type)"); continue; }
            if (old == val || Same(old, val) || !Want(plan, req, rv.Id, rv.Category, rv.Key, old, val)) continue;
            if (!document.TrySet(locator, val)) continue;
            edit.Changes.Add(new(rv.Key, old, val) { Id = rv.Id, Category = rv.Category, Locator = locator, OldRaw = old, NewRaw = val });
        }
        edit.Updated = document.ToBytes();
    }

    /// <summary>The value written the way the old one was, or null when the types differ.</summary>
    static string? Written(object value, string old)
    {
        bool flag = old is "true" or "false";
        return value switch
        {
            bool b when flag => b ? "true" : "false",
            int i when !flag => old.Contains('.') ? i.ToString("0.0", Inv) : i.ToString(Inv),
            double d when !flag && old.Contains('.') => d.ToString("0.0#####", Inv),
            double d when !flag && d == Math.Floor(d) => d.ToString("0", Inv),
            _ => null,
        };
    }

    static bool Same(string a, string b) =>
        double.TryParse(a, NumberStyles.Float, Inv, out var x) && double.TryParse(b, NumberStyles.Float, Inv, out var y) && x == y;
}

internal sealed partial class LineSettings : ISettingsDocument
{
    static readonly UTF8Encoding Utf8 = new(false, true);
    string _text;

    public LineSettings(byte[] bytes)
    {
        if (bytes.Length > 2 * 1024 * 1024) throw new FormatException("The file exceeds the settings size limit.");
        try { _text = Utf8.GetString(bytes); }   // a byte order mark stays in the text, so it is written back
        catch (DecoderFallbackException ex) { throw new FormatException("The file is not valid UTF-8.", ex); }
        if (_text.Contains('\0')) throw new FormatException("The file contains NUL characters.");
    }

    public string? GetRaw(string locator) => Find(locator)?.Value;

    public bool TrySet(string locator, string value)
    {
        if (!Literal().IsMatch(value) || Find(locator) is not { } found) return false;
        _text = string.Concat(_text.AsSpan(0, found.Index), value, _text.AsSpan(found.Index + found.Length));
        return true;
    }

    public byte[] ToBytes() => Utf8.GetBytes(_text);

    Group? Find(string locator)
    {
        if (locator.Split('|') is not [LineSettingsHandler.Format, var key]) return null;
        var lines = Regex.Matches(_text, @"^[ \t]*" + Regex.Escape(key) + @"[ \t]*[:=][ \t]*(?<value>[^\r\n]*?)[ \t]*[;,]?[ \t]*\r?$",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        return lines is [var line] && Literal().IsMatch(line.Groups["value"].Value) ? line.Groups["value"] : null;
    }

    [GeneratedRegex(@"\A(true|false|-?[0-9]+(\.[0-9]+)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Literal();
}
