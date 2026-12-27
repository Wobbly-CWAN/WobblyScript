// Stage 9's copy of the bundled Tag pack: the shipped Lua as it is in the DLL, under a test id, with a choice of round lengths,
// the play area off, one log line for when a tag can land, and a second mode that only asks for a teleport.
using System;
using System.IO;
using System.Text;
using WobblyScript;

namespace WobblyScriptSelfTest
{
    internal static partial class TestPacks
    {
        public const string TagPack = "tag", TagTest = "ws-test-tag";
        public const string TagTestKey = TagTest + ":tag", MoveKey = TagTest + ":move";
        /// <summary>The test copy's round lengths in minutes: long enough to work in, and one that ends soon.</summary>
        public const string LongRound = "10", ShortRound = "1.25";

        private const string TagManifest = "{ \"id\": \"" + TagTest + "\", \"name\": \"Tag test\", \"version\": \"0.1.0\", \"wobblyscript\": \"1.0\",\n"
            + "  \"modes\": [ { \"id\": \"tag\", \"name\": \"Tag test\" }, { \"id\": \"move\", \"name\": \"Move test\" } ],\n"
            + "  \"settings\": [\n"
            + "    { \"id\": \"minutes\", \"name\": \"Round length (test)\", \"type\": \"choice\", \"values\": [\"" + ShortRound + "\", \"" + LongRound + "\"], \"default\": \"" + LongRound + "\" },\n"
            + "    { \"id\": \"area\", \"name\": \"Play area (test)\", \"type\": \"choice\", \"values\": [\"off\", \"80\"], \"default\": \"off\" },\n"
            + "    { \"id\": \"gather\", \"name\": \"Gather everyone (test)\", \"type\": \"toggle\", \"default\": true }\n"
            + "  ] }\n";

        // The line in main.lua that the ready log hangs on.
        private const string HeadStart = "  if now < S.head_until then return changed end\n";

        private const string Ready = @"  if now < S.head_until then S.ready = false return changed end
  local ready = true
  for _, id in ipairs(S.order) do
    local P = S.players[id]
    if (S.its[id] and now < P.wait_until) or (not S.its[id] and now < P.safe_until) then ready = false end
  end
  if ready and not S.ready then log.info(""tag-ready"") end
  S.ready = ready
";

        private const string MoveMode = @"
modes.register{ id = ""move"", name = ""Move test"", on_start = function()
  local host = nil
  for _, p in ipairs(players.all()) do if p.is_host then host = p end end
  local spots = nil
  if host then spots = host:free_spots(16) end
  if not spots or #spots == 0 then log.info(""move no spot"") return end
  local s = spots[#spots]
  for _, p in ipairs(players.all()) do
    if not p.is_host then
      local ok, why = p:teleport(s.x, s.y, s.z, { done = function() log.info(""move done ran"") end })
      log.info(""move asked "" .. tostring(ok) .. "" "" .. tostring(why) .. "" to "" .. string.format(""%.3f %.3f %.3f"", s.x, s.y, s.z))
    end
  end
end }
";

        private static string Bundled(string path)
        {
            var name = "packs/" + TagPack + "/" + path;
            using (var stream = typeof(WobblyScriptPlugin).Assembly.GetManifestResourceStream(name)
                ?? throw new FileNotFoundException("not in the DLL: " + name))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return reader.ReadToEnd().Replace("\r\n", "\n");
        }

        /// <summary>Null, or why the copy couldn't be made.</summary>
        public static string WriteTag(string root)
        {
            var main = Bundled("server/main.lua");
            if (main.IndexOf(HeadStart, StringComparison.Ordinal) < 0) return "main.lua no longer has the head start line";
            Pack(root, TagTest, TagManifest, ("server/main.lua", main.Replace(HeadStart, Ready) + MoveMode),
                ("shared/rules.lua", Bundled("shared/rules.lua")));
            return null;
        }
    }
}
