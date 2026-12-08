using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokEV.Desktop.ViewModels;

namespace PokEV.Desktop.Controls;

public partial class InteractiveMatrixControl : UserControl
{
    private bool _isDragging;
    private MatrixCellViewModel? _hoveredCell;
    private Window? _hostWindow;

    public InteractiveMatrixControl()
    {
        InitializeComponent();
    }

    private InteractiveMatrixViewModel? ViewModel => DataContext as InteractiveMatrixViewModel;

    private void Control_Loaded(object sender, RoutedEventArgs e)
    {
        var win = Window.GetWindow(this);
        if (win is not null && !ReferenceEquals(_hostWindow, win))
        {
            DetachWindowHooks();
            _hostWindow = win;
            _hostWindow.PreviewKeyDown += HostWindow_KeyStateChanged;
            _hostWindow.PreviewKeyUp += HostWindow_KeyStateChanged;
        }
    }

    private void Control_Unloaded(object sender, RoutedEventArgs e)
    {
        DetachWindowHooks();
    }

    private void DetachWindowHooks()
    {
        if (_hostWindow is not null)
        {
            _hostWindow.PreviewKeyDown -= HostWindow_KeyStateChanged;
            _hostWindow.PreviewKeyUp -= HostWindow_KeyStateChanged;
            _hostWindow = null;
        }
    }

    private void HostWindow_KeyStateChanged(object sender, KeyEventArgs e)
    {
        RefreshCtrlHoverState();
    }

    private void Control_KeyStateChanged(object sender, KeyEventArgs e)
    {
        RefreshCtrlHoverState();
    }

    private void MatrixGrid_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoveredCell = null;
        CtrlCursorLayer.Visibility = Visibility.Collapsed;
        MatrixGrid.Cursor = ViewModel?.IsReadOnlyOverlay == true ? Cursors.Arrow : Cursors.Hand;
        ViewModel?.UpdateCtrlPreview(null, isCtrlDown: false);
        ViewModel?.ResetWheelUndoGrouping();
    }

    private void MatrixGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (CtrlCursorLayer.Visibility == Visibility.Visible)
        {
            PositionCtrlCursor(e.GetPosition(MatrixGrid));
        }
    }

    private void MatrixGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay || _hoveredCell is null)
        {
            return;
        }

        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            return;
        }

        int steps = Math.Sign(e.Delta);
        if (steps != 0)
        {
            vm.AdjustCellWeightByStep(_hoveredCell, steps);
            e.Handled = true;
        }
    }

    private void Cell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay) return;

        if (sender is FrameworkElement { DataContext: MatrixCellViewModel cell })
        {
            if (e.ClickCount == 2 || Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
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

    private void Control_MouseUp(object sender, MouseEventArgs e)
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
        bool showCtrlOverlay = isCtrl && _hoveredCell is not null && !vm.IsReadOnlyOverlay;

        if (showCtrlOverlay && _hoveredCell is not null)
        {
            CtrlArrowRotate.Angle = _hoveredCell.Row == _hoveredCell.Col
                ? -45.0   // Paires : diagonale (↖)
                : (_hoveredCell.Row < _hoveredCell.Col
                    ? -90.0   // Suited : horizontale gauche (←)
                    : 0.0);   // Offsuit : verticale haut (↑)

            PositionCtrlCursor(Mouse.GetPosition(MatrixGrid));
            CtrlCursorLayer.Visibility = Visibility.Visible;
            MatrixGrid.Cursor = Cursors.None;
        }
        else
        {
            CtrlCursorLayer.Visibility = Visibility.Collapsed;
            MatrixGrid.Cursor = vm.IsReadOnlyOverlay ? Cursors.Arrow : Cursors.Hand;
        }

        vm.UpdateCtrlPreview(_hoveredCell, isCtrl);
    }

    private void PositionCtrlCursor(Point pos)
    {
        Canvas.SetLeft(CtrlCursorVisual, pos.X - 14.0);
        Canvas.SetTop(CtrlCursorVisual, pos.Y - 14.0);
    }
}
