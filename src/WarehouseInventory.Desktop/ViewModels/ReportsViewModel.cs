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
    private int _loadVersion;
    private IReadOnlyList<DailyPoint> _points = [];
    private string? _unit;

    public ReportsViewModel()
    {
        ExportCommand = new RelayCommand(_ => Export(), _ => Rows.Count > 0);
    }

    public override string Title => "Отчёты";

    public ObservableCollection<TurnoverRow> Rows { get; } = [];

    public ICommand ExportCommand { get; }

    /// <summary>Единицы измерения, по которым были движения: график строится для одной из них.</summary>
    public ObservableCollection<string> Units { get; } = [];

    public string? SelectedUnit
    {
        get => _unit;
        set
        {
            if (Set(ref _unit, value) && value is not null)
            {
                _ = ReloadChartAsync();
            }
        }
    }

    public string ChartTitle => _unit is null ? "Нет движений за период" : $"Приход и расход по дням, {_unit}";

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
        // Быстрое переключение периода: результат устаревшего запроса не должен затирать свежий
        var version = ++_loadVersion;
        var days = _days;
        var to = DateTime.UtcNow.Date;
        var from = to.AddDays(1 - days);
        var rows = await AppServices.Reports.GetTurnoverAsync(from, to);
        var units = await AppServices.Reports.GetUnitsAsync(days);
        var unit = _unit is not null && units.Contains(_unit) ? _unit : units.FirstOrDefault();
        IReadOnlyList<DailyPoint> points = unit is null ? [] : await AppServices.Reports.GetDailyAsync(days, unit);
        if (version != _loadVersion)
        {
            return;
        }

        Rows.Clear();
        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        Units.Clear();
        foreach (var item in units)
        {
            Units.Add(item);
        }

        _unit = unit;
        Raise(nameof(SelectedUnit));
        Raise(nameof(ChartTitle));
        Points = points;
        Totals = string.Join("   ", ReportService.GroupByUnit(rows)
            .Select(x => $"{x.Unit}: приход {x.Receipts:0.###}, расход {x.Shipments:0.###}"));
        Raise(nameof(Totals));
        Raise(nameof(PeriodText));
    }

    private async Task ReloadChartAsync()
    {
        var version = ++_loadVersion;
        var unit = _unit!;
        try
        {
            var points = await AppServices.Reports.GetDailyAsync(_days, unit);
            if (version != _loadVersion)
            {
                return;
            }

            Points = points;
            Raise(nameof(ChartTitle));
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
        }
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

        var text = CsvWriter.TurnoverReport(Rows);
        File.WriteAllText(dialog.FileName, text, new UTF8Encoding(true));
    }
}
