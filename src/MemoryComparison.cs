using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Vega
{
    internal enum MemoryMatch { None, Duplicate, PossibleContradiction }

    internal static class MemoryComparison
    {
        // Closed vocabulary: never guess that a comparison is a job from its suffix.
        private const string RoleComplement = @"(?= (?:aprendiz|docente|médic[oa]|ingenier[oa]|traductora?|actor|actriz|autora?"
            + @"|profesora?|programadora?|desarrolladora?|diseñadora?|enfermer[oa]|psicólog[oa]|periodista|abogad[oa])"
            + @"(?: (?:(?:de|del|en) )?[\p{L}\p{M}]+)?\z)";
        private const string FirstPersonPredicate = "(?:prefiero|trabajo como" + RoleComplement
            + @"|tengo(?: (?:(?:un )?(?:trabajo|empleo)|experiencia) como" + RoleComplement + ")?)";
        private const string SingleClauseTail = @"(?!.* (?:como|donde|mientras|sino|pues|quien(?:es)?|cuy[oa]s?)\b)"
            + MemoryCommand.StatementTail + @"\z";

        private static readonly Regex Whitespace = new Regex(@"\s+");
        private static readonly Regex OptionalYo = new Regex(
            @"\Ayo (?:no )?" + FirstPersonPredicate + SingleClauseTail,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DirectNegation = new Regex(
            @"\A(?:(?<negation>no )" + FirstPersonPredicate
            + "|" + MemoryCommand.PetSubject + @" (?<negation>no )se llama"
            + @"|(?<negation>no )me gustan?)"
            + SingleClauseTail,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static MemoryMatch Compare(string left, string right)
        {
            left = Normalize(left);
            right = Normalize(right);
            if (left.Length == 0 || right.Length == 0) return MemoryMatch.None;
            if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase)) return MemoryMatch.Duplicate;
            return Negates(left, right) || Negates(right, left)
                ? MemoryMatch.PossibleContradiction : MemoryMatch.None;
        }

        private static string Normalize(string text)
        {
            string normalized = Whitespace.Replace((text ?? "").Normalize(NormalizationForm.FormC).Trim(), " ");
            // Remove a sentence terminator without swallowing an ellipsis.
            if (normalized.EndsWith(".", StringComparison.Ordinal) &&
                !normalized.EndsWith("..", StringComparison.Ordinal))
                normalized = normalized.Substring(0, normalized.Length - 1).TrimEnd();
            return OptionalYo.IsMatch(normalized) ? normalized.Substring(3) : normalized;
        }

        private static bool Negates(string negative, string affirmative)
        {
            var negation = DirectNegation.Match(negative).Groups["negation"];
            return negation.Success && string.Equals(negative.Remove(negation.Index, negation.Length),
                affirmative, StringComparison.OrdinalIgnoreCase);
        }
    }
}
