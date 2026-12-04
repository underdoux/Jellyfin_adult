using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PhoenixAdult.Helpers
{
    /// <summary>
    /// JAV product codes come as "ABC-123" (DVD ID) or "abc00123" / "1abc00123" / "h_1234abc00123" (DMM content ID).
    /// </summary>
    internal static class JAVID
    {
        private static readonly Regex CodeRegex = new Regex(@"([a-z]+)(\d+)[a-z]?$", RegexOptions.Compiled);

        /// <summary>Turns a cleaned search title such as "Ssis 001" or "SSIS-001" into "SSIS-001".</summary>
        public static string FromSearchTitle(string searchTitle)
        {
            if (string.IsNullOrWhiteSpace(searchTitle))
            {
                return null;
            }

            var parts = Regex.Split(searchTitle.Trim(), @"[\s\-_]+").Where(o => !string.IsNullOrEmpty(o)).ToArray();
            if (parts.Length >= 2 && Regex.IsMatch(parts[0], "^[A-Za-z]+$") && Regex.IsMatch(parts[1], @"^\d+$"))
            {
                return $"{parts[0].ToUpperInvariant()}-{parts[1]}";
            }

            return searchTitle.Trim().ToUpperInvariant();
        }

        /// <summary>Best guess of the DMM content ID: "SSIS-001" becomes "ssis00001".</summary>
        public static string ToContentID(string javID)
        {
            var code = Parse(javID);
            if (code == null)
            {
                return null;
            }

            return code.Value.prefix + code.Value.number.ToString(CultureInfo.InvariantCulture).PadLeft(5, '0');
        }

        /// <summary>True when both codes point to the same product, e.g. "SSIS-001" and "1ssis00001".</summary>
        public static bool IsSame(string first, string second)
        {
            var a = Parse(first);
            var b = Parse(second);

            return a != null && b != null && a.Value.prefix == b.Value.prefix && a.Value.number == b.Value.number;
        }

        private static (string prefix, int number)? Parse(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            var clean = Regex.Replace(id.ToLowerInvariant(), "[^a-z0-9]", string.Empty);
            var match = CodeRegex.Match(clean);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            return (match.Groups[1].Value, number);
        }
    }
}
