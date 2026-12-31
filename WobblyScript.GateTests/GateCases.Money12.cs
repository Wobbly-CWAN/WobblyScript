using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>Real money (RM).</summary>
    internal static partial class GateCases
    {
        private const string MoneyPermission = ", \"permissions\": [\"players.money\"]";

        private const string TillMain = @"
out = {}
burgers = 0
function who(id) for _, p in ipairs(players.all()) do if p.id == tostring(id) then return p end end end
function note(ok, why) out[#out + 1] = why or tostring(ok) end
function take(id, n) note(who(id):take_money(n or 5)) end
function give(id, n) note(who(id):give_money(n or 5)) end
function buy(id) local paid, why = who(id):take_money(5) if paid then burgers = burgers + 1 end note(paid, why) end
";

        private const string PayingMode = TillMain + "modes.register{ id = 'm', on_start = function() take(2) end }";

        /// <summary>The host, player 1, and P2 on another PC, each with 100; cheats on, the permission ticked.</summary>
        private static (Rig, PackRuntime) Till(string main = TillMain, string id = "town")
        {
            var rig = Hosted(Signed(SteamA, local: true));
            rig.Host.CheatsOn = true;
            Join(rig, 2, Signed(SteamB, 2));
            return (rig, Shop(rig, main, id));
        }

        private static PackRuntime Shop(Rig rig, string main, string id)
        {
            rig.Approved.Add(id + "/players.money");
            rig.Host.Wallet.Purse[1] = rig.Host.Wallet.Purse[2] = 100;
            return rig.Load12(id, main, MoneyPermission);
        }

        private static int gone;

        /// <summary>Runs code in a scope that stays, so that what waits in it goes on waiting.</summary>
        private static void Go(Rig rig, PackRuntime pack, string code)
        {
            var scope = pack.NewScope("addon:go" + gone++);
            rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, Fn = pack.Script.LoadString(code, null, "go"), What = "go" });
            rig.Idle();
        }

        private static void Reply(Rig rig, MoneyAnswer answer)
        {
            rig.Host.Wallet.Asked.Last().Answer(answer);
            rig.Idle();
        }

        private static void Finish(Rig rig)
        {
            var held = rig.Host.Wallet.Held.ToList();
            rig.Host.Wallet.Held.Clear();
            held.ForEach(run => run());
            rig.Idle();
        }

        private static string Out(Rig rig, PackRuntime pack) => Ask(rig, pack, "table.concat(out, ';')");

        private static void Expect(Rig rig, PackRuntime pack, string outcome, int questions, string moved, string what)
        {
            Check.Equal(outcome, Out(rig, pack), what + ": the answers");
            Check.Equal(questions, rig.Host.Wallet.Asked.Count, what + ": the questions");
            Check.Equal(moved, string.Join(", ", rig.Host.Wallet.Moved), what + ": the money");
        }

        private static void Clean(Rig rig) =>
            Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error", StringComparison.Ordinal)), "errors: " + rig.LastErrors());

        private static void Money12(List<GateCase> list)
        {
            Add(list, "RM1", () =>
            {
                var (rig, pack) = Till();
                foreach (var call in new[] { "take_money", "give_money" })
                    foreach (var amount in new[] { "0", "-1", "1.5", "'5'", "nil", "math.huge", "3e9", "0/0" })
                        Refuses(rig, pack, "who(2):" + call + "(" + amount + ")",
                            "bad argument #1 to '" + call + "' (a whole number from 1 to 2147483647)");
                Refuses(rig, pack, "who(2).take_money(5)", "call it with ':' like player:take_money(amount)");
                Refuses(rig, pack, "who(2):take_money(5, 6)", null);
                Expect(rig, pack, "", 0, "", "bad amounts");
                return "errors, nobody asked";
            });

            Add(list, "RM2", () =>
            {
                var (rig, pack) = Till();
                void Both(string why)
                {
                    Go(rig, pack, "out = {} take(2) give(2)");
                    Expect(rig, pack, why + ";" + why, 0, "", why);
                }
                rig.Host.CheatsOn = false;
                Both("cheats off");
                rig.Host.CheatsOn = true;
                rig.Approved.Remove("town/players.money");
                Both("not allowed");
                rig.Approved.Add("town/players.money");
                rig.Host.Wallet.Unmodded.Add(2);
                Both("needs mods");
                rig.Host.Wallet.Unmodded.Clear();
                rig.Host.NoMoney = true;
                Both("not available right now");
                rig.Host.NoMoney = false;
                rig.Host.IsAuthority = false;
                Both("not the host");
                rig.Host.IsAuthority = true;
                Go(rig, pack, "kept = who(2)");
                Leave(rig, 2);
                Go(rig, pack, "out = {} note(kept:take_money(5)) note(kept:give_money(5))");
                Expect(rig, pack, "player left;player left", 0, "", "left");
                return "each reason, no question";
            });

            Add(list, "RM3", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "", 1, "", "it waits");
                var question = rig.Host.Wallet.Asked[0];
                Check.Equal(2u, question.Id, "who is asked");
                Check.Equal("\"" + question.Title + "\" uses your real money. It can take and give money while it runs. Allow?",
                    question.Text, "the text");
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "true", 1, "take 2 5", "allowed");
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "true;true", 1, "take 2 5, take 2 5", "the second");
                Check.Equal(90, rig.Host.Wallet.Purse[2], "the purse");
                return "one question, then none";
            });

            Add(list, "RM4", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                Reply(rig, MoneyAnswer.No);
                Go(rig, pack, "take(2) give(2) take(2)");
                Expect(rig, pack, "said no;said no;said no;said no", 1, "", "no");
                Leave(rig, 2);
                Join(rig, 7, Signed(SteamB, 3));
                Go(rig, pack, "out = {} take(7)");
                Expect(rig, pack, "said no", 1, "", "after leaving and joining");
                Join(rig, 8, Signed(EpicA, 4, kind: "epic"));
                Go(rig, pack, "out = {} take(8)");
                Expect(rig, pack, "", 2, "", "somebody else is asked");
                return "one question, also after joining again";
            });

            Add(list, "RM5", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                Reply(rig, MoneyAnswer.None);
                Pass(rig, 10);
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "no answer;no answer", 1, "", "after 10 s");
                Pass(rig, 51);
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "no answer;no answer", 2, "", "after 61 s");
                Reply(rig, MoneyAnswer.Failed);
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "no answer;no answer;not available right now", 3, "", "a question that failed");
                return "asked again after a minute";
            });

            Add(list, "RM6", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "still being asked", 1, "", "the second");
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "still being asked;true", 1, "take 2 5", "one take");
                return "one take";
            });

            Add(list, "RM7", () =>
            {
                var (rig, pack) = Till();
                rig.Host.Wallet.Purse[2] = 3;
                Go(rig, pack, "buy(2)");
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "not enough money", 1, "", "too little");
                Check.Equal(3, rig.Host.Wallet.Purse[2], "the purse");
                Check.Equal("0", Ask(rig, pack, "burgers"), "no burger");
                return "all or nothing";
            });

            Add(list, "RM8", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                Leave(rig, 2);
                Reply(rig, MoneyAnswer.Left);
                Expect(rig, pack, "player left", 1, "", "during the question");

                Join(rig, 3, Signed(EpicA, 3, kind: "epic"));
                Go(rig, pack, "out = {} take(3)");
                Leave(rig, 3);
                Reply(rig, MoneyAnswer.Yes);        // their answer and their leaving cross
                Expect(rig, pack, "player left", 2, "", "yes from somebody gone");

                Join(rig, 4, Signed("76561190000000004", 4));
                rig.Host.Wallet.Hold = true;
                Go(rig, pack, "out = {} buy(4)");
                Reply(rig, MoneyAnswer.Yes);
                Leave(rig, 4);
                Finish(rig);
                Expect(rig, pack, "player left", 3, "", "during the take");
                Check.Equal("0", Ask(rig, pack, "burgers"), "not sold");
                Clean(rig);
                return "player left, nothing moved";
            });

            Add(list, "RM9", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                rig.Host.CheatsOn = false;
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "cheats off", 1, "", "cheats went off");
                rig.Host.CheatsOn = true;
                Join(rig, 3, Signed(EpicA, 3, kind: "epic"));
                Go(rig, pack, "out = {} take(3)");
                rig.Approved.Remove("town/players.money");
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "not allowed", 2, "", "the permission was taken back");
                return "the reason, nothing taken";
            });

            Add(list, "RM10", () =>
            {
                var (rig, pack) = Till(PayingMode);
                rig.S.SwitchMode("town:m");
                rig.Idle();
                rig.S.SwitchMode("none");
                rig.Idle();
                Check.That(rig.Host.Wallet.Asked[0].Closed, "the question stays open");
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "", 1, "", "the mode ended");

                Go(rig, pack, "take(2)");
                rig.S.SwitchMode("town:m");
                rig.Idle();
                Check.That(rig.Host.Wallet.Asked[1].Closed, "the question stays open over a mode's start");
                Expect(rig, pack, "not available right now", 3, "", "a function that goes on gets an answer");
                rig.S.SwitchMode("none");
                rig.Idle();

                Go(rig, pack, "out = {} t = task.spawn(function() take(2) end)");
                Do(rig, pack, "t:cancel() return 1");
                Reply(rig, MoneyAnswer.Yes);
                Expect(rig, pack, "", 4, "", "cancelled while asking");

                Join(rig, 3, Signed(EpicA, 3, kind: "epic"));
                Go(rig, pack, "take(3)");
                rig.S.StopAll("the host's connection dropped", false);
                Check.That(rig.Host.Wallet.Asked[4].Closed, "the question stays open after a stop");
                Reply(rig, MoneyAnswer.Yes);
                Check.Equal("", string.Join(", ", rig.Host.Wallet.Moved), "nothing moved");
                Clean(rig);
                return "closed, nothing runs on";
            });

            Add(list, "RM11", () =>
            {
                const string rest = " paid 5 to ";
                var (rig, pack) = Till(PayingMode);
                void Once(int lines, string what)
                {
                    Check.Equal(lines, rig.Host.Feeds.Count(f => f.StartsWith("P2" + rest, StringComparison.Ordinal) &&
                        f.EndsWith(", but the game had just ended, so they got nothing for it", StringComparison.Ordinal)), what + ": feed");
                    Check.Equal(lines, rig.Host.LogCount("player 2" + rest), what + ": log");
                    Check.Equal(0, rig.Host.LogCount("P2" + rest), what + ": a name in the log");
                }
                rig.Host.Wallet.Hold = true;
                rig.S.SwitchMode("town:m");
                rig.Idle();
                Reply(rig, MoneyAnswer.Yes);
                rig.S.SwitchMode("none");
                Finish(rig);
                Once(1, "the mode ended");

                rig.Host.Wallet.Purse[2] = 3;
                rig.S.SwitchMode("town:m");
                rig.Idle();
                Reply(rig, MoneyAnswer.Yes);
                rig.S.SwitchMode("none");
                Finish(rig);
                Once(1, "nothing was taken");

                rig.Host.Wallet.Purse[2] = 100;
                Go(rig, pack, "t = task.spawn(function() take(2) end)");
                Reply(rig, MoneyAnswer.Yes);
                Do(rig, pack, "t:cancel() return 1");
                Finish(rig);
                Once(2, "cancelled");

                Go(rig, pack, "give(2)");
                rig.S.StopAll("the host's connection dropped", false);
                Finish(rig);
                Once(2, "a gift");

                pack = Shop(rig, TillMain, "town");
                Go(rig, pack, "take(2)");
                Reply(rig, MoneyAnswer.Yes);
                rig.S.StopAll("the host's connection dropped", false);
                Finish(rig);
                Once(3, "the pack stopped");
                return "one line each, only for money taken";
            });

            Add(list, "RM12", () =>
            {
                var (rig, pack) = Till(TillMain + "modes.register{ id = 'm', on_start = function() end }");
                var other = Shop(rig, TillMain, "other");
                Go(rig, pack, "take(2)");
                Reply(rig, MoneyAnswer.No);
                Go(rig, other, "take(2)");
                Expect(rig, other, "", 2, "", "another pack asks for itself");
                Reply(rig, MoneyAnswer.Yes);
                rig.S.SwitchMode("town:m");
                rig.Idle();
                Go(rig, pack, "take(2)");
                Reply(rig, MoneyAnswer.Yes);
                Check.Equal(3, rig.Host.Wallet.Asked.Count, "asked again after a start, a no included");
                rig.S.SwitchMode("none");
                rig.Idle();
                Go(rig, pack, "take(2)");
                Check.Equal(4, rig.Host.Wallet.Asked.Count, "asked again after an end, a yes included");
                Go(rig, other, "take(2)");
                Check.Equal(4, rig.Host.Wallet.Asked.Count, "the other pack's yes stays");
                return "per pack, until a mode starts or ends";
            });

            Add(list, "RM13", () =>
            {
                var (rig, pack) = Till();
                Join(rig, 3, Signed(SteamA, 1, 1, local: true));
                rig.Host.Wallet.Purse[3] = 100;
                Go(rig, pack, "take(1) give(1) take(3) give(3)");
                Expect(rig, pack, "true;true;true;true", 0, "take 1 5, give 1 5, take 3 5, give 3 5", "the host's PC");
                Do(rig, pack, "local n = time.now() who(1):give_money(1) assert(time.now() == n) return 1");
                rig.Host.Wallet.Moved.Clear();
                var scope = pack.NewScope("addon:frame");
                rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, Fn = pack.Script.LoadString("out = {} give(1)", null, "go"), What = "go" });
                rig.Frame();
                Check.Equal(0, scope.Sleepers.Count, "it waited");
                Expect(rig, pack, "true", 0, "give 1 5", "in the same frame");
                return "no question, answered at once";
            });

            Add(list, "RM14", () =>
            {
                var (rig, pack) = Till(TillMain + @"
function tail(id) return who(id):take_money(5) end
modes.register{ id = 'm', on_start = function() end,
  on_stop = function() local ok, e = pcall(take, 1) out[#out + 1] = tostring(e) end }");
                Go(rig, pack, "note(tail(2))");
                Reply(rig, MoneyAnswer.Yes);
                Go(rig, pack, "note(tail(1))");
                Expect(rig, pack, "true;true", 1, "take 2 5, take 1 5", "as a tail call");
                Join(rig, 3, Signed(EpicA, 3, kind: "epic"));
                rig.Host.Wallet.Purse[3] = 100;
                Go(rig, pack, "out = {} local ran, ok, why = pcall(function() return who(3):take_money(5) end) note(ran) note(ok, why)");
                Reply(rig, MoneyAnswer.Yes);
                Check.Equal("true;true", Out(rig, pack), "inside pcall");

                Join(rig, 4, Signed("76561190000000004", 4));
                foreach (var id in new[] { 1, 4 })
                    Refuses(rig, pack, "table.sort({ 2, 1 }, function() who(" + id + "):take_money(5) return false end)",
                        "doesn't work inside table.sort, string.gsub or __tostring");
                rig.S.SwitchMode("town:m");
                rig.Idle();
                Do(rig, pack, "out = {} return 1");
                rig.S.SwitchMode("none");
                rig.Idle();
                Check.That(Out(rig, pack).EndsWith("player.take_money doesn't work here: the mode or the world is ending",
                    StringComparison.Ordinal), "on_stop: " + Out(rig, pack));
                Check.Equal(2, rig.Host.Wallet.Asked.Count, "asked where a function can't wait");
                Check.Equal(3, rig.Host.Wallet.Moved.Count, "moved where a function can't wait");
                return "tail call, pcall; refused in table.sort and on_stop";
            });

            Add(list, "RM15", () =>
            {
                var (rig, pack) = Till();
                rig.Host.Wallet.Hold = true;
                Go(rig, pack, "for i = 1, 32 do task.spawn(function() take(1, 1) end) end");
                Go(rig, pack, "take(1, 1)");
                Expect(rig, pack, "too many at once", 0, "", "the 33rd");
                Check.Equal(32, rig.Host.Wallet.Held.Count, "open");
                Finish(rig);
                Go(rig, pack, "out = {} take(1, 1)");
                Check.Equal(1, rig.Host.Wallet.Held.Count, "room again");
                Finish(rig);
                Check.Equal("true", Out(rig, pack), "after the others");
                Check.Equal(67, rig.Host.Wallet.Purse[1], "the purse");
                return "32 at a time";
            });

            Add(list, "RM16", () =>
            {
                var (rig, pack) = Till();
                Go(rig, pack, "take(2)");
                Reply(rig, MoneyAnswer.Yes);
                Leave(rig, 2);
                Join(rig, 2, Signed(SteamB, 3));
                Go(rig, pack, "take(2)");
                Expect(rig, pack, "true", 2, "take 2 5", "back again");
                return "asked again";
            });

            Add(list, "RM17", () =>
            {
                var (rig, pack) = Till();
                rig.Host.Wallet.Purse[2] = 12;
                Go(rig, pack, "buy(2)");
                Go(rig, pack, "buy(2)");
                Reply(rig, MoneyAnswer.Yes);
                Go(rig, pack, "buy(2) buy(2) buy(1)");
                Expect(rig, pack, "still being asked;true;true;not enough money;true", 1, "take 2 5, take 2 5, take 1 5", "buying");
                Check.Equal("3", Ask(rig, pack, "burgers"), "a burger per payment");
                Check.Equal(2, rig.Host.Wallet.Purse[2], "the purse");
                return "3 payments, 3 burgers";
            });

            Add(list, "RM18", () =>
            {
                var rig = new Rig();
                rig.Host.CheatsOn = true;
                rig.Approved.Add("old/players.money");
                var dir = Rig.Dir12("old", "", MoneyPermission, "1.1");
                var pack = rig.Start(dir);
                Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                rig.Idle();
                foreach (var call in new[] { "take_money", "give_money" })
                    Check.That(rig.Eval(pack, "players.all()[1]:" + call + "(5) return 1") == null, "a 1.1 pack calls " + call);
                Check.Equal("", string.Join(", ", rig.Host.Wallet.Moved), "moved");
                return "not there for a 1.1 pack";
            });
        }
    }
}
