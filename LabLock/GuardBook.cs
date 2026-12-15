using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LabLock
{
    /// <summary>One word of the browser guard, with the group it came from and whether it is used.</summary>
    internal sealed class GuardWord
    {
        public string Text;
        public string Category;
        public bool On = true;
        public string Sources = "";
    }

    /// <summary>
    /// What the Browser guard page edits: the options and texts of LabLock-guard.txt and all its words, grouped.
    /// In the file a group starts with "# [name]" ("# [name] (off)" when the group is switched off), a word that
    /// is switched off is written "#off: word". The guard itself skips every # line, so it only sees the words in use.
    /// </summary>
    internal sealed class GuardBook
    {
        public const string MyWords = "My words";

        public GuardConfig Options = GuardConfig.Defaults();
        public readonly List<string> Categories = new List<string>();
        public readonly Dictionary<string, bool> CategoryOn = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly List<GuardWord> Words = new List<GuardWord>();

        public static string Id(string word)
        {
            string w = (word ?? "").Trim();
            return w.StartsWith("re:", StringComparison.Ordinal) ? w : GuardMatcher.Norm(w).Replace(" ", "");
        }

        public GuardWord Find(string word)
        {
            string id = Id(word);
            foreach (GuardWord w in Words)
            {
                if (Id(w.Text) == id) return w;
            }
            return null;
        }

        public void AddCategory(string name, bool on)
        {
            if (CategoryOn.ContainsKey(name)) return;
            Categories.Add(name);
            CategoryOn[name] = on;
        }

        public bool Used(GuardWord w)
        {
            bool on;
            return w.On && CategoryOn.TryGetValue(w.Category, out on) && on;
        }

        public List<string> Active()
        {
            List<string> list = new List<string>();
            foreach (GuardWord w in Words)
            {
                if (Used(w)) list.Add(w.Text);
            }
            return list;
        }

        public int CountIn(string category)
        {
            int n = 0;
            foreach (GuardWord w in Words)
            {
                if (string.Equals(w.Category, category, StringComparison.OrdinalIgnoreCase)) n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ file

        public static GuardBook Load(string path)
        {
            GuardBook book = new GuardBook();
            if (!File.Exists(path))
            {
                book.AddCategory(MyWords, true);
                foreach (string k in book.Options.Keywords) book.Add(k, MyWords, true, "");
                return book;
            }
            book.Options = GuardConfig.Load(path);
            string category = MyWords;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim().TrimStart('﻿');
                if (line.Length == 0 || line[0] == '@') continue;
                if (line.StartsWith("# [", StringComparison.Ordinal))
                {
                    int close = line.IndexOf(']');
                    if (close > 3)
                    {
                        category = line.Substring(3, close - 3).Trim();
                        book.AddCategory(category, line.IndexOf("(off)", close, StringComparison.OrdinalIgnoreCase) < 0);
                    }
                    continue;
                }
                if (line.StartsWith("#off:", StringComparison.OrdinalIgnoreCase))
                {
                    book.AddCategory(category, true);
                    book.Add(line.Substring(5).Trim(), category, false, "");
                    continue;
                }
                if (line[0] == '#') continue;
                book.AddCategory(category, true);
                book.Add(line, category, true, "");
            }
            if (!book.CategoryOn.ContainsKey(MyWords)) book.AddCategory(MyWords, true);
            return book;
        }

        public GuardWord Add(string text, string category, bool on, string sources)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0 || Id(t).Length == 0) return null;
            GuardWord existing = Find(t);
            if (existing != null) return existing;
            GuardWord w = new GuardWord();
            w.Text = t;
            w.Category = category;
            w.On = on;
            w.Sources = sources ?? "";
            Words.Add(w);
            return w;
        }

        public void Save(string path)
        {
            GuardConfig head = Options;
            List<string> keep = head.Keywords;
            head.Keywords = new List<string>();
            StringBuilder sb = new StringBuilder(head.ToText(null));
            head.Keywords = keep;
            foreach (string category in Categories)
            {
                bool on = CategoryOn[category];
                bool any = false;
                foreach (GuardWord w in Words)
                {
                    if (!string.Equals(w.Category, category, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!any)
                    {
                        sb.AppendLine("# [" + category + "]" + (on ? "" : " (off)"));
                        any = true;
                    }
                    sb.AppendLine(on && w.On ? w.Text : "#off: " + w.Text);
                }
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        // ------------------------------------------------------------------ words from the Pi-hole

        private static readonly string[] Generic = { "ninja", "neal", "itch", "paper", "plays", "taming", "hole", "one", "origin", "battle", "now", "web", "play", "games", "game", "online", "classic", "chess", "musical", "run", "agame", "kizi", "hop", "space", "fun", "live", "me", "app", "dev", "io" };
        private static readonly string[] Skip = { "amazonaws", "s3", "cloudfront", "www", "x", "t", "ig", "ea", "ubi", "pvp", "ev", "dns", "google", "cloudflare-dns", "use-application-dns", "quad9", "opendns", "nextdns", "cleanbrowsing", "adguard-dns", "akamaihd", "akamaized", "twimg", "muscdn", "ttwstatic", "ads-twitter" };
        private static readonly string[] KeepShort = { "y8" };
        private static readonly string[] Hosts = { "github.io", "pages.dev", "netlify.app", "vercel.app", "web.app", "itch.io", "blogspot.com", "glitch.me", "firebaseapp.com", "herokuapp.com", "weebly.com" };
        private static readonly string[] TwoPartEndings = { "co.uk", "com.br", "uk.com", "us.com", "com.gr", "co.jp", "com.au", "co.in", "com.tr" };

        private static bool In(string[] list, string value)
        {
            return Array.IndexOf(list, value) >= 0;
        }

        /// <summary>The keyword a Pi-hole rule stands for ("crazygames" for crazygames.com), or null for a rule that makes no good keyword.</summary>
        public static string Derive(int type, string raw)
        {
            string s = (raw ?? "").ToLowerInvariant().Trim();
            if (type == 3)
            {
                foreach (string start in new string[] { @"(\.|^)", @"(^|\.)", "^" })
                {
                    if (s.StartsWith(start, StringComparison.Ordinal)) { s = s.Substring(start.Length); break; }
                }
                if (s.EndsWith("$", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
                string plain = s.Replace(@"\.", ".");
                if (plain.IndexOfAny(@"\()[]|?*+{}^$".ToCharArray()) >= 0)
                {
                    if (plain.Contains("ubg")) return "re:(^| )ubg ?[0-9]+";
                    if (plain.Contains("classroom")) return "re:classroom ?[0-9]+ ?x";
                    return null;
                }
                s = plain;
            }
            if (s.StartsWith("*.", StringComparison.Ordinal)) s = s.Substring(2);
            if (s.Length == 0) return null;
            if (s.IndexOf('.') < 0)
            {
                foreach (char c in s)
                {
                    if (!(char.IsLetterOrDigit(c) || c == '-')) return null;
                }
                return s.Length >= 2 ? s : null;
            }
            string[] p = s.Split('.');
            int n = p.Length;
            string last2 = n >= 2 ? p[n - 2] + "." + p[n - 1] : s;
            string label, tld;
            if (In(Hosts, last2) || In(TwoPartEndings, last2))
            {
                if (n < 3) return null;
                label = p[n - 3];
                tld = last2;
            }
            else
            {
                label = p[n - 2];
                tld = p[n - 1];
            }
            if (label.Length == 0 || In(Skip, label)) return null;
            foreach (string part in new string[] { "cdn", "static", "api", "akamai", "analytics", "telemetry" })
            {
                if (label.Contains(part)) return null;
            }
            if (label.Length <= 2 && !In(KeepShort, label)) return null;
            if (In(Generic, label)) return label + " " + tld.Replace('.', ' ');
            return label;
        }

        public static string CategoryName(string comment)
        {
            if (string.IsNullOrEmpty(comment)) return "Pi-hole (no comment)";
            return comment.StartsWith("Lab:", StringComparison.OrdinalIgnoreCase) ? comment.Substring(4).Trim() : comment.Trim();
        }

        /// <summary>Telemetry picked from the query log and the browsers' secure-DNS servers are not words a student searches for.</summary>
        public static bool CategoryStartsOn(string comment)
        {
            string c = (comment ?? "").ToLowerInvariant();
            return !(c.Contains("query log") || c.Contains("secure-dns") || c.Contains("doh"));
        }

        /// <summary>Adds the words of the Pi-hole rules that are not in the book yet. Returns how many were new.</summary>
        public int Merge(List<PiholeRule> rules, out int skipped)
        {
            int added = 0;
            skipped = 0;
            foreach (PiholeRule rule in rules)
            {
                string category = CategoryName(rule.Comment);
                AddCategory(category, CategoryStartsOn(rule.Comment));
                string word = Derive(rule.Type, rule.Domain);
                if (word == null)
                {
                    skipped++;
                    continue;
                }
                GuardWord existing = Find(word);
                if (existing != null)
                {
                    // a word typed here (or the starter list) that the Pi-hole also blocks goes to the Pi-hole's group
                    if (existing.Category == MyWords) existing.Category = category;
                    // a word that is also in a group that is used should not hide in a group that is switched off
                    else if (!CategoryOn[existing.Category] && CategoryOn[category]) existing.Category = category;
                    if (existing.Sources.Length < 120 && existing.Sources.IndexOf(rule.Domain, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        existing.Sources = existing.Sources.Length == 0 ? rule.Domain : existing.Sources + ", " + rule.Domain;
                    }
                    continue;
                }
                Add(word, category, true, rule.Domain);
                added++;
            }
            return added;
        }
    }
}
