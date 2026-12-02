using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.Views;

namespace WarehouseInventory.Desktop.ViewModels;

public class CounterpartiesViewModel : PageViewModel
{
    private Counterparty? _selected;

    public CounterpartiesViewModel(bool isAdmin)
    {
        IsAdmin = isAdmin;
        AddCommand = new AsyncCommand(_ => EditAsync(null));
        EditCommand = new AsyncCommand(_ => EditAsync(_selected), _ => _selected is not null);
        DeleteCommand = new AsyncCommand(_ => DeleteAsync(), _ => _selected is not null);
    }

    public override string Title => "Контрагенты";

    public bool IsAdmin { get; }

    public ObservableCollection<Counterparty> Items { get; } = [];

    public ICommand AddCommand { get; }

    public ICommand EditCommand { get; }

    public ICommand DeleteCommand { get; }

    public Counterparty? Selected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }

    public string Count { get; private set; } = string.Empty;

    public override async Task LoadAsync()
    {
        var id = _selected?.Id;
        var rows = await AppServices.Counterparties.GetAllAsync();
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(row);
        }

        Selected = Items.FirstOrDefault(x => x.Id == id);
        Count = $"{rows.Count} записей";
        Raise(nameof(Count));
    }

    private async Task EditAsync(Counterparty? item)
    {
        if (await Dialogs.ShowCounterpartyAsync(Application.Current.MainWindow, item))
        {
            await LoadAsync();
        }
    }

    private async Task DeleteAsync()
    {
        if (_selected is null || !Notifier.Confirm($"Удалить контрагента «{_selected.Name}»?"))
        {
            return;
        }

        await AppServices.Counterparties.DeleteAsync(_selected.Id);
        await LoadAsync();
    }
}
