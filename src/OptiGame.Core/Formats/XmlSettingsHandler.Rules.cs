using System.Globalization;
using OptiGame.Core.Optimize;
using static OptiGame.Core.Optimize.Planner;

namespace OptiGame.Core.Formats;

/// <summary>Rule files can name XML settings as "Root/name": a direct child of the root that holds one plain value.</summary>
internal sealed partial class XmlSettingsHandler : IRuleFormatHandler
{
    public void EditRule(GamePlan plan, OptimizeRequest req, FileEdit edit, IReadOnlyList<RuleValue> values)
    {
        var document = new XmlSettings(edit.Original);
        foreach (var rv in values)
        {
            var locator = "xml|" + rv.Key.Replace('/', '|');
            var old = document.GetRaw(locator);
            if (old is null) { plan.Skipped.Add($"Kept: {rv.Key} (not in {Path.GetFileName(edit.Path)} once, with a plain value)"); continue; }
            var val = rv.Value switch
            {
                bool b when old is "True" or "False" => b ? "True" : "False",
                bool b when old is "true" or "false" => b ? "true" : "false",
                int i => i.ToString(CultureInfo.InvariantCulture),
                string s => s,
                _ => null,
            };
            if (val is null) { plan.Skipped.Add($"Kept: {rv.Key} (rule value does not match its type)"); continue; }
            if (old == val || !Want(plan, req, rv.Id, rv.Category, rv.Key, old, val)) continue;
            if (!document.TrySet(locator, val)) { plan.Skipped.Add($"Kept: {rv.Key} (the new value cannot be written safely)"); continue; }
            edit.Changes.Add(new(rv.Key, old, val) { Id = rv.Id, Category = rv.Category, Locator = locator, OldRaw = old, NewRaw = val });
        }
        edit.Updated = document.ToBytes();
    }
}
