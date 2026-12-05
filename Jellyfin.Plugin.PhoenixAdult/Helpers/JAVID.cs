using System;
using System.Collections.Generic;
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

        /// <summary>Download site stamps such as "hhd800.com@" or "www.site.net-" in front of the code.</summary>
        private static readonly Regex DomainRegex = new Regex(@"^.*@|[\w-]+\.(?:com|net|org|tv|cc|me|xyz|co|io|vip|top|club|info|la|in)(?![a-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>"ABC-123", "ABC_123", "ABC-123-C", "ABC-123UC", "ABC-123-cd1": the label, the number and the optional subtitle/uncensored mark.</summary>
        private static readonly Regex SeparatedCodeRegex = new Regex(@"(?<![a-z0-9])(?<label>[a-z]{2,6})(?<separator>[-_])(?<number>\d{2,5})(?!\d)(?:[-_]?(?<mark>uc|u|ch|c)(?![a-z0-9]))?", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>"ABC123" or "ABC00123C": only taken when no separated code is in the name.</summary>
        private static readonly Regex JoinedCodeRegex = new Regex(@"(?<![a-z0-9])(?<label>[a-z]{2,6})(?<number>\d{3,5})(?:[-_]?(?<mark>uc|u|ch|c))?(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>Release and video words that look like a code, e.g. "HEVC265" or "DTS-51".</summary>
        private static readonly HashSet<string> NotLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "aac", "ac", "av", "avc", "bd", "bluray", "cd", "dd", "ddp", "disc", "divx", "dl", "dts", "dvd", "ep", "fhd", "flac", "hd", "hdr", "hevc",
            "mp", "opus", "part", "pt", "rip", "sd", "sdr", "uhd", "vol", "vp", "web", "xvid",
        };

        /// <summary>
        /// Labels whose DMM content ID starts with a number or "h_1234" before the label, e.g. "ABP-123" is "118abp00123".
        /// From https://github.com/dbghelp/JAV-Preview.
        /// </summary>
        private static readonly Dictionary<string, string> DMMLabelPrefixes = new Dictionary<string, string>
        {
            { "abf", "118" }, { "abp", "118" }, { "abs", "118" }, { "abw", "118" }, { "aczd", "h_019" }, { "ambi", "h_237" }, { "ap", "1" },
            { "arm", "11" }, { "aukg", "23" }, { "bank", "h_1495" }, { "bazx", "84" }, { "bkd", "24" }, { "bur", "12" }, { "chn", "118" },
            { "chuc", "h_491" }, { "dandy", "1" }, { "dldss", "1" }, { "docp", "118" }, { "doks", "36" }, { "dtt", "118" }, { "dv", "53" },
            { "dvaj", "53" }, { "dvdes", "1" }, { "dvdms", "1" }, { "ekdv", "12" }, { "flav", "434" }, { "fset", "1" }, { "fsdss", "1" },
            { "gvh", "13" }, { "havd", "1" }, { "hawa", "1" }, { "hbad", "1" }, { "hdka", "h_237" }, { "hez", "59" }, { "hodv", "1" },
            { "honb", "h_1133" }, { "hunta", "1" }, { "hzgd", "h_1100" }, { "ibw", "504" }, { "id", "h_113" }, { "iene", "1" }, { "ienf", "1" },
            { "iesp", "1" }, { "jrze", "h_086" }, { "jura", "h_086" }, { "kbi", "118" }, { "ktds", "h_094" }, { "ktra", "h_094" }, { "kv", "436" },
            { "lol", "12" }, { "love", "118" }, { "mbm", "118" }, { "mdb", "61" }, { "mdbk", "84" }, { "mdtm", "84" }, { "mcsr", "57" },
            { "milk", "h_1240" }, { "mist", "1" }, { "mkmp", "84" }, { "mond", "18" }, { "mtall", "1" }, { "mvg", "13" }, { "mxgs", "h_068" },
            { "nacr", "h_237" }, { "natr", "h_067" }, { "neo", "12" }, { "nhdta", "1" }, { "nhdtb", "1" }, { "nhdtc", "1" }, { "nitr", "49" },
            { "nsps", "h_102" }, { "oned", "433" }, { "onez", "118" }, { "piyo", "1" }, { "rbd", "13" }, { "rct", "1" }, { "rctd", "1" },
            { "rebd", "h_346" }, { "saba", "h_244" }, { "san", "118" }, { "sdab", "1" }, { "sdam", "1" }, { "sdde", "1" }, { "sdjs", "1" },
            { "sdmm", "1" }, { "sdmu", "1" }, { "sdnm", "1" }, { "siro", "h_128" }, { "skmj", "h_1324" }, { "sprd", "18" }, { "sqte", "h_229" },
            { "star", "1" }, { "stars", "1" }, { "start", "1" }, { "stsk", "h_1605" }, { "svdvd", "1" }, { "sw", "1" }, { "t28", "55" },
            { "tsds", "n_701" }, { "umd", "143" }, { "vrtm", "h_910" }, { "wanz", "3" }, { "wnz", "3" }, { "xrw", "84" }, { "xv", "60" },
            { "xvsr", "60" }, { "ymdd", "15" }, { "ysn", "h_127" }, { "zex", "h_021" }, { "zmar", "h_237" },
        };

        /// <summary>Labels sold as DVDs ("mono"): their cover lives under /mono/movie/adult/ and the number has 3 digits.</summary>
        private static readonly HashSet<string> DMMMonoLabels = new HashSet<string>
        {
            "abf", "ambi", "bazx", "dandy", "dv", "ekdv", "fset", "havd", "hodv", "iesp", "kbi", "ktds", "kv", "mbm", "mdb", "mdtm", "mtall", "nacr",
            "rct", "sdde", "sdjs", "siro", "t28", "tsds", "wnz", "xrw", "xv",
        };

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

        /// <summary>
        /// Finds the JAV code in a file name such as "hhd800.com@abc-123-C 1080p": gives "ABC-123" and the tags its mark stands for
        /// ("-C" subtitled, "-UC" uncensored), or null when the name holds no code.
        /// </summary>
        public static (string javID, string[] tags)? FromFileName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            var name = DomainRegex.Replace(fileName, " ");
            foreach (var regex in new[] { SeparatedCodeRegex, JoinedCodeRegex })
            {
                foreach (Match match in regex.Matches(name))
                {
                    var label = match.Groups["label"].Value;
                    if (NotLabels.Contains(label) || !int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                    {
                        continue;
                    }

                    // "Movie_2019" or "Vault2021" is a title and a year, not a code; "ABC-2019" is kept.
                    var isYear = number >= 1900 && number <= 2099;
                    if (isYear && match.Groups["separator"].Value != "-")
                    {
                        continue;
                    }

                    var javID = $"{label.ToUpperInvariant()}-{number.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0')}";

                    var mark = match.Groups["mark"].Value.ToLowerInvariant();
                    var tags = mark == "c" || mark == "ch" ? new[] { "Subtitled" }
                        : mark == "uc" || mark == "u" ? new[] { "Uncensored" }
                        : Array.Empty<string>();

                    return (javID, tags);
                }
            }

            return null;
        }

        /// <summary>Best guess of the DMM content ID: "SSIS-001" becomes "ssis00001".</summary>
        public static string ToContentID(string javID)
        {
            var code = Parse(javID);
            if (code == null)
            {
                return null;
            }

            var contentID = code.Value.prefix + code.Value.number.ToString(CultureInfo.InvariantCulture).PadLeft(5, '0');
            if (DMMLabelPrefixes.TryGetValue(code.Value.prefix, out var labelPrefix))
            {
                contentID = labelPrefix + contentID;
            }

            return contentID;
        }

        /// <summary>
        /// Where DMM keeps the cover of a product, most likely first. DMM answers a missing image with a redirect to a "now printing" placeholder.
        /// </summary>
        public static List<(string contentID, string coverURL)> DMMCoverCandidates(string javID)
        {
            var result = new List<(string contentID, string coverURL)>();
            var code = Parse(javID);
            if (code == null)
            {
                return result;
            }

            var (label, number) = code.Value;
            DMMLabelPrefixes.TryGetValue(label, out var labelPrefix);

            if (DMMMonoLabels.Contains(label))
            {
                var monoID = labelPrefix + label + number.ToString(CultureInfo.InvariantCulture).PadLeft(3, '0');
                result.Add((monoID, $"https://pics.dmm.co.jp/mono/movie/adult/{monoID}/{monoID}pl.jpg"));
            }

            var digitalID = label + number.ToString(CultureInfo.InvariantCulture).PadLeft(5, '0');
            if (!string.IsNullOrEmpty(labelPrefix))
            {
                result.Add((labelPrefix + digitalID, DMMDigitalImageURL(labelPrefix + digitalID, "pl")));
            }

            result.Add((digitalID, DMMDigitalImageURL(digitalID, "pl")));

            return result;
        }

        /// <summary>Image of a DMM digital product: "pl" is the cover, "jp-1", "jp-2"... are the full size screenshots.</summary>
        public static string DMMDigitalImageURL(string contentID, string suffix)
            => $"https://pics.dmm.co.jp/digital/video/{contentID}/{contentID}{suffix}.jpg";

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
