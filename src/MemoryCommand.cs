using System;
using System.Text.RegularExpressions;

namespace Vega
{
    internal static class MemoryCommand
    {
        internal static bool TryRead(string input, string assistantName, out string text)
        {
            string names = "Vega";
            if (!string.IsNullOrWhiteSpace(assistantName) &&
                !string.Equals(assistantName.Trim(), "Vega", StringComparison.OrdinalIgnoreCase))
                names += "|" + string.Join(@"\s+", Array.ConvertAll(Regex.Split(assistantName.Trim(), @"\s+"), Regex.Escape));

            var command = Regex.Match(input, @"\A\s*[¿¡]?\s*(?:(?:" + names +
                @")(?:\s*[:,]\s*|\s+)(?:[¿¡]\s*)?)?recuerda\s+que\b\s*(?:[:,]\s*)?",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            text = command.Success ? input.Substring(command.Length) : null;
            return command.Success;
        }
    }
}
