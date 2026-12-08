using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokEV.Desktop.Infrastructure;
using PokEV.Desktop.ViewModels;

namespace PokEV.Desktop.Controls;

public partial class InteractiveMatrixControl : UserControl
{
    private bool _isDragging;
    private MatrixCellViewModel? _hoveredCell;

    public InteractiveMatrixControl()
    {
        InitializeComponent();
    }

    private InteractiveMatrixViewModel? ViewModel => DataContext as InteractiveMatrixViewModel;

    private void Control_KeyStateChanged(object sender, KeyEventArgs e)
    {
        RefreshCtrlHoverState();
    }

    private void MatrixGrid_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoveredCell = null;
        MatrixGrid.Cursor = Cursors.Hand;
        ViewModel?.UpdateCtrlPreview(null, isCtrlDown: false);
    }

    private void Cell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay) return;

        if (sender is FrameworkElement { DataContext: MatrixCellViewModel cell })
        {
            if (e.ClickCount == 2 || Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                _isDragging = false;
                vm.SelectPlusFromCell(cell);
                RefreshCtrlHoverState();
                e.Handled = true;
                return;
            }

            _isDragging = true;
            vm.BeginCellPaint(cell, erase: false);
            e.Handled = true;
        }
    }

    private void Cell_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay) return;

        if (sender is FrameworkElement { DataContext: MatrixCellViewModel cell })
        {
            _isDragging = true;
            vm.BeginCellPaint(cell, erase: true);
            e.Handled = true;
        }
    }

    private void Cell_MouseEnter(object sender, MouseEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null) return;

        if (sender is FrameworkElement { DataContext: MatrixCellViewModel cell })
        {
            _hoveredCell = cell;
            RefreshCtrlHoverState();

            if (!_isDragging || vm.IsReadOnlyOverlay) return;

            if (e.LeftButton != MouseButtonState.Pressed && e.RightButton != MouseButtonState.Pressed)
            {
                _isDragging = false;
                vm.EndCellPaint();
                return;
            }

            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                vm.ContinueCellPaint(cell);
            }
        }
    }

    private void Control_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            ViewModel?.EndCellPaint();
        }
    }

    private void Slider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        ViewModel?.BeginSliderGesture();
    }

    private void Slider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        ViewModel?.EndSliderGesture();
    }

    private void RefreshCtrlHoverState()
    {
        var vm = ViewModel;
        if (vm is null) return;

        bool isCtrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        MatrixGrid.Cursor = (isCtrl && _hoveredCell is not null && !vm.IsReadOnlyOverlay)
            ? CustomCursors.NorthWestArrow
            : (vm.IsReadOnlyOverlay ? Cursors.Arrow : Cursors.Hand);
        vm.UpdateCtrlPreview(_hoveredCell, isCtrl);
    }
}
