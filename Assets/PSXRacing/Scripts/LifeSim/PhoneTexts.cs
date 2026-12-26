using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Every line spoken on the phone, from one table he can edit: Resources/PhoneTexts.txt ("key = words"; the same key twice
    /// is two ways to say it). A line for one kind of place or one place wins over the plain one ("dealer/shop.hello").
    /// </summary>
    public static class PhoneTexts
    {
        const string ResourceName = "PhoneTexts";
        static Dictionary<string, List<string>> table;

        static Dictionary<string, List<string>> Table
        {
            get
            {
                if (table != null) return table;
                var asset = Resources.Load<TextAsset>(ResourceName);
                if (asset == null) Debug.LogWarning("PhoneTexts: Resources/" + ResourceName + ".txt is missing - the phone has no words");
                table = Parse(asset != null ? asset.text : "");
                return table;
            }
        }

        public static Dictionary<string, List<string>> Parse(string text)
        {
            var t = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), words = line.Substring(eq + 1).Trim();
                if (!t.TryGetValue(key, out var l)) t[key] = l = new List<string>();
                l.Add(words);
            }
            return t;
        }

        /// <summary>The table read before anybody speaks.</summary>
        public static void Ready() { _ = Table; }
        public static IEnumerable<string> Keys => Table.Keys;
        public static List<string> All(string key) => Table.TryGetValue(key, out var l) ? l : null;
        public static bool Has(string key) => key != null && Table.ContainsKey(key);

        static string Kind(Place p) => p == null ? "" : p.kind.ToString().ToLowerInvariant();

        /// <summary>The key as this place says it: its own, its kind's, or everybody's.</summary>
        public static string KeyFor(Place p, string key)
        {
            if (p != null)
            {
                if (Has(p.id + "/" + key)) return p.id + "/" + key;
                if (Has(Kind(p) + "/" + key)) return Kind(p) + "/" + key;
            }
            return key;
        }

        /// <summary>The words, unfilled. <paramref name="turn"/> picks among several ways to say it. A key nobody wrote is said
        /// as the key itself, so it is seen (the self-test fails on it).</summary>
        public static string Get(Place p, string key, int turn)
        {
            var l = All(KeyFor(p, key));
            return l == null || l.Count == 0 ? key : l[((turn % l.Count) + l.Count) % l.Count];
        }
    }
}
