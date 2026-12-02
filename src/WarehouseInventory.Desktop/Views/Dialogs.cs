using System.Windows;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.ViewModels;

namespace WarehouseInventory.Desktop.Views;

public static class Dialogs
{
    public static async Task<bool> ShowMovementAsync(Window owner, MovementType type, Guid? presetProductId)
    {
        var model = new MovementEditViewModel(type, presetProductId);
        try
        {
            await model.LoadAsync();
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
            return false;
        }

        var window = new MovementDialog { Owner = owner, DataContext = model };
        model.RequestClose += ok => window.DialogResult = ok;
        return window.ShowDialog() == true;
    }

    public static async Task<bool> ShowProductAsync(Window owner, ProductRow? row)
    {
        var model = new ProductEditViewModel(row);
        try
        {
            await model.LoadAsync();
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
            return false;
        }

        var window = new ProductDialog { Owner = owner, DataContext = model };
        model.RequestClose += ok => window.DialogResult = ok;
        return window.ShowDialog() == true;
    }

    public static Task<bool> ShowCounterpartyAsync(Window owner, Counterparty? item)
    {
        var model = new CounterpartyEditViewModel(item);
        var window = new CounterpartyDialog { Owner = owner, DataContext = model };
        model.RequestClose += ok => window.DialogResult = ok;
        return Task.FromResult(window.ShowDialog() == true);
    }
}
