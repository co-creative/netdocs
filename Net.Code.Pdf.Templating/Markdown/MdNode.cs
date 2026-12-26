using System.Text;

namespace Net.Code.Pdf.Templating.Markdown;

internal enum MdKind
{
    Document,
    BlockQuote,
    List,
    Item,
    Paragraph,
    Heading,
    ThematicBreak,
    CodeBlock,
    HtmlBlock,

    /// <summary>A directive whose body is kept as raw lines (<c>:::paragraph</c>, <c>:::table</c>, ...).</summary>
    Directive,

    /// <summary>A directive whose body is Markdown blocks (<c>:::if</c>).</summary>
    DirectiveBlock,
    Table,
    TableRow,
    TableCell,
    Text,
    SoftBreak,
    LineBreak,
    Emphasis,
    Strong,
    Code,
    Link,
    Image,
    HtmlInline,

    /// <summary>A footnote reference, <c>[^label]</c>, to a defined note; <see cref="MdNode.Literal"/> is the label.</summary>
    FootnoteReference,
}

internal enum MdAlignment
{
    None,
    Left,
    Center,
    Right,
}

/// <summary>The marker of a list or a list item.</summary>
internal sealed class MdListData
{
    public bool Ordered { get; init; }

    public char BulletChar { get; init; }

    public int Start { get; init; }

    public char Delimiter { get; init; }

    public int MarkerOffset { get; init; }

    public int Padding { get; set; }

    public bool Tight { get; set; } = true;

    public bool Matches(MdListData other) =>
        Ordered == other.Ordered && Delimiter == other.Delimiter && BulletChar == other.BulletChar;
}

/// <summary>
/// A node of the CommonMark syntax tree: blocks (document, quotes, lists, paragraphs, ...) and inlines (text,
/// emphasis, links, ...), linked as a tree with first/last child and next/previous sibling.
/// </summary>
internal sealed class MdNode(MdKind kind, int startLine)
{
    public MdKind Kind { get; } = kind;

    /// <summary>The 1-based line of the template body where the node starts (blocks; inlines carry their block's line).</summary>
    public int StartLine { get; set; } = startLine;

    /// <summary>The 1-based line where a block ends.</summary>
    public int EndLine { get; set; }

    public MdNode? Parent { get; private set; }

    public MdNode? FirstChild { get; private set; }

    public MdNode? LastChild { get; private set; }

    public MdNode? Next { get; private set; }

    public MdNode? Previous { get; private set; }

    /// <summary>Text, code (span or block), HTML or the literal of a text node.</summary>
    public string? Literal { get; set; }

    /// <summary>A directive's name, lowercased.</summary>
    public string? DirectiveName { get; set; }

    /// <summary>The info string of a fenced code block; a directive's attributes (the text after its name).</summary>
    public string? Info { get; set; }

    public bool IsFenced { get; set; }

    /// <summary>The heading level, 1 to 6.</summary>
    public int Level { get; set; }

    /// <summary>
    /// The 1-based line of a setext heading's underline (<c>===</c> or <c>---</c>); 0 for an ATX heading. Diagnostics
    /// only: the CommonMark output doesn't depend on it.
    /// </summary>
    public int SetextLine { get; set; }

    /// <summary>Whether a heading was made by a setext underline.</summary>
    public bool IsSetext => SetextLine > 0;

    public MdListData? ListData { get; set; }

    /// <summary>A link's or image's destination, unescaped but not URL-encoded.</summary>
    public string? Destination { get; set; }

    public string? Title { get; set; }

    /// <summary>An image's title as inline Markdown (a paragraph), or null without one: templates print it as a caption.</summary>
    public MdNode? Caption { get; set; }

    /// <summary>A table's column alignments; a cell's alignment.</summary>
    public MdAlignment[]? Alignments { get; set; }

    public MdAlignment Alignment { get; set; }

    // Block parsing state.
    internal bool Open { get; set; } = true;

    internal StringBuilder Content => _content ??= new();

    private StringBuilder? _content;

    internal char FenceChar { get; set; }

    internal int FenceLength { get; set; }

    internal int FenceOffset { get; set; }

    internal int HtmlBlockType { get; set; }

    public bool IsBlock => Kind <= MdKind.TableCell;

    public IEnumerable<MdNode> Children
    {
        get
        {
            for (var child = FirstChild; child is not null; child = child.Next)
            {
                yield return child;
            }
        }
    }

    public static MdNode Text(string literal, int line) => new(MdKind.Text, line) { Literal = literal };

    public void AppendChild(MdNode child)
    {
        child.Unlink();
        child.Parent = this;
        if (LastChild is null)
        {
            FirstChild = LastChild = child;
        }
        else
        {
            LastChild.Next = child;
            child.Previous = LastChild;
            LastChild = child;
        }
    }

    public void InsertAfter(MdNode sibling)
    {
        sibling.Unlink();
        sibling.Next = Next;
        if (Next is not null)
        {
            Next.Previous = sibling;
        }

        sibling.Previous = this;
        Next = sibling;
        sibling.Parent = Parent;
        if (Parent is not null && Parent.LastChild == this)
        {
            Parent.LastChild = sibling;
        }
    }

    public void Unlink()
    {
        if (Previous is not null)
        {
            Previous.Next = Next;
        }
        else if (Parent is not null)
        {
            Parent.FirstChild = Next;
        }

        if (Next is not null)
        {
            Next.Previous = Previous;
        }
        else if (Parent is not null)
        {
            Parent.LastChild = Previous;
        }

        Parent = null;
        Next = null;
        Previous = null;
    }

    /// <summary>
    /// All nodes of the subtree, this one first, in document order. Walks the links without recursion, so deeply
    /// nested containers can't exhaust the stack.
    /// </summary>
    public IEnumerable<MdNode> Descendants()
    {
        var node = this;
        while (true)
        {
            yield return node;
            if (node.FirstChild is not null)
            {
                node = node.FirstChild;
                continue;
            }

            while (node != this && node.Next is null)
            {
                node = node.Parent!;
            }

            if (node == this)
            {
                yield break;
            }

            node = node.Next!;
        }
    }
}
