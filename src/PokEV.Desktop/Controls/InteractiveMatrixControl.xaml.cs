using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PokEV.Desktop.ViewModels;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.Controls;

public partial class InteractiveMatrixControl : UserControl
{
    private const int WmMouseHWheel = 0x020E;

    private bool _isDragging;
    private bool _isShiftCopying;
    private MatrixCellViewModel? _shiftAnchorCell;
    private MatrixCellViewModel? _hoveredCell;
    private Point? _dragLastPos;
    private (int Row, int Col)? _dragLastPaintedCell;
    private Window? _hostWindow;
    private HwndSource? _hwndSource;

    public static readonly DependencyProperty ShowQuickAddProperty = DependencyProperty.Register(
        nameof(ShowQuickAdd), typeof(bool), typeof(InteractiveMatrixControl),
        new PropertyMetadata(true, (d, e) => ((InteractiveMatrixControl)d).QuickAddPanel.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    /// <summary>0 = default height, 1 = square cells. Bound to the "MatrixCellSquareness" resource (Paramètres › Éditeur de matrice).</summary>
    public static readonly DependencyProperty SquarenessProperty = DependencyProperty.Register(
        nameof(Squareness), typeof(double), typeof(InteractiveMatrixControl),
        new PropertyMetadata(0.0, (d, _) => ((InteractiveMatrixControl)d).UpdateCellHeight()));

    private double _baseMatrixMinHeight;

    public InteractiveMatrixControl()
    {
        InitializeComponent();
        _baseMatrixMinHeight = MatrixGrid.MinHeight;
        SetResourceReference(SquarenessProperty, "MatrixCellSquareness");
        MatrixGrid.SizeChanged += (_, e) => { if (e.WidthChanged) UpdateCellHeight(); };
    }

    public bool ShowQuickAdd { get => (bool)GetValue(ShowQuickAddProperty); set => SetValue(ShowQuickAddProperty, value); }
    public double Squareness { get => (double)GetValue(SquarenessProperty); set => SetValue(SquarenessProperty, value); }

    private void UpdateCellHeight()
    {
        double width = MatrixGrid.ActualWidth;
        double t = Math.Clamp(Squareness, 0.0, 1.0);
        // 13 rows x 13 columns: height = width makes every cell square.
        MatrixGrid.MinHeight = width <= 0 || t <= 0 ? _baseMatrixMinHeight : Math.Max(_baseMatrixMinHeight, _baseMatrixMinHeight + (width - _baseMatrixMinHeight) * t);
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
            _hostWindow.PreviewMouseUp += HostWindow_MouseUp;
            _hwndSource = PresentationSource.FromVisual(win) as HwndSource;
            _hwndSource?.AddHook(WndProcHook);
        }
    }

    private void Control_Unloaded(object sender, RoutedEventArgs e)
    {
        DetachWindowHooks();
    }

    private void DetachWindowHooks()
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProcHook);
            _hwndSource = null;
        }

        if (_hostWindow is not null)
        {
            _hostWindow.PreviewKeyDown -= HostWindow_KeyStateChanged;
            _hostWindow.PreviewKeyUp -= HostWindow_KeyStateChanged;
            _hostWindow.PreviewMouseUp -= HostWindow_MouseUp;
            _hostWindow = null;
        }
    }

    private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmMouseHWheel && IsVisible && IsShiftPressed() && MatrixHostGrid.IsMouseOver)
        {
            int rawDelta = unchecked((short)((wParam.ToInt64() >> 16) & 0xFFFF));
            // On Windows drivers/touchpads that remap Shift+WheelUp to horizontal scroll left (-120), flip sign
            int steps = -Math.Sign(rawDelta);
            if (steps != 0 && TryApplyShiftWheelAtPosition(Mouse.GetPosition(MatrixGrid), steps))
            {
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private static bool IsShiftPressed() =>
        Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
        Keyboard.IsKeyDown(Key.LeftShift) ||
        Keyboard.IsKeyDown(Key.RightShift);

    private MatrixCellViewModel? ResolveCellAtPoint(Point pos)
    {
        var vm = ViewModel;
        if (vm is null || MatrixGrid.ActualWidth <= 0 || MatrixGrid.ActualHeight <= 0)
        {
            return null;
        }

        if (pos.X < 0 || pos.Y < 0 || pos.X > MatrixGrid.ActualWidth || pos.Y > MatrixGrid.ActualHeight)
        {
            return null;
        }

        int col = Math.Clamp((int)(pos.X / (MatrixGrid.ActualWidth / HandMatrix.Size)), 0, HandMatrix.Size - 1);
        int row = Math.Clamp((int)(pos.Y / (MatrixGrid.ActualHeight / HandMatrix.Size)), 0, HandMatrix.Size - 1);
        int idx = row * HandMatrix.Size + col;
        return (uint)idx < (uint)vm.Cells.Count ? vm.Cells[idx] : null;
    }

    private bool TryApplyShiftWheelAtPosition(Point pos, int steps)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay || vm.IsFilterPaintMode || steps == 0)
        {
            return false;
        }

        var target = ResolveCellAtPoint(pos) ?? _hoveredCell;
        if (target is null || target.IsOutOfRangeFilterDisabled)
        {
            return false;
        }

        _hoveredCell = target;
        vm.AdjustCellWeightByStep(target, steps);
        return true;
    }

    private void HostWindow_MouseUp(object sender, MouseButtonEventArgs e)
    {
        Control_MouseUp(sender, e);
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
        ViewModel?.NotifyHoveredCell(null);

        if (_isShiftCopying && e.LeftButton != MouseButtonState.Pressed)
        {
            _isShiftCopying = false;
            _shiftAnchorCell = null;
            ShiftCopyArrowLayer.Visibility = Visibility.Collapsed;
            ViewModel?.CancelShiftWeightCopy();
        }
    }

    private void MatrixGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        Point pos = e.GetPosition(MatrixGrid);

        if (CtrlCursorLayer.Visibility == Visibility.Visible)
        {
            PositionCtrlCursor(pos);
        }

        var vm = ViewModel;
        if (vm is null) return;

        var currentCell = ResolveCellAtPoint(pos);
        if (currentCell is not null && !ReferenceEquals(_hoveredCell, currentCell))
        {
            _hoveredCell = currentCell;
            vm.NotifyHoveredCell(currentCell);
            RefreshCtrlHoverState();
        }

        if (_isShiftCopying && !vm.IsReadOnlyOverlay)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndShiftCopy(currentCell ?? _hoveredCell ?? _shiftAnchorCell);
                return;
            }

            if (currentCell is not null)
            {
                vm.UpdateShiftWeightCopy(currentCell);
                UpdateShiftCopyArrow(currentCell);
            }
            return;
        }

        if (!_isDragging || vm.IsReadOnlyOverlay) return;

        if (e.LeftButton != MouseButtonState.Pressed && e.RightButton != MouseButtonState.Pressed)
        {
            EndDragPaint();
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _dragLastPos = pos;
            return;
        }

        // Sample segment between previous pointer position and current position cleanly so fast sweeps never miss cells
        Point prev = _dragLastPos ?? pos;
        double dx = pos.X - prev.X;
        double dy = pos.Y - prev.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        int samples = Math.Max(1, (int)Math.Ceiling(dist / 2.5));

        for (int s = 1; s <= samples; s++)
        {
            double t = (double)s / samples;
            var samplePt = new Point(prev.X + dx * t, prev.Y + dy * t);
            var cell = ResolveCellAtPoint(samplePt);
            if (cell is null || cell.IsOutOfRangeFilterDisabled)
            {
                continue;
            }

            var coords = (cell.Row, cell.Col);
            if (_dragLastPaintedCell != coords)
            {
                vm.ContinueCellPaint(cell);
                _dragLastPaintedCell = coords;
            }
        }

        _dragLastPos = pos;
    }

    private void MatrixGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!IsShiftPressed())
        {
            return;
        }

        int steps = Math.Sign(e.Delta);
        if (steps != 0)
        {
            TryApplyShiftWheelAtPosition(e.GetPosition(MatrixGrid), steps);
        }

        // Prevent parent ScrollViewer from scrolling while Shift+Wheel targets the matrix
        e.Handled = true;
    }

    private void MatrixHostGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay) return;

        var cell = ResolveCellAtPoint(e.GetPosition(MatrixGrid));
        if (cell is null || cell.IsOutOfRangeFilterDisabled)
        {
            return;
        }

        if (IsShiftPressed() && !vm.IsFilterPaintMode)
        {
            _isDragging = false;
            _isShiftCopying = true;
            _shiftAnchorCell = cell;
            MatrixHostGrid.CaptureMouse();
            vm.BeginShiftWeightCopy(cell);
            UpdateShiftCopyArrow(cell);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _isDragging = false;
            vm.SelectPlusFromCell(cell);
            RefreshCtrlHoverState();
            e.Handled = true;
            return;
        }

        _isDragging = true;
        _dragLastPos = e.GetPosition(MatrixGrid);
        _dragLastPaintedCell = (cell.Row, cell.Col);
        MatrixHostGrid.CaptureMouse();
        vm.BeginCellPaint(cell, erase: false);
        e.Handled = true;
    }

    private void MatrixHostGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null || vm.IsReadOnlyOverlay) return;

        var cell = ResolveCellAtPoint(e.GetPosition(MatrixGrid));
        if (cell is null || cell.IsOutOfRangeFilterDisabled)
        {
            return;
        }

        _isDragging = false;
        _isShiftCopying = false;
        _dragLastPos = null;
        _dragLastPaintedCell = null;
        if (MatrixHostGrid.IsMouseCaptured)
        {
            MatrixHostGrid.ReleaseMouseCapture();
        }

        if (vm.OpenComboPopover(cell))
        {
            ComboPickerPopup.PlacementTarget = MatrixGrid;
            ComboPickerPopup.Placement = PlacementMode.MousePoint;
            ComboPickerPopup.IsOpen = true;
        }

        e.Handled = true;
    }

    private void Cell_MouseEnter(object sender, MouseEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null) return;

        if (sender is FrameworkElement { DataContext: MatrixCellViewModel cell })
        {
            _hoveredCell = cell;
            vm.NotifyHoveredCell(cell);
            RefreshCtrlHoverState();

            if (_isShiftCopying && !vm.IsReadOnlyOverlay)
            {
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    EndShiftCopy(cell);
                    return;
                }

                vm.UpdateShiftWeightCopy(cell);
                UpdateShiftCopyArrow(cell);
                return;
            }

            if (_isDragging || vm.IsReadOnlyOverlay)
            {
                // During active drag, MatrixGrid_PreviewMouseMove + MouseCapture drive continuous paint deterministically
                return;
            }
        }
    }

    private void MatrixHostGrid_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isShiftCopying)
        {
            EndShiftCopy(_hoveredCell ?? _shiftAnchorCell);
        }

        if (_isDragging)
        {
            EndDragPaint();
        }
    }

    private void Control_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isShiftCopying)
        {
            EndShiftCopy(_hoveredCell ?? _shiftAnchorCell);
        }

        if (_isDragging)
        {
            EndDragPaint();
        }
    }

    private void EndShiftCopy(MatrixCellViewModel? target)
    {
        _isShiftCopying = false;
        ShiftCopyArrowLayer.Visibility = Visibility.Collapsed;
        if (MatrixHostGrid.IsMouseCaptured)
        {
            MatrixHostGrid.ReleaseMouseCapture();
        }
        ViewModel?.CommitShiftWeightCopy(target);
        _shiftAnchorCell = null;
    }

    private void EndDragPaint()
    {
        _isDragging = false;
        _dragLastPos = null;
        _dragLastPaintedCell = null;
        if (MatrixHostGrid.IsMouseCaptured)
        {
            MatrixHostGrid.ReleaseMouseCapture();
        }
        ViewModel?.EndCellPaint();
    }

    private void DualSlider_DragStarted(object? sender, EventArgs e)
    {
        ViewModel?.BeginSliderGesture();
    }

    private void DualSlider_DragCompleted(object? sender, EventArgs e)
    {
        ViewModel?.EndSliderGesture();
    }

    private void UpdateShiftCopyArrow(MatrixCellViewModel target)
    {
        if (_shiftAnchorCell is null ||
            MatrixGrid.ActualWidth <= 0 ||
            MatrixGrid.ActualHeight <= 0 ||
            (_shiftAnchorCell.Row == target.Row && _shiftAnchorCell.Col == target.Col))
        {
            ShiftCopyArrowLayer.Visibility = Visibility.Collapsed;
            return;
        }

        double cellW = MatrixGrid.ActualWidth / HandMatrix.Size;
        double cellH = MatrixGrid.ActualHeight / HandMatrix.Size;

        double x1 = (_shiftAnchorCell.Col + 0.5) * cellW;
        double y1 = (_shiftAnchorCell.Row + 0.5) * cellH;
        double x2 = (target.Col + 0.5) * cellW;
        double y2 = (target.Row + 0.5) * cellH;

        double dx = x2 - x1;
        double dy = y2 - y1;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 4.0)
        {
            ShiftCopyArrowLayer.Visibility = Visibility.Collapsed;
            return;
        }

        double ux = dx / len;
        double uy = dy / len;
        double px = -uy;
        double py = ux;

        double shaftEndX = x2 - ux * 10.0;
        double shaftEndY = y2 - uy * 10.0;

        ShiftArrowHalo.X1 = x1;
        ShiftArrowHalo.Y1 = y1;
        ShiftArrowHalo.X2 = shaftEndX;
        ShiftArrowHalo.Y2 = shaftEndY;

        ShiftArrowLine.X1 = x1;
        ShiftArrowLine.Y1 = y1;
        ShiftArrowLine.X2 = shaftEndX;
        ShiftArrowLine.Y2 = shaftEndY;

        ShiftArrowHead.Points = new PointCollection
        {
            new Point(x2, y2),
            new Point(x2 - ux * 12.0 + px * 5.5, y2 - uy * 12.0 + py * 5.5),
            new Point(x2 - ux * 12.0 - px * 5.5, y2 - uy * 12.0 - py * 5.5)
        };

        ShiftCopyArrowLayer.Visibility = Visibility.Visible;
    }

    private void RefreshCtrlHoverState()
    {
        var vm = ViewModel;
        if (vm is null) return;

        bool isCtrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool showCtrlOverlay = isCtrl && !_isShiftCopying && _hoveredCell is not null && !vm.IsReadOnlyOverlay;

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

        vm.UpdateCtrlPreview(_hoveredCell, isCtrl && !_isShiftCopying);
    }

    private void PositionCtrlCursor(Point pos)
    {
        Canvas.SetLeft(CtrlCursorVisual, pos.X - 14.0);
        Canvas.SetTop(CtrlCursorVisual, pos.Y - 14.0);
    }

    private void StrengthInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb)
        {
            tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void StrengthInput_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox tb)
        {
            tb.SelectAll();
        }
    }
}
