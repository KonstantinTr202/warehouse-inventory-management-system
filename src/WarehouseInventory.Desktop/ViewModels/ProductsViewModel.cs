using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.Views;

namespace WarehouseInventory.Desktop.ViewModels;

public class ProductsViewModel : PageViewModel
{
    private string _search = string.Empty;
    private ProductRow? _selected;

    public ProductsViewModel(bool isAdmin)
    {
        IsAdmin = isAdmin;
        AddCommand = new AsyncCommand(_ => EditAsync(null));
        EditCommand = new AsyncCommand(_ => EditAsync(_selected), _ => _selected is not null);
        DeleteCommand = new AsyncCommand(_ => DeleteAsync(), _ => _selected is not null);
        InventoryCommand = new AsyncCommand(_ => InventoryAsync(), _ => _selected is not null);
        ReserveCommand = new AsyncCommand(_ => ReserveAsync(true), _ => _selected is not null);
        ReleaseCommand = new AsyncCommand(_ => ReserveAsync(false), _ => _selected is not null && _selected.Reserved > 0);
    }

    /// <summary>Инвентаризация выбранного товара: ввод фактического количества.</summary>
    public ICommand InventoryCommand { get; }

    public ICommand ReserveCommand { get; }

    public ICommand ReleaseCommand { get; }

    public string ReservedText => _selected is null ? string.Empty : $"резерв {_selected.Reserved:0.###}, доступно {_selected.Available:0.###} {_selected.Unit}";

    private async Task InventoryAsync()
    {
        if (_selected is null)
        {
            return;
        }

        var actual = Dialogs.AskQuantity(Application.Current.MainWindow, $"Инвентаризация: {_selected.Name}",
            $"Фактическое количество (по учёту {_selected.Quantity:0.###} {_selected.Unit})");
        if (actual is null)
        {
            return;
        }

        var result = await AppServices.Movements.RegisterInventoryAsync(_selected.Id, actual.Value, AppServices.CurrentUser?.Id, null);
        Notifier.Info(result.Message);
        await LoadAsync();
    }

    private async Task ReserveAsync(bool reserve)
    {
        if (_selected is null)
        {
            return;
        }

        var quantity = Dialogs.AskQuantity(Application.Current.MainWindow,
            reserve ? $"Резерв: {_selected.Name}" : $"Снять резерв: {_selected.Name}", $"Количество, {_selected.Unit}");
        if (quantity is null)
        {
            return;
        }

        var result = reserve
            ? await AppServices.Movements.ReserveAsync(_selected.Id, quantity.Value)
            : await AppServices.Movements.ReleaseReservationAsync(_selected.Id, quantity.Value);
        Notifier.Info(result.Message);
        await LoadAsync();
    }

    public override string Title => "Товары";

    public bool IsAdmin { get; }

    public ObservableCollection<ProductRow> Items { get; } = [];

    public ICommand AddCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand DeleteCommand { get; }

    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value))
            {
                _ = LoadAsync();
            }
        }
    }

    public ProductRow? Selected
    {
        get => _selected;
        set
        {
            Set(ref _selected, value);
            Raise(nameof(HasSelection));
            Raise(nameof(StatusText));
            Raise(nameof(QuantityText));
            Raise(nameof(ReservedText));
        }
    }

    public bool HasSelection => _selected is not null;

    public string StatusText => _selected is null ? string.Empty : StockRules.GetStatusName(_selected.Status);

    public string QuantityText => _selected is null ? string.Empty : $"{_selected.Quantity:0.###} {_selected.Unit}";

    public string Count { get; private set; } = string.Empty;

    public override async Task LoadAsync()
    {
        var selectedId = _selected?.Id;
        var rows = await AppServices.Catalog.GetProductsAsync(_search);
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(row);
        }

        Selected = Items.FirstOrDefault(x => x.Id == selectedId) ?? Items.FirstOrDefault();
        Count = $"{rows.Count} позиций";
        Raise(nameof(Count));
    }

    private async Task EditAsync(ProductRow? row)
    {
        if (await Dialogs.ShowProductAsync(Application.Current.MainWindow, row))
        {
            await LoadAsync();
        }
    }

    private async Task DeleteAsync()
    {
        if (_selected is null || !Notifier.Confirm($"Удалить товар «{_selected.Name}»?"))
        {
            return;
        }

        var result = await AppServices.Catalog.DeleteProductAsync(_selected.Id);
        if (!result.Success)
        {
            MessageBox.Show(result.Message, "Складской учёт", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await LoadAsync();
    }
}
