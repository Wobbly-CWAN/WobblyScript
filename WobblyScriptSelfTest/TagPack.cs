// Stage 9's copy of the bundled Tag pack: the shipped Lua as it is in the DLL, under a test id, with a choice of round lengths,
// the play area off, log lines for when a tag can land and what the pack sees of a pair within 3 m, and a second mode that
// only asks for a teleport. Gate TG11 runs the copy and the typed lines offline, so nothing here may need the game.
using System;
using System.IO;
using System.Text;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    internal static partial class TestPacks
    {
        public const string TagPack = "tag", TagTest = "ws-test-tag";
        public const string TagTestKey = TagTest + ":tag", MoveKey = TagTest + ":move";
        /// <summary>The test copy's round lengths in minutes: long enough to work in, and one that ends soon.</summary>
        public const string LongRound = "10", ShortRound = "0.5";
        /// <summary>The two-PC run's: its round starts before the other PC does and has to outlast the join and the whole run.</summary>
        public const string TwoPcRound = "30";
        /// <summary>V7's: a round that ends while a vote's banners are still about.</summary>
        public const string OneMinute = "1";

        private const string TagManifest = "{ \"id\": \"" + TagTest + "\", \"name\": \"Tag test\", \"version\": \"0.1.0\", \"wobblyscript\": \"1.2\",\n"
            + "  \"modes\": [ { \"id\": \"tag\", \"name\": \"Tag test\" }, { \"id\": \"move\", \"name\": \"Move test\" } ],\n"
            + "  \"settings\": [\n"
            + "    { \"id\": \"minutes\", \"name\": \"Round length (test)\", \"type\": \"choice\", \"values\": [\"" + ShortRound + "\", \"" + LongRound + "\", \"" + TwoPcRound + "\", \"" + OneMinute + "\"], \"default\": \"" + LongRound + "\" },\n"
            + "    { \"id\": \"area\", \"name\": \"Play area (test)\", \"type\": \"choice\", \"values\": [\"off\", \"80\"], \"default\": \"off\" },\n"
            + "    { \"id\": \"gather\", \"name\": \"Gather everyone (test)\", \"type\": \"toggle\", \"default\": true },\n"
            + "    { \"id\": \"outfit\", \"name\": \"No outfit (test)\", \"type\": \"toggle\", \"default\": true }\n"
            + "  ] }\n";

        // The line in main.lua that the ready log hangs on.
        private const string HeadStart = "  if now >= S.head_until and touches(now, its, runners) then changed = true end\n";

        // Before a tag is tried: what the pack sees of an "it" and a runner within 3 m of each other, with two players only
        // (the rounds the self-test tags in). One line a look, 10 a second: half of what the log allows.
        private const string See = @"  if #order == 2 then
    for _, it in ipairs(its) do
      for _, P in ipairs(runners) do
        local dx, dz = P.at.x - it.at.x, P.at.z - it.at.z
        local flat = math.sqrt(dx * dx + dz * dz)
        if flat <= 3 then
          print(string.format(""tag-see tick %d now %.3f head %.3f it %s wait %.3f ko %s seated %s dead %s runner %s safe %.3f seated %s dead %s flat %.5f up %.3f touches %s"",
            S.ticks, now, S.head_until - now, tostring(it.id), it.wait_until - now, tostring(it.h.is_knocked_out), tostring(it.h.is_seated),
            tostring(it.h.is_dead), tostring(P.id), P.safe_until - now, tostring(P.h.is_seated), tostring(P.h.is_dead), flat, P.at.y - it.at.y,
            tostring(rules.touches(it.at, P.at, P.h.is_seated))))
        end
      end
    end
  end
";

        private const string Ready = See + HeadStart + @"  local ready = now >= S.head_until
  for _, P in ipairs(S.order) do
    if now < (P.it and P.wait_until or P.safe_until) then ready = false end
  end
  if ready and not S.ready then print(""tag-ready"") end
  S.ready = ready
";

        // With the second mode below, the pack's own has to say which it is.
        private const string Register = "modes.register{ ";

        private const string MoveMode = @"
modes.register{ id = ""move"", on_start = function()
  local host = nil
  for _, p in ipairs(players.all()) do if p.is_host then host = p end end
  local spots = nil
  if host then spots = host:free_spots(16) end
  if not spots or #spots == 0 then print(""move no spot"") return end
  local s = spots[#spots]
  for _, p in ipairs(players.all()) do
    if not p.is_host then
      local ok, why = p:teleport(s, { done = function() print(""move done ran"") end })
      print(""move asked "" .. tostring(ok) .. "" "" .. tostring(why) .. "" to "" .. string.format(""%.3f %.3f %.3f"", s.x, s.y, s.z))
    end
  end
end }
";

        // ---- what "ws run ws-test-tag" is given; the logged words are what the checks look for

        private static string For(uint id, string then) =>
            "for _, p in ipairs(players.all()) do if p.id == \"" + id + "\" then " + then + " end end";

        /// <summary>The host's free spots, and this player sent to the first.</summary>
        public static string SpotsLine(uint id) => "local h, g for _, p in ipairs(players.all()) do if p.is_host then h = p elseif p.id == \"" + id
            + "\" then g = p end end local s, why = h:free_spots(16) if not s then print(\"spots none \" .. tostring(why)) return end "
            + "if not s[1] then print(\"spots 0\") return end "
            + "print(string.format(\"spots %d %.3f %.3f %.3f\", #s, s[1].x, s[1].y, s[1].z)) "
            + "g:teleport(s[1], { done = function(_, ok, why) print(\"moved \" .. tostring(ok) .. \" \" .. tostring(why)) end })";

        /// <summary>What free_spots says about a player who just died.</summary>
        public static string DeadLine(uint id) => For(id,
            "local s, why = p:free_spots(4) print(\"dead-spots \" .. tostring(s) .. \" \" .. tostring(why) .. \" dead \" .. tostring(p.is_dead))");

        /// <summary>A teleport to where the player is.</summary>
        public static string AgainLine(uint id) => For(id,
            "local ok, why = p:teleport(p.position) print(\"again \" .. tostring(ok) .. \" \" .. tostring(why))");

        /// <summary>The longest banners the rules make: a name for the pictures, the text, and a part to find it by.</summary>
        public static readonly (string Name, string Text, string Part)[] LongBanners =
        {
            ("banner-long-win", "Bartholomew_2016 wins with 600! Maximiliana Rose 597, WWWWWWWWWW 594", "Bartholomew_2016 wins with 600!"),
            ("banner-long-tie", "Tie with 600! Bartholomew_2016, Maximiliana Rose and WWWWWWWWWW", "Tie with 600! Bartholomew_2016"),
            ("banner-long-it", "<b>Bartholomew_2016</b>, <b>Maximiliana Rose</b> and <b>WWWWWWWWWW</b> are it! 5 seconds to run", "</b> are it! 5 seconds"),
            ("banner-long-minute", "1 minute left! Still it: Bartholomew_2016, Maximiliana Rose and WWWWWWWWWW", "Still it: Bartholomew_2016"),
        };

        private static string Bundled(string path)
        {
            var name = "packs/" + TagPack + "/" + path;
            using (var stream = typeof(BundledSource).Assembly.GetManifestResourceStream(name)
                ?? throw new FileNotFoundException("not in the DLL: " + name))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return reader.ReadToEnd().Replace("\r\n", "\n");
        }

        /// <summary>Null, or why the copy couldn't be made.</summary>
        public static string WriteTag(string root)
        {
            var main = Bundled("server/main.lua");
            if (main.IndexOf(HeadStart, StringComparison.Ordinal) < 0) return "main.lua no longer has the head start line";
            if (main.IndexOf(Register, StringComparison.Ordinal) < 0) return "main.lua no longer registers its mode";
            main = main.Replace(HeadStart, Ready).Replace(Register, Register + "id = \"tag\", ");
            Pack(root, TagTest, TagManifest, ("server/main.lua", main + MoveMode),
                ("shared/rules.lua", Bundled("shared/rules.lua")));
            return null;
        }
    }
}
