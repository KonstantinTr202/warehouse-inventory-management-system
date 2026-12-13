using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public class LineItem
{
    public LineItem(ProductRow product, decimal quantity)
    {
        Product = product;
        Quantity = quantity;
    }

    public ProductRow Product { get; }

    public decimal Quantity { get; }

    public string Name => Product.Name;

    public string QuantityText => $"{Quantity:0.###} {Product.Unit}";
}

public class ProductChoice
{
    public ProductChoice(ProductRow row)
    {
        Row = row;
    }

    public ProductRow Row { get; }

    public override string ToString()
    {
        return $"{Row.Sku}  {Row.Name}";
    }
}

public class MovementEditViewModel : ObservableObject
{
    private readonly Guid? _presetProduct;
    private string _quantityText = string.Empty;
    private string _comment = string.Empty;
    private string _error = string.Empty;
    private Counterparty? _counterparty;
    private ProductChoice? _product;

    public MovementEditViewModel(MovementType type, Guid? presetProduct)
    {
        Type = type;
        _presetProduct = presetProduct;
        AddLineCommand = new RelayCommand(_ => AddLine());
        RemoveLineCommand = new RelayCommand(x => RemoveLine(x as LineItem));
        SaveCommand = new AsyncCommand(_ => SaveAsync());
    }

    public event Action<bool>? RequestClose;

    public MovementType Type { get; }

    public string Header => Type == MovementType.Receipt ? "Приход товара" : "Отгрузка товара";

    public string CounterpartyLabel => Type == MovementType.Receipt ? "Поставщик" : "Получатель";

    public string SaveText => Type == MovementType.Receipt ? "Провести приход" : "Провести отгрузку";

    public ObservableCollection<Counterparty> Counterparties { get; } = [];

    public ObservableCollection<ProductChoice> Products { get; } = [];

    public ObservableCollection<LineItem> Lines { get; } = [];

    public ICommand AddLineCommand { get; }

    public ICommand RemoveLineCommand { get; }

    public ICommand SaveCommand { get; }

    public Counterparty? Counterparty
    {
        get => _counterparty;
        set => Set(ref _counterparty, value);
    }

    public ProductChoice? Product
    {
        get => _product;
        set
        {
            Set(ref _product, value);
            Raise(nameof(AvailableText));
        }
    }

    public string QuantityText
    {
        get => _quantityText;
        set => Set(ref _quantityText, value);
    }

    public string Comment
    {
        get => _comment;
        set => Set(ref _comment, value);
    }

    public string AvailableText => _product is null
        ? string.Empty
        : $"На складе {_product.Row.Quantity:0.###} {_product.Row.Unit}, ячейка {(_product.Row.CellCode.Length == 0 ? "не задана" : _product.Row.CellCode)}";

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
        var kind = Type == MovementType.Receipt ? CounterpartyKind.Supplier : CounterpartyKind.Customer;
        foreach (var item in await AppServices.Counterparties.GetAllAsync(kind))
        {
            Counterparties.Add(item);
        }

        foreach (var row in await AppServices.Catalog.GetProductsAsync())
        {
            Products.Add(new ProductChoice(row));
        }

        Counterparty = Counterparties.FirstOrDefault();
        Product = Products.FirstOrDefault(x => x.Row.Id == _presetProduct) ?? Products.FirstOrDefault();
    }

    private void AddLine()
    {
        Error = string.Empty;
        if (_product is null)
        {
            Error = "Выберите товар";
            return;
        }

        if (Type == MovementType.Receipt && _product.Row.CellId is null)
        {
            // То же правило проверяет MovementService: товар без ячейки не попадёт на карту склада
            Error = "Товару не назначена ячейка хранения. Назначьте ячейку в карточке товара";
            return;
        }

        if (!decimal.TryParse(QuantityText.Replace('.', ','), NumberStyles.Number, new CultureInfo("ru-RU"), out var quantity) || quantity <= 0)
        {
            Error = "Введите количество больше нуля";
            return;
        }

        Lines.Add(new LineItem(_product.Row, quantity));
        QuantityText = string.Empty;
    }

    private void RemoveLine(LineItem? line)
    {
        if (line is not null)
        {
            Lines.Remove(line);
        }
    }

    private async Task SaveAsync()
    {
        Error = string.Empty;
        if (Lines.Count == 0 && !string.IsNullOrWhiteSpace(QuantityText))
        {
            AddLine();
            if (HasError)
            {
                return;
            }
        }

        var request = new MovementRequest(
            Type,
            Counterparty?.Id,
            AppServices.CurrentUser?.Id,
            Comment,
            Lines.Select(x => new MovementLineRequest(x.Product.Id, x.Quantity)).ToList());

        var result = await AppServices.Movements.RegisterAsync(request);
        if (!result.Success)
        {
            Error = result.Message;
            return;
        }

        RequestClose?.Invoke(true);
    }
}
