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
