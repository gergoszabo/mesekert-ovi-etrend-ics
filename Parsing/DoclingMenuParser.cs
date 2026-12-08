using DoclingDotNet.Pipeline;

namespace OviEtrend.Parsing;

/// <summary>Converts a menu PDF with DoclingDotNet and reconstructs the day grid.</summary>
public sealed class DoclingMenuParser : IMenuParser
{
    private readonly DocumentConversionRunner _runner = new();

    public async Task<MenuDocument> ParseAsync(string pdfPath, CancellationToken cancellationToken)
    {
        var result = await _runner.ExecuteAsync(
            new PdfConversionRequest { FilePath = pdfPath },
            cancellationToken);

        var pages = result.Pages
            .Select(page => page.TextlineCells
                .Where(cell => !string.IsNullOrWhiteSpace(cell.Text))
                .Select(cell => new MenuParser.Cell(
                    cell.Text.Trim(),
                    cell.Rect.RX0,
                    cell.Rect.RX1,
                    cell.Rect.RY0))
                .ToList())
            .ToList();

        return MenuParser.Parse(pages);
    }
}

public interface IMenuParser
{
    Task<MenuDocument> ParseAsync(string pdfPath, CancellationToken cancellationToken);
}