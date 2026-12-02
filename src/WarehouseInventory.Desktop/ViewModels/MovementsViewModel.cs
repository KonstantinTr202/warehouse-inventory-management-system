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

    public MovementsViewModel()
    {
        ReceiptCommand = new AsyncCommand(_ => OpenAsync(MovementType.Receipt));
        ShipmentCommand = new AsyncCommand(_ => OpenAsync(MovementType.Shipment));
    }

    public override string Title => "Движения";

    public ObservableCollection<JournalItem> Items { get; } = [];

    public ICommand ReceiptCommand { get; }

    public ICommand ShipmentCommand { get; }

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

    private async Task OpenAsync(MovementType type)
    {
        if (await Dialogs.ShowMovementAsync(Application.Current.MainWindow, type, null))
        {
            await LoadAsync();
        }
    }
}
