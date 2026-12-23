using System.Globalization;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Mue;

public enum UpdateNoteKind { Paragraph, Heading, Subheading, Bullet }
public enum UpdateInlineKind { Text, Bold, Code, Italic, Link }
public sealed record UpdateNoteInline(string Text, UpdateInlineKind Kind, string? Url = null);
public sealed record UpdateNoteMedia(string Url, string Alt)
{
    public bool IsGif => Uri.TryCreate(Url, UriKind.Absolute, out var uri) && uri.AbsolutePath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
}
public enum UpdateNoteSection { Other, News, Fixes }
public sealed record UpdateNoteBlock(UpdateNoteKind Kind, int Indent, IReadOnlyList<UpdateNoteInline> Inlines)
{
    public IReadOnlyList<UpdateNoteMedia> Media { get; init; } = [];
    public UpdateNoteSection Section { get; init; }
    public string Text => string.Concat(Inlines.Select(i => i.Text));
    public string Title => Inlines.FirstOrDefault()?.Kind == UpdateInlineKind.Bold ? Inlines[0].Text.TrimEnd('.', ' ') : Text;
    public string Summary => Inlines.FirstOrDefault()?.Kind == UpdateInlineKind.Bold ? string.Concat(Inlines.Skip(1).Select(i => i.Text)).Trim() : "";
}
/// <summary>La ligne courte du diaporama : le résumé d'une nouveauté jusqu'à sa première pause (point, deux-points, point-virgule).</summary>
public static class ReleaseNotesText
{
    private static readonly string[] Pauses = [". ", " : ", " ; ", ": ", "; "];
    public static string Teaser(string summary)
    {
        var end = Pauses.Select(p => summary.IndexOf(p, StringComparison.Ordinal)).Where(i => i > 0).DefaultIfEmpty(-1).Min();
        if (end < 0) return summary;
        var head = summary[..end].TrimEnd();
        return summary[end] == '.' ? head + "." : head;
    }
}
public sealed record UpdateNotes(DateOnly? Date, IReadOnlyList<UpdateNoteBlock> Blocks)
{
    internal static readonly Regex ReleaseHeading = new(@"^##\s+\[([^\]]+)\]\s*[—–-]\s*(\d{4}-\d{2}-\d{2})\s*$", RegexOptions.Multiline);
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();
    public int NewsCount => Blocks.Count(b => b.Kind == UpdateNoteKind.Bullet && b.Indent == 0 && b.Section == UpdateNoteSection.News);
    public int FixCount => Blocks.Count(b => b.Kind == UpdateNoteKind.Bullet && b.Indent == 0 && b.Section == UpdateNoteSection.Fixes);
    public static bool SafeLink(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo);

    public static UpdateNotes Parse(string markdown)
    {
        DateOnly? date = null;
        var blocks = new List<UpdateNoteBlock>();
        var section = UpdateNoteSection.Other;
        void Visit(IEnumerable<Block> container, int indent = 0)
        {
            foreach (var block in container)
            {
                if (block is ListBlock list)
                {
                    foreach (var item in list.Cast<ListItemBlock>())
                    {
                        var first = true;
                        foreach (var child in item)
                        {
                            if (child is ParagraphBlock paragraph) { Add(paragraph, first ? UpdateNoteKind.Bullet : UpdateNoteKind.Paragraph, indent); first = false; }
                            else if (child is ListBlock nested) { Visit(new[] { nested }, indent + 2); }
                        }
                    }
                }
                else if (block is HeadingBlock heading)
                {
                    var original = markdown[heading.Span.Start..(heading.Span.End + 1)].Trim();
                    var match = ReleaseHeading.Match(original);
                    if (match.Success)
                    {
                        if (date == null && DateOnly.TryParseExact(match.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) date = parsed;
                        continue;
                    }
                    var title = string.Concat(Flatten(heading.Inline).Select(i => i.Text)).Trim().ToLowerInvariant();
                    section = title is "nouveautés" or "what’s new" or "what's new" or "features" or "new features" or "added" ? UpdateNoteSection.News
                        : title is "corrections" or "fixes" or "bug fixes" or "fixed" ? UpdateNoteSection.Fixes : UpdateNoteSection.Other;
                    Add(heading, heading.Level >= 3 ? UpdateNoteKind.Subheading : UpdateNoteKind.Heading, indent);
                }
                else if (block is LeafBlock leaf) Add(leaf, UpdateNoteKind.Paragraph, indent);
                else if (block is ContainerBlock nested) Visit(nested, indent);
            }
        }
        void Add(LeafBlock leaf, UpdateNoteKind kind, int indent)
        {
            var media = new List<UpdateNoteMedia>();
            var inlines = Merge(Flatten(leaf.Inline, media)).ToArray();
            // Une image sous une puce appartient à cette nouveauté, y compris sans indentation.
            if (inlines.All(i => string.IsNullOrWhiteSpace(i.Text)) && media.Count > 0 && blocks.LastOrDefault() is { Kind: UpdateNoteKind.Bullet } previous)
                blocks[^1] = previous with { Media = previous.Media.Concat(media).ToArray() };
            else if (inlines.Length > 0 || media.Count > 0)
                blocks.Add(new(kind, indent, inlines) { Media = media, Section = section });
        }
        markdown = markdown.TrimStart('\uFEFF').Replace("\r", "");
        Visit(Markdown.Parse(markdown, Pipeline));
        return new(date, blocks);
    }
    private static IEnumerable<UpdateNoteInline> Flatten(ContainerInline? container, List<UpdateNoteMedia>? media = null, UpdateInlineKind style = UpdateInlineKind.Text, string? url = null)
    {
        if (container == null) yield break;
        foreach (var inline in container)
        {
            if (inline is LinkInline link)
            {
                if (link.IsImage) { if (SafeLink(link.Url)) media?.Add(new(link.Url!, string.Concat(Flatten(link).Select(i => i.Text)))); }
                else foreach (var part in Flatten(link, media, SafeLink(link.Url) ? UpdateInlineKind.Link : style, SafeLink(link.Url) ? link.Url : null)) yield return part;
            }
            else if (inline is EmphasisInline emphasis)
                foreach (var part in Flatten(emphasis, media, emphasis.DelimiterCount == 2 ? UpdateInlineKind.Bold : UpdateInlineKind.Italic, url)) yield return part;
            else if (inline is CodeInline code) yield return new(code.Content, UpdateInlineKind.Code, url);
            else if (inline is LiteralInline literal) yield return new(literal.Content.ToString(), style, url);
            else if (inline is LineBreakInline) yield return new(" ", style, url);
            else if (inline is ContainerInline nested) foreach (var part in Flatten(nested, media, style, url)) yield return part;
        }
    }
    private static IEnumerable<UpdateNoteInline> Merge(IEnumerable<UpdateNoteInline> source)
    {
        UpdateNoteInline? previous = null;
        foreach (var inline in source)
        {
            if (previous != null && previous.Kind == inline.Kind && previous.Url == inline.Url) previous = previous with { Text = previous.Text + inline.Text };
            else { if (previous != null) yield return previous; previous = inline; }
        }
        if (previous != null) yield return previous;
    }
    public static IReadOnlyList<UpdateNoteInline> ParseInlines(string text) => Merge(Flatten((Markdown.Parse(text, Pipeline).FirstOrDefault() as LeafBlock)?.Inline)).ToArray();
}
