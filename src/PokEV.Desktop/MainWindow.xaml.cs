using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PokEV.Desktop.ViewModels;
using PokEV.Desktop.Views;
using PokEV.Engine.Cards;

namespace PokEV.Desktop;

public partial class MainWindow : Window
{
    private const double CompactBreakpointWidth = 1040.0;
    private readonly MainViewModel _viewModel;
    private bool _isDraggingCategories;
    private Point? _lastCategoryDragPos;
    private readonly HashSet<string> _dragToggledCategoryKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<Button, DispatcherTimer> _copyFeedbackTimers = [];

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        PreviewMouseLeftButtonUp += (_, _) => EndCategoryDrag();
        _viewModel.Postflop.MatrixController.OpenLibraryRequested += _ => OpenFlopELibraryDialog();
        _viewModel.PlayerLibraryRequested += OpenPlayerLibraryDialog;
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < CompactBreakpointWidth;
        _viewModel.IsCompactLayout = compact;

        if (compact)
        {
            FlopGapCol.Width = new GridLength(0);
            FlopRightCol.Width = new GridLength(0);
            FlopRowGap.Height = new GridLength(12);
            FlopBottomRow.Height = GridLength.Auto;
            Grid.SetRow(FlopRightPanel, 2);
            Grid.SetColumn(FlopRightPanel, 0);
        }
        else
        {
            FlopGapCol.Width = new GridLength(14);
            FlopRightCol.Width = new GridLength(1, GridUnitType.Star);
            FlopRowGap.Height = new GridLength(0);
            FlopBottomRow.Height = new GridLength(0);
            Grid.SetRow(FlopRightPanel, 0);
            Grid.SetColumn(FlopRightPanel, 2);
        }

        UpdatePieChartMatchedHeight();
    }

    private void FlopLeftColumn_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdatePieChartMatchedHeight();
    }

    private void UpdatePieChartMatchedHeight()
    {
        if (FlopLeftColumn is null || FlopMatrixControl is null || FlopPieChart is null)
        {
            return;
        }

        if (_viewModel.IsCompactLayout || FlopLeftColumn.ActualHeight < 300)
        {
            FlopPieChart.Width = 280;
            FlopPieChart.Height = 280;
            return;
        }

        // FlopRightPanel padding (24) + gap (8) + PieCard padding (16) + header (~22) = ~70px vertical overhead
        double matrixH = FlopMatrixControl.ActualHeight > 100 ? FlopMatrixControl.ActualHeight : FlopMatrixControl.Height;
        double availableForPie = Math.Floor(FlopLeftColumn.ActualHeight - matrixH - 70.0);
        double targetSize = Math.Clamp(availableForPie, 170.0, 380.0);

        if (Math.Abs(FlopPieChart.Width - targetSize) >= 1.5)
        {
            FlopPieChart.Width = targetSize;
            FlopPieChart.Height = targetSize;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool isTypingInTextBox = Keyboard.FocusedElement is TextBox;

        if (e.Key == Key.Escape)
        {
            if (isTypingInTextBox)
            {
                Keyboard.ClearFocus();
            }

            _viewModel.HandleEscapeShortcut();
            e.Handled = true;
            return;
        }

        if (isTypingInTextBox)
        {
            return;
        }

        Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) &&
            (_viewModel.IsFlopEMode || _viewModel.IsEquitEMode))
        {
            Suit? suit = actualKey switch
            {
                Key.S => Suit.Spades,
                Key.C => Suit.Clubs,
                Key.H => Suit.Hearts,
                Key.D => Suit.Diamonds,
                _ => null
            };

            if (suit is Suit targetSuit)
            {
                var targetMatrix = _viewModel.IsFlopEMode
                    ? _viewModel.Postflop.MatrixController
                    : _viewModel.ActivePlayerMatrix;
                targetMatrix.ToggleSuitBrush(targetSuit);
                e.Handled = true;
                return;
            }
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (e.Key == Key.Z)
            {
                _viewModel.HandleUndoShortcut();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Y)
            {
                _viewModel.HandleRedoShortcut();
                e.Handled = true;
                return;
            }
        }

        switch (e.Key)
        {
            case Key.P:
                _viewModel.HandlePShortcut();
                e.Handled = true;
                break;

            case Key.A:
                if (_viewModel.IsFlopEMode && _viewModel.Postflop.IsCategoryIsolated)
                {
                    _viewModel.Postflop.ClearCategoryIsolation();
                    e.Handled = true;
                }
                break;

            case Key.R:
                if (_viewModel.IsFlopEMode &&
                    _viewModel.Postflop.HasActiveColorFilter &&
                    Keyboard.Modifiers == ModifierKeys.None)
                {
                    _viewModel.Postflop.SelectRemainingInActiveFilter();
                    e.Handled = true;
                }
                break;

            case Key.D0:
            case Key.NumPad0:
                if (_viewModel.IsFlopEMode)
                {
                    _viewModel.Postflop.DeactivateColorFilter();
                    e.Handled = true;
                }
                break;

            case Key.D1:
            case Key.NumPad1:
                if (_viewModel.IsFlopEMode)
                {
                    _viewModel.Postflop.ToggleColorFilter(0);
                    e.Handled = true;
                }
                break;

            case Key.D2:
            case Key.NumPad2:
                if (_viewModel.IsFlopEMode)
                {
                    _viewModel.Postflop.ToggleColorFilter(1);
                    e.Handled = true;
                }
                break;

            case Key.D3:
            case Key.NumPad3:
                if (_viewModel.IsFlopEMode)
                {
                    _viewModel.Postflop.ToggleColorFilter(2);
                    e.Handled = true;
                }
                break;

            case Key.D4:
            case Key.NumPad4:
                if (_viewModel.IsFlopEMode)
                {
                    _viewModel.Postflop.ToggleColorFilter(3);
                    e.Handled = true;
                }
                break;

            case Key.D5:
            case Key.NumPad5:
                if (_viewModel.IsFlopEMode)
                {
                    _viewModel.Postflop.ToggleColorFilter(4);
                    e.Handled = true;
                }
                break;

            case Key.Space:
                if (Keyboard.FocusedElement is not ComboBox)
                {
                    _viewModel.HandleSpaceShortcut();
                    e.Handled = true;
                }
                break;
        }
    }

    private void PlayerCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PlayerSlotViewModel player })
        {
            _viewModel.SelectedPlayer = player;
        }
    }

    private void SetPlayerRangeMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PlayerSlotViewModel player })
        {
            player.IsExactHandMode = false;
        }
    }

    private void SetPostflopRangeMode_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.Postflop.IsExactHandMode = false;
    }

    private void SetPostflopExactHandMode_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Postflop.ExactCards.Count < 2)
        {
            if (!OpenPostflopExactHandPickerDialog() && _viewModel.Postflop.ExactCards.Count < 2)
            {
                _viewModel.Postflop.IsExactHandMode = false;
            }
        }
    }

    private void SetPlayerExactHandMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PlayerSlotViewModel player }) return;

        if (player.ExactCards.Count < 2)
        {
            if (!OpenPlayerExactHandPickerDialog(player) && player.ExactCards.Count < 2)
            {
                player.IsExactHandMode = false;
            }
        }
    }

    private void OpenNewRangeEditor_Click(object sender, RoutedEventArgs e)
    {
        var target = _viewModel.SelectedPlayer;
        string initial = target?.RangeText ?? string.Empty;
        string title = target is null ? "Nouvelle Range" : $"Éditeur — {target.DisplayName}";

        OpenRangeEditor(initial, title, resultText =>
        {
            target?.ApplyManualRangeEdit(resultText);
        });
    }

    private void OpenFlopELibraryDialog()
    {
        OpenRangeEditor(_viewModel.Postflop.RangeText, "Bibliothèque de Ranges · Flop-E", resultText =>
        {
            _viewModel.Postflop.IsExactHandMode = false;
            _viewModel.Postflop.RangeText = resultText;
        });
    }

    private void OpenPlayerLibraryDialog(PlayerSlotViewModel player)
    {
        _viewModel.SelectedPlayer = player;
        OpenRangeEditor(player.RangeText, $"Bibliothèque de Ranges — {player.DisplayName}", resultText =>
        {
            player.ApplyManualRangeEdit(resultText);
        });
    }

    private void OpenRangeEditor(string initialRange, string title, Action<string> onApplied)
    {
        var editorVm = new RangeEditorViewModel(initialRange, _viewModel.Repository, title);
        var dialog = new RangeEditorWindow(editorVm) { Owner = this };
        bool? accepted = dialog.ShowDialog();
        _viewModel.ReloadSavedRanges();

        if (accepted == true)
        {
            onApplied(editorVm.RangeText);
        }

        _viewModel.Postflop.ClearTemporarySelectionsAndRestoreOverview();
        foreach (var p in _viewModel.Players)
        {
            p.Matrix.UpdateCtrlPreview(null, isCtrlDown: false);
            p.Matrix.CancelShiftWeightCopy();
        }
    }

    private void OpenBoardPicker_Click(object sender, RoutedEventArgs e)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.BoardText); } catch { current = []; }

        var allocated = _viewModel.GetAllocatedCardsForEquitE(excludeOwner: "Board");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner le Board · Equit-E",
            "Board",
            maxCards: 5,
            current,
            allocated);

        var dialog = new BoardPickerWindow(pickerVm) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.BoardText = pickerVm.SelectedCardsText;
        }
    }

    private void OpenPlayerExactHandPicker_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PlayerSlotViewModel player }) return;
        OpenPlayerExactHandPickerDialog(player);
    }

    private bool OpenPlayerExactHandPickerDialog(PlayerSlotViewModel player)
    {
        var allocated = _viewModel.GetAllocatedCardsForEquitE(excludeOwner: player.ShortBadge);
        var pickerVm = new UnifiedCardPickerViewModel(
            $"Main exacte — {player.DisplayName}",
            player.ShortBadge,
            maxCards: 2,
            player.ExactCards,
            allocated,
            fifoReplace: true);

        var dialog = new BoardPickerWindow(pickerVm) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            player.SetExactHand(pickerVm.SelectedCards);
            return true;
        }

        return false;
    }

    private void OpenPostflopBoardPicker_Click(object sender, RoutedEventArgs e)
    {
        OpenPostflopStreetPicker("Flop");
    }

    private void OpenPostflopFlopPicker_Click(object sender, RoutedEventArgs e)
    {
        OpenPostflopStreetPicker("Flop");
    }

    private void OpenPostflopTurnPicker_Click(object sender, RoutedEventArgs e)
    {
        OpenPostflopStreetPicker("Turn");
    }

    private void OpenPostflopRiverPicker_Click(object sender, RoutedEventArgs e)
    {
        OpenPostflopStreetPicker("River");
    }

    private void OpenPostflopStreetPicker(string street)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.Postflop.BoardText); } catch { current = []; }

        var allocated = new Dictionary<Card, string>(_viewModel.Postflop.GetAllocatedCards(excludeOwner: "Board"));

        if (street == "Turn" && current.Length >= 3)
        {
            // Keep Flop (0..2) and River (4 if present) blocked, pick 1 Turn card with FIFO replacement
            for (int i = 0; i < 3; i++) allocated[current[i]] = "Flop";
            if (current.Length >= 5) allocated[current[4]] = "River";
            var initTurn = current.Length >= 4 ? new[] { current[3] } : Array.Empty<Card>();

            var pickerVm = new UnifiedCardPickerViewModel(
                "Sélectionner la Turn · 1 carte",
                "Turn",
                maxCards: 1,
                initTurn,
                allocated,
                fifoReplace: true);

            if (new BoardPickerWindow(pickerVm) { Owner = this }.ShowDialog() == true)
            {
                var next = new List<Card>(current.Take(3));
                if (pickerVm.SelectedCards.Count == 1)
                {
                    next.Add(pickerVm.SelectedCards[0]);
                    if (current.Length >= 5) next.Add(current[4]);
                }

                _viewModel.Postflop.BoardText = string.Join(" ", next.Select(c => c.ToString()));
            }
            return;
        }

        if (street == "River" && current.Length >= 4)
        {
            // Keep Flop+Turn (0..3) blocked, pick 1 River card with FIFO replacement
            for (int i = 0; i < 4; i++) allocated[current[i]] = i < 3 ? "Flop" : "Turn";
            var initRiver = current.Length >= 5 ? new[] { current[4] } : Array.Empty<Card>();

            var pickerVm = new UnifiedCardPickerViewModel(
                "Sélectionner la River · 1 carte",
                "River",
                maxCards: 1,
                initRiver,
                allocated,
                fifoReplace: true);

            if (new BoardPickerWindow(pickerVm) { Owner = this }.ShowDialog() == true)
            {
                var next = new List<Card>(current.Take(4));
                if (pickerVm.SelectedCards.Count == 1)
                {
                    next.Add(pickerVm.SelectedCards[0]);
                }

                _viewModel.Postflop.BoardText = string.Join(" ", next.Select(c => c.ToString()));
            }
            return;
        }

        if (street == "Flop")
        {
            // Preserve Turn & River if already set, and pick 3 Flop cards
            var tail = current.Skip(3).ToArray();
            foreach (var c in tail) allocated[c] = "Turn/River";

            var pickerVm = new UnifiedCardPickerViewModel(
                "Sélectionner le Flop · 3 cartes",
                "Flop",
                maxCards: 3,
                current.Take(3).ToArray(),
                allocated);

            if (new BoardPickerWindow(pickerVm) { Owner = this }.ShowDialog() == true)
            {
                var next = pickerVm.SelectedCards.Concat(tail);
                _viewModel.Postflop.BoardText = string.Join(" ", next.Select(c => c.ToString()));
            }
            return;
        }

        int maxAll = street == "Turn" ? 4 : 5;
        var fullPicker = new UnifiedCardPickerViewModel(
            $"Sélectionner le Board · {street}",
            "Board",
            maxCards: maxAll,
            current,
            allocated);

        if (new BoardPickerWindow(fullPicker) { Owner = this }.ShowDialog() == true)
        {
            _viewModel.Postflop.BoardText = fullPicker.SelectedCardsText;
        }
    }

    private void OpenPostflopMyCardsPicker_Click(object sender, RoutedEventArgs e)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.Postflop.MyCardsText); } catch { current = []; }

        var allocated = _viewModel.Postflop.GetAllocatedCards(excludeOwner: "Hero");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner mes 2 cartes · Hero Flop-E",
            "Hero",
            maxCards: 2,
            current,
            allocated,
            fifoReplace: true);

        if (new BoardPickerWindow(pickerVm) { Owner = this }.ShowDialog() == true)
        {
            _viewModel.Postflop.MyCardsText = pickerVm.SelectedCardsText;
        }
    }

    private void OpenEquitEDeadCardsPicker_Click(object sender, RoutedEventArgs e)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.DeadCardsText); } catch { current = []; }

        var allocated = _viewModel.GetAllocatedCardsForEquitE(excludeOwner: "Mort");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner les cartes mortes · Equit-E, max 6",
            "Mort",
            maxCards: 6,
            current,
            allocated);

        if (new BoardPickerWindow(pickerVm) { Owner = this }.ShowDialog() == true)
        {
            _viewModel.DeadCardsText = pickerVm.SelectedCardsText;
        }
    }

    private void PostflopCategory_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PostflopCategoryViewModel item })
        {
            _isDraggingCategories = true;
            _dragToggledCategoryKeys.Clear();
            _dragToggledCategoryKeys.Add(item.Key);
            _lastCategoryDragPos = e.GetPosition(LeftCategoriesHost);
            LeftCategoriesHost.CaptureMouse();
            _viewModel.Postflop.BeginCategoryDrag(item);
            e.Handled = true;
        }
    }

    private void PostflopCategory_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PostflopCategoryViewModel item })
        {
            _viewModel.Postflop.ToggleIsolateCategory(item);
            e.Handled = true;
        }
    }

    private void LeftCategoriesHost_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingCategories)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndCategoryDrag();
            return;
        }

        Point currPos = e.GetPosition(LeftCategoriesHost);
        Point prevPos = _lastCategoryDragPos ?? currPos;

        var hitBoxes = CollectVisibleCategoryHitBoxes();
        if (hitBoxes.Count > 0)
        {
            double dx = currPos.X - prevPos.X;
            double dy = currPos.Y - prevPos.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int samples = Math.Max(1, (int)Math.Ceiling(dist / 2.5));

            for (int s = 0; s <= samples; s++)
            {
                double t = (double)s / samples;
                var pt = new Point(prevPos.X + dx * t, prevPos.Y + dy * t);

                for (int k = 0; k < hitBoxes.Count; k++)
                {
                    var (cat, rect) = hitBoxes[k];
                    if (rect.Contains(pt))
                    {
                        if (_dragToggledCategoryKeys.Add(cat.Key))
                        {
                            _viewModel.Postflop.ContinueCategoryDrag(cat);
                        }
                        break;
                    }
                }
            }
        }

        _lastCategoryDragPos = currPos;
    }

    private void LeftCategoriesHost_LostMouseCapture(object sender, MouseEventArgs e)
    {
        EndCategoryDrag();
    }

    private void EndCategoryDrag()
    {
        if (!_isDraggingCategories && !_dragToggledCategoryKeys.Any()) return;

        _isDraggingCategories = false;
        _lastCategoryDragPos = null;
        _dragToggledCategoryKeys.Clear();
        if (LeftCategoriesHost.IsMouseCaptured)
        {
            LeftCategoriesHost.ReleaseMouseCapture();
        }

        _viewModel.Postflop.EndFilterDrag();
    }

    private List<(PostflopCategoryViewModel Item, Rect Bounds)> CollectVisibleCategoryHitBoxes()
    {
        var result = new List<(PostflopCategoryViewModel, Rect)>(24);

        void CollectFrom(ItemsControl list)
        {
            if (!list.IsVisible) return;

            for (int i = 0; i < list.Items.Count; i++)
            {
                if (list.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container ||
                    !container.IsVisible ||
                    list.Items[i] is not PostflopCategoryViewModel cat)
                {
                    continue;
                }

                var topLeft = container.TransformToAncestor(LeftCategoriesHost).Transform(new Point(0, 0));
                result.Add((cat, new Rect(topLeft, new Size(container.ActualWidth, container.ActualHeight))));
            }
        }

        CollectFrom(MadeHandsItemsControl);
        CollectFrom(DrawsItemsControl);
        return result;
    }

    private void PostflopCategory_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PostflopCategoryViewModel item } && !_isDraggingCategories)
        {
            _viewModel.Postflop.HoverCategory(item);
        }
    }

    private void PostflopCategory_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_isDraggingCategories)
        {
            _viewModel.Postflop.HoverCategory(null);
        }
    }

    private void ColorFilterRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement row || row.DataContext is not ColorFilterSlotViewModel slot)
        {
            return;
        }

        if (HasAncestor<Button>(e.OriginalSource as DependencyObject))
        {
            return;
        }

        bool clickedTextBox = HasAncestor<TextBox>(e.OriginalSource as DependencyObject);
        if (!clickedTextBox)
        {
            Keyboard.ClearFocus();
            _viewModel.Postflop.ToggleColorFilter(slot.Index, allowDeactivate: true);
            e.Handled = true;
            return;
        }

        // Clicking inside the auto-sized TextBox focuses renaming and ensures the filter is active
        _viewModel.Postflop.ToggleColorFilter(slot.Index, allowDeactivate: false);
    }

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        var current = start;
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private static bool HasAncestor<T>(DependencyObject? start) where T : DependencyObject =>
        FindAncestor<T>(start) is not null;

    private void OpenPostflopExactHandPicker_Click(object sender, RoutedEventArgs e)
    {
        OpenPostflopExactHandPickerDialog();
    }

    private void OpenShortcutsHelp_Click(object sender, RoutedEventArgs e)
    {
        new ShortcutsHelpWindow { Owner = this }.ShowDialog();
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow(_viewModel.CurrentSettings) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _viewModel.ApplySettings(dlg.ResultSettings);
        }
    }

    private bool OpenPostflopExactHandPickerDialog()
    {
        var allocated = _viewModel.Postflop.GetAllocatedCards(excludeOwner: "Main");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner la main exacte · Flop-E",
            "Main",
            maxCards: 2,
            _viewModel.Postflop.ExactCards,
            allocated,
            fifoReplace: true);

        var dialog = new BoardPickerWindow(pickerVm) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.Postflop.SetExactHand(pickerVm.SelectedCards);
            return true;
        }

        return false;
    }

    private void CopyFlopERange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn)
        {
            CopyWithButtonFeedback(btn, _viewModel.Postflop.RangeText);
        }
    }

    private void CopyEquitEPlayerRange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PlayerSlotViewModel slot } btn)
        {
            CopyWithButtonFeedback(btn, slot.RangeText);
        }
    }

    private void CopyWithButtonFeedback(Button button, string? text)
    {
        try
        {
            Clipboard.SetText(text ?? string.Empty);
        }
        catch
        {
            return;
        }

        if (_copyFeedbackTimers.TryGetValue(button, out var existing))
        {
            existing.Stop();
        }

        button.Tag = "Copied";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            button.Tag = null;
            _copyFeedbackTimers.Remove(button);
        };
        _copyFeedbackTimers[button] = timer;
        timer.Start();
    }
}
