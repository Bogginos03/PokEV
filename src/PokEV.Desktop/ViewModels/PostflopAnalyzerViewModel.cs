using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

public sealed class BoardTextureChipViewModel : ObservableObject
{
    private bool _isSelected;

    public BoardTextureChipViewModel(BoardPreset preset)
    {
        Preset = preset;
    }

    public BoardPreset Preset { get; }
    public string Id => Preset.Id;
    public string Name => Preset.Name;
    public string ToolTipText => $"{Preset.DetailedExplanation} ({Preset.ExamplesText})";

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class PostflopCategoryViewModel : ObservableObject
{
    private bool _isSelected;

    public PostflopCategoryViewModel(PostflopCategoryResult model)
    {
        Model = model;
        var color = (Color)ColorConverter.ConvertFromString(model.AccentColorHex);
        AccentBrush = new SolidColorBrush(color);
        AccentBrush.Freeze();
    }

    public PostflopCategoryResult Model { get; }
    public string Key => Model.Key;
    public string Label => Model.Label;
    public string Tooltip => Model.Tooltip;
    public int ComboCount => Model.ComboCount;
    public double WeightedCombos => Model.WeightedCombos;
    public double Percentage => Model.Percentage;
    public double BarFraction => Math.Clamp(Model.Percentage / 100.0, 0.0, 1.0);
    public string PercentageText => PercentageFormatter.Format(Model.Percentage);
    public string CombosText => $"{Model.WeightedCombos:0.#} c.";
    public SolidColorBrush AccentBrush { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class PreflopStatItemViewModel
{
    public PreflopStatItemViewModel(PreflopStatItem model)
    {
        Model = model;
        var color = (Color)ColorConverter.ConvertFromString(model.AccentColorHex);
        AccentBrush = new SolidColorBrush(color);
        AccentBrush.Freeze();
    }

    public PreflopStatItem Model { get; }
    public string Label => Model.Label;
    public string Tooltip => Model.Tooltip;
    public double Percentage => Model.Percentage;
    public double BarFraction => Math.Clamp(Model.Percentage / 100.0, 0.0, 1.0);
    public string PercentageText => PercentageFormatter.Format(Model.Percentage);
    public SolidColorBrush AccentBrush { get; }
}

public sealed class PostflopAnalyzerViewModel : ObservableObject
{
    private string _boardText = string.Empty;
    private string _deadCardsText = string.Empty;
    private string _rangeText = "TT+, AJs+, KQo, 50%:A5s";
    private string _savedRangeBackup = "TT+, AJs+, KQo, 50%:A5s";
    private bool _isExactHandMode;
    private Card[] _exactCards = [];
    private string _boardError = string.Empty;
    private string _rangeError = string.Empty;
    private string _cardRemovalBadge = "0 → 0 combos";
    private string _statusText = "Analyse Flop-E prête.";
    private string? _selectedCategoryKey;
    private HandRange _baseParsedRange = HandRange.Empty;
    private HandRange _filteredRange = HandRange.Empty;
    private bool _suppressMatrixSync;
    private bool _suppressTextureClearOnBoardSet;

    private BoardPreset? _activeTexturePreset;
    private BoardTextureAnalysisResult? _lastTextureResult;

    private bool _isEmptyBoardMode = true;
    private bool _isTextureMode;
    private string _globalFlopHitText = "—";
    private string _averageEquityVsRandomText = "—";
    private string _preflopModeBadge = "Statistiques sur 19 600 flops";

    private string _activeTextureTitle = string.Empty;
    private string _activeTextureExplanation = string.Empty;
    private string _activeTextureBadge = string.Empty;

    private GridLength _dnaStrongWidth = new(25, GridUnitType.Star);
    private GridLength _dnaMediumWidth = new(25, GridUnitType.Star);
    private GridLength _dnaDrawsWidth = new(25, GridUnitType.Star);
    private GridLength _dnaAirWidth = new(25, GridUnitType.Star);
    private string _dnaStrongLabel = "Mains fortes : 0.000 %";
    private string _dnaMediumLabel = "Moyennes : 0.000 %";
    private string _dnaDrawsLabel = "Tirages : 0.000 %";
    private string _dnaAirLabel = "Air : 0.000 %";

    public PostflopAnalyzerViewModel()
    {
        MadeHands = new ObservableCollection<PostflopCategoryViewModel>();
        Draws = new ObservableCollection<PostflopCategoryViewModel>();
        PreflopFlopFrequencies = new ObservableCollection<PreflopStatItemViewModel>();
        PreflopRiverProjections = new ObservableCollection<PreflopStatItemViewModel>();

        MatrixController = new InteractiveMatrixViewModel();
        MatrixController.AttachEditorTarget(OnMatrixEditedByUser);
        BoardPresets = PresetBoards.All.Select(p => new BoardTextureChipViewModel(p)).ToList();

        ClearBoardCommand = new RelayCommand(ClearBoardAndTexture);
        RandomBoardCommand = new RelayCommand(DrawRandomBoardStep);
        RandomFlopCommand = new RelayCommand(DrawRandomFlop);
        RandomTurnCommand = new RelayCommand(DrawRandomTurn);
        RandomRiverCommand = new RelayCommand(DrawRandomRiver);
        RandomFullBoardCommand = new RelayCommand(DrawFullBoard);
        ApplyBoardPresetCommand = new RelayCommand<object>(ApplyBoardPreset);
        DrawExampleFromTextureCommand = new RelayCommand(DrawExampleFromActiveTexture);
        SelectCategoryCommand = new RelayCommand<PostflopCategoryViewModel>(ToggleCategoryFilter);
        ClearFilterCommand = new RelayCommand(ClearCategoryFilter);
        ApplyPresetCommand = new RelayCommand<PresetItemViewModel>(p =>
        {
            if (p is not null)
            {
                IsExactHandMode = false;
                RangeText = p.RangeText;
            }
        });

        Analyze();
        MatrixController.ResetHistory(_rangeText);
    }

    public ObservableCollection<PostflopCategoryViewModel> MadeHands { get; }
    public ObservableCollection<PostflopCategoryViewModel> Draws { get; }
    public ObservableCollection<PreflopStatItemViewModel> PreflopFlopFrequencies { get; }
    public ObservableCollection<PreflopStatItemViewModel> PreflopRiverProjections { get; }
    public InteractiveMatrixViewModel MatrixController { get; }
    public IReadOnlyList<BoardTextureChipViewModel> BoardPresets { get; }

    public RelayCommand ClearBoardCommand { get; }
    public RelayCommand RandomBoardCommand { get; }
    public RelayCommand RandomFlopCommand { get; }
    public RelayCommand RandomTurnCommand { get; }
    public RelayCommand RandomRiverCommand { get; }
    public RelayCommand RandomFullBoardCommand { get; }
    public RelayCommand<object> ApplyBoardPresetCommand { get; }
    public RelayCommand DrawExampleFromTextureCommand { get; }
    public RelayCommand<PostflopCategoryViewModel> SelectCategoryCommand { get; }
    public RelayCommand ClearFilterCommand { get; }
    public RelayCommand<PresetItemViewModel> ApplyPresetCommand { get; }

    public bool IsExactHandMode
    {
        get => _isExactHandMode;
        set
        {
            if (SetProperty(ref _isExactHandMode, value))
            {
                OnPropertyChanged(nameof(IsRangeMode));
                OnPropertyChanged(nameof(ExactCardSlots));

                if (value)
                {
                    if (!Combo.TryParse(_rangeText, out _))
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
                    }
                    else
                    {
                        _exactCards = [];
                        _rangeText = string.Empty;
                        OnPropertyChanged(nameof(RangeText));
                    }
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(_savedRangeBackup) &&
                        (string.IsNullOrWhiteSpace(_rangeText) || Combo.TryParse(_rangeText, out _)))
                    {
                        _rangeText = _savedRangeBackup;
                        OnPropertyChanged(nameof(RangeText));
                    }
                }

                OnPropertyChanged(nameof(ExactCardSlots));
                Analyze();
            }
        }
    }

    public bool IsRangeMode => !IsExactHandMode;
    public IReadOnlyList<Card> ExactCards => _exactCards;

    public IReadOnlyList<BoardCardSlotViewModel> ExactCardSlots =>
    [
        new BoardCardSlotViewModel(0, _exactCards.Length >= 1 ? _exactCards[0] : null),
        new BoardCardSlotViewModel(1, _exactCards.Length >= 2 ? _exactCards[1] : null)
    ];

    public string BoardText
    {
        get => _boardText;
        set
        {
            if (!_suppressTextureClearOnBoardSet && _activeTexturePreset is not null)
            {
                SetActiveTexturePreset(null);
            }

            if (SetProperty(ref _boardText, value))
            {
                NotifyBoardSlotProperties();
                Analyze();
            }
        }
    }

    public string DeadCardsText
    {
        get => _deadCardsText;
        set
        {
            if (SetProperty(ref _deadCardsText, value))
            {
                Analyze();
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

                Analyze();
            }
        }
    }

    public string BoardError { get => _boardError; private set => SetProperty(ref _boardError, value); }
    public string RangeError { get => _rangeError; private set => SetProperty(ref _rangeError, value); }
    public string CardRemovalBadge { get => _cardRemovalBadge; private set => SetProperty(ref _cardRemovalBadge, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

    public bool IsEmptyBoardMode
    {
        get => _isEmptyBoardMode;
        private set
        {
            if (SetProperty(ref _isEmptyBoardMode, value))
            {
                OnPropertyChanged(nameof(IsSpecificBoardMode));
                OnPropertyChanged(nameof(IsExactBoardMode));
                OnPropertyChanged(nameof(BoardModeBadgeText));
            }
        }
    }

    public bool IsTextureMode
    {
        get => _isTextureMode;
        private set
        {
            if (SetProperty(ref _isTextureMode, value))
            {
                OnPropertyChanged(nameof(IsExactBoardMode));
                OnPropertyChanged(nameof(BoardModeBadgeText));
            }
        }
    }

    public bool IsSpecificBoardMode => !IsEmptyBoardMode;
    public bool IsExactBoardMode => !IsEmptyBoardMode && !IsTextureMode;

    public string BoardModeBadgeText =>
        IsTextureMode
            ? "Mode Texture de Flop · Range de boards"
            : (IsEmptyBoardMode ? "Mode Board Vide · Statistiques globales" : "Mode Board Précis · Cartes réelles");

    public string ActiveTextureTitle { get => _activeTextureTitle; private set => SetProperty(ref _activeTextureTitle, value); }
    public string ActiveTextureExplanation { get => _activeTextureExplanation; private set => SetProperty(ref _activeTextureExplanation, value); }
    public string ActiveTextureBadge { get => _activeTextureBadge; private set => SetProperty(ref _activeTextureBadge, value); }

    public string GlobalFlopHitText { get => _globalFlopHitText; private set => SetProperty(ref _globalFlopHitText, value); }
    public string AverageEquityVsRandomText { get => _averageEquityVsRandomText; private set => SetProperty(ref _averageEquityVsRandomText, value); }
    public string PreflopModeBadge { get => _preflopModeBadge; private set => SetProperty(ref _preflopModeBadge, value); }

    public bool HasCategoryFilter => !string.IsNullOrEmpty(_selectedCategoryKey);

    public IReadOnlyList<BoardCardSlotViewModel> BoardSlots => BoardCardSlotViewModel.BuildSlots(BoardText);
    public IReadOnlyList<BoardCardSlotViewModel> FlopSlots => BoardSlots.Take(3).ToArray();
    public BoardCardSlotViewModel TurnSlot => BoardSlots[3];
    public BoardCardSlotViewModel RiverSlot => BoardSlots[4];

    public GridLength DnaStrongWidth { get => _dnaStrongWidth; private set => SetProperty(ref _dnaStrongWidth, value); }
    public GridLength DnaMediumWidth { get => _dnaMediumWidth; private set => SetProperty(ref _dnaMediumWidth, value); }
    public GridLength DnaDrawsWidth { get => _dnaDrawsWidth; private set => SetProperty(ref _dnaDrawsWidth, value); }
    public GridLength DnaAirWidth { get => _dnaAirWidth; private set => SetProperty(ref _dnaAirWidth, value); }

    public string DnaStrongLabel { get => _dnaStrongLabel; private set => SetProperty(ref _dnaStrongLabel, value); }
    public string DnaMediumLabel { get => _dnaMediumLabel; private set => SetProperty(ref _dnaMediumLabel, value); }
    public string DnaDrawsLabel { get => _dnaDrawsLabel; private set => SetProperty(ref _dnaDrawsLabel, value); }
    public string DnaAirLabel { get => _dnaAirLabel; private set => SetProperty(ref _dnaAirLabel, value); }

    public void SetExactHand(IReadOnlyList<Card> cards)
    {
        _exactCards = cards.Take(2).ToArray();
        _isExactHandMode = true;
        OnPropertyChanged(nameof(IsExactHandMode));
        OnPropertyChanged(nameof(IsRangeMode));
        OnPropertyChanged(nameof(ExactCardSlots));

        _rangeText = _exactCards.Length == 2 ? $"{_exactCards[0]}{_exactCards[1]}" : string.Empty;
        OnPropertyChanged(nameof(RangeText));
        Analyze();
    }

    public IReadOnlyDictionary<Card, string> GetAllocatedCards(string? excludeOwner)
    {
        var map = new Dictionary<Card, string>();

        if (!string.Equals(excludeOwner, "Board", StringComparison.Ordinal))
        {
            try
            {
                foreach (var c in Card.ParseCards(BoardText)) map[c] = "Board";
            }
            catch { }
        }

        if (!string.Equals(excludeOwner, "Main", StringComparison.Ordinal) && IsExactHandMode)
        {
            foreach (var c in _exactCards) map.TryAdd(c, "Main");
        }

        if (!string.Equals(excludeOwner, "Mort", StringComparison.Ordinal))
        {
            try
            {
                foreach (var c in Card.ParseCards(DeadCardsText)) map.TryAdd(c, "Mort");
            }
            catch { }
        }

        return map;
    }

    public void DrawRandomBoardStep()
    {
        SetActiveTexturePreset(null);
        Card[] current = ParseBoardSafe();
        var next = BoardGenerator.DrawRandomStep(current, GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    public void DrawRandomFlop()
    {
        SetActiveTexturePreset(null);
        var next = BoardGenerator.DrawRandomFlop(GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    public void DrawRandomTurn()
    {
        SetActiveTexturePreset(null);
        var next = BoardGenerator.DrawRandomTurn(ParseBoardSafe(), GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    public void DrawRandomRiver()
    {
        SetActiveTexturePreset(null);
        var next = BoardGenerator.DrawRandomRiver(ParseBoardSafe(), GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    public void DrawFullBoard()
    {
        SetActiveTexturePreset(null);
        var next = BoardGenerator.DrawFullBoard(ParseBoardSafe(), GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    public void ClearBoardAndTexture()
    {
        SetActiveTexturePreset(null);
        if (string.IsNullOrEmpty(BoardText))
        {
            Analyze();
        }
        else
        {
            BoardText = string.Empty;
        }
    }

    private void ApplyBoardPreset(object? parameter)
    {
        BoardPreset? preset = parameter switch
        {
            BoardTextureChipViewModel chip => chip.Preset,
            BoardPreset p => p,
            _ => null
        };
        if (preset is null) return;

        // Toggle off if clicking the already active texture
        if (_activeTexturePreset?.Id == preset.Id)
        {
            ClearBoardAndTexture();
            return;
        }

        SetActiveTexturePreset(preset);
        _suppressTextureClearOnBoardSet = true;
        try
        {
            if (!string.IsNullOrEmpty(_boardText))
            {
                _boardText = string.Empty;
                OnPropertyChanged(nameof(BoardText));
                NotifyBoardSlotProperties();
            }
        }
        finally
        {
            _suppressTextureClearOnBoardSet = false;
        }

        Analyze();
    }

    private void DrawExampleFromActiveTexture()
    {
        if (_activeTexturePreset is null)
        {
            DrawRandomFlop();
            return;
        }

        var preset = _activeTexturePreset;
        try
        {
            var sample = BoardGenerator.DrawRandomFlopForPreset(preset.Id, GetBlockedCardsForBoard());
            SetActiveTexturePreset(null);
            BoardText = string.Join(" ", sample.Select(c => c.ToString()));
        }
        catch (Exception ex)
        {
            BoardError = ex.Message;
        }
    }

    private void SetActiveTexturePreset(BoardPreset? preset)
    {
        _activeTexturePreset = preset;
        _lastTextureResult = null;
        foreach (var chip in BoardPresets)
        {
            chip.IsSelected = preset is not null && chip.Id == preset.Id;
        }

        if (preset is null)
        {
            IsTextureMode = false;
            ActiveTextureTitle = string.Empty;
            ActiveTextureExplanation = string.Empty;
            ActiveTextureBadge = string.Empty;
        }
        else
        {
            IsTextureMode = true;
            ActiveTextureTitle = $"Texture active : {preset.Name}";
            ActiveTextureExplanation = $"{preset.DetailedExplanation} ({preset.ExamplesText})";
        }
    }

    private Card[] ParseBoardSafe()
    {
        try { return Card.ParseCards(BoardText); } catch { return []; }
    }

    private void NotifyBoardSlotProperties()
    {
        OnPropertyChanged(nameof(BoardSlots));
        OnPropertyChanged(nameof(FlopSlots));
        OnPropertyChanged(nameof(TurnSlot));
        OnPropertyChanged(nameof(RiverSlot));
    }

    private Card[] GetBlockedCardsForBoard()
    {
        var list = new List<Card>(16);
        try { list.AddRange(Card.ParseCards(DeadCardsText)); } catch { }

        if (IsExactHandMode)
        {
            foreach (var c in _exactCards)
            {
                if (!list.Contains(c)) list.Add(c);
            }
        }

        return [.. list];
    }

    public void HandleEscape()
    {
        if (HasCategoryFilter)
        {
            ClearCategoryFilter();
        }
        else
        {
            ClearBoardAndTexture();
        }
    }

    public void Analyze()
    {
        try
        {
            _baseParsedRange = RangeParser.Parse(RangeText);
            RangeError = _baseParsedRange.IsEmpty
                ? (IsExactHandMode ? "Sélectionnez 2 cartes pour votre main." : "Range vide.")
                : string.Empty;
        }
        catch (Exception ex)
        {
            _baseParsedRange = HandRange.Empty;
            RangeError = ex.Message;
            MadeHands.Clear();
            Draws.Clear();
            PreflopFlopFrequencies.Clear();
            PreflopRiverProjections.Clear();
            CardRemovalBadge = "0 → 0 combos";
            if (!_suppressMatrixSync)
            {
                MatrixController.DisplayEditableRange(HandRange.Empty, RangeText, "Range invalide");
            }

            return;
        }

        Card[] board;
        Card[] dead;
        try
        {
            board = Card.ParseCards(BoardText);
            dead = Card.ParseCards(DeadCardsText);

            var bMask = CardMask.FromCards(board);
            var dMask = CardMask.FromCards(dead);
            if (bMask.Overlaps(dMask))
            {
                BoardError = "Le board et les cartes mortes se chevauchent.";
                return;
            }

            if (IsExactHandMode && _exactCards.Length == 2)
            {
                var handMask = CardMask.FromCards(_exactCards);
                if (handMask.Overlaps(bMask) || handMask.Overlaps(dMask))
                {
                    BoardError = "Doublon détecté : une carte de la main exacte est aussi sur le board ou dans les cartes mortes.";
                    return;
                }
            }

            BoardError = string.Empty;
        }
        catch (Exception ex)
        {
            BoardError = ex.Message;
            return;
        }

        if (_baseParsedRange.IsEmpty)
        {
            IsEmptyBoardMode = board.Length == 0 && _activeTexturePreset is null;
            CardRemovalBadge = "0 → 0 combos";
            if (!_suppressMatrixSync)
            {
                MatrixController.DisplayEditableRange(HandRange.Empty, RangeText, "Matrice 13×13 (vide)");
            }

            return;
        }

        // CASE T: TEXTURE RANGE MODE (Aggregated across all matching flops)
        if (_activeTexturePreset is not null)
        {
            IsEmptyBoardMode = false;
            IsTextureMode = true;

            var texResult = BoardTextureAnalyzer.Analyze(_baseParsedRange, _activeTexturePreset, dead);
            _lastTextureResult = texResult;
            _filteredRange = _baseParsedRange.ApplyCardRemoval(CardMask.FromCards(dead));

            ActiveTextureBadge = $"{texResult.ValidFlopsEvaluated:N0} flops analysés";
            CardRemovalBadge = $"Moy. {texResult.AverageAvailableCombos:0.#} / {texResult.OriginalCombos:N0} combos (-{PercentageFormatter.Format(texResult.AverageBlockedPercentage)})";

            UpdateRangeDna(texResult.RangeDna);
            PopulateCategoryCollections(texResult.MadeHands, texResult.Draws);
            UpdateMatrixDisplay();

            StatusText = $"Flop-E (Texture {_activeTexturePreset.Name}) · moyenne sur {texResult.ValidFlopsEvaluated:N0} flops · {_filteredRange.Count:N0} combos actifs.";
            return;
        }

        // CASE A: EMPTY BOARD -> Global Flop Hit + River Projections + Average Equity
        if (board.Length == 0)
        {
            IsEmptyBoardMode = true;
            IsTextureMode = false;
            _lastTextureResult = null;
            _selectedCategoryKey = null;
            OnPropertyChanged(nameof(HasCategoryFilter));

            var preflop = PreflopStatsAnalyzer.Analyze(_baseParsedRange, dead);
            _filteredRange = _baseParsedRange.ApplyCardRemoval(CardMask.FromCards(dead));

            CardRemovalBadge = preflop.OriginalCombos != preflop.AvailableCombos
                ? $"{preflop.OriginalCombos:N0} → {preflop.AvailableCombos:N0} combos (dead cards)"
                : $"{preflop.AvailableCombos:N0} combos actifs (paquet de {52 - dead.Length} cartes)";

            GlobalFlopHitText = PercentageFormatter.Format(preflop.GlobalFlopHitPct);
            AverageEquityVsRandomText = PercentageFormatter.Format(preflop.AverageShowdownEquityVsRandomPct);
            PreflopModeBadge = preflop.IsExactFlop
                ? $"Calcul exact ({(preflop.AvailableCombos == 1 ? "19 600" : $"{preflop.AvailableCombos} × C(50,3)")} flops · bloqueurs inclus)"
                : "Simulation statistique pondérée (bloqueurs inclus)";

            PreflopFlopFrequencies.Clear();
            foreach (var item in preflop.FlopFrequencies) PreflopFlopFrequencies.Add(new PreflopStatItemViewModel(item));

            PreflopRiverProjections.Clear();
            foreach (var item in preflop.RiverProjections) PreflopRiverProjections.Add(new PreflopStatItemViewModel(item));

            MadeHands.Clear();
            Draws.Clear();
            StatusText = $"Flop-E (Sans board) · {preflop.AvailableCombos:N0} combos · Équité moy. {AverageEquityVsRandomText}";
            UpdateMatrixDisplay();
            return;
        }

        if (board.Length is < 3 or > 5)
        {
            IsEmptyBoardMode = false;
            IsTextureMode = false;
            BoardError = "Entrez 0 carte (analyse statistique globale) ou 3, 4, 5 cartes (Flop / Turn / River).";
            MadeHands.Clear();
            Draws.Clear();
            _filteredRange = _baseParsedRange;
            UpdateMatrixDisplay();
            return;
        }

        // CASE B: SPECIFIC BOARD (3, 4, or 5 cards)
        IsEmptyBoardMode = false;
        IsTextureMode = false;
        _lastTextureResult = null;
        var result = PostflopAnalyzer.Analyze(_baseParsedRange, board, dead);
        _filteredRange = _baseParsedRange.ApplyCardRemoval(CardMask.FromCards(board) | CardMask.FromCards(dead));

        CardRemovalBadge = result.BlockedCombos > 0
            ? $"{result.OriginalCombos:N0} → {result.AvailableCombos:N0} combos (-{result.BlockedCombos} bloqués · -{PercentageFormatter.Format(result.BlockedPercentage)})"
            : $"{result.AvailableCombos:N0} → {result.AvailableCombos:N0} combos (0 bloqué)";

        UpdateRangeDna(result.RangeDna);
        PopulateCategoryCollections(result.MadeHands, result.Draws);

        UpdateMatrixDisplay();
        string street = board.Length switch { 3 => "Flop", 4 => "Turn", _ => "River" };
        StatusText = $"Flop-E ({street}) · {result.AvailableCombos:N0} combos actifs (poids {result.AvailableWeight:0.#}) après Card Removal.";
    }

    private void PopulateCategoryCollections(
        IReadOnlyList<PostflopCategoryResult> madeHands,
        IReadOnlyList<PostflopCategoryResult> draws)
    {
        MadeHands.Clear();
        foreach (var item in madeHands)
        {
            MadeHands.Add(new PostflopCategoryViewModel(item)
            {
                IsSelected = string.Equals(_selectedCategoryKey, item.Key, StringComparison.Ordinal)
            });
        }

        Draws.Clear();
        foreach (var item in draws)
        {
            Draws.Add(new PostflopCategoryViewModel(item)
            {
                IsSelected = string.Equals(_selectedCategoryKey, item.Key, StringComparison.Ordinal)
            });
        }
    }

    private void OnMatrixEditedByUser(string newRangeText)
    {
        if (IsExactHandMode)
        {
            _isExactHandMode = false;
            OnPropertyChanged(nameof(IsExactHandMode));
            OnPropertyChanged(nameof(IsRangeMode));
            OnPropertyChanged(nameof(ExactCardSlots));
        }

        _suppressMatrixSync = true;
        RangeText = newRangeText;
        _suppressMatrixSync = false;
    }

    private void UpdateMatrixDisplay()
    {
        if (!IsEmptyBoardMode && !string.IsNullOrEmpty(_selectedCategoryKey))
        {
            var match = MadeHands.FirstOrDefault(m => m.Key == _selectedCategoryKey)
                     ?? Draws.FirstOrDefault(d => d.Key == _selectedCategoryKey);

            if (match is null || match.Model.MatchingCombos.Count == 0)
            {
                MatrixController.DisplayFilteredOverlay(HandRange.Empty, $"Filtre : {match?.Label ?? _selectedCategoryKey} (0 combo)");
                return;
            }

            HandRange subset;
            if (IsTextureMode && _lastTextureResult is not null &&
                _lastTextureResult.CategoryOverlays.TryGetValue(_selectedCategoryKey, out var weightedCombos))
            {
                subset = HandRange.FromCombos(weightedCombos);
            }
            else
            {
                subset = HandRange.FromCombos(match.Model.MatchingCombos.Select(c =>
                {
                    double w = _filteredRange.GetWeight(c);
                    return new WeightedCombo(c, w > 0 ? w : 1.0);
                }));
            }

            MatrixController.DisplayFilteredOverlay(subset, $"Filtre : {match.Label} ({match.PercentageText})");
            return;
        }

        if (!_suppressMatrixSync)
        {
            string title = IsExactHandMode && _exactCards.Length == 2
                ? $"Main exacte ({_exactCards[0]}{_exactCards[1]})"
                : (IsTextureMode && _activeTexturePreset is not null
                    ? $"Matrice 13×13 (Texture : {_activeTexturePreset.Name})"
                    : (IsEmptyBoardMode ? "Matrice 13×13 (éditable en direct)" : "Matrice 13×13 (après Card Removal)"));

            MatrixController.DisplayEditableRange(_filteredRange, _rangeText, title, recordHistory: false);
        }
    }

    private void UpdateRangeDna(RangeDnaSummary dna)
    {
        DnaStrongWidth = new GridLength(Math.Max(dna.StrongHandsPct, 0.001), GridUnitType.Star);
        DnaMediumWidth = new GridLength(Math.Max(dna.MediumHandsPct, 0.001), GridUnitType.Star);
        DnaDrawsWidth = new GridLength(Math.Max(dna.PureDrawsPct, 0.001), GridUnitType.Star);
        DnaAirWidth = new GridLength(Math.Max(dna.AirPct, 0.001), GridUnitType.Star);

        DnaStrongLabel = $"Mains fortes / Nuts : {PercentageFormatter.Format(dna.StrongHandsPct)}";
        DnaMediumLabel = $"Mains moyennes : {PercentageFormatter.Format(dna.MediumHandsPct)}";
        DnaDrawsLabel = $"Tirages purs : {PercentageFormatter.Format(dna.PureDrawsPct)}";
        DnaAirLabel = $"Air / Hauteur : {PercentageFormatter.Format(dna.AirPct)}";
    }

    private void ToggleCategoryFilter(PostflopCategoryViewModel? item)
    {
        if (item is null) return;
        _selectedCategoryKey = string.Equals(_selectedCategoryKey, item.Key, StringComparison.Ordinal) ? null : item.Key;

        foreach (var m in MadeHands) m.IsSelected = m.Key == _selectedCategoryKey;
        foreach (var d in Draws) d.IsSelected = d.Key == _selectedCategoryKey;
        OnPropertyChanged(nameof(HasCategoryFilter));
        UpdateMatrixDisplay();
    }

    private void ClearCategoryFilter()
    {
        _selectedCategoryKey = null;
        foreach (var m in MadeHands) m.IsSelected = false;
        foreach (var d in Draws) d.IsSelected = false;
        OnPropertyChanged(nameof(HasCategoryFilter));
        UpdateMatrixDisplay();
    }
}
