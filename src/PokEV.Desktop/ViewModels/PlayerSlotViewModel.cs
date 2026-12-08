using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

public sealed class PlayerSlotViewModel : ObservableObject
{
    private static readonly Color[] PlayerAccentColors =
    [
        Color.FromRgb(0x25, 0x63, 0xEB), // Blue
        Color.FromRgb(0x05, 0x96, 0x69), // Emerald
        Color.FromRgb(0xD9, 0x77, 0x06), // Amber
        Color.FromRgb(0x7C, 0x3A, 0xED), // Purple
        Color.FromRgb(0xDC, 0x26, 0x26), // Rose
        Color.FromRgb(0x08, 0x91, 0xB2), // Cyan
    ];

    private readonly Action<PlayerSlotViewModel> _onRangeChanged;
    private readonly Action<PlayerSlotViewModel> _onAutoSelectionChanged;

    private int _index;
    private string _rangeText;
    private HandRange _parsedRange = HandRange.Empty;
    private bool _isValid = true;
    private string? _validationError;
    private int _availableCombosAfterRemoval;
    private double _availableWeightAfterRemoval;
    private double _equity;
    private double _winRate;
    private double _tieRate;
    private bool _hasResult;
    private bool _isTarget;

    private bool _isAutoMode;
    private bool _isModifiedAuto;
    private string? _autoOriginLabel;
    private bool _isExactHandMode;
    private Card[] _exactCards = [];
    private string _savedRangeBackup = string.Empty;

    private IReadOnlyList<string> _availablePositions = [];
    private string _selectedPosition = "BTN";
    private IReadOnlyList<string> _availableActions = [];
    private string _selectedAction = "Open Raise Standard";
    private bool _suppressAutoCallback;

    public PlayerSlotViewModel(
        int index,
        string initialRange,
        Action<PlayerSlotViewModel> onRangeChanged,
        Action<PlayerSlotViewModel> onAutoSelectionChanged,
        bool isAutoMode = false)
    {
        _index = index;
        _rangeText = initialRange;
        _savedRangeBackup = initialRange;
        _onRangeChanged = onRangeChanged;
        _onAutoSelectionChanged = onAutoSelectionChanged;
        _isAutoMode = isAutoMode;

        AccentBrush = new SolidColorBrush(PlayerAccentColors[index % PlayerAccentColors.Length]);
        AccentBrush.Freeze();
        ParseCurrentRange();
    }

    public int Index
    {
        get => _index;
        set
        {
            if (SetProperty(ref _index, value))
            {
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(ShortBadge));
                OnPropertyChanged(nameof(AutoRole));
                OnPropertyChanged(nameof(ActionLabel));
            }
        }
    }

    public string DisplayName => $"Joueur {Index + 1}";
    public string ShortBadge => $"J{Index + 1}";
    public AutoPlayerRole AutoRole => Index == 0 ? AutoPlayerRole.Opener : AutoPlayerRole.Defender;
    public string ActionLabel => AutoRole == AutoPlayerRole.Opener ? "Action :" : "Défense vs J1 :";
    public SolidColorBrush AccentBrush { get; }

    public bool IsTarget
    {
        get => _isTarget;
        set => SetProperty(ref _isTarget, value);
    }

    public bool IsExactHandMode
    {
        get => _isExactHandMode;
        set
        {
            if (SetProperty(ref _isExactHandMode, value))
            {
                OnPropertyChanged(nameof(IsRangeMode));
                OnPropertyChanged(nameof(ModeBadgeText));
                OnPropertyChanged(nameof(ExactCardSlots));

                if (value)
                {
                    if (!IsValid || _parsedRange.Count != 1)
                    {
                        _savedRangeBackup = _rangeText;
                    }

                    // If current text already parses as a single combo, adopt its 2 cards
                    if (Combo.TryParse(_rangeText, out var combo))
                    {
                        _exactCards = [combo.Card1, combo.Card2];
                    }
                    else if (_exactCards.Length == 2)
                    {
                        _rangeText = $"{_exactCards[0]}{_exactCards[1]}";
                        OnPropertyChanged(nameof(RangeText));
                        ParseCurrentRange();
                    }
                    else
                    {
                        _exactCards = [];
                        _rangeText = string.Empty;
                        OnPropertyChanged(nameof(RangeText));
                        ParseCurrentRange();
                    }
                }
                else
                {
                    // Restore previous range when returning to Range mode if text was an exact combo or empty
                    if (!string.IsNullOrWhiteSpace(_savedRangeBackup) &&
                        (string.IsNullOrWhiteSpace(_rangeText) || Combo.TryParse(_rangeText, out _)))
                    {
                        _rangeText = _savedRangeBackup;
                        OnPropertyChanged(nameof(RangeText));
                        ParseCurrentRange();
                    }
                }

                OnPropertyChanged(nameof(ExactCardSlots));
                _onRangeChanged(this);
            }
        }
    }

    public bool IsRangeMode => !IsExactHandMode;

    public IReadOnlyList<Card> ExactCards => _exactCards;

    public CardMask ExactHandMask =>
        _exactCards.Length == 2 ? CardMask.FromCards(_exactCards) : CardMask.Empty;

    public IReadOnlyList<BoardCardSlotViewModel> ExactCardSlots =>
    [
        new BoardCardSlotViewModel(0, _exactCards.Length >= 1 ? _exactCards[0] : null),
        new BoardCardSlotViewModel(1, _exactCards.Length >= 2 ? _exactCards[1] : null)
    ];

    public bool IsAutoMode
    {
        get => _isAutoMode;
        set
        {
            if (SetProperty(ref _isAutoMode, value))
            {
                if (value)
                {
                    IsExactHandMode = false;
                    _isModifiedAuto = false;
                    _autoOriginLabel = null;
                }

                OnPropertyChanged(nameof(IsCustomMode));
                OnPropertyChanged(nameof(ModeBadgeText));
                if (value && !_suppressAutoCallback)
                {
                    _onAutoSelectionChanged(this);
                }
            }
        }
    }

    public bool IsCustomMode => !IsAutoMode;

    public string ModeBadgeText
    {
        get
        {
            if (IsExactHandMode) return "Main exacte";
            if (IsAutoMode) return $"Auto · {SelectedPosition} {ShortenAction(SelectedAction)}";
            if (_isModifiedAuto && !string.IsNullOrEmpty(_autoOriginLabel))
            {
                return $"{_autoOriginLabel} (Personnalisé)";
            }

            return "Personnalisé";
        }
    }

    public IReadOnlyList<string> AvailablePositions
    {
        get => _availablePositions;
        private set => SetProperty(ref _availablePositions, value);
    }

    public string SelectedPosition
    {
        get => _selectedPosition;
        set
        {
            if (SetProperty(ref _selectedPosition, value) && IsAutoMode && !_suppressAutoCallback)
            {
                OnPropertyChanged(nameof(ModeBadgeText));
                _onAutoSelectionChanged(this);
            }
        }
    }

    public IReadOnlyList<string> AvailableActions
    {
        get => _availableActions;
        private set => SetProperty(ref _availableActions, value);
    }

    public string SelectedAction
    {
        get => _selectedAction;
        set
        {
            if (SetProperty(ref _selectedAction, value) && IsAutoMode && !_suppressAutoCallback)
            {
                OnPropertyChanged(nameof(ModeBadgeText));
                _onAutoSelectionChanged(this);
            }
        }
    }

    public string RangeText
    {
        get => _rangeText;
        set
        {
            if (SetProperty(ref _rangeText, value))
            {
                if (!IsExactHandMode)
                {
                    _savedRangeBackup = value;
                }

                ParseCurrentRange();
                _onRangeChanged(this);
            }
        }
    }

    public HandRange ParsedRange => _parsedRange;

    public bool IsValid
    {
        get => _isValid;
        private set => SetProperty(ref _isValid, value);
    }

    public string? ValidationError
    {
        get => _validationError;
        private set => SetProperty(ref _validationError, value);
    }

    public string ComboSummary
    {
        get
        {
            if (IsExactHandMode && _exactCards.Length < 2)
            {
                return "Sélectionnez 2 cartes";
            }

            if (!IsValid)
            {
                return ValidationError ?? "Syntaxe invalide";
            }

            if (_parsedRange.IsEmpty)
            {
                return "0 combo (vide)";
            }

            double pct = PercentageFormatter.ClampPercent(_parsedRange.TotalWeight / Combo.TotalCombos * 100.0);
            string pctText = PercentageFormatter.Format(pct);
            return _availableCombosAfterRemoval != _parsedRange.Count
                ? $"{_parsedRange.Count:N0} → {_availableCombosAfterRemoval:N0} combos ({pctText})"
                : $"{_parsedRange.Count:N0} combos ({pctText})";
        }
    }

    public double Equity { get => _equity; private set { if (SetProperty(ref _equity, value)) { OnPropertyChanged(nameof(EquityPercentText)); OnPropertyChanged(nameof(EquityBarFraction)); } } }
    public double WinRate { get => _winRate; private set { if (SetProperty(ref _winRate, value)) OnPropertyChanged(nameof(WinTieText)); } }
    public double TieRate { get => _tieRate; private set { if (SetProperty(ref _tieRate, value)) OnPropertyChanged(nameof(WinTieText)); } }
    public bool HasResult { get => _hasResult; private set { if (SetProperty(ref _hasResult, value)) { OnPropertyChanged(nameof(EquityPercentText)); OnPropertyChanged(nameof(WinTieText)); } } }

    public string EquityPercentText => HasResult ? PercentageFormatter.Format(Equity * 100.0) : "—";
    public double EquityBarFraction => HasResult ? Math.Clamp(Equity, 0.0, 1.0) : 0.0;
    public string WinTieText => HasResult ? $"Win {PercentageFormatter.Format(WinRate * 100.0)} · Tie {PercentageFormatter.Format(TieRate * 100.0)}" : string.Empty;

    public void SetExactHand(IReadOnlyList<Card> cards)
    {
        _exactCards = cards.Take(2).ToArray();
        _isExactHandMode = true;
        OnPropertyChanged(nameof(IsExactHandMode));
        OnPropertyChanged(nameof(IsRangeMode));
        OnPropertyChanged(nameof(ExactCardSlots));
        OnPropertyChanged(nameof(ModeBadgeText));

        string newText = _exactCards.Length == 2 ? $"{_exactCards[0]}{_exactCards[1]}" : string.Empty;
        _rangeText = newText;
        OnPropertyChanged(nameof(RangeText));
        ParseCurrentRange();
        _onRangeChanged(this);
    }

    /// <summary>
    /// Applies a manual range edit (e.g. via live 13x13 matrix or slider).
    /// If currently in Auto mode, transitions cleanly to a hybrid "(Personnalisé)" state without resetting the grid.
    /// </summary>
    public void ApplyManualRangeEdit(string newText)
    {
        if (IsExactHandMode)
        {
            _isExactHandMode = false;
            OnPropertyChanged(nameof(IsExactHandMode));
            OnPropertyChanged(nameof(IsRangeMode));
        }

        if (IsAutoMode)
        {
            _autoOriginLabel = $"{SelectedPosition} {ShortenAction(SelectedAction)}";
            _isModifiedAuto = true;
            _isAutoMode = false;
            OnPropertyChanged(nameof(IsAutoMode));
            OnPropertyChanged(nameof(IsCustomMode));
        }

        OnPropertyChanged(nameof(ModeBadgeText));
        RangeText = newText;
    }

    public void SwitchToPureCustomMode()
    {
        if (IsAutoMode)
        {
            _autoOriginLabel = $"{SelectedPosition} {ShortenAction(SelectedAction)}";
            _isModifiedAuto = true;
            _isAutoMode = false;
            OnPropertyChanged(nameof(IsAutoMode));
            OnPropertyChanged(nameof(IsCustomMode));
            OnPropertyChanged(nameof(ModeBadgeText));
        }
    }

    public void ConfigureAutoOptions(GameFormat format, string? preferredPosition = null, string? preferredAction = null)
    {
        _suppressAutoCallback = true;
        try
        {
            var positions = AutoRangeLibrary.GetPositions(format, AutoRole);
            var actions = AutoRangeLibrary.GetActions(AutoRole);
            AvailablePositions = positions;
            AvailableActions = actions;

            string targetPos = preferredPosition ?? SelectedPosition;
            SelectedPosition = positions.Contains(targetPos)
                ? targetPos
                : (AutoRole == AutoPlayerRole.Opener ? positions[Math.Min(positions.Count - 1, 2)] : positions[^1]);

            string targetAct = preferredAction ?? SelectedAction;
            SelectedAction = actions.Contains(targetAct) ? targetAct : actions[0];
            OnPropertyChanged(nameof(ModeBadgeText));
        }
        finally
        {
            _suppressAutoCallback = false;
        }
    }

    public void ApplyAutoRange(GameFormat format, int stackBb, AutoRangeLibrary library)
    {
        if (!IsAutoMode) return;
        _isModifiedAuto = false;
        _autoOriginLabel = null;
        OnPropertyChanged(nameof(ModeBadgeText));
        RangeText = library.ResolveRangeText(format, stackBb, AutoRole, SelectedPosition, SelectedAction);
    }

    public void UpdateBoardRemoval(CardMask deadMask)
    {
        if (!IsValid || _parsedRange.IsEmpty)
        {
            _availableCombosAfterRemoval = 0;
            _availableWeightAfterRemoval = 0;
        }
        else
        {
            var filtered = _parsedRange.ApplyCardRemoval(deadMask);
            _availableCombosAfterRemoval = filtered.Count;
            _availableWeightAfterRemoval = filtered.TotalWeight;
        }

        OnPropertyChanged(nameof(ComboSummary));
    }

    public void ApplyEquityResult(PlayerEquity equity)
    {
        Equity = equity.Equity;
        WinRate = equity.WinRate;
        TieRate = equity.TieRate;
        _availableCombosAfterRemoval = equity.AvailableCombos;
        _availableWeightAfterRemoval = equity.AvailableWeight;
        HasResult = true;
        OnPropertyChanged(nameof(ComboSummary));
    }

    public void ClearResult()
    {
        HasResult = false;
        Equity = 0;
        WinRate = 0;
        TieRate = 0;
    }

    private static string ShortenAction(string action) =>
        action switch
        {
            "Open Raise Standard" => "Open",
            "Push / All-in" => "Push",
            _ => action
        };

    private void ParseCurrentRange()
    {
        try
        {
            _parsedRange = RangeParser.Parse(_rangeText);
            IsValid = true;
            ValidationError = null;
            _availableCombosAfterRemoval = _parsedRange.Count;
            _availableWeightAfterRemoval = _parsedRange.TotalWeight;
        }
        catch (RangeParseException ex)
        {
            _parsedRange = HandRange.Empty;
            IsValid = false;
            ValidationError = ex.Message;
            _availableCombosAfterRemoval = 0;
            _availableWeightAfterRemoval = 0;
        }

        OnPropertyChanged(nameof(ComboSummary));
    }
}
