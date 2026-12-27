using Firefly.Core.Abilities;
using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Movement;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// In-process hotseat session. Designed so a future SignalR room registry
/// can hold one of these (or the same interface) per lobby code.
/// </summary>
public sealed class HotseatGameSession : IGameSession
{
    public const string DefaultStartSectorId = "alliance-lux-r1-01"; // Persephone
    /// <summary>Wanted Men placeholder until the player picks a Sector outside Alliance Space.</summary>
    public const string WantedMenStartSectorId = "border-red-sun-r3-08"; // Space Bazaar
    public const string WantedMenSecondStartSectorId = "border-heinlein-r1-02"; // Silverhold
    public const string DefaultLeaderId = "leader_malcolm";
    public const string DefaultShipId = "ship_serenity";

    /// <summary>Second smoke seat — Santo / Zoe / next core Firefly (Yun Qi).</summary>
    public const string SecondStartSectorId = "alliance-qin-shi-huang-r1-01"; // Santo
    public const string SecondLeaderId = "leader_zoe_jetwash";
    public const string SecondShipId = "ship_yun-qi";

    private readonly object _gate = new();
    private GameState _game;
    private string _scenarioCardId = SmokeScenarios.DefaultId;
    private bool _useBlueSun;
    private bool _useBountyDeck;
    private bool _useKalidasa;
    private int _seatCount = 1;
    private string? _selectedSectorId;
    private string? _stagedNpcDestinationSectorId;
    private string? _stagedShipNudgeViaSectorId;
    private MovementEngine _movement = null!;
    private FlyAction _fly = null!;
    private NavResolver _nav = null!;
    private DealAction _deal = null!;
    private BuyAction _buy = null!;
    private ShoreLeaveAction _shore = null!;
    private MoraleBoosterAction _morale = null!;
    private PoachAction _poach = null!;
    private WorkAction _work = null!;
    private MisbehaveResolver _misbehave = null!;
    private GoalWorkAction _goals = null!;
    private BountyAction _bounty = null!;
    private PiracyAction _piracy = null!;
    private readonly IRng _rng;

    private sealed class DealStagedJob
    {
        public required JobCard Job { get; init; }
        public required bool FromDiscard { get; init; }
    }

    private List<DealStagedJob>? _dealStaging;
    private string? _dealStagingContact;
    private List<string>? _dealStagingKeepIds;

    private sealed class BuyStagedCard
    {
        public required SupplyCard Card { get; init; }
        public required bool FromDiscard { get; init; }
    }

    private List<BuyStagedCard>? _buyStaging;
    private string? _buyStagingPlanet;

    public HotseatGameSession(IRng? rng = null)
    {
        _rng = rng ?? new SystemRng(Environment.TickCount);
        _game = CreateGame(_scenarioCardId, _useBlueSun, _useBountyDeck, _useKalidasa, _seatCount);
        WireEngines(_game);
    }

    public event Action? Changed;

    public GameState Game
    {
        get { lock (_gate) return _game; }
    }

    public string ScenarioCardId
    {
        get { lock (_gate) return _scenarioCardId; }
    }

    public bool UseBlueSun
    {
        get { lock (_gate) return _useBlueSun; }
    }

    public bool UseBountyDeck
    {
        get { lock (_gate) return _useBountyDeck; }
    }

    public bool UseKalidasa
    {
        get { lock (_gate) return _useKalidasa; }
    }

    public bool UseOperativesCorvette
    {
        get { lock (_gate) return _useKalidasa; }
    }

    public int SeatCount
    {
        get { lock (_gate) return _seatCount; }
    }

    public string? SelectedSectorId
    {
        get { lock (_gate) return _selectedSectorId; }
    }

    public string? StagedNpcDestinationSectorId
    {
        get { lock (_gate) return _stagedNpcDestinationSectorId; }
    }

    public string? StagedShipNudgeViaSectorId
    {
        get { lock (_gate) return _stagedShipNudgeViaSectorId; }
    }

    public DrawnNav? NavFaceUp
    {
        get { lock (_gate) return _nav.FaceUp; }
    }

    public SkillCheckResult? LastNavSkillCheck
    {
        get { lock (_gate) return _nav.LastSkillCheck; }
    }

    public string? LastNavSkillBandText
    {
        get { lock (_gate) return _nav.LastSkillBandText; }
    }

    public MovementEngine Movement
    {
        get { lock (_gate) return _movement; }
    }

    public IReadOnlyList<DealConsideredJobView>? DealConsideredJobs
    {
        get
        {
            lock (_gate)
            {
                if (_dealStaging == null || _dealStaging.Count == 0)
                    return null;
                return _dealStaging
                    .Select(s => new DealConsideredJobView(
                        s.Job.Id,
                        s.Job.Name,
                        s.Job.Legal,
                        s.Job.Immoral,
                        s.Job.PayBase != null ? $"${s.Job.PayBase:N0}" : s.Job.PayRaw,
                        s.FromDiscard))
                    .ToList();
            }
        }
    }

    public IReadOnlyList<BuyConsideredCardView>? BuyConsideredCards
    {
        get
        {
            lock (_gate)
            {
                if (_buyStaging == null || _buyStaging.Count == 0)
                    return null;
                var player = _game.CurrentPlayer;
                return _buyStaging
                    .Select(s => new BuyConsideredCardView(
                        s.Card.Id,
                        s.Card.Name,
                        s.Card.Kind,
                        s.Card.Cost,
                        EffectiveBuyCost(player, s.Card),
                        PortraitForSupply(s.Card),
                        s.FromDiscard))
                    .ToList();
            }
        }
    }

    public void StartNew(
        string scenarioCardId,
        bool useBlueSun = false,
        bool useBountyDeck = false,
        bool useKalidasa = false,
        int seatCount = 1)
    {
        if (string.IsNullOrWhiteSpace(scenarioCardId))
            throw new ArgumentException("Scenario id is required.", nameof(scenarioCardId));
        if (seatCount is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(seatCount), "Hotseat smoke supports 1 or 2 seats.");
        // Printed Story Card: "1 Hour, Solo Play"
        if (string.Equals(scenarioCardId, "scenario_awful-lonely-in-the-big-black", StringComparison.Ordinal))
            seatCount = 1;

        lock (_gate)
        {
            _scenarioCardId = scenarioCardId;
            _useBlueSun = useBlueSun;
            _useBountyDeck = useBountyDeck;
            _useKalidasa = useKalidasa;
            _seatCount = seatCount;
            _selectedSectorId = null;
            _stagedNpcDestinationSectorId = null;
            _stagedShipNudgeViaSectorId = null;
            ClearDealStaging();
            CancelBuyConsiderUnlocked();
            _game = CreateGame(scenarioCardId, useBlueSun, useBountyDeck, useKalidasa, seatCount);
            WireEngines(_game);
        }

        Changed?.Invoke();
    }

    public void SelectSector(string? sectorId)
    {
        lock (_gate)
        {
            _selectedSectorId = sectorId;
        }
        Changed?.Invoke();
    }

    public bool TryStageNpcDestination(string sectorId, out string? error)
    {
        error = null;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (!NpcSectorPick.IsActive(_game))
            {
                error = "No NPC sector destination choice is pending.";
                return false;
            }

            var legal = NpcSectorPick.LegalSectorIds(_game);
            if (legal.Count > 0
                && !legal.Contains(sectorId, StringComparer.OrdinalIgnoreCase))
            {
                error = "Not a legal destination for this NPC ship move.";
                return false;
            }

            _stagedNpcDestinationSectorId = sectorId;
            _selectedSectorId = sectorId;
        }
        Changed?.Invoke();
        return true;
    }

    public void ClearStagedNpcDestination()
    {
        lock (_gate)
        {
            if (_game.GameOver)
                return;
            if (_stagedNpcDestinationSectorId == null)
                return;
            _stagedNpcDestinationSectorId = null;
        }
        Changed?.Invoke();
    }

    public bool TryStageShipNudgeHop(string sectorId, out string? error)
    {
        error = null;
        var notify = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (!ShipNudgePick.IsActive(_game))
            {
                error = "No ship-nudge choice is pending.";
                return false;
            }

            var legal = ShipNudgePick.LegalSectorIds(
                _game, _nav.FaceUp, _stagedShipNudgeViaSectorId);
            if (legal.Count > 0
                && !legal.Contains(sectorId, StringComparer.OrdinalIgnoreCase))
            {
                error = string.IsNullOrWhiteSpace(_stagedShipNudgeViaSectorId)
                    ? "Not a legal via Sector for this ship nudge."
                    : "Not a legal destination for this ship nudge.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(_stagedShipNudgeViaSectorId))
            {
                _stagedShipNudgeViaSectorId = sectorId;
                _selectedSectorId = sectorId;
                notify = true;
            }
            else
            {
                var via = _stagedShipNudgeViaSectorId!;
                var submission = new ChoiceSubmission
                {
                    Values = new[] { via, sectorId },
                    // Options list via sectors — satisfy GameState Options check with via.
                    Value = via,
                    SelectedOptionId = via
                };
                var ok = NavChoiceResume.TryResume(_game, _nav, submission, _rng, out error);
                if (!ok)
                {
                    // Hard failure (illegal path / submit) — keep via staged for another dest click.
                    return false;
                }
                _stagedShipNudgeViaSectorId = null;
                _selectedSectorId = sectorId;
                notify = true;
            }
        }
        if (notify)
            Changed?.Invoke();
        return true;
    }

    public void ClearStagedShipNudge()
    {
        lock (_gate)
        {
            if (_game.GameOver)
                return;
            if (_stagedShipNudgeViaSectorId == null)
                return;
            _stagedShipNudgeViaSectorId = null;
        }
        Changed?.Invoke();
    }

    public void EndTurn()
    {
        lock (_gate)
        {
            if (_game.GameOver)
                return;
            CancelDealConsiderUnlocked();
            CancelBuyConsiderUnlocked();
            DiscardFaceUpNavIfAny();
            _stagedNpcDestinationSectorId = null;
            _stagedShipNudgeViaSectorId = null;
            _game.EndTurn();
            _nav = new NavResolver();
        }
        Changed?.Invoke();
    }

    public bool TrySubmitChoice(ChoiceSubmission submission, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            var kind = _game.PendingChoice?.Kind;
            if (string.Equals(kind, PendingChoiceKinds.BonusStartingCrew, StringComparison.Ordinal))
            {
                ok = SoloStoryRules.TryResumeBonusCrew(_game, submission, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (string.Equals(kind, PendingChoiceKinds.SoloGoalPick, StringComparison.Ordinal))
            {
                ok = SoloStoryRules.TryResumeGoalPick(_game, submission, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (string.Equals(kind, PendingChoiceKinds.StartingJobDiscard, StringComparison.Ordinal))
            {
                ok = StartingJobsRules.TryResume(_game, submission, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (WantedMenRules.OwnsStartPick(_game))
            {
                ok = WantedMenRules.TryResumeStartPick(_game, submission, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (WantedMenRules.OwnsNabbedPending(_game))
            {
                ok = WantedMenRules.TryResumeNabbed(_game, submission, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (string.Equals(kind, PendingChoiceKinds.DealSellParts, StringComparison.Ordinal))
            {
                // Staged Consider cards are already off the deck — finish via TryDealFromConsidered.
                if (_dealStaging != null && !string.IsNullOrWhiteSpace(_dealStagingContact))
                    ok = TryResumeDealSellPartsWithStaging(submission, out error);
                else
                    ok = _deal.TryResumeDealSellParts(_game, submission, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (string.Equals(kind, PendingChoiceKinds.HavenFuelAmount, StringComparison.Ordinal))
            {
                ok = _shore.TryResumeHavenFuel(_game, submission, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (string.Equals(kind, PendingChoiceKinds.MoraleBoosterTarget, StringComparison.Ordinal))
            {
                ok = _morale.TryResume(_game, submission, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (_piracy.OwnsPending(_game))
            {
                ok = _piracy.TryResume(_game, submission, _rng, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (_bounty.OwnsPending(_game))
            {
                ok = _bounty.TryResume(_game, submission, _rng, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (MisbehaveChoiceResume.OwnsPendingChoice(_game))
            {
                ok = MisbehaveChoiceResume.TryResume(
                    _game, _misbehave, _work, _goals, submission, _rng, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else if (IsAlertTokenChoice(kind))
            {
                ok = AlertTokenResolver.TryResume(_game, submission, _rng, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else
            {
                ok = NavChoiceResume.TryResume(_game, _nav, submission, _rng, out error);
                suspended = !ok && _game.PendingChoice != null;
            }

            if (ok || !NpcSectorPick.IsActive(_game))
                _stagedNpcDestinationSectorId = null;
            if (ok || !ShipNudgePick.IsActive(_game))
                _stagedShipNudgeViaSectorId = null;
            SoloStoryRules.AfterTableSettled(_game);
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TrySeedPendingChoice(PendingChoice choice, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _game.TrySetPendingChoice(choice, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryMosey(string toSectorId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _fly.TryMosey(_game, _game.CurrentPlayer.Id, toSectorId, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryFullBurn(IReadOnlyList<string> path, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _fly.TryFullBurn(_game, _game.CurrentPlayer.Id, path, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryFullBurnTo(string toSectorId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _fly.TryFullBurnTo(_game, _game.CurrentPlayer.Id, toSectorId, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryStartFullBurn(out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _fly.TryStartFullBurn(_game, _game.CurrentPlayer.Id, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryFullBurnHop(string toSectorId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _fly.TryFullBurnHop(_game, _game.CurrentPlayer.Id, toSectorId, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryStopFullBurn(out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _fly.TryStopFullBurn(_game, _game.CurrentPlayer.Id, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryDrawNav(out string? error)
    {
        error = null;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            try
            {
                if (_nav.FaceUp != null)
                {
                    error = "A Nav card is already face up — resolve it first.";
                    return false;
                }
                if (_game.PendingNavDraws.Count == 0)
                {
                    error = "No pending Nav draws.";
                    return false;
                }
                _nav.DrawNext(_game);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
        Changed?.Invoke();
        return true;
    }

    public bool TryResolveNavOption(int optionIndex, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _nav.TryResolve(_game, optionIndex, out _, out error, _rng);
            // TryResolve returns false when it suspends into PendingChoice; still notify UI.
            suspended = !ok && _game.PendingChoice != null;
            SoloStoryRules.AfterTableSettled(_game);
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryDeal(DealRequest request, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            CancelDealConsiderUnlocked();
            ok = _deal.TryDeal(_game, _game.CurrentPlayer.Id, request, out _, out error);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryDealConsiderFromDiscard(string contactName, string jobId, out string? error)
    {
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (!TryGetDealContact(contactName, out var contact, out var deck, out var limit, out error))
                return false;
            EnsureDealStaging(contact.Name);
            if (_dealStaging!.Count >= limit)
            {
                error = $"May consider at most {limit} job(s) with this Contact.";
                return false;
            }
            if (_dealStaging.Any(s => string.Equals(s.Job.Id, jobId, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"'{jobId}' is already in the Consider set.";
                return false;
            }
            if (!deck.TryTakeFromDiscard(jobId, out var job))
            {
                error = $"Job '{jobId}' is not in {contact.Name}'s discard pile.";
                return false;
            }
            _dealStaging.Add(new DealStagedJob { Job = job, FromDiscard = true });
            error = null;
        }
        Changed?.Invoke();
        return true;
    }

    public bool TryDealConsiderDraw(string contactName, out string? error)
    {
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (!TryGetDealContact(contactName, out var contact, out var deck, out var limit, out error))
                return false;
            EnsureDealStaging(contact.Name);
            if (_dealStaging!.Count >= limit)
            {
                error = $"May consider at most {limit} job(s) with this Contact.";
                return false;
            }
            var drawn = deck.DrawConsider(1);
            if (drawn.Count == 0)
            {
                error = $"{contact.Name}'s job deck is empty.";
                return false;
            }
            _dealStaging.Add(new DealStagedJob { Job = drawn[0], FromDiscard = false });
            error = null;
        }
        Changed?.Invoke();
        return true;
    }

    public bool TryDealConsiderRemove(string jobId, out string? error)
    {
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (_dealStaging == null || string.IsNullOrWhiteSpace(_dealStagingContact))
            {
                error = "No Deal Consider is staged.";
                return false;
            }
            var idx = _dealStaging.FindIndex(s =>
                string.Equals(s.Job.Id, jobId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                error = $"'{jobId}' is not in the Consider set.";
                return false;
            }
            var staged = _dealStaging[idx];
            if (!staged.FromDiscard)
            {
                error = "Deck draws are irreversible and cannot be removed from Consider.";
                return false;
            }
            if (_game.ContactDecks == null
                || !_game.ContactDecks.TryGet(_dealStagingContact, out var deck))
            {
                error = $"No job deck for {_dealStagingContact}.";
                return false;
            }
            _dealStaging.RemoveAt(idx);
            deck.MoveToDiscard(staged.Job);
            if (_dealStaging.Count == 0)
                ClearDealStaging();
            error = null;
        }
        Changed?.Invoke();
        return true;
    }

    public void CancelDealConsider()
    {
        lock (_gate)
        {
            if (_game.GameOver)
                return;
            CancelDealConsiderUnlocked();
        }
        Changed?.Invoke();
    }

    public bool TryFinishDealConsider(DealRequest request, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (_dealStaging == null
                || string.IsNullOrWhiteSpace(_dealStagingContact)
                || _game.Contacts == null
                || !_game.Contacts.TryFindByName(_dealStagingContact, out var contact)
                || _game.ContactDecks == null
                || !_game.ContactDecks.TryGet(_dealStagingContact, out var deck))
            {
                // No staging — sell-only / empty consider via atomic TryDeal.
                ok = _deal.TryDeal(_game, _game.CurrentPlayer.Id, request, out _, out error);
                suspended = !ok && _game.PendingChoice != null;
            }
            else
            {
                var considered = _dealStaging.Select(s => s.Job).ToList();
                var drawn = _dealStaging.Where(s => !s.FromDiscard).Select(s => s.Job).ToList();
                var fromDiscard = _dealStaging.Where(s => s.FromDiscard).Select(s => s.Job).ToList();
                var finish = CloneDealRequest(request);
                finish.ContactName = _dealStagingContact;
                finish.ConsiderFromDiscard = new List<string>();
                finish.DrawCount = 0;
                _dealStagingKeepIds = finish.KeepFromConsidered?.ToList() ?? new List<string>();
                ok = _deal.TryDealFromConsidered(
                    _game,
                    _game.CurrentPlayer.Id,
                    deck,
                    contact,
                    considered,
                    drawn,
                    fromDiscard,
                    finish,
                    out _,
                    out error);
                if (ok)
                    ClearDealStaging();
                // On failure / Bree suspend, staging keeps the cards (kernel does not discard them).
                suspended = !ok && _game.PendingChoice != null;
            }
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryAssignGear(string gearId, string crewId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = GearCarriage.TryAssign(_game, _game.CurrentPlayer, gearId, crewId, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryUnassignGear(string gearId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = GearCarriage.TryUnassign(_game, _game.CurrentPlayer, gearId, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryBuy(BuyRequest request, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            CancelBuyConsiderUnlocked();
            ok = _buy.TryBuy(_game, _game.CurrentPlayer.Id, request, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryBuyConsiderFromDiscard(string cardId, out string? error)
    {
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (!TryGetBuyMarket(out var market, out var planet, out error))
                return false;
            EnsureBuyStaging(planet);
            if (_buyStaging!.Count >= BuyActionDefaults.MaxConsider)
            {
                error = $"May Consider at most {BuyActionDefaults.MaxConsider} Supply card(s).";
                return false;
            }
            if (_buyStaging.Any(s => string.Equals(s.Card.Id, cardId, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"'{cardId}' is already in the Consider set.";
                return false;
            }
            if (!market.TryTakeFromDiscard(cardId, out var card))
            {
                error = $"'{cardId}' is not in the {planet} discard pile.";
                return false;
            }
            _buyStaging.Add(new BuyStagedCard { Card = card, FromDiscard = true });
            error = null;
        }
        Changed?.Invoke();
        return true;
    }

    public bool TryBuyConsiderDraw(out string? error)
    {
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (!TryGetBuyMarket(out var market, out var planet, out error))
                return false;
            EnsureBuyStaging(planet);
            if (_buyStaging!.Count >= BuyActionDefaults.MaxConsider)
            {
                error = $"May Consider at most {BuyActionDefaults.MaxConsider} Supply card(s).";
                return false;
            }
            if (!market.TryDraw(out var card))
            {
                error = $"Supply deck at {planet} is empty.";
                return false;
            }
            _buyStaging.Add(new BuyStagedCard { Card = card, FromDiscard = false });
            error = null;
        }
        Changed?.Invoke();
        return true;
    }

    public bool TryBuyConsiderRemove(string cardId, out string? error)
    {
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (_buyStaging == null || string.IsNullOrWhiteSpace(_buyStagingPlanet))
            {
                error = "No Buy Consider is staged.";
                return false;
            }
            var idx = _buyStaging.FindIndex(s =>
                string.Equals(s.Card.Id, cardId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                error = $"'{cardId}' is not in the Consider set.";
                return false;
            }
            var staged = _buyStaging[idx];
            if (!staged.FromDiscard)
            {
                error = "Deck draws are irreversible and cannot be removed from Consider.";
                return false;
            }
            if (_game.SupplyDecks == null
                || !_game.SupplyDecks.TryGet(_buyStagingPlanet, out var market))
            {
                error = $"Unknown Supply planet '{_buyStagingPlanet}'.";
                return false;
            }
            _buyStaging.RemoveAt(idx);
            market.Discard.Add(staged.Card);
            if (_buyStaging.Count == 0)
                ClearBuyStaging();
            error = null;
        }
        Changed?.Invoke();
        return true;
    }

    public void CancelBuyConsider()
    {
        lock (_gate)
        {
            if (_game.GameOver)
                return;
            CancelBuyConsiderUnlocked();
        }
        Changed?.Invoke();
    }

    public bool TryFinishBuyConsider(
        int fuel,
        int parts,
        IReadOnlyList<string> buyCardIds,
        out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (_buyStaging == null
                || string.IsNullOrWhiteSpace(_buyStagingPlanet)
                || _game.SupplyDecks == null
                || !_game.SupplyDecks.TryGet(_buyStagingPlanet, out var market))
            {
                // No staging — fuel/parts-only (or empty) via atomic TryBuy.
                ok = _buy.TryBuy(
                    _game,
                    _game.CurrentPlayer.Id,
                    new BuyRequest { Fuel = fuel, Parts = parts },
                    out _,
                    out error);
            }
            else
            {
                var considered = _buyStaging.Select(s => s.Card).ToList();
                ok = _buy.TryBuyFromConsidered(
                    _game,
                    _game.CurrentPlayer.Id,
                    market,
                    considered,
                    new BuyRequest
                    {
                        Fuel = fuel,
                        Parts = parts,
                        BuyCardIds = buyCardIds?.ToList() ?? new List<string>()
                    },
                    out _,
                    out error);
                if (ok)
                    ClearBuyStaging();
                // On failure, staging keeps the cards (kernel does not discard them).
            }
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryShoreLeave(out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _shore.TryShoreLeave(_game, _game.CurrentPlayer.Id, out _, out error);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryMoraleBooster(string? targetCrewId, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _morale.TryClearDisgruntled(
                _game,
                _game.CurrentPlayer.Id,
                new MoraleBoosterRequest { TargetCrewId = targetCrewId },
                out _,
                out error);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryPoach(string fromPlayerId, string crewId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _poach.TryPoach(
                _game,
                _game.CurrentPlayer.Id,
                fromPlayerId,
                crewId,
                out _,
                out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryWork(string jobId, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            if (_game.Jobs != null
                && _game.Jobs.TryGet(jobId, out var workJob)
                && PiracyAction.IsAnyRivalPiracy(workJob))
            {
                ok = _piracy.TryPirate(
                    _game,
                    _game.CurrentPlayer.Id,
                    jobId,
                    new PiracyChoice { PromptTableChoices = true },
                    _rng,
                    out _,
                    out error);
            }
            else
            {
                ok = _work.TryWork(_game, _game.CurrentPlayer.Id, jobId, out _, out error);
            }
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryMakeWork(out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _work.TryMakeWork(_game, _game.CurrentPlayer.Id, out _, out error);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryDatascope(out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _work.TryDatascope(_game, _game.CurrentPlayer.Id, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryWorkGoal(int goalNumber, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _work.TryWorkGoal(_game, _game.CurrentPlayer.Id, goalNumber, out _, out error);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryFinishTravelPay(out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = WinCheck.TryFinishTravelPay(_game, _game.CurrentPlayer.Id, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryContinueGoalWork(out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            var pending = _game.PendingGoalWork;
            if (pending == null)
            {
                error = "No Goal Work is pending.";
                return false;
            }

            if (_game.PendingMisbehave != null)
            {
                error = "Finish Misbehave before continuing Goal Work.";
                return false;
            }

            // After Misbehave Proceed chain, phase is Boarding/Skill — TryResume continues.
            // If still marked Misbehave (edge), TryContinueAfterMisbehave advances the phase.
            if (pending.Phase == GoalWorkPhase.Misbehave)
                ok = _goals.TryContinueAfterMisbehave(_game, pending.PlayerId, out _, out error);
            else
                ok = _goals.TryResume(_game, pending.PlayerId, out _, out error);

            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryDrawMisbehave(out string? error)
    {
        error = null;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            try
            {
                if (_game.PendingMisbehave == null)
                {
                    error = "No Misbehave is pending.";
                    return false;
                }
                if (_game.PendingMisbehave.FaceUp != null)
                {
                    error = "A Misbehave card is already face up — resolve it first.";
                    return false;
                }
                _misbehave.DrawNext(_game);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
        Changed?.Invoke();
        return true;
    }

    public bool TryResolveMisbehave(MisbehaveChoice choice, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _misbehave.TryResolve(
                _game,
                _game.CurrentPlayer.Id,
                choice,
                out _,
                out error,
                _rng);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryBountyConfront(string bountyId, string rivalId, string crewId, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            var player = _game.CurrentPlayer;
            ok = _bounty.TryApprehendRival(
                _game, player.Id, bountyId, rivalId, crewId,
                Skill.Fight, Skill.Fight, Skill.Tech, _rng,
                out _, out error,
                promptSkills: true);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryBountyLone(string bountyId, string crewId, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            var player = _game.CurrentPlayer;
            ok = _bounty.TryApprehendLone(
                _game, player.Id, bountyId, crewId, Skill.Fight, _rng,
                out _, out error,
                promptSkills: true);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryBountyBetray(string bountyId, string crewId, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _bounty.TryBetray(
                _game, _game.CurrentPlayer.Id, bountyId, crewId,
                out _, out error, _rng);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryBountyDeliver(string bountyId, out string? error)
    {
        bool ok;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = _bounty.TryDeliver(_game, _game.CurrentPlayer.Id, bountyId, out _, out error);
        }
        if (ok)
            Changed?.Invoke();
        return ok;
    }

    public bool TryBountyJump(string bountyId, string fromPlayerId, bool rescue, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            var player = _game.CurrentPlayer;
            ok = _bounty.TryJump(
                _game, player.Id, fromPlayerId, bountyId,
                Skill.Fight, Skill.Fight, Skill.Tech, _rng, rescue,
                out _, out error,
                promptSkills: true);
            suspended = !ok && _game.PendingChoice != null;
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryResolveAlertTokens(out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = AlertTokenResolver.TryResolvePending(_game, _rng, out _, out error);
            suspended = !ok && _game.PendingChoice != null;
            SoloStoryRules.AfterTableSettled(_game);
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    public bool TryResolveEncounter(string optionId, out string? error)
    {
        bool ok;
        var suspended = false;
        lock (_gate)
        {
            if (GameIsOver(out error))
                return false;
            ok = ResolveEncounterUnlocked(optionId, out error);
            suspended = !ok && _game.PendingChoice != null;
            SoloStoryRules.AfterTableSettled(_game);
        }
        if (ok || suspended)
            Changed?.Invoke();
        return ok || suspended;
    }

    private bool ResolveEncounterUnlocked(string optionId, out string? error)
    {
        error = null;
        if (!_game.PendingEncounter.HasValue)
        {
            error = "No encounter is pending.";
            return false;
        }

        switch (_game.PendingEncounter.Value)
        {
            case TokenKind.OperativeCorvette:
            {
                CorvetteContactChoice? choice = null;
                if (!string.IsNullOrWhiteSpace(optionId) && optionId != "resolve")
                {
                    choice = new CorvetteContactChoice { RemoveWantedCrewId = optionId };
                }
                return CorvetteContact.TryResolve(_game, out _, out error, choice);
            }
            case TokenKind.AllianceCruiser:
            {
                CruiserBoardingChoice? choice = null;
                if (!string.IsNullOrWhiteSpace(optionId)
                    && optionId.StartsWith("incarcerate:", StringComparison.OrdinalIgnoreCase))
                {
                    choice = new CruiserBoardingChoice
                    {
                        UseIncarcerationOrder = true,
                        RemoveWantedCrewId = optionId["incarcerate:".Length..]
                    };
                }
                return CruiserBoarding.TryResolve(_game, _rng, out _, out error, choice);
            }
            case TokenKind.ReaverCutter:
                // Thin hook: optionId may be a pre-chosen Evade sector; otherwise suspend Evade pick.
                return ReaverContact.TryResolve(
                    _game,
                    _rng,
                    string.IsNullOrWhiteSpace(optionId) || optionId == "resolve"
                        ? null
                        : optionId,
                    out _,
                    out error);
            default:
                error = $"Encounter '{_game.PendingEncounter}' has no hotseat resolve wired.";
                return false;
        }
    }

    private bool IsAlertTokenChoice(string? kind)
    {
        if (string.Equals(kind, PendingChoiceKinds.AlertAllianceShip, StringComparison.Ordinal)
            || string.Equals(kind, PendingChoiceKinds.AlertReaverCutter, StringComparison.Ordinal))
            return true;

        if (!string.Equals(kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal))
            return false;

        var contextId = _game.PendingChoice?.ContextId ?? "";
        if (SectorDestinationContexts.TryParseAlertSafeHarbor(contextId, out _))
            return true;
        return string.Equals(
            contextId,
            SectorDestinationContexts.AlertDriveOffReaver,
            StringComparison.Ordinal);
    }

    private bool TryResumeDealSellPartsWithStaging(ChoiceSubmission submission, out string? error)
    {
        if (_game.PendingChoice == null
            || !string.Equals(
                _game.PendingChoice.Kind,
                PendingChoiceKinds.DealSellParts,
                StringComparison.Ordinal))
        {
            error = "No Deal sell-Parts choice is pending.";
            return false;
        }
        if (_dealStaging == null
            || string.IsNullOrWhiteSpace(_dealStagingContact)
            || _game.Contacts == null
            || !_game.Contacts.TryFindByName(_dealStagingContact, out var contact)
            || _game.ContactDecks == null
            || !_game.ContactDecks.TryGet(_dealStagingContact, out var deck))
        {
            error = "Deal Consider staging is missing for sell-Parts resume.";
            return false;
        }

        var amount = submission.Amount;
        if (amount == null
            && !string.IsNullOrWhiteSpace(submission.SelectedOptionId)
            && int.TryParse(submission.SelectedOptionId, out var parsed))
            amount = parsed;
        if (amount == null)
        {
            error = "Parts amount is required (0 or more).";
            return false;
        }
        if (amount < 0)
        {
            error = "Cannot sell a negative quantity of Parts.";
            return false;
        }

        var player = _game.GetPlayer(_game.PendingChoice.PlayerId);
        if (amount > player.Parts)
        {
            error = "Not enough Parts to sell.";
            return false;
        }

        if (!_game.TrySubmitChoice(_game.PendingChoice.PlayerId, submission, out _, out error))
            return false;

        var finish = new DealRequest
        {
            ContactName = _dealStagingContact,
            SellParts = amount,
            KeepFromConsidered = _dealStagingKeepIds?.ToList() ?? new List<string>()
        };
        var considered = _dealStaging.Select(s => s.Job).ToList();
        var drawn = _dealStaging.Where(s => !s.FromDiscard).Select(s => s.Job).ToList();
        var fromDiscard = _dealStaging.Where(s => s.FromDiscard).Select(s => s.Job).ToList();
        var ok = _deal.TryDealFromConsidered(
            _game,
            player.Id,
            deck,
            contact,
            considered,
            drawn,
            fromDiscard,
            finish,
            out _,
            out error);
        if (ok)
            ClearDealStaging();
        return ok;
    }

    private bool TryGetDealContact(
        string contactName,
        out ContactCard contact,
        out ContactDeck deck,
        out int limit,
        out string? error)
    {
        contact = null!;
        deck = null!;
        limit = 0;
        if (!_game.CanTakeAction(TurnAction.Deal, out error))
            return false;
        if (_game.Contacts == null || _game.ContactDecks == null)
        {
            error = "Contact and job decks are not loaded.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(contactName)
            || !_game.Contacts.TryFindByName(contactName, out contact))
        {
            error = $"Unknown contact '{contactName}'.";
            return false;
        }
        if (contact.IsHiggins && _game.CurrentPlayer.Roster.HasName("Jayne"))
        {
            error = "Higgins will not Deal while Jayne is in the crew.";
            return false;
        }
        if (ActiveAlertRules.BlocksDealWith(_game, contact.Name))
        {
            error = $"Alliance Audit: cannot Deal with {contact.Name} until the Alert moves.";
            return false;
        }
        var player = _game.CurrentPlayer;
        var at = DealAction.IsAtContact(_game, player, contact);
        if (!DealAction.CanReachContact(_game, player, contact, at, out error))
            return false;
        if (!_game.ContactDecks.TryGet(contact.Name, out deck))
        {
            error = $"No job deck for {contact.Name}.";
            return false;
        }
        limit = DealAction.ConsiderLimit(player, contact, remote: !at);
        // FAQ 4.1: Cortex remote — face-down only; discard add path still allowed to reject later via kernel,
        // but UI should not offer discard when limit is Cortex-only remote without Solid.
        error = null;
        return true;
    }

    private void EnsureDealStaging(string contactName)
    {
        if (_dealStaging != null
            && string.Equals(_dealStagingContact, contactName, StringComparison.OrdinalIgnoreCase))
            return;
        CancelDealConsiderUnlocked();
        _dealStaging = new List<DealStagedJob>();
        _dealStagingContact = contactName;
    }

    private void CancelDealConsiderUnlocked()
    {
        // GF9: unaccepted / cancelled Consider cards go face-up to discard.
        // Deck draws never return to the draw pile (irreversible).
        if (_dealStaging != null
            && !string.IsNullOrWhiteSpace(_dealStagingContact)
            && _game.ContactDecks != null
            && _game.ContactDecks.TryGet(_dealStagingContact, out var deck))
        {
            foreach (var staged in _dealStaging)
                deck.MoveToDiscard(staged.Job);
        }
        ClearDealStaging();
    }

    private void ClearDealStaging()
    {
        _dealStaging = null;
        _dealStagingContact = null;
        _dealStagingKeepIds = null;
    }

    private bool TryGetBuyMarket(out SupplyMarket market, out string planet, out string? error)
    {
        market = null!;
        planet = "";
        if (!_game.CanTakeAction(TurnAction.Buy, out error))
            return false;
        var player = _game.CurrentPlayer;
        if (!_game.Map.TryGet(player.SectorId, out var sector))
        {
            error = $"Unknown sector '{player.SectorId}'.";
            return false;
        }
        var shop = BuyAction.ShopPlanet(sector);
        if (string.IsNullOrWhiteSpace(shop)
            || _game.SupplyDecks == null
            || !_game.SupplyDecks.TryGet(shop, out market)
            || !sector.HasSupplyDeck)
        {
            error = "Must be at a Supply planet to Buy.";
            return false;
        }
        var block = ActiveAlertRules.BuyBlockReason(_game, player, shop);
        if (block != null)
        {
            error = block;
            return false;
        }
        planet = shop;
        error = null;
        return true;
    }

    private void EnsureBuyStaging(string planet)
    {
        if (_buyStaging != null
            && string.Equals(_buyStagingPlanet, planet, StringComparison.OrdinalIgnoreCase))
            return;
        CancelBuyConsiderUnlocked();
        _buyStaging = new List<BuyStagedCard>();
        _buyStagingPlanet = planet;
    }

    private void CancelBuyConsiderUnlocked()
    {
        if (_buyStaging != null
            && !string.IsNullOrWhiteSpace(_buyStagingPlanet)
            && _game.SupplyDecks != null
            && _game.SupplyDecks.TryGet(_buyStagingPlanet, out var market))
        {
            foreach (var staged in _buyStaging)
                market.Discard.Add(staged.Card);
        }
        ClearBuyStaging();
    }

    private void ClearBuyStaging()
    {
        _buyStaging = null;
        _buyStagingPlanet = null;
    }

    private int EffectiveBuyCost(PlayerState player, SupplyCard card)
    {
        if (card.Kind == SupplyKind.Crew && AbilityDispatcher.HasFreeHireCrew(player))
            return 0;
        return BuyAction.CardBuyCost(_game, player, card);
    }

    private static string? PortraitForSupply(SupplyCard card) => card.Kind switch
    {
        SupplyKind.Crew => CardArtUrls.Crew(card.Id),
        SupplyKind.Gear => CardArtUrls.Gear(card.Id),
        SupplyKind.DriveCore => CardArtUrls.DriveCore(card.Id),
        SupplyKind.ShipUpgrade => CardArtUrls.ShipUpgrade(card.Id),
        _ => null
    };

    private static DealRequest CloneDealRequest(DealRequest source) =>
        new()
        {
            ContactName = source.ContactName,
            DrawCount = source.DrawCount,
            KeepFromConsidered = source.KeepFromConsidered?.ToList() ?? new List<string>(),
            ConsiderFromDiscard = source.ConsiderFromDiscard?.ToList() ?? new List<string>(),
            SellContraband = source.SellContraband,
            SellCargo = source.SellCargo,
            SellParts = source.SellParts,
            ClearWarrants = source.ClearWarrants,
            LoadPassengers = source.LoadPassengers,
            LoadFugitives = source.LoadFugitives,
            BuyContraband = source.BuyContraband,
            BuyCargo = source.BuyCargo,
            BuyFuel = source.BuyFuel,
            MisbehaveReorderIds = source.MisbehaveReorderIds?.ToList() ?? new List<string>()
        };

    private void DiscardFaceUpNavIfAny()
    {
        var faceUp = _nav.FaceUp;
        if (faceUp == null || _game.Decks == null)
            return;
        _game.Decks.For(faceUp.Region).ResolveIntoDiscard(faceUp.Card);
    }


    /// <summary>
    /// Printed Story win ends the game. Session mutations freeze once WinnerId is set.
    /// </summary>
    private bool GameIsOver(out string? error)
    {
        if (_game.GameOver)
        {
            error = "The game is over.";
            return true;
        }
        error = null;
        return false;
    }

    private void WireEngines(GameState game)
    {
        _movement = new MovementEngine(game.Map);
        _fly = new FlyAction(_movement);
        _nav = new NavResolver();
        _deal = new DealAction();
        _buy = new BuyAction();
        _shore = new ShoreLeaveAction();
        _morale = new MoraleBoosterAction();
        _poach = new PoachAction();
        _work = new WorkAction();
        _misbehave = new MisbehaveResolver();
        _goals = new GoalWorkAction();
        _bounty = new BountyAction();
        _piracy = new PiracyAction();
        ClearDealStaging();
    }

    private static GameState CreateGame(
        string scenarioCardId,
        bool useBlueSun,
        bool useBountyDeck,
        bool useKalidasa,
        int seatCount)
    {
        var wantedMen = string.Equals(scenarioCardId, "scenario_wanted-men", StringComparison.Ordinal);
        var seats = new List<PlayerSeat>
        {
            new(
                id: "p1",
                name: "Mal",
                sectorId: wantedMen ? WantedMenStartSectorId : DefaultStartSectorId,
                shipId: DefaultShipId,
                leaderId: DefaultLeaderId)
        };

        if (seatCount >= 2)
        {
            seats.Add(new PlayerSeat(
                id: "p2",
                name: "Zoe",
                sectorId: wantedMen ? WantedMenSecondStartSectorId : SecondStartSectorId,
                shipId: SecondShipId,
                leaderId: SecondLeaderId));
        }

        return GameSetup.Create(seats, new GameSetupOptions
        {
            ScenarioCardId = scenarioCardId,
            UseBlueSun = useBlueSun,
            UseBountyDeck = useBountyDeck,
            UseKalidasa = useKalidasa,
            UseOperativesCorvette = useKalidasa,
            UsePiratesBountyHunters = useBountyDeck,
            InteractiveStartingJobDiscard = true,
            InteractiveBonusStartingCrew = true,
            InteractiveStartingLocationPick = wantedMen
        });
    }
}
