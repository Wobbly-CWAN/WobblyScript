using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>Logs a place's error in full once, then counts it and sums up every 10 s.</summary>
    internal sealed class LogOnce
    {
        private sealed class Entry { public int Repeats; }

        private readonly Dictionary<string, Entry> seen = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly IHost host;
        private double lastSummary;

        public LogOnce(IHost host) { this.host = host; }

        public void Log(LogLevel level, string where, string message, string full)
        {
            int cut = message.IndexOf('\n');
            var key = where + "|" + (cut < 0 ? message : message.Substring(0, cut));
            if (seen.TryGetValue(key, out var e)) { e.Repeats++; return; }
            seen[key] = new Entry();
            host.Log(level, full);
        }

        public void Tick(double now)
        {
            if (now - lastSummary < Limits.ErrorSummarySeconds) return;
            lastSummary = now;
            foreach (var pair in seen)
            {
                if (pair.Value.Repeats == 0) continue;
                host.Log(LogLevel.Warning, "same error " + pair.Value.Repeats + " more times: " + pair.Key.Replace("|", ": "));
                pair.Value.Repeats = 0;
            }
        }

        public void Clear() => seen.Clear();
    }
}
