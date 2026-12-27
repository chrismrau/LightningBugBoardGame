using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Movement;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// Server-owned play session. Hotseat v1 is a single in-process game;
/// SignalR lobby rooms can wrap the same shape later without rewriting rules.
/// </summary>
public interface IGameSession
{
    event Action? Changed;

    GameState Game { get; }
    string ScenarioCardId { get; }
    bool UseBlueSun { get; }
    bool UseBountyDeck { get; }
    bool UseKalidasa { get; }
    bool UseOperativesCorvette { get; }
    string? SelectedSectorId { get; }

    /// <summary>Stateful Nav resolver (FaceUp lives here — not on GameState).</summary>
    DrawnNav? NavFaceUp { get; }

    /// <summary>
    /// Last Nav skill-test roll (faces / total) for PendingHost dice chrome.
    /// Kernel-owned — do not re-roll for display. Cleared on the next Nav draw.
    /// </summary>
    SkillCheckResult? LastNavSkillCheck { get; }

    /// <summary>Printed band text for <see cref="LastNavSkillCheck"/> when known.</summary>
    string? LastNavSkillBandText { get; }

    /// <summary>Movement helpers for Fly legal highlights (kernel Pathfinder / range).</summary>
    MovementEngine Movement { get; }

    /// <summary>Jobs staged for Deal Consider (discard + irreversible draws); null when idle.</summary>
    IReadOnlyList<DealConsideredJobView>? DealConsideredJobs { get; }

    /// <summary>Supply cards staged for Buy Consider (discard + irreversible draws); null when idle.</summary>
    IReadOnlyList<BuyConsideredCardView>? BuyConsideredCards { get; }

    /// <param name="seatCount">1 (default smoke) or 2 (rival-sheet smoke). Unique ships/leaders per seat.</param>
    void StartNew(
        string scenarioCardId,
        bool useBlueSun = false,
        bool useBountyDeck = false,
        bool useKalidasa = false,
        int seatCount = 1);

    /// <summary>Configured hotseat seat count (1 or 2 for smoke).</summary>
    int SeatCount { get; }

    void SelectSector(string? sectorId);

    /// <summary>
    /// Staged sector for NPC Alliance/Reaver (etc.) map-click + confirm PendingChoice.
    /// Cleared when the pending destination choice ends.
    /// </summary>
    string? StagedNpcDestinationSectorId { get; }

    /// <summary>Stage a legal map sector for the active NPC SectorDestination PendingChoice.</summary>
    bool TryStageNpcDestination(string sectorId, out string? error);

    /// <summary>Clear the staged NPC destination without submitting.</summary>
    void ClearStagedNpcDestination();

    /// <summary>
    /// Staged via sector for Nav ship-nudge two-step map pick.
    /// Cleared when the nudge PendingChoice ends or the second hop submits.
    /// </summary>
    string? StagedShipNudgeViaSectorId { get; }

    /// <summary>
    /// Two-step ship nudge: first legal click stages via; second submits Values = [via, dest].
    /// Second hop cannot return to the Nav draw Sector.
    /// </summary>
    bool TryStageShipNudgeHop(string sectorId, out string? error);

    /// <summary>Clear staged ship-nudge via without submitting.</summary>
    void ClearStagedShipNudge();

    /// <summary>
    /// End the current seat's turn with 0, 1, or 2 actions used.
    /// GF9 BBG p.6: "On your turn, you may take 2 Actions…"
    /// Face-up Nav (if any) is discarded into the Nav discard pile before clearing.
    /// </summary>
    void EndTurn();

    /// <summary>
    /// Submit the current <see cref="GameState.PendingChoice"/>. When a Nav card is face-up,
    /// routes through <see cref="NavChoiceResume"/> / kernel Nav resume hooks.
    /// DealSellParts / HavenFuelAmount resume via session-owned action instances.
    /// </summary>
    bool TrySubmitChoice(ChoiceSubmission submission, out string? error);

    /// <summary>
    /// Smoke / test helper: seed a single PendingChoice on the live game.
    /// Does not invent kinds — caller supplies a kernel <see cref="PendingChoice"/>.
    /// </summary>
    bool TrySeedPendingChoice(PendingChoice choice, out string? error);

    /// <summary>Kernel <c>FlyAction.TryMosey</c> for the current seat.</summary>
    bool TryMosey(string toSectorId, out string? error);

    /// <summary>
    /// Kernel <c>FlyAction.TryFullBurn</c> with an explicit path (origin first).
    /// Batch helper — interactive play uses start/hop/stop. Fuel / range stay in the kernel.
    /// </summary>
    bool TryFullBurn(IReadOnlyList<string> path, out string? error);

    /// <summary>Shortest-path Full Burn via kernel <c>FlyAction.TryFullBurnTo</c> (batch).</summary>
    bool TryFullBurnTo(string toSectorId, out string? error);

    /// <summary>Initiate Full Burn: Fuel + Fly action + hop PendingChoice.</summary>
    bool TryStartFullBurn(out string? error);

    /// <summary>Enter one adjacent Full Burn sector (initiates when not mid-burn).</summary>
    bool TryFullBurnHop(string toSectorId, out string? error);

    /// <summary>End Full Burn early without spending remaining hops.</summary>
    bool TryStopFullBurn(out string? error);

    /// <summary>
    /// Draw the next queued Nav card onto the session's <see cref="NavFaceUp"/>.
    /// FAQ 4.1 p.14: Contact / Alert Tokens before Nav — kernel throws / rejects when blocked.
    /// </summary>
    bool TryDrawNav(out string? error);

    /// <summary>Resolve the face-up Nav option by index via <c>NavResolver.TryResolve</c>.</summary>
    bool TryResolveNavOption(int optionIndex, out string? error);

    /// <summary>Kernel <c>DealAction.TryDeal</c> (atomic; clears Deal staging).</summary>
    bool TryDeal(DealRequest request, out string? error);

    /// <summary>Add a Job from the selected Contact's discard into Deal Consider (removable until confirm).</summary>
    bool TryDealConsiderFromDiscard(string contactName, string jobId, out string? error);

    /// <summary>Draw one face-down Contact Job into Deal Consider (irreversible; cancel → discard).</summary>
    bool TryDealConsiderDraw(string contactName, out string? error);

    /// <summary>Remove a discard-sourced Consider Job back to the Contact discard pile.</summary>
    bool TryDealConsiderRemove(string jobId, out string? error);

    /// <summary>Return all staged Deal Consider jobs to discard (drawn cards do not return to the deck).</summary>
    void CancelDealConsider();

    /// <summary>
    /// Finish Deal with staged Consider: keep chosen ids (≤ max), unkept → discard, plus optional sell/clear.
    /// Empty staging with sell-only uses atomic <c>TryDeal</c>.
    /// </summary>
    bool TryFinishDealConsider(DealRequest request, out string? error);

    /// <summary>Kernel <c>BuyAction.TryBuy</c> for the current seat (atomic; clears Buy staging).</summary>
    bool TryBuy(BuyRequest request, out string? error);

    /// <summary>Add a card from the current planet's discard into Buy Consider (removable until confirm).</summary>
    bool TryBuyConsiderFromDiscard(string cardId, out string? error);

    /// <summary>Draw one face-down Supply card into Buy Consider (irreversible; cancel → discard).</summary>
    bool TryBuyConsiderDraw(out string? error);

    /// <summary>Remove a discard-sourced Consider card back to the discard pile.</summary>
    bool TryBuyConsiderRemove(string cardId, out string? error);

    /// <summary>Return all staged Buy Consider cards to discard (drawn cards do not return to the deck).</summary>
    void CancelBuyConsider();

    /// <summary>
    /// Finish Buy with staged Consider: buy chosen ids (≤ max), unbought → discard, plus Fuel/Parts.
    /// </summary>
    bool TryFinishBuyConsider(int fuel, int parts, IReadOnlyList<string> buyCardIds, out string? error);

    /// <summary>Kernel <c>ShoreLeaveAction.TryShoreLeave</c> (consumes Buy action type).</summary>
    bool TryShoreLeave(out string? error);

    /// <summary>
    /// Morale Booster / Love Bot: spend a Crew Action to remove Disgruntled from one legal crew.
    /// Null/empty <paramref name="targetCrewId"/> suspends <c>morale-booster-target</c> (FAQ 4.1 p.8 may).
    /// </summary>
    bool TryMoraleBooster(string? targetCrewId, out string? error);

    /// <summary>Kernel <c>PoachAction.TryPoach</c> — A Better Offer; not a turn action.</summary>
    bool TryPoach(string fromPlayerId, string crewId, out string? error);

    /// <summary>
    /// FAQ 4.1 p.2: assign Gear to a Crew so carried Skill Points count on tests.
    /// Kernel <c>GearCarriage.TryAssign</c>. Forbidden during a Work Action.
    /// </summary>
    bool TryAssignGear(string gearId, string crewId, out string? error);

    /// <summary>Return carried Gear to Onboard Ship. Kernel <c>GearCarriage.TryUnassign</c>.</summary>
    bool TryUnassignGear(string gearId, out string? error);

    /// <summary>Kernel <c>WorkAction.TryWork</c> for a Contact Job in hand or Active.</summary>
    bool TryWork(string jobId, out string? error);

    /// <summary>Kernel <c>WorkAction.TryMakeWork</c> — planetary $200 Work.</summary>
    bool TryMakeWork(out string? error);

    /// <summary>Kernel <c>WorkAction.TryDatascope</c> when Early's Datascope is carried.</summary>
    bool TryDatascope(out string? error);

    /// <summary>Kernel <c>WorkAction.TryWorkGoal</c> / Goal Work at a Story Card site.</summary>
    bool TryWorkGoal(int goalNumber, out string? error);

    /// <summary>
    /// Finish a printed travel/pay/arrive Story Goal (no Skill Test — FAQ 4.1 p.7).
    /// Kernel <c>WinCheck.TryFinishTravelPay</c>. First Time Goal 3 pays the bank at Ezra.
    /// </summary>
    bool TryFinishTravelPay(out string? error);

    /// <summary>
    /// Continue Goal Work after Misbehave (or when boarding/skill is already pending).
    /// Kernel <c>GoalWorkAction.TryResume</c> — may suspend into PendingChoice.
    /// </summary>
    bool TryContinueGoalWork(out string? error);

    /// <summary>Draw the next Misbehave card onto <c>GameState.PendingMisbehave.FaceUp</c>.</summary>
    bool TryDrawMisbehave(out string? error);

    /// <summary>Resolve the face-up Misbehave via <c>MisbehaveResolver.TryResolve</c>.</summary>
    bool TryResolveMisbehave(MisbehaveChoice choice, out string? error);

    /// <summary>PBH Confrontation — <c>BountyAction.TryApprehendRival</c>.</summary>
    bool TryBountyConfront(string bountyId, string rivalId, string crewId, out string? error);

    /// <summary>PBH Lone Target — <c>BountyAction.TryApprehendLone</c>.</summary>
    bool TryBountyLone(string bountyId, string crewId, out string? error);

    /// <summary>PBH Betrayal — <c>BountyAction.TryBetray</c>.</summary>
    bool TryBountyBetray(string bountyId, string crewId, out string? error);

    /// <summary>PBH Deliver — <c>BountyAction.TryDeliver</c>.</summary>
    bool TryBountyDeliver(string bountyId, out string? error);

    /// <summary>PBH Jump / Rescue — <c>BountyAction.TryJump</c>.</summary>
    bool TryBountyJump(string bountyId, string fromPlayerId, bool rescue, out string? error);

    /// <summary>Blue Sun Alert Tokens — <c>AlertTokenResolver.TryResolvePending</c>.</summary>
    bool TryResolveAlertTokens(out string? error);

    /// <summary>
    /// Resolve pending Cruiser / Corvette / Reaver encounter.
    /// Option ids come from <see cref="PendingHostBuilder"/> encounter chrome.
    /// </summary>
    bool TryResolveEncounter(string optionId, out string? error);
}
