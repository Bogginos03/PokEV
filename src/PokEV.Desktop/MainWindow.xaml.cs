using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PokEV.Desktop.ViewModels;
using PokEV.Desktop.Views;
using PokEV.Engine.Cards;

namespace PokEV.Desktop;

public partial class MainWindow : Window
{
    private const double CompactBreakpointWidth = 1040.0;
    private readonly MainViewModel _viewModel;
    private bool _isDraggingCategories;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        PreviewMouseLeftButtonUp += (_, _) => _isDraggingCategories = false;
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

            EquitGapCol.Width = new GridLength(0);
            EquitRightCol.Width = new GridLength(0);
            EquitRowGap.Height = new GridLength(12);
            EquitBottomRow.Height = GridLength.Auto;
            Grid.SetRow(EquitRightPanel, 2);
            Grid.SetColumn(EquitRightPanel, 0);
        }
        else
        {
            FlopGapCol.Width = new GridLength(14);
            FlopRightCol.Width = new GridLength(1, GridUnitType.Star);
            FlopRowGap.Height = new GridLength(0);
            FlopBottomRow.Height = new GridLength(0);
            Grid.SetRow(FlopRightPanel, 0);
            Grid.SetColumn(FlopRightPanel, 2);

            EquitGapCol.Width = new GridLength(14);
            EquitRightCol.Width = new GridLength(1, GridUnitType.Star);
            EquitRowGap.Height = new GridLength(0);
            EquitBottomRow.Height = new GridLength(0);
            Grid.SetRow(EquitRightPanel, 0);
            Grid.SetColumn(EquitRightPanel, 2);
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
                _viewModel.IsEquitEMode = !_viewModel.IsEquitEMode;
                e.Handled = true;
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

    private void SetCustomMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PlayerSlotViewModel player })
        {
            player.IsExactHandMode = false;
            player.SwitchToPureCustomMode();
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

    private void OpenRangeEditorForPlayer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PlayerSlotViewModel player }) return;

        OpenRangeEditor(player.RangeText, player.DisplayName, resultText =>
        {
            player.ApplyManualRangeEdit(resultText);
        });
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
    }

    private void OpenBoardPicker_Click(object sender, RoutedEventArgs e)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.BoardText); } catch { current = []; }

        var allocated = _viewModel.GetAllocatedCardsForEquitE(excludeOwner: "Board");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner le Board (Equit-E)",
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
                "Sélectionner la Turn (1 carte)",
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
                "Sélectionner la River (1 carte)",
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
                "Sélectionner le Flop (3 cartes)",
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
            $"Sélectionner le Board ({street})",
            "Board",
            maxCards: maxAll,
            current,
            allocated);

        if (new BoardPickerWindow(fullPicker) { Owner = this }.ShowDialog() == true)
        {
            _viewModel.Postflop.BoardText = fullPicker.SelectedCardsText;
        }
    }

    private void OpenPostflopDeadCardsPicker_Click(object sender, RoutedEventArgs e)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.Postflop.DeadCardsText); } catch { current = []; }

        var allocated = _viewModel.Postflop.GetAllocatedCards(excludeOwner: "Mort");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner les cartes mortes (Flop-E, max 6)",
            "Mort",
            maxCards: 6,
            current,
            allocated);

        if (new BoardPickerWindow(pickerVm) { Owner = this }.ShowDialog() == true)
        {
            _viewModel.Postflop.DeadCardsText = pickerVm.SelectedCardsText;
        }
    }

    private void OpenEquitEDeadCardsPicker_Click(object sender, RoutedEventArgs e)
    {
        Card[] current;
        try { current = Card.ParseCards(_viewModel.DeadCardsText); } catch { current = []; }

        var allocated = _viewModel.GetAllocatedCardsForEquitE(excludeOwner: "Mort");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner les cartes mortes (Equit-E, max 6)",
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
            _viewModel.Postflop.BeginCategoryDrag(item);
            e.Handled = true;
        }
    }

    private void PostflopCategory_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PostflopCategoryViewModel item })
        {
            if (_isDraggingCategories && e.LeftButton == MouseButtonState.Pressed)
            {
                _viewModel.Postflop.ContinueCategoryDrag(item);
            }
            else
            {
                _viewModel.Postflop.HoverCategory(item);
            }
        }
    }

    private void PostflopCategory_MouseLeave(object sender, MouseEventArgs e)
    {
        _viewModel.Postflop.HoverCategory(null);
    }

    private void ColorFilterRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ColorFilterSlotViewModel slot })
        {
            return;
        }

        if (HasAncestor<Button>(e.OriginalSource as DependencyObject))
        {
            return;
        }

        // Clicking inside the editable TextBox ensures the filter is active for naming without toggling it off
        bool clickedNameBox = HasAncestor<TextBox>(e.OriginalSource as DependencyObject);
        _viewModel.Postflop.ToggleColorFilter(slot.Index, allowDeactivate: !clickedNameBox);
    }

    private static bool HasAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        var current = start;
        while (current is not null)
        {
            if (current is T) return true;
            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private void OpenPostflopExactHandPicker_Click(object sender, RoutedEventArgs e)
    {
        OpenPostflopExactHandPickerDialog();
    }

    private bool OpenPostflopExactHandPickerDialog()
    {
        var allocated = _viewModel.Postflop.GetAllocatedCards(excludeOwner: "Main");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner la main exacte (Flop-E)",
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
}
