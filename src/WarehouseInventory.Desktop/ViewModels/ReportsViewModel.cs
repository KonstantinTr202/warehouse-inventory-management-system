using System.IO;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Input;
using Microsoft.Win32;
using WarehouseInventory.Data.Services;
using WarehouseInventory.Desktop.Infrastructure;

namespace WarehouseInventory.Desktop.ViewModels;

public class ReportsViewModel : PageViewModel
{
    private int _days = 30;
    private IReadOnlyList<DailyPoint> _points = [];

    public ReportsViewModel()
    {
        ExportCommand = new RelayCommand(_ => Export(), _ => Rows.Count > 0);
    }

    public override string Title => "Отчёты";

    public ObservableCollection<TurnoverRow> Rows { get; } = [];

    public ICommand ExportCommand { get; }

    public IReadOnlyList<DailyPoint> Points
    {
        get => _points;
        private set => Set(ref _points, value);
    }

    public bool Week
    {
        get => _days == 7;
        set => SetDays(7, value);
    }

    public bool Month
    {
        get => _days == 30;
        set => SetDays(30, value);
    }

    public bool Quarter
    {
        get => _days == 90;
        set => SetDays(90, value);
    }

    public string Totals { get; private set; } = string.Empty;

    public string PeriodText => $"За последние {_days} дней";

    public override async Task LoadAsync()
    {
        var to = DateTime.UtcNow.Date;
        var from = to.AddDays(1 - _days);
        var rows = await AppServices.Reports.GetTurnoverAsync(from, to);
        Rows.Clear();
        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        Points = await AppServices.Reports.GetDailyAsync(_days);
        Totals = $"Приход {rows.Sum(x => x.Receipts):0.###}   Расход {rows.Sum(x => x.Shipments):0.###}";
        Raise(nameof(Totals));
        Raise(nameof(PeriodText));
    }

    private async void SetDays(int days, bool value)
    {
        if (!value)
        {
            return;
        }

        _days = days;
        Raise(nameof(Week));
        Raise(nameof(Month));
        Raise(nameof(Quarter));
        try
        {
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
        }
    }

    private void Export()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = $"оборотная-ведомость-{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var text = new StringBuilder("Артикул;Название;Ед.;Приход;Расход;Остаток\n");
        foreach (var row in Rows)
        {
            text.AppendLine($"{row.Sku};{row.Name};{row.Unit};{row.Receipts};{row.Shipments};{row.Balance}");
        }

        File.WriteAllText(dialog.FileName, text.ToString(), new UTF8Encoding(true));
    }
}
