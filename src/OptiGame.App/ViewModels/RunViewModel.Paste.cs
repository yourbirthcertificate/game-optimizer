using OptiGame.Core;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

/// <summary>One field of pasted requirements, for the person to correct.</summary>
public sealed class PasteField : Observable
{
    string _value = "";

    public PasteField(string key, string value, bool guessed) => (Key, _value, Guessed) = (key, value, guessed);

    public string Key { get; }
    public string Label => Key switch
    {
        "os" => "Windows", "cpu" => "Processor", "gpu" => "Graphics", "ram" => "Memory",
        "vram" => "Video memory", "directx" => "DirectX", _ => "Storage",
    };
    public string Value { get => _value; set => Set(ref _value, value); }
    public bool Guessed { get; }
}

public sealed partial class RunViewModel
{
    string _pasteTitle = "", _pasteText = "", _pasteStatus = "", _unused = "";
    string _rawMinimum = "", _rawRecommended = "";
    IReadOnlyList<PasteField> _minimum = Array.Empty<PasteField>(), _recommended = Array.Empty<PasteField>();

    public string PasteTitle { get => _pasteTitle; set => Set(ref _pasteTitle, value); }
    public string PasteText { get => _pasteText; set => Set(ref _pasteText, value); }
    public string PasteStatus { get => _pasteStatus; private set { if (Set(ref _pasteStatus, value)) Raise(nameof(HasPasteStatus)); } }
    public bool HasPasteStatus => PasteStatus.Length > 0;
    public string PasteUnused { get => _unused; private set { if (Set(ref _unused, value)) Raise(nameof(HasPasteUnused)); } }
    public bool HasPasteUnused => PasteUnused.Length > 0;
    public IReadOnlyList<PasteField> PasteMinimum { get => _minimum; private set { if (Set(ref _minimum, value)) Raise(nameof(HasReview)); } }
    public IReadOnlyList<PasteField> PasteRecommended { get => _recommended; private set => Set(ref _recommended, value); }
    public bool HasReview => PasteMinimum.Count > 0;

    public void ReadPaste()
    {
        PasteUnused = "";
        var (min, rec) = Pasted.Read(PasteText);
        if ((min?.Fields.Count ?? 0) + (rec?.Fields.Count ?? 0) == 0)
        {
            PasteStatus = "No requirements were found in that text.";
            PasteMinimum = PasteRecommended = Array.Empty<PasteField>();
            return;
        }

        static List<PasteField> Rows(PasteRead? read) => Pasted.Fields
            .Select(key => new PasteField(key, read?.Fields.GetValueOrDefault(key) ?? "", read?.Uncertain.Contains(key) == true)).ToList();

        (_rawMinimum, _rawRecommended) = (min?.Raw ?? "", rec?.Raw ?? "");
        PasteRecommended = Rows(rec);
        PasteMinimum = Rows(min);
        var unused = (min?.Unused ?? new()).Concat(rec?.Unused ?? new()).ToList();
        PasteUnused = unused.Count > 0 ? "Not used: " + string.Join(" / ", unused) : "";
        PasteStatus = "Check what was read and fix anything that is wrong. Empty fields are not checked.";
    }

    public async Task ComparePasteAsync()
    {
        static PastedLevel Level(IReadOnlyList<PasteField> fields, string raw) =>
            new(fields.Where(f => f.Value.Trim().Length > 0).ToDictionary(f => f.Key, f => f.Value.Trim()), raw);

        var minimum = Level(PasteMinimum, _rawMinimum);
        var recommended = Level(PasteRecommended, _rawRecommended);
        if (minimum.Fields.Count == 0 && recommended.Fields.Count == 0)
        {
            PasteStatus = "Fill in at least one field.";
            return;
        }

        var title = PasteTitle.Trim().Length > 0 ? PasteTitle.Trim() : "Pasted game";
        var request = ++_pick;
        var choice = Choice;
        _again = ComparePasteAsync;
        try
        {
            var pc = await PcAsync(choice.Build);
            if (request != _pick) return;
            var report = SpecReport.FromLevels(pc, Pasted.Level(minimum), Pasted.Level(recommended), installed: false);
            ShowPasted(new(report, title, null, "your pasted text"), tab: 2);
            Verdict.CheckedFor = CheckedFor(choice);
            CanSave(title, minimum, recommended);
        }
        catch (Exception e)
        {
            if (request == _pick) PasteStatus = "The check did not finish: " + e.Message;
        }
    }
}
