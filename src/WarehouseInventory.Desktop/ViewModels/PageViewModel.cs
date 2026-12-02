using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }

    public abstract Task LoadAsync();
}
