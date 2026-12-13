using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.Views;

namespace WarehouseInventory.Desktop.ViewModels;

public class MovementsViewModel : PageViewModel
{
    private MovementType? _filter;
    private JournalItem? _selected;

    public MovementsViewModel(bool isAdmin)
    {
        IsAdmin = isAdmin;
        CancelCommand = new AsyncCommand(_ => CancelAsync(), _ => isAdmin && _selected is not null && !_selected.Row.IsCancelled);
        ReceiptCommand = new AsyncCommand(_ => OpenAsync(MovementType.Receipt));
        ShipmentCommand = new AsyncCommand(_ => OpenAsync(MovementType.Shipment));
        ViewCommand = new AsyncCommand(x => ViewAsync(x as JournalItem ?? _selected), x => (x as JournalItem ?? _selected) is not null);
    }

    public override string Title => "Движения";

    public ObservableCollection<JournalItem> Items { get; } = [];

    public ICommand ReceiptCommand { get; }

    public ICommand ShipmentCommand { get; }

    public bool IsAdmin { get; }

    /// <summary>Отмена проведения выбранного документа (администратор).</summary>
    public ICommand CancelCommand { get; }

    /// <summary>Открывает проведённый документ со всеми позициями.</summary>
    public ICommand ViewCommand { get; }

    public JournalItem? Selected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }

    public bool FilterAll
    {
        get => _filter is null;
        set => SetFilter(null, value);
    }

    public bool FilterReceipt
    {
        get => _filter == MovementType.Receipt;
        set => SetFilter(MovementType.Receipt, value);
    }

    public bool FilterShipment
    {
        get => _filter == MovementType.Shipment;
        set => SetFilter(MovementType.Shipment, value);
    }

    public string Count { get; private set; } = string.Empty;

    public override async Task LoadAsync()
    {
        var rows = await AppServices.Movements.GetJournalAsync(_filter, 200);
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(new JournalItem(row));
        }

        Count = $"{rows.Count} документов";
        Raise(nameof(Count));
    }

    private async void SetFilter(MovementType? type, bool value)
    {
        if (!value)
        {
            return;
        }

        _filter = type;
        Raise(nameof(FilterAll));
        Raise(nameof(FilterReceipt));
        Raise(nameof(FilterShipment));
        try
        {
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
        }
    }

    private async Task CancelAsync()
    {
        if (_selected is null)
        {
            return;
        }

        var reason = Dialogs.AskText(Application.Current.MainWindow, $"Отмена документа {_selected.Number}", "Причина отмены", string.Empty);
        if (reason is null)
        {
            return;
        }

        var result = await AppServices.Movements.CancelAsync(_selected.Row.Id, AppServices.CurrentUser?.Id, reason);
        if (!result.Success)
        {
            Notifier.ShowError(new InvalidOperationException(result.Message));
            return;
        }

        await LoadAsync();
    }

    private static async Task ViewAsync(JournalItem? item)
    {
        if (item is null)
        {
            return;
        }

        await Dialogs.ShowDocumentAsync(Application.Current.MainWindow, item.Row.Id);
    }

    private async Task OpenAsync(MovementType type)
    {
        if (await Dialogs.ShowMovementAsync(Application.Current.MainWindow, type, null))
        {
            await LoadAsync();
        }
    }
}
