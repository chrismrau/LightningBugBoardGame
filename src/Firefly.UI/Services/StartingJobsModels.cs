using Firefly.Core.State;

namespace Firefly.UI.Services;

public sealed class StartingJobsDiscardView
{
    public required string PlayerId { get; init; }
    public required string PlayerName { get; init; }
    public required int HandLimit { get; init; }
    public required string Prompt { get; init; }
    public required IReadOnlyList<StartingJobCardView> Jobs { get; init; }
}

public sealed class StartingJobCardView
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ContactName { get; init; }
    public required CardFaceView Face { get; init; }
}

public static class StartingJobsDiscardBuilder
{
    public static StartingJobsDiscardView? From(GameState game)
    {
        if (game.GameOver
            || game.PendingChoice == null
            || !string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.StartingJobDiscard,
                StringComparison.Ordinal))
        {
            return null;
        }

        var player = game.GetPlayer(game.PendingChoice.PlayerId);
        var jobs = new List<StartingJobCardView>();
        foreach (var id in player.JobHand)
        {
            var face = CardFaceBuilder.FromJob(game, id);
            if (face == null)
                continue;
            jobs.Add(new StartingJobCardView
            {
                Id = id,
                Name = face.Title,
                ContactName = face.Subtitle ?? "",
                Face = face
            });
        }

        return new StartingJobsDiscardView
        {
            PlayerId = player.Id,
            PlayerName = player.Name,
            HandLimit = player.JobHandLimit,
            Prompt = game.PendingChoice.Prompt
                ?? StartingJobsRules.DiscardPrompt,
            Jobs = jobs
        };
    }
}
