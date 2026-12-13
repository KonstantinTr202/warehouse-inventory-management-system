using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

/// <summary>Управление складами и ячейками (только администратор).</summary>
public class WarehousesViewModel : PageViewModel
{
    private Warehouse? _warehouse;
    private CellItem? _cell;
    private string _name = string.Empty;
    private string _address = string.Empty;
    private string _cellCode = string.Empty;
    private string _capacityText = "100";
    private string _message = string.Empty;
    private bool _loading;

    public WarehousesViewModel()
    {
        NewWarehouseCommand = new RelayCommand(_ => NewWarehouse());
        SaveWarehouseCommand = new AsyncCommand(_ => SaveWarehouseAsync());
        DeleteWarehouseCommand = new AsyncCommand(_ => DeleteWarehouseAsync(), _ => _warehouse is not null);
        AddCellCommand = new AsyncCommand(_ => AddCellAsync(), _ => _warehouse is not null);
        UpdateCapacityCommand = new AsyncCommand(_ => UpdateCapacityAsync(), _ => _cell is not null);
        DeleteCellCommand = new AsyncCommand(_ => DeleteCellAsync(), _ => _cell is not null && _cell.Info.ProductId is null);
    }

    public override string Title => "Склады и ячейки";

    public ObservableCollection<Warehouse> Warehouses { get; } = [];

    public ObservableCollection<CellItem> Cells { get; } = [];

    public ICommand NewWarehouseCommand { get; }

    public ICommand SaveWarehouseCommand { get; }

    public ICommand DeleteWarehouseCommand { get; }

    public ICommand AddCellCommand { get; }

    public ICommand UpdateCapacityCommand { get; }

    public ICommand DeleteCellCommand { get; }

    public Warehouse? SelectedWarehouse
    {
        get => _warehouse;
        set
        {
            if (Set(ref _warehouse, value) && !_loading)
            {
                Name = value?.Name ?? string.Empty;
                Address = value?.Address ?? string.Empty;
                _ = ReloadCellsAsync();
            }
        }
    }

    public CellItem? SelectedCell
    {
        get => _cell;
        set
        {
            if (Set(ref _cell, value) && value is not null)
            {
                CellCode = value.Code;
                CapacityText = value.Info.Capacity.ToString("0.###", CultureInfo.CurrentCulture);
            }
        }
    }

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public string Address
    {
        get => _address;
        set => Set(ref _address, value);
    }

    public string CellCode
    {
        get => _cellCode;
        set => Set(ref _cellCode, value);
    }

    public string CapacityText
    {
        get => _capacityText;
        set => Set(ref _capacityText, value);
    }

    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    public string Summary { get; private set; } = string.Empty;

    public override async Task LoadAsync()
    {
        var current = _warehouse?.Id;
        var rows = await AppServices.Warehouses.GetWarehousesAsync();
        // Пока список пересобирается, ListBox сбрасывает выбор: не перезагружаем ячейки на каждое изменение
        _loading = true;
        try
        {
            Warehouses.Clear();
            foreach (var row in rows)
            {
                Warehouses.Add(row);
            }

            _warehouse = Warehouses.FirstOrDefault(x => x.Id == current) ?? Warehouses.FirstOrDefault();
            Raise(nameof(SelectedWarehouse));
            Name = _warehouse?.Name ?? string.Empty;
            Address = _warehouse?.Address ?? string.Empty;
        }
        finally
        {
            _loading = false;
        }

        await ReloadCellsAsync();
    }

    private async Task ReloadCellsAsync()
    {
        Cells.Clear();
        if (_warehouse is null)
        {
            Summary = "Склад не выбран";
            Raise(nameof(Summary));
            return;
        }

        var map = await AppServices.Warehouses.GetMapAsync(_warehouse.Id);
        foreach (var info in map)
        {
            Cells.Add(new CellItem(info));
        }

        Summary = $"{map.Count} ячеек, занято {map.Count(x => x.ProductId is not null)}";
        Raise(nameof(Summary));
    }

    private void NewWarehouse()
    {
        _warehouse = null;
        Raise(nameof(SelectedWarehouse));
        Name = string.Empty;
        Address = string.Empty;
        Cells.Clear();
        Message = "Введите название и адрес нового склада и нажмите «Сохранить склад»";
    }

    private async Task SaveWarehouseAsync()
    {
        var item = new Warehouse { Id = _warehouse?.Id ?? Guid.NewGuid(), Name = Name, Address = Address };
        var result = await AppServices.Warehouses.SaveWarehouseAsync(item);
        Message = result.Message;
        if (result.Success)
        {
            _warehouse = item;
            await LoadAsync();
        }
    }

    private async Task DeleteWarehouseAsync()
    {
        if (_warehouse is null || !Notifier.Confirm($"Удалить склад «{_warehouse.Name}»?"))
        {
            return;
        }

        var result = await AppServices.Warehouses.DeleteWarehouseAsync(_warehouse.Id);
        Message = result.Message;
        if (result.Success)
        {
            _warehouse = null;
            await LoadAsync();
        }
    }

    private async Task AddCellAsync()
    {
        if (_warehouse is null || !TryParseCapacity(out var capacity))
        {
            return;
        }

        var result = await AppServices.Warehouses.AddCellAsync(_warehouse.Id, CellCode, capacity);
        Message = result.Message;
        if (result.Success)
        {
            await ReloadCellsAsync();
        }
    }

    private async Task UpdateCapacityAsync()
    {
        if (_cell is null || !TryParseCapacity(out var capacity))
        {
            return;
        }

        var result = await AppServices.Warehouses.UpdateCellCapacityAsync(_cell.Info.Id, capacity);
        Message = result.Message;
        if (result.Success)
        {
            await ReloadCellsAsync();
        }
    }

    private async Task DeleteCellAsync()
    {
        if (_cell is null || !Notifier.Confirm($"Удалить ячейку {_cell.Code}?"))
        {
            return;
        }

        var result = await AppServices.Warehouses.DeleteCellAsync(_cell.Info.Id);
        Message = result.Message;
        if (result.Success)
        {
            await ReloadCellsAsync();
        }
    }

    private bool TryParseCapacity(out decimal capacity)
    {
        var text = CapacityText.Trim().Replace(',', '.');
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out capacity) && capacity > 0)
        {
            return true;
        }

        Message = "Вместимость должна быть числом больше нуля";
        return false;
    }
}
