using PerfLoop.Core;
namespace PerfLoop.Core.Diagnostics;

public enum HealthLevel { Great, Good, NeedsWork, Poor }
public sealed record Health(int Score, HealthLevel Level, string Headline, string Sub);

/// <summary>One number a non-technical user can read at a glance. Penalties are fixed and documented so the score is explainable.</summary>
public static class HealthScore
{
    public const int CriticalPenalty = 25, WarningPenalty = 10, ActionablePenalty = 4, PendingTweakPenalty = 3, PendingTweakCap = 15;

    public static Health Compute(IEnumerable<Finding> findings, int pendingSafeTweaks)
    {
        int score = 100;
        foreach (var f in findings)
            score -= f.Severity switch
            {
                Severity.Critical => CriticalPenalty,
                Severity.Warning => WarningPenalty,
                _ => f.RecommendedTweaks.Length > 0 && !f.Code.StartsWith("bound.") ? ActionablePenalty : 0,
            };
        score -= Math.Min(PendingTweakCap, pendingSafeTweaks * PendingTweakPenalty);
        score = Math.Clamp(score, 0, 100);
        return score switch
        {
            >= 85 => new(score, HealthLevel.Great, Loc.T("جهازك جاهز للألعاب"), Loc.T("ما لقينا شيء يبطّئك الآن.")),
            >= 65 => new(score, HealthLevel.Good, Loc.T("جهازك جيد، ويمكن تحسينه"), Loc.T("فيه تحسينات آمنة تعطيك ثباتاً أفضل.")),
            >= 40 => new(score, HealthLevel.NeedsWork, Loc.T("جهازك يحتاج تحسين"), Loc.T("في أشياء تبطّئ ألعابك — اضغط «حسّن جهازي».")),
            _ => new(score, HealthLevel.Poor, Loc.T("جهازك فيه مشاكل تبطّئ الألعاب"), Loc.T("ابدأ بالمشاكل الحمراء أدناه.")),
        };
    }
}
