using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PokEV.Desktop.Controls;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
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
    public string ToolTipText => $"{Preset.DetailedExplanation} · {Preset.ExamplesText}";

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
    private bool _isEnabled = true;
    private double _weightPercent = 100.0;
    private string _weightPercentText = "100";
    private double _percentage;
    private int _comboCount;
    private double _weightedCombos;
    private bool _hasSelections;
    private bool _isUserCustomName;
    private bool _suppressAutoName;
    private bool _suppressSlotCallback;

    public ColorFilterSlotViewModel(
        int index,
        string defaultName,
        Color color,
        Action onNameChanged,
        Action<int, bool, double>? onFilterConfigChanged = null)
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
        _onFilterConfigChanged = onFilterConfigChanged;
        ToggleEnabledCommand = new RelayCommand(() => IsEnabled = !IsEnabled);
    }

    private readonly Action _onNameChanged;
    private readonly Action<int, bool, double>? _onFilterConfigChanged;

    public int Index { get; }
    public Color Color { get; }
    public SolidColorBrush Brush { get; }
    public SolidColorBrush SoftBackgroundBrush { get; }
    public string ShortcutLabel { get; }
    public RelayCommand ToggleEnabledCommand { get; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
            {
                OnPropertyChanged(nameof(RowOpacity));
                OnPropertyChanged(nameof(StatusBadgeText));
                if (!_suppressSlotCallback)
                {
                    _onFilterConfigChanged?.Invoke(Index, _isEnabled, _weightPercent);
                }
            }
        }
    }

    public double RowOpacity => 1.0;
    public string StatusBadgeText => !_isEnabled ? "Inactif" : (HasSelections ? "Actif" : "Prêt");

    public double WeightPercent
    {
        get => _weightPercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), 0.0, 100.0);
            if (SetProperty(ref _weightPercent, clamped))
            {
                _suppressSlotCallback = true;
                WeightPercentText = clamped.ToString("0.#", CultureInfo.InvariantCulture);
                _suppressSlotCallback = false;
                if (!_suppressSlotCallback)
                {
                    _onFilterConfigChanged?.Invoke(Index, _isEnabled, _weightPercent);
                }
            }
        }
    }

    public string WeightPercentText
    {
        get => _weightPercentText;
        set
        {
            if (SetProperty(ref _weightPercentText, value) && !_suppressSlotCallback)
            {
                string norm = (value ?? string.Empty).Trim().Replace(',', '.');
                if (double.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                {
                    double clamped = Math.Clamp(Math.Round(parsed, 1), 0.0, 100.0);
                    _weightPercent = clamped;
                    _onFilterConfigChanged?.Invoke(Index, _isEnabled, _weightPercent);
                }
            }
        }
    }

    public void SyncStreetConfig(bool isEnabled, double weightPercent)
    {
        _suppressSlotCallback = true;
        IsEnabled = isEnabled;
        _weightPercent = Math.Clamp(weightPercent, 0.0, 100.0);
        _weightPercentText = _weightPercent.ToString("0.#", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(WeightPercent));
        OnPropertyChanged(nameof(WeightPercentText));
        _suppressSlotCallback = false;
    }

    public string Name
    {
        get => _name;
        set
        {
            string trimmed = (value ?? string.Empty);
            if (trimmed.Length > 30) trimmed = trimmed[..30];
            if (SetProperty(ref _name, trimmed))
            {
                if (!_suppressAutoName)
                {
                    _isUserCustomName = !string.IsNullOrWhiteSpace(trimmed);
                }

                OnPropertyChanged(nameof(IsNameEmpty));
                OnPropertyChanged(nameof(DisplayLabel));
                if (!_suppressAutoName)
                {
                    _onNameChanged();
                }
            }
        }
    }

    public bool IsUserCustomName => _isUserCustomName;
    public bool IsNameEmpty => string.IsNullOrWhiteSpace(Name);
    public string DisplayLabel => string.IsNullOrWhiteSpace(Name) ? $"Filtre {ShortcutLabel}" : Name;

    public void ApplyAutoSuggestedName(string? autoName)
    {
        string target = autoName ?? string.Empty;
        if (string.Equals(_name, target, StringComparison.Ordinal)) return;

        _suppressAutoName = true;
        _name = target;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(IsNameEmpty));
        OnPropertyChanged(nameof(DisplayLabel));
        _suppressAutoName = false;
    }

    public void ResetNameTracking()
    {
        _isUserCustomName = false;
        ApplyAutoSuggestedName(string.Empty);
    }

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
        private set
        {
            if (SetProperty(ref _comboCount, value))
            {
                OnPropertyChanged(nameof(CombosText));
            }
        }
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
        private set
        {
            if (SetProperty(ref _hasSelections, value))
            {
                OnPropertyChanged(nameof(StatusBadgeText));
            }
        }
    }

    public string PercentageText => PercentageFormatter.Format(Percentage);
    public string CombosText => $"{ComboCount} c.";

    public void UpdateStats(double percentage, int comboCount, double weightedCombos, bool isReversed, bool hasSelections)
    {
        Percentage = percentage;
        ComboCount = comboCount;
        WeightedCombos = weightedCombos;
        IsReversed = isReversed;
        HasSelections = hasSelections;
    }
}

public sealed record CategoryFilterSegmentViewModel(
    double Fraction,
    Brush FillBrush,
    Brush BorderBrush,
    Thickness BorderThickness);

public sealed class PostflopCategoryViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isIsolated;
    private bool _isHoverHighlighted;
    private double _activeFilterFraction;
    private string _hoverBadgeText = string.Empty;
    private Brush? _activeFilterBrush;
    private Brush? _activeFilterSoftBrush;

    public PostflopCategoryViewModel(PostflopCategoryResult model)
    {
        Model = model;
        var color = (Color)ColorConverter.ConvertFromString(model.AccentColorHex);
        AccentBrush = new SolidColorBrush(color);
        AccentBrush.Freeze();
        FilterSegments = new ObservableCollection<CategoryFilterSegmentViewModel>();
    }

    public ObservableCollection<CategoryFilterSegmentViewModel> FilterSegments { get; }
    public bool HasFilterSegments => FilterSegments.Count > 0;
    public void NotifySegmentsChanged() => OnPropertyChanged(nameof(HasFilterSegments));

    public PostflopCategoryResult Model { get; private set; }
    public string Key => Model.Key;
    public string Label => Model.Label;
    public string Tooltip => Model.Tooltip;
    public int ComboCount => Model.ComboCount;
    public double WeightedCombos => Model.WeightedCombos;
    public double Percentage => Model.Percentage;
    public double BarFraction => Math.Clamp(Model.Percentage / 100.0, 0.0, 1.0);
    public string PercentageText => PercentageFormatter.Format(Model.Percentage);
    public string CombosText => Model.MatchingCombos.Count > 0 ? $"{Model.ComboCount} c." : $"{Model.WeightedCombos:0.#} c.";
    public SolidColorBrush AccentBrush { get; }

    public void UpdateModel(PostflopCategoryResult model)
    {
        Model = model;
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(ComboCount));
        OnPropertyChanged(nameof(WeightedCombos));
        OnPropertyChanged(nameof(Percentage));
        OnPropertyChanged(nameof(BarFraction));
        OnPropertyChanged(nameof(PercentageText));
        OnPropertyChanged(nameof(CombosText));
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(HasPartialFilterFill));
            }
        }
    }

    public double ActiveFilterFraction
    {
        get => _activeFilterFraction;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 1.0);
            if (SetProperty(ref _activeFilterFraction, clamped))
            {
                OnPropertyChanged(nameof(HasPartialFilterFill));
            }
        }
    }

    public bool HasPartialFilterFill =>
        !IsSelected &&
        ActiveFilterFraction > 0.0001 &&
        ActiveFilterFraction < 0.9999 &&
        ActiveFilterSoftBrush is not null;

    public bool IsIsolated
    {
        get => _isIsolated;
        set => SetProperty(ref _isIsolated, value);
    }

    public Brush? ActiveFilterBrush
    {
        get => _activeFilterBrush;
        set => SetProperty(ref _activeFilterBrush, value);
    }

    public Brush? ActiveFilterSoftBrush
    {
        get => _activeFilterSoftBrush;
        set
        {
            if (SetProperty(ref _activeFilterSoftBrush, value))
            {
                OnPropertyChanged(nameof(HasPartialFilterFill));
            }
        }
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

    public PreflopStatItem Model { get; private set; }
    public string Key => Model.Key;
    public string Label => Model.Label;
    public string Tooltip => Model.Tooltip;
    public double Percentage => Model.Percentage;
    public double BarFraction => Math.Clamp(Model.Percentage / 100.0, 0.0, 1.0);
    public string PercentageText => PercentageFormatter.Format(Model.Percentage);
    public string CombosText => $"{Model.WeightedCombos:0.#} c.";
    public SolidColorBrush AccentBrush { get; }

    public void UpdateModel(PreflopStatItem model)
    {
        Model = model;
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(Percentage));
        OnPropertyChanged(nameof(BarFraction));
        OnPropertyChanged(nameof(PercentageText));
        OnPropertyChanged(nameof(CombosText));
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

public sealed class PostflopAnalyzerViewModel : ObservableObject
{
    private sealed class StreetFilterSlotData
    {
        public HashSet<string> SelectedCategories { get; } = new(StringComparer.Ordinal);
        public HashSet<short> ManualIncluded { get; } = [];
        public HashSet<short> ManualExcluded { get; } = [];
        public Dictionary<string, double> CategoryWeights { get; } = new(StringComparer.Ordinal);
        public bool IsReversed { get; set; }
        public bool IsEnabled { get; set; } = true;
        public double WeightPercent { get; set; } = 100.0;
        public int PriorityOrder { get; set; } = int.MaxValue;

        public bool HasAny => SelectedCategories.Count > 0 || ManualIncluded.Count > 0 || ManualExcluded.Count > 0 || IsReversed;

        public void Clear()
        {
            SelectedCategories.Clear();
            ManualIncluded.Clear();
            ManualExcluded.Clear();
            CategoryWeights.Clear();
            IsReversed = false;
            IsEnabled = true;
            WeightPercent = 100.0;
            PriorityOrder = int.MaxValue;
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
    private string? _isolatedCategoryKey;
    private bool _isRangeDnaVisible;
    private bool _isEqrFeatureVisible;
    private bool _isFlopFilterAppliedToTurn;
    private bool _isTurnFilterAppliedToRiver;
    private bool _isAutoReactionEnabled;
    private readonly string[] _reactionSummaries = ["", "", ""]; // index = street that receives the filtered range

    // Preflop stage
    private string _preflopHeroPosition = "BTN";
    private string _preflopVillainPosition = "BB";
    private int _preflopLineIndex;
    private string _preflopStackText = "100";
    private string _preflopOpenText = "2.5";
    private string _preflopSummaryText = string.Empty;
    private string _preflopEquityText = string.Empty;
    private int _preflopEquityRequest;
    private FilterPassMode _filterPassMode = FilterPassMode.OutsideFilters;
    private int _nextPrioritySeq = 1;
    private bool _categoryDragTargetSelect = true;
    private bool _matrixFilterPaintAdd = true;

    private HandRange _baseParsedRange = HandRange.Empty;
    private HandRange _filteredRange = HandRange.Empty;
    private bool _suppressMatrixSync;
    private bool _suppressSliderSyncOnNextDisplay;
    private bool _suppressTextureClearOnBoardSet;
    private CancellationTokenSource? _activeRangeEqCts;
    private string _activeRangeEquityText = "—";
    private string _activeRangeWinTieText = "Win — · Tie —";
    private string _activeRangeEquityHeaderText = "Équité de la range";
    private bool _hasActiveRangeEquity;

    private BoardPreset? _activeTexturePreset;

    private bool _isEmptyBoardMode = true;
    private bool _isTextureMode;
    private bool _showDrawsSection = true;
    private string _leftMadeHandsTitle = "Mains Faites au Flop · moyenne";
    private string _leftDrawsTitle = "Tirages au Flop · moyenne";
    private string _rightRiverTitle = "Probabilité à la River";
    private string _rightRiverSubtitle = "Réalisation ou amélioration d'ici l'abattage";

    private string _activeTextureTitle = string.Empty;
    private string _activeTextureExplanation = string.Empty;
    private string _activeTextureBadge = string.Empty;

    private bool _isEvCalculatorOpen;
    private string _potBbText = "5";
    private string _effectiveStackBbText = "100";
    private string _betBbText = "0";
    private string _flopPotBbText = "5";
    private string _heroInitialStackBbText = "100";
    private string _villainInitialStackBbText = "100";
    private string _flopBetBbText = "0";
    private string _turnBetBbText = "0";
    private string _riverBetBbText = "0";
    private string _activeBetInputText = "0";
    private VillainThresholdUnit _activeBetUnit = VillainThresholdUnit.BigBlinds;
    private VillainThresholdUnit _comparisonUnit = VillainThresholdUnit.PercentPot;
    private bool _syncingStreetBet;
    private double _optimalBetBb;
    private string _optimalSizingSummaryText = string.Empty;
    private double _eqrPercent = 100.0;
    private double _cachedRawEquityPercent = 50.0;
    private double _cachedRetainedPercent = 100.0;
    private Card[] _evHeroCards = [];
    private CancellationTokenSource? _evCalcCts;
    private string _evHeroSummaryText = "Hero : Range Flop-E active";
    private string _evFoldPercentText = "0.000 %";
    private string _evCallPercentText = "100.0 %";
    private string _evRawEquityText = "50.00 %";
    private string _evRealizedEquityText = "50.00 %";
    private string _evRequiredEquityText = "25.00 %";
    private string _evCallValueText = "+0.00 bb";
    private string _evBetValueText = "+0.00 bb";
    private string _evPaidByBetterText = "0.000 %";
    private string _evCallVerdictText = "Call rentable";
    private bool _isCallProfitable = true;
    private bool _isBetProfitable = true;
    private bool _evHeroUsesExactCards;
    private bool _evHasActiveVillainFilters;
    private bool _hasValueCutWarning;
    private string _valueCutWarningText = string.Empty;
    private string _bestLineRecommendationText = string.Empty;
    private string _smallBlindChipsText = "5";
    private string _bigBlindChipsText = "10";
    private bool _potStackUsesChips;
    private string _activeVillainReadPreset = "Standard";
    private HeroPositionMode _heroPositionMode = HeroPositionMode.FirstToAct;
    private string _villainRaiseMultiplierText = "3";
    private bool _hasRaiseActionInTable;
    private string _evRaiseResponseSummaryText = string.Empty;
    private string _facingVillainSummaryText = string.Empty;
    private bool _syncingAutoFoldFilters;
    private double _lastFacingVillainBetBb;
    private IReadOnlyList<VillainProfilePreset> _villainProfiles = AppSettingsService.CreateDefaultProfiles();
    private string _customComparisonSizingText = "50";
    private string _customComparisonFoldText = "0.000 %";
    private string _customComparisonCallText = "100.0 %";
    private string _customComparisonEqVsCallText = "50.00 %";
    private string _customComparisonPaidBetterText = "0.000 %";
    private string _customComparisonEvText = "+0.00 bb";
    private bool _customComparisonIsBestLine;
    private double _lastComparisonMaxEvBb = double.NegativeInfinity;
    private List<VillainGroupEvInput> _lastComparisonInputs = [];
    private readonly Dictionary<string, VillainRowSavedState> _groupDecisionOverrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _groupRawEquities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _groupPaidByBetterShares = new(StringComparer.Ordinal);

    private string _flopTabLabel = "Flop";
    private string _turnTabLabel = "Turn";
    private string _riverTabLabel = "River";
    private bool _canUseTurnFilter;
    private bool _canUseRiverFilter;
    private string _unassignedPercentText = "100.0 %";
    private double _lastUnassignedPercentage = 100.0;

    private GridLength _dnaStrongWidth = new(25, GridUnitType.Star);
    private GridLength _dnaMediumWidth = new(25, GridUnitType.Star);
    private GridLength _dnaDrawsWidth = new(25, GridUnitType.Star);
    private GridLength _dnaAirWidth = new(25, GridUnitType.Star);
    private string _dnaStrongLabel = "Mains fortes : 0.000 %";
    private string _dnaMediumLabel = "Moyennes : 0.000 %";
    private string _dnaDrawsLabel = "Tirages : 0.000 %";
    private string _dnaAirLabel = "Air : 0.000 %";

    public PostflopAnalyzerViewModel(AppUserSettings? initialSettings = null)
    {
        var settings = initialSettings ?? AppSettingsService.Load();
        _isRangeDnaVisible = settings.OpenRangeDnaByDefault;
        _isEqrFeatureVisible = settings.ShowEqrFeature;
        _villainProfiles = settings.GetEffectiveProfiles();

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
            ColorFilters.Add(new ColorFilterSlotViewModel(f, DefaultFilterNames[f], FilterPalette[f], RebuildPieChartOnly, OnFilterSlotConfigChanged));
        }

        PieSlices = new ObservableCollection<PieSliceData>();
        MadeHands = new ObservableCollection<PostflopCategoryViewModel>();
        Draws = new ObservableCollection<PostflopCategoryViewModel>();
        PreflopRiverProjections = new ObservableCollection<PreflopStatItemViewModel>();

        MatrixController = new InteractiveMatrixViewModel();
        MatrixController.AttachEditorTarget(OnMatrixEditedByUser);
        MatrixController.AttachFilterPaintTarget(OnMatrixFilterCellPaint);
        MatrixController.AttachBlockedCardsProvider(GetBlockedCardMaskForMatrix);
        MatrixController.AttachFilterComboProvider(
            IsComboSelectedInActiveFilter,
            SetCombosSelectedInActiveFilter,
            () => HasActiveColorFilter ? FilterPalette[ActiveFilterIndex] : null,
            IsComboLockedByOtherFilter,
            IsComboLockedBySelectedCategory,
            GetComboFilterOwner);
        MatrixController.PaintStrokeCompleted += EndDragStroke;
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
        ClearMyCardsCommand = ClearDeadCardsCommand;
        RemoveMyCardCommand = RemoveDeadCardCommand;
        HideRangeDnaCommand = new RelayCommand(() => IsRangeDnaVisible = false);
        ShowRangeDnaCommand = new RelayCommand(() => IsRangeDnaVisible = !IsRangeDnaVisible);
        HideEqrFeatureCommand = new RelayCommand(HideEqrFeature);
        TogglePassModeCommand = new RelayCommand(() => IsPassOutsideFilters = !IsPassOutsideFilters);
        ClearCategoryIsolationCommand = new RelayCommand(ClearCategoryIsolation);
        ToggleApplyCurrentStreetFilterCommand = new RelayCommand(ToggleApplyCurrentStreetFilter);
        TogglePotStackUnitCommand = new RelayCommand(TogglePotStackUnit);
        ToggleBetUnitCommand = new RelayCommand(ToggleBetUnit);
        ToggleComparisonUnitCommand = new RelayCommand(ToggleComparisonUnit);
        ApplyOptimalSizingCommand = new RelayCommand(ApplyOptimalSizing);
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
        ToggleEvCalculatorCommand = new RelayCommand(() =>
        {
            IsEvCalculatorOpen = !IsEvCalculatorOpen;
        });
        ApplyQuickSizingCommand = new RelayCommand<string>(ApplyQuickSizing);
        ClearEvHeroHandCommand = new RelayCommand(ClearEvHeroHand);
        ApplyVillainReadPresetCommand = new RelayCommand<string>(ApplyVillainReadPreset);
        SetHeroPositionCommand = new RelayCommand<string>(SetHeroPosition);

        AvailableVillainProfiles = new ObservableCollection<VillainProfilePresetChipViewModel>();
        RebuildAvailableVillainProfiles();

        VillainGroupRows = new ObservableCollection<VillainGroupDecisionRowViewModel>();
        LineComparisons = new ObservableCollection<BettingLineViewModel>();

        Analyze();
        MatrixController.SetInitialStrengthInterval(0.0, 20.0);
        MatrixController.ResetHistory(_rangeText);
    }

    public ObservableCollection<VillainProfilePresetChipViewModel> AvailableVillainProfiles { get; }
    public ObservableCollection<VillainGroupDecisionRowViewModel> VillainGroupRows { get; }
    public ObservableCollection<BettingLineViewModel> LineComparisons { get; }

    public RelayCommand ToggleEvCalculatorCommand { get; }
    public RelayCommand<string> ApplyQuickSizingCommand { get; }
    public RelayCommand ClearEvHeroHandCommand { get; }
    public RelayCommand<string> ApplyVillainReadPresetCommand { get; }
    public RelayCommand<string> SetHeroPositionCommand { get; }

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
    public RelayCommand ClearMyCardsCommand { get; }
    public RelayCommand<BoardCardSlotViewModel> RemoveMyCardCommand { get; }
    public RelayCommand ToggleApplyCurrentStreetFilterCommand { get; }
    public RelayCommand TogglePotStackUnitCommand { get; }
    public RelayCommand ToggleBetUnitCommand { get; }
    public RelayCommand ToggleComparisonUnitCommand { get; }
    public RelayCommand ApplyOptimalSizingCommand { get; }
    public RelayCommand<BoardCardSlotViewModel> RemoveDeadCardCommand { get; }
    public RelayCommand HideRangeDnaCommand { get; }
    public RelayCommand ShowRangeDnaCommand { get; }
    public RelayCommand HideEqrFeatureCommand { get; }
    public RelayCommand TogglePassModeCommand { get; }
    public RelayCommand ClearCategoryIsolationCommand { get; }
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

    public IReadOnlyList<Card> BoardCardsList => ParseBoardSafe();

    /// <summary>Villain range reaching the current street: earlier streets' filters applied, card removal included.</summary>
    public HandRange RemainingVillainRange
    {
        get
        {
            int street = ParseBoardSafe().Length - 3;
            return street is >= 0 and < 3 && _streetSnapshots[street] is { } snap ? snap.InputRange : _filteredRange;
        }
    }
    public IReadOnlyList<BoardCardSlotViewModel> DeadCardSlots => BoardCardSlotViewModel.BuildDynamicCards(DeadCardsText, 2);
    public bool HasDeadCards => DeadCardsList.Count > 0;
    public bool CanAddDeadCard => DeadCardSlots.Count < 2;
    public string DeadCardsSummaryText =>
        DeadCardsList.Count == 0
            ? "Mes cartes : aucune"
            : $"Mes cartes · {DeadCardsList.Count}/2 : {string.Join(" ", DeadCardsList)}";

    public IReadOnlyList<Card> MyCardsList => DeadCardsList;
    public IReadOnlyList<BoardCardSlotViewModel> MyCardSlots => DeadCardSlots;
    public bool HasMyCards => HasDeadCards;
    public bool CanAddMyCard => CanAddDeadCard;
    public string MyCardsSummaryText => DeadCardsSummaryText;
    public string MyCardsText
    {
        get => DeadCardsText;
        set => DeadCardsText = value;
    }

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
                _isolatedCategoryKey = null;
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
                RefreshCascadeAndActiveBetInput();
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
                var parsed = ParseDeadSafe();
                _evHeroCards = parsed.Length == 2 ? parsed : [];
                EvHeroUsesExactCards = _evHeroCards.Length == 2;
                OnPropertyChanged(nameof(DeadCardsList));
                OnPropertyChanged(nameof(DeadCardSlots));
                OnPropertyChanged(nameof(HasDeadCards));
                OnPropertyChanged(nameof(CanAddDeadCard));
                OnPropertyChanged(nameof(DeadCardsSummaryText));
                OnPropertyChanged(nameof(MyCardsText));
                OnPropertyChanged(nameof(MyCardsList));
                OnPropertyChanged(nameof(MyCardSlots));
                OnPropertyChanged(nameof(HasMyCards));
                OnPropertyChanged(nameof(CanAddMyCard));
                OnPropertyChanged(nameof(MyCardsSummaryText));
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
    public bool CanFilterCategories => true;

    public bool IsRangeDnaVisible
    {
        get => _isRangeDnaVisible;
        set
        {
            if (SetProperty(ref _isRangeDnaVisible, value))
            {
                OnPropertyChanged(nameof(IsRangeDnaHidden));
            }
        }
    }

    public bool IsEqrFeatureVisible
    {
        get => _isEqrFeatureVisible;
        set
        {
            if (SetProperty(ref _isEqrFeatureVisible, value))
            {
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public bool IsPassOutsideFilters
    {
        get => _filterPassMode == FilterPassMode.OutsideFilters;
        set
        {
            var next = value ? FilterPassMode.OutsideFilters : FilterPassMode.OnlyFiltered;
            if (SetProperty(ref _filterPassMode, next))
            {
                OnPropertyChanged(nameof(PassModeLabel));
                ReevaluateFromStreet(SelectedFilterStreet);
            }
        }
    }

    public string PassModeLabel => IsPassOutsideFilters ? "Passe : Hors filtres" : "Passe : Filtres";

    public string ActiveRangeEquityText { get => _activeRangeEquityText; private set => SetProperty(ref _activeRangeEquityText, value); }
    public string ActiveRangeWinTieText { get => _activeRangeWinTieText; private set => SetProperty(ref _activeRangeWinTieText, value); }
    public string ActiveRangeEquityHeaderText { get => _activeRangeEquityHeaderText; private set => SetProperty(ref _activeRangeEquityHeaderText, value); }
    public bool HasActiveRangeEquity { get => _hasActiveRangeEquity; private set => SetProperty(ref _hasActiveRangeEquity, value); }

    private void HideEqrFeature()
    {
        IsEqrFeatureVisible = false;
        var current = AppSettingsService.Load();
        AppSettingsService.Save(current with { ShowEqrFeature = false });
    }

    private void OnFilterSlotConfigChanged(int index, bool isEnabled, double weightPercent)
    {
        if ((uint)index >= 5) return;
        var slot = _streetFilters[SelectedFilterStreet][index];
        slot.IsEnabled = isEnabled;
        slot.WeightPercent = Math.Clamp(weightPercent, 0.0, 100.0);
        ReevaluateFromStreet(SelectedFilterStreet);
    }

    public void ClearTemporarySelectionsAndRestoreOverview()
    {
        _isolatedCategoryKey = null;
        ClearHoverBadges();
        SyncIsolationVisuals();
        if (MatrixController.IsFilterPaintMode && !HasAnyFilterCurrentStreet)
        {
            DeactivateColorFilter();
            return;
        }

        UpdateMatrixDisplay();
    }

    public void ApplyUserSettings(AppUserSettings settings)
    {
        IsRangeDnaVisible = settings.OpenRangeDnaByDefault;
        IsEqrFeatureVisible = settings.ShowEqrFeature;
        _villainProfiles = settings.GetEffectiveProfiles();
        RebuildAvailableVillainProfiles();
        if (VillainGroupRows.Count > 0 && _villainProfiles.Any(p => p.IsEnabled && string.Equals(p.Id, _activeVillainReadPreset, StringComparison.OrdinalIgnoreCase)))
        {
            ApplyVillainReadPreset(_activeVillainReadPreset);
        }
        else
        {
            RecomputeEvSummaryFromCachedEquity();
        }
    }

    public bool IsRangeDnaHidden => !IsRangeDnaVisible;

    /// <summary>Frequency editor for the right-click isolated category, shown while a filter is being edited.</summary>
    public bool ShowIsolatedCategoryWeight => IsCategoryIsolated && HasActiveColorFilter;

    public string IsolatedCategoryWeightText
    {
        get
        {
            if (!ShowIsolatedCategoryWeight) return "100";
            var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
            return (slot.CategoryWeights.TryGetValue(_isolatedCategoryKey!, out var w) ? w : 100.0).ToString("0.#", CultureInfo.InvariantCulture);
        }
        set
        {
            if (!ShowIsolatedCategoryWeight ||
                !double.TryParse((value ?? string.Empty).Replace(',', '.').Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var w))
            {
                return;
            }

            var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
            string key = _isolatedCategoryKey!;
            w = Math.Clamp(w, 0.0, 100.0);
            if (w >= 100.0) slot.CategoryWeights.Remove(key); else slot.CategoryWeights[key] = w;
            slot.SelectedCategories.Add(key); // editing the frequency puts the isolated hand type into the filter
            ReevaluateFromStreet(SelectedFilterStreet);
            OnPropertyChanged();
        }
    }
    public bool IsCategoryIsolated => !string.IsNullOrEmpty(_isolatedCategoryKey);
    public string IsolatedCategoryLabel
    {
        get
        {
            if (string.IsNullOrEmpty(_isolatedCategoryKey)) return string.Empty;
            var match = MadeHands.Concat(Draws).FirstOrDefault(x => string.Equals(x.Key, _isolatedCategoryKey, StringComparison.Ordinal));
            return match is not null ? $"Isolé : {match.Label} · A pour tout afficher" : string.Empty;
        }
    }

    public string BoardModeBadgeText =>
        IsTextureMode
            ? "Texture de Flop · Range de boards"
            : (IsEmptyBoardMode ? string.Empty : "Board Précis");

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
                OnPropertyChanged(nameof(ShowIsolatedCategoryWeight));
                OnPropertyChanged(nameof(IsolatedCategoryWeightText));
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
                if (value && slot.PriorityOrder == int.MaxValue)
                {
                    slot.PriorityOrder = _nextPrioritySeq++;
                }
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
                OnPropertyChanged(nameof(CanApplyCurrentStreetFilter));
                OnPropertyChanged(nameof(IsCurrentStreetFilterApplied));
                OnPropertyChanged(nameof(ApplyStreetFilterLabel));
                OnPropertyChanged(nameof(ReactionSummaryText));
                RefreshCascadeAndActiveBetInput();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Reaction chain: facing Hero's flop / turn bet, villain's folds and raises leave his range.
    // ---------------------------------------------------------------------------------------------

    public bool IsAutoReactionEnabled
    {
        get => _isAutoReactionEnabled;
        set
        {
            if (SetProperty(ref _isAutoReactionEnabled, value))
            {
                ReevaluateFromStreet(1);
                OnPropertyChanged(nameof(ReactionSummaryText));
            }
        }
    }

    public RelayCommand ToggleAutoReactionCommand => _toggleAutoReactionCommand ??= new RelayCommand(() => IsAutoReactionEnabled = !IsAutoReactionEnabled);
    private RelayCommand? _toggleAutoReactionCommand;

    public string AutoReactionLabel => "Réactions Vilain auto";

    public string ReactionSummaryText => !IsAutoReactionEnabled
        ? string.Empty
        : SelectedFilterStreet == 0
            ? "Réactions auto : au Turn et à la River, Vilain ne garde que les mains qui paient la mise Flop / Turn du calculateur (folds et raises retirés)."
            : _reactionSummaries[SelectedFilterStreet];

    private void RefreshReactionChain(int fromStreet)
    {
        if (!_isAutoReactionEnabled || _streetSnapshots[0] is null) return;
        ReevaluateFromStreet(fromStreet);
        OnPropertyChanged(nameof(ReactionSummaryText));
    }

    private HandRange ApplyVillainReaction(int fromStreet, HandRange range, StreetPipelineSnapshot snap, Card[] streetBoard)
    {
        if (!_isAutoReactionEnabled)
        {
            _reactionSummaries[fromStreet + 1] = string.Empty;
            return range;
        }

        var cascade = CurrentCascade;
        var state = fromStreet == 0 ? cascade.Flop : cascade.Turn;
        double pct = state.PotBb > 0.0 ? state.CommittedBetBb / state.PotBb * 100.0 : 0.0;
        var profile = _villainProfiles.FirstOrDefault(p => string.Equals(p.Id, _activeVillainReadPreset, StringComparison.OrdinalIgnoreCase))
                      ?? _villainProfiles[0];
        var r = VillainReactionFilter.Apply(range, snap.MadeHands.Concat(snap.Draws).ToList(), streetBoard, profile, pct, VillainInPosition);

        string street = fromStreet == 0 ? "Flop" : "Turn";
        _reactionSummaries[fromStreet + 1] = pct <= 0.0
            ? $"{street} : check de Hero, range Vilain inchangée."
            : $"{street} : mise {pct:0} % pot face à {profile.Name} → fold {PercentageFormatter.Format(r.FoldPercent)} · raise {PercentageFormatter.Format(r.RaisePercent)} · reste {PercentageFormatter.Format(r.ContinuePercent)} ({r.ContinuingRange.Count} combos).";
        return r.ContinuingRange;
    }

    // ---------------------------------------------------------------------------------------------
    // Preflop stage: seats, stacks and line → villain range, pot and stacks reaching the flop.
    // ---------------------------------------------------------------------------------------------

    public AutoRangeLibrary? AutoLibrary { get; set; }
    public IReadOnlyList<string> PreflopPositions => TablePositions.All;
    public IReadOnlyList<string> PreflopLines { get; } = ["Open / Call", "3-Bet / Call"];
    public string PreflopHeroPosition { get => _preflopHeroPosition; set => SetProperty(ref _preflopHeroPosition, value); }
    public string PreflopVillainPosition { get => _preflopVillainPosition; set => SetProperty(ref _preflopVillainPosition, value); }
    public int PreflopLineIndex { get => _preflopLineIndex; set => SetProperty(ref _preflopLineIndex, value); }
    public string PreflopStackText { get => _preflopStackText; set => SetProperty(ref _preflopStackText, value); }
    public string PreflopOpenText { get => _preflopOpenText; set => SetProperty(ref _preflopOpenText, value); }
    public string PreflopSummaryText { get => _preflopSummaryText; private set => SetProperty(ref _preflopSummaryText, value); }
    public string PreflopEquityText { get => _preflopEquityText; private set => SetProperty(ref _preflopEquityText, value); }
    public RelayCommand LoadPreflopSpotCommand => _loadPreflopSpotCommand ??= new RelayCommand(LoadPreflopSpot);
    private RelayCommand? _loadPreflopSpotCommand;

    private void LoadPreflopSpot()
    {
        if (AutoLibrary is null) return;

        PreflopSpotPlan plan;
        try
        {
            plan = PreflopSpotPlanner.Build(
                AutoLibrary,
                GameFormat.CashGame,
                ParseBbInput(PreflopStackText, 100.0),
                PreflopHeroPosition,
                PreflopVillainPosition,
                (PreflopLine)Math.Clamp(PreflopLineIndex, 0, 1),
                ParseBbInput(PreflopOpenText, 2.5));
        }
        catch (ArgumentException ex)
        {
            PreflopSummaryText = ex.Message;
            PreflopEquityText = string.Empty;
            return;
        }

        string ToInput(double bb) =>
            (_potStackUsesChips ? EvCalculator.BbToChips(bb, BigBlindChips) : bb).ToString("0.##", CultureInfo.InvariantCulture);
        FlopPotBbText = ToInput(plan.PotBb);
        HeroInitialStackBbText = ToInput(plan.HeroStackBb);
        VillainInitialStackBbText = ToInput(plan.VillainStackBb);
        if (plan.HeroInPosition is bool heroIp)
        {
            SetHeroPosition((heroIp ? HeroPositionMode.AfterVillain : HeroPositionMode.FirstToAct).ToString());
        }

        PreflopSummaryText = IsExactHandMode
            ? plan.Description + " · passez en mode Range pour étudier la range Vilain"
            : plan.Description;
        if (!IsExactHandMode)
        {
            RangeText = plan.VillainRangeText;
        }

        _ = ComputePreflopEquityAsync(plan);
    }

    private async Task ComputePreflopEquityAsync(PreflopSpotPlan plan)
    {
        int request = ++_preflopEquityRequest;
        var myCards = ParseDeadSafe();
        bool exact = myCards.Length == 2;
        PreflopEquityText = "Équité préflop : calcul…";
        try
        {
            var hero = exact
                ? HandRange.FromCombos([new WeightedCombo(new Combo(myCards[0], myCards[1]), 1.0)])
                : RangeParser.Parse(plan.HeroRangeText);
            var villain = RangeParser.Parse(plan.VillainRangeText);
            var eq = await Task.Run(() => EquityCalculator.Calculate([hero, villain], [], options: new EquityOptions
            {
                MonteCarloSamples = 150_000,
                UseParallel = true
            }));
            if (request != _preflopEquityRequest) return;
            string who = exact ? $"{myCards[0]} {myCards[1]}" : $"range {PreflopHeroPosition}";
            PreflopEquityText = $"Équité préflop Hero ({who}) vs range {PreflopVillainPosition} : {PercentageFormatter.Format(eq.Players[0].Equity * 100.0)}";
        }
        catch (Exception ex) when (ex is RangeParseException or ArgumentException or InvalidOperationException)
        {
            if (request == _preflopEquityRequest) PreflopEquityText = "Équité préflop indisponible : " + ex.Message;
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

    public bool CanApplyCurrentStreetFilter => SelectedFilterStreet < 2;

    public bool IsCurrentStreetFilterApplied
    {
        get => SelectedFilterStreet switch
        {
            0 => _isFlopFilterAppliedToTurn,
            1 => _isTurnFilterAppliedToRiver,
            _ => false
        };
        set
        {
            bool changed = SelectedFilterStreet switch
            {
                0 => SetProperty(ref _isFlopFilterAppliedToTurn, value, nameof(IsCurrentStreetFilterApplied)),
                1 => SetProperty(ref _isTurnFilterAppliedToRiver, value, nameof(IsCurrentStreetFilterApplied)),
                _ => false
            };

            if (changed)
            {
                OnPropertyChanged(nameof(ApplyStreetFilterLabel));
                if (SelectedFilterStreet < 2)
                {
                    ReevaluateFromStreet(SelectedFilterStreet + 1);
                }
            }
        }
    }

    public string ApplyStreetFilterLabel => SelectedFilterStreet switch
    {
        0 => _isFlopFilterAppliedToTurn ? "Filtre → Turn actif ✓" : "Appliquer au Turn →",
        1 => _isTurnFilterAppliedToRiver ? "Filtre → River actif ✓" : "Appliquer à la River →",
        _ => string.Empty
    };

    private void ToggleApplyCurrentStreetFilter()
    {
        if (!CanApplyCurrentStreetFilter) return;
        IsCurrentStreetFilterApplied = !IsCurrentStreetFilterApplied;
    }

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
        if (ActiveFilterIndex == -1 && !MatrixController.IsFilterPaintMode && _isolatedCategoryKey is null) return;

        ActiveFilterIndex = -1;
        _isolatedCategoryKey = null;
        ClearHoverBadges();
        SyncIsolationVisuals();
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

        _isolatedCategoryKey = null;
        SelectedFilterStreet = street;
        DisplayStreetSnapshot(street);
        ScheduleEvEquityAndSummaryUpdate();
    }

    public void ToggleIsolateCategory(PostflopCategoryViewModel item)
    {
        if (IsEmptyBoardMode || (IsTextureMode && ParseBoardSafe().Length < 3))
        {
            return;
        }

        _isolatedCategoryKey = string.Equals(_isolatedCategoryKey, item.Key, StringComparison.Ordinal)
            ? null
            : item.Key;

        SyncIsolationVisuals();
        UpdateMatrixDisplay();
    }

    public void ClearCategoryIsolation()
    {
        if (_isolatedCategoryKey is null) return;
        _isolatedCategoryKey = null;
        SyncIsolationVisuals();
        UpdateMatrixDisplay();
    }

    private void SyncIsolationVisuals()
    {
        foreach (var m in MadeHands) m.IsIsolated = string.Equals(m.Key, _isolatedCategoryKey, StringComparison.Ordinal);
        foreach (var d in Draws) d.IsIsolated = string.Equals(d.Key, _isolatedCategoryKey, StringComparison.Ordinal);
        OnPropertyChanged(nameof(IsCategoryIsolated));
        OnPropertyChanged(nameof(IsolatedCategoryLabel));
        OnPropertyChanged(nameof(ShowIsolatedCategoryWeight));
        OnPropertyChanged(nameof(IsolatedCategoryWeightText));
    }

    public void BeginCategoryDrag(PostflopCategoryViewModel item)
    {
        if (!HasActiveColorFilter)
        {
            ToggleColorFilter(0, allowDeactivate: false);
        }

        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        _categoryDragTargetSelect = !slot.IsReversed
            ? !(item.IsSelected || slot.SelectedCategories.Contains(item.Key))
            : !slot.SelectedCategories.Contains(item.Key);
        ApplyCategoryDrag(item);
    }

    public void ContinueCategoryDrag(PostflopCategoryViewModel item)
    {
        if (!HasActiveColorFilter) return;
        ApplyCategoryDrag(item);
    }

    private void ApplyCategoryDrag(PostflopCategoryViewModel item)
    {
        if (!HasActiveColorFilter) return;
        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        bool catChanged = _categoryDragTargetSelect
            ? slot.SelectedCategories.Add(item.Key)
            : slot.SelectedCategories.Remove(item.Key);
        bool manualChanged = false;

        // Keep overlapping combos protected across all selected categories:
        // adding a category clears prior manual exclusions for its combos;
        // removing a category only clears manual inclusions unique to that category.
        var snap = _streetSnapshots[SelectedFilterStreet];
        if (snap is not null)
        {
            var catCombos = item.Model.MatchingCombos;
            if (_categoryDragTargetSelect && !slot.IsReversed)
            {
                foreach (var c in catCombos)
                {
                    if (slot.ManualExcluded.Remove(c.Id))
                    {
                        manualChanged = true;
                    }
                }
            }
            else if (!_categoryDragTargetSelect)
            {
                var protectedIds = new HashSet<short>();
                foreach (var remainingKey in slot.SelectedCategories)
                {
                    var other = snap.MadeHands.Concat(snap.Draws)
                        .FirstOrDefault(r => string.Equals(r.Key, remainingKey, StringComparison.Ordinal));
                    if (other is not null)
                    {
                        foreach (var oc in other.MatchingCombos)
                        {
                            protectedIds.Add(oc.Id);
                        }
                    }
                }

                foreach (var c in catCombos)
                {
                    if (!protectedIds.Contains(c.Id))
                    {
                        if (slot.ManualIncluded.Remove(c.Id))
                        {
                            manualChanged = true;
                        }
                    }
                }
            }
        }

        if (catChanged || manualChanged)
        {
            if (slot.HasAny && slot.PriorityOrder == int.MaxValue)
            {
                slot.PriorityOrder = _nextPrioritySeq++;
            }

            if (!MatrixController.IsFilterPaintMode)
            {
                MatrixController.IsFilterPaintMode = true;
            }

            RefreshCurrentStreetFilterVisualsOnly();
        }
    }

    public void EndFilterDrag()
    {
        Card[] board = ParseBoardSafe();
        if (!IsTextureMode && board.Length >= 4 && SelectedFilterStreet < 2)
        {
            ReevaluateFromStreet(SelectedFilterStreet + 1);
        }
        else if (IsTextureMode && board.Length >= 4 && SelectedFilterStreet < 2)
        {
            ReevaluateFromStreet(SelectedFilterStreet + 1);
        }
    }

    private void EndDragStroke()
    {
        if (MatrixController.IsFilterPaintMode)
        {
            EndFilterDrag();
        }
        else
        {
            Analyze();
        }
    }

    private void RefreshCurrentStreetFilterVisualsOnly()
    {
        var snap = _streetSnapshots[SelectedFilterStreet];
        if (snap is null) return;

        EvaluateStreetFilter(SelectedFilterStreet);
        SyncCategorySelectionVisuals();
        UpdateColorFilterStatsAndPie(snap.FilterResult);
        UpdateStreetTabLabels();
        OnPropertyChanged(nameof(HasAnyFilterCurrentStreet));
        OnPropertyChanged(nameof(HasCategoryFilter));
        OnPropertyChanged(nameof(IsActiveFilterReversed));
        UpdateMatrixDisplay();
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

        HashSet<short>? isolatedComboFilter = null;
        if (!string.IsNullOrEmpty(_isolatedCategoryKey))
        {
            var cat = snapshot.MadeHands.Concat(snapshot.Draws)
                .FirstOrDefault(c => string.Equals(c.Key, _isolatedCategoryKey, StringComparison.Ordinal));
            if (cat is null) return;
            isolatedComboFilter = new HashSet<short>(cat.MatchingCombos.Select(c => c.Id));
        }

        var suitFilter = MatrixController.ActiveSuitBrush;
        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        var filterResult = snapshot.FilterResult;
        var cellCombos = new List<short>(12);
        foreach (var wc in snapshot.InputRange.CombosSpan)
        {
            if (isolatedComboFilter is not null && !isolatedComboFilter.Contains(wc.Combo.Id))
            {
                continue;
            }

            if (suitFilter is Suit targetSuit &&
                wc.Combo.Card1.Suit != targetSuit &&
                wc.Combo.Card2.Suit != targetSuit)
            {
                continue;
            }

            // Protect combos already claimed by another active filter or already included via a selected whole category:
            // they cannot be added or removed by clicking/dragging on the matrix (e.g. inside an isolated draw category).
            if (IsComboLockedByOtherFilter(wc.Combo, filterResult) ||
                IsComboLockedBySelectedCategory(wc.Combo, slot, snapshot))
            {
                continue;
            }

            var (r, c) = HandMatrix.GetCellCoordinates(wc.Combo);
            if (r == cell.Row && c == cell.Col)
            {
                cellCombos.Add(wc.Combo.Id);
            }
        }

        if (cellCombos.Count == 0) return;

        if (slot.PriorityOrder == int.MaxValue)
        {
            slot.PriorityOrder = _nextPrioritySeq++;
        }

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

        if (MatrixController.IsDragPainting)
        {
            RefreshCurrentStreetFilterVisualsOnly();
        }
        else
        {
            ReevaluateFromStreet(SelectedFilterStreet);
        }
    }

    private CardMask GetBlockedCardMaskForMatrix()
    {
        ulong mask = 0;
        foreach (var card in ParseBoardSafe()) mask |= card.Mask;
        foreach (var card in ParseDeadSafe()) mask |= card.Mask;
        if (IsExactHandMode)
        {
            foreach (var card in _exactCards) mask |= card.Mask;
        }

        return new CardMask(mask);
    }

    private bool IsComboSelectedInActiveFilter(Combo combo)
    {
        if (!HasActiveColorFilter) return false;
        var filterResult = _streetSnapshots[SelectedFilterStreet]?.FilterResult;
        if (filterResult is null) return false;
        return filterResult.Filters[ActiveFilterIndex].AssignedRange.Contains(combo);
    }

    private bool IsComboLockedByOtherFilter(Combo combo)
    {
        var filterResult = _streetSnapshots[SelectedFilterStreet]?.FilterResult;
        return IsComboLockedByOtherFilter(combo, filterResult);
    }

    private bool IsComboLockedByOtherFilter(Combo combo, StreetFilterResult? filterResult)
    {
        if (!HasActiveColorFilter || filterResult is null) return false;
        return filterResult.ComboToFilterIndex.TryGetValue(combo.Id, out int ownerIdx) &&
               ownerIdx != ActiveFilterIndex &&
               filterResult.UnassignedRange.GetWeight(combo) <= 1e-9;
    }

    private bool IsComboLockedBySelectedCategory(Combo combo)
    {
        if (!HasActiveColorFilter) return false;
        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        var snap = _streetSnapshots[SelectedFilterStreet];
        return IsComboLockedBySelectedCategory(combo, slot, snap);
    }

    private (int FilterIndex, Color Color, string FilterName)? GetComboFilterOwner(Combo combo)
    {
        var filterResult = _streetSnapshots[SelectedFilterStreet]?.FilterResult;
        if (filterResult is not null && filterResult.ComboToFilterIndex.TryGetValue(combo.Id, out int ownerIdx))
        {
            return (ownerIdx, FilterPalette[ownerIdx], ColorFilters[ownerIdx].DisplayLabel);
        }

        return null;
    }

    public void SelectRemainingInActiveFilter()
    {
        if (!HasActiveColorFilter) return;

        var snap = _streetSnapshots[SelectedFilterStreet];
        if (snap is null || snap.InputRange.IsEmpty) return;

        var filterResult = snap.FilterResult;
        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];

        HandRange source = filterResult is { HasActiveFilters: true }
            ? filterResult.UnassignedRange
            : snap.InputRange;

        bool changed = false;
        foreach (var wc in source.CombosSpan)
        {
            if (wc.Weight <= 1e-9) continue;
            if (IsComboLockedByOtherFilter(wc.Combo, filterResult) ||
                IsComboLockedBySelectedCategory(wc.Combo, slot, snap))
            {
                continue;
            }

            short id = wc.Combo.Id;
            if (!slot.IsReversed)
            {
                if (slot.ManualExcluded.Remove(id)) changed = true;
                if (slot.ManualIncluded.Add(id)) changed = true;
            }
            else
            {
                if (slot.ManualIncluded.Remove(id)) changed = true;
                if (slot.ManualExcluded.Add(id)) changed = true;
            }
        }

        if (!changed) return;

        if (slot.PriorityOrder == int.MaxValue)
        {
            slot.PriorityOrder = _nextPrioritySeq++;
        }

        if (!MatrixController.IsFilterPaintMode)
        {
            MatrixController.IsFilterPaintMode = true;
        }

        ReevaluateFromStreet(SelectedFilterStreet);
    }

    private static bool IsComboLockedBySelectedCategory(Combo combo, StreetFilterSlotData slot, StreetPipelineSnapshot? snap)
    {
        if (slot.IsReversed || snap is null || slot.SelectedCategories.Count == 0)
        {
            return false;
        }

        foreach (var cat in snap.MadeHands.Concat(snap.Draws))
        {
            if (!slot.SelectedCategories.Contains(cat.Key))
            {
                continue;
            }

            foreach (var c in cat.MatchingCombos)
            {
                if (c.Id == combo.Id)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void SetCombosSelectedInActiveFilter(IReadOnlyList<Combo> combos, bool add)
    {
        if (!HasActiveColorFilter || combos.Count == 0) return;

        var snap = _streetSnapshots[SelectedFilterStreet];
        var filterResult = snap?.FilterResult;
        var slot = _streetFilters[SelectedFilterStreet][ActiveFilterIndex];
        var unlocked = combos
            .Where(c => !IsComboLockedByOtherFilter(c, filterResult) &&
                        !IsComboLockedBySelectedCategory(c, slot, snap))
            .ToList();
        if (unlocked.Count == 0) return;
        if (slot.PriorityOrder == int.MaxValue)
        {
            slot.PriorityOrder = _nextPrioritySeq++;
        }

        if (!slot.IsReversed)
        {
            foreach (var combo in unlocked)
            {
                if (add)
                {
                    slot.ManualExcluded.Remove(combo.Id);
                    slot.ManualIncluded.Add(combo.Id);
                }
                else
                {
                    slot.ManualIncluded.Remove(combo.Id);
                    slot.ManualExcluded.Add(combo.Id);
                }
            }
        }
        else
        {
            foreach (var combo in unlocked)
            {
                if (add)
                {
                    slot.ManualIncluded.Remove(combo.Id);
                    slot.ManualExcluded.Add(combo.Id);
                }
                else
                {
                    slot.ManualExcluded.Remove(combo.Id);
                    slot.ManualIncluded.Add(combo.Id);
                }
            }
        }

        ReevaluateFromStreet(SelectedFilterStreet);
    }

    private void ClearSingleFilter(ColorFilterSlotViewModel? filterVm)
    {
        if (filterVm is null) return;
        _streetFilters[SelectedFilterStreet][filterVm.Index].Clear();
        bool anyOtherStreetHas = Enumerable.Range(0, 3).Any(s => _streetFilters[s][filterVm.Index].HasAny);
        if (!anyOtherStreetHas)
        {
            filterVm.ResetNameTracking();
        }
        OnPropertyChanged(nameof(IsActiveFilterReversed));
        if (MatrixController.IsDragPainting)
        {
            RefreshCurrentStreetFilterVisualsOnly();
        }
        else
        {
            ReevaluateFromStreet(SelectedFilterStreet);
        }
    }

    private void ClearAllFiltersCurrentStreet()
    {
        for (int f = 0; f < 5; f++)
        {
            _streetFilters[SelectedFilterStreet][f].Clear();
            bool anyOtherStreetHas = Enumerable.Range(0, 3).Any(s => _streetFilters[s][f].HasAny);
            if (!anyOtherStreetHas)
            {
                ColorFilters[f].ResetNameTracking();
            }
        }

        OnPropertyChanged(nameof(IsActiveFilterReversed));
        if (MatrixController.IsDragPainting)
        {
            RefreshCurrentStreetFilterVisualsOnly();
        }
        else
        {
            ReevaluateFromStreet(SelectedFilterStreet);
        }
    }

    private void ClearAllFiltersAllStreets()
    {
        _isolatedCategoryKey = null;
        for (int s = 0; s < 3; s++)
        {
            for (int f = 0; f < 5; f++)
            {
                _streetFilters[s][f].Clear();
            }
        }

        for (int f = 0; f < 5; f++)
        {
            ColorFilters[f].ResetNameTracking();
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

        if (!string.Equals(excludeOwner, "Mort", StringComparison.Ordinal) &&
            !string.Equals(excludeOwner, "Hero", StringComparison.Ordinal))
        {
            try
            {
                foreach (var c in Card.ParseCards(DeadCardsText)) map.TryAdd(c, "Hero");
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

        if (!IsCategoryIsolated && !IsEmptyBoardMode && !MatrixController.IsFilterPaintMode && !HasAnyFilterCurrentStreet)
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
            // If currently viewing an example board from this texture, switch back to aggregated texture while keeping it open
            if (!string.IsNullOrEmpty(_boardText))
            {
                _suppressTextureClearOnBoardSet = true;
                try
                {
                    _boardText = string.Empty;
                    _previousBoardCount = 0;
                    _selectedFilterStreet = 0;
                    _isolatedCategoryKey = null;
                    OnPropertyChanged(nameof(BoardText));
                    OnPropertyChanged(nameof(SelectedFilterStreet));
                    NotifyStreetTabFlags();
                    NotifyBoardSlotProperties();
                }
                finally
                {
                    _suppressTextureClearOnBoardSet = false;
                }

                Analyze();
                return;
            }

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
            _suppressTextureClearOnBoardSet = true;
            try
            {
                BoardText = string.Join(" ", sample.Select(c => c.ToString()));
            }
            finally
            {
                _suppressTextureClearOnBoardSet = false;
            }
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
            ActiveTextureExplanation = $"{preset.DetailedExplanation} · {preset.ExamplesText}";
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
                BoardError = "Le board et mes cartes se chevauchent.";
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
                MatrixController.DisplayEditableRange(HandRange.Empty, RangeText, "Matrice 13×13 · vide");
            }

            return;
        }

        // CASE T: TEXTURE RANGE MODE (when no concrete 3+ card example board is set)
        if (_activeTexturePreset is not null && board.Length < 3)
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
            CardRemovalBadge = $"Moy. {texResult.AverageAvailableCombos:0.#} / {texResult.OriginalCombos:N0} combos · -{PercentageFormatter.Format(texResult.AverageBlockedPercentage)}";
            UpdateStreetTabLabels();
            StatusText = $"Flop-E · Texture {_activeTexturePreset.Name} · moyenne sur {texResult.ValidFlopsEvaluated:N0} flops · {_filteredRange.Count:N0} combos actifs.";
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

            LeftMadeHandsTitle = "Mains Faites au Flop · moyenne";
            LeftDrawsTitle = "Tirages au Flop · moyenne";
            RightRiverTitle = "Probabilité à la River";
            RightRiverSubtitle = "Réalisation ou amélioration d'ici l'abattage";

            if (board.Length > 0)
            {
                BoardError = "Flop incomplet : sélectionnez 3 cartes pour le Flop.";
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
                ? $"{preflop.OriginalCombos:N0} → {preflop.AvailableCombos:N0} combos · cartes mortes"
                : $"{preflop.AvailableCombos:N0} combos actifs · paquet de {52 - dead.Length} cartes";

            UpdateRangeDna(preflop.RangeDna);
            PopulateCategoryCollections(preflop.FlopMadeHands, preflop.FlopDraws);
            PopulateRiverProjections(preflop.RiverProjections);
            SyncCategorySelectionVisuals();
            UpdateColorFilterStatsAndPie(_streetSnapshots[0]?.FilterResult);
            UpdateStreetTabLabels();

            StatusText = $"Flop-E · Sans board · {preflop.AvailableCombos:N0} combos · Équité moy. vs random : {PercentageFormatter.Format(preflop.AverageShowdownEquityVsRandomPct)}";
            UpdateMatrixDisplay();
            ScheduleActiveRangeEquityUpdate();
            return;
        }

        if (board.Length > 5)
        {
            BoardError = "Le board ne peut pas dépasser 5 cartes.";
            return;
        }

        // CASE B: DEFINED BOARD (Flop -> Turn -> River continuous filter pipeline)
        IsEmptyBoardMode = false;
        IsTextureMode = _activeTexturePreset is not null;
        if (IsTextureMode)
        {
            ActiveTextureBadge = "Exemple précis";
        }
        CanUseTurnFilter = board.Length >= 4;
        CanUseRiverFilter = board.Length == 5;

        RunFullStreetPipeline(board, dead, startFromStreet: 0);
        DisplayStreetSnapshot(SelectedFilterStreet);
    }

    private void ReevaluateFromStreet(int startStreet)
    {
        Card[] board = ParseBoardSafe();
        Card[] dead = ParseDeadSafe();

        if (IsTextureMode && board.Length < 3 && _streetSnapshots[0] is not null)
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

        // STREET 1: TURN (board[0..4]) — Gated by explicit Flop -> Turn activation button!
        if (board.Length >= 4)
        {
            if (startFromStreet <= 1 || _streetSnapshots[1] is null)
            {
                var turnBoard = board.Take(4).ToArray();
                var flopRetained = _isFlopFilterAppliedToTurn
                    ? (_streetSnapshots[0]!.FilterResult?.RetainedUnionRange ?? _streetSnapshots[0]!.InputRange)
                    : _streetSnapshots[0]!.InputRange;
                flopRetained = ApplyVillainReaction(0, flopRetained, _streetSnapshots[0]!, board.Take(3).ToArray());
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

        // STREET 2: RIVER (board[0..5]) — Gated by explicit Turn -> River activation button!
        if (board.Length == 5)
        {
            if (startFromStreet <= 2 || _streetSnapshots[2] is null)
            {
                var turnRetained = _isTurnFilterAppliedToRiver
                    ? (_streetSnapshots[1]!.FilterResult?.RetainedUnionRange ?? _streetSnapshots[1]!.InputRange)
                    : _streetSnapshots[1]!.InputRange;
                turnRetained = ApplyVillainReaction(1, turnRetained, _streetSnapshots[1]!, board.Take(4).ToArray());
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
                mem.IsReversed,
                mem.WeightPercent,
                mem.IsEnabled,
                mem.PriorityOrder,
                mem.CategoryWeights);
        }

        var allCats = snap.MadeHands.Concat(snap.Draws).ToList();
        snap.FilterResult = StreetFilterEvaluator.Evaluate(snap.InputRange, allCats, defs, _filterPassMode);

        if (street == SelectedFilterStreet)
        {
            var boardCards = ParseBoardSafe();
            for (int f = 0; f < 5; f++)
            {
                if (ColorFilters[f].IsUserCustomName)
                {
                    continue;
                }

                var mem = _streetFilters[street][f];
                var eval = snap.FilterResult.Filters[f];
                if (mem.HasAny)
                {
                    var bucket = HandStrengthClassifier.InferDominantBucket(
                        eval.AssignedRange,
                        allCats,
                        mem.SelectedCategories,
                        boardCards);
                    ColorFilters[f].ApplyAutoSuggestedName(HandStrengthClassifier.GetBucketLabel(bucket));
                }
                else if (!Enumerable.Range(0, 3).Any(s => _streetFilters[s][f].HasAny))
                {
                    ColorFilters[f].ApplyAutoSuggestedName(string.Empty);
                }
            }
        }
    }

    private void DisplayStreetSnapshot(int street)
    {
        var snap = _streetSnapshots[street];
        if (snap is null) return;

        OnPropertyChanged(nameof(ReactionSummaryText));
        _filteredRange = snap.InputRange;

        if (IsTextureMode && ParseBoardSafe().Length < 3)
        {
            ShowDrawsSection = true;
            LeftMadeHandsTitle = "Mains Faites au Flop · moyenne";
            LeftDrawsTitle = "Tirages au Flop · moyenne";
            RightRiverTitle = "Probabilité à la River";
            RightRiverSubtitle = $"Réalisation moyenne sur « {_activeTexturePreset?.Name} »";
        }
        else
        {
            bool isRiver = street == 2;
            ShowDrawsSection = !isRiver;
            LeftMadeHandsTitle = "Main actuelle";
            LeftDrawsTitle = street == 0 ? "Tirages au Flop" : "Tirages à la Turn";
            RightRiverTitle = isRiver ? "Répartition à la River" : "Probabilité à la River";
            RightRiverSubtitle = isRiver ? "Force finale exacte sur le board complet" : "Réalisation ou amélioration d'ici l'abattage";

            int blocked = _baseParsedRange.Count - snap.InputRange.Count;
            double blockedPct = _baseParsedRange.TotalWeight > 0
                ? PercentageFormatter.ClampPercent((_baseParsedRange.TotalWeight - snap.InputRange.TotalWeight) / _baseParsedRange.TotalWeight * 100.0)
                : 0.0;
            CardRemovalBadge = blocked > 0
                ? $"{_baseParsedRange.Count:N0} → {snap.InputRange.Count:N0} combos · -{blocked} · -{PercentageFormatter.Format(blockedPct)}"
                : $"{snap.InputRange.Count:N0} combos actifs";

            string stLabel = street switch { 0 => "Flop", 1 => "Turn", _ => "River" };
            StatusText = $"Flop-E · {stLabel} · {snap.InputRange.Count:N0} combos en entrée · poids {snap.InputRange.TotalWeight:0.#}.";
        }

        UpdateRangeDna(snap.RangeDna);
        PopulateCategoryCollections(snap.MadeHands, snap.Draws);
        PopulateRiverProjections(snap.RiverProjections);
        SyncCategorySelectionVisuals();
        SyncIsolationVisuals();
        UpdateColorFilterStatsAndPie(snap.FilterResult);
        for (int f = 0; f < 5; f++)
        {
            var mem = _streetFilters[street][f];
            ColorFilters[f].SyncStreetConfig(mem.IsEnabled, mem.WeightPercent);
        }
        OnPropertyChanged(nameof(HasAnyFilterCurrentStreet));
        OnPropertyChanged(nameof(HasCategoryFilter));
        OnPropertyChanged(nameof(IsActiveFilterReversed));

        UpdateMatrixDisplay();
        ScheduleActiveRangeEquityUpdate();
    }

    private static readonly Brush UnassignedSegmentBorder = CreateFrozenBrush(0xE2, 0xE8, 0xF0);
    private static readonly Brush UnassignedSegmentFill = CreateFrozenBrush(0xF8, 0xFA, 0xFC);

    private void SyncCategorySelectionVisuals()
    {
        var activeSlot = HasActiveColorFilter ? _streetFilters[SelectedFilterStreet][ActiveFilterIndex] : null;
        var activeColor = HasActiveColorFilter ? ColorFilters[ActiveFilterIndex] : null;
        var snap = _streetSnapshots[SelectedFilterStreet];
        var filterResult = snap?.FilterResult;
        var activeAssigned = HasActiveColorFilter && filterResult is not null
            ? filterResult.Filters[ActiveFilterIndex].AssignedRange
            : null;

        void ApplyTo(IEnumerable<PostflopCategoryViewModel> items)
        {
            foreach (var item in items)
            {
                item.FilterSegments.Clear();

                // 1. Build multi-filter proportional segments (fill + contour) — kept visible even after finishing filter edit!
                var filterParts = new List<(int FilterIdx, double Frac)>(5);
                if (snap is not null && item.Model.MatchingCombos.Count > 0 && filterResult is { HasActiveFilters: true })
                {
                    double totalW = 0.0;
                    int totalCnt = 0;
                    foreach (var c in item.Model.MatchingCombos)
                    {
                        double inW = snap.InputRange.GetWeight(c);
                        if (inW <= 0.0) continue;
                        totalW += inW;
                        totalCnt++;
                    }

                    if (totalCnt > 0)
                    {
                        for (int f = 0; f < 5; f++)
                        {
                            var fRange = filterResult.Filters[f].AssignedRange;
                            if (fRange.IsEmpty) continue;
                            double selW = 0.0;
                            int selCnt = 0;
                            foreach (var c in item.Model.MatchingCombos)
                            {
                                double inW = snap.InputRange.GetWeight(c);
                                if (inW <= 0.0) continue;
                                if (fRange.Contains(c))
                                {
                                    selW += inW;
                                    selCnt++;
                                }
                            }

                            if (selCnt > 0)
                            {
                                double fracF = selCnt == totalCnt
                                    ? 1.0
                                    : Math.Clamp(totalW > 0.0 ? selW / totalW : (double)selCnt / totalCnt, 0.0, 1.0);
                                if (fracF > 0.0001)
                                {
                                    filterParts.Add((f, fracF));
                                }
                            }
                        }
                    }
                    else if (HasActiveColorFilter && activeSlot is not null && !activeSlot.IsReversed && activeSlot.SelectedCategories.Contains(item.Key))
                    {
                        filterParts.Add((ActiveFilterIndex, 1.0));
                    }
                }
                else
                {
                    for (int f = 0; f < 5; f++)
                    {
                        var slotF = _streetFilters[SelectedFilterStreet][f];
                        if (!slotF.HasAny) continue;
                        bool hitF = slotF.IsReversed
                            ? !slotF.SelectedCategories.Contains(item.Key)
                            : slotF.SelectedCategories.Contains(item.Key);
                        if (hitF)
                        {
                            filterParts.Add((f, 1.0));
                        }
                    }

                    if (filterParts.Count > 1)
                    {
                        double split = 1.0 / filterParts.Count;
                        for (int i = 0; i < filterParts.Count; i++)
                        {
                            filterParts[i] = (filterParts[i].FilterIdx, split);
                        }
                    }
                }

                if (filterParts.Count > 0)
                {
                    double sumF = filterParts.Sum(p => p.Frac);
                    if (sumF > 1.0)
                    {
                        for (int i = 0; i < filterParts.Count; i++)
                        {
                            filterParts[i] = (filterParts[i].FilterIdx, filterParts[i].Frac / sumF);
                        }
                        sumF = 1.0;
                    }

                    double unassignedTail = 1.0 - sumF;
                    bool hasTail = unassignedTail > 0.005;
                    int segTotal = filterParts.Count + (hasTail ? 1 : 0);

                    for (int i = 0; i < filterParts.Count; i++)
                    {
                        var (fIdx, fFrac) = filterParts[i];
                        var colSlot = ColorFilters[fIdx];
                        Thickness bdr = segTotal == 1
                            ? new Thickness(1.4)
                            : (i == 0
                                ? new Thickness(1.4, 1.4, 0, 1.4)
                                : (i == segTotal - 1 ? new Thickness(0, 1.4, 1.4, 1.4) : new Thickness(0, 1.4, 0, 1.4)));
                        item.FilterSegments.Add(new CategoryFilterSegmentViewModel(fFrac, colSlot.SoftBackgroundBrush, colSlot.Brush, bdr));
                    }

                    if (hasTail)
                    {
                        item.FilterSegments.Add(new CategoryFilterSegmentViewModel(
                            unassignedTail,
                            UnassignedSegmentFill,
                            UnassignedSegmentBorder,
                            new Thickness(0, 1.2, 1.2, 1.2)));
                    }
                }

                item.NotifySegmentsChanged();

                // 2. Maintain active-filter toggle state for BeginCategoryDrag / active-filter border
                if (!HasActiveColorFilter || activeSlot is null || activeColor is null)
                {
                    item.IsSelected = false;
                    item.ActiveFilterFraction = 0.0;
                    item.ActiveFilterBrush = null;
                    item.ActiveFilterSoftBrush = null;
                    continue;
                }

                double activeFrac = 0.0;
                int activeMatchIdx = filterParts.FindIndex(p => p.FilterIdx == ActiveFilterIndex);
                if (activeMatchIdx >= 0)
                {
                    activeFrac = filterParts[activeMatchIdx].Frac;
                }
                else if (snap is not null && item.Model.MatchingCombos.Count > 0 && activeAssigned is not null)
                {
                    int totalCnt = item.Model.MatchingCombos.Count(c => snap.InputRange.GetWeight(c) > 0.0);
                    int selCnt = item.Model.MatchingCombos.Count(c => snap.InputRange.GetWeight(c) > 0.0 && activeAssigned.Contains(c));
                    activeFrac = totalCnt > 0 ? (double)selCnt / totalCnt : 0.0;
                }

                bool full = activeFrac >= 0.9999;
                item.ActiveFilterBrush = activeFrac > 0.0001 ? activeColor.Brush : null;
                item.ActiveFilterSoftBrush = activeFrac > 0.0001 ? activeColor.SoftBackgroundBrush : null;
                item.ActiveFilterFraction = full ? 1.0 : activeFrac;
                item.IsSelected = full;
            }
        }

        ApplyTo(MadeHands);
        ApplyTo(Draws);
    }

    private void UpdateColorFilterStatsAndPie(StreetFilterResult? result)
    {
        if (result is null)
        {
            _lastUnassignedPercentage = 100.0;
            ResetEmptyPieChart();
            return;
        }

        var snap = _streetSnapshots[SelectedFilterStreet];
        bool hasConcreteCombos = snap is not null &&
            snap.MadeHands.Concat(snap.Draws).Any(c => c.MatchingCombos.Count > 0);

        if (hasConcreteCombos)
        {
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

            _lastUnassignedPercentage = result.HasActiveFilters ? result.UnassignedPercentage : 100.0;
            UnassignedPercentText = result.HasActiveFilters
                ? PercentageFormatter.Format(result.UnassignedPercentage)
                : "100.0 %";
        }
        else
        {
            // Empty board or aggregated texture: combine exact manual matrix combos with average flop category hit estimates
            var catPctLookup = snap is not null
                ? snap.MadeHands.Concat(snap.Draws).ToDictionary(c => c.Key, c => c.Percentage, StringComparer.Ordinal)
                : new Dictionary<string, double>(StringComparer.Ordinal);

            double usedPct = 0.0;
            for (int f = 0; f < 5; f++)
            {
                var eval = result.Filters[f];
                var mem = _streetFilters[SelectedFilterStreet][f];

                double pct = eval.AssignedPercentage;
                double weight = eval.AssignedWeight;
                int count = eval.AssignedComboCount;

                if (weight <= 0.0 && (mem.SelectedCategories.Count > 0 || mem.IsReversed) && result.InputRange.TotalWeight > 0)
                {
                    double catSum = 0.0;
                    foreach (var key in mem.SelectedCategories)
                    {
                        if (catPctLookup.TryGetValue(key, out double cPct))
                        {
                            catSum += cPct;
                        }
                    }

                    double rawPct = mem.IsReversed
                        ? Math.Max(0.0, 100.0 - Math.Min(100.0, catSum))
                        : Math.Min(100.0, catSum);
                    rawPct *= Math.Clamp(mem.WeightPercent / 100.0, 0.0, 1.0);

                    pct = PercentageFormatter.ClampPercent(Math.Min(rawPct, Math.Max(0.0, 100.0 - usedPct)));
                    weight = pct / 100.0 * result.InputRange.TotalWeight;
                    count = (int)Math.Round(weight);
                }

                usedPct += pct;
                ColorFilters[f].UpdateStats(pct, count, weight, mem.IsReversed, mem.HasAny);
            }

            double remaining = PercentageFormatter.ClampPercent(Math.Max(0.0, 100.0 - usedPct));
            _lastUnassignedPercentage = remaining;
            UnassignedPercentText = result.HasActiveFilters
                ? PercentageFormatter.Format(remaining)
                : "100.0 %";
        }

        RebuildPieChartOnly();
        ScheduleEvEquityAndSummaryUpdate();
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

        if (_lastUnassignedPercentage > 0.0001)
        {
            PieSlices.Add(new PieSliceData("Non filtré", _lastUnassignedPercentage, PercentageFormatter.Format(_lastUnassignedPercentage), GrayPieBrush));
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
                return $"{baseName} · {PercentageFormatter.Format(keptPct)}";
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
        SyncCategoryCollection(MadeHands, madeHands);
        SyncCategoryCollection(Draws, draws);
    }

    private static void SyncCategoryCollection(
        ObservableCollection<PostflopCategoryViewModel> target,
        IReadOnlyList<PostflopCategoryResult> source)
    {
        if (target.Count == source.Count)
        {
            bool sameKeys = true;
            for (int i = 0; i < source.Count; i++)
            {
                if (!string.Equals(target[i].Key, source[i].Key, StringComparison.Ordinal))
                {
                    sameKeys = false;
                    break;
                }
            }

            if (sameKeys)
            {
                for (int i = 0; i < source.Count; i++)
                {
                    target[i].UpdateModel(source[i]);
                }
                return;
            }
        }

        target.Clear();
        foreach (var item in source) target.Add(new PostflopCategoryViewModel(item));
    }

    private void PopulateRiverProjections(IReadOnlyList<PreflopStatItem> items)
    {
        if (PreflopRiverProjections.Count == items.Count)
        {
            bool sameKeys = true;
            for (int i = 0; i < items.Count; i++)
            {
                if (!string.Equals(PreflopRiverProjections[i].Key, items[i].Key, StringComparison.Ordinal))
                {
                    sameKeys = false;
                    break;
                }
            }

            if (sameKeys)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    PreflopRiverProjections[i].UpdateModel(items[i]);
                }
                return;
            }
        }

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

        if (MatrixController.IsDragPainting)
        {
            // Keep UI typing & range text synced in real time while applying blockers on next full Analyze
            _rangeText = newRangeText;
            if (!IsExactHandMode)
            {
                _savedRangeBackup = newRangeText;
            }
            OnPropertyChanged(nameof(RangeText));
            return;
        }

        _suppressSliderSyncOnNextDisplay = MatrixController.IsApplyingSliderInterval;
        _suppressMatrixSync = false;
        RangeText = newRangeText;
        _suppressSliderSyncOnNextDisplay = false;
    }

    private void DisplaySingleCategoryOverlay(PostflopCategoryViewModel match)
    {
        if (match.Model.MatchingCombos.Count == 0)
        {
            MatrixController.DisplayFilteredOverlay(HandRange.Empty, $"Aperçu : {match.Label} · 0 combo");
            return;
        }

        var subset = HandRange.FromCombos(match.Model.MatchingCombos.Select(c =>
        {
            double w = _filteredRange.GetWeight(c);
            return new WeightedCombo(c, w > 0 ? w : 1.0);
        }));

        MatrixController.DisplayFilteredOverlay(subset, $"Aperçu : {match.Label} · {match.PercentageText}");
    }

    private void UpdateMatrixDisplay()
    {
        var snap = _streetSnapshots[SelectedFilterStreet];

        if (!IsEmptyBoardMode && !string.IsNullOrEmpty(_isolatedCategoryKey) && snap is not null)
        {
            var cat = snap.MadeHands.Concat(snap.Draws)
                .FirstOrDefault(c => string.Equals(c.Key, _isolatedCategoryKey, StringComparison.Ordinal));
            if (cat is not null)
            {
                var catSet = new HashSet<short>(cat.MatchingCombos.Select(c => c.Id));
                var isolatedCombos = snap.InputRange.Combos.Where(wc => catSet.Contains(wc.Combo.Id));
                var isolatedRange = HandRange.FromCombos(isolatedCombos);
                var map = snap.FilterResult?.ComboToFilterIndex ?? new Dictionary<short, int>();
                MatrixController.DisplayFilterColors(
                    isolatedRange,
                    _baseParsedRange,
                    _rangeText,
                    map,
                    FilterPalette,
                    $"Isolé : {cat.Label} · {isolatedRange.Count:N0} c.",
                    allowFilterPainting: HasActiveColorFilter,
                    isolatedBaseColor: Color.FromRgb(0xD9, 0x46, 0xEF));
                if (MatrixController.IsComboPopoverOpen)
                {
                    MatrixController.RefreshComboPopoverStates();
                }
                return;
            }
        }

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
                $"Matrice Filtre · {stLabel} — {ActiveColorFilter?.DisplayLabel}",
                allowFilterPainting: true);
            if (MatrixController.IsComboPopoverOpen)
            {
                MatrixController.RefreshComboPopoverStates();
            }
            return;
        }

        if (!_suppressMatrixSync)
        {
            string title = IsExactHandMode && _exactCards.Length == 2
                ? $"Main exacte · {_exactCards[0]}{_exactCards[1]}"
                : (IsTextureMode && _activeTexturePreset is not null
                    ? $"Matrice 13×13 · Texture {_activeTexturePreset.Name}"
                    : "Matrice 13×13");

            bool syncSlider = !_suppressSliderSyncOnNextDisplay &&
                              !MatrixController.IsApplyingSliderInterval &&
                              !string.Equals(_lastSyncedRangeText, _rangeText, StringComparison.Ordinal);
            _lastSyncedRangeText = _rangeText;
            MatrixController.DisplayEditableRange(_filteredRange, _rangeText, title, recordHistory: false, syncSlider: syncSlider);
        }

        if (MatrixController.IsComboPopoverOpen)
        {
            MatrixController.RefreshComboPopoverStates();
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

    // =========================================================================
    // EV & POT ODDS CALCULATOR + "POT & MISES" BAR
    // =========================================================================

    public bool IsEvCalculatorOpen
    {
        get => _isEvCalculatorOpen;
        set
        {
            if (SetProperty(ref _isEvCalculatorOpen, value))
            {
                OnPropertyChanged(nameof(IsPieChartVisible));
                OnPropertyChanged(nameof(EvCalculatorToggleLabel));
                OnPropertyChanged(nameof(RightBottomCardTitle));
                if (value)
                {
                    ScheduleEvEquityAndSummaryUpdate();
                }
            }
        }
    }

    public bool IsPieChartVisible => !IsEvCalculatorOpen;
    public string EvCalculatorToggleLabel => IsEvCalculatorOpen ? "Graphe" : "Calcul des cotes";
    public string RightBottomCardTitle => IsEvCalculatorOpen ? "Calculateur d'EV & Cotes" : "Répartition";

    public string FlopPotBbText
    {
        get => _flopPotBbText;
        set
        {
            if (SetProperty(ref _flopPotBbText, value))
            {
                RefreshCascadeAndActiveBetInput();
                RecomputeEvSummaryFromCachedEquity();
                RefreshReactionChain(1);
            }
        }
    }

    public string HeroInitialStackBbText
    {
        get => _heroInitialStackBbText;
        set
        {
            if (SetProperty(ref _heroInitialStackBbText, value))
            {
                RefreshCascadeAndActiveBetInput();
                RecomputeEvSummaryFromCachedEquity();
                RefreshReactionChain(1);
            }
        }
    }

    public string VillainInitialStackBbText
    {
        get => _villainInitialStackBbText;
        set
        {
            if (SetProperty(ref _villainInitialStackBbText, value))
            {
                RefreshCascadeAndActiveBetInput();
                RecomputeEvSummaryFromCachedEquity();
                RefreshReactionChain(1);
            }
        }
    }

    public string FlopBetBbText
    {
        get => _flopBetBbText;
        set
        {
            if (SetProperty(ref _flopBetBbText, value))
            {
                RefreshCascadeAndActiveBetInput();
                RecomputeEvSummaryFromCachedEquity();
                RefreshReactionChain(1);
            }
        }
    }

    public string TurnBetBbText
    {
        get => _turnBetBbText;
        set
        {
            if (SetProperty(ref _turnBetBbText, value))
            {
                RefreshCascadeAndActiveBetInput();
                RecomputeEvSummaryFromCachedEquity();
                RefreshReactionChain(2);
            }
        }
    }

    public string RiverBetBbText
    {
        get => _riverBetBbText;
        set
        {
            if (SetProperty(ref _riverBetBbText, value))
            {
                RefreshCascadeAndActiveBetInput();
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public double SmallBlindChips => ParseBbInput(_smallBlindChipsText, 5.0);
    public double BigBlindChips => Math.Max(0.01, ParseBbInput(_bigBlindChipsText, 10.0));
    public string PotStackUnitLabel => _potStackUsesChips ? "j." : "bb";
    public bool PotStackUsesChips => _potStackUsesChips;

    public string SmallBlindChipsText
    {
        get => _smallBlindChipsText;
        set
        {
            if (SetProperty(ref _smallBlindChipsText, value))
            {
                OnPropertyChanged(nameof(SmallBlindChips));
            }
        }
    }

    public string BigBlindChipsText
    {
        get => _bigBlindChipsText;
        set
        {
            if (SetProperty(ref _bigBlindChipsText, value))
            {
                OnPropertyChanged(nameof(BigBlindChips));
                RefreshCascadeAndActiveBetInput();
                foreach (var row in VillainGroupRows)
                {
                    row.NotifyBlindChanged();
                }
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    private void TogglePotStackUnit()
    {
        double bbChips = BigBlindChips;
        bool nextChips = !_potStackUsesChips;

        string ConvertField(string txt, double fallbackBb)
        {
            double val = ParseBbInput(txt, _potStackUsesChips ? fallbackBb * bbChips : fallbackBb);
            double converted = nextChips ? val * bbChips : val / bbChips;
            return converted <= 0.0 ? "0" : Math.Round(converted, 2).ToString("0.##", CultureInfo.InvariantCulture);
        }

        _syncingStreetBet = true;
        _flopPotBbText = ConvertField(_flopPotBbText, 5.0);
        _heroInitialStackBbText = ConvertField(_heroInitialStackBbText, 100.0);
        _villainInitialStackBbText = ConvertField(_villainInitialStackBbText, 100.0);
        _flopBetBbText = ConvertField(_flopBetBbText, 0.0);
        _turnBetBbText = ConvertField(_turnBetBbText, 0.0);
        _riverBetBbText = ConvertField(_riverBetBbText, 0.0);
        _potStackUsesChips = nextChips;

        OnPropertyChanged(nameof(PotStackUsesChips));
        OnPropertyChanged(nameof(PotStackUnitLabel));
        OnPropertyChanged(nameof(FlopPotBbText));
        OnPropertyChanged(nameof(HeroInitialStackBbText));
        OnPropertyChanged(nameof(VillainInitialStackBbText));
        OnPropertyChanged(nameof(FlopBetBbText));
        OnPropertyChanged(nameof(TurnBetBbText));
        OnPropertyChanged(nameof(RiverBetBbText));
        _syncingStreetBet = false;

        RefreshCascadeAndActiveBetInput();
        RecomputeEvSummaryFromCachedEquity();
    }

    private double InputFieldToBb(string text, double fallbackBb)
    {
        double raw = ParseBbInput(text, _potStackUsesChips ? fallbackBb * BigBlindChips : fallbackBb);
        return _potStackUsesChips ? EvCalculator.ChipsToBb(raw, BigBlindChips) : raw;
    }

    public MultiStreetPotCascade CurrentCascade => EvCalculator.ComputeMultiStreetStates(
        InputFieldToBb(FlopPotBbText, 5.0),
        InputFieldToBb(HeroInitialStackBbText, 100.0),
        InputFieldToBb(VillainInitialStackBbText, 100.0),
        InputFieldToBb(FlopBetBbText, 0.0),
        InputFieldToBb(TurnBetBbText, 0.0),
        InputFieldToBb(RiverBetBbText, 0.0));

    public StreetPotSnapshot GetActiveStreetState()
    {
        var c = CurrentCascade;
        return SelectedFilterStreet switch
        {
            1 => c.Turn,
            2 => c.River,
            _ => c.Flop
        };
    }

    public string ActiveStreetName => SelectedFilterStreet switch
    {
        1 => "Turn",
        2 => "River",
        _ => "Flop"
    };

    private string FormatPotChipPairBb(double bb) =>
        $"{bb:0.##} bb · {EvCalculator.BbToChips(bb, BigBlindChips):0.##} j.";

    public string FlopPotDisplay => FormatPotChipPairBb(CurrentCascade.Flop.PotBb);
    public string FlopEffStackDisplay => FormatPotChipPairBb(CurrentCascade.Flop.EffectiveStackBb);
    public string TurnPotDisplay => FormatPotChipPairBb(CurrentCascade.Turn.PotBb);
    public string TurnHeroStackDisplay => FormatPotChipPairBb(CurrentCascade.Turn.HeroStackBb);
    public string TurnVillainStackDisplay => FormatPotChipPairBb(CurrentCascade.Turn.VillainStackBb);
    public string TurnEffStackDisplay => FormatPotChipPairBb(CurrentCascade.Turn.EffectiveStackBb);
    public string RiverPotDisplay => FormatPotChipPairBb(CurrentCascade.River.PotBb);
    public string RiverHeroStackDisplay => FormatPotChipPairBb(CurrentCascade.River.HeroStackBb);
    public string RiverVillainStackDisplay => FormatPotChipPairBb(CurrentCascade.River.VillainStackBb);
    public string RiverEffStackDisplay => FormatPotChipPairBb(CurrentCascade.River.EffectiveStackBb);

    public string BetUnitLabel => _activeBetUnit switch
    {
        VillainThresholdUnit.PercentPot => "% Pot",
        VillainThresholdUnit.Chips => "j.",
        _ => "bb"
    };

    public string ComparisonUnitLabel => _comparisonUnit switch
    {
        VillainThresholdUnit.PercentPot => "% Pot",
        VillainThresholdUnit.Chips => "j.",
        _ => "bb"
    };

    public string ActiveBetEquivalenceText
    {
        get
        {
            var st = GetActiveStreetState();
            double betBb = st.CommittedBetBb;
            double pct = st.PotBb > 0.0 ? betBb / st.PotBb * 100.0 : 0.0;
            double chips = EvCalculator.BbToChips(betBb, BigBlindChips);
            return $"{pct:0.#} % · {betBb:0.##} bb · {chips:0.##} j.";
        }
    }

    public string ActiveBetInputText
    {
        get => _activeBetInputText;
        set
        {
            if (SetProperty(ref _activeBetInputText, value) && !_syncingStreetBet)
            {
                double parsed = ParseBbInput(value, 0.0);
                double pot = GetActiveStreetState().PotBb;
                double betBb = _activeBetUnit switch
                {
                    VillainThresholdUnit.PercentPot => pot * (parsed / 100.0),
                    VillainThresholdUnit.Chips => EvCalculator.ChipsToBb(parsed, BigBlindChips),
                    _ => parsed
                };

                _syncingStreetBet = true;
                SetActiveStreetBetBb(betBb);
                _syncingStreetBet = false;
                RefreshCascadeOutputs();
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    private void SetActiveStreetBetBb(double betBb)
    {
        double valInStreetUnit = _potStackUsesChips
            ? EvCalculator.BbToChips(Math.Max(0.0, betBb), BigBlindChips)
            : Math.Max(0.0, betBb);
        string txt = valInStreetUnit.ToString("0.##", CultureInfo.InvariantCulture);
        switch (SelectedFilterStreet)
        {
            case 1:
                _turnBetBbText = txt;
                OnPropertyChanged(nameof(TurnBetBbText));
                break;
            case 2:
                _riverBetBbText = txt;
                OnPropertyChanged(nameof(RiverBetBbText));
                break;
            default:
                _flopBetBbText = txt;
                OnPropertyChanged(nameof(FlopBetBbText));
                break;
        }
        _betBbText = Math.Max(0.0, betBb).ToString("0.##", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(BetBbText));
    }

    private void RefreshCascadeAndActiveBetInput()
    {
        RefreshCascadeOutputs();
        if (_syncingStreetBet) return;

        var active = GetActiveStreetState();
        _potBbText = active.PotBb.ToString("0.##", CultureInfo.InvariantCulture);
        _effectiveStackBbText = active.EffectiveStackBb.ToString("0.##", CultureInfo.InvariantCulture);
        _betBbText = active.CommittedBetBb.ToString("0.##", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(PotBbText));
        OnPropertyChanged(nameof(EffectiveStackBbText));
        OnPropertyChanged(nameof(BetBbText));

        _syncingStreetBet = true;
        double displayed = _activeBetUnit switch
        {
            VillainThresholdUnit.PercentPot => active.PotBb > 0.0 ? active.CommittedBetBb / active.PotBb * 100.0 : 0.0,
            VillainThresholdUnit.Chips => EvCalculator.BbToChips(active.CommittedBetBb, BigBlindChips),
            _ => active.CommittedBetBb
        };
        _activeBetInputText = displayed.ToString("0.##", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(ActiveBetInputText));
        _syncingStreetBet = false;
    }

    private void RefreshCascadeOutputs()
    {
        OnPropertyChanged(nameof(ActiveStreetName));
        OnPropertyChanged(nameof(ActiveBetEquivalenceText));
        OnPropertyChanged(nameof(FlopPotDisplay));
        OnPropertyChanged(nameof(FlopEffStackDisplay));
        OnPropertyChanged(nameof(TurnPotDisplay));
        OnPropertyChanged(nameof(TurnHeroStackDisplay));
        OnPropertyChanged(nameof(TurnVillainStackDisplay));
        OnPropertyChanged(nameof(TurnEffStackDisplay));
        OnPropertyChanged(nameof(RiverPotDisplay));
        OnPropertyChanged(nameof(RiverHeroStackDisplay));
        OnPropertyChanged(nameof(RiverVillainStackDisplay));
        OnPropertyChanged(nameof(RiverEffStackDisplay));
    }

    private void ToggleBetUnit()
    {
        _activeBetUnit = _activeBetUnit switch
        {
            VillainThresholdUnit.PercentPot => VillainThresholdUnit.BigBlinds,
            VillainThresholdUnit.BigBlinds => VillainThresholdUnit.Chips,
            _ => VillainThresholdUnit.PercentPot
        };
        OnPropertyChanged(nameof(BetUnitLabel));
        RefreshCascadeAndActiveBetInput();
    }

    private void ToggleComparisonUnit()
    {
        double activePot = Math.Max(0.01, GetActiveStreetState().PotBb);
        double curCustom = ParseBbInput(_customComparisonSizingText, 50.0);
        var nextUnit = _comparisonUnit switch
        {
            VillainThresholdUnit.PercentPot => VillainThresholdUnit.BigBlinds,
            VillainThresholdUnit.BigBlinds => VillainThresholdUnit.Chips,
            _ => VillainThresholdUnit.PercentPot
        };
        double convertedCustom = EvCalculator.ConvertThresholdValue(curCustom, _comparisonUnit, nextUnit, activePot, BigBlindChips);

        _comparisonUnit = nextUnit;
        _customComparisonSizingText = convertedCustom <= 0.0
            ? "0"
            : Math.Round(convertedCustom, 2).ToString("0.##", CultureInfo.InvariantCulture);

        OnPropertyChanged(nameof(ComparisonUnitLabel));
        OnPropertyChanged(nameof(CustomComparisonUnitSuffix));
        OnPropertyChanged(nameof(CustomComparisonSizingText));
        RecomputeEvSummaryFromCachedEquity();
    }

    private void ApplyOptimalSizing()
    {
        _syncingStreetBet = true;
        SetActiveStreetBetBb(_optimalBetBb);
        _syncingStreetBet = false;
        RefreshCascadeAndActiveBetInput();
        RecomputeEvSummaryFromCachedEquity();
    }

    public string PotBbText
    {
        get => _potBbText;
        set
        {
            if (SetProperty(ref _potBbText, value))
            {
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public string EffectiveStackBbText
    {
        get => _effectiveStackBbText;
        set
        {
            if (SetProperty(ref _effectiveStackBbText, value))
            {
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public string BetBbText
    {
        get => _betBbText;
        set
        {
            if (SetProperty(ref _betBbText, value))
            {
                double val = ParseBbInput(value, 0.0);
                if (!_syncingStreetBet)
                {
                    _syncingStreetBet = true;
                    SetActiveStreetBetBb(val);
                    _syncingStreetBet = false;
                    RefreshCascadeAndActiveBetInput();
                }
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public double EqrPercent
    {
        get => _eqrPercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 0), 50.0, 150.0);
            if (SetProperty(ref _eqrPercent, clamped))
            {
                OnPropertyChanged(nameof(EqrPercentText));
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public string EqrPercentText => $"{EqrPercent:0} %";

    public bool EvHeroUsesExactCards { get => _evHeroUsesExactCards; private set => SetProperty(ref _evHeroUsesExactCards, value); }
    public bool EvHasActiveVillainFilters { get => _evHasActiveVillainFilters; private set => SetProperty(ref _evHasActiveVillainFilters, value); }
    public string EvHeroSummaryText { get => _evHeroSummaryText; private set => SetProperty(ref _evHeroSummaryText, value); }
    public string EvFoldPercentText { get => _evFoldPercentText; private set => SetProperty(ref _evFoldPercentText, value); }
    public string EvCallPercentText { get => _evCallPercentText; private set => SetProperty(ref _evCallPercentText, value); }
    public string EvRawEquityText { get => _evRawEquityText; private set => SetProperty(ref _evRawEquityText, value); }
    public string EvRealizedEquityText { get => _evRealizedEquityText; private set => SetProperty(ref _evRealizedEquityText, value); }
    public string EvRequiredEquityText { get => _evRequiredEquityText; private set => SetProperty(ref _evRequiredEquityText, value); }
    public string EvCallValueText { get => _evCallValueText; private set => SetProperty(ref _evCallValueText, value); }
    public string EvBetValueText { get => _evBetValueText; private set => SetProperty(ref _evBetValueText, value); }
    public string EvPaidByBetterText { get => _evPaidByBetterText; private set => SetProperty(ref _evPaidByBetterText, value); }
    public string OptimalSizingSummaryText { get => _optimalSizingSummaryText; private set => SetProperty(ref _optimalSizingSummaryText, value); }
    public string EvCallVerdictText { get => _evCallVerdictText; private set => SetProperty(ref _evCallVerdictText, value); }
    public bool IsCallProfitable { get => _isCallProfitable; private set => SetProperty(ref _isCallProfitable, value); }
    public bool IsBetProfitable { get => _isBetProfitable; private set => SetProperty(ref _isBetProfitable, value); }
    public bool HasValueCutWarning { get => _hasValueCutWarning; private set => SetProperty(ref _hasValueCutWarning, value); }
    public string ValueCutWarningText { get => _valueCutWarningText; private set => SetProperty(ref _valueCutWarningText, value); }
    public string BestLineRecommendationText { get => _bestLineRecommendationText; private set => SetProperty(ref _bestLineRecommendationText, value); }

    public bool IsPresetStandard => string.Equals(_activeVillainReadPreset, "Standard", StringComparison.Ordinal);
    public bool IsPresetTight => string.Equals(_activeVillainReadPreset, "Tight", StringComparison.Ordinal);
    public bool IsPresetStation => string.Equals(_activeVillainReadPreset, "CallingStation", StringComparison.Ordinal);

    public string CustomComparisonUnitSuffix => ComparisonUnitLabel;
    public string CustomComparisonFoldText { get => _customComparisonFoldText; private set => SetProperty(ref _customComparisonFoldText, value); }
    public string CustomComparisonCallText { get => _customComparisonCallText; private set => SetProperty(ref _customComparisonCallText, value); }
    public string CustomComparisonEqVsCallText { get => _customComparisonEqVsCallText; private set => SetProperty(ref _customComparisonEqVsCallText, value); }
    public string CustomComparisonPaidBetterText { get => _customComparisonPaidBetterText; private set => SetProperty(ref _customComparisonPaidBetterText, value); }
    public string CustomComparisonEvText { get => _customComparisonEvText; private set => SetProperty(ref _customComparisonEvText, value); }
    public bool CustomComparisonIsBestLine { get => _customComparisonIsBestLine; private set => SetProperty(ref _customComparisonIsBestLine, value); }

    public string CustomComparisonSizingText
    {
        get => _customComparisonSizingText;
        set
        {
            if (SetProperty(ref _customComparisonSizingText, value))
            {
                UpdateCustomComparisonLine();
            }
        }
    }

    public IReadOnlyList<Card> EvHeroCards => _evHeroCards;

    public void SetEvHeroHand(IReadOnlyList<Card> cards)
    {
        var two = cards.Take(2).ToArray();
        MyCardsText = string.Join(" ", two.Select(c => c.ToString()));
    }

    private void ClearEvHeroHand()
    {
        MyCardsText = string.Empty;
    }

    private void ApplyQuickSizing(string? pctText)
    {
        if (!double.TryParse(pctText, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
        {
            return;
        }

        var active = GetActiveStreetState();
        double bet = active.PotBb * (pct / 100.0);
        if (active.EffectiveStackBb > 0.0)
        {
            bet = Math.Min(bet, active.EffectiveStackBb);
        }

        _syncingStreetBet = true;
        SetActiveStreetBetBb(bet);
        _syncingStreetBet = false;
        RefreshCascadeAndActiveBetInput();
        RecomputeEvSummaryFromCachedEquity();
    }

    public bool IsHeroFirstToAct => _heroPositionMode == HeroPositionMode.FirstToAct;
    public bool IsAfterVillain => _heroPositionMode == HeroPositionMode.AfterVillain;
    // Hero first to act means villain acts last, i.e. villain is in position.
    private bool VillainInPosition => _heroPositionMode == HeroPositionMode.FirstToAct;

    public bool HasRaiseActionInTable
    {
        get => _hasRaiseActionInTable;
        private set => SetProperty(ref _hasRaiseActionInTable, value);
    }

    public string EvRaiseResponseSummaryText
    {
        get => _evRaiseResponseSummaryText;
        private set => SetProperty(ref _evRaiseResponseSummaryText, value);
    }

    public string FacingVillainSummaryText
    {
        get => _facingVillainSummaryText;
        private set => SetProperty(ref _facingVillainSummaryText, value);
    }

    public string VillainRaiseMultiplierText
    {
        get => _villainRaiseMultiplierText;
        set
        {
            if (SetProperty(ref _villainRaiseMultiplierText, value))
            {
                RecomputeEvSummaryFromCachedEquity();
            }
        }
    }

    public string EvHeroLeftMetricTitle => IsHeroFirstToAct ? "% FOLD / % CALL" : "% CHECK / % BET VILAIN";
    public string EvBetRightMetricTitle => IsHeroFirstToAct ? "EV BET · SEMI-BLUFF" : "MEILLEURE DÉCISION";
    public string ComparisonSectionTitle => IsHeroFirstToAct ? "Comparaison des sizings" : "Décisions face à Vilain";

    private void SetHeroPosition(string? modeParam)
    {
        var next = Enum.TryParse<HeroPositionMode>(modeParam, out var parsed)
            ? parsed
            : HeroPositionMode.FirstToAct;
        if (_heroPositionMode == next) return;
        _heroPositionMode = next;
        RefreshReactionChain(1);
        OnPropertyChanged(nameof(IsHeroFirstToAct));
        OnPropertyChanged(nameof(IsAfterVillain));
        OnPropertyChanged(nameof(EvHeroLeftMetricTitle));
        OnPropertyChanged(nameof(EvBetRightMetricTitle));
        OnPropertyChanged(nameof(ComparisonSectionTitle));
        foreach (var r in VillainGroupRows)
        {
            r.SetPositionMode(IsAfterVillain);
        }
        RecomputeEvSummaryFromCachedEquity();
    }

    private void RebuildAvailableVillainProfiles()
    {
        Brush[] palette =
        [
            CreateFrozenBrush(0x25, 0x63, 0xEB), // Standard: Blue
            CreateFrozenBrush(0xDC, 0x26, 0x26), // Tight: Red
            CreateFrozenBrush(0x05, 0x96, 0x69), // Station: Green
            CreateFrozenBrush(0x7C, 0x3A, 0xED), // Custom1: Purple
            CreateFrozenBrush(0x08, 0x91, 0xB2)  // Custom2: Cyan
        ];

        AvailableVillainProfiles.Clear();
        int idx = 0;
        foreach (var profile in _villainProfiles)
        {
            if (!profile.IsEnabled)
            {
                idx++;
                continue;
            }

            var chip = new VillainProfilePresetChipViewModel(
                profile.Id,
                profile.Name,
                palette[idx % palette.Length],
                string.Equals(profile.Id, _activeVillainReadPreset, StringComparison.OrdinalIgnoreCase),
                () => ApplyVillainReadPreset(profile.Id));
            AvailableVillainProfiles.Add(chip);
            idx++;
        }

        if (!AvailableVillainProfiles.Any(c => c.IsActive) && AvailableVillainProfiles.Count > 0)
        {
            _activeVillainReadPreset = AvailableVillainProfiles[0].Id;
            AvailableVillainProfiles[0].IsActive = true;
        }
    }

    private void ApplyVillainReadPreset(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset)) return;

        var profile = _villainProfiles.FirstOrDefault(p =>
            string.Equals(p.Id, preset, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name, preset, StringComparison.OrdinalIgnoreCase));
        if (profile is null) return;

        bool profileChanged = !string.Equals(_activeVillainReadPreset, profile.Id, StringComparison.OrdinalIgnoreCase);
        _activeVillainReadPreset = profile.Id;
        if (profileChanged) RefreshReactionChain(1);
        foreach (var chip in AvailableVillainProfiles)
        {
            chip.IsActive = string.Equals(chip.Id, profile.Id, StringComparison.OrdinalIgnoreCase);
        }
        OnPropertyChanged(nameof(IsPresetStandard));
        OnPropertyChanged(nameof(IsPresetTight));
        OnPropertyChanged(nameof(IsPresetStation));

        foreach (var row in VillainGroupRows)
        {
            var response = VillainProfileModel.GetResponse(profile, row.Bucket, row.IsUnassignedGroup, VillainInPosition);
            row.ApplyPresetThreshold(VillainActionReaction.AutoThreshold, response.FoldThresholdPctPot, VillainThresholdUnit.PercentPot, response.RaiseFraction);
            _groupDecisionOverrides[row.GroupId] = new VillainRowSavedState(
                VillainActionReaction.AutoThreshold,
                response.FoldThresholdPctPot,
                VillainThresholdUnit.PercentPot,
                row.VillainBetsFirst,
                row.VillainBetValue,
                row.VillainBetUnit,
                response.RaiseFraction);
        }

        RecomputeEvSummaryFromCachedEquity();
    }

    private void OnVillainRowDecisionChanged(VillainGroupDecisionRowViewModel row)
    {
        _groupDecisionOverrides[row.GroupId] = new VillainRowSavedState(
            row.ManualReaction,
            row.ThresholdValue,
            row.ThresholdUnit,
            row.VillainBetsFirst,
            row.VillainBetValue,
            row.VillainBetUnit,
            row.RaiseFrequency);
        RecomputeEvSummaryFromCachedEquity();
    }

    private void RebuildVillainGroupRows(StreetPipelineSnapshot? snap, Card[] boardCards)
    {
        VillainGroupRows.Clear();
        if (snap is null || snap.InputRange.IsEmpty)
        {
            return;
        }

        var allCats = snap.MadeHands.Concat(snap.Draws).ToList();
        double totalWeight = snap.InputRange.TotalWeight;
        var filterResult = snap.FilterResult;

        if (filterResult is { HasActiveFilters: true })
        {
            for (int f = 0; f < 5; f++)
            {
                var mem = _streetFilters[SelectedFilterStreet][f];
                var eval = filterResult.Filters[f];
                if (!mem.HasAny && eval.AssignedComboCount == 0)
                {
                    continue;
                }

                var bucket = HandStrengthClassifier.InferDominantBucket(eval.AssignedRange, allCats, mem.SelectedCategories, boardCards);
                double rowWeight = eval.AssignedWeight > 0.0 ? eval.AssignedWeight : ColorFilters[f].WeightedCombos;
                double freqPct = totalWeight > 0.0 ? PercentageFormatter.ClampPercent(rowWeight / totalWeight * 100.0) : ColorFilters[f].Percentage;

                AddVillainRow(
                    groupId: $"Filter_{f}",
                    name: ColorFilters[f].DisplayLabel,
                    bucket: bucket,
                    colorBrush: ColorFilters[f].Brush,
                    weight: rowWeight,
                    freqPct: freqPct,
                    comboCount: eval.AssignedComboCount > 0 ? eval.AssignedComboCount : ColorFilters[f].ComboCount,
                    range: eval.AssignedRange,
                    isUnassigned: false);
            }

            if (filterResult.UnassignedRange.TotalWeight > 0.001 || _lastUnassignedPercentage > 0.05)
            {
                double restW = filterResult.UnassignedRange.TotalWeight > 0.0
                    ? filterResult.UnassignedRange.TotalWeight
                    : (_lastUnassignedPercentage / 100.0 * totalWeight);
                double restPct = totalWeight > 0.0 ? PercentageFormatter.ClampPercent(restW / totalWeight * 100.0) : _lastUnassignedPercentage;
                AddVillainRow(
                    groupId: "Unassigned",
                    name: "Reste non filtré",
                    bucket: HandStrengthBucket.Trash,
                    colorBrush: GrayPieBrush,
                    weight: restW,
                    freqPct: restPct,
                    comboCount: filterResult.UnassignedRange.Count,
                    range: filterResult.UnassignedRange,
                    isUnassigned: true);
            }
        }
        else if (snap.MadeHands.Any(m => m.MatchingCombos.Count > 0))
        {
            var bucketMap = HandStrengthClassifier.BuildComboBucketMap(snap.InputRange, allCats, boardCards);
            var perBucketCombos = new List<WeightedCombo>[6];
            for (int i = 0; i < 6; i++) perBucketCombos[i] = [];

            foreach (var wc in snap.InputRange.CombosSpan)
            {
                var b = bucketMap.TryGetValue(wc.Combo.Id, out var val) ? val : HandStrengthBucket.Trash;
                perBucketCombos[(int)b].Add(wc);
            }

            Brush[] bucketBrushes =
            [
                ColorFilters[3].Brush, // Nuts (Violet)
                ColorFilters[0].Brush, // Strong (Blue)
                ColorFilters[1].Brush, // Medium (Green)
                ColorFilters[2].Brush, // Bluff Catch (Amber)
                CreateFrozenBrush(0x08, 0x91, 0xB2), // Draw (Cyan)
                GrayPieBrush           // Trash (Gray)
            ];

            for (int b = 0; b < 6; b++)
            {
                if (perBucketCombos[b].Count == 0) continue;
                var bucket = (HandStrengthBucket)b;
                var r = HandRange.FromCombos(perBucketCombos[b]);
                double pct = totalWeight > 0.0 ? PercentageFormatter.ClampPercent(r.TotalWeight / totalWeight * 100.0) : 0.0;
                AddVillainRow(
                    groupId: $"Bucket_{bucket}",
                    name: HandStrengthClassifier.GetBucketLabel(bucket),
                    bucket: bucket,
                    colorBrush: bucketBrushes[b],
                    weight: r.TotalWeight,
                    freqPct: pct,
                    comboCount: r.Count,
                    range: r,
                    isUnassigned: bucket == HandStrengthBucket.Trash);
            }
        }
        else
        {
            AddVillainRow(
                groupId: "FullRange",
                name: "Range active complète",
                bucket: HandStrengthBucket.MediumHand,
                colorBrush: ColorFilters[0].Brush,
                weight: totalWeight,
                freqPct: 100.0,
                comboCount: snap.InputRange.Count,
                range: snap.InputRange,
                isUnassigned: false);
        }
    }

    private void AddVillainRow(
        string groupId,
        string name,
        HandStrengthBucket bucket,
        Brush colorBrush,
        double weight,
        double freqPct,
        int comboCount,
        HandRange range,
        bool isUnassigned)
    {
        var activeProfile = _villainProfiles.FirstOrDefault(p =>
            string.Equals(p.Id, _activeVillainReadPreset, StringComparison.OrdinalIgnoreCase));
        var response = activeProfile is not null
            ? VillainProfileModel.GetResponse(activeProfile, bucket, isUnassigned, VillainInPosition)
            : new VillainBucketResponse(isUnassigned ? 20.0 : HandStrengthClassifier.GetDefaultFoldThresholdPercentPot(bucket), 0.0);
        bool defaultVillainBetsFirst = bucket is HandStrengthBucket.Nuts or HandStrengthBucket.StrongHand or HandStrengthBucket.Draw;

        var saved = _groupDecisionOverrides.TryGetValue(groupId, out var existing)
            ? existing
            : new VillainRowSavedState(
                VillainActionReaction.AutoThreshold,
                response.FoldThresholdPctPot,
                VillainThresholdUnit.PercentPot,
                defaultVillainBetsFirst,
                50.0,
                VillainThresholdUnit.PercentPot,
                response.RaiseFraction);

        double cachedEq = _groupRawEquities.TryGetValue(groupId, out double eq) ? eq : 50.0;
        double cachedPaidBetter = _groupPaidByBetterShares.TryGetValue(groupId, out double pbb) ? pbb : 0.0;
        var row = new VillainGroupDecisionRowViewModel(
            groupId,
            name,
            bucket,
            colorBrush,
            weight,
            freqPct,
            comboCount,
            range,
            isUnassigned,
            saved.Reaction,
            saved.Threshold,
            saved.Unit,
            saved.VillainBetsFirst,
            saved.VillainBetValue,
            saved.VillainBetUnit,
            IsAfterVillain,
            cachedEq,
            cachedPaidBetter,
            () => GetActiveStreetState().PotBb,
            () => BigBlindChips,
            OnVillainRowDecisionChanged,
            saved.RaiseFrequency);
        VillainGroupRows.Add(row);
    }

    private void ScheduleActiveRangeEquityUpdate()
    {
        var snap = _streetSnapshots[SelectedFilterStreet];
        HandRange activeRange = snap?.InputRange ?? _filteredRange;
        var boardCards = ParseBoardSafe();
        var deadCards = ParseDeadSafe();

        _activeRangeEqCts?.Cancel();
        _activeRangeEqCts?.Dispose();
        _activeRangeEqCts = new CancellationTokenSource();
        var token = _activeRangeEqCts.Token;

        if (activeRange.IsEmpty || CardMask.FromCards(boardCards).Overlaps(CardMask.FromCards(deadCards)))
        {
            HasActiveRangeEquity = false;
            ActiveRangeEquityText = "—";
            ActiveRangeWinTieText = "Win — · Tie —";
            ActiveRangeEquityHeaderText = "Équité de la range active";
            return;
        }

        bool hasExactHero = deadCards.Length == 2;
        HandRange oppRange = hasExactHero
            ? HandRange.FromCombos([new WeightedCombo(new Combo(deadCards[0], deadCards[1]), 1.0)])
            : HandRange.All.ApplyCardRemoval(CardMask.FromCards(boardCards) | CardMask.FromCards(deadCards));
        Card[] calcDead = hasExactHero ? [] : deadCards;

        string stLabel = boardCards.Length < 3
            ? "Préflop / Flop"
            : (SelectedFilterStreet switch { 0 => "Flop", 1 => "Turn", _ => "River" });
        ActiveRangeEquityHeaderText = hasExactHero
            ? $"Équité {stLabel} vs Mes cartes ({deadCards[0]}{deadCards[1]})"
            : $"Équité {stLabel} vs Random · bloqueurs inclus";

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(35, token);
                var opts = new EquityOptions
                {
                    ExactRunoutThreshold = 150_000,
                    MonteCarloSamples = boardCards.Length < 3 && activeRange.Count > 30 ? 25_000 : 60_000,
                    UseParallel = true
                };

                var res = EquityCalculator.Calculate([activeRange, oppRange], boardCards, calcDead, opts, token);
                var p0 = res.Players[0];
                string eqStr = PercentageFormatter.Format(PercentageFormatter.ClampPercent(p0.Equity * 100.0));
                string winStr = PercentageFormatter.Format(PercentageFormatter.ClampPercent(p0.WinRate * 100.0));
                string tieStr = PercentageFormatter.Format(PercentageFormatter.ClampPercent(p0.TieRate * 100.0));

                if (token.IsCancellationRequested) return;
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (token.IsCancellationRequested) return;
                    HasActiveRangeEquity = true;
                    ActiveRangeEquityText = eqStr;
                    ActiveRangeWinTieText = $"Win {winStr} · Tie {tieStr}";
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
        }, token);
    }

    private void ScheduleEvEquityAndSummaryUpdate()
    {
        var snap = _streetSnapshots[SelectedFilterStreet];
        var filterResult = snap?.FilterResult;
        var boardCards = ParseBoardSafe();
        var deadCards = ParseDeadSafe();

        bool hasFilters = filterResult is { HasActiveFilters: true };
        EvHasActiveVillainFilters = hasFilters;

        RebuildVillainGroupRows(snap, boardCards);

        HandRange heroRange = _evHeroCards.Length == 2
            ? HandRange.FromCombos([new WeightedCombo(new Combo(_evHeroCards[0], _evHeroCards[1]), 1.0)])
            : _filteredRange;

        int totalVillainCombos = VillainGroupRows.Sum(r => r.ComboCount);
        EvHeroSummaryText = _evHeroCards.Length == 2
            ? $"Hero : {_evHeroCards[0]} {_evHeroCards[1]} · vs {totalVillainCombos:N0} c."
            : $"Hero : Range/Main active · vs {totalVillainCombos:N0} c.";

        RecomputeEvSummaryFromCachedEquity();

        _evCalcCts?.Cancel();
        _evCalcCts?.Dispose();
        _evCalcCts = new CancellationTokenSource();
        var token = _evCalcCts.Token;

        if (heroRange.IsEmpty || VillainGroupRows.Count == 0 || CardMask.FromCards(boardCards).Overlaps(CardMask.FromCards(deadCards)))
        {
            return;
        }

        var rowWork = VillainGroupRows
            .Select(r => (r.GroupId, r.GroupRange))
            .Where(x => !x.GroupRange.IsEmpty)
            .ToList();

        if (rowWork.Count == 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(35, token);
                var computed = new Dictionary<string, (double Eq, double PaidBetter)>(StringComparer.Ordinal);
                var opts = new EquityOptions
                {
                    ExactRunoutThreshold = 1_000_000,
                    MonteCarloSamples = 100_000,
                    UseParallel = true
                };

                Card[] calcDead = deadCards.Length == 2 ? [] : deadCards;

                foreach (var (groupId, groupRange) in rowWork)
                {
                    token.ThrowIfCancellationRequested();
                    double paidShare = EvCalculator.ComputePaidByBetterShare(heroRange, groupRange, boardCards);

                    if (heroRange.Count == 1 && groupRange.Count == 1 &&
                        heroRange.CombosSpan[0].Combo.Id == groupRange.CombosSpan[0].Combo.Id)
                    {
                        computed[groupId] = (50.0, 0.0);
                        continue;
                    }

                    try
                    {
                        var res = EquityCalculator.Calculate([heroRange, groupRange], boardCards, calcDead, opts, token);
                        double eq = PercentageFormatter.ClampPercent(res.Players[0].Equity * 100.0);
                        computed[groupId] = (eq, paidShare);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        computed[groupId] = (50.0, paidShare);
                    }
                }

                if (token.IsCancellationRequested) return;
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (token.IsCancellationRequested) return;
                    foreach (var row in VillainGroupRows)
                    {
                        if (computed.TryGetValue(row.GroupId, out var stats))
                        {
                            _groupRawEquities[row.GroupId] = stats.Eq;
                            _groupPaidByBetterShares[row.GroupId] = stats.PaidBetter;
                            row.SetHeroRawStats(stats.Eq, stats.PaidBetter);
                        }
                    }

                    RecomputeEvSummaryFromCachedEquity();
                });
            }
            catch (OperationCanceledException)
            {
            }
        }, token);
    }

    private void RecomputeEvSummaryFromCachedEquity()
    {
        var active = GetActiveStreetState();
        double pot = active.PotBb;
        double stack = active.EffectiveStackBb;
        double bet = active.CommittedBetBb;
        double effectiveEqr = IsEqrFeatureVisible ? EqrPercent : 100.0;
        double raiseMult = Math.Max(1.0, ParseBbInput(_villainRaiseMultiplierText, 3.0));

        if (VillainGroupRows.Count == 0)
        {
            _cachedRetainedPercent = 100.0;
            _cachedRawEquityPercent = 50.0;
            HasValueCutWarning = false;
            ValueCutWarningText = string.Empty;
            HasRaiseActionInTable = false;
            EvRaiseResponseSummaryText = string.Empty;
            FacingVillainSummaryText = string.Empty;
            BestLineRecommendationText = string.Empty;
            OptimalSizingSummaryText = string.Empty;
            _optimalBetBb = 0.0;
            _lastFacingVillainBetBb = 0.0;
            _lastComparisonInputs = [];
            _lastComparisonMaxEvBb = double.NegativeInfinity;
            LineComparisons.Clear();

            var fallbackEv = EvCalculator.Compute(pot, stack, bet, 100.0, 50.0, effectiveEqr, 0.0, 0.0, 0.0, raiseMult);
            ApplyEvSummaryOutputs(fallbackEv);
            UpdateCustomComparisonLine();
            return;
        }

        var inputs = new List<VillainGroupEvInput>(VillainGroupRows.Count);
        foreach (var row in VillainGroupRows)
        {
            row.UpdateEffectiveReaction(pot, bet);
            double w = Math.Max(0.0, row.WeightInInput);
            double vBetBb = row.VillainBetUnit switch
            {
                VillainThresholdUnit.PercentPot => pot * (row.VillainBetValue / 100.0),
                VillainThresholdUnit.Chips => EvCalculator.ChipsToBb(row.VillainBetValue, BigBlindChips),
                _ => row.VillainBetValue
            };

            inputs.Add(new VillainGroupEvInput(
                row.GroupName,
                row.Bucket,
                w,
                row.HeroRawEquityPercent,
                row.ManualReaction,
                row.ThresholdValue,
                row.ThresholdUnit,
                row.PaidByBetterShare,
                row.VillainBetsFirst,
                vBetBb,
                BigBlindChips,
                row.EffectiveRaiseFrequency));
        }

        _lastComparisonInputs = inputs;

        if (IsAfterVillain)
        {
            HasRaiseActionInTable = false;
            EvRaiseResponseSummaryText = string.Empty;

            var facing = EvCalculator.AnalyzeFacingVillainAction(pot, stack, effectiveEqr, inputs, out var lines);
            _lastFacingVillainBetBb = facing.AverageVillainBetBb;
            _optimalBetBb = facing.BestReRaiseBb;
            _cachedRetainedPercent = facing.VillainBetFrequencyPercent;
            _cachedRawEquityPercent = facing.HeroRawEquityVsBetPercent;

            EvFoldPercentText = PercentageFormatter.Format(facing.VillainCheckFrequencyPercent);
            EvCallPercentText = PercentageFormatter.Format(facing.VillainBetFrequencyPercent);
            EvRawEquityText = PercentageFormatter.Format(facing.HeroRawEquityVsBetPercent);
            EvRealizedEquityText = PercentageFormatter.Format(facing.HeroRealizedEquityVsBetPercent);
            EvRequiredEquityText = PercentageFormatter.Format(facing.RequiredCallEquityPercent);
            EvPaidByBetterText = PercentageFormatter.Format(facing.PaidByBetterVsBetPercent);

            IsCallProfitable = facing.IsCallProfitable;
            IsBetProfitable = Math.Max(0.0, Math.Max(facing.CallEvBb, facing.BestReRaiseEvBb)) > 0.0;
            EvCallVerdictText = facing.VillainBetFrequencyPercent <= 0.0
                ? "Vilain check · 100 %"
                : (facing.IsCallProfitable ? "Call rentable" : "Call perdant");
            EvCallValueText = FormatSignedBb(facing.CallEvBb);
            double bestEv = Math.Max(0.0, Math.Max(facing.CallEvBb, facing.BestReRaiseEvBb));
            EvBetValueText = $"{facing.BestDecisionLabel} · {FormatSignedBbOrChips(bestEv)}";

            double vBetChips = EvCalculator.BbToChips(facing.AverageVillainBetBb, BigBlindChips);
            FacingVillainSummaryText = facing.VillainBetFrequencyPercent <= 0.0
                ? $"Vilain check 100 % · Éq. Hero {PercentageFormatter.Format(facing.HeroRealizedEquityVsBetPercent)} → {facing.BestDecisionLabel}"
                : $"Vilain mise {PercentageFormatter.Format(facing.VillainBetFrequencyPercent)} · {facing.AverageVillainBetBb:0.##} bb · {vBetChips:0.##} j. · Éq. vs Bet {PercentageFormatter.Format(facing.HeroRealizedEquityVsBetPercent)} (Req. {PercentageFormatter.Format(facing.RequiredCallEquityPercent)})";

            if (facing.VillainBetFrequencyPercent > 0.0 && facing.PaidByBetterVsBetPercent >= 50.0 && facing.HeroRealizedEquityVsBetPercent < 50.0)
            {
                HasValueCutWarning = true;
                ValueCutWarningText = $"Attention face à la mise Vilain · {PercentageFormatter.Format(facing.PaidByBetterVsBetPercent)} payé par mieux · Éq. Hero : {PercentageFormatter.Format(facing.HeroRealizedEquityVsBetPercent)}.";
            }
            else
            {
                HasValueCutWarning = false;
                ValueCutWarningText = string.Empty;
            }

            OptimalSizingSummaryText = $"Décision Max EV · {facing.BestDecisionLabel} · {FormatSignedBbOrChips(bestEv)}";
            LineComparisons.Clear();
            BettingLineEvaluation? best = null;
            foreach (var l in lines)
            {
                LineComparisons.Add(new BettingLineViewModel(l, _comparisonUnit, pot, BigBlindChips));
                if (l.IsBestLine) best = l;
            }

            _lastComparisonMaxEvBb = best?.EvBb ?? double.NegativeInfinity;
            UpdateCustomComparisonLine();
            BestLineRecommendationText = best is not null
                ? $"Optimal : {facing.BestDecisionLabel} · {FormatSignedBbOrChips(best.EvBb)}"
                : string.Empty;
            return;
        }

        // FirstToAct (OOP) mode: Fold + Call + Raise (configurable 3x multiplier)
        FacingVillainSummaryText = string.Empty;
        _lastFacingVillainBetBb = 0.0;

        double totalW = 0.0;
        double callW = 0.0;
        double foldW = 0.0;
        double raiseW = 0.0;
        double callEqWeighted = 0.0;
        double raiseEqWeighted = 0.0;
        double strongNutsContinueW = 0.0;
        double paidBetterContinueW = 0.0;
        bool hasExplicitPaid = false;

        double allEqWeighted = 0.0;
        foreach (var row in VillainGroupRows)
        {
            double w = Math.Max(0.0, row.WeightInInput);
            totalW += w;
            allEqWeighted += w * row.HeroRawEquityPercent;

            if (row.EffectiveReaction == VillainActionReaction.Fold)
            {
                foldW += w;
                continue;
            }

            // A continuing auto group mixes calls and raises (profile raise share); manual reactions are pure.
            double rowRaiseW = row.EffectiveReaction == VillainActionReaction.Raise ? w : w * row.EffectiveRaiseFrequency;
            double rowCallW = w - rowRaiseW;
            raiseW += rowRaiseW;
            raiseEqWeighted += rowRaiseW * row.HeroRawEquityPercent;
            callW += rowCallW;
            callEqWeighted += rowCallW * row.HeroRawEquityPercent;
            if (row.PaidByBetterShare > 0.0) hasExplicitPaid = true;
            paidBetterContinueW += w * row.PaidByBetterShare;
            if (row.Bucket is HandStrengthBucket.Nuts or HandStrengthBucket.StrongHand)
            {
                strongNutsContinueW += w;
            }
        }

        double continueW = callW + raiseW;
        double continuePct = totalW > 0.0 ? PercentageFormatter.ClampPercent(continueW / totalW * 100.0) : 100.0;
        double raisePct = totalW > 0.0 ? PercentageFormatter.ClampPercent(raiseW / totalW * 100.0) : 0.0;
        double rawEqVsCall = callW > 0.0
            ? PercentageFormatter.ClampPercent(callEqWeighted / callW)
            : (raiseW > 0.0 ? PercentageFormatter.ClampPercent(raiseEqWeighted / raiseW) : 0.0);
        double rawEqVsRaise = raiseW > 0.0 ? PercentageFormatter.ClampPercent(raiseEqWeighted / raiseW) : 0.0;
        double paidBetterPct = continueW > 0.0
            ? PercentageFormatter.ClampPercent((hasExplicitPaid ? paidBetterContinueW : strongNutsContinueW) / continueW * 100.0)
            : 0.0;

        _cachedRetainedPercent = continuePct;
        _cachedRawEquityPercent = rawEqVsCall;

        double rawEqVsAll = totalW > 0.0 ? PercentageFormatter.ClampPercent(allEqWeighted / totalW) : rawEqVsCall;
        var ev = EvCalculator.Compute(pot, stack, bet, continuePct, rawEqVsCall, effectiveEqr, paidBetterPct, raisePct, rawEqVsRaise, raiseMult, rawEqVsAll);
        ApplyEvSummaryOutputs(ev);

        if (raisePct > 0.0 && bet > 0.0)
        {
            HasRaiseActionInTable = true;
            string raiseAdvice = ev.ShouldCallVillainRaise
                ? $"Call (+{ev.CallRaiseEvBb:0.00} bb)"
                : $"Fold ({-bet:0.00} bb)";
            EvRaiseResponseSummaryText = $"Face au Raise ×{raiseMult:0.#} ({ev.VillainRaiseTotalBb:0.##} bb) · Éq. {PercentageFormatter.Format(ev.RealizedEquityVsRaisePercent)} vs Cote {PercentageFormatter.Format(ev.RequiredRaiseCallEquityPercent)} → {raiseAdvice}";
        }
        else
        {
            HasRaiseActionInTable = false;
            EvRaiseResponseSummaryText = string.Empty;
        }

        double strongShareInContinuePct = continueW > 0.0 ? PercentageFormatter.ClampPercent(strongNutsContinueW / continueW * 100.0) : 0.0;
        if (continueW > 0.0 && ((paidBetterPct >= 50.0 && ev.RealizedEquityPercent < 50.0) || (strongShareInContinuePct >= 50.0 && ev.RealizedEquityPercent < 45.0)))
        {
            HasValueCutWarning = true;
            ValueCutWarningText = $"Alerte Value Cut · {PercentageFormatter.Format(paidBetterPct)} payé par mieux · Éq. Hero vs Call : {PercentageFormatter.Format(ev.RealizedEquityPercent)}.";
        }
        else
        {
            HasValueCutWarning = false;
            ValueCutWarningText = string.Empty;
        }

        var optimal = EvCalculator.OptimizeMaxEvSizing(pot, stack, effectiveEqr, inputs, raiseMult);
        _optimalBetBb = optimal.OptimalBetBb;
        OptimalSizingSummaryText = optimal.OptimalBetBb <= 0.0
            ? $"Value Max · Check · {FormatSignedBbOrChips(optimal.MaxEvBb)}"
            : $"Value Max · {optimal.OptimalSizingPercentPot:0.#} % · {optimal.OptimalBetBb:0.##} bb · {EvCalculator.BbToChips(optimal.OptimalBetBb, BigBlindChips):0.##} j. · {FormatSignedBbOrChips(optimal.MaxEvBb)}";

        var lines2 = EvCalculator.CompareLines(pot, stack, effectiveEqr, inputs, customBetBb: null, villainRaiseMultiplier: raiseMult);
        LineComparisons.Clear();
        BettingLineEvaluation? best2 = null;
        foreach (var l in lines2)
        {
            LineComparisons.Add(new BettingLineViewModel(l, _comparisonUnit, pot, BigBlindChips));
            if (l.IsBestLine) best2 = l;
        }

        _lastComparisonMaxEvBb = best2?.EvBb ?? double.NegativeInfinity;
        UpdateCustomComparisonLine();

        BestLineRecommendationText = best2 is not null
            ? $"Meilleure line : {best2.LineLabel} · {FormatSignedBbOrChips(best2.EvBb)}"
            : string.Empty;

        SyncAutoFoldFiltersForStreetBet(bet);
    }

    private void SyncAutoFoldFiltersForStreetBet(double betBb)
    {
        if (_syncingAutoFoldFilters || !IsEvCalculatorOpen || !IsHeroFirstToAct || betBb <= 0.0 || !EvHasActiveVillainFilters)
        {
            return;
        }

        bool anyFilterChanged = false;
        _syncingAutoFoldFilters = true;
        try
        {
            foreach (var row in VillainGroupRows)
            {
                if (!row.GroupId.StartsWith("Filter_", StringComparison.Ordinal) ||
                    !int.TryParse(row.GroupId.AsSpan(7), out int fIdx) ||
                    fIdx < 0 || fIdx >= 5)
                {
                    continue;
                }

                bool shouldBlock = row.EffectiveReaction == VillainActionReaction.Fold;
                bool targetEnabled = IsPassOutsideFilters ? shouldBlock : !shouldBlock;
                var slot = _streetFilters[SelectedFilterStreet][fIdx];
                if (slot.IsEnabled != targetEnabled)
                {
                    slot.IsEnabled = targetEnabled;
                    ColorFilters[fIdx].SyncStreetConfig(targetEnabled, slot.WeightPercent);
                    anyFilterChanged = true;
                }
            }

            if (SelectedFilterStreet == 0 && _streetFilters[0].Any(s => s.HasAny && s.IsEnabled) && !_isFlopFilterAppliedToTurn)
            {
                _isFlopFilterAppliedToTurn = true;
                OnPropertyChanged(nameof(IsCurrentStreetFilterApplied));
                OnPropertyChanged(nameof(ApplyStreetFilterLabel));
                anyFilterChanged = true;
            }
            else if (SelectedFilterStreet == 1 && _streetFilters[1].Any(s => s.HasAny && s.IsEnabled) && !_isTurnFilterAppliedToRiver)
            {
                _isTurnFilterAppliedToRiver = true;
                OnPropertyChanged(nameof(IsCurrentStreetFilterApplied));
                OnPropertyChanged(nameof(ApplyStreetFilterLabel));
                anyFilterChanged = true;
            }

            if (anyFilterChanged)
            {
                EvaluateStreetFilter(SelectedFilterStreet);
                Card[] board = ParseBoardSafe();
                if (board.Length >= 4 && SelectedFilterStreet < 2)
                {
                    RunFullStreetPipeline(board, ParseDeadSafe(), SelectedFilterStreet + 1);
                }

                UpdateColorFilterStatsAndPie(_streetSnapshots[SelectedFilterStreet]?.FilterResult);
                UpdateStreetTabLabels();
            }
        }
        finally
        {
            _syncingAutoFoldFilters = false;
        }
    }

    private void UpdateCustomComparisonLine()
    {
        var active = GetActiveStreetState();
        double pot = active.PotBb;
        double stack = active.EffectiveStackBb;
        double effectiveEqr = IsEqrFeatureVisible ? EqrPercent : 100.0;
        double raiseMult = Math.Max(1.0, ParseBbInput(_villainRaiseMultiplierText, 3.0));

        double entered = ParseBbInput(_customComparisonSizingText, 0.0);
        double customBetBb = _comparisonUnit switch
        {
            VillainThresholdUnit.PercentPot => pot * (entered / 100.0),
            VillainThresholdUnit.Chips => EvCalculator.ChipsToBb(entered, BigBlindChips),
            _ => entered
        };

        BettingLineEvaluation eval;
        if (IsAfterVillain && _lastFacingVillainBetBb > 0.0)
        {
            var bettingGroups = _lastComparisonInputs.Where(g => g.VillainBetsFirst && g.WeightInInput > 0.0).ToList();
            eval = EvCalculator.EvaluateHeroReRaise(pot, _lastFacingVillainBetBb, stack, effectiveEqr, bettingGroups, customBetBb, "Test");
        }
        else
        {
            eval = EvCalculator.EvaluateCustomSizing(pot, stack, effectiveEqr, _lastComparisonInputs, customBetBb, "Test", raiseMult);
        }

        CustomComparisonFoldText = PercentageFormatter.Format(eval.FoldPercent);
        CustomComparisonCallText = PercentageFormatter.Format(eval.CallPercent);
        CustomComparisonEqVsCallText = PercentageFormatter.Format(eval.HeroEquityVsCallPercent);
        CustomComparisonPaidBetterText = PercentageFormatter.Format(eval.PaidByBetterPercent);
        CustomComparisonEvText = FormatComparisonEv(eval.EvBb);
        CustomComparisonIsBestLine = _lastComparisonInputs.Count > 0 && eval.EvBb >= _lastComparisonMaxEvBb - 1e-4;
    }

    private void ApplyEvSummaryOutputs(EvCalculationSummary ev)
    {
        EvFoldPercentText = PercentageFormatter.Format(ev.FoldPercent);
        EvCallPercentText = PercentageFormatter.Format(ev.CallPercent);
        EvRawEquityText = PercentageFormatter.Format(ev.RawEquityPercent);
        EvRealizedEquityText = PercentageFormatter.Format(ev.RealizedEquityPercent);
        EvRequiredEquityText = PercentageFormatter.Format(ev.RequiredCallEquityPercent);
        EvPaidByBetterText = PercentageFormatter.Format(ev.PaidByBetterPercent);

        IsCallProfitable = ev.IsCallProfitable;
        IsBetProfitable = ev.BetEvBb >= 0.0;
        EvCallVerdictText = ev.IsCallProfitable ? "Call rentable" : "Call perdant";
        EvCallValueText = FormatSignedBbOrChips(ev.CallEvBb);
        EvBetValueText = FormatSignedBbOrChips(ev.BetEvBb);
        SetEvBreakdown(ev.Breakdown);
    }

    private IReadOnlyList<EvComponentRow> _evBreakdownRows = [];

    public IReadOnlyList<EvComponentRow> EvBreakdownRows
    {
        get => _evBreakdownRows;
        private set
        {
            if (SetProperty(ref _evBreakdownRows, value))
            {
                OnPropertyChanged(nameof(HasEvBreakdown));
            }
        }
    }

    public bool HasEvBreakdown => _evBreakdownRows.Count > 0;

    private void SetEvBreakdown(EvBreakdown? b)
    {
        if (b is null || b.BetBb <= 0.0)
        {
            EvBreakdownRows = [];
            return;
        }

        string pct(double p) => PercentageFormatter.Format(p);
        EvBreakdownRows =
        [
            new("Fold equity", FormatSignedBb(b.FoldEquityBb), $"Pot gagné directement quand Vilain fold ({pct(b.FoldPercent)})", false),
            new("Équité sur le pot", FormatSignedBb(b.PotEquityBb), "Part du pot existant qu'on récupère quand Vilain continue", false),
            new("Value", FormatSignedBb(b.ValueBb), $"Mise gagnée contre les mains moins bonnes qui paient ({pct(b.CallPercent)} call)", false),
            new("Value cut", FormatSignedBb(b.ValueCutBb), "Mise perdue quand seules des mains meilleures paient ou relancent", true),
            new("Déni d'équité", FormatSignedBb(b.EquityDenialBb),
                b.RaisePercent > 0.0 && !b.HeroCallsRaise
                    ? $"Équité abandonnée en foldant face au raise ({pct(b.RaisePercent)})"
                    : (b.RaisePercent > 0.0 ? "On paie le raise : pas d'équité abandonnée" : "Vilain ne relance jamais ici"), true),
            new("EV bet", FormatSignedBb(b.TotalEvBb), $"Check : {FormatSignedBb(b.CheckEvBb)} · gain vs check : {FormatSignedBb(b.GainVsCheckBb)}", false, IsTotal: true)
        ];
    }

    private static double ParseBbInput(string? text, double fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) && val >= 0.0
            ? val
            : fallback;
    }

    private string FormatSignedBbOrChips(double bb)
    {
        double chips = EvCalculator.BbToChips(bb, BigBlindChips);
        string bbStr = FormatSignedBb(bb);
        string chipStr = chips >= 0.0
            ? $"+{chips.ToString("0.##", CultureInfo.InvariantCulture)} j."
            : $"{chips.ToString("0.##", CultureInfo.InvariantCulture)} j.";
        return $"{bbStr} · {chipStr}";
    }

    private string FormatComparisonEv(double bb)
    {
        if (_comparisonUnit == VillainThresholdUnit.Chips)
        {
            double chips = EvCalculator.BbToChips(bb, BigBlindChips);
            return chips >= 0.0
                ? $"+{chips.ToString("0.##", CultureInfo.InvariantCulture)} j."
                : $"{chips.ToString("0.##", CultureInfo.InvariantCulture)} j.";
        }

        return FormatSignedBb(bb);
    }

    private static string FormatSignedBb(double bb) =>
        bb >= 0.0
            ? $"+{bb.ToString("0.00", CultureInfo.InvariantCulture)} bb"
            : $"{bb.ToString("0.00", CultureInfo.InvariantCulture)} bb";
}

public sealed record EvComponentRow(string Label, string ValueText, string Hint, bool IsCost, bool IsTotal = false);

public sealed record VillainRowSavedState(
    VillainActionReaction Reaction,
    double Threshold,
    VillainThresholdUnit Unit,
    bool VillainBetsFirst,
    double VillainBetValue,
    VillainThresholdUnit VillainBetUnit,
    double RaiseFrequency = 0.0);

public sealed class VillainProfilePresetChipViewModel : ObservableObject
{
    private bool _isActive;

    public VillainProfilePresetChipViewModel(
        string id,
        string name,
        Brush accentBrush,
        bool isActive,
        Action onSelect)
    {
        Id = id;
        Name = name;
        AccentBrush = accentBrush;
        _isActive = isActive;
        SelectCommand = new RelayCommand(onSelect);
    }

    public string Id { get; }
    public string Name { get; }
    public Brush AccentBrush { get; }
    public RelayCommand SelectCommand { get; }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}

public sealed class VillainGroupDecisionRowViewModel : ObservableObject
{
    private static readonly SolidColorBrush FoldBg = CreateRowBrush(0xFE, 0xF2, 0xF2);
    private static readonly SolidColorBrush FoldBorder = CreateRowBrush(0xFE, 0xCA, 0xCA);
    private static readonly SolidColorBrush FoldFg = CreateRowBrush(0xDC, 0x26, 0x26);

    private static readonly SolidColorBrush CallBg = CreateRowBrush(0xEC, 0xFD, 0xF5);
    private static readonly SolidColorBrush CallBorder = CreateRowBrush(0xA7, 0xF3, 0xD0);
    private static readonly SolidColorBrush CallFg = CreateRowBrush(0x05, 0x96, 0x69);

    private static readonly SolidColorBrush RaiseBg = CreateRowBrush(0xF5, 0xF3, 0xFF);
    private static readonly SolidColorBrush RaiseBorder = CreateRowBrush(0xDD, 0xD6, 0xFE);
    private static readonly SolidColorBrush RaiseFg = CreateRowBrush(0x6D, 0x28, 0xD9);

    private readonly Action<VillainGroupDecisionRowViewModel> _onChanged;
    private readonly Func<double> _activePotProvider;
    private readonly Func<double> _bigBlindChipsProvider;
    private VillainActionReaction _manualReaction;
    private VillainThresholdUnit _thresholdUnit;
    private double _thresholdValue;
    private string _thresholdText;
    private bool _villainBetsFirst;
    private double _villainBetValue;
    private VillainThresholdUnit _villainBetUnit;
    private string _villainBetText;
    private bool _isAfterVillainMode;
    private double _heroRawEquityPercent;
    private double _paidByBetterShare;
    private VillainActionReaction _effectiveReaction = VillainActionReaction.Call;
    private bool _suppressCallback;
    private double _raiseFrequency;

    public VillainGroupDecisionRowViewModel(
        string groupId,
        string groupName,
        HandStrengthBucket bucket,
        Brush colorBrush,
        double weightInInput,
        double frequencyPercent,
        int comboCount,
        HandRange groupRange,
        bool isUnassignedGroup,
        VillainActionReaction manualReaction,
        double thresholdValue,
        VillainThresholdUnit thresholdUnit,
        bool villainBetsFirst,
        double villainBetValue,
        VillainThresholdUnit villainBetUnit,
        bool isAfterVillainMode,
        double heroRawEquityPercent,
        double paidByBetterShare,
        Func<double> activePotProvider,
        Func<double> bigBlindChipsProvider,
        Action<VillainGroupDecisionRowViewModel> onChanged,
        double raiseFrequency = 0.0)
    {
        _raiseFrequency = Math.Clamp(raiseFrequency, 0.0, 1.0);
        GroupId = groupId;
        GroupName = groupName;
        Bucket = bucket;
        ColorBrush = colorBrush;
        WeightInInput = weightInInput;
        FrequencyPercent = frequencyPercent;
        ComboCount = comboCount;
        GroupRange = groupRange;
        IsUnassignedGroup = isUnassignedGroup;
        _manualReaction = manualReaction;
        _thresholdValue = thresholdValue <= 0.0 || double.IsInfinity(thresholdValue) ? 0.0 : thresholdValue;
        _thresholdUnit = thresholdUnit;
        _thresholdText = FormatThresholdText(_thresholdValue);
        _villainBetsFirst = villainBetsFirst;
        _villainBetValue = Math.Max(0.0, villainBetValue);
        _villainBetUnit = villainBetUnit;
        _villainBetText = _villainBetValue.ToString("0.#", CultureInfo.InvariantCulture);
        _isAfterVillainMode = isAfterVillainMode;
        _heroRawEquityPercent = heroRawEquityPercent;
        _paidByBetterShare = paidByBetterShare;
        _activePotProvider = activePotProvider;
        _bigBlindChipsProvider = bigBlindChipsProvider;
        _onChanged = onChanged;

        SetReactionCommand = new RelayCommand<string>(SetReactionFromParameter);
        ToggleThresholdUnitCommand = new RelayCommand(ToggleThresholdUnit);
        ToggleVillainFirstActionCommand = new RelayCommand<string>(SetVillainFirstActionFromParam);
        ToggleVillainBetUnitCommand = new RelayCommand(ToggleVillainBetUnit);
    }

    public string GroupId { get; }
    public string GroupName { get; }
    public HandStrengthBucket Bucket { get; }
    public Brush ColorBrush { get; }
    public double WeightInInput { get; }
    public double FrequencyPercent { get; }
    public int ComboCount { get; }
    public HandRange GroupRange { get; }
    public bool IsUnassignedGroup { get; }

    public string FrequencyText => PercentageFormatter.Format(FrequencyPercent);
    public string CombosText => $"{WeightInInput:0.#} c.";
    public string HeroEquityText => PercentageFormatter.Format(_heroRawEquityPercent);
    public double HeroRawEquityPercent => _heroRawEquityPercent;
    public double PaidByBetterShare => _paidByBetterShare;
    public bool IsInfinityThreshold => _thresholdValue <= 0.0;

    /// <summary>Share (0..1) of this group that raises instead of calling when it continues in auto mode (from the profile).</summary>
    public double RaiseFrequency => _raiseFrequency;

    /// <summary>Raise share actually used by the EV: only auto mode mixes; a manual Call/Raise/Fold is pure.</summary>
    public double EffectiveRaiseFrequency => IsAutoMode ? _raiseFrequency : 0.0;

    public string RaiseShareText => IsAutoMode && _raiseFrequency > 0.0
        ? $"dont {_raiseFrequency * 100.0:0} % raise"
        : string.Empty;

    public VillainActionReaction ManualReaction => _manualReaction;
    public VillainThresholdUnit ThresholdUnit => _thresholdUnit;
    public double ThresholdValue => _thresholdValue;

    public bool IsAutoMode => _manualReaction == VillainActionReaction.AutoThreshold;
    public string ThresholdUnitLabel => _thresholdUnit switch
    {
        VillainThresholdUnit.PercentPot => "% Pot",
        VillainThresholdUnit.Chips => "j.",
        _ => "bb"
    };

    public string ThresholdText
    {
        get => _thresholdText;
        set
        {
            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed is "∞" or "inf" or "INF")
            {
                _thresholdValue = 0.0;
                if (SetProperty(ref _thresholdText, "∞"))
                {
                    OnPropertyChanged(nameof(IsInfinityThreshold));
                }

                if (!_suppressCallback)
                {
                    _manualReaction = VillainActionReaction.AutoThreshold;
                    OnPropertyChanged(nameof(ManualReaction));
                    OnPropertyChanged(nameof(IsAutoMode)); OnPropertyChanged(nameof(RaiseShareText));
                    _onChanged(this);
                }
                return;
            }

            string norm = trimmed.Replace(',', '.');
            if (double.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                if (parsed <= 0.0)
                {
                    _thresholdValue = 0.0;
                    _thresholdText = "∞";
                    OnPropertyChanged(nameof(ThresholdText));
                    OnPropertyChanged(nameof(IsInfinityThreshold));
                }
                else
                {
                    _thresholdValue = parsed;
                    SetProperty(ref _thresholdText, value ?? string.Empty);
                    OnPropertyChanged(nameof(IsInfinityThreshold));
                }

                if (!_suppressCallback)
                {
                    _manualReaction = VillainActionReaction.AutoThreshold;
                    OnPropertyChanged(nameof(ManualReaction));
                    OnPropertyChanged(nameof(IsAutoMode)); OnPropertyChanged(nameof(RaiseShareText));
                    _onChanged(this);
                }
            }
            else
            {
                SetProperty(ref _thresholdText, value ?? string.Empty);
            }
        }
    }

    public VillainActionReaction EffectiveReaction => _effectiveReaction;
    public bool IsEffectiveFold => _effectiveReaction == VillainActionReaction.Fold;
    public bool IsEffectiveCall => _effectiveReaction == VillainActionReaction.Call;
    public bool IsEffectiveRaise => _effectiveReaction == VillainActionReaction.Raise;

    public string EffectiveReactionLabel => _effectiveReaction switch
    {
        VillainActionReaction.Fold => "Fold",
        VillainActionReaction.Raise => "Raise",
        _ => "Call"
    };

    public Brush EffectiveBg => _effectiveReaction switch
    {
        VillainActionReaction.Fold => FoldBg,
        VillainActionReaction.Raise => RaiseBg,
        _ => CallBg
    };

    public Brush EffectiveBorder => _effectiveReaction switch
    {
        VillainActionReaction.Fold => FoldBorder,
        VillainActionReaction.Raise => RaiseBorder,
        _ => CallBorder
    };

    public Brush EffectiveFg => _effectiveReaction switch
    {
        VillainActionReaction.Fold => FoldFg,
        VillainActionReaction.Raise => RaiseFg,
        _ => CallFg
    };

    public RelayCommand<string> SetReactionCommand { get; }
    public RelayCommand ToggleThresholdUnitCommand { get; }
    public RelayCommand<string> ToggleVillainFirstActionCommand { get; }
    public RelayCommand ToggleVillainBetUnitCommand { get; }

    public bool IsAfterVillainMode
    {
        get => _isAfterVillainMode;
        private set
        {
            if (SetProperty(ref _isAfterVillainMode, value))
            {
                OnPropertyChanged(nameof(IsFirstToActMode));
            }
        }
    }

    public bool IsFirstToActMode => !_isAfterVillainMode;

    public void SetPositionMode(bool isAfterVillain) => IsAfterVillainMode = isAfterVillain;

    public void NotifyBlindChanged()
    {
        OnPropertyChanged(nameof(ThresholdUnitLabel));
        OnPropertyChanged(nameof(VillainBetUnitLabel));
    }

    public bool VillainBetsFirst => _villainBetsFirst;
    public bool VillainChecksFirst => !_villainBetsFirst;
    public double VillainBetValue => _villainBetValue;
    public VillainThresholdUnit VillainBetUnit => _villainBetUnit;
    public string VillainBetUnitLabel => _villainBetUnit switch
    {
        VillainThresholdUnit.PercentPot => "% Pot",
        VillainThresholdUnit.Chips => "j.",
        _ => "bb"
    };

    public string VillainBetText
    {
        get => _villainBetText;
        set
        {
            if (SetProperty(ref _villainBetText, value) && !_suppressCallback)
            {
                string norm = (value ?? string.Empty).Trim().Replace(',', '.');
                if (double.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= 0.0)
                {
                    _villainBetValue = v;
                    _villainBetsFirst = v > 0.0 || _villainBetsFirst;
                    OnPropertyChanged(nameof(VillainBetsFirst));
                    OnPropertyChanged(nameof(VillainChecksFirst));
                    _onChanged(this);
                }
            }
        }
    }

    private void SetVillainFirstActionFromParam(string? param)
    {
        bool bet = string.Equals(param, "Bet", StringComparison.OrdinalIgnoreCase);
        if (_villainBetsFirst == bet) return;
        _villainBetsFirst = bet;
        OnPropertyChanged(nameof(VillainBetsFirst));
        OnPropertyChanged(nameof(VillainChecksFirst));
        _onChanged(this);
    }

    private void ToggleVillainBetUnit()
    {
        double activePot = Math.Max(0.01, _activePotProvider());
        double bbChips = Math.Max(0.01, _bigBlindChipsProvider());
        var nextUnit = _villainBetUnit switch
        {
            VillainThresholdUnit.PercentPot => VillainThresholdUnit.BigBlinds,
            VillainThresholdUnit.BigBlinds => VillainThresholdUnit.Chips,
            _ => VillainThresholdUnit.PercentPot
        };
        double converted = EvCalculator.ConvertThresholdValue(_villainBetValue, _villainBetUnit, nextUnit, activePot, bbChips);
        _villainBetUnit = nextUnit;
        _villainBetValue = Math.Max(0.0, Math.Round(converted, 2));
        _suppressCallback = true;
        _villainBetText = _villainBetValue.ToString("0.##", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(VillainBetText));
        OnPropertyChanged(nameof(VillainBetUnitLabel));
        _suppressCallback = false;
        _onChanged(this);
    }

    public void SetHeroRawStats(double eqPct, double paidByBetterShare)
    {
        _paidByBetterShare = Math.Clamp(paidByBetterShare, 0.0, 1.0);
        if (SetProperty(ref _heroRawEquityPercent, eqPct))
        {
            OnPropertyChanged(nameof(HeroEquityText));
        }
    }

    public void ApplyPresetThreshold(VillainActionReaction reaction, double threshold, VillainThresholdUnit unit, double raiseFrequency)
    {
        _raiseFrequency = Math.Clamp(raiseFrequency, 0.0, 1.0);
        OnPropertyChanged(nameof(RaiseFrequency));
        OnPropertyChanged(nameof(RaiseShareText));
        _suppressCallback = true;
        _manualReaction = reaction;
        _thresholdValue = threshold <= 0.0 || double.IsInfinity(threshold) ? 0.0 : threshold;
        _thresholdUnit = unit;
        _thresholdText = FormatThresholdText(_thresholdValue);
        OnPropertyChanged(nameof(ManualReaction));
        OnPropertyChanged(nameof(IsAutoMode)); OnPropertyChanged(nameof(RaiseShareText));
        OnPropertyChanged(nameof(IsInfinityThreshold));
        OnPropertyChanged(nameof(ThresholdText));
        OnPropertyChanged(nameof(ThresholdUnitLabel));
        _suppressCallback = false;
    }

    public void UpdateEffectiveReaction(double potBb, double betBb)
    {
        var eff = EvCalculator.ResolveReactionForBet(betBb, potBb, _manualReaction, _thresholdValue, _thresholdUnit, _bigBlindChipsProvider());
        if (SetProperty(ref _effectiveReaction, eff))
        {
            OnPropertyChanged(nameof(IsEffectiveFold));
            OnPropertyChanged(nameof(IsEffectiveCall));
            OnPropertyChanged(nameof(IsEffectiveRaise));
            OnPropertyChanged(nameof(EffectiveReactionLabel));
            OnPropertyChanged(nameof(EffectiveBg));
            OnPropertyChanged(nameof(EffectiveBorder));
            OnPropertyChanged(nameof(EffectiveFg));
        }
    }

    private void SetReactionFromParameter(string? param)
    {
        if (!Enum.TryParse<VillainActionReaction>(param, out var target))
        {
            return;
        }

        _manualReaction = target;
        OnPropertyChanged(nameof(ManualReaction));
        OnPropertyChanged(nameof(IsAutoMode)); OnPropertyChanged(nameof(RaiseShareText));
        _onChanged(this);
    }

    private void ToggleThresholdUnit()
    {
        double activePot = Math.Max(0.01, _activePotProvider());
        double bbChips = Math.Max(0.01, _bigBlindChipsProvider());
        var nextUnit = _thresholdUnit switch
        {
            VillainThresholdUnit.PercentPot => VillainThresholdUnit.BigBlinds,
            VillainThresholdUnit.BigBlinds => VillainThresholdUnit.Chips,
            _ => VillainThresholdUnit.PercentPot
        };

        double converted = EvCalculator.ConvertThresholdValue(_thresholdValue, _thresholdUnit, nextUnit, activePot, bbChips);
        _thresholdUnit = nextUnit;
        _thresholdValue = converted <= 0.0 ? 0.0 : Math.Round(converted, 2);

        _suppressCallback = true;
        _thresholdText = FormatThresholdText(_thresholdValue);
        OnPropertyChanged(nameof(ThresholdText));
        OnPropertyChanged(nameof(ThresholdUnitLabel));
        OnPropertyChanged(nameof(IsInfinityThreshold));
        _suppressCallback = false;

        _manualReaction = VillainActionReaction.AutoThreshold;
        OnPropertyChanged(nameof(ManualReaction));
        OnPropertyChanged(nameof(IsAutoMode)); OnPropertyChanged(nameof(RaiseShareText));
        _onChanged(this);
    }

    private static string FormatThresholdText(double val) =>
        val <= 0.0 || double.IsInfinity(val) || double.IsNaN(val)
            ? "∞"
            : val.ToString("0.#", CultureInfo.InvariantCulture);

    private static SolidColorBrush CreateRowBrush(byte r, byte g, byte b)
    {
        var bsh = new SolidColorBrush(Color.FromRgb(r, g, b));
        bsh.Freeze();
        return bsh;
    }
}

public sealed record BettingLineViewModel(
    BettingLineEvaluation Model,
    VillainThresholdUnit DisplayUnit = VillainThresholdUnit.PercentPot,
    double PotBb = 10.0,
    double BigBlindChips = 10.0)
{
    public string LineLabel
    {
        get
        {
            if (Model.LineLabel.StartsWith("Fold", StringComparison.Ordinal) ||
                Model.LineLabel.StartsWith("Call", StringComparison.Ordinal) ||
                Model.LineLabel.StartsWith("Max EV · Fold", StringComparison.Ordinal) ||
                Model.LineLabel.StartsWith("Max EV · Call", StringComparison.Ordinal) ||
                Model.LineLabel.StartsWith("Max EV · Raise", StringComparison.Ordinal) ||
                Model.LineLabel.StartsWith("Raise", StringComparison.Ordinal))
            {
                if (DisplayUnit == VillainThresholdUnit.Chips && Model.BetBb > 0.0)
                {
                    double chipsVal = EvCalculator.BbToChips(Model.BetBb, BigBlindChips);
                    if (Model.LineLabel.Contains("Raise ×2.5", StringComparison.Ordinal))
                        return $"Raise ×2.5 · {chipsVal:0.##} j.";
                    if (Model.LineLabel.Contains("Raise ×3", StringComparison.Ordinal))
                        return $"Raise ×3 · {chipsVal:0.##} j.";
                    if (Model.LineLabel.StartsWith("Max EV · Raise", StringComparison.Ordinal))
                        return $"Max EV · Raise {chipsVal:0.##} j.";
                }
                return Model.LineLabel;
            }

            string baseLabel;
            if (Model.IsAllIn)
            {
                double pct = PotBb > 0.0 ? Model.BetBb / PotBb * 100.0 : Model.SizingFractionOfPot * 100.0;
                baseLabel = DisplayUnit switch
                {
                    VillainThresholdUnit.BigBlinds => $"All-In · {Model.BetBb:0.##} bb",
                    VillainThresholdUnit.Chips => $"All-In · {EvCalculator.BbToChips(Model.BetBb, BigBlindChips):0.##} j.",
                    _ => $"All-In · {pct:0.#} %"
                };
            }
            else if (Model.BetBb <= 0.0)
            {
                baseLabel = "Check";
            }
            else
            {
                double pct = PotBb > 0.0 ? Model.BetBb / PotBb * 100.0 : Model.SizingFractionOfPot * 100.0;
                baseLabel = DisplayUnit switch
                {
                    VillainThresholdUnit.BigBlinds => $"Bet {Model.BetBb:0.##} bb",
                    VillainThresholdUnit.Chips => $"Bet {EvCalculator.BbToChips(Model.BetBb, BigBlindChips):0.##} j.",
                    _ => $"Bet {pct:0.#} %"
                };
            }

            return Model.IsOptimalValueMax ? $"Max EV · {baseLabel}" : baseLabel;
        }
    }

    public string FoldPercentText => PercentageFormatter.Format(Model.FoldPercent);
    public string CallPercentText => PercentageFormatter.Format(Model.CallPercent);
    public string HeroEquityVsCallText => PercentageFormatter.Format(Model.HeroEquityVsCallPercent);
    public string PaidByBetterPercentText => PercentageFormatter.Format(Model.PaidByBetterPercent);
    public string EvBbText
    {
        get
        {
            if (DisplayUnit == VillainThresholdUnit.Chips)
            {
                double chips = EvCalculator.BbToChips(Model.EvBb, BigBlindChips);
                return chips >= 0.0
                    ? $"+{chips.ToString("0.##", CultureInfo.InvariantCulture)} j."
                    : $"{chips.ToString("0.##", CultureInfo.InvariantCulture)} j.";
            }

            return Model.EvBb >= 0.0
                ? $"+{Model.EvBb.ToString("0.00", CultureInfo.InvariantCulture)} bb"
                : $"{Model.EvBb.ToString("0.00", CultureInfo.InvariantCulture)} bb";
        }
    }
    public bool IsBestLine => Model.IsBestLine;
    public bool IsOptimalValueMax => Model.IsOptimalValueMax;
    public bool IsValueCutRisk => Model.IsValueCutRisk;
    public bool IsPositiveEv => Model.EvBb >= 0.0;
}
