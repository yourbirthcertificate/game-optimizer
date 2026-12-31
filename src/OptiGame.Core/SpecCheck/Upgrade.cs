namespace OptiGame.Core.SpecCheck;

public enum UpgradeChange { NewlyRecommended, NewlyMinimum, NowMet, Borderline, StillBelow, Worse, Incomplete, NoChange }

/// <summary>
/// What an upgrade changes for one game. Port of Game Spec Check's planner.py. Only definite results count:
/// a game that cannot be fully checked with the new parts is incomplete, never a gain.
/// </summary>
public static class Upgrade
{
    public static UpgradeChange Compare(SpecReport before, SpecReport after)
    {
        static LevelVerdict? Base(SpecReport r) => (r.Minimum ?? r.Recommended)?.Verdict;
        LevelVerdict? was = Base(before), now = Base(after), wasRec = before.Recommended?.Verdict, nowRec = after.Recommended?.Verdict;

        if (now is null or LevelVerdict.Partial or LevelVerdict.Unknown) return UpgradeChange.Incomplete;
        if (now == LevelVerdict.Fail) return was is LevelVerdict.Pass or LevelVerdict.Close ? UpgradeChange.Worse : UpgradeChange.StillBelow;
        if (nowRec == LevelVerdict.Pass && wasRec is LevelVerdict.Fail or LevelVerdict.Close) return UpgradeChange.NewlyRecommended;
        if (now == LevelVerdict.Pass && was is LevelVerdict.Fail or LevelVerdict.Close) return UpgradeChange.NewlyMinimum;
        if (now == LevelVerdict.Pass && was is null or LevelVerdict.Partial or LevelVerdict.Unknown) return UpgradeChange.NowMet;
        // Checked before "borderline": a game that was fine here has lost something.
        if (now == LevelVerdict.Close) return was == LevelVerdict.Pass ? UpgradeChange.Worse : UpgradeChange.Borderline;
        if ((was == LevelVerdict.Pass && now != LevelVerdict.Pass) || (wasRec == LevelVerdict.Pass && nowRec != LevelVerdict.Pass))
            return UpgradeChange.Worse;
        return UpgradeChange.NoChange;
    }

    public static string Words(UpgradeChange change) => change switch
    {
        UpgradeChange.NewlyRecommended => "Now meets recommended",
        UpgradeChange.NewlyMinimum => "Now meets the minimum",
        UpgradeChange.NowMet => "Now checks out",
        UpgradeChange.Borderline => "Only just meets it",
        UpgradeChange.StillBelow => "Still below",
        UpgradeChange.Worse => "Worse than this PC",
        UpgradeChange.Incomplete => "Not fully checked",
        _ => "Same specs met",
    };
}
