using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokEV.Desktop.ViewModels;

namespace PokEV.Desktop.Views;

public partial class RangeEditorWindow : Window
{
    private readonly RangeEditorViewModel _viewModel;

    public RangeEditorWindow(RangeEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox)
        {
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (e.Key == Key.Z)
            {
                _viewModel.Matrix.Undo();
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                _viewModel.Matrix.Redo();
                e.Handled = true;
            }
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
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
