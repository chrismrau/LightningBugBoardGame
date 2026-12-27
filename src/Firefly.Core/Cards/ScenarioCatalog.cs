using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Firefly.Core.Data;

namespace Firefly.Core.Cards
{
    public sealed class ScenarioGoal
    {
        public int Number { get; }
        public string Name { get; }
        public string? Type { get; }
        public int Count { get; }
        public int Cash { get; }
        public int GoalTokens { get; }
        public int Pay { get; }
        public bool GrantsGoalToken { get; }
        public string? Location { get; }
        public string? System { get; }
        public IReadOnlyList<string> Contacts { get; }
        public IReadOnlyList<string> RequiresSolidWith { get; }
        /// <summary>
        /// Jail Break Goal 2: "Pay $5000 to clear all your Warrants."
        /// </summary>
        public bool ClearsWarrants { get; }
        /// <summary>Printed Misbehave count before Goal instructions (0 = none).</summary>
        public int Misbehave { get; }
        /// <summary>Printed Skill for the Goal Skill Test, when present.</summary>
        public Skill? Skill { get; }
        public int Target { get; }
        public string? Fail { get; }
        public string? Success { get; }
        public IReadOnlyList<ScenarioGoalBand> Bands { get; }
        public ScenarioGoalBoarding? Boarding { get; }

        public ScenarioGoal(
            int number,
            string name,
            string? type,
            int count = 0,
            int cash = 0,
            int goalTokens = 0,
            int pay = 0,
            bool grantsGoalToken = false,
            string? location = null,
            IReadOnlyList<string>? contacts = null,
            string? system = null,
            int misbehave = 0,
            Skill? skill = null,
            int target = 0,
            string? fail = null,
            string? success = null,
            IReadOnlyList<ScenarioGoalBand>? bands = null,
            IReadOnlyList<string>? requiresSolidWith = null,
            ScenarioGoalBoarding? boarding = null,
            bool clearsWarrants = false)
        {
            Number = number;
            Name = name;
            Type = type;
            Count = count;
            Cash = cash;
            GoalTokens = goalTokens;
            Pay = pay;
            GrantsGoalToken = grantsGoalToken;
            Location = location;
            System = system;
            Contacts = contacts ?? Array.Empty<string>();
            RequiresSolidWith = requiresSolidWith ?? Array.Empty<string>();
            ClearsWarrants = clearsWarrants;
            Misbehave = misbehave;
            Skill = skill;
            Target = target;
            Fail = fail;
            Success = success;
            Bands = bands ?? Array.Empty<ScenarioGoalBand>();
            Boarding = boarding;
        }

        public bool IsWorkable => ScenarioGoalWork.IsWorkable(this);
    }

    /// <summary>
    /// Story-card Choose Havens constraints (Blue Sun / ScenarioCards.json).
    /// </summary>
    public sealed class ChooseHavensSetup
    {
        public bool Required { get; }
        /// <summary>Region name from ScenarioCards.json, e.g. Alliance / Border.</summary>
        public string? Space { get; }
        public IReadOnlyList<string> ExcludeLocations { get; }

        public ChooseHavensSetup(bool required, string? space, IReadOnlyList<string>? excludeLocations = null)
        {
            Required = required;
            Space = space;
            ExcludeLocations = excludeLocations ?? Array.Empty<string>();
        }
    }

    public sealed class ScenarioCard
    {
        public string Id { get; }
        public string Name { get; }
        public string? Duration { get; }
        public string? Audience { get; }
        public string? WinType { get; }
        public int WinGoal { get; }
        public int WinCash { get; }
        public int WinCount { get; }
        public int WinGoalTokens { get; }
        public IReadOnlyList<ScenarioGoal> Goals { get; }
        /// <summary>
        /// Solo Story Cards (Awful Lonely) print selectable win Goals instead of
        /// sequential Work Goals. The player picks one before the game begins.
        /// </summary>
        public IReadOnlyList<ScenarioGoal> SelectableGoals { get; }
        public IReadOnlyList<ScenarioSpecialRule> SpecialRules { get; }
        /// <summary>Printed optional higher cash win (Wanted Men: $30,000).</summary>
        public int WinOptionalCash { get; }
        public bool StartingAlertCard { get; }
        public int StartingWarrants { get; }
        public ChooseHavensSetup? ChooseHavens { get; }
        /// <summary>
        /// Blue Sun physical Alliance Alert Tokens on non-Haven Alliance planets
        /// (not the C&amp;P Alliance Alert deck).
        /// </summary>
        public bool AllianceAlertTokensOnNonHavenAlliancePlanets { get; }
        /// <summary>Any Port: Illegal Job completion → Warrant.</summary>
        public bool IncreasedEnforcement { get; }
        /// <summary>Any Port: Cruiser may not move onto a Haven.</summary>
        public bool SafeHarbor { get; }
        /// <summary>Any Port: Haven Buy may combine Fuel + Shore Leave; own Haven freebies.</summary>
        public bool FriendsInLowPlaces { get; }
        /// <summary>
        /// Patience's War: Must be Solid with Patience and Mr. Universe to Work Goals.
        /// </summary>
        public bool GoalWorkRequiresSolidPatienceAndMrUniverse { get; }
        /// <summary>
        /// Patience's War: Warrants from Goals do not drop Solid with Patience / Mr. Universe.
        /// </summary>
        public bool GoalWarrantsPreserveSolidPatienceAndMrUniverse { get; }
        /// <summary>
        /// Story Card startingJobs override. Null when the Story uses the Set Up deal.
        /// Story Cards take precedence over Set Up Cards.
        /// </summary>
        public StartingJobsPlan? StartingJobs { get; }
        /// <summary>Printed Solo Play Story Card (Awful Lonely).</summary>
        public bool Solo { get; }
        /// <summary>
        /// Story Card Game Length Tokens (Awful Lonely: 20 Disgruntled Tokens).
        /// Distinct from Time's Not on Our Side Setup tokens.
        /// </summary>
        public int? GameLengthTokenCount { get; }
        /// <summary>Awful Lonely: up to this many bonus starting Crew cards.</summary>
        public int BonusStartingCrewMaxCards { get; }
        /// <summary>Awful Lonely: bonus starting Crew total printed cost cap.</summary>
        public int BonusStartingCrewMaxTotalCost { get; }
        /// <summary>Wanted Men: starting locations may not be within Alliance Space.</summary>
        public bool StartingLocationsNotInAllianceSpace { get; }
        /// <summary>Wanted Men Crime Pays: Illegal Job +$1000 per current Warrant.</summary>
        public bool CrimePays { get; }
        /// <summary>Wanted Men: Legal Job Disgruntles Wanted Crew.</summary>
        public bool LegalJobDisgruntlesWantedCrew { get; }
        /// <summary>Wanted Men Nabbed!: Cruiser Contact removes highest-cost Crew.</summary>
        public bool CruiserContactRemovesHighestCostCrew { get; }

        public ScenarioCard(
            string id,
            string name,
            string? duration,
            string? audience,
            string? winType,
            int winGoal = 0,
            int winCash = 0,
            int winCount = 0,
            int winGoalTokens = 0,
            IReadOnlyList<ScenarioGoal>? goals = null,
            bool startingAlertCard = false,
            int startingWarrants = 0,
            ChooseHavensSetup? chooseHavens = null,
            bool allianceAlertTokensOnNonHavenAlliancePlanets = false,
            bool increasedEnforcement = false,
            bool safeHarbor = false,
            bool friendsInLowPlaces = false,
            bool goalWorkRequiresSolidPatienceAndMrUniverse = false,
            bool goalWarrantsPreserveSolidPatienceAndMrUniverse = false,
            IReadOnlyList<ScenarioGoal>? selectableGoals = null,
            IReadOnlyList<ScenarioSpecialRule>? specialRules = null,
            int winOptionalCash = 0,
            StartingJobsPlan? startingJobs = null,
            bool solo = false,
            int? gameLengthTokenCount = null,
            int bonusStartingCrewMaxCards = 0,
            int bonusStartingCrewMaxTotalCost = 0,
            bool startingLocationsNotInAllianceSpace = false,
            bool crimePays = false,
            bool legalJobDisgruntlesWantedCrew = false,
            bool cruiserContactRemovesHighestCostCrew = false)
        {
            Id = id;
            Name = name;
            Duration = duration;
            Audience = audience;
            WinType = winType;
            WinGoal = winGoal;
            WinCash = winCash;
            WinCount = winCount;
            WinGoalTokens = winGoalTokens;
            Goals = goals ?? Array.Empty<ScenarioGoal>();
            SelectableGoals = selectableGoals ?? Array.Empty<ScenarioGoal>();
            SpecialRules = specialRules ?? Array.Empty<ScenarioSpecialRule>();
            WinOptionalCash = winOptionalCash;
            StartingAlertCard = startingAlertCard;
            StartingWarrants = startingWarrants;
            ChooseHavens = chooseHavens;
            AllianceAlertTokensOnNonHavenAlliancePlanets = allianceAlertTokensOnNonHavenAlliancePlanets;
            IncreasedEnforcement = increasedEnforcement;
            SafeHarbor = safeHarbor;
            FriendsInLowPlaces = friendsInLowPlaces;
            GoalWorkRequiresSolidPatienceAndMrUniverse = goalWorkRequiresSolidPatienceAndMrUniverse;
            GoalWarrantsPreserveSolidPatienceAndMrUniverse = goalWarrantsPreserveSolidPatienceAndMrUniverse;
            StartingJobs = startingJobs;
            Solo = solo;
            GameLengthTokenCount = gameLengthTokenCount;
            BonusStartingCrewMaxCards = bonusStartingCrewMaxCards;
            BonusStartingCrewMaxTotalCost = bonusStartingCrewMaxTotalCost;
            StartingLocationsNotInAllianceSpace = startingLocationsNotInAllianceSpace;
            CrimePays = crimePays;
            LegalJobDisgruntlesWantedCrew = legalJobDisgruntlesWantedCrew;
            CruiserContactRemovesHighestCostCrew = cruiserContactRemovesHighestCostCrew;
        }

        public ScenarioGoal? Goal(int number)
        {
            foreach (var goal in Goals)
            {
                if (goal.Number == number)
                    return goal;
            }
            return null;
        }
    }

    /// <summary>Printed Story Card special rule (name + text from ScenarioCards.json).</summary>
    public sealed class ScenarioSpecialRule
    {
        public string Name { get; }
        public string Text { get; }

        public ScenarioSpecialRule(string name, string text)
        {
            Name = name ?? "";
            Text = text ?? "";
        }
    }

    public sealed class ScenarioCatalog
    {
        private readonly Dictionary<string, ScenarioCard> _byId;

        public IReadOnlyDictionary<string, ScenarioCard> Cards => _byId;

        public ScenarioCatalog(IEnumerable<ScenarioCard> cards)
        {
            _byId = new Dictionary<string, ScenarioCard>(StringComparer.Ordinal);
            foreach (var card in cards)
                _byId[card.Id] = card;
        }

        public ScenarioCard Get(string id) => _byId[id];

        public static ScenarioCatalog LoadDefault() => LoadFromFile(GameData.ScenarioCardsPath);

        public static ScenarioCatalog LoadFromFile(string path)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var list = new List<ScenarioCard>();
            foreach (var card in doc.RootElement.GetProperty("scenarioCards").EnumerateArray())
            {
                string? winType = null;
                var winGoal = 0;
                var winCash = 0;
                var winCount = 0;
                var winTokens = 0;
                var winOptionalCash = 0;
                if (card.TryGetProperty("win", out var win))
                {
                    if (win.TryGetProperty("type", out var type))
                        winType = type.GetString();
                    winGoal = IntProp(win, "goal");
                    winCash = IntProp(win, "cash");
                    winCount = IntProp(win, "count");
                    winTokens = IntProp(win, "goalTokens");
                    winOptionalCash = IntProp(win, "optionalCash");
                }

                var goals = ParseGoals(card, "goals");
                var selectableGoals = ParseGoals(card, "selectableGoals");

                var solo = card.TryGetProperty("solo", out var soloEl)
                    && soloEl.ValueKind == JsonValueKind.True;
                int? gameLengthTokenCount = null;
                var bonusCrewMaxCards = 0;
                var bonusCrewMaxCost = 0;
                var startingAlert = false;
                var startingWarrants = 0;
                var startingLocationsNotInAlliance = false;
                ChooseHavensSetup? chooseHavens = null;
                var alertTokensOnNonHaven = false;
                StartingJobsPlan? startingJobs = null;
                if (card.TryGetProperty("setup", out var setupEl))
                {
                    startingJobs = StartingJobsPlan.Parse(setupEl);
                    if (setupEl.TryGetProperty("gameLengthTokens", out var glt)
                        && glt.ValueKind == JsonValueKind.Object)
                    {
                        var count = IntProp(glt, "count");
                        if (count > 0)
                            gameLengthTokenCount = count;
                    }
                    if (setupEl.TryGetProperty("bonusStartingCrew", out var bonus)
                        && bonus.ValueKind == JsonValueKind.Object)
                    {
                        bonusCrewMaxCards = IntProp(bonus, "maxCards");
                        bonusCrewMaxCost = IntProp(bonus, "maxTotalCost");
                    }
                    if (setupEl.TryGetProperty("startingAlertCard", out var alertEl)
                        && alertEl.ValueKind == JsonValueKind.True)
                        startingAlert = true;
                    startingWarrants = IntProp(setupEl, "startingWarrants");
                    if (setupEl.TryGetProperty("startingLocationsNotInAllianceSpace", out var locEl)
                        && locEl.ValueKind == JsonValueKind.True)
                        startingLocationsNotInAlliance = true;
                    if (setupEl.TryGetProperty("allianceAlertTokensOnNonHavenAlliancePlanets", out var tok)
                        && tok.ValueKind == JsonValueKind.True)
                        alertTokensOnNonHaven = true;
                    if (setupEl.TryGetProperty("chooseHavens", out var havensEl)
                        && havensEl.ValueKind == JsonValueKind.Object)
                    {
                        var required = havensEl.TryGetProperty("required", out var req)
                            && req.ValueKind == JsonValueKind.True;
                        string? space = havensEl.TryGetProperty("space", out var sp)
                            ? sp.GetString()
                            : null;
                        var excludes = new List<string>();
                        if (havensEl.TryGetProperty("excludeLocations", out var ex)
                            && ex.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var e in ex.EnumerateArray())
                            {
                                var name = e.GetString();
                                if (!string.IsNullOrWhiteSpace(name))
                                    excludes.Add(name!);
                            }
                        }
                        chooseHavens = new ChooseHavensSetup(required, space, excludes);
                    }
                }

                var increasedEnforcement = false;
                var safeHarbor = false;
                var friendsInLowPlaces = false;
                var goalSolidGate = false;
                var goalWarrantPreserve = false;
                var crimePays = false;
                var legalJobDisgruntlesWanted = false;
                var nabbed = false;
                var specialRules = new List<ScenarioSpecialRule>();
                if (card.TryGetProperty("specialRules", out var rules)
                    && rules.ValueKind == JsonValueKind.Array)
                {
                    foreach (var rule in rules.EnumerateArray())
                    {
                        var ruleName = rule.TryGetProperty("name", out var rn) ? rn.GetString() : null;
                        var ruleText = rule.TryGetProperty("text", out var rt) ? rt.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(ruleName) || !string.IsNullOrWhiteSpace(ruleText))
                            specialRules.Add(new ScenarioSpecialRule(ruleName ?? "", ruleText ?? ""));
                        if (string.Equals(ruleName, "Increased Enforcement", StringComparison.OrdinalIgnoreCase))
                            increasedEnforcement = true;
                        else if (string.Equals(ruleName, "Safe Harbor", StringComparison.OrdinalIgnoreCase))
                            safeHarbor = true;
                        else if (string.Equals(ruleName, "Friends in Low Places", StringComparison.OrdinalIgnoreCase))
                            friendsInLowPlaces = true;
                        else if (string.Equals(ruleName, "Proving Your Worth", StringComparison.OrdinalIgnoreCase))
                        {
                            goalSolidGate = true;
                            goalWarrantPreserve = true;
                        }
                        else if (string.Equals(ruleName, "Crime Pays", StringComparison.OrdinalIgnoreCase))
                            crimePays = true;
                        else if (string.Equals(ruleName, "Didn't sign on to Sight-see", StringComparison.OrdinalIgnoreCase))
                            legalJobDisgruntlesWanted = true;
                        else if (string.Equals(ruleName, "Nabbed!", StringComparison.OrdinalIgnoreCase))
                            nabbed = true;
                    }
                }

                list.Add(new ScenarioCard(
                    card.GetProperty("id").GetString() ?? "",
                    card.GetProperty("name").GetString() ?? "",
                    card.TryGetProperty("duration", out var d) ? d.GetString() : null,
                    card.TryGetProperty("audience", out var a) ? a.GetString() : null,
                    winType,
                    winGoal,
                    winCash,
                    winCount,
                    winTokens,
                    goals,
                    startingAlert,
                    startingWarrants,
                    chooseHavens,
                    alertTokensOnNonHaven,
                    increasedEnforcement,
                    safeHarbor,
                    friendsInLowPlaces,
                    goalSolidGate,
                    goalWarrantPreserve,
                    selectableGoals,
                    specialRules,
                    winOptionalCash,
                    startingJobs,
                    solo,
                    gameLengthTokenCount,
                    bonusCrewMaxCards,
                    bonusCrewMaxCost,
                    startingLocationsNotInAlliance,
                    crimePays,
                    legalJobDisgruntlesWanted,
                    nabbed));
            }
            return new ScenarioCatalog(list);
        }

        private static List<ScenarioGoal> ParseGoals(JsonElement card, string property)
        {
            var goals = new List<ScenarioGoal>();
            if (!card.TryGetProperty(property, out var goalArr) || goalArr.ValueKind != JsonValueKind.Array)
                return goals;

            foreach (var g in goalArr.EnumerateArray())
            {
                var contacts = new List<string>();
                if (g.TryGetProperty("contacts", out var cArr) && cArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in cArr.EnumerateArray())
                    {
                        var name = c.GetString();
                        if (!string.IsNullOrWhiteSpace(name))
                            contacts.Add(name);
                    }
                }
                var requiresSolid = new List<string>();
                if (g.TryGetProperty("requiresSolidWith", out var solidArr)
                    && solidArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in solidArr.EnumerateArray())
                    {
                        var name = s.GetString();
                        if (!string.IsNullOrWhiteSpace(name))
                            requiresSolid.Add(name!);
                    }
                }
                var bands = new List<ScenarioGoalBand>();
                if (g.TryGetProperty("bands", out var bandArr) && bandArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var b in bandArr.EnumerateArray())
                    {
                        bands.Add(new ScenarioGoalBand(
                            b.TryGetProperty("range", out var rng) ? rng.GetString() ?? "" : "",
                            b.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : ""));
                    }
                }
                Skill? skill = null;
                if (g.TryGetProperty("skill", out var skEl))
                {
                    var skName = skEl.GetString();
                    if (ScenarioGoalWork.TryParseSkill(skName, out var parsed))
                        skill = parsed;
                }
                ScenarioGoalBoarding? boarding = null;
                if (g.TryGetProperty("boardingTest", out var boardEl)
                    && boardEl.ValueKind == JsonValueKind.Object)
                {
                    Skill? boardSkill = null;
                    if (g.TryGetProperty("boardingTestSkill", out var bsEl)
                        && ScenarioGoalWork.TryParseSkill(bsEl.GetString(), out var bsParsed))
                        boardSkill = bsParsed;
                    boarding = new ScenarioGoalBoarding(
                        IntProp(boardEl, "die"),
                        boardEl.TryGetProperty("botched", out var bot) ? bot.GetString() ?? "" : "",
                        boardEl.TryGetProperty("success", out var suc) ? suc.GetString() ?? "" : "",
                        boardSkill);
                }
                goals.Add(new ScenarioGoal(
                    IntProp(g, "number"),
                    g.TryGetProperty("name", out var gn) ? gn.GetString() ?? "" : "",
                    g.TryGetProperty("type", out var gt) ? gt.GetString() : null,
                    IntProp(g, "count"),
                    IntProp(g, "cash"),
                    IntProp(g, "goalTokens"),
                    IntProp(g, "pay"),
                    g.TryGetProperty("grantsGoalToken", out var grant) && grant.ValueKind == JsonValueKind.True,
                    g.TryGetProperty("location", out var loc) ? loc.GetString() : null,
                    contacts,
                    g.TryGetProperty("system", out var sys) ? sys.GetString() : null,
                    IntProp(g, "misbehave"),
                    skill,
                    IntProp(g, "target"),
                    g.TryGetProperty("fail", out var fail) ? fail.GetString() : null,
                    g.TryGetProperty("success", out var success) ? success.GetString() : null,
                    bands,
                    requiresSolid,
                    boarding,
                    g.TryGetProperty("clearsWarrants", out var clear)
                        && clear.ValueKind == JsonValueKind.True));
            }

            return goals;
        }

        private static int IntProp(JsonElement el, string name)
        {
            if (!el.TryGetProperty(name, out var p))
                return 0;
            return p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
        }
    }
}
