using System.Windows;
using PokEV.Desktop.ViewModels;

namespace PokEV.Desktop.Views;

public partial class BoardPickerWindow : Window
{
    public BoardPickerWindow(UnifiedCardPickerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
