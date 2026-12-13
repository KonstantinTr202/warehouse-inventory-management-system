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

    /// <summary>Простой ввод строки. Возвращает null, если пользователь нажал «Отмена».</summary>
    public static string? AskText(Window owner, string header, string label, string initial)
    {
        var window = new InputDialog { Owner = owner };
        window.Header.Text = header;
        window.Label.Text = label;
        window.Value.Text = initial;
        return window.ShowDialog() == true ? window.Value.Text : null;
    }

    /// <summary>Ввод количества (через запятую или точку). Возвращает null при отмене или неверном числе.</summary>
    public static decimal? AskQuantity(Window owner, string header, string label)
    {
        var text = AskText(owner, header, label, string.Empty);
        if (text is null)
        {
            return null;
        }

        if (decimal.TryParse(text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var value) && value >= 0)
        {
            return value;
        }

        Notifier.ShowError(new InvalidOperationException("Введите число не меньше нуля"));
        return null;
    }

    /// <summary>Просмотр проведённого документа: шапка и все позиции.</summary>
    public static async Task ShowDocumentAsync(Window owner, Guid documentId)
    {
        DocumentDetails? document;
        try
        {
            document = await AppServices.Movements.GetDocumentAsync(documentId);
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
            return;
        }

        if (document is null)
        {
            Notifier.ShowError(new InvalidOperationException("Документ не найден"));
            return;
        }

        var window = new DocumentDialog { Owner = owner, DataContext = new DocumentViewModel(document) };
        window.ShowDialog();
    }

    public static Task<bool> ShowCounterpartyAsync(Window owner, Counterparty? item)
    {
        var model = new CounterpartyEditViewModel(item);
        var window = new CounterpartyDialog { Owner = owner, DataContext = model };
        model.RequestClose += ok => window.DialogResult = ok;
        return Task.FromResult(window.ShowDialog() == true);
    }
}
