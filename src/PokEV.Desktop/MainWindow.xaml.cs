using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PokEV.Desktop.ViewModels;
using PokEV.Desktop.Views;
using PokEV.Engine.Cards;

namespace PokEV.Desktop;

public partial class MainWindow : Window
{
    private const double CompactBreakpointWidth = 1040.0;
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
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
            case Key.D1:
            case Key.NumPad1:
                _viewModel.IsEquitEMode = false;
                e.Handled = true;
                break;

            case Key.D2:
            case Key.NumPad2:
                _viewModel.IsEquitEMode = true;
                e.Handled = true;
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
        Card[] current;
        try { current = Card.ParseCards(_viewModel.Postflop.BoardText); } catch { current = []; }

        var allocated = _viewModel.Postflop.GetAllocatedCards(excludeOwner: "Board");
        var pickerVm = new UnifiedCardPickerViewModel(
            "Sélectionner le Board (Flop-E)",
            "Board",
            maxCards: 5,
            current,
            allocated);

        var dialog = new BoardPickerWindow(pickerVm) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.Postflop.BoardText = pickerVm.SelectedCardsText;
        }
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
