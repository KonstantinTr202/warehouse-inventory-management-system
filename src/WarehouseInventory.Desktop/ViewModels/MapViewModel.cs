using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.Views;

namespace WarehouseInventory.Desktop.ViewModels;

public class CellItem
{
    public CellItem(CellInfo info)
    {
        Info = info;
        var ratio = info.Capacity > 0 ? Math.Min(1.0, (double)(info.Quantity / info.Capacity)) : 0;
        FillPart = new GridLength(Math.Max(ratio, 0.0001), GridUnitType.Star);
        EmptyPart = new GridLength(Math.Max(1 - ratio, 0.0001), GridUnitType.Star);
    }

    public CellInfo Info { get; }

    public string Code => Info.Code;

    public StockStatus Status => Info.Status;

    public GridLength FillPart { get; }

    public GridLength EmptyPart { get; }

    public string QuantityText => Info.ProductId is null ? "—" : Info.Quantity.ToString("0.###");

    public string ProductName => Info.ProductId is null ? "Ячейка свободна" : Info.ProductName;

    public string FillText => Info.ProductId is null
        ? $"вместимость {Info.Capacity:0.###}"
        : $"{Info.Quantity:0.###} из {Info.Capacity:0.###} {Info.Unit}";

    public double Percent => Info.Capacity > 0 ? (double)(Info.Quantity / Info.Capacity) * 100 : 0;
}

public class JournalItem
{
    public JournalItem(JournalRow row)
    {
        Row = row;
    }

    public JournalRow Row { get; }

    public string Time => Row.CreatedAt.ToLocalTime().ToString("dd.MM HH:mm");

    public string Sign => Row.Type == MovementType.Receipt ? "+" : "−";

    public bool IsReceipt => Row.Type == MovementType.Receipt;

    public string Summary => Row.Summary;

    /// <summary>Количество по единицам измерения: разные единицы не складываются.</summary>
    public string Total => Row.TotalText;

    public string Number => Row.Number;

    public string CounterpartyName => Row.CounterpartyName;

    public string TypeName => Row.IsCancelled
        ? "Отменён"
        : (Row.IsInventory ? "Инв. " : string.Empty) + (Row.Type == MovementType.Receipt ? "Приход" : "Расход");

    public string UserName => Row.UserName;
}

public class MapViewModel : PageViewModel
{
    private Warehouse? _warehouse;
    private CellItem? _selected;

    public MapViewModel()
    {
        ReceiptCommand = new AsyncCommand(_ => OpenAsync(MovementType.Receipt));
        ShipmentCommand = new AsyncCommand(_ => OpenAsync(MovementType.Shipment));
    }

    public override string Title => "Карта склада";

    public ObservableCollection<Warehouse> Warehouses { get; } = [];

    public ObservableCollection<CellItem> Cells { get; } = [];

    public ObservableCollection<JournalItem> Journal { get; } = [];

    public ICommand ReceiptCommand { get; }

    public ICommand ShipmentCommand { get; }

    public Warehouse? SelectedWarehouse
    {
        get => _warehouse;
        set
        {
            if (Set(ref _warehouse, value) && value is not null)
            {
                _ = ReloadCellsAsync();
            }
        }
    }

    public CellItem? SelectedCell
    {
        get => _selected;
        set
        {
            Set(ref _selected, value);
            Raise(nameof(HasSelection));
            Raise(nameof(CanMove));
        }
    }

    public bool HasSelection => _selected is not null;

    public bool CanMove => _selected?.Info.ProductId is not null;

    public string Summary { get; private set; } = string.Empty;

    public override async Task LoadAsync()
    {
        var warehouses = await AppServices.Warehouses.GetWarehousesAsync();
        var current = _warehouse?.Id;
        Warehouses.Clear();
        foreach (var item in warehouses)
        {
            Warehouses.Add(item);
        }

        _warehouse = Warehouses.FirstOrDefault(x => x.Id == current) ?? Warehouses.FirstOrDefault();
        Raise(nameof(SelectedWarehouse));
        await ReloadCellsAsync();
    }

    private async Task ReloadCellsAsync()
    {
        if (_warehouse is null)
        {
            return;
        }

        var selectedCode = _selected?.Code;
        var map = await AppServices.Warehouses.GetMapAsync(_warehouse.Id);
        Cells.Clear();
        foreach (var info in map)
        {
            Cells.Add(new CellItem(info));
        }

        SelectedCell = Cells.FirstOrDefault(x => x.Code == selectedCode)
            ?? Cells.FirstOrDefault(x => x.Info.ProductId is not null);

        var busy = map.Count(x => x.ProductId is not null);
        var low = map.Count(x => x.Status is StockStatus.Low or StockStatus.Critical or StockStatus.Empty && x.ProductId is not null);
        Summary = $"{map.Count} ячеек, занято {busy}, ниже минимума {low}";
        Raise(nameof(Summary));

        var journal = await AppServices.Movements.GetJournalAsync(null, 8);
        Journal.Clear();
        foreach (var row in journal)
        {
            Journal.Add(new JournalItem(row));
        }
    }

    private async Task OpenAsync(MovementType type)
    {
        var owner = Application.Current.MainWindow;
        var done = await Dialogs.ShowMovementAsync(owner, type, _selected?.Info.ProductId);
        if (done)
        {
            await ReloadCellsAsync();
        }
    }
}
