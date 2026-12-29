using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Vega
{
    // View-only, line-oriented projection. Only the unfinished line and a possible table
    // header are provisional. A delta never reparses already rendered text.
    internal sealed class MarkdownReply : StackPanel
    {
        private static readonly Regex Bold = new Regex(@"(?<![\\*])\*\*(?![\s*])((?:[^*]|(?<!\*)\*(?!\*))+?)(?<!\s)\*\*(?!\*)");
        private static readonly Regex Heading = new Regex(@"^(#{1,6})[ \t]+(\S.*)$");
        private static readonly Regex Item = new Regex(@"^(?:([-+*])|([0-9]+[.)]))[ \t]+(\S.*)$");
        private static readonly Regex Separator = new Regex(@"^:?-{3,}:?$");
        private static readonly FontFamily Monospace = new FontFamily("Consolas");
        private static readonly Brush BlockBackground = Tint(0x1D, 0x28, 0x42);
        private static readonly Brush TableHeader = Tint(0x32, 0x40, 0x61);
        private static readonly Brush TableEdge = Tint(0x50, 0x62, 0x83);
        private const double ColumnWidth = 144;
        private const double BlockGap = 16;

        private readonly Brush ink;
        private readonly Func<string, FrameworkElement> codeCopy;
        private readonly StringBuilder line = new StringBuilder();
        private TextBlock prose, code;
        private StackPanel codeBlock;
        private StringBuilder codeBody;
        private Span preview, possibleHeader, proseEnding;
        private bool blankLine;
        private string headerText, headerEnding;
        private string[] headerCells;
        private Run openingFence, lastCodeBreak;
        private int fenceLength;
        private CodeSyntax language;
        private StackPanel tableRows;
        private TextAlignment[] tableAlignment;

        internal MarkdownReply(Brush ink, Func<string, FrameworkElement> codeCopy)
        {
            this.ink = ink;
            this.codeCopy = codeCopy;
        }

        internal void Append(string delta)
        {
            for (int start = 0; start < delta.Length;)
            {
                int next = delta.IndexOf('\n', start);
                if (next < 0)
                {
                    string tail = delta.Substring(start);
                    line.Append(tail);
                    if (preview == null)
                    {
                        preview = new Span();
                        (code ?? Prose()).Inlines.Add(preview);
                    }
                    preview.Inlines.Add(new Run(tail));
                    break;
                }
                line.Append(delta, start, next - start);
                string ending = "\n";
                if (line.Length > 0 && line[line.Length - 1] == '\r')
                {
                    line.Length--;
                    ending = "\r\n";
                }
                CommitLine(ending);
                start = next + 1;
            }
        }

        internal void Finish()
        {
            if (line.Length != 0) CommitLine("");
            FlushHeader();
            // An unclosed fence retains its opening line and body in the view, but copies only the body.
            if (code != null) FinishCode();
        }

        private void FinishCode()
        {
            codeBlock.Children.Add(codeCopy(codeBody.ToString()));
            codeBody = null;
            codeBlock = null;
            code = null;
            openingFence = lastCodeBreak = null;
        }

        private void CommitLine(string ending)
        {
            if (preview != null)
            {
                (code ?? prose).Inlines.Remove(preview);
                preview = null;
            }
            string text = line.ToString();
            line.Clear();
            int ticks = FencePrefix(text);
            if (code != null)
            {
                if (ticks >= fenceLength && text.TrimEnd(' ', '\t').Length == ticks)
                {
                    code.Inlines.Remove(openingFence);
                    if (lastCodeBreak != null) code.Inlines.Remove(lastCodeBreak);
                    FinishCode();
                    return;
                }
                codeBody.Append(text).Append(ending);
                if (language == null) code.Inlines.Add(new Run(text));
                else language.Colorize(code, text);
                lastCodeBreak = new Run(ending);
                code.Inlines.Add(lastCodeBreak);
                return;
            }

            var cells = Cells(text);
            if (possibleHeader != null)
            {
                if (cells != null && cells.Length == headerCells.Length && cells.All(cell => Separator.IsMatch(cell)))
                {
                    prose.Inlines.Remove(possibleHeader);
                    StartTable(cells);
                    AddTableRow(headerCells, true);
                    ClearHeader();
                    return;
                }
                FlushHeader();
            }
            if (tableRows != null)
            {
                if (cells != null && cells.Length == tableAlignment.Length)
                {
                    AddTableRow(cells, false);
                    RemoveEmptyProse();
                    return;
                }
                tableRows = null;
            }
            if (cells != null)
            {
                headerCells = cells;
                headerText = text;
                headerEnding = ending;
                possibleHeader = new Span(new Run(text + ending));
                Prose().Inlines.Add(possibleHeader);
                return;
            }

            if (ticks != 0)
            {
                fenceLength = ticks;
                Languages.TryGetValue(text.Substring(ticks).Trim(' ', '\t'), out language);
                code = Text(14);
                code.FontFamily = Monospace;
                openingFence = new Run(text + ending);
                code.Inlines.Add(openingFence);
                codeBody = new StringBuilder();
                codeBlock = new StackPanel();
                codeBlock.Children.Add(code);
                AddBlock(new Border { Background = BlockBackground, Padding = new Thickness(10, 4, 10, 4),
                    CornerRadius = new CornerRadius(6), Child = codeBlock });
                return;
            }

            var heading = Heading.Match(text);
            var item = Item.Match(text);
            if (!heading.Success && !item.Success)
            {
                AddProse(text, ending);
                return;
            }

            var block = Text(heading.Success ? Math.Max(16, 25 - heading.Groups[1].Length * 2) : 15);
            if (heading.Success)
            {
                block.FontWeight = FontWeights.SemiBold;
                AddBold(block, heading.Groups[2].Value);
            }
            else
            {
                block.Margin = new Thickness(12, 0, 0, 0);
                block.Inlines.Add(new Run(item.Groups[1].Success ? "• " : item.Groups[2].Value + " "));
                AddBold(block, item.Groups[3].Value);
            }
            AddBlock(block);
        }

        private static int FencePrefix(string text)
        {
            int length = 0;
            while (length < text.Length && text[length] == '`') length++;
            // A backtick fence can have arbitrary non-backtick info after its opening run.
            return length >= 3 && text.IndexOf('`', length) < 0 ? length : 0;
        }

        private TextBlock Text(double size)
        {
            return new TextBlock { FontSize = size, Foreground = ink, LineHeight = Math.Max(24, size + 5),
                TextWrapping = TextWrapping.Wrap };
        }

        private TextBlock Prose()
        {
            if (prose == null)
            {
                prose = Text(15);
                if (blankLine && Children.Count != 0) prose.Margin = new Thickness(0, BlockGap, 0, 0);
                Children.Add(prose);
            }
            return prose;
        }

        private void AddProse(string text, string ending)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                blankLine = true;
                RemoveEmptyProse();
                // After a structured block, the next block owns the gap; no empty TextBlock is needed.
                if (prose == null && Children.Count != 0) return;
                ending = text + ending;
            }
            else
            {
                AddBold(Prose(), text);
                proseEnding = null;
                blankLine = false;
            }
            if (ending.Length == 0) return;
            if (proseEnding == null)
            {
                proseEnding = new Span();
                Prose().Inlines.Add(proseEnding);
            }
            proseEnding.Inlines.Add(new Run(ending));
        }

        private void RemoveEmptyProse()
        {
            if (prose != null && prose.Inlines.Count == 0)
            {
                Children.Remove(prose);
                prose = null;
            }
        }

        private void AddBlock(FrameworkElement block)
        {
            // Plain text keeps its line breaks up to this boundary. Before a structured block,
            // remove trailing breaks so they do not add full empty lines on top of the gap.
            if (proseEnding != null) prose.Inlines.Remove(proseEnding);
            RemoveEmptyProse();
            prose = null;
            proseEnding = null;
            if (blankLine && Children.Count != 0) block.Margin = new Thickness(block.Margin.Left, BlockGap, 0, 0);
            blankLine = false;
            Children.Add(block);
        }

        private static void AddBold(TextBlock block, string text)
        {
            int start = 0;
            foreach (Match match in Bold.Matches(text))
            {
                if (match.Index > start) block.Inlines.Add(new Run(text.Substring(start, match.Index - start)));
                block.Inlines.Add(new Run(match.Groups[1].Value) { FontWeight = FontWeights.Bold });
                start = match.Index + match.Length;
            }
            if (start < text.Length) block.Inlines.Add(new Run(text.Substring(start)));
        }

        private static string[] Cells(string text)
        {
            if (!text.StartsWith("|", StringComparison.Ordinal)) return null;
            text = text.TrimEnd(' ', '\t');
            if (text.Length < 3 || text[text.Length - 1] != '|') return null;

            var cells = new List<string>();
            var cell = new StringBuilder();
            int backslashes = 0;
            for (int i = 1; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (ch != '|')
                {
                    cell.Append('\\', backslashes).Append(ch);
                }
                else
                {
                    // Pairs are literal backslashes; an odd one escapes the pipe.
                    cell.Append('\\', backslashes / 2);
                    if (backslashes % 2 != 0)
                    {
                        if (i == text.Length - 1) return null; // No unescaped closing pipe.
                        cell.Append('|');
                    }
                    else
                    {
                        cells.Add(cell.ToString().Trim());
                        cell.Clear();
                    }
                }
                backslashes = 0;
            }
            return cells.Count < 2 ? null : cells.ToArray();
        }

        private void FlushHeader()
        {
            if (possibleHeader == null) return;
            prose.Inlines.Remove(possibleHeader);
            AddProse(headerText, headerEnding);
            ClearHeader();
        }

        private void ClearHeader()
        {
            possibleHeader = null;
            headerText = headerEnding = null;
            headerCells = null;
        }

        private void StartTable(string[] separators)
        {
            tableAlignment = separators.Select(s => !s.EndsWith(":", StringComparison.Ordinal) ? TextAlignment.Left :
                s.StartsWith(":", StringComparison.Ordinal) ? TextAlignment.Center : TextAlignment.Right).ToArray();
            tableRows = new StackPanel();
            AddBlock(new TableScroll { Content = tableRows, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, ClipToBounds = true });
        }

        private void AddTableRow(string[] cells, bool header)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < cells.Length; i++)
            {
                var text = Text(14);
                text.TextAlignment = tableAlignment[i];
                if (header) text.FontWeight = FontWeights.SemiBold;
                AddBold(text, cells[i]);
                var cell = new Border { Width = ColumnWidth, Padding = new Thickness(8, 2, 8, 2),
                    Background = header ? TableHeader : BlockBackground, BorderBrush = TableEdge,
                    BorderThickness = new Thickness(i == 0 ? 1 : 0, header ? 1 : 0, 1, 1), Child = text };
                row.Children.Add(cell);
            }
            tableRows.Children.Add(row);
        }

        private sealed class TableScroll : ScrollViewer
        {
            // Leave wheel navigation to the conversation. The table's scrollbar handles the horizontal axis.
            protected override void OnMouseWheel(System.Windows.Input.MouseWheelEventArgs e) { }
        }

        private static Brush Tint(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private sealed class CodeSyntax
        {
            private static readonly Brush Keyword = Tint(0xE2, 0xBA, 0xFF);
            private static readonly Brush String = Tint(0xAE, 0xE8, 0xA6);
            private static readonly Brush Comment = Tint(0xA4, 0xB6, 0xD4);
            private static readonly Brush Number = Tint(0xFF, 0xD0, 0x9E);
            private readonly HashSet<string> keywords;
            private readonly Regex tokens;

            internal CodeSyntax(string comment, string words, bool ignoreCase = false)
            {
                keywords = new HashSet<string>(words.Split(' '), ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
                tokens = new Regex("(?<comment>" + Regex.Escape(comment) + @".*)|(?<string>""(?:[^""\\]|\\.)*(?:""|\\?$)|'(?:[^'\\]|\\.)*(?:'|\\?$))|(?<number>\b\d+(?:\.\d+)?)|[\p{L}_][\p{L}\p{Nd}_]*");
            }

            internal void Colorize(TextBlock block, string text)
            {
                int start = 0;
                foreach (Match token in tokens.Matches(text))
                {
                    Brush color = token.Groups["comment"].Success ? Comment : token.Groups["string"].Success ? String :
                        token.Groups["number"].Success ? Number : keywords.Contains(token.Value) ? Keyword : null;
                    if (color == null) continue;
                    if (token.Index > start) block.Inlines.Add(new Run(text.Substring(start, token.Index - start)));
                    block.Inlines.Add(new Run(token.Value) { Foreground = color });
                    start = token.Index + token.Length;
                }
                if (start < text.Length) block.Inlines.Add(new Run(text.Substring(start)));
            }
        }

        private static readonly Dictionary<string, CodeSyntax> Languages = BuildLanguages();

        private static Dictionary<string, CodeSyntax> BuildLanguages()
        {
            var cs = new CodeSyntax("//", "async await bool break case catch class const continue else enum false for foreach if int interface new null private public return static string switch this throw true try using var void while");
            var js = new CodeSyntax("//", "async await break case catch class const continue else export false for from function if import let new null return switch this throw true try undefined var while");
            var py = new CodeSyntax("#", "and as async await break class continue def elif else except False for from if import in is lambda None not or pass raise return True try while with yield");
            var sql = new CodeSyntax("--", "ALTER AND AS BY CASE CREATE DELETE DISTINCT DROP ELSE END FROM GROUP HAVING IN INSERT INTO JOIN LEFT LIMIT NOT NULL ON OR ORDER RIGHT SELECT SET TABLE THEN UNION UPDATE VALUES WHEN WHERE WITH", true);
            return new Dictionary<string, CodeSyntax>(StringComparer.OrdinalIgnoreCase) {
                { "csharp", cs }, { "cs", cs }, { "c#", cs }, { "javascript", js }, { "js", js },
                { "python", py }, { "py", py }, { "sql", sql }
            };
        }
    }
}
