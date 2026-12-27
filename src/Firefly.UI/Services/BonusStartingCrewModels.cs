using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.UI.Services;

public sealed class BonusStartingCrewView
{
    public required string PlayerName { get; init; }
    public required string Prompt { get; init; }
    public required int MaxCards { get; init; }
    public required int MaxTotalCost { get; init; }
    public required IReadOnlyList<BonusStartingCrewCardView> Cards { get; init; }
}

public sealed record BonusStartingCrewCardView(
    string Id,
    string Name,
    int Cost,
    string Planet,
    CardFaceView Face);

public static class BonusStartingCrewBuilder
{
    public static BonusStartingCrewView? From(GameState game)
    {
        if (game.GameOver
            || game.PendingChoice == null
            || !string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.BonusStartingCrew,
                StringComparison.Ordinal)
            || game.Scenario == null)
        {
            return null;
        }

        var cards = new List<BonusStartingCrewCardView>();
        if (game.SupplyDecks != null)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var market in game.SupplyDecks.Markets)
            {
                foreach (var card in market.Deck.Concat(market.Discard))
                {
                    if (card.Kind != SupplyKind.Crew || !seen.Add(card.Id))
                        continue;
                    var face = CardFaceBuilder.FromSupply(game, card.Id);
                    if (face == null)
                        continue;
                    cards.Add(new BonusStartingCrewCardView(
                        card.Id,
                        card.Name,
                        card.Cost,
                        market.Planet,
                        face));
                }
            }
        }

        cards.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return new BonusStartingCrewView
        {
            PlayerName = game.CurrentPlayer.Name,
            Prompt = game.PendingChoice.Prompt ?? SoloStoryRules.BonusCrewPrompt,
            MaxCards = game.Scenario.BonusStartingCrewMaxCards > 0
                ? game.Scenario.BonusStartingCrewMaxCards
                : 4,
            MaxTotalCost = game.Scenario.BonusStartingCrewMaxTotalCost > 0
                ? game.Scenario.BonusStartingCrewMaxTotalCost
                : 1000,
            Cards = cards
        };
    }
}
