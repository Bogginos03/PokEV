using System.Collections.ObjectModel;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;

namespace PokEV.Desktop.ViewModels;

public sealed class DeckCardViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isDisabled;
    private string _assignedBadge = string.Empty;

    public DeckCardViewModel(Card card)
    {
        Card = card;
        Label = card.ToString();
        SuitSymbol = card.Suit switch
        {
            Suit.Spades => "♠",
            Suit.Hearts => "♥",
            Suit.Diamonds => "♦",
            _ => "♣"
        };
        RankText = Card.RankToChar(card.Rank).ToString();

        var suitColor = card.Suit switch
        {
            Suit.Hearts => System.Windows.Media.Color.FromRgb(0xDC, 0x26, 0x26),
            Suit.Diamonds => System.Windows.Media.Color.FromRgb(0x25, 0x63, 0xEB),
            Suit.Clubs => System.Windows.Media.Color.FromRgb(0x05, 0x96, 0x69),
            _ => System.Windows.Media.Color.FromRgb(0x0F, 0x17, 0x2A)
        };
        SuitBrush = new System.Windows.Media.SolidColorBrush(suitColor);
        SuitBrush.Freeze();
    }

    public Card Card { get; }
    public string Label { get; }
    public string RankText { get; }
    public string SuitSymbol { get; }
    public System.Windows.Media.SolidColorBrush SuitBrush { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsDisabled
    {
        get => _isDisabled;
        set => SetProperty(ref _isDisabled, value);
    }

    public string AssignedBadge
    {
        get => _assignedBadge;
        set
        {
            if (SetProperty(ref _assignedBadge, value))
            {
                OnPropertyChanged(nameof(HasBadge));
            }
        }
    }

    public bool HasBadge => !string.IsNullOrEmpty(AssignedBadge);
}

/// <summary>
/// Unified 52-card selector with explicit blocker badges (J1, J2, Board, Mort)
/// and FIFO 2-card replacement when picking exact hands.
/// </summary>
public sealed class UnifiedCardPickerViewModel : ObservableObject
{
    private readonly List<Card> _selectedCards = new(5);
    private readonly Dictionary<Card, DeckCardViewModel> _cardLookup = new(52);
    private readonly int _maxCards;
    private readonly string _targetLabel;
    private readonly bool _fifoReplace;

    public UnifiedCardPickerViewModel(
        string windowTitle,
        string targetLabel,
        int maxCards,
        IReadOnlyList<Card> initialSelectedCards,
        IReadOnlyDictionary<Card, string> blockedCardsWithBadges,
        bool? fifoReplace = null)
    {
        WindowTitle = windowTitle;
        _targetLabel = targetLabel;
        _maxCards = maxCards;
        _fifoReplace = fifoReplace ?? (maxCards == 2);

        foreach (var c in initialSelectedCards)
        {
            if (_selectedCards.Count < maxCards && !blockedCardsWithBadges.ContainsKey(c))
            {
                _selectedCards.Add(c);
            }
        }

        Cards = new ObservableCollection<DeckCardViewModel>();
        Suit[] suits = [Suit.Spades, Suit.Hearts, Suit.Diamonds, Suit.Clubs];
        foreach (var suit in suits)
        {
            for (int r = (int)Rank.Ace; r >= (int)Rank.Two; r--)
            {
                var card = new Card((Rank)r, suit);
                bool isBlocked = blockedCardsWithBadges.TryGetValue(card, out string? ownerBadge);
                bool isSelected = _selectedCards.Contains(card);

                var cardVm = new DeckCardViewModel(card)
                {
                    IsSelected = isSelected,
                    IsDisabled = isBlocked,
                    AssignedBadge = isBlocked ? (ownerBadge ?? "Bloqué") : (isSelected ? _targetLabel : string.Empty)
                };
                Cards.Add(cardVm);
                _cardLookup[card] = cardVm;
            }
        }

        ToggleCardCommand = new RelayCommand<DeckCardViewModel>(ToggleCard);
        ClearCommand = new RelayCommand(Clear);
    }

    public string WindowTitle { get; }
    public ObservableCollection<DeckCardViewModel> Cards { get; }
    public RelayCommand<DeckCardViewModel> ToggleCardCommand { get; }
    public RelayCommand ClearCommand { get; }

    public IReadOnlyList<Card> SelectedCards => _selectedCards;

    public string SelectedCardsText => string.Join(" ", _selectedCards.Select(c => c.ToString()));

    public string SelectionSummary =>
        $"{_targetLabel} — {_selectedCards.Count} / {_maxCards} cartes : {(string.IsNullOrEmpty(SelectedCardsText) ? "aucune" : SelectedCardsText)}";

    public string HelperHint =>
        _fifoReplace
            ? "Cliquez sur une nouvelle carte quand 2 cartes sont déjà choisies pour remplacer automatiquement la plus ancienne (sans effacer)."
            : "Les cartes déjà assignées ailleurs (J1, J2, Board) sont grisées et marquées pour éviter tout doublon.";

    private void ToggleCard(DeckCardViewModel? vm)
    {
        if (vm is null || vm.IsDisabled)
        {
            return;
        }

        if (vm.IsSelected)
        {
            _selectedCards.Remove(vm.Card);
            vm.IsSelected = false;
            vm.AssignedBadge = string.Empty;
        }
        else if (_selectedCards.Count < _maxCards)
        {
            _selectedCards.Add(vm.Card);
            vm.IsSelected = true;
            vm.AssignedBadge = _targetLabel;
        }
        else if (_fifoReplace && _maxCards > 0)
        {
            var oldest = _selectedCards[0];
            _selectedCards.RemoveAt(0);
            if (_cardLookup.TryGetValue(oldest, out var oldestVm))
            {
                oldestVm.IsSelected = false;
                oldestVm.AssignedBadge = string.Empty;
            }

            _selectedCards.Add(vm.Card);
            vm.IsSelected = true;
            vm.AssignedBadge = _targetLabel;
        }

        OnPropertyChanged(nameof(SelectedCardsText));
        OnPropertyChanged(nameof(SelectionSummary));
    }

    private void Clear()
    {
        _selectedCards.Clear();
        foreach (var c in Cards)
        {
            if (!c.IsDisabled)
            {
                c.IsSelected = false;
                c.AssignedBadge = string.Empty;
            }
        }

        OnPropertyChanged(nameof(SelectedCardsText));
        OnPropertyChanged(nameof(SelectionSummary));
    }
}
