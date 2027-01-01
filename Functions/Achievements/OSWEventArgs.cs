// =============================================================================
// OSWTools — Functions/Events/OSWEventArgs.cs                    ★ NEW (shared event layer)
//
// Small, crash-proof readers for Streamer.bot args. Used only by OSWEvents.
//
// WHY READ EVERYTHING AS "object" FIRST?
// Streamer.bot doesn't promise a type for an arg: "bits" might arrive as an
// int, a long, or the text "500"; "amount" might be a double or "$5.00".
// Asking for exactly the right type can fail on a mismatch. So these helpers
// grab the raw value as object (the same way TwitchAdsExtensions already does)
// and convert it themselves with InvariantCulture, so "5.00" parses the same on
// a US and a German PC.
//
// Every method tries a LIST of names in order and returns the first good
// value. That's how one reader copes with different platforms (and different
// Streamer.bot versions) naming the same thing differently.
//
// Nothing here throws: a missing or weird arg just gives "" / 0 / false.
// =============================================================================

using System;
using System.Globalization;
using System.Linq;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.Functions.Events
{
    internal static class OSWEventArgs
    {
        /// <summary>The raw value of one arg, or null.</summary>
        internal static object Raw(IInlineInvokeProxy cph, string name)
        {
            try
            {
                object o;
                return cph.TryGetArg(name, out o) ? o : null;
            }
            catch { return null; }
        }

        /// <summary>First non-blank text among the names, trimmed. "" if none.</summary>
        internal static string Str(IInlineInvokeProxy cph, params string[] names)
        {
            foreach (var n in names)
            {
                var o = Raw(cph, n);
                if (o == null) continue;
                string s = Convert.ToString(o, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
            }
            return "";
        }

        /// <summary>
        /// First POSITIVE whole number among the names. 0 if none.
        /// (Positive-only on purpose: a "0" in an early name shouldn't hide a
        /// real value in a later one.)
        /// </summary>
        internal static int Int(IInlineInvokeProxy cph, params string[] names)
        {
            foreach (var n in names)
            {
                long v = ToLong(Raw(cph, n));
                if (v > 0) return v > int.MaxValue ? int.MaxValue : (int)v;
            }
            return 0;
        }

        /// <summary>First POSITIVE long among the names. 0 if none.</summary>
        internal static long Long(IInlineInvokeProxy cph, params string[] names)
        {
            foreach (var n in names)
            {
                long v = ToLong(Raw(cph, n));
                if (v > 0) return v;
            }
            return 0;
        }

        /// <summary>True if any of the names holds a true-ish value (true, "true", "1").</summary>
        internal static bool Bool(IInlineInvokeProxy cph, params string[] names)
        {
            foreach (var n in names)
            {
                var o = Raw(cph, n);
                if (o == null) continue;
                if (o is bool b) { if (b) return true; continue; }
                string s = Convert.ToString(o, CultureInfo.InvariantCulture)?.Trim() ?? "";
                if (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
            }
            return false;
        }

        /// <summary>
        /// First POSITIVE money amount among the names. 0 if none.
        /// Real numbers are used as-is. Text goes through MoneyText (below),
        /// which matches Lib.ParseCurrencyArg so totals don't change.
        /// </summary>
        internal static decimal Money(IInlineInvokeProxy cph, params string[] names)
        {
            foreach (var n in names)
            {
                var o = Raw(cph, n);
                if (o == null) continue;
                decimal v = 0m;
                try
                {
                    if (o is decimal d) v = d;
                    else if (o is double || o is float || o is int || o is long || o is short)
                        v = Convert.ToDecimal(o, CultureInfo.InvariantCulture);
                    else
                        v = MoneyText(Convert.ToString(o, CultureInfo.InvariantCulture));
                }
                catch { v = 0m; }
                if (v > 0) return v;
            }
            return 0m;
        }

        /// <summary>
        /// "$5.00" → 5.00, "USD 12.5" → 12.5. Keeps only digits and the
        /// decimal point — the SAME rule as Lib.ParseCurrencyArg, so existing
        /// donation totals come out identical. (Like that helper, it reads the
        /// European "5,00" as 500; YouTube avoids this by using microAmount.)
        /// </summary>
        internal static decimal MoneyText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return 0m;
            string kept = new string(raw.Where(c => char.IsDigit(c) || c == '.').ToArray());
            decimal v;
            return decimal.TryParse(kept, NumberStyles.Number, CultureInfo.InvariantCulture, out v) ? v : 0m;
        }

        // Any number-ish object → long. Text is parsed invariantly;
        // "12.0" → 12. Anything else → 0.
        private static long ToLong(object o)
        {
            if (o == null) return 0;
            try
            {
                if (o is int i) return i;
                if (o is long l) return l;
                if (o is short s) return s;
                if (o is double || o is float || o is decimal)
                    return (long)Convert.ToDecimal(o, CultureInfo.InvariantCulture);
                string t = Convert.ToString(o, CultureInfo.InvariantCulture)?.Trim() ?? "";
                long lv;
                if (long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
                decimal dv;
                if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out dv)) return (long)dv;
            }
            catch { }
            return 0;
        }
    }
}
