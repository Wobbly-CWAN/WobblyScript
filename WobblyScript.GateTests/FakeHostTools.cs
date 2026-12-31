using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>
    /// Host Tools 0.4.0's module "hosttools" as docs/script-calls.md there describes it, only what Vote Kick uses
    /// (Packs/votekick/hosttools-contract.txt, VK15), over the fake host's players.
    /// </summary>
    internal sealed class FakeHt
    {
        public const string Grant = "hosttools.kick";
        public const string Label = "Kick joined players (they can come back)";
        private const string NotCustom = "not a custom game";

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
        /// <summary>A failure word kick answers with, though can_kick says yes.</summary>
        public string KickFails;
        /// <summary>Too many kicks by scripts lately.</summary>
        public bool Rated;
        public ScriptModule Module { get; private set; }

        private FakeHt(Rig rig) => this.rig = rig;

        public int PcOf(uint id) => Pc.TryGetValue(id, out int pc) ? pc : 100 + (int)id;

        private List<uint> SamePc(uint id) => rig.Host.PlayerList.Select(p => p.Id).Where(q => PcOf(q) == PcOf(id))
            .OrderBy(q => Guests.Contains(q)).ThenBy(q => q).ToList();

        public void Emote(uint id, string key) =>
            Module.Raise("emoted", ScriptValue.PlayerWithId(id), ScriptValue.Of(key));

        public static FakeHt Add(Rig rig)
        {
            var ht = new FakeHt(rig);
            var m = ht.Module = rig.Module("hosttools", owner: "Host Tools");
            m.Permission(Grant, Label);
            m.Function("same_pc", c => ht.Read(c, id =>
            {
                var t = new ScriptTable();
                var all = ht.SamePc(id);
                for (int i = 0; i < all.Count; i++) t[i + 1] = ScriptValue.PlayerWithId(all[i]);
                c.Return(ScriptValue.Of(t));
            }));
            m.Function("pc", c => ht.Read(c, id => c.Return(ScriptValue.Of((double)ht.PcOf(id)), ScriptValue.Of(true))));
            m.Function("can_kick", c =>
            {
                uint id = ht.Player(c, 0);
                var scope = ht.Scope(id, c.Args.OptText(1, "player"));
                var why = ht.Why(id, scope);
                c.Return(ScriptValue.Of(why == null), ScriptValue.Of(why ?? scope));
            });
            m.Function("kick", c =>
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
            m.Function("can_kick").Needs(Grant);
            m.Function("kick").Needs(Grant);
            m.Property("thumbs_up", () => Key(ht.Up));
            m.Property("thumbs_down", () => Key(ht.Down));
            m.Event("emoted");
            return ht;
        }

        private static ScriptValue Key(string key) => key == null ? ScriptValue.Nil : ScriptValue.Of(key);

        // A read about a player answers only in a custom game.
        private void Read(ScriptCall c, Action<uint> answer)
        {
            uint id = Player(c, 0);
            if (rig.Host.Session != SessionKind.CustomGame) c.Return(ScriptValue.Nil, ScriptValue.Of(NotCustom));
            else answer(id);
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
            if (rig.Host.Session != SessionKind.CustomGame) return NotCustom;
            if (leaving.Any(q => PcOf(q) == 0)) return "the host";
            if (leaving.Any(q => Staff.Contains(q))) return "a staff member";
            if (leaving.Any(q => Leaving.Contains(q))) return "already leaving";
            if (Rated) return "too soon";
            return null;
        }
    }
}
