using System.Collections.ObjectModel;
using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

public sealed class PositionPillViewModel : ObservableObject
{
    private bool _isSelected;

    public PositionPillViewModel(string label, bool isSelected)
    {
        Label = label;
        _isSelected = isSelected;
    }

    public string Label { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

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
    private readonly Action<PlayerSlotViewModel, string> _onPositionSelected;
    private readonly Action? _onPaintStrokeCompleted;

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
    private bool _canRemove;

    private bool _isPositionCustomized;
    private bool _isExactHandMode;
    private Card[] _exactCards = [];
    private string _savedRangeBackup = string.Empty;

    private IReadOnlyList<string> _availablePositions = [];
    private string _selectedPosition = "BTN";
    private bool _suppressCustomFlag;
    private bool _suppressMatrixSync;

    public PlayerSlotViewModel(
        int index,
        string initialRange,
        Action<PlayerSlotViewModel> onRangeChanged,
        Action<PlayerSlotViewModel, string> onPositionSelected,
        Func<PlayerSlotViewModel, CardMask>? getBlockedCards = null,
        Action? onPaintStrokeCompleted = null)
    {
        _index = index;
        _rangeText = initialRange;
        _savedRangeBackup = initialRange;
        _onRangeChanged = onRangeChanged;
        _onPositionSelected = onPositionSelected;
        _onPaintStrokeCompleted = onPaintStrokeCompleted;

        PositionPills = new ObservableCollection<PositionPillViewModel>();
        SelectPositionCommand = new RelayCommand<string>(SelectPosition);

        AccentBrush = new SolidColorBrush(PlayerAccentColors[index % PlayerAccentColors.Length]);
        AccentBrush.Freeze();

        Matrix = new InteractiveMatrixViewModel
        {
            ShowSummaryBadge = false,
            ShowHeaderTitle = false
        };
        Matrix.AttachEditorTarget(OnMatrixEdited);
        if (getBlockedCards is not null)
        {
            Matrix.AttachBlockedCardsProvider(() => getBlockedCards(this));
        }
        Matrix.PaintStrokeCompleted += () => _onPaintStrokeCompleted?.Invoke();

        ParseCurrentRange();
        SyncMatrix(resetHistory: true);
    }

    public InteractiveMatrixViewModel Matrix { get; }

    public bool CanRemove
    {
        get => _canRemove;
        set => SetProperty(ref _canRemove, value);
    }

    public string MatrixHeaderTitle => $"{DisplayName} · {ModeBadgeText}";

    public int Index
    {
        get => _index;
        set
        {
            if (SetProperty(ref _index, value))
            {
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(ShortBadge));
            }
        }
    }

    public string DisplayName => $"Joueur {Index + 1}";
    public string ShortBadge => $"J{Index + 1}";
    public SolidColorBrush AccentBrush { get; }

    public ObservableCollection<PositionPillViewModel> PositionPills { get; }
    public RelayCommand<string> SelectPositionCommand { get; }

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
                SyncPositionPills();

                if (value)
                {
                    if (!IsValid || _parsedRange.Count != 1)
                    {
                        _savedRangeBackup = _rangeText;
                    }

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
    public bool IsPositionCustomized => _isPositionCustomized;

    public IReadOnlyList<Card> ExactCards => _exactCards;

    public CardMask ExactHandMask =>
        _exactCards.Length == 2 ? CardMask.FromCards(_exactCards) : CardMask.Empty;

    public IReadOnlyList<BoardCardSlotViewModel> ExactCardSlots =>
    [
        new BoardCardSlotViewModel(0, _exactCards.Length >= 1 ? _exactCards[0] : null),
        new BoardCardSlotViewModel(1, _exactCards.Length >= 2 ? _exactCards[1] : null)
    ];

    public string ModeBadgeText
    {
        get
        {
            if (IsExactHandMode) return $"Main exacte · {SelectedPosition}";
            if (_isPositionCustomized) return $"{SelectedPosition} · Modifié";
            return SelectedPosition;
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
        private set
        {
            if (SetProperty(ref _selectedPosition, value))
            {
                OnPropertyChanged(nameof(ModeBadgeText));
                OnPropertyChanged(nameof(MatrixHeaderTitle));
                Matrix.UpdateTitleOnly(MatrixHeaderTitle);
                SyncPositionPills();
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
                    if (!_suppressCustomFlag && !_isPositionCustomized)
                    {
                        _isPositionCustomized = true;
                        OnPropertyChanged(nameof(ModeBadgeText));
                        OnPropertyChanged(nameof(MatrixHeaderTitle));
                    }
                }

                ParseCurrentRange();
                if (!_suppressMatrixSync)
                {
                    SyncMatrix(resetHistory: false);
                }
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
                return "0 combo";
            }

            double pct = PercentageFormatter.ClampPercent(_parsedRange.TotalWeight / Combo.TotalCombos * 100.0);
            string pctText = PercentageFormatter.Format(pct);
            return _availableCombosAfterRemoval != _parsedRange.Count
                ? $"{_parsedRange.Count:N0} → {_availableCombosAfterRemoval:N0} combos · {pctText}"
                : $"{_parsedRange.Count:N0} combos · {pctText}";
        }
    }

    public double Equity { get => _equity; private set { if (SetProperty(ref _equity, value)) { OnPropertyChanged(nameof(EquityPercentText)); OnPropertyChanged(nameof(EquityBarFraction)); } } }
    public double WinRate { get => _winRate; private set { if (SetProperty(ref _winRate, value)) OnPropertyChanged(nameof(WinTieText)); } }
    public double TieRate { get => _tieRate; private set { if (SetProperty(ref _tieRate, value)) OnPropertyChanged(nameof(WinTieText)); } }
    public bool HasResult { get => _hasResult; private set { if (SetProperty(ref _hasResult, value)) { OnPropertyChanged(nameof(EquityPercentText)); OnPropertyChanged(nameof(WinTieText)); } } }

    public string EquityPercentText => HasResult ? PercentageFormatter.Format(Equity * 100.0) : "—";
    public double EquityBarFraction => HasResult ? Math.Clamp(Equity, 0.0, 1.0) : 0.0;
    public string WinTieText => HasResult ? $"Win {PercentageFormatter.Format(WinRate * 100.0)} · Tie {PercentageFormatter.Format(TieRate * 100.0)}" : string.Empty;

    public void SelectPosition(string? position)
    {
        if (string.IsNullOrWhiteSpace(position)) return;

        // Preserve 2 exact cards & ExactHandMode when switching seat position (contextual update only)
        _selectedPosition = position;
        if (!IsExactHandMode)
        {
            _isPositionCustomized = false;
        }

        OnPropertyChanged(nameof(SelectedPosition));
        OnPropertyChanged(nameof(ModeBadgeText));
        SyncPositionPills();

        _onPositionSelected(this, position);
    }

    public void UpdateSavedPositionRangeBackup(string standardRange)
    {
        _savedRangeBackup = standardRange;
    }

    public void ConfigurePositions(GameFormat format, string? preferredPosition = null)
    {
        var positions = AutoRangeLibrary.GetStandardPositions(format);
        AvailablePositions = positions;

        string targetPos = preferredPosition ?? SelectedPosition;
        if (!positions.Contains(targetPos))
        {
            targetPos = Index == 0 ? "BTN" : "BB";
            if (!positions.Contains(targetPos)) targetPos = positions[0];
        }

        _selectedPosition = targetPos;
        OnPropertyChanged(nameof(SelectedPosition));
        OnPropertyChanged(nameof(ModeBadgeText));

        PositionPills.Clear();
        foreach (var p in positions)
        {
            PositionPills.Add(new PositionPillViewModel(p, IsRangeMode && string.Equals(p, targetPos, StringComparison.Ordinal)));
        }
    }

    public void LoadStandardPositionRange(GameFormat format, int stackBb, AutoRangeLibrary library)
    {
        if (IsExactHandMode) return;
        _isPositionCustomized = false;
        OnPropertyChanged(nameof(ModeBadgeText));
        SyncPositionPills();
        _suppressCustomFlag = true;
        try
        {
            RangeText = library.ResolveStandardPositionRangeText(format, stackBb, SelectedPosition);
        }
        finally
        {
            _suppressCustomFlag = false;
        }
    }

    public void SetExactHand(IReadOnlyList<Card> cards)
    {
        _exactCards = cards.Take(2).ToArray();
        _isExactHandMode = true;
        OnPropertyChanged(nameof(IsExactHandMode));
        OnPropertyChanged(nameof(IsRangeMode));
        OnPropertyChanged(nameof(ExactCardSlots));
        OnPropertyChanged(nameof(ModeBadgeText));
        OnPropertyChanged(nameof(MatrixHeaderTitle));
        SyncPositionPills();

        string newText = _exactCards.Length == 2 ? $"{_exactCards[0]}{_exactCards[1]}" : string.Empty;
        _rangeText = newText;
        OnPropertyChanged(nameof(RangeText));
        ParseCurrentRange();
        SyncMatrix(resetHistory: false);
        _onRangeChanged(this);
    }

    private void OnMatrixEdited(string newRangeText)
    {
        _suppressMatrixSync = true;
        try
        {
            ApplyManualRangeEdit(newRangeText);
        }
        finally
        {
            _suppressMatrixSync = false;
        }

        Matrix.UpdateTitleOnly(MatrixHeaderTitle);
    }

    public void SyncMatrix(bool resetHistory)
    {
        if (resetHistory)
        {
            Matrix.ResetHistory(_rangeText);
        }

        Matrix.DisplayEditableRange(
            _parsedRange,
            _rangeText,
            MatrixHeaderTitle,
            recordHistory: false,
            syncSlider: !Matrix.IsApplyingSliderInterval);

        if (Matrix.IsComboPopoverOpen)
        {
            Matrix.RefreshComboPopoverStates();
        }
    }

    /// <summary>
    /// Applies a manual range edit from the 13x13 matrix, strength slider, or text box
    /// while preserving editability on the fly.
    /// </summary>
    public void ApplyManualRangeEdit(string newText)
    {
        if (_isExactHandMode)
        {
            _isExactHandMode = false;
            OnPropertyChanged(nameof(IsExactHandMode));
            OnPropertyChanged(nameof(IsRangeMode));
            OnPropertyChanged(nameof(ExactCardSlots));
        }

        _isPositionCustomized = true;
        OnPropertyChanged(nameof(ModeBadgeText));
        OnPropertyChanged(nameof(MatrixHeaderTitle));
        SyncPositionPills();
        RangeText = newText;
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
        if (!_suppressMatrixSync)
        {
            SyncMatrix(resetHistory: false);
        }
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

    private void SyncPositionPills()
    {
        foreach (var pill in PositionPills)
        {
            pill.IsSelected = string.Equals(pill.Label, SelectedPosition, StringComparison.Ordinal);
        }
    }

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
