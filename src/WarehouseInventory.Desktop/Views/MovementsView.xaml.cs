using System.Windows.Controls;
using System.Windows.Input;
using WarehouseInventory.Desktop.ViewModels;

namespace WarehouseInventory.Desktop.Views;

public partial class MovementsView : UserControl
{
    public MovementsView()
    {
        InitializeComponent();
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MovementsViewModel model && model.ViewCommand.CanExecute(model.Selected))
        {
            model.ViewCommand.Execute(model.Selected);
        }
    }
}
