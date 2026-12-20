using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Scripted Nav resolve that auto-confirms a decided Skill Test result so existing
    /// effect tests keep covering penalties / Keep Flying / Full Stop. Live play and
    /// dedicated confirm tests call <see cref="NavResolver.TryResolve"/> without this hook.
    /// </summary>
    internal static class NavSkillTestResolve
    {
        public static bool TryResolve(
            NavResolver resolver,
            GameState game,
            int optionIndex,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null,
            NavResolveChoice? choice = null)
        {
            choice ??= new NavResolveChoice();
            choice.ConfirmSkillResult = true;
            return resolver.TryResolve(game, optionIndex, out resolution, out error, rng, choice);
        }

        public static bool TryAutoResolve(
            NavResolver resolver,
            GameState game,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null,
            NavResolveChoice? choice = null)
        {
            choice ??= new NavResolveChoice();
            choice.ConfirmSkillResult = true;
            return resolver.TryAutoResolve(game, out resolution, out error, rng, choice);
        }
    }
}
