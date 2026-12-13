using WarehouseInventory.Data.Services;

namespace WarehouseInventory.UnitTests;

public class CsvWriterTests
{
    [Theory]
    [InlineData("обычный", "обычный")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("строка1\nстрока2", "\"строка1\nстрока2\"")]
    [InlineData("=SUM(A1:A2)", "'=SUM(A1:A2)")]
    [InlineData("+7 900", "'+7 900")]
    [InlineData("-1", "'-1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData(null, "")]
    public void Escape_HandlesSpecialCharacters(string? input, string expected)
    {
        Assert.Equal(expected, CsvWriter.Escape(input));
    }

    [Fact]
    public void TurnoverReport_KeepsColumnsAndNumbers()
    {
        var rows = new[] { new TurnoverRow("A-1", "Кабель; 3м", "шт", 5.5m, 2m, 13.5m, 10m) };

        var csv = CsvWriter.TurnoverReport(rows);

        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal("Артикул;Наименование;Ед. изм.;Начальный остаток;Приход;Расход;Конечный остаток", lines[0]);
        Assert.Equal("A-1;\"Кабель; 3м\";шт;10;5.5;2;13.5", lines[1]);
    }

    [Fact]
    public void GroupByUnit_DoesNotMixUnits()
    {
        var rows = new[]
        {
            new TurnoverRow("A", "a", "шт", 1, 2, 0),
            new TurnoverRow("B", "b", "кг", 10, 20, 0),
            new TurnoverRow("C", "c", "шт", 3, 4, 0)
        };

        var totals = ReportService.GroupByUnit(rows);

        Assert.Equal(2, totals.Count);
        Assert.Equal(4, totals.Single(x => x.Unit == "шт").Receipts);
        Assert.Equal(20, totals.Single(x => x.Unit == "кг").Shipments);
    }
}
