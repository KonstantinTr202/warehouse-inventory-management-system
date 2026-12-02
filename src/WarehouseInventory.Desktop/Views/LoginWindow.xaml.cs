using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarehouseInventory.Desktop.Infrastructure;
using WarehouseInventory.Desktop.ViewModels;

namespace WarehouseInventory.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _model = new();

    public LoginWindow()
    {
        InitializeComponent();
        DataContext = _model;
        DrawRack();
        Loaded += (_, _) => LoginBox.Focus();
    }

    private async void Enter_Click(object sender, RoutedEventArgs e)
    {
        EnterButton.IsEnabled = false;
        try
        {
            var user = await _model.TryLoginAsync(PasswordBox.Password);
            if (user is not null)
            {
                DialogResult = true;
            }
        }
        catch (Exception ex)
        {
            Notifier.ShowError(ex);
        }
        finally
        {
            EnterButton.IsEnabled = true;
        }
    }

    private void DrawRack()
    {
        var line = new SolidColorBrush(Color.FromArgb(50, 236, 238, 251));
        var colors = new[] { "#7A5AF8", "#3E8BFF", "#FFC83D", "#5A43C8" };
        double[] shelves = { 110, 230, 350 };
        var random = new Random(7);
        foreach (var y in shelves)
        {
            Rack.Children.Add(Bar(0, y, 460, 3, line));
            double x = 12;
            while (x < 400)
            {
                double width = 48 + random.Next(0, 4) * 12;
                double height = 40 + random.Next(0, 4) * 16;
                var color = (Color)ColorConverter.ConvertFromString(colors[random.Next(colors.Length)]);
                var box = new Rectangle { Width = width, Height = height, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(color) };
                Canvas.SetLeft(box, x);
                Canvas.SetTop(box, y - height);
                Rack.Children.Add(box);
                Rack.Children.Add(Bar(x + width / 2 - 3, y - height, 6, height, new SolidColorBrush(Color.FromArgb(46, 0, 0, 0))));
                x += width + 10;
            }
        }

        Rack.Children.Add(Bar(0, 0, 3, 353, line));
        Rack.Children.Add(Bar(457, 0, 3, 353, line));
    }

    private static Rectangle Bar(double x, double y, double width, double height, Brush fill)
    {
        var bar = new Rectangle { Width = width, Height = height, Fill = fill };
        Canvas.SetLeft(bar, x);
        Canvas.SetTop(bar, y);
        return bar;
    }
}
