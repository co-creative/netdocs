using System.Runtime.InteropServices;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Rendering.Layout;

/// <summary>
/// What line breaking works with: words as ranges of the text they come from. A paragraph has a word and a space for every
/// few characters, so strings and objects for them would be most of what a layout allocates; only a finished line makes them.
/// </summary>
internal static partial class TextLayouter
{
    /// <summary>The characters <paramref name="Start"/> to <paramref name="End"/> of a span; the default value is no text.</summary>
    internal readonly record struct TextRange(StyledText Source, int Start, int End)
    {
        public bool IsEmpty => End == Start;

        public int Length => End - Start;

        public FontStyle Style => Source.Style;

        public ReadOnlySpan<char> Text => Source.Text.AsSpan(Start, Length);

        public static TextRange Of(StyledText text) => new(text, 0, text.Text.Length);

        /// <summary>A part of this range, counted from its start.</summary>
        public TextRange Slice(int start, int end) => new(Source, Start + start, Start + end);

        public StyledText ToStyledText() => Source.Slice(Start, End);

        /// <summary>Whether <paramref name="next"/> is written in the same run: the same face and link.</summary>
        public bool Joins(TextRange next) =>
            ReferenceEquals(Source, next.Source) ||
            (Source.Style == next.Source.Style && Source.Link == next.Source.Link && Source.Superscript == next.Source.Superscript);
    }

    /// <summary>
    /// A word: pieces in their faces, and the space after it (empty at the end of an explicit line). Nearly every word is one
    /// piece, which needs no array.
    /// </summary>
    internal readonly struct Word
    {
        private readonly TextRange _first;
        private readonly TextRange[]? _pieces;

        private Word(TextRange first, TextRange[]? pieces, TextRange gap)
        {
            _first = first;
            _pieces = pieces;
            Gap = gap;
        }

        public TextRange Gap { get; init; }

        /// <summary>The number of pieces.</summary>
        public int Count => _pieces?.Length ?? (_first.IsEmpty ? 0 : 1);

        public TextRange this[int index] => _pieces is null ? _first : _pieces[index];

        public int Length
        {
            get
            {
                var length = 0;
                for (var i = 0; i < Count; i++)
                {
                    length += this[i].Length;
                }

                return length;
            }
        }

        /// <summary>This word with a piece (which isn't empty) at its end.</summary>
        public Word Add(TextRange piece) => Count switch
        {
            0 => new Word(piece, null, Gap),
            1 => new Word(default, [this[0], piece], Gap),
            _ => new Word(default, [.. _pieces!, piece], Gap)
        };

        /// <summary>The word with another last piece, and no space after it.</summary>
        public Word WithLast(TextRange piece) =>
            _pieces is null ? new Word(piece, null, default) : new Word(default, [.. _pieces.AsSpan(..^1), piece], default);

        public string Text()
        {
            if (Count == 1)
            {
                return this[0].Text.ToString();
            }

            var text = new StringBuilder();
            for (var i = 0; i < Count; i++)
            {
                text.Append(this[i].Text);
            }

            return text.ToString();
        }

        /// <summary>Whether the word has a character other than a soft hyphen.</summary>
        public bool HasText()
        {
            for (var i = 0; i < Count; i++)
            {
                if (this[i].Text.ContainsAnyExcept(SoftHyphen))
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasSoftHyphen()
        {
            for (var i = 0; i < Count; i++)
            {
                if (this[i].Text.Contains(SoftHyphen))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The word without soft hyphens (and without pieces that become empty).</summary>
        public Word Visible()
        {
            if (!HasSoftHyphen())
            {
                return this;
            }

            var word = new Word { Gap = Gap };
            for (var i = 0; i < Count; i++)
            {
                var piece = this[i];
                if (piece.Text.Contains(SoftHyphen))
                {
                    var source = piece.ToStyledText();
                    var (text, segments) = SourceSegments.Rewrite(
                        source.Text,
                        source.Segments,
                        static (text, index) => text[index] == SoftHyphen ? string.Empty : text[index].ToString());
                    piece = TextRange.Of(source with { Text = text, Segments = segments });
                }

                if (!piece.IsEmpty)
                {
                    word = word.Add(piece);
                }
            }

            return word;
        }

        /// <summary>The characters from <paramref name="start"/> to <paramref name="end"/>, without the space after them.</summary>
        public Word Slice(int start, int end)
        {
            var word = default(Word);
            var position = 0;
            for (var i = 0; i < Count; i++)
            {
                var piece = this[i];
                var from = Math.Max(start, position);
                var to = Math.Min(end, position + piece.Length);
                if (from < to)
                {
                    word = word.Add(piece.Slice(from - position, to - position));
                }

                position += piece.Length;
            }

            return word;
        }

        /// <summary>The data path of the first value in the word, or null when all of it is fixed text.</summary>
        public string? FirstDataPath()
        {
            for (var i = 0; i < Count; i++)
            {
                if (this[i].ToStyledText().Segments is [var segment, ..])
                {
                    return segment.DataPath;
                }
            }

            return null;
        }
    }

    /// <summary>The lines of a paragraph: their words one after another, and where each line ends.</summary>
    internal sealed class BrokenLines
    {
        private readonly List<Word> _words = [];
        private readonly List<int> _ends = [];

        /// <summary>The number of finished lines.</summary>
        public int Count => _ends.Count;

        public ReadOnlySpan<Word> this[int line] => CollectionsMarshal.AsSpan(_words)[StartOf(line).._ends[line]];

        /// <summary>The number of words on the line that isn't finished.</summary>
        public int CurrentCount => _words.Count - StartOf(Count);

        public Word Last => _words[^1];

        /// <summary>The lines that end in a word broken because it didn't fit, with the word's data path; null for none.</summary>
        public Dictionary<int, string?>? Overflows { get; set; }

        public void Add(Word word) => _words.Add(word);

        public void EndLine() => _ends.Add(_words.Count);

        /// <summary>No lines, for the next paragraph.</summary>
        public void Clear()
        {
            _words.Clear();
            _ends.Clear();
            Overflows = null;
        }

        private int StartOf(int line) => line == 0 ? 0 : _ends[line - 1];
    }

    /// <summary>
    /// The lists line breaking works in, used again for every paragraph and table cell of a document: they are filled and read
    /// within one call of <c>Layout</c>,
    /// and hold nothing between two. For one thread.
    /// </summary>
    internal sealed class Workspace
    {
        private Measure? _measure;

        /// <summary>The spans of the explicit lines, one line after another, and where each ends.</summary>
        public List<TextRange> Spans { get; } = [];

        public List<int> SpanEnds { get; } = [];

        public List<Word> Words { get; } = [];

        public BrokenLines Broken { get; } = new();

        public List<TextLine> Lines { get; } = [];

        /// <summary>For the runs of the line being aligned.</summary>
        public RunJoiner Runs { get; } = new();

        /// <summary>For the runs of a word being measured, also while a line is aligned.</summary>
        public RunJoiner WordRuns { get; } = new();

        /// <summary>The measure for these fonts and size: the last one when they are the same, as in the cells of a table.</summary>
        public Measure MeasureWith(Func<FontStyle, IFontMetrics> fonts, double fontSize) =>
            _measure?.IsFor(fonts, fontSize) == true ? _measure : _measure = new Measure(fonts, fontSize, this);
    }

    /// <summary>
    /// Joins neighbouring pieces with the same face and link to runs. Pieces next to each other in one span stay a range of it;
    /// the text of any other run is made once, not piece by piece.
    /// </summary>
    internal sealed class RunJoiner
    {
        private readonly List<TextRange> _runs = [];

        // The pieces of the last run, when it isn't one range.
        private readonly List<TextRange> _parts = [];

        public void Add(Word word)
        {
            for (var i = 0; i < word.Count; i++)
            {
                Add(word[i]);
            }
        }

        public void Add(TextRange piece)
        {
            if (_runs.Count == 0 || !_runs[^1].Joins(piece))
            {
                JoinParts();
                _runs.Add(piece);
                return;
            }

            var last = _parts.Count == 0 ? _runs[^1] : _parts[^1];
            var follows = ReferenceEquals(last.Source, piece.Source) && last.End == piece.Start;
            if (follows && _parts.Count == 0)
            {
                _runs[^1] = last with { End = piece.End };
            }
            else if (follows)
            {
                _parts[^1] = last with { End = piece.End };
            }
            else
            {
                if (_parts.Count == 0)
                {
                    _parts.Add(last);
                }

                _parts.Add(piece);
            }
        }

        /// <summary>The runs of the pieces added, valid until <see cref="Clear"/>.</summary>
        public IReadOnlyList<TextRange> Join()
        {
            JoinParts();
            return _runs;
        }

        public void Clear()
        {
            _runs.Clear();
            _parts.Clear();
        }

        private void JoinParts()
        {
            if (_parts.Count == 0)
            {
                return;
            }

            var text = new StringBuilder();
            var hasSegments = false;
            foreach (var part in _parts)
            {
                text.Append(part.Text);
                hasSegments |= part.Source.Segments.Count != 0;
            }

            _runs[^1] = TextRange.Of(_parts[0].Source with
            {
                Text = text.ToString(),
                Segments = hasSegments ? SourceSegments.Concat(_parts.Select(part => (part.Length, part.ToStyledText().Segments))) : []
            });
            _parts.Clear();
        }
    }
}
