using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Firefly.Core.Cards
{
    /// <summary>
    /// Printed Starting Jobs deal for a Set Up or Story card.
    /// Standard Game Set Up: one Job from Harken, Badger, Amnon Duul, Patience, &amp; Niska.
    /// Story Cards take precedence over Set Up Cards.
    /// </summary>
    public sealed class StartingJobsPlan
    {
        public const string ModeNone = "none";
        public const string ModeOneFromEachContact = "oneFromEachContact";
        public const string ModeFromContactsOnly = "fromContactsOnly";
        public const string ModeDrawAnyContacts = "drawAnyContacts";
        public const string ModeDrawFromOneChosenContact = "drawFromOneChosenContact";

        public string Mode { get; }
        public IReadOnlyList<string> Contacts { get; }
        public IReadOnlyList<string> ExcludeContacts { get; }
        public int DrawCount { get; }
        public bool MayDiscardAny { get; }
        public int MustDiscardDownTo { get; }

        public StartingJobsPlan(
            string mode,
            IReadOnlyList<string>? contacts = null,
            IReadOnlyList<string>? excludeContacts = null,
            int drawCount = 0,
            bool mayDiscardAny = true,
            int mustDiscardDownTo = 3)
        {
            Mode = string.IsNullOrWhiteSpace(mode) ? ModeOneFromEachContact : mode;
            Contacts = contacts ?? Array.Empty<string>();
            ExcludeContacts = excludeContacts ?? Array.Empty<string>();
            DrawCount = drawCount;
            MayDiscardAny = mayDiscardAny;
            MustDiscardDownTo = mustDiscardDownTo > 0 ? mustDiscardDownTo : 3;
        }

        public bool DealNone =>
            string.Equals(Mode, ModeNone, StringComparison.OrdinalIgnoreCase);

        public static StartingJobsPlan Standard { get; } = new StartingJobsPlan(
            ModeOneFromEachContact,
            contacts: new[] { "Harken", "Badger", "Amnon Duul", "Patience", "Niska" },
            mayDiscardAny: true,
            mustDiscardDownTo: 3);

        /// <summary>
        /// Story setup overrides Set Up when the Story prints startingJobs.
        /// Otherwise the Set Up card plan is used (Standard when the card omits it).
        /// </summary>
        public static StartingJobsPlan Resolve(SetupCard setup, ScenarioCard? scenario)
        {
            if (scenario?.StartingJobs != null)
                return MergeScenario(setup.StartingJobs ?? Standard, scenario.StartingJobs);
            return setup.StartingJobs ?? Standard;
        }

        private static StartingJobsPlan MergeScenario(StartingJobsPlan setupPlan, StartingJobsPlan scenarioPlan)
        {
            // Desperadoes prints only excludeContacts — keep the Set Up deal, drop banned Contacts.
            if (scenarioPlan.Contacts.Count == 0
                && scenarioPlan.ExcludeContacts.Count > 0
                && !scenarioPlan.DealNone
                && string.Equals(scenarioPlan.Mode, ModeOneFromEachContact, StringComparison.OrdinalIgnoreCase))
            {
                var contacts = new List<string>();
                foreach (var name in setupPlan.Contacts.Count > 0 ? setupPlan.Contacts : Standard.Contacts)
                {
                    if (!IsExcluded(name, scenarioPlan.ExcludeContacts))
                        contacts.Add(name);
                }
                return new StartingJobsPlan(
                    ModeOneFromEachContact,
                    contacts,
                    scenarioPlan.ExcludeContacts,
                    mayDiscardAny: true,
                    mustDiscardDownTo: setupPlan.MustDiscardDownTo);
            }

            return scenarioPlan;
        }

        private static bool IsExcluded(string name, IReadOnlyList<string> excludes)
        {
            foreach (var exclude in excludes)
            {
                if (ContactNames.EqualsName(name, exclude))
                    return true;
            }
            return false;
        }

        public static StartingJobsPlan? Parse(JsonElement parent, string propertyName = "startingJobs")
        {
            if (!parent.TryGetProperty(propertyName, out var el) || el.ValueKind != JsonValueKind.Object)
                return null;

            var mode = el.TryGetProperty("mode", out var modeEl) ? modeEl.GetString() : null;
            var contacts = ReadStringArray(el, "contacts");
            var exclude = ReadStringArray(el, "excludeContacts");
            var drawCount = 0;
            if (el.TryGetProperty("drawCount", out var drawEl) && drawEl.TryGetInt32(out var n))
                drawCount = n;
            var mayDiscard = !el.TryGetProperty("mayDiscardAny", out var mayEl)
                || mayEl.ValueKind != JsonValueKind.False;
            var downTo = 3;
            if (el.TryGetProperty("mustDiscardDownTo", out var downEl) && downEl.TryGetInt32(out var d) && d > 0)
                downTo = d;

            if (string.IsNullOrWhiteSpace(mode))
            {
                if (exclude.Count > 0 && contacts.Count == 0)
                    mode = ModeOneFromEachContact;
                else if (contacts.Count > 0)
                    mode = ModeOneFromEachContact;
                else
                    mode = ModeNone;
            }

            return new StartingJobsPlan(mode!, contacts, exclude, drawCount, mayDiscard, downTo);
        }

        private static List<string> ReadStringArray(JsonElement el, string name)
        {
            var list = new List<string>();
            if (!el.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array)
                return list;
            foreach (var item in arr.EnumerateArray())
            {
                var s = item.GetString();
                if (!string.IsNullOrWhiteSpace(s))
                    list.Add(s!);
            }
            return list;
        }
    }
}
