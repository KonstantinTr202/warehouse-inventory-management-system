using System.Windows;

namespace WarehouseInventory.Desktop.Infrastructure;

public static class Notifier
{
    public static void ShowError(Exception ex)
    {
        var text = ex is Npgsql.NpgsqlException || ex.InnerException is Npgsql.NpgsqlException
            ? "Нет связи с базой данных. Проверьте, что PostgreSQL запущен и строка подключения верна."
            : (ex.InnerException ?? ex).Message;
        MessageBox.Show(text, "Складской учёт", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public static void Info(string text)
    {
        MessageBox.Show(text, "Складской учёт", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public static bool Confirm(string text)
    {
        return MessageBox.Show(text, "Складской учёт", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
}
