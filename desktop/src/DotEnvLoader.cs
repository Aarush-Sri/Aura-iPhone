using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DesktopBot
{
    public static class DotEnvLoader
    {
        public static int LoadFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return 0;
            }

            int loaded = 0;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            foreach (string rawLine in lines)
            {
                KeyValuePair<string, string>? parsed = ParseLine(rawLine);
                if (!parsed.HasValue) continue;

                string key = parsed.Value.Key;
                string value = parsed.Value.Value;

                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                {
                    Environment.SetEnvironmentVariable(key, value);
                    loaded++;
                }
            }
            return loaded;
        }

        public static KeyValuePair<string, string>? ParseLine(string rawLine)
        {
            if (string.IsNullOrWhiteSpace(rawLine)) return null;
            string line = rawLine.Trim();
            if (line.StartsWith("#")) return null;

            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line.Substring(7).Trim();
            }

            int eq = line.IndexOf('=');
            if (eq <= 0) return null;

            string key = line.Substring(0, eq).Trim();
            string val = line.Substring(eq + 1).Trim();

            if ((val.StartsWith("\"") && val.EndsWith("\"") && val.Length >= 2) ||
                (val.StartsWith("'") && val.EndsWith("'") && val.Length >= 2))
            {
                val = val.Substring(1, val.Length - 2);
            }

            return new KeyValuePair<string, string>(key, val);
        }
    }
}
