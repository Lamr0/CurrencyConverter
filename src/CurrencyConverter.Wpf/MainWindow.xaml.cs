using System.Windows;
using CurrencyConverter.Core.ViewModels;

namespace CurrencyConverter.Wpf;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
