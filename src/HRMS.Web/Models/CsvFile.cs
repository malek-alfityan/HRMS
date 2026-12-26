using System.Globalization;
using System.Text;

namespace HRMS.Web.Models;

/// <param name="Value">Text, a number or a date. Null leaves the cell empty.</param>
public sealed record CsvColumn<T>(string Title, Func<T, object?> Value);

/// <summary>Writes a table as a CSV file that Excel opens.</summary>
public static class CsvFile
{
    public const string ContentType = "text/csv";

    // Excel reads a cell that starts with one of these as a formula.
    private const string FormulaStarts = "=+-@\t\r";

    public static byte[] Create<T>(IEnumerable<T> rows, IReadOnlyList<CsvColumn<T>> columns)
    {
        var text = new StringBuilder();
        AppendLine(columns.Select(column => (object?)column.Title));
        foreach (var row in rows)
        {
            AppendLine(columns.Select(column => column.Value(row)));
        }

        // Without the mark at the start, Excel shows Arabic letters as signs.
        return [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.ToString())];

        void AppendLine(IEnumerable<object?> cells) => text.AppendJoin(',', cells.Select(Cell)).Append("\r\n");
    }

    private static string Cell(object? value) => value switch
    {
        null => "",
        string text => Quoted(IsFormula(text) ? $"'{text}" : text),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new ArgumentException($"A cell cannot hold {value.GetType().Name}.", nameof(value)),
    };

    private static bool IsFormula(string text) => text.Length > 0 && FormulaStarts.Contains(text[0]);

    private static string Quoted(string text) =>
        text.AsSpan().ContainsAny("\",\r\n") ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
}
