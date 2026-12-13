using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Desktop.ViewModels;

/// <summary>Карточка проведённого складского документа (только просмотр).</summary>
public class DocumentViewModel
{
    public DocumentViewModel(DocumentDetails document)
    {
        Document = document;
        Lines = document.Lines.Select(x => new DocumentLineItem(x)).ToList();
        Totals = string.Join("; ", document.Lines
            .GroupBy(x => x.Unit)
            .OrderBy(x => x.Key)
            .Select(g => $"{g.Sum(x => x.Quantity):0.###} {g.Key}"));
    }

    public DocumentDetails Document { get; }

    public string Header => $"{TypeName} № {Document.Number}" + (Document.CancelledAt is null ? string.Empty : " (отменён)");

    public string TypeName => (Document.IsInventory ? "Инвентаризация: " : string.Empty)
        + (Document.Type == MovementType.Receipt ? "приходный документ" : "расходный документ");

    public string Status => Document.CancelledAt is { } at
        ? $"Отменён {at.ToLocalTime():dd.MM.yyyy HH:mm}" + (string.IsNullOrEmpty(Document.CancelReason) ? string.Empty : $": {Document.CancelReason}")
        : "Проведён";

    public string Date => Document.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

    public string UserName => string.IsNullOrEmpty(Document.UserName) ? "не указан" : Document.UserName;

    public string CounterpartyLabel => Document.Type == MovementType.Receipt ? "Поставщик" : "Получатель";

    public string CounterpartyName => string.IsNullOrEmpty(Document.CounterpartyName) ? "не указан" : Document.CounterpartyName;

    public string Comment => string.IsNullOrEmpty(Document.Comment) ? "—" : Document.Comment;

    public IReadOnlyList<DocumentLineItem> Lines { get; }

    public string LineCount => $"Позиций: {Lines.Count}";

    public string Totals { get; }
}

public class DocumentLineItem
{
    public DocumentLineItem(DocumentLineRow row)
    {
        Row = row;
    }

    public DocumentLineRow Row { get; }

    public string Sku => Row.Sku;

    public string Name => Row.Name;

    public string Unit => Row.Unit;

    public string Quantity => Row.Quantity.ToString("0.###");
}
