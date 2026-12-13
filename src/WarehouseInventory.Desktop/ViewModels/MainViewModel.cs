using System.Windows.Input;
using System.Windows.Threading;
using WarehouseInventory.Data.Entities;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public class MainViewModel : ObservableObject
{
    private readonly Dictionary<string, PageViewModel> _pages;
    private readonly DispatcherTimer _timer;
    private string _key = string.Empty;
    private PageViewModel? _page;
    private string _clock = string.Empty;

    public MainViewModel(User user)
    {
        User = user;
        _pages = new Dictionary<string, PageViewModel>
        {
            ["map"] = new MapViewModel(),
            ["products"] = new ProductsViewModel(IsAdmin),
            ["movements"] = new MovementsViewModel(IsAdmin),
            ["partners"] = new CounterpartiesViewModel(IsAdmin),
            ["reports"] = new ReportsViewModel(),
            ["warehouses"] = new WarehousesViewModel()
        };

        LogoutCommand = new RelayCommand(_ =>
        {
            Stop();
            LogoutRequested?.Invoke();
        });
        UpdateClock();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += (_, _) => UpdateClock();
        _timer.Start();
    }

    public event Action? LogoutRequested;

    /// <summary>Останавливает таймер часов: иначе после выхода он продолжает работать и держит модель в памяти.</summary>
    public void Stop() => _timer.Stop();

    public User User { get; }

    public bool IsAdmin => User.Role == UserRole.Administrator;

    public string UserText => $"{User.FullName}  ·  {(IsAdmin ? "администратор" : "кладовщик")}";

    public ICommand LogoutCommand { get; }

    public PageViewModel? Page
    {
        get => _page;
        private set
        {
            Set(ref _page, value);
            Raise(nameof(PageTitle));
        }
    }

    public string PageTitle => _page?.Title ?? string.Empty;

    public string Clock
    {
        get => _clock;
        private set => Set(ref _clock, value);
    }

    public bool IsMap
    {
        get => _key == "map";
        set => Select("map", value);
    }

    public bool IsProducts
    {
        get => _key == "products";
        set => Select("products", value);
    }

    public bool IsMovements
    {
        get => _key == "movements";
        set => Select("movements", value);
    }

    public bool IsPartners
    {
        get => _key == "partners";
        set => Select("partners", value);
    }

    public bool IsReports
    {
        get => _key == "reports";
        set => Select("reports", value);
    }

    public bool IsWarehouses
    {
        get => _key == "warehouses";
        set => Select("warehouses", value);
    }

    public async Task StartAsync()
    {
        await NavigateAsync("map");
    }

    private async void Select(string key, bool value)
    {
        if (value)
        {
            await NavigateAsync(key);
        }
    }

    private async Task NavigateAsync(string key)
    {
        // Отчёты и управление складами доступны только администратору
        if (!IsAdmin && key is "reports" or "warehouses")
        {
            key = "map";
        }

        _key = key;
        Page = _pages[key];
        Raise(nameof(IsMap));
        Raise(nameof(IsProducts));
        Raise(nameof(IsMovements));
        Raise(nameof(IsPartners));
        Raise(nameof(IsReports));
        Raise(nameof(IsWarehouses));
        try
        {
            await Page.LoadAsync();
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
        }
    }

    private void UpdateClock()
    {
        Clock = DateTime.Now.ToString("dd.MM.yyyy  HH:mm");
    }
}
