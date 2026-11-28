using System.Text.RegularExpressions;
using PersonalWorkAssistant.Application.AI.Summaries;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PersonalWorkAssistant.Infrastructure.Export;

/// <summary>Renders the subset of Markdown the reports use (headings, bullets, paragraphs, bold/italic) to a PDF.</summary>
public partial class MarkdownPdfExporter : IPdfExporter
{
    static MarkdownPdfExporter() => QuestPDF.Settings.License = LicenseType.Community; // personal, non-commercial use

    [GeneratedRegex(@"(\*\*[^*]+\*\*|_[^_]+_)")]
    private static partial Regex Inline();

    public byte[] RenderMarkdown(string title, string markdown)
    {
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(42);
            page.DefaultTextStyle(t => t.FontSize(10.5f).FontColor("#0f1b2d").LineHeight(1.35f));

            page.Header().PaddingBottom(10).Text(title).FontSize(9).FontColor("#667085");
            page.Footer().AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8.5f).FontColor("#667085"));
                t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages();
            });

            page.Content().Column(col =>
            {
                col.Spacing(3);
                foreach (var raw in markdown.Replace("\r", "").Split('\n'))
                {
                    var line = raw.TrimEnd();
                    if (line.Length == 0) { col.Item().Height(4); continue; }

                    if (line.StartsWith("# ")) col.Item().PaddingBottom(6).Text(line[2..]).FontSize(20).Bold().FontColor("#0f766e");
                    else if (line.StartsWith("## ")) col.Item().PaddingTop(10).PaddingBottom(2).Text(line[3..]).FontSize(13.5f).Bold();
                    else if (line.StartsWith("### ")) col.Item().PaddingTop(6).Text(line[4..]).FontSize(11.5f).Bold();
                    else if (Regex.IsMatch(line, @"^\s*[-*•]\s+"))
                    {
                        var text = Regex.Replace(line, @"^\s*[-*•]\s+", "");
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(14).Text("•");
                            row.RelativeItem().Text(t => Spans(t, text));
                        });
                    }
                    else col.Item().Text(t => Spans(t, line));
                }
            });
        })).GeneratePdf();
    }

    private static void Spans(TextDescriptor t, string text)
    {
        foreach (var part in Inline().Split(text))
        {
            if (part.Length == 0) continue;
            if (part.StartsWith("**") && part.EndsWith("**") && part.Length > 4) t.Span(part[2..^2]).Bold();
            else if (part.StartsWith('_') && part.EndsWith('_') && part.Length > 2) t.Span(part[1..^1]).Italic();
            else t.Span(part);
        }
    }
}
