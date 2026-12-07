using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.Core.Diagnostics;

public sealed record PlannedTweak(Tweak Tweak, string Reason);

public static class Planner
{
    /// <summary>
    /// Picks tweaks for a profile: everything whose MinProfile ≤ profile, plus tweaks recommended by findings
    /// (as long as their risk is acceptable for the profile). Already-applied tweaks are skipped.
    /// A finding never pulls in a tweak labelled <see cref="Impact.Unproven"/> above the chosen profile: the app tells the user
    /// those are optional and to measure first, so they stay an explicit opt-in (the maximum profile, or the switch itself).
    /// </summary>
    public static IReadOnlyList<PlannedTweak> Plan(IEnumerable<Tweak> catalog, IEnumerable<Finding> findings, Profile profile, Func<Tweak, bool> isApplied)
    {
        var maxRisk = profile switch { Profile.Safe => Risk.Low, Profile.Gaming => Risk.Low, _ => Risk.Medium };
        var byFinding = findings.SelectMany(f => f.RecommendedTweaks.Select(id => (id, f.Title))).GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.First().Title);
        var plan = new List<PlannedTweak>();
        foreach (var t in catalog)
        {
            if (t.Risk > maxRisk || isApplied(t)) continue;
            if (byFinding.TryGetValue(t.Id, out var why) && (t.Impact != Impact.Unproven || t.MinProfile <= profile)) plan.Add(new(t, Loc.T("مُوصى به بسبب: ") + why));
            else if (t.MinProfile <= profile) plan.Add(new(t, Loc.F("ضمن ملف «{0}»", profile)));
        }
        return plan;
    }
}
