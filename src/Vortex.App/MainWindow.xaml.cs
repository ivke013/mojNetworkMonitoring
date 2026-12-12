using System.Windows;
using Vortex.App.ViewModels;

namespace Vortex.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
