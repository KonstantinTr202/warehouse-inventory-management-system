using System.Windows;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.ViewModels;
using WarehouseInventory.Desktop.Views;

namespace WarehouseInventory.Desktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            await AppServices.InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Не удалось подключиться к базе данных PostgreSQL.\n" + ex.Message,
                "Складской учёт",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        ShowLogin();
    }

    private void ShowLogin()
    {
        var login = new LoginWindow();
        MainWindow = login;
        if (login.ShowDialog() == true && AppServices.CurrentUser is not null)
        {
            ShowMain();
        }
        else
        {
            Shutdown();
        }
    }

    private async void ShowMain()
    {
        var model = new MainViewModel(AppServices.CurrentUser!);
        var window = new MainWindow { DataContext = model };
        MainWindow = window;
        model.LogoutRequested += () =>
        {
            AppServices.CurrentUser = null;
            window.Close();
            ShowLogin();
        };
        window.Show();
        await model.StartAsync();
    }
}
