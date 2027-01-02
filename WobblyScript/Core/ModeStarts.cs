using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>What <c>ScriptModes</c> does, for a mod: the installed modes, and starting and stopping one.</summary>
    internal static class ModeStarts
    {
        /// <summary>Every mode of every pack whose manifest can be read, by name, then id.</summary>
        public static List<ScriptModeInfo> All(PackRegistry registry, Scheduler scheduler)
        {
            var on = new HashSet<string>(scheduler.ModeKeys(), StringComparer.Ordinal);
            return registry.Packs.Where(p => p.State != PackState.Duplicate && p.Manifest != null)
                .SelectMany(p => p.Manifest.Modes.Select(m => Info(p.Id, m, on.Contains(p.Id + ":" + m.Id))))
                .OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();
        }

        /// <summary>Reads the packs again; other mods are told only when the list is different, or the world is new.</summary>
        public static void Scan(PackRegistry registry, ModeNews news, bool newWorld)
        {
            var before = Seen(registry);
            registry.Scan(newWorld);
            // Not on every scan: our windows scan when they open, and a page that redraws on Changed would go round.
            if (newWorld || Seen(registry) != before) news.Moved();
        }

        private static string Seen(PackRegistry registry) =>
            string.Join("\n", registry.Packs.Select(p => p.Id + " " + p.Manifest?.Version + " " + p.State));

        /// <summary>The mode that runs, or null.</summary>
        public static ScriptModeInfo Running(Scheduler scheduler)
        {
            var active = scheduler.ActiveMode;
            return active == null ? null : Info(active.Pack.Info.Id, active.Mode.Decl, true);
        }

        /// <summary>Asks for a mode; it's switched on in the next Tick.</summary>
        /// <returns>null, or why not.</returns>
        public static string Start(PackRegistry registry, Scheduler scheduler, SessionFlow flow, string by, string id, string map)
        {
            if (!scheduler.OnMainThread) return "only from the game's main thread";
            if (!scheduler.Host.IsAuthority) return Reasons.NotHost;
            if (map != null && !PackManifest.Plain(map, Limits.MaxMapText))
                return "map must be 1 to " + Limits.MaxMapText + " characters" + PackManifest.NoControl;
            if (!flow.Started)
            {
                if (!flow.Blocked) return "the script packs haven't started yet, try again in a moment";
                return flow.Kind == SessionKind.Vanilla
                    ? "script packs don't run in this game: it was started with the game's own Host button"
                    : "no script packs run in this world";
            }

            int colon = id?.IndexOf(':') ?? -1;
            var info = colon > 0 ? registry.Get(id.Substring(0, colon)) : null;
            if (info?.Manifest == null || !info.Manifest.Modes.Any(m => info.Id + ":" + m.Id == id))
                return Texts.Cut("unknown game mode " + id, Limits.ReasonChars);
            var why = NotRunning(scheduler, info);
            if (why != null) return Texts.Cut(why, Limits.ReasonChars);
            if (!scheduler.ModeKeys().Contains(id)) return "the pack has no such mode";
            return scheduler.RequestHostStart(by, id, map);
        }

        /// <summary>Ends the mode that runs and takes back a start that waits.</summary>
        /// <returns>False when there is neither, or this PC isn't the host.</returns>
        public static bool Stop(Scheduler scheduler, string by, string why) =>
            scheduler.OnMainThread && scheduler.Host.IsAuthority && scheduler.RequestHostStop(by, why);

        private static string NotRunning(Scheduler scheduler, PackInfo info)
        {
            var name = info.Manifest.Name;
            // A pack whose code was refused reads as off again once the folders were read anew.
            var state = info.State;
            var reason = info.Reason;
            if (state == PackState.Off && info.Enabled && scheduler.Asked(info.Id) is PackInfo asked && asked.State == PackState.Refused)
            {
                state = asked.State;
                reason = asked.Reason;
            }
            switch (state)
            {
                case PackState.Running: return null;
                case PackState.Loading: return name + " is still loading, try again in a moment";
                case PackState.NotLoaded:
                case PackState.Refused:
                case PackState.Faulted: return name + " can't run: " + reason;
                default: return name + " is off in this world";
            }
        }

        private static ScriptModeInfo Info(string pack, ModeDecl decl, bool on) => new ScriptModeInfo
        {
            Id = pack + ":" + decl.Id,
            Name = decl.Name,
            ShortName = decl.ShortName,
            Pack = pack,
            PlayersFrom = decl.From,
            PlayersTo = decl.To,
            WithoutMap = decl.WithoutMap,
            HasMaps = decl.Maps != null && decl.Maps.Count > 0,
            IsOn = on,
            Needs = decl.Needs?.Select(Need).ToList().AsReadOnly(),
        };

        private static ScriptModeNeed Need(NeedDecl need) => new ScriptModeNeed
        {
            Tag = need.Tag,
            Name = need.Name,
            Part = need.Part,
            Kind = need.Kind,
            About = need.About,
            Least = need.Least,
            Most = need.Most,
            Numbered = need.Numbered,
            Inside = need.Inside,
            Values = need.Values?.Select(v => new ScriptModeValue { Name = v.Name, Type = v.Type, About = v.About, Default = v.Default })
                .ToList().AsReadOnly(),
        };
    }
}
