using OptiGame.Core.Safety;

namespace OptiGame.Core.Optimize;

public static partial class Planner
{
    /// <summary>A crash can leave a settings file full of zero bytes. Say that, instead of a parser error.</summary>
    static bool SkipBlank(GamePlan plan, string path, byte[] bytes)
    {
        if (!DurableFile.IsBlank(bytes)) return false;
        plan.Skip(SkipKind.Blank,
            $"{Path.GetFileName(path)} is blank (only zero bytes), probably after a crash. " +
            "The game or a backup under History and restore can recreate it.",
            Path.GetDirectoryName(path));
        return true;
    }
}
