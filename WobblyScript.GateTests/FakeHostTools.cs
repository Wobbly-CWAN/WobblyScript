using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>
    /// Host Tools 0.3.0's hosttools.info, hosttools.kick and hosttools.emotes as docs/script-calls.md there describes them,
    /// only the calls Vote Kick makes (Packs/votekick/hosttools-contract.txt, VK15), over the fake host's players.
    /// </summary>
    internal sealed class FakeHt
    {
        public const string Grant = "hosttools.kick";
        public const string Label = "Kick joined players (they can come back)";

        public sealed class Made
        {
            public uint Id;
            public string Scope, Reason, Message;
            public bool ForPlayer;
        }

        private readonly Rig rig;
        /// <summary>PC numbers by player id; a player without one has a PC of their own. 0 is the host's PC.</summary>
        public readonly Dictionary<uint, int> Pc = new Dictionary<uint, int>();
        public readonly HashSet<uint> Guests = new HashSet<uint>();
        public readonly HashSet<uint> Staff = new HashSet<uint>();
        public readonly HashSet<uint> Leaving = new HashSet<uint>();
        public readonly List<Made> Kicks = new List<Made>();
        /// <summary>Null as on a game version whose emote keys aren't known.</summary>
        public string Up = "Thumbs Up", Down = "Thumbs Down";
        /// <summary>A failure word kick.kick answers with, though can says yes.</summary>
        public string KickFails;
        /// <summary>Too many kicks by scripts lately.</summary>
        public bool Rated;
        public readonly List<ScriptModule> Modules = new List<ScriptModule>();
        private ScriptModule emotes;

        private FakeHt(Rig rig) => this.rig = rig;

        public int PcOf(uint id) => Pc.TryGetValue(id, out int pc) ? pc : 100 + (int)id;

        private List<uint> SamePc(uint id) => rig.Host.PlayerList.Select(p => p.Id).Where(q => PcOf(q) == PcOf(id))
            .OrderBy(q => Guests.Contains(q)).ThenBy(q => q).ToList();

        public void Emote(uint id, string key) =>
            emotes.Raise("played", ScriptValue.PlayerWithId(id), ScriptValue.Of(key));

        public static FakeHt Add(Rig rig)
        {
            var ht = new FakeHt(rig);
            var info = rig.Module("hosttools.info");
            info.Function("same_pc", c =>
            {
                uint id = ht.Player(c, 0);
                var t = new ScriptTable();
                var all = ht.SamePc(id);
                for (int i = 0; i < all.Count; i++) t[i + 1] = ScriptValue.PlayerWithId(all[i]);
                c.Return(ScriptValue.Of(t));
            });
            info.Function("pc", c => c.Return(ScriptValue.Of((double)ht.PcOf(ht.Player(c, 0))), ScriptValue.Of(true)));

            var kick = rig.Module("hosttools.kick", 1, Grant, Label);
            kick.Function("can", c =>
            {
                uint id = ht.Player(c, 0);
                var scope = ht.Scope(id, c.Args.OptText(1, "player"));
                var why = ht.Why(id, scope);
                c.Return(ScriptValue.Of(why == null), ScriptValue.Of(why ?? scope));
            });
            kick.Function("kick", c =>
            {
                uint id = ht.Player(c, 0);
                var opts = c.Args.OptTable(1, null);
                var asked = opts?["scope"].AsText ?? "player";
                if (asked != "player" && asked != "pc") { c.Error("bad scope"); return; }
                if (c.ForPlayer && !c.Require(Grant)) return;
                var scope = ht.Scope(id, asked);
                var why = ht.Why(id, scope) ?? ht.KickFails;
                if (why == null)
                    ht.Kicks.Add(new Made { Id = id, Scope = scope, Reason = opts?["reason"].AsText, Message = opts?["message"].AsText, ForPlayer = c.ForPlayer });
                c.Return(ScriptValue.Of(why == null), ScriptValue.Of(why ?? scope));
            });

            ht.emotes = rig.Module("hosttools.emotes");
            ht.emotes.Function("thumbs_up", c => Key(c, ht.Up));
            ht.emotes.Function("thumbs_down", c => Key(c, ht.Down));
            ht.emotes.Event("played");
            ht.Modules.AddRange(new[] { info, kick, ht.emotes });
            return ht;
        }

        private static void Key(ScriptCall c, string key)
        {
            if (key != null) c.Return(ScriptValue.Of(key));
            else c.Return(ScriptValue.Nil, ScriptValue.Of("unknown"));
        }

        private uint Player(ScriptCall c, int i)
        {
            uint id = c.Args.PlayerId(i) ?? 0;
            if (rig.Host.PlayerById(id) == null) throw c.Args.Gone(i);
            return id;
        }

        // A PC's first player can't leave alone, so for them it takes the whole PC.
        private string Scope(uint id, string asked) => SamePc(id)[0] == id ? "pc" : asked;

        private string Why(uint id, string scope)
        {
            var leaving = scope == "pc" ? SamePc(id) : new List<uint> { id };
            if (rig.Host.Session != SessionKind.CustomGame) return "not_custom_game";
            if (leaving.Any(q => PcOf(q) == 0)) return "host";
            if (leaving.Any(q => Staff.Contains(q))) return "staff";
            if (leaving.Any(q => Leaving.Contains(q))) return "leaving";
            if (Rated) return "rate";
            return null;
        }
    }
}
