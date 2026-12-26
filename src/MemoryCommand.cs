using System;
using System.Text.RegularExpressions;

namespace Vega
{
    internal static class MemoryCommand
    {
        internal const string PreferenceOrWork = @"(?:prefiero|trabajo +como)";
        internal const string PetSubject = @"mi +(?:perr[oa]|gat[oa]|mascota)";
        internal const string StatementTail =
            @"(?: +(?!(?:y|e|o|u|ni|pero|aunque|si|porque|cuando|que|no|también)\b)[\p{L}\p{M}\p{Nd}]+)+";

        // Accept one direct statement, not quotations, questions, or compound requests.
        private static readonly Regex Suggestion = new Regex(
            @"\A(?:(?:yo +)?" + PreferenceOrWork + "|" + PetSubject + @" +se +llama)"
            + StatementTail + @"\.?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static bool IsSuggestion(string text)
        {
            return text.Length <= MemoryStore.MaxTextLength && Suggestion.IsMatch(text);
        }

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
