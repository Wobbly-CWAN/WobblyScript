using System.Collections.Generic;
using System.Linq;
using System.Text;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // What a 1.3 manifest can say about a mode, and what modes.all gives back of it.
    internal static partial class GateCases
    {
        private static string ManifestError(string modeFields, out PackManifest manifest)
        {
            manifest = PackManifest.Parse(Rig.Manifest("case", ", \"modes\": [{ \"id\": \"m\", \"name\": \"M\", " + modeFields + " }]", "1.3"),
                "case", out var error);
            return error;
        }

        // One value as text: tables with their keys in order, so that two can be compared.
        private const string Dump = "local function dump(v) if type(v) ~= 'table' then " +
            "return type(v) == 'string' and \"'\" .. v .. \"'\" or tostring(v) end " +
            "local keys = {} for k in pairs(v) do keys[#keys + 1] = k end " +
            "table.sort(keys, function(a, b) return tostring(a) < tostring(b) end) " +
            "local out = {} for _, k in ipairs(keys) do out[#out + 1] = tostring(k) .. '=' .. dump(v[k]) end " +
            "return '{' .. table.concat(out, ',') .. '}' end ";

        // The manifest's words, with ' for ".
        private static string Json(string text) => text.Replace('\'', '"');

        private static readonly string Everything = Json(
            "'short_name': 'RACE', 'players': { 'from': 2, 'to': 16 }, 'without_map': true, 'leave_on': ['vehicle-handling', 'a.b:c_d'], " +
            "'needs': [ { 'tag': 'start', 'kind': 'marker_start', 'about': 'Where racers begin', " +
            "'values': [ { 'name': 'vehicle', 'type': 'text', 'default': 'jeep', 'about': 'What they drive' }, " +
            "{ 'name': 'laps', 'type': 'number', 'default': 3 }, { 'name': 'back', 'type': 'toggle', 'default': false }, " +
            "{ 'name': 'note', 'type': 'text' } ] }, { 'tag': 'checkpoint', 'part': 'area', 'least': 2 }, { 'name': 'Podium', 'least': 0 } ], " +
            "'maps': [ { 'id': 'large_field', 'name': 'Large Field', 'short_name': 'LARGE', 'players': { 'from': 2 }, " +
            "'world': 'island', 'game': ['1.2', '1.3'] }, { 'id': 'here', 'name': 'Here', 'sign': 'NO' } ]");

        private const string EverythingBack =
            "{id='case:m',is_running=false," +
            "maps={1={game={1='1.2',2='1.3'},id='large_field',name='Large Field',players={from=2},short_name='LARGE',world='island'}," +
            "2={id='here',name='Here'}},name='M'," +
            "needs={1={about='Where racers begin',kind='marker_start',least=1,numbered=false,tag='start'," +
            "values={1={about='What they drive',default='jeep',name='vehicle',type='text'},2={default=3,name='laps',type='number'}," +
            "3={default=false,name='back',type='toggle'},4={name='note',type='text'}}}," +
            "2={least=2,numbered=false,part='area',tag='checkpoint'},3={least=0,name='Podium',numbered=false}}," +
            "pack='case',players={from=2,to=16},short_name='RACE',without_map=true}";

        private static (Rig, PackRuntime) Everything13(string fields)
        {
            var rig = new Rig();
            var pack = rig.Start(Rig.Dir("case", "modes.register{ on_start = function() end }",
                ", \"modes\": [{ \"id\": \"m\", \"name\": \"M\", " + fields + " }]", "1.3"));
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Idle();
            return (rig, pack);
        }

        private static void Manifest13Cases(List<GateCase> list)
        {
            Add(list, "MD1", () =>
            {
                const string Bad = ", without line breaks or other control characters";
                const string Players = "players must have from, to or both, whole numbers from 1 to 16";
                const string Leave = "leave_on must be a list of at most 16 names of 1 to 32 characters (letters, digits and _ . : -)";
                string Many(int n, string item) => "[" + string.Join(",", Enumerable.Range(0, n).Select(i => item.Replace("#", "" + i))) + "]";
                string Need(string fields) => "'needs': [ { 'tag': 'a' }, { " + fields + " } ]";
                string Value(string fields) => Need("'tag': 'b', 'values': [ { " + fields + " } ]");
                string Map(string fields) => "'maps': [ { 'id': 'a', 'name': 'A' }, { " + fields + " } ]";
                string Fitting(string fields) => Map("'id': 'b', 'name': 'B', " + fields);
                var wrong = new List<(string Fields, string Error)>();
                void W(string fields, string error) => wrong.Add((fields, error));

                foreach (var v in new[] { "''", "5", "null", "'" + new string('a', 17) + "'", "'a\\nb'" })
                    W("'short_name': " + v, "short_name must be 1 to 16 characters" + Bad);
                foreach (var v in new[] { "5", "{}", "{ 'form': 1 }", "{ 'from': 0 }", "{ 'to': 17 }", "{ 'from': 1.5 }", "{ 'to': '2' }" })
                    W("'players': " + v, Players);
                W("'players': { 'from': 3, 'to': 2 }", "players: from is more than to");
                foreach (var v in new[] { "1", "'true'", "null" }) W("'without_map': " + v, "without_map must be true or false");
                foreach (var v in new[] { "'a'", "[1]", "['']", "['a b']", "['" + new string('a', 33) + "']", Many(17, "'a#'") })
                    W("'leave_on': " + v, Leave);
                W("'leave_on': ['a', 'cheats']", "leave_on can't have cheats");
                W("'needs': {}", "needs must be a list of at most 32");
                W("'needs': " + Many(33, "{ 'tag': 'a' }"), "needs must be a list of at most 32");
                W(Need("'tag': 'a', 'name': 'b'"), "needs 2: give a tag or a name, and not both");
                W(Need("'least': 1"), "needs 2: give a tag or a name, and not both");
                W("'needs': [ 5 ]", "needs 1: give a tag or a name, and not both");
                foreach (var key in new[] { "tag", "name" })
                    W(Need("'" + key + "': '" + new string('a', 65) + "'"), "needs 2: " + key + " must be 1 to 64 characters" + Bad);
                W(Need("'tag': 'a', 'part': '" + new string('a', 33) + "'"), "needs 2: part must be 1 to 32 characters" + Bad);
                W(Need("'tag': 'a', 'about': '" + new string('a', 101) + "'"), "needs 2: about must be 1 to 100 characters" + Bad);
                foreach (var v in new[] { "-1", "101", "1.5", "'1'" })
                    W(Need("'tag': 'a', 'least': " + v), "needs 2: least must be a whole number from 0 to 100");
                foreach (var v in new[] { "''", "'Box'", "5", "'" + new string('a', 65) + "'" })
                    W(Need("'tag': 'a', 'kind': " + v), "needs 2: kind can only have a-z, 0-9 and _, 1 to 64 characters");
                W(Need("'tag': 'a', 'values': 5"), "needs 2: values must be a list of at most 16");
                W(Need("'tag': 'a', 'values': " + Many(17, "{ 'name': 'a#', 'type': 'text' }")), "needs 2: values must be a list of at most 16");
                foreach (var v in new[] { "'type': 'text'", "'name': 'A'", "'name': 'end'", "'name': 'a-b'" })
                    W(Value(v), "needs 2: values 1: name can only have letters, digits and _, like laps");
                W(Need("'tag': 'b', 'values': [ { 'name': 'laps', 'type': 'text' }, { 'name': 'laps', 'type': 'number' } ]"),
                    "needs 2: values 2: 'laps' is declared twice");
                W(Value("'name': 'a', 'type': 'choice'"), "needs 2: values 1: type must be text, number or toggle");
                W(Value("'name': 'a', 'type': 'number', 'default': '1'"), "needs 2: values 1: default must be a number");
                W(Value("'name': 'a', 'type': 'toggle', 'default': 1"), "needs 2: values 1: default must be true or false");
                foreach (var v in new[] { "1", "null", "'" + new string('a', 65) + "'", "'a\\rb'" })
                    W(Value("'name': 'a', 'type': 'text', 'default': " + v), "needs 2: values 1: default must be a text of at most 64 characters");
                W(Value("'name': 'a', 'type': 'text', 'about': ''"), "needs 2: values 1: about must be 1 to 100 characters" + Bad);
                W("'maps': {}", "maps must be a list of at most 16");
                W("'maps': " + Many(17, "{ 'id': 'a#', 'name': 'A' }"), "maps must be a list of at most 16");
                foreach (var v in new[] { "'name': 'B'", "'id': '', 'name': 'B'", "'id': 'B', 'name': 'B'", "'id': 'a:b', 'name': 'B'",
                    "'id': '" + new string('a', 33) + "', 'name': 'B'" })
                    W(Map(v), "maps 2: id can only have a-z, 0-9 and _, 1 to 32 characters");
                W(Map("'id': 'a', 'name': 'B'"), "maps 2: 'a' is declared twice");
                foreach (var v in new[] { "", ", 'name': ''", ", 'name': '" + new string('a', 33) + "'" })
                    W(Map("'id': 'b'" + v), "maps 2: name must be 1 to 32 characters" + Bad);
                W(Fitting("'short_name': '" + new string('a', 17) + "'"), "maps 2: short_name must be 1 to 16 characters" + Bad);
                W(Fitting("'players': 2"), "maps 2: " + Players);
                W(Fitting("'players': { 'from': 3, 'to': 2 }"), "maps 2: players: from is more than to");
                W(Fitting("'world': '" + new string('a', 65) + "'"), "maps 2: world must be 1 to 64 characters" + Bad);
                foreach (var v in new[] { "'1.2'", "[1]", "['']", "['" + new string('a', 65) + "']" })
                    W(Fitting("'game': " + v), "maps 2: game must be a list of texts of 1 to 64 characters" + Bad);

                foreach (var (fields, expected) in wrong)
                {
                    var error = ManifestError(Json(fields), out var manifest);
                    Check.Equal("modes: m: " + expected, error, fields);
                    Check.That(manifest == null, "not refused: " + fields);
                }
                // The longest and largest that pass.
                foreach (var fields in new[]
                {
                    "'short_name': '" + new string('a', 16) + "'", "'players': { 'from': 16, 'to': 16 }", "'players': { 'to': 1 }",
                    "'leave_on': " + Many(16, "'" + new string('a', 30) + "#'"), "'leave_on': []", "'needs': " + Many(32, "{ 'tag': 'a' }"),
                    Need("'name': '" + new string('a', 64) + "', 'part': '" + new string('a', 32) + "', 'least': 100, 'about': '" +
                        new string('a', 100) + "'"),
                    Value("'name': 'a', 'type': 'text', 'default': ''"),
                    "'maps': " + Many(16, "{ 'id': '" + new string('a', 30) + "#', 'name': '" + new string('b', 32) + "' }"),
                    Fitting("'world': '" + new string('a', 64) + "', 'game': []"),
                })
                    Check.Equal<string>(null, ManifestError(Json(fields), out _), fields);
                return "";
            });

            Add(list, "NF1", () =>
            {
                var wrong = new List<(string Field, string Error)>();
                foreach (var v in new[] { "0", "-1", "101", "1.5", "'1'", "null" })
                    wrong.Add(("'most': " + v, "most must be a whole number from 1 to 100"));
                foreach (var v in new[] { "1", "'true'", "null" }) wrong.Add(("'numbered': " + v, "numbered must be true or false"));
                foreach (var v in new[] { "''", "5", "null", "'" + new string('a', 65) + "'", "'a\\nb'" })
                    wrong.Add(("'inside': " + v, "inside must be 1 to 64 characters, without line breaks or other control characters"));
                foreach (var (field, expected) in wrong)
                    Check.Equal("modes: m: needs 2: " + expected,
                        ManifestError(Json("'needs': [ { 'tag': 'a' }, { 'tag': 'b', " + field + " } ]"), out _), field);
                foreach (var field in new[] { "'most': 1", "'most': 100", "'numbered': true", "'numbered': false",
                    "'inside': '" + new string('a', 64) + "'" })
                    Check.Equal<string>(null, ManifestError(Json("'needs': [ { 'tag': 'b', " + field + " } ]"), out _), field);
                return "";
            });

            Add(list, "NF2", () =>
            {
                const string Less = "modes: m: needs 1: most is less than least";
                foreach (var (fields, expected) in new[]
                {
                    ("'least': 3, 'most': 2", Less), ("'most': 2, 'least': 3", Less), ("'least': 2, 'most': 2", null),
                    ("'most': 1", null), ("'least': 0, 'most': 1", null), ("'most': 1, 'least': 0", null),
                })
                    Check.Equal(expected, ManifestError(Json("'needs': [ { 'tag': 'a', " + fields + " } ]"), out _), fields);
                return "";
            });

            Add(list, "NF3", () =>
            {
                var (rig, pack) = Everything13(Json("'needs': [ { 'tag': 'a', 'most': 4, 'numbered': true, 'inside': 'field' }, " +
                    "{ 'tag': 'b' } ]"));
                Check.Equal("{1={inside='field',least=1,most=4,numbered=true,tag='a'},2={least=1,numbered=false,tag='b'}}",
                    rig.Eval(pack, Dump + "return dump(modes.all()[1].needs)").String, "modes.all");
                return "";
            });

            // As many needs with all three as a manifest's 16 KB hold.
            Add(list, "NF4", () =>
            {
                var modes = new StringBuilder();
                for (int i = 0; i < Limits.MaxModes; i++)
                    modes.Append(i > 0 ? "," : "").Append(Json("{'id':'m" + i + "','name':'M" + i + "','needs':[" +
                        string.Join(",", Enumerable.Range(0, 16).Select(n => "{'tag':'t','most':9,'numbered':true,'inside':'f'}")) + "]}"));
                var rig = new Rig();
                var script = "for i = 0, 15 do modes.register{ id = 'm' .. i, on_start = function() end } end";
                var pack = Started12(rig, "many", script, ", \"modes\": [" + modes + "]");
                int bytes = pack.Info.Dir.Memory[PackManifest.FileName].Length;
                Check.That(bytes > 12_000 && bytes <= 16_384, "the manifest has " + bytes + " bytes");
                var result = rig.Eval(pack, "local all = modes.all() return #all .. ' ' .. #all[16].needs .. ' ' .. all[16].needs[16].most");
                Check.That(result != null, "modes.all failed: " + rig.LastErrors());
                Check.Equal("16 16 9", result.String, "modes.all");
                Running(rig, pack);
                return bytes + " bytes";
            });

            Add(list, "MD2", () =>
            {
                var rig = new Rig();
                var pack = Started12(rig, "case", "modes.register{ id = 'm', on_start = function() end }",
                    ", \"modes\": [{ \"id\": \"m\", \"name\": \"M\" }]");
                Check.Equal("{id='case:m',is_running=false,name='M',pack='case',without_map=false}",
                    rig.Eval(pack, Dump + "return dump(modes.all()[1])").String, "a 1.2 mode");
                var decl = pack.Info.Manifest.Modes[0];
                Check.That(decl.ShortName == null && decl.From == null && decl.To == null && !decl.WithoutMap && decl.LeaveOn.Count == 0
                    && decl.Needs == null && decl.Maps == null, "something was filled in");
                return "";
            });

            Add(list, "MD3", () =>
            {
                var (rig, pack) = Everything13(Everything);
                Check.Equal(EverythingBack, rig.Eval(pack, Dump + "return dump(modes.all()[1])").String, "modes.all");
                Check.Equal("vehicle-handling|a.b:c_d", string.Join("|", pack.Info.Manifest.Modes[0].LeaveOn), "leave_on");
                return "";
            });

            Add(list, "MD4", () =>
            {
                var (rig, pack) = Everything13(Everything);
                rig.Eval(pack, "local m = modes.all()[1] m.players.from = 9 m.needs[1].tag = 'x' m.needs[1].values[1].default = 'x' " +
                    "m.needs[4] = {} m.maps[1].name = 'x' m.maps[1].game[1] = 'x' m.maps[1].players.from = 9 m.maps[3] = {}");
                Check.Equal(EverythingBack, rig.Eval(pack, Dump + "return dump(modes.all()[1])").String, "after the changes");
                return "";
            });

            Add(list, "MD5", () =>
            {
                var modes = new StringBuilder();
                for (int i = 0; i < Limits.MaxModes; i++)
                    modes.Append(i > 0 ? "," : "").Append(Json("{'id':'m" + i + "','name':'M" + i + "','players':{'from':1},'needs':[" +
                        string.Join(",", Enumerable.Range(0, 32).Select(n => "{'tag':'t" + n + "'}")) + "],'maps':[" +
                        string.Join(",", Enumerable.Range(0, 16).Select(n => "{'id':'a" + n + "','name':'A'}")) + "]}"));
                var rig = new Rig();
                var pack = Started12(rig, "case", "function go() end", ", \"modes\": [" + modes + "]");
                var script = "for i = 0, 15 do modes.register{ id = 'm' .. i, on_start = function() end } end";
                var many = Started12(rig, "many", script, ", \"modes\": [" + modes + "]");
                int bytes = pack.Info.Dir.Memory[PackManifest.FileName].Length;
                Check.That(bytes > 14_000 && bytes <= 16_384, "the manifest has " + bytes + " bytes");
                var result = rig.Eval(many, "local all = modes.all() return #all .. ' ' .. #all[16].needs .. ' ' .. #all[16].maps");
                Check.That(result != null, "modes.all failed: " + rig.LastErrors());
                Check.Equal("16 32 16", result.String, "modes.all");
                Running(rig, many);
                return bytes + " bytes";
            });

            Add(list, "MD6", () =>
            {
                var (rig, pack) = Everything13(Json("'x': 1, 'sign': 'S', 'players': { 'from': 1, 'x': 1 }, " +
                    "'needs': [ { 'tag': 'a', 'x': 1, 'values': [ { 'name': 'v', 'type': 'text', 'x': 1 } ] } ], " +
                    "'maps': [ { 'id': 'a', 'name': 'A', 'x': 1, 'players': { 'to': 2, 'x': 1 } } ]"));
                Check.Equal("{id='case:m',is_running=false,maps={1={id='a',name='A',players={to=2}}},name='M'," +
                    "needs={1={least=1,numbered=false,tag='a',values={1={name='v',type='text'}}}},pack='case',players={from=1},without_map=false}",
                    rig.Eval(pack, Dump + "return dump(modes.all()[1])").String, "unknown keys");
                return "";
            });

            Add(list, "MD7", () =>
            {
                var (rig, pack) = Everything13("\"leave_on\": [\"vehicle-handling\"]");
                Check.That(rig.Eval(pack, "return modes.all()[1].leave_on == nil").Boolean, "leave_on is there");
                return "";
            });
        }
    }
}
