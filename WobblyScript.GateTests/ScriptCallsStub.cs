// The editor file (docs/script-calls.lua): what the Lua language server reads to complete and check WobblyScript's own
// calls. Made from core's entries of docs/script-calls.md, as ScriptCallsDoc.cs reads them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ScriptCalls
{
    internal static class CallsStub
    {
        /// <summary>The types of which a script holds values and that also name a table of calls.</summary>
        private static readonly string[] Values = { "position", "color", "task" };

        /// <summary>What the page describes inside the entry that makes a value, so it has no entry of its own. The
        /// language server would take these for typos. ED1 holds the names to the code.</summary>
        public static readonly (string Owner, bool OnValue, string Name, string Type)[] Folded =
            new[] { "x", "y", "z" }.Select(n => ("position", true, n, "number"))
                .Concat(new[] { ("position", true, "yaw", "number?") })
                .Concat(new[] { "r", "g", "b" }.Select(n => ("color", true, n, "number")))
                .Concat(new[] { "red", "orange", "yellow", "green", "cyan", "blue", "purple", "pink", "brown", "white", "gray",
                    "black" }.Select(n => ("color", false, n, "color")))
                .ToArray();

        // One class of the file and what it declares: the fields in its annotation, the rest after it.
        private sealed class Block
        {
            public string Name, Variable, Text;
            public bool Global;
            public readonly List<string> Fields = new List<string>();
            public readonly List<string> Rest = new List<string>();
        }

        public static string Write(CallsDoc doc)
        {
            var blocks = new List<Block>();
            var byName = new Dictionary<string, Block>(StringComparer.Ordinal);
            var globals = new List<string>();
            var entries = doc.Sections.Where(s => s.Module == CallsDoc.CoreModule).SelectMany(s => s.Entries).ToList();

            // A class for what a script holds, or for the table a library's name stands for.
            Block On(string owner, bool value)
            {
                var name = value || (!Values.Contains(owner) && entries.Any(e => e.Kind == CallKind.Class && e.Key == owner))
                    ? owner : owner + "_library";
                if (byName.TryGetValue(name, out var block)) return block;
                block = new Block { Name = name, Variable = owner, Global = name != owner };
                byName.Add(name, block);
                blocks.Add(block);
                foreach (var f in Folded.Where(f => f.Owner == owner && f.OnValue == value))
                    block.Fields.Add("---@field " + f.Name + " " + f.Type);
                return block;
            }

            foreach (var e in entries)
            {
                var bare = e.Kind == CallKind.Event ? e.Key.Substring("event ".Length) : e.Key;
                int at = bare.LastIndexOfAny(new[] { '.', ':' });
                var name = bare.Substring(at + 1);
                var owner = at < 0 ? "" : bare.Substring(0, at);
                if (e.Kind == CallKind.Class) On(bare, true).Text = e.Description;
                else if (owner.Length == 0) globals.Add(Function(e, bare));
                else if (owner == "settings")
                {
                    // The names are each pack's own, so the file has the table and no name in it.
                    var block = On(owner, false);
                    if (block.Rest.Count == 0) block.Rest.Add("--- " + e.Description + "\n---@type table<string, any>\nsettings = {}\n");
                }
                else
                {
                    var block = On(owner, e.Class != null);
                    if (e.Kind == CallKind.Field)
                        block.Fields.Add("---@field " + name + " " + Type(e.Returns[0]) + " " + e.Description +
                            (e.Set == null ? " (read-only)" : ""));
                    else if (e.Kind == CallKind.Event)
                    {
                        var type = "event." + bare;
                        block.Fields.Add("---@field " + name + " " + type + " " + e.Description);
                        block.Rest.Add(Event(type, e));
                    }
                    else block.Rest.Add(Function(e, bare));
                }
            }

            // A value's class is there for its facts, also when no call stands on it.
            foreach (var f in Folded) On(f.Owner, f.OnValue);

            var text = new StringBuilder("---@meta\n-- WobblyScript " + doc.Version + ", made from docs/script-calls.md.\n");
            foreach (var global in globals) text.Append('\n').Append(global);
            foreach (var block in blocks)
            {
                // settings has no class: any name is a setting's.
                if (block.Name == "settings_library")
                {
                    foreach (var rest in block.Rest) text.Append('\n').Append(rest);
                    continue;
                }
                text.Append('\n');
                if (block.Text != null) text.Append("--- " + block.Text + "\n");
                text.Append("---@class " + block.Name + "\n");
                foreach (var field in block.Fields) text.Append(field + "\n");
                text.Append((block.Global ? "" : "local ") + block.Variable + " = {}\n");
                foreach (var rest in block.Rest) text.Append('\n').Append(rest);
            }
            return text.ToString();
        }

        private static string Function(CallsEntry e, string name)
        {
            var text = new StringBuilder("--- " + e.Description + "\n");
            foreach (var a in e.Args)
                text.Append("---@param " + a.Name + (a.Optional && a.Name != "..." ? "?" : "") + " " + Type(a.Type) + "\n");
            // Another mod's module is a plain table to the editor. One under "uses" is never nil, and "table?" would have
            // the editor ask for a check at every call on it.
            var returns = name == "use" ? new[] { "table", "string?" } : e.Returns.ToArray();
            for (int i = 0; i < returns.Length; i++)
                text.Append("---@return " + Type(returns[i]) + (i > 0 && returns[i] == "string?" ? " why" : "") + "\n");
            return text + "function " + name + "(" + string.Join(", ", e.Args.Select(a => a.Name)) + ") end\n";
        }

        // An event is a value with connect and once; its class says what the connected function gets.
        private static string Event(string type, CallsEntry e)
        {
            var text = new StringBuilder("---@class " + type + ": event\n");
            foreach (var method in new[] { "connect", "once" })
                text.Append("---@field " + method + " fun(self: " + type + ", fn: " + Callback(e.Args) + "): connection\n");
            return text.ToString();
        }

        // The page gives a function no return type and several return something ("return false, why"). With two optional
        // values of any type the editor accepts that and a function that returns nothing.
        private static string Callback(List<CallsParam> args) => "(fun(" + Arguments(args) + "): any?, any?)";

        private static string Arguments(List<CallsParam> args) =>
            string.Join(", ", args.Select(a => a.Name + (a.Optional && a.Name != "..." ? "?" : "") + ": " + Type(a.Type)));

        // The page's type in the language server's words. Only "function(...)" and what's inside braces differ.
        private static string Type(string type)
        {
            int depth = 0;
            for (int i = 0; i < type.Length; i++)
            {
                if (type[i] == '(' || type[i] == '{') depth++;
                else if (type[i] == ')' || type[i] == '}') depth--;
                else if (depth == 0 && string.CompareOrdinal(type, i, " | ", 0, 3) == 0)
                    return Type(type.Substring(0, i)) + "|" + Type(type.Substring(i + 3));
            }
            if (type.EndsWith("?", StringComparison.Ordinal)) return Type(type.Substring(0, type.Length - 1)) + "?";
            if (type.EndsWith("[]", StringComparison.Ordinal)) return Type(type.Substring(0, type.Length - 2)) + "[]";
            if (type.StartsWith("{", StringComparison.Ordinal))
                return "{ " + Arguments(CallsDoc.Params(type.Substring(1, type.Length - 2), out _)) + " }";
            if (!type.StartsWith("function(", StringComparison.Ordinal)) return type;
            return Callback(CallsDoc.Params(type.Substring(9, type.Length - 10), out _));
        }
    }
}
