using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using PokEV.Desktop.Controls;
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

public sealed class ColorFilterSlotViewModel : ObservableObject
{
    private string _name;
    private bool _isActive;
    private bool _isReversed;
    private double _percentage;
    private int _comboCount;
    private double _weightedCombos;
    private bool _hasSelections;

    public ColorFilterSlotViewModel(int index, string defaultName, Color color, Action onNameChanged)
    {
        Index = index;
        _name = defaultName;
        Color = color;
        ShortcutLabel = $"{index + 1}";

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Brush = brush;

        var tint = new SolidColorBrush(Color.FromArgb(0x22, color.R, color.G, color.B));
        tint.Freeze();
        SoftBackgroundBrush = tint;

        _onNameChanged = onNameChanged;
    }

    private readonly Action _onNameChanged;

    public int Index { get; }
    public Color Color { get; }
    public SolidColorBrush Brush { get; }
    public SolidColorBrush SoftBackgroundBrush { get; }
    public string ShortcutLabel { get; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                OnPropertyChanged(nameof(IsNameEmpty));
                OnPropertyChanged(nameof(DisplayLabel));
                _onNameChanged();
            }
        }
    }

    public bool IsNameEmpty => string.IsNullOrWhiteSpace(Name);
    public string DisplayLabel => string.IsNullOrWhiteSpace(Name) ? $"Filtre {ShortcutLabel}" : Name;

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public bool IsReversed
    {
        get => _isReversed;
        set => SetProperty(ref _isReversed, value);
    }

    public double Percentage
    {
        get => _percentage;
        private set
        {
            if (SetProperty(ref _percentage, value))
            {
                OnPropertyChanged(nameof(PercentageText));
            }
        }
    }

    public int ComboCount
    {
        get => _comboCount;
        private set => SetProperty(ref _comboCount, value);
    }

    public double WeightedCombos
    {
        get => _weightedCombos;
        private set
        {
            if (SetProperty(ref _weightedCombos, value))
            {
                OnPropertyChanged(nameof(CombosText));
            }
        }
    }

    public bool HasSelections
    {
        get => _hasSelections;
        private set => SetProperty(ref _hasSelections, value);
    }

    public string PercentageText => PercentageFormatter.Format(Percentage);
    public string CombosText => $"{WeightedCombos:0.#} c.";

    public void UpdateStats(double percentage, int comboCount, double weightedCombos, bool isReversed, bool hasSelections)
    {
        Percentage = percentage;
        ComboCount = comboCount;
        WeightedCombos = weightedCombos;
        IsReversed = isReversed;
        HasSelections = hasSelections;
    }
}

public sealed class PostflopCategoryViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isHoverHighlighted;
    private string _hoverBadgeText = string.Empty;
    private Brush? _activeFilterBrush;
    private Brush? _activeFilterSoftBrush;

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

    public Brush? ActiveFilterBrush
    {
        get => _activeFilterBrush;
        set => SetProperty(ref _activeFilterBrush, value);
    }

    public Brush? ActiveFilterSoftBrush
    {
        get => _activeFilterSoftBrush;
        set => SetProperty(ref _activeFilterSoftBrush, value);
    }

    public bool IsHoverHighlighted
    {
        get => _isHoverHighlighted;
        set => SetProperty(ref _isHoverHighlighted, value);
    }

    public string HoverBadgeText
    {
        get => _hoverBadgeText;
        set
        {
            if (SetProperty(ref _hoverBadgeText, value))
            {
                OnPropertyChanged(nameof(HasHoverBadge));
            }
        }
    }

    public bool HasHoverBadge => !string.IsNullOrEmpty(HoverBadgeText);
}

public sealed class PreflopStatItemViewModel : ObservableObject
{
    private bool _isHoverHighlighted;
    private string _hoverBadgeText = string.Empty;

    public PreflopStatItemViewModel(PreflopStatItem model)
    {
        Model = model;
        var color = (Color)ColorConverter.ConvertFromString(model.AccentColorHex);
        AccentBrush = new SolidColorBrush(color);
        AccentBrush.Freeze();
    }

    public PreflopStatItem Model { get; }
    public string Key => Model.Key;
    public string Label => Model.Label;
    public string Tooltip => Model.Tooltip;
    public double Percentage => Model.Percentage;
    public double BarFraction => Math.Clamp(Model.Percentage / 100.0, 0.0, 1.0);
    public string PercentageText => PercentageFormatter.Format(Model.Percentage);
    public string CombosText => $"{Model.WeightedCombos:0.#} c.";
    public SolidColorBrush AccentBrush { get; }

    public bool IsHoverHighlighted
    {
        get => _isHoverHighlighted;
        set => SetProperty(ref _isHoverHighlighted, value);
    }

    public string HoverBadgeText
    {
        get => _hoverBadgeText;
        set
        {
            if (SetProperty(ref _hoverBadgeText, value))
            {
                OnPropertyChanged(nameof(HasHoverBadge));
            }
        }
    }

    public bool HasHoverBadge => !string.IsNullOrEmpty(HoverBadgeText);
}

public sealed class PostflopAnalyzerViewModel : ObservableObject
{
    private sealed class StreetFilterSlotData
    {
        public HashSet<string> SelectedCategories { get; } = new(StringComparer.Ordinal);
        public HashSet<short> ManualIncluded { get; } = [];
        public HashSet<short> ManualExcluded { get; } = [];
        public bool IsReversed { get; set; }

        public bool HasAny => SelectedCategories.Count > 0 || ManualIncluded.Count > 0 || ManualExcluded.Count > 0 || IsReversed;

        public void Clear()
        {
            SelectedCategories.Clear();
            ManualIncluded.Clear();
            ManualExcluded.Clear();
            IsReversed = false;
        }
    }

    private sealed class StreetPipelineSnapshot
    {
        public HandRange InputRange { get; init; } = HandRange.Empty;
        public IReadOnlyList<PostflopCategoryResult> MadeHands { get; init; } = [];
        public IReadOnlyList<PostflopCategoryResult> Draws { get; init; } = [];
        public IReadOnlyList<PreflopStatItem> RiverProjections { get; init; } = [];
        public RangeDnaSummary RangeDna { get; init; } = new(0, 0, 0, 0, 0, 0, 0, 0);
        public StreetFilterResult? FilterResult { get; set; }
    }

    private static readonly Color[] FilterPalette =
    [
        Color.FromRgb(0x25, 0x63, 0xEB), // 1: Bleu
        Color.FromRgb(0x05, 0x96, 0x69), // 2: Vert
        Color.FromRgb(0xD9, 0x77, 0x06), // 3: Ambre
        Color.FromRgb(0x7C, 0x3A, 0xED), // 4: Violet
        Color.FromRgb(0xDC, 0x26, 0x26)  // 5: Rouge
    ];

    private static readonly string[] DefaultFilterNames = ["", "", "", "", ""];
    private static readonly Brush GrayPieBrush = CreateFrozenBrush(0xCB, 0xD5, 0xE1);

    private readonly Dictionary<string, PreflopStatsResult> _emptyHoverCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (BoardTextureAnalysisResult Tex, IReadOnlyList<PreflopStatItem> River)> _textureHoverCache = new(StringComparer.Ordinal);
    private readonly StreetFilterSlotData[][] _streetFilters;
    private readonly StreetPipelineSnapshot?[] _streetSnapshots = new StreetPipelineSnapshot?[3];

    private string _boardText = string.Empty;
    private string _deadCardsText = string.Empty;
    private string _rangeText;
    private string _savedRangeBackup;
    private string _lastSyncedRangeText;
    private int _previousBoardCount;
    private bool _isExactHandMode;
    private Card[] _exactCards = [];
    private string _boardError = string.Empty;
    private string _rangeError = string.Empty;
    private string _cardRemovalBadge = "0 → 0 combos";
    private string _statusText = "Analyse Flop-E prête.";

    private int _activeFilterIndex = -1;
    private int _selectedFilterStreet; // 0 = Flop, 1 = Turn, 2 = River
    private bool _categoryDragTargetSelect = true;
    private bool _matrixFilterPaintAdd = true;

    private HandRange _baseParsedRange = HandRange.Empty;
    private HandRange _filteredRange = HandRange.Empty;
    private bool _suppressMatrixSync;
    private bool _suppressTextureClearOnBoardSet;

    private BoardPreset? _activeTexturePreset;

    private bool _isEmptyBoardMode = true;
    private bool _isTextureMode;
    private bool _showDrawsSection = true;
    private string _leftMadeHandsTitle = "Mains Faites au Flop (moyenne)";
    private string _leftDrawsTitle = "Tirages au Flop (moyenne)";
    private string _rightRiverTitle = "Probabilité à la River (7 cartes)";
    private string _rightRiverSubtitle = "Réalisation ou amélioration d'ici l'abattage";

    private string _activeTextureTitle = string.Empty;
    private string _activeTextureExplanation = string.Empty;
    private string _activeTextureBadge = string.Empty;

    private string _flopTabLabel = "Flop";
    private string _turnTabLabel = "Turn";
    private string _riverTabLabel = "River";
    private bool _canUseTurnFilter;
    private bool _canUseRiverFilter;
    private string _unassignedPercentText = "100.0 %";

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
        var defaultTop20 = PreflopHandRanking.GetPercentageIntervalRange(0.0, 20.0);
        _rangeText = HandMatrix.FormatCompact(defaultTop20);
        _savedRangeBackup = _rangeText;
        _lastSyncedRangeText = _rangeText;

        _streetFilters = new StreetFilterSlotData[3][];
        for (int s = 0; s < 3; s++)
        {
            _streetFilters[s] = new StreetFilterSlotData[5];
            for (int f = 0; f < 5; f++)
            {
                _streetFilters[s][f] = new StreetFilterSlotData();
            }
        }

        ColorFilters = new ObservableCollection<ColorFilterSlotViewModel>();
        for (int f = 0; f < 5; f++)
        {
            ColorFilters.Add(new ColorFilterSlotViewModel(f, DefaultFilterNames[f], FilterPalette[f], RebuildPieChartOnly));
        }

        PieSlices = new ObservableCollection<PieSliceData>();
        MadeHands = new ObservableCollection<PostflopCategoryViewModel>();
        Draws = new ObservableCollection<PostflopCategoryViewModel>();
        PreflopRiverProjections = new ObservableCollection<PreflopStatItemViewModel>();

        MatrixController = new InteractiveMatrixViewModel();
        MatrixController.AttachEditorTarget(OnMatrixEditedByUser);
        MatrixController.AttachFilterPaintTarget(OnMatrixFilterCellPaint);
        MatrixController.HoveredCellChanged += OnMatrixHoveredCellChanged;
        MatrixController.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(InteractiveMatrixViewModel.IsFilterPaintMode))
            {
                UpdateMatrixDisplay();
            }
        };

        BoardPresets = PresetBoards.All.Select(p => new BoardTextureChipViewModel(p)).ToList();

        ClearBoardCommand = new RelayCommand(ClearBoardAndTexture);
        RandomBoardCommand = new RelayCommand(DrawRandomBoardStep);
        RandomFlopCommand = new RelayCommand(DrawRandomFlop);
        RandomTurnCommand = new RelayCommand(DrawRandomTurn);
        RandomRiverCommand = new RelayCommand(DrawRandomRiver);
        RandomFullBoardCommand = new RelayCommand(DrawFullBoard);
        ClearDeadCardsCommand = new RelayCommand(() => DeadCardsText = string.Empty);
        RemoveDeadCardCommand = new RelayCommand<BoardCardSlotViewModel>(RemoveDeadCard);
        ApplyBoardPresetCommand = new RelayCommand<object>(ApplyBoardPreset);
        DrawExampleFromTextureCommand = new RelayCommand(DrawExampleFromActiveTexture);

        SelectColorFilterCommand = new RelayCommand<object>(param =>
        {
            int idx = param switch
            {
                ColorFilterSlotViewModel slot => slot.Index,
                int i => i,
                string s when int.TryParse(s, out int parsed) => parsed,
                _ => -1
            };
            if (idx is >= 0 and < 5)
            {
                ToggleColorFilter(idx);
            }
        });
        DeactivateColorFilterCommand = new RelayCommand(DeactivateColorFilter);
        ClearSingleFilterCommand = new RelayCommand<ColorFilterSlotViewModel>(ClearSingleFilter);
        ClearFilterCommand = new RelayCommand(ClearAllFiltersCurrentStreet);
        ClearAllStreetsFiltersCommand = new RelayCommand(ClearAllFiltersAllStreets);
        SelectFilterStreetCommand = new RelayCommand<string>(s =>
        {
            if (int.TryParse(s, out int st))
            {
                SelectFilterStreet(st);
            }
        });
        SelectCategoryCommand = new RelayCommand<PostflopCategoryViewModel>(cat =>
        {
            if (cat is not null)
            {
                BeginCategoryDrag(cat);
            }
        });
        ApplyPresetCommand = new RelayCommand<PresetItemViewModel>(p =>
        {
            if (p is not null)
            {
                IsExactHandMode = false;
                RangeText = p.RangeText;
            }
        });

        Analyze();
        MatrixController.SetInitialStrengthInterval(0.0, 20.0);
        MatrixController.ResetHistory(_rangeText);
    }

    public ObservableCollection<ColorFilterSlotViewModel> ColorFilters { get; }
    public ObservableCollection<PieSliceData> PieSlices { get; }
    public ObservableCollection<PostflopCategoryViewModel> MadeHands { get; }
    public ObservableCollection<PostflopCategoryViewModel> Draws { get; }
    public ObservableCollection<PreflopStatItemViewModel> PreflopRiverProjections { get; }
    public InteractiveMatrixViewModel MatrixController { get; }
    public IReadOnlyList<BoardTextureChipViewModel> BoardPresets { get; }

    public RelayCommand ClearBoardCommand { get; }
    public RelayCommand RandomBoardCommand { get; }
    public RelayCommand RandomFlopCommand { get; }
    public RelayCommand RandomTurnCommand { get; }
    public RelayCommand RandomRiverCommand { get; }
    public RelayCommand RandomFullBoardCommand { get; }
    public RelayCommand ClearDeadCardsCommand { get; }
    public RelayCommand<BoardCardSlotViewModel> RemoveDeadCardCommand { get; }
    public RelayCommand<object> ApplyBoardPresetCommand { get; }
    public RelayCommand DrawExampleFromTextureCommand { get; }
    public RelayCommand<object> SelectColorFilterCommand { get; }
    public RelayCommand DeactivateColorFilterCommand { get; }
    public RelayCommand<ColorFilterSlotViewModel> ClearSingleFilterCommand { get; }
    public RelayCommand ClearFilterCommand { get; }
    public RelayCommand ClearAllStreetsFiltersCommand { get; }
    public RelayCommand<string> SelectFilterStreetCommand { get; }
    public RelayCommand<PostflopCategoryViewModel> SelectCategoryCommand { get; }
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

    public IReadOnlyList<Card> DeadCardsList => ParseDeadSafe();
    public IReadOnlyList<BoardCardSlotViewModel> DeadCardSlots => BoardCardSlotViewModel.BuildDynamicCards(DeadCardsText, 6);
    public bool HasDeadCards => DeadCardsList.Count > 0;
    public bool CanAddDeadCard => DeadCardSlots.Count < 6;
    public string DeadCardsSummaryText =>
        DeadCardsList.Count == 0
            ? "Cartes mortes : aucune"
            : $"Cartes mortes ({DeadCardsList.Count}) : {string.Join(" ", DeadCardsList)}";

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
                var cards = ParseBoardSafe();
                int count = cards.Length;

                // Auto-advance active filter street when adding Turn/River, or fall back when removing
                if (count >= 5 && _previousBoardCount < 5) _selectedFilterStreet = 2;
                else if (count == 4 && _previousBoardCount < 4) _selectedFilterStreet = 1;
                else if (count == 3 && _previousBoardCount < 3) _selectedFilterStreet = 0;
                else if (count < 5 && _selectedFilterStreet == 2) _selectedFilterStreet = count >= 4 ? 1 : 0;
                else if (count < 4 && _selectedFilterStreet == 1) _selectedFilterStreet = 0;

                _previousBoardCount = count;
                OnPropertyChanged(nameof(SelectedFilterStreet));
                NotifyStreetTabFlags();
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
                _emptyHoverCache.Clear();
                _textureHoverCache.Clear();
                OnPropertyChanged(nameof(DeadCardsList));
                OnPropertyChanged(nameof(DeadCardSlots));
                OnPropertyChanged(nameof(HasDeadCards));
                OnPropertyChanged(nameof(CanAddDeadCard));
                OnPropertyChanged(nameof(DeadCardsSummaryText));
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
                OnPropertyChanged(nameof(CanFilterCategories));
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

    public bool ShowDrawsSection { get => _showDrawsSection; private set => SetProperty(ref _showDrawsSection, value); }
    public string LeftMadeHandsTitle { get => _leftMadeHandsTitle; private set => SetProperty(ref _leftMadeHandsTitle, value); }
    public string LeftDrawsTitle { get => _leftDrawsTitle; private set => SetProperty(ref _leftDrawsTitle, value); }
    public string RightRiverTitle { get => _rightRiverTitle; private set => SetProperty(ref _rightRiverTitle, value); }
    public string RightRiverSubtitle { get => _rightRiverSubtitle; private set => SetProperty(ref _rightRiverSubtitle, value); }

    public bool IsSpecificBoardMode => !IsEmptyBoardMode;
    public bool IsExactBoardMode => !IsEmptyBoardMode && !IsTextureMode;
    public bool CanFilterCategories => !IsEmptyBoardMode;

    public string BoardModeBadgeText =>
        IsTextureMode
            ? "Mode Texture de Flop · Range de boards"
            : (IsEmptyBoardMode ? "Mode Board Vide · Statistiques moyennes" : "Mode Board Précis");

    public string ActiveTextureTitle { get => _activeTextureTitle; private set => SetProperty(ref _activeTextureTitle, value); }
    public string ActiveTextureExplanation { get => _activeTextureExplanation; private set => SetProperty(ref _activeTextureExplanation, value); }
    public string ActiveTextureBadge { get => _activeTextureBadge; private set => SetProperty(ref _activeTextureBadge, value); }

    public int ActiveFilterIndex
    {
        get => _activeFilterIndex;
        private set
        {
            if (SetProperty(ref _activeFilterIndex, value))
            {
                foreach (var cf in ColorFilters)
                {
                    cf.IsActive = cf.Index == value;
                }

                OnPropertyChanged(nameof(HasActiveColorFilter));
                OnPropertyChanged(nameof(ActiveColorFilter));
                OnPropertyChanged(nameof(IsActiveFilterReversed));
            }
        }
    }

    public bool HasActiveColorFilter => ActiveFilterIndex is >= 0 and < 5;
    public ColorFilterSlotViewModel? ActiveColorFilter => HasActiveColorFilter ? ColorFilters[ActiveFilterIndex] : null;

    public bool IsActiveFilterReversed
    {
        get => HasActiveColorFilter && _streetFilters[SelectedFilterStreet][ActiveFilterIndex].IsReversed;
        set
        {
            if (!HasActiveColorFilter) return;
            var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
            if (slot.IsReversed != value)
            {
                slot.IsReversed = value;
                OnPropertyChanged(nameof(IsActiveFilterReversed));
                ReevaluateFromStreet(SelectedFilterStreet);
            }
        }
    }

    public int SelectedFilterStreet
    {
        get => _selectedFilterStreet;
        private set
        {
            if (SetProperty(ref _selectedFilterStreet, value))
            {
                NotifyStreetTabFlags();
                OnPropertyChanged(nameof(IsActiveFilterReversed));
            }
        }
    }

    public bool IsFlopFilterStreet => SelectedFilterStreet == 0;
    public bool IsTurnFilterStreet => SelectedFilterStreet == 1;
    public bool IsRiverFilterStreet => SelectedFilterStreet == 2;

    public bool CanUseTurnFilter { get => _canUseTurnFilter; private set => SetProperty(ref _canUseTurnFilter, value); }
    public bool CanUseRiverFilter { get => _canUseRiverFilter; private set => SetProperty(ref _canUseRiverFilter, value); }
    public string FlopTabLabel { get => _flopTabLabel; private set => SetProperty(ref _flopTabLabel, value); }
    public string TurnTabLabel { get => _turnTabLabel; private set => SetProperty(ref _turnTabLabel, value); }
    public string RiverTabLabel { get => _riverTabLabel; private set => SetProperty(ref _riverTabLabel, value); }
    public string UnassignedPercentText { get => _unassignedPercentText; private set => SetProperty(ref _unassignedPercentText, value); }

    public bool HasAnyFilterCurrentStreet => _streetFilters[SelectedFilterStreet].Any(f => f.HasAny);
    public bool HasCategoryFilter => HasAnyFilterCurrentStreet;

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

    public void ToggleColorFilter(int index, bool allowDeactivate = true)
    {
        if ((uint)index >= 5) return;

        if (ActiveFilterIndex == index && allowDeactivate)
        {
            DeactivateColorFilter();
            return;
        }

        ActiveFilterIndex = index;
        MatrixController.IsFilterPaintMode = true;
        SyncCategorySelectionVisuals();
        UpdateMatrixDisplay();
    }

    public void DeactivateColorFilter()
    {
        if (ActiveFilterIndex == -1 && !MatrixController.IsFilterPaintMode) return;

        ActiveFilterIndex = -1;
        MatrixController.IsFilterPaintMode = false;
        SyncCategorySelectionVisuals();
        UpdateMatrixDisplay();
    }

    public void SelectColorFilter(int index) => ToggleColorFilter(index, allowDeactivate: true);

    private void RemoveDeadCard(BoardCardSlotViewModel? slot)
    {
        if (slot?.CardValue is not Card card) return;
        var remaining = ParseDeadSafe().Where(c => c != card);
        DeadCardsText = string.Join(" ", remaining.Select(c => c.ToString()));
    }

    public void SelectFilterStreet(int street)
    {
        if (street == 1 && !CanUseTurnFilter) return;
        if (street == 2 && !CanUseRiverFilter) return;
        if ((uint)street >= 3) return;

        SelectedFilterStreet = street;
        DisplayStreetSnapshot(street);
    }

    public void BeginCategoryDrag(PostflopCategoryViewModel item)
    {
        if (IsEmptyBoardMode) return;
        if (!HasActiveColorFilter)
        {
            ToggleColorFilter(0, allowDeactivate: false);
        }

        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        _categoryDragTargetSelect = !slot.SelectedCategories.Contains(item.Key);
        ApplyCategoryDrag(item);
    }

    public void ContinueCategoryDrag(PostflopCategoryViewModel item)
    {
        if (IsEmptyBoardMode || !HasActiveColorFilter) return;
        ApplyCategoryDrag(item);
    }

    private void ApplyCategoryDrag(PostflopCategoryViewModel item)
    {
        if (!HasActiveColorFilter) return;
        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        bool changed = _categoryDragTargetSelect
            ? slot.SelectedCategories.Add(item.Key)
            : slot.SelectedCategories.Remove(item.Key);

        if (changed)
        {
            if (!MatrixController.IsFilterPaintMode)
            {
                MatrixController.IsFilterPaintMode = true;
            }

            ReevaluateFromStreet(SelectedFilterStreet);
        }
    }

    private void OnMatrixFilterCellPaint(MatrixCellViewModel cell, bool erase, bool isBegin)
    {
        if (!HasActiveColorFilter || cell.IsOutOfRangeFilterDisabled)
        {
            return;
        }

        var snapshot = _streetSnapshots[SelectedFilterStreet];
        if (snapshot is null || snapshot.InputRange.IsEmpty)
        {
            return;
        }

        var cellCombos = new List<short>(12);
        foreach (var wc in snapshot.InputRange.CombosSpan)
        {
            var (r, c) = HandMatrix.GetCellCoordinates(wc.Combo);
            if (r == cell.Row && c == cell.Col)
            {
                cellCombos.Add(wc.Combo.Id);
            }
        }

        if (cellCombos.Count == 0) return;

        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        var filterResult = snapshot.FilterResult;

        if (isBegin)
        {
            if (erase)
            {
                _matrixFilterPaintAdd = false;
            }
            else if (filterResult is not null)
            {
                var activeAssigned = filterResult.Filters[ActiveFilterIndex].AssignedRange;
                bool allInActive = cellCombos.All(id => activeAssigned.Contains(Combo.FromId(id)));
                _matrixFilterPaintAdd = !allInActive;
            }
            else
            {
                _matrixFilterPaintAdd = true;
            }
        }

        bool effectiveAdd = _matrixFilterPaintAdd;
        if (!slot.IsReversed)
        {
            foreach (short id in cellCombos)
            {
                if (effectiveAdd)
                {
                    slot.ManualExcluded.Remove(id);
                    slot.ManualIncluded.Add(id);
                }
                else
                {
                    slot.ManualIncluded.Remove(id);
                    slot.ManualExcluded.Add(id);
                }
            }
        }
        else
        {
            // When reversed, effective = Input \ raw: adding means excluding from raw; removing means putting into raw
            foreach (short id in cellCombos)
            {
                if (effectiveAdd)
                {
                    slot.ManualIncluded.Remove(id);
                    slot.ManualExcluded.Add(id);
                }
                else
                {
                    slot.ManualExcluded.Remove(id);
                    slot.ManualIncluded.Add(id);
                }
            }
        }

        ReevaluateFromStreet(SelectedFilterStreet);
    }

    private void ClearSingleFilter(ColorFilterSlotViewModel? filterVm)
    {
        if (filterVm is null) return;
        _streetFilters[SelectedFilterStreet][filterVm.Index].Clear();
        OnPropertyChanged(nameof(IsActiveFilterReversed));
        ReevaluateFromStreet(SelectedFilterStreet);
    }

    private void ClearAllFiltersCurrentStreet()
    {
        for (int f = 0; f < 5; f++)
        {
            _streetFilters[SelectedFilterStreet][f].Clear();
        }

        OnPropertyChanged(nameof(IsActiveFilterReversed));
        ReevaluateFromStreet(SelectedFilterStreet);
    }

    private void ClearAllFiltersAllStreets()
    {
        for (int s = 0; s < 3; s++)
        {
            for (int f = 0; f < 5; f++)
            {
                _streetFilters[s][f].Clear();
            }
        }

        OnPropertyChanged(nameof(IsActiveFilterReversed));
        ReevaluateFromStreet(0);
    }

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
        var next = BoardGenerator.DrawRandomStep(ParseBoardSafe(), GetBlockedCardsForBoard());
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
        ClearAllFiltersAllStreets();
        ActiveFilterIndex = -1;
        MatrixController.IsFilterPaintMode = false;
        if (string.IsNullOrEmpty(BoardText))
        {
            Analyze();
        }
        else
        {
            BoardText = string.Empty;
        }
    }

    public void HoverCategory(PostflopCategoryViewModel? item)
    {
        if (item is null)
        {
            ClearHoverBadges();
            if (!IsEmptyBoardMode)
            {
                UpdateMatrixDisplay();
            }
            return;
        }

        foreach (var m in MadeHands) m.IsHoverHighlighted = ReferenceEquals(m, item);
        foreach (var d in Draws) d.IsHoverHighlighted = ReferenceEquals(d, item);

        if (!IsEmptyBoardMode && !MatrixController.IsFilterPaintMode && !HasAnyFilterCurrentStreet)
        {
            DisplaySingleCategoryOverlay(item);
        }
    }

    private void OnMatrixHoveredCellChanged(MatrixCellViewModel? cell)
    {
        if (cell is null)
        {
            ClearHoverBadges();
            return;
        }

        Card[] board = ParseBoardSafe();
        Card[] dead = ParseDeadSafe();

        try
        {
            var cellRange = RangeParser.Parse(cell.Label);

            if (IsTextureMode && _activeTexturePreset is not null)
            {
                string cacheKey = $"{_activeTexturePreset.Id}|{cell.Label}|{DeadCardsText}";
                if (!_textureHoverCache.TryGetValue(cacheKey, out var cached))
                {
                    var tex = BoardTextureAnalyzer.Analyze(cellRange, _activeTexturePreset, dead);
                    var riv = BoardTextureAnalyzer.AnalyzeRiverProjections(cellRange, _activeTexturePreset, dead, samples: 8_000);
                    cached = (tex, riv);
                    _textureHoverCache[cacheKey] = cached;
                }

                ApplyInlineHoverBadges(cell.Label, cached.Tex.MadeHands, cached.Tex.Draws, cached.River);
                return;
            }

            if (board.Length < 3)
            {
                string cacheKey = $"{cell.Label}|{DeadCardsText}";
                if (!_emptyHoverCache.TryGetValue(cacheKey, out var preflop))
                {
                    preflop = PreflopStatsAnalyzer.Analyze(cellRange, dead, riverProjectionSamples: 10_000);
                    _emptyHoverCache[cacheKey] = preflop;
                }

                ApplyInlineHoverBadges(cell.Label, preflop.FlopMadeHands, preflop.FlopDraws, preflop.RiverProjections);
                return;
            }

            int boardLen = SelectedFilterStreet switch
            {
                0 => 3,
                1 when board.Length >= 4 => 4,
                2 when board.Length >= 5 => 5,
                _ => board.Length
            };

            var activeBoard = board.Take(boardLen).ToArray();
            var post = PostflopAnalyzer.Analyze(cellRange, activeBoard, dead);
            var river = PostflopAnalyzer.AnalyzeRiverProjections(cellRange, activeBoard, dead, monteCarloSamples: 10_000);
            ApplyInlineHoverBadges(cell.Label, post.MadeHands, post.Draws, river);
        }
        catch
        {
            ClearHoverBadges();
        }
    }

    private void ApplyInlineHoverBadges(
        string cellLabel,
        IReadOnlyList<PostflopCategoryResult> cellMade,
        IReadOnlyList<PostflopCategoryResult> cellDraws,
        IReadOnlyList<PreflopStatItem> cellRiver)
    {
        var madeLookup = cellMade.ToDictionary(x => x.Key, x => x.Percentage, StringComparer.Ordinal);
        var drawLookup = cellDraws.ToDictionary(x => x.Key, x => x.Percentage, StringComparer.Ordinal);
        var riverLookup = cellRiver.ToDictionary(x => x.Key, x => x.Percentage, StringComparer.Ordinal);

        foreach (var row in MadeHands)
        {
            if (madeLookup.TryGetValue(row.Key, out double pct) && pct >= 0.05)
            {
                row.IsHoverHighlighted = true;
                row.HoverBadgeText = $"{cellLabel}: {PercentageFormatter.Format(pct)}";
            }
            else
            {
                row.IsHoverHighlighted = false;
                row.HoverBadgeText = string.Empty;
            }
        }

        foreach (var row in Draws)
        {
            if (drawLookup.TryGetValue(row.Key, out double pct) && pct >= 0.05)
            {
                row.IsHoverHighlighted = true;
                row.HoverBadgeText = $"{cellLabel}: {PercentageFormatter.Format(pct)}";
            }
            else
            {
                row.IsHoverHighlighted = false;
                row.HoverBadgeText = string.Empty;
            }
        }

        foreach (var row in PreflopRiverProjections)
        {
            if (riverLookup.TryGetValue(row.Key, out double pct) && pct >= 0.05)
            {
                row.IsHoverHighlighted = true;
                row.HoverBadgeText = $"{cellLabel}: {PercentageFormatter.Format(pct)}";
            }
            else
            {
                row.IsHoverHighlighted = false;
                row.HoverBadgeText = string.Empty;
            }
        }
    }

    private void ClearHoverBadges()
    {
        foreach (var m in MadeHands)
        {
            m.IsHoverHighlighted = false;
            m.HoverBadgeText = string.Empty;
        }

        foreach (var d in Draws)
        {
            d.IsHoverHighlighted = false;
            d.HoverBadgeText = string.Empty;
        }

        foreach (var r in PreflopRiverProjections)
        {
            r.IsHoverHighlighted = false;
            r.HoverBadgeText = string.Empty;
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
                _previousBoardCount = 0;
                _selectedFilterStreet = 0;
                OnPropertyChanged(nameof(BoardText));
                OnPropertyChanged(nameof(SelectedFilterStreet));
                NotifyStreetTabFlags();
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

    private Card[] ParseDeadSafe()
    {
        try { return Card.ParseCards(DeadCardsText); } catch { return []; }
    }

    private void NotifyBoardSlotProperties()
    {
        OnPropertyChanged(nameof(BoardSlots));
        OnPropertyChanged(nameof(FlopSlots));
        OnPropertyChanged(nameof(TurnSlot));
        OnPropertyChanged(nameof(RiverSlot));
    }

    private void NotifyStreetTabFlags()
    {
        OnPropertyChanged(nameof(IsFlopFilterStreet));
        OnPropertyChanged(nameof(IsTurnFilterStreet));
        OnPropertyChanged(nameof(IsRiverFilterStreet));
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
        if (HasAnyFilterCurrentStreet)
        {
            ClearAllFiltersCurrentStreet();
        }
        else
        {
            ClearBoardAndTexture();
        }
    }

    public void Analyze()
    {
        ClearHoverBadges();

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
            PreflopRiverProjections.Clear();
            CardRemovalBadge = "0 → 0 combos";
            ResetEmptyPieChart();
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
            ShowDrawsSection = board.Length < 5;
            CanUseTurnFilter = false;
            CanUseRiverFilter = false;
            MadeHands.Clear();
            Draws.Clear();
            PreflopRiverProjections.Clear();
            CardRemovalBadge = "0 → 0 combos";
            ResetEmptyPieChart();
            if (!_suppressMatrixSync)
            {
                MatrixController.DisplayEditableRange(HandRange.Empty, RangeText, "Matrice 13×13 (vide)");
            }

            return;
        }

        // CASE T: TEXTURE RANGE MODE
        if (_activeTexturePreset is not null)
        {
            IsEmptyBoardMode = false;
            IsTextureMode = true;
            CanUseTurnFilter = false;
            CanUseRiverFilter = false;
            if (SelectedFilterStreet != 0) SelectedFilterStreet = 0;

            var texResult = BoardTextureAnalyzer.Analyze(_baseParsedRange, _activeTexturePreset, dead);
            var texRiver = BoardTextureAnalyzer.AnalyzeRiverProjections(_baseParsedRange, _activeTexturePreset, dead);
            _filteredRange = _baseParsedRange.ApplyCardRemoval(CardMask.FromCards(dead));

            _streetSnapshots[0] = new StreetPipelineSnapshot
            {
                InputRange = _filteredRange,
                MadeHands = texResult.MadeHands,
                Draws = texResult.Draws,
                RiverProjections = texRiver,
                RangeDna = texResult.RangeDna
            };
            _streetSnapshots[1] = null;
            _streetSnapshots[2] = null;

            EvaluateStreetFilter(0);
            DisplayStreetSnapshot(0);

            ActiveTextureBadge = $"{texResult.ValidFlopsEvaluated:N0} flops analysés";
            CardRemovalBadge = $"Moy. {texResult.AverageAvailableCombos:0.#} / {texResult.OriginalCombos:N0} combos (-{PercentageFormatter.Format(texResult.AverageBlockedPercentage)})";
            UpdateStreetTabLabels();
            StatusText = $"Flop-E (Texture {_activeTexturePreset.Name}) · moyenne sur {texResult.ValidFlopsEvaluated:N0} flops · {_filteredRange.Count:N0} combos actifs.";
            return;
        }

        // CASE A: EMPTY BOARD OR PARTIAL (< 3 cards) -> Range DNA + 2-column average Flop + River
        if (board.Length < 3)
        {
            IsEmptyBoardMode = true;
            IsTextureMode = false;
            ShowDrawsSection = true;
            CanUseTurnFilter = false;
            CanUseRiverFilter = false;
            if (SelectedFilterStreet != 0) SelectedFilterStreet = 0;
            MatrixController.IsFilterPaintMode = HasActiveColorFilter;

            LeftMadeHandsTitle = "Mains Faites au Flop (moyenne)";
            LeftDrawsTitle = "Tirages au Flop (moyenne)";
            RightRiverTitle = "Probabilité à la River (7 cartes)";
            RightRiverSubtitle = "Réalisation ou amélioration d'ici l'abattage";

            if (board.Length > 0)
            {
                BoardError = "Flop incomplet : sélectionnez 3 cartes pour le Flop (analyse moyenne conservée en attendant).";
            }

            var preflop = PreflopStatsAnalyzer.Analyze(_baseParsedRange, dead);
            _filteredRange = _baseParsedRange.ApplyCardRemoval(CardMask.FromCards(dead));

            _streetSnapshots[0] = new StreetPipelineSnapshot
            {
                InputRange = _filteredRange,
                MadeHands = preflop.FlopMadeHands,
                Draws = preflop.FlopDraws,
                RiverProjections = preflop.RiverProjections,
                RangeDna = preflop.RangeDna
            };
            _streetSnapshots[1] = null;
            _streetSnapshots[2] = null;

            EvaluateStreetFilter(0);

            CardRemovalBadge = preflop.OriginalCombos != preflop.AvailableCombos
                ? $"{preflop.OriginalCombos:N0} → {preflop.AvailableCombos:N0} combos (dead cards)"
                : $"{preflop.AvailableCombos:N0} combos actifs (paquet de {52 - dead.Length} cartes)";

            UpdateRangeDna(preflop.RangeDna);
            PopulateCategoryCollections(preflop.FlopMadeHands, preflop.FlopDraws);
            PopulateRiverProjections(preflop.RiverProjections);
            UpdateColorFilterStatsAndPie(_streetSnapshots[0]?.FilterResult);
            UpdateStreetTabLabels();

            StatusText = $"Flop-E (Sans board) · {preflop.AvailableCombos:N0} combos · Équité moy. vs random : {PercentageFormatter.Format(preflop.AverageShowdownEquityVsRandomPct)}";
            UpdateMatrixDisplay();
            return;
        }

        if (board.Length > 5)
        {
            BoardError = "Le board ne peut pas dépasser 5 cartes.";
            return;
        }

        // CASE B: DEFINED BOARD (Flop -> Turn -> River continuous filter pipeline)
        IsEmptyBoardMode = false;
        IsTextureMode = false;
        CanUseTurnFilter = board.Length >= 4;
        CanUseRiverFilter = board.Length == 5;

        RunFullStreetPipeline(board, dead, startFromStreet: 0);
        DisplayStreetSnapshot(SelectedFilterStreet);
    }

    private void ReevaluateFromStreet(int startStreet)
    {
        Card[] board = ParseBoardSafe();
        Card[] dead = ParseDeadSafe();

        if (IsTextureMode && _streetSnapshots[0] is not null)
        {
            EvaluateStreetFilter(0);
            DisplayStreetSnapshot(0);
            UpdateStreetTabLabels();
            return;
        }

        if (board.Length < 3)
        {
            if (_streetSnapshots[0] is not null)
            {
                EvaluateStreetFilter(0);
                UpdateColorFilterStatsAndPie(_streetSnapshots[0]?.FilterResult);
                UpdateStreetTabLabels();
                UpdateMatrixDisplay();
            }
            return;
        }

        RunFullStreetPipeline(board, dead, startFromStreet: startStreet);
        DisplayStreetSnapshot(SelectedFilterStreet);
    }

    private void RunFullStreetPipeline(Card[] board, Card[] dead, int startFromStreet)
    {
        var deadMask = CardMask.FromCards(dead);

        // STREET 0: FLOP (board[0..3])
        if (startFromStreet <= 0 || _streetSnapshots[0] is null)
        {
            var flopBoard = board.Take(3).ToArray();
            var flopAnalysis = PostflopAnalyzer.Analyze(_baseParsedRange, flopBoard, dead);
            var flopRiver = PostflopAnalyzer.AnalyzeRiverProjections(_baseParsedRange, flopBoard, dead);
            var flopInput = _baseParsedRange.ApplyCardRemoval(CardMask.FromCards(flopBoard) | deadMask);

            _streetSnapshots[0] = new StreetPipelineSnapshot
            {
                InputRange = flopInput,
                MadeHands = flopAnalysis.MadeHands,
                Draws = flopAnalysis.Draws,
                RiverProjections = flopRiver,
                RangeDna = flopAnalysis.RangeDna
            };
        }

        EvaluateStreetFilter(0);

        // STREET 1: TURN (board[0..4]) — Strictly built from Flop's retained union!
        if (board.Length >= 4)
        {
            if (startFromStreet <= 1 || _streetSnapshots[1] is null)
            {
                var turnBoard = board.Take(4).ToArray();
                var flopRetained = _streetSnapshots[0]!.FilterResult?.RetainedUnionRange ?? _streetSnapshots[0]!.InputRange;
                var turnInput = flopRetained.ApplyCardRemoval(board[3].Mask);

                if (turnInput.IsEmpty)
                {
                    var emptyPost = PostflopAnalyzer.Analyze(HandRange.Empty, turnBoard, dead);
                    var emptyRiver = PostflopAnalyzer.AnalyzeRiverProjections(HandRange.Empty, turnBoard, dead);
                    _streetSnapshots[1] = new StreetPipelineSnapshot
                    {
                        InputRange = HandRange.Empty,
                        MadeHands = emptyPost.MadeHands,
                        Draws = emptyPost.Draws,
                        RiverProjections = emptyRiver,
                        RangeDna = emptyPost.RangeDna
                    };
                }
                else
                {
                    var turnAnalysis = PostflopAnalyzer.Analyze(turnInput, turnBoard, dead);
                    var turnRiver = PostflopAnalyzer.AnalyzeRiverProjections(turnInput, turnBoard, dead);
                    _streetSnapshots[1] = new StreetPipelineSnapshot
                    {
                        InputRange = turnInput,
                        MadeHands = turnAnalysis.MadeHands,
                        Draws = turnAnalysis.Draws,
                        RiverProjections = turnRiver,
                        RangeDna = turnAnalysis.RangeDna
                    };
                }
            }

            EvaluateStreetFilter(1);
        }
        else
        {
            _streetSnapshots[1] = null;
        }

        // STREET 2: RIVER (board[0..5]) — Strictly built from Turn's retained union!
        if (board.Length == 5)
        {
            if (startFromStreet <= 2 || _streetSnapshots[2] is null)
            {
                var turnRetained = _streetSnapshots[1]!.FilterResult?.RetainedUnionRange ?? _streetSnapshots[1]!.InputRange;
                var riverInput = turnRetained.ApplyCardRemoval(board[4].Mask);

                if (riverInput.IsEmpty)
                {
                    var emptyPost = PostflopAnalyzer.Analyze(HandRange.Empty, board, dead);
                    var emptyRiver = PostflopAnalyzer.AnalyzeRiverProjections(HandRange.Empty, board, dead);
                    _streetSnapshots[2] = new StreetPipelineSnapshot
                    {
                        InputRange = HandRange.Empty,
                        MadeHands = emptyPost.MadeHands,
                        Draws = emptyPost.Draws,
                        RiverProjections = emptyRiver,
                        RangeDna = emptyPost.RangeDna
                    };
                }
                else
                {
                    var riverAnalysis = PostflopAnalyzer.Analyze(riverInput, board, dead);
                    var riverProbs = PostflopAnalyzer.AnalyzeRiverProjections(riverInput, board, dead);
                    _streetSnapshots[2] = new StreetPipelineSnapshot
                    {
                        InputRange = riverInput,
                        MadeHands = riverAnalysis.MadeHands,
                        Draws = riverAnalysis.Draws,
                        RiverProjections = riverProbs,
                        RangeDna = riverAnalysis.RangeDna
                    };
                }
            }

            EvaluateStreetFilter(2);
        }
        else
        {
            _streetSnapshots[2] = null;
        }

        _filteredRange = _streetSnapshots[SelectedFilterStreet]?.InputRange ?? _baseParsedRange;
        UpdateStreetTabLabels();
    }

    private void EvaluateStreetFilter(int street)
    {
        var snap = _streetSnapshots[street];
        if (snap is null) return;

        var defs = new ColorFilterDefinition[5];
        for (int f = 0; f < 5; f++)
        {
            var mem = _streetFilters[street][f];
            defs[f] = new ColorFilterDefinition(
                f,
                ColorFilters[f].Name,
                mem.SelectedCategories,
                mem.ManualIncluded,
                mem.ManualExcluded,
                mem.IsReversed);
        }

        var allCats = snap.MadeHands.Concat(snap.Draws).ToList();
        snap.FilterResult = StreetFilterEvaluator.Evaluate(snap.InputRange, allCats, defs);
    }

    private void DisplayStreetSnapshot(int street)
    {
        var snap = _streetSnapshots[street];
        if (snap is null) return;

        _filteredRange = snap.InputRange;

        if (IsTextureMode)
        {
            ShowDrawsSection = true;
            LeftMadeHandsTitle = "Mains Faites au Flop (moyenne)";
            LeftDrawsTitle = "Tirages au Flop (moyenne)";
            RightRiverTitle = "Probabilité à la River (7 cartes)";
            RightRiverSubtitle = $"Réalisation moyenne sur « {_activeTexturePreset?.Name} »";
        }
        else
        {
            bool isRiver = street == 2;
            ShowDrawsSection = !isRiver;
            LeftMadeHandsTitle = "Main actuelle";
            LeftDrawsTitle = street == 0 ? "Tirages au Flop" : "Tirages à la Turn";
            RightRiverTitle = isRiver ? "Répartition à la River (abattage)" : "Probabilité à la River (7 cartes)";
            RightRiverSubtitle = isRiver ? "Force finale exacte sur le board complet" : "Réalisation ou amélioration d'ici l'abattage";

            int blocked = _baseParsedRange.Count - snap.InputRange.Count;
            double blockedPct = _baseParsedRange.TotalWeight > 0
                ? PercentageFormatter.ClampPercent((_baseParsedRange.TotalWeight - snap.InputRange.TotalWeight) / _baseParsedRange.TotalWeight * 100.0)
                : 0.0;
            CardRemovalBadge = blocked > 0
                ? $"{_baseParsedRange.Count:N0} → {snap.InputRange.Count:N0} combos (-{blocked} · -{PercentageFormatter.Format(blockedPct)})"
                : $"{snap.InputRange.Count:N0} combos actifs";

            string stLabel = street switch { 0 => "Flop", 1 => "Turn", _ => "River" };
            StatusText = $"Flop-E ({stLabel}) · {snap.InputRange.Count:N0} combos en entrée ({snap.InputRange.TotalWeight:0.#} poids).";
        }

        UpdateRangeDna(snap.RangeDna);
        PopulateCategoryCollections(snap.MadeHands, snap.Draws);
        PopulateRiverProjections(snap.RiverProjections);
        SyncCategorySelectionVisuals();
        UpdateColorFilterStatsAndPie(snap.FilterResult);
        OnPropertyChanged(nameof(HasAnyFilterCurrentStreet));
        OnPropertyChanged(nameof(HasCategoryFilter));
        OnPropertyChanged(nameof(IsActiveFilterReversed));

        UpdateMatrixDisplay();
    }

    private void SyncCategorySelectionVisuals()
    {
        var activeSlot = HasActiveColorFilter ? _streetFilters[SelectedFilterStreet][ActiveFilterIndex] : null;
        var activeColor = HasActiveColorFilter ? ColorFilters[ActiveFilterIndex] : null;

        void ApplyTo(IEnumerable<PostflopCategoryViewModel> items)
        {
            foreach (var item in items)
            {
                bool inActive = activeSlot is not null && activeSlot.SelectedCategories.Contains(item.Key);
                item.IsSelected = inActive;
                if (inActive && activeColor is not null)
                {
                    item.ActiveFilterBrush = activeColor.Brush;
                    item.ActiveFilterSoftBrush = activeColor.SoftBackgroundBrush;
                }
                else
                {
                    // Show if claimed by another filter
                    int otherIdx = -1;
                    for (int f = 0; f < 5; f++)
                    {
                        if (_streetFilters[SelectedFilterStreet][f].SelectedCategories.Contains(item.Key))
                        {
                            otherIdx = f;
                            break;
                        }
                    }

                    if (otherIdx >= 0)
                    {
                        item.IsSelected = true;
                        item.ActiveFilterBrush = ColorFilters[otherIdx].Brush;
                        item.ActiveFilterSoftBrush = ColorFilters[otherIdx].SoftBackgroundBrush;
                    }
                    else
                    {
                        item.ActiveFilterBrush = null;
                        item.ActiveFilterSoftBrush = null;
                    }
                }
            }
        }

        ApplyTo(MadeHands);
        ApplyTo(Draws);
    }

    private void UpdateColorFilterStatsAndPie(StreetFilterResult? result)
    {
        if (result is null)
        {
            ResetEmptyPieChart();
            return;
        }

        for (int f = 0; f < 5; f++)
        {
            var eval = result.Filters[f];
            var mem = _streetFilters[SelectedFilterStreet][f];
            ColorFilters[f].UpdateStats(
                eval.AssignedPercentage,
                eval.AssignedComboCount,
                eval.AssignedWeight,
                mem.IsReversed,
                mem.HasAny);
        }

        UnassignedPercentText = result.HasActiveFilters
            ? PercentageFormatter.Format(result.UnassignedPercentage)
            : "100.0 %";

        RebuildPieChartOnly();
    }

    private void RebuildPieChartOnly()
    {
        PieSlices.Clear();
        var result = _streetSnapshots[SelectedFilterStreet]?.FilterResult;
        if (result is null || !result.HasActiveFilters || result.InputRange.IsEmpty)
        {
            PieSlices.Add(new PieSliceData("Non filtré", 100.0, "100.0 %", GrayPieBrush));
            return;
        }

        for (int f = 0; f < 5; f++)
        {
            var slot = ColorFilters[f];
            if (slot.Percentage > 0.0001)
            {
                PieSlices.Add(new PieSliceData(slot.DisplayLabel, slot.Percentage, slot.PercentageText, slot.Brush));
            }
        }

        if (result.UnassignedPercentage > 0.0001)
        {
            PieSlices.Add(new PieSliceData("Non filtré", result.UnassignedPercentage, PercentageFormatter.Format(result.UnassignedPercentage), GrayPieBrush));
        }
    }

    private void ResetEmptyPieChart()
    {
        for (int f = 0; f < 5; f++)
        {
            var mem = _streetFilters[SelectedFilterStreet][f];
            ColorFilters[f].UpdateStats(0.0, 0, 0.0, mem.IsReversed, mem.HasAny);
        }

        UnassignedPercentText = "100.0 %";
        PieSlices.Clear();
        PieSlices.Add(new PieSliceData("Non filtré", 100.0, "100.0 %", GrayPieBrush));
    }

    private void UpdateStreetTabLabels()
    {
        string FormatTab(string baseName, int st)
        {
            var snap = _streetSnapshots[st];
            if (snap?.FilterResult is { HasActiveFilters: true } res && snap.InputRange.TotalWeight > 0)
            {
                double keptPct = PercentageFormatter.ClampPercent(res.RetainedUnionRange.TotalWeight / snap.InputRange.TotalWeight * 100.0);
                return $"{baseName} ({PercentageFormatter.Format(keptPct)})";
            }

            return baseName;
        }

        FlopTabLabel = FormatTab("Flop", 0);
        TurnTabLabel = FormatTab("Turn", 1);
        RiverTabLabel = FormatTab("River", 2);
    }

    private void PopulateCategoryCollections(
        IReadOnlyList<PostflopCategoryResult> madeHands,
        IReadOnlyList<PostflopCategoryResult> draws)
    {
        MadeHands.Clear();
        foreach (var item in madeHands) MadeHands.Add(new PostflopCategoryViewModel(item));

        Draws.Clear();
        foreach (var item in draws) Draws.Add(new PostflopCategoryViewModel(item));
    }

    private void PopulateRiverProjections(IReadOnlyList<PreflopStatItem> items)
    {
        PreflopRiverProjections.Clear();
        foreach (var item in items) PreflopRiverProjections.Add(new PreflopStatItemViewModel(item));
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

    private void DisplaySingleCategoryOverlay(PostflopCategoryViewModel match)
    {
        if (match.Model.MatchingCombos.Count == 0)
        {
            MatrixController.DisplayFilteredOverlay(HandRange.Empty, $"Aperçu : {match.Label} (0 combo)");
            return;
        }

        var subset = HandRange.FromCombos(match.Model.MatchingCombos.Select(c =>
        {
            double w = _filteredRange.GetWeight(c);
            return new WeightedCombo(c, w > 0 ? w : 1.0);
        }));

        MatrixController.DisplayFilteredOverlay(subset, $"Aperçu : {match.Label} ({match.PercentageText})");
    }

    private void UpdateMatrixDisplay()
    {
        var snap = _streetSnapshots[SelectedFilterStreet];
        if (HasActiveColorFilter && MatrixController.IsFilterPaintMode && snap?.FilterResult is not null)
        {
            string stLabel = IsTextureMode
                ? $"Texture {_activeTexturePreset?.Name}"
                : (IsEmptyBoardMode ? "Préflop / Flop" : (SelectedFilterStreet switch { 0 => "Flop", 1 => "Turn", _ => "River" }));
            MatrixController.DisplayFilterColors(
                snap.InputRange,
                _baseParsedRange,
                _rangeText,
                snap.FilterResult.ComboToFilterIndex,
                FilterPalette,
                $"Matrice Filtre ({stLabel}) — {ActiveColorFilter?.DisplayLabel}",
                allowFilterPainting: true);
            return;
        }

        if (!_suppressMatrixSync)
        {
            string title = IsExactHandMode && _exactCards.Length == 2
                ? $"Main exacte ({_exactCards[0]}{_exactCards[1]})"
                : (IsTextureMode && _activeTexturePreset is not null
                    ? $"Matrice 13×13 (Texture : {_activeTexturePreset.Name})"
                    : (IsEmptyBoardMode ? "Matrice 13×13 (éditable en direct)" : "Matrice 13×13 (Range de base)"));

            bool syncSlider = !string.Equals(_lastSyncedRangeText, _rangeText, StringComparison.Ordinal);
            _lastSyncedRangeText = _rangeText;
            MatrixController.DisplayEditableRange(_filteredRange, _rangeText, title, recordHistory: false, syncSlider: syncSlider);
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

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
