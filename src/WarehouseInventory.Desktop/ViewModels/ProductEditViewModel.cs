using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public class CellChoice
{
    public CellChoice(Guid? id, string title)
    {
        Id = id;
        Title = title;
    }

    public Guid? Id { get; }

    public string Title { get; }

    public override string ToString()
    {
        return Title;
    }
}

public class ProductEditViewModel : ObservableObject
{
    private readonly Guid _id;
    private string _sku = string.Empty;
    private string _name = string.Empty;
    private string _unit = "шт";
    private string _minText = "0";
    private string _barcode = string.Empty;
    private string _newCategory = string.Empty;
    private string _error = string.Empty;
    private Category? _category;
    private CellChoice? _cell;

    public ProductEditViewModel(ProductRow? row)
    {
        _id = row?.Id ?? Guid.NewGuid();
        IsNew = row is null;
        if (row is not null)
        {
            _sku = row.Sku;
            _name = row.Name;
            _unit = row.Unit;
            _minText = row.MinQuantity.ToString("0.###", CultureInfo.CurrentCulture);
            _barcode = row.Barcode;
        }

        Row = row;
        SaveCommand = new AsyncCommand(_ => SaveAsync());
    }

    public event Action<bool>? RequestClose;

    public ProductRow? Row { get; }

    public bool IsNew { get; }

    public string Header => IsNew ? "Новый товар" : "Изменение товара";

    public ObservableCollection<Category> Categories { get; } = [];

    public ObservableCollection<CellChoice> Cells { get; } = [];

    public ICommand SaveCommand { get; }

    public string Sku
    {
        get => _sku;
        set => Set(ref _sku, value);
    }

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public string Unit
    {
        get => _unit;
        set => Set(ref _unit, value);
    }

    public string MinText
    {
        get => _minText;
        set => Set(ref _minText, value);
    }

    public string Barcode
    {
        get => _barcode;
        set => Set(ref _barcode, value);
    }

    public string NewCategory
    {
        get => _newCategory;
        set => Set(ref _newCategory, value);
    }

    public Category? Category
    {
        get => _category;
        set => Set(ref _category, value);
    }

    public CellChoice? Cell
    {
        get => _cell;
        set => Set(ref _cell, value);
    }

    public string Error
    {
        get => _error;
        private set
        {
            Set(ref _error, value);
            Raise(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    public async Task LoadAsync()
    {
        foreach (var category in await AppServices.Catalog.GetCategoriesAsync())
        {
            Categories.Add(category);
        }

        Cells.Add(new CellChoice(null, "Без ячейки"));
        foreach (var cell in await AppServices.Warehouses.GetFreeCellsAsync(Row?.CellId))
        {
            Cells.Add(new CellChoice(cell.Id, $"{cell.Warehouse?.Name} · {cell.Code}"));
        }

        Category = Categories.FirstOrDefault(x => x.Id == Row?.CategoryId) ?? Categories.FirstOrDefault();
        Cell = Cells.FirstOrDefault(x => x.Id == Row?.CellId) ?? Cells.First();
    }

    private async Task SaveAsync()
    {
        Error = string.Empty;
        if (!decimal.TryParse(MinText.Replace('.', ','), NumberStyles.Number, new CultureInfo("ru-RU"), out var min))
        {
            Error = "Минимальный остаток должен быть числом";
            return;
        }

        var categoryId = Category?.Id ?? Guid.Empty;
        if (!string.IsNullOrWhiteSpace(NewCategory))
        {
            var created = await AppServices.Catalog.SaveCategoryAsync(NewCategory);
            if (!created.Success)
            {
                Error = created.Message;
                return;
            }

            var all = await AppServices.Catalog.GetCategoriesAsync();
            categoryId = all.First(x => x.Name == NewCategory.Trim()).Id;
        }

        var product = new Product
        {
            Id = _id,
            Sku = Sku,
            Name = Name,
            CategoryId = categoryId,
            Unit = string.IsNullOrWhiteSpace(Unit) ? "шт" : Unit.Trim(),
            MinQuantity = min,
            CellId = Cell?.Id,
            Barcode = Barcode ?? string.Empty
        };

        var result = await AppServices.Catalog.SaveProductAsync(product);
        if (!result.Success)
        {
            Error = result.Message;
            return;
        }

        RequestClose?.Invoke(true);
    }
}
