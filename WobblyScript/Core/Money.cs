using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>One pack's <c>player:take_money</c> and <c>player:give_money</c>, and who said what to them.</summary>
    internal sealed class Money
    {
        private sealed class Question
        {
            public Action Close;
            public Action<string> Refuse;
        }

        private readonly PackRuntime pack;
        private readonly Dictionary<uint, Question> open = new Dictionary<uint, Question>();
        private readonly HashSet<uint> yes = new HashSet<uint>();
        /// <summary>By player and, so that leaving and joining again asks nothing new, by account.</summary>
        private readonly HashSet<string> no = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Who didn't answer: when they may be asked again.</summary>
        private readonly Dictionary<uint, double> silent = new Dictionary<uint, double>();
        private int moving;

        public Money(PackRuntime pack) => this.pack = pack;

        public DynValue Call(PlayerRef p, CallCtx c, bool take)
        {
            var v = c.Args[0];
            double n = v.Type == DataType.Number ? v.Number : 0;
            if (!(n >= 1 && n <= int.MaxValue && n == Math.Floor(n)))
                throw new ScriptRuntimeException("bad argument #1 to '" + (take ? "take_money" : "give_money") +
                    "' (a whole number from 1 to " + int.MaxValue + ")");
            return Awaited.For(c, (finish, waits) =>
                Start(c.Name, p.Id, (int)n, take, waits, why => finish(why == null
                    ? new[] { DynValue.True }
                    : new[] { DynValue.False, DynValue.NewString(why) })));
        }

        private void Start(string call, uint id, int amount, bool take, Func<bool> waits, Action<string> finish)
        {
            var why = Refusal(call, id);
            if (why != null) finish(why);
            else if (pack.Host.PlayerById(id).Value.IsLocal || yes.Contains(id)) Move(id, amount, take, waits, finish);
            else if (open.ContainsKey(id)) finish(Reasons.StillAsked);
            else if (Keys(id).Any(no.Contains)) finish(Reasons.SaidNo);
            else if (silent.TryGetValue(id, out var again) && pack.Host.RealTime < again) finish(Reasons.NoAnswer);
            else Ask(call, id, amount, take, waits, finish);
        }

        // Before anybody is asked, and again after the answer.
        private string Refusal(string call, uint id)
        {
            var host = pack.Host;
            if (!host.IsAuthority) return Reasons.NotHost;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersMoney, call);
            if (denied != null) return denied;
            if (!host.CheatsOn) return Reasons.CheatsOff;
            if (host.PlayerById(id) == null) return Reasons.PlayerLeft;
            return host.Money == null ? Reasons.NotNow : host.Money.Ready(id);
        }

        private void Ask(string call, uint id, int amount, bool take, Func<bool> waits, Action<string> finish)
        {
            var question = new Question { Refuse = finish };
            open[id] = question;
            var name = Texts.CleanName(pack.Name);
            var close = pack.Host.Money.Ask(id, name,
                "\"" + name + "\" uses your real money. It can take and give money while it runs. Allow?",
                answer =>
                {
                    // Not there: the question was closed, and its call answered then.
                    if (!open.TryGetValue(id, out var asked) || asked != question) return;
                    open.Remove(id);
                    Answered(call, id, amount, take, answer, waits, finish);
                });
            question.Close = close;
        }

        private void Answered(string call, uint id, int amount, bool take, MoneyAnswer answer, Func<bool> waits, Action<string> finish)
        {
            switch (answer)
            {
                case MoneyAnswer.Yes:
                    if (pack.Host.PlayerById(id) != null) yes.Add(id);
                    var why = Refusal(call, id);
                    if (why != null) finish(why);
                    else if (waits()) Move(id, amount, take, waits, finish);
                    break;
                case MoneyAnswer.No:
                    no.UnionWith(Keys(id));
                    finish(Reasons.SaidNo);
                    break;
                case MoneyAnswer.None:
                    silent[id] = pack.Host.RealTime + Limits.MoneyAskAgainSeconds;
                    finish(Reasons.NoAnswer);
                    break;
                case MoneyAnswer.Left:
                    finish(Reasons.PlayerLeft);
                    break;
                default:
                    finish(Reasons.NotNow);
                    break;
            }
        }

        private IEnumerable<string> Keys(uint id)
        {
            yield return "player " + id;
            pack.Scheduler.People.SeeNew(id);
            var account = pack.Scheduler.People.Of(id);
            if (account.Kind != null) yield return account.Kind + " " + account.Key + " " + account.Seat;
        }

        private void Move(uint id, int amount, bool take, Func<bool> waits, Action<string> finish)
        {
            if (moving >= Limits.MaxMoneyMoves)
            {
                finish(Reasons.TooMany);
                return;
            }
            moving++;
            var player = Texts.CleanName(pack.Host.PlayerById(id).Value.Name);
            Action<string> done = why =>
            {
                moving--;
                if (take && why == null && !waits()) Lost(id, player, amount);
                finish(why);
            };
            if (take) pack.Host.Money.Take(id, amount, done);
            else pack.Host.Money.Give(id, amount, done);
        }

        // Taken, and nothing runs that could hand out what it was for. The log has no names.
        private void Lost(uint id, string player, int amount)
        {
            var rest = " paid " + amount + " to " + Texts.CleanName(pack.Name) +
                ", but the game had just ended, so they got nothing for it";
            pack.Host.Log(LogLevel.Warning, "[" + pack.Info.Id + "] player " + id + rest);
            pack.Host.Feed(player + rest);
        }

        /// <summary>A yes ends with the player; a no stays.</summary>
        public void Left(uint id)
        {
            yes.Remove(id);
            silent.Remove(id);
        }

        /// <summary>A mode of the pack starts or ends, or the pack stops: every answer ends, open questions are closed.</summary>
        public void Reset()
        {
            yes.Clear();
            no.Clear();
            silent.Clear();
            var asked = open.Values.ToList();
            open.Clear();
            foreach (var question in asked)
            {
                question.Close();
                question.Refuse(Reasons.NotNow);      // a function of the script itself goes on past a mode switch
            }
        }
    }
}
