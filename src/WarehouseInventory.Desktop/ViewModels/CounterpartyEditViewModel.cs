using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public class KindChoice
{
    public KindChoice(CounterpartyKind kind, string title)
    {
        Kind = kind;
        Title = title;
    }

    public CounterpartyKind Kind { get; }

    public string Title { get; }

    public override string ToString()
    {
        return Title;
    }
}

public class CounterpartyEditViewModel : ObservableObject
{
    private readonly Guid _id;
    private string _name = string.Empty;
    private string _phone = string.Empty;
    private string _error = string.Empty;
    private KindChoice _kind;

    public CounterpartyEditViewModel(Counterparty? item)
    {
        _id = item?.Id ?? Guid.NewGuid();
        IsNew = item is null;
        Kinds =
        [
            new KindChoice(CounterpartyKind.Supplier, "Поставщик"),
            new KindChoice(CounterpartyKind.Customer, "Получатель")
        ];
        _kind = Kinds.First(x => x.Kind == (item?.Kind ?? CounterpartyKind.Supplier));
        _name = item?.Name ?? string.Empty;
        _phone = item?.Phone ?? string.Empty;
        SaveCommand = new AsyncCommand(_ => SaveAsync());
    }

    public event Action<bool>? RequestClose;

    public bool IsNew { get; }

    public string Header => IsNew ? "Новый контрагент" : "Изменение контрагента";

    public List<KindChoice> Kinds { get; }

    public ICommand SaveCommand { get; }

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public string Phone
    {
        get => _phone;
        set => Set(ref _phone, value);
    }

    public KindChoice Kind
    {
        get => _kind;
        set => Set(ref _kind, value);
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

    private async Task SaveAsync()
    {
        var result = await AppServices.Counterparties.SaveAsync(new Counterparty
        {
            Id = _id,
            Name = Name,
            Phone = Phone ?? string.Empty,
            Kind = Kind.Kind
        });
        if (!result.Success)
        {
            Error = result.Message;
            return;
        }

        RequestClose?.Invoke(true);
    }
}
