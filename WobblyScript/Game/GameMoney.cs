using System;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The toolkit behind <see cref="IMoney"/>.</summary>
    internal sealed class GameMoney : IMoney
    {
        private readonly WobblyScriptPlugin plugin;

        public GameMoney(WobblyScriptPlugin plugin) => this.plugin = plugin;

        public string Ready(uint id)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid) return Reasons.PlayerLeft;
            return p.IsLocal || p.Peer != null ? null : Reasons.NeedsMods;
        }

        public Action Ask(uint id, string title, string text, Action<MoneyAnswer> done) =>
            ModNotify.Prompt(plugin, Net.PlayerById(id), title, text, new[] { "Allow", "No thanks" }, a => done(Answer(a)),
                new ModPromptOptions { TimeoutSeconds = 60 }).Close;

        private static MoneyAnswer Answer(ModPromptAnswer a)
        {
            switch (a.How)
            {
                case ModPromptEnd.Chosen: return a.Choice == 0 ? MoneyAnswer.Yes : MoneyAnswer.No;
                case ModPromptEnd.TimedOut:
                case ModPromptEnd.ClosedByGame: return MoneyAnswer.None;
                case ModPromptEnd.PlayerLeft: return MoneyAnswer.Left;
                default: return MoneyAnswer.Failed;
            }
        }

        // The toolkit's ways to take don't do it all or not at all, and for a player without mods don't ask.
        public void Take(uint id, int amount, Action<string> done) => done(Reasons.NotNow);

        // Never a negative amount here: that takes money without asking, and a part of it when there's too little.
        public void Give(uint id, int amount, Action<string> done) =>
            Net.PlayerById(id).ExchangeMoney(plugin, false, amount, r => done(Why(r)));

        private static string Why(ModMoneyResult r)
        {
            if (r.Status == ModMoneyStatus.Done) return null;
            switch (r.Outcome)
            {
                case ModMoneyOutcome.Refused:
                case ModMoneyOutcome.RecentlyRefused: return Reasons.SaidNo;
                case ModMoneyOutcome.TimedOut: return Reasons.NoAnswer;
                case ModMoneyOutcome.GiftPending: return Reasons.StillAsked;
                case ModMoneyOutcome.NoToolkit: return Reasons.NeedsMods;
                case ModMoneyOutcome.TargetLeft: return Reasons.PlayerLeft;
                default: return Reasons.NotNow;
            }
        }
    }
}
