using WarehouseInventory.Data.Entities;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public class LoginViewModel : ObservableObject
{
    private string _login = string.Empty;
    private string _error = string.Empty;

    public string Login
    {
        get => _login;
        set => Set(ref _login, value);
    }

    public string Error
    {
        get => _error;
        set
        {
            Set(ref _error, value);
            Raise(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    public async Task<User?> TryLoginAsync(string password)
    {
        Error = string.Empty;
        if (string.IsNullOrWhiteSpace(Login) || string.IsNullOrEmpty(password))
        {
            Error = "Введите логин и пароль";
            return null;
        }

        var user = await AppServices.Auth.LoginAsync(Login, password);
        if (user is null)
        {
            Error = "Неверный логин или пароль";
            return null;
        }

        AppServices.CurrentUser = user;
        return user;
    }
}
