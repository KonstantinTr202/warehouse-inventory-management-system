using System.Globalization;
using System.Text;

namespace WarehouseInventory.Data.Services;

public static class CsvWriter
{
    public const char Separator = ';';

    public static string Escape(string? value)
    {
        var text = value ?? string.Empty;

        // Защита от CSV-инъекции: Excel выполнит ячейку, начинающуюся с = + - @
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            text = "'" + text;
        }

        if (text.Contains(Separator) || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
        {
            text = "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        return text;
    }

    public static string Format(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Line(params string?[] fields) => string.Join(Separator, fields.Select(Escape));

    /// <summary>Столбцы оборотной ведомости — те же, что в окне «Отчёты».</summary>
    public static readonly string[] TurnoverHeader =
        ["Артикул", "Наименование", "Ед. изм.", "Начальный остаток", "Приход", "Расход", "Конечный остаток"];

    public static string TurnoverReport(IEnumerable<TurnoverRow> rows)
    {
        var text = new StringBuilder();
        text.Append(Line(TurnoverHeader)).Append("\r\n");
        foreach (var row in rows)
        {
            // Числа не экранируем: отрицательное значение не должно получить префикс
            text.Append(Escape(row.Sku)).Append(Separator)
                .Append(Escape(row.Name)).Append(Separator)
                .Append(Escape(row.Unit)).Append(Separator)
                .Append(Format(row.Opening)).Append(Separator)
                .Append(Format(row.Receipts)).Append(Separator)
                .Append(Format(row.Shipments)).Append(Separator)
                .Append(Format(row.Balance))
                .Append("\r\n");
        }

        return text.ToString();
    }
}
