using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

public sealed record StackDepthItemViewModel(int StackBb, bool IsSelected)
{
    public string Label => $"{StackBb}bb";
}

public sealed record PresetItemViewModel(RangePreset Preset, string PercentageText)
{
    public string Name => Preset.Name;
    public string Category => Preset.Category;
    public string RangeText => Preset.RangeText;
    public string Description => Preset.Description;
}

public sealed class SavedRangeItemViewModel
{
    public SavedRangeItemViewModel(SavedRange model)
    {
        Model = model;
        try
        {
            var parsed = RangeParser.Parse(model.RangeText);
            ComboCount = parsed.Count;
            double pct = PercentageFormatter.ClampPercent(parsed.TotalWeight / Combo.TotalCombos * 100.0);
            SummaryText = $"{parsed.Count} combos · {PercentageFormatter.Format(pct)}";
        }
        catch
        {
            SummaryText = "Range invalide";
        }
    }

    public SavedRange Model { get; }
    public string Id => Model.Id;
    public string Name => Model.Name;
    public string Category => Model.Category;
    public string RangeText => Model.RangeText;
    public int ComboCount { get; }
    public string SummaryText { get; }
}

public enum AppSection
{
    FlopE = 0,
    EquitE = 1,
    Training = 2
}

public sealed class MainViewModel : ObservableObject
{
    private const int EquitEMonteCarloSamples = 1_000_000;
    private const long EquitEExactRunoutThreshold = 1_000_000;

    private readonly JsonRangeRepository _repository;
    private readonly string _autoConfigPath;
    private readonly InteractiveMatrixViewModel _fallbackMatrix = new();
    private AutoRangeLibrary _autoLibrary;
    private CancellationTokenSource? _calcCts;

    private AppSection _activeSection = AppSection.FlopE;
    private AppSection _lastAnalysisSection = AppSection.FlopE;
    private AppUserSettings _currentSettings;
    private bool _isCompactLayout;
    private GameFormat _selectedFormat = GameFormat.CashGame;
    private IReadOnlyList<int> _availableStackDepths = [25, 50, 100];
    private int _selectedStackDepth = 100;

    private PlayerSlotViewModel? _selectedPlayer;
    private string _boardText = string.Empty;
    private string _deadCardsText = string.Empty;
    private string _boardError = string.Empty;
    private string _statusText = "Prêt — calcul automatique à 1 000 000 itérations.";
    private bool _isCalculating;
    private string _selectedPresetCategory = "Toutes";
    private string _quickSaveName = string.Empty;
    private string _quickSaveCategory = "Mes ranges";
    private bool _suppressAutoRecalc;

    public MainViewModel(
        JsonRangeRepository? repository = null,
        string? autoConfigPath = null,
        bool runInitialCalculation = true)
    {
        _repository = repository ?? new JsonRangeRepository();
        _autoConfigPath = autoConfigPath ?? Path.Combine(AppContext.BaseDirectory, "Config", "auto_ranges.json");
        _autoLibrary = AutoRangeLibrary.LoadOrCreateDefault(_autoConfigPath);
        _currentSettings = AppSettingsService.Load();

        Players = new ObservableCollection<PlayerSlotViewModel>();
        SavedRanges = new ObservableCollection<SavedRangeItemViewModel>();
        FilteredPresets = new ObservableCollection<PresetItemViewModel>();
        StackDepthOptions = new ObservableCollection<StackDepthItemViewModel>();
        BoardPresets = PresetBoards.All;

        Postflop = new PostflopAnalyzerViewModel(_currentSettings) { AutoLibrary = _autoLibrary };
        Training = new TrainingViewModel(_autoLibrary);

        PresetCategories =
        [
            "Toutes",
            .. PresetRanges.All.Select(p => p.Category).Distinct()
        ];

        SwitchToFlopECommand = new RelayCommand(() => ActiveSection = AppSection.FlopE);
        SwitchToEquitECommand = new RelayCommand(() => ActiveSection = AppSection.EquitE);
        SwitchToTrainingCommand = new RelayCommand(() => ActiveSection = AppSection.Training);
        SelectFormatCommand = new RelayCommand<string>(s =>
        {
            if (Enum.TryParse<GameFormat>(s, out var fmt))
            {
                SelectedFormat = fmt;
            }
        });
        SelectStackDepthCommand = new RelayCommand<int>(bb => SelectedStackDepth = bb);
        SendActiveToPostflopCommand = new RelayCommand(SendActivePlayerToPostflop);

        AddPlayerCommand = new RelayCommand(AddPlayer, () => Players.Count < 4);
        RemovePlayerCommand = new RelayCommand<PlayerSlotViewModel>(RemovePlayer);
        ClearBoardCommand = new RelayCommand(() => BoardText = string.Empty);
        ClearDeadCardsCommand = new RelayCommand(() => DeadCardsText = string.Empty);
        RemoveDeadCardCommand = new RelayCommand<BoardCardSlotViewModel>(RemoveDeadCard);
        RandomBoardCommand = new RelayCommand(DrawRandomBoardStep);
        RandomFlopCommand = new RelayCommand(DrawRandomFlop);
        RandomTurnCommand = new RelayCommand(DrawRandomTurn);
        RandomRiverCommand = new RelayCommand(DrawRandomRiver);
        RandomFullBoardCommand = new RelayCommand(DrawFullBoard);
        ApplyBoardPresetCommand = new RelayCommand<BoardPreset>(ApplyBoardPreset);
        SelectPlayerTargetCommand = new RelayCommand<PlayerSlotViewModel>(p => SelectedPlayer = p);
        ApplyPresetCommand = new RelayCommand<PresetItemViewModel>(ApplyPreset);
        ApplySavedRangeCommand = new RelayCommand<SavedRangeItemViewModel>(ApplySavedRange);
        DeleteSavedRangeCommand = new RelayCommand<SavedRangeItemViewModel>(DeleteSavedRange);
        QuickSaveActiveRangeCommand = new RelayCommand(QuickSaveActiveRange);

        _suppressAutoRecalc = true;
        var p1 = AddPlayerInternal("TT+, AJs+, KQo, 50%:A5s");
        p1.ConfigurePositions(SelectedFormat, "BTN");
        p1.LoadStandardPositionRange(SelectedFormat, SelectedStackDepth, _autoLibrary);

        var p2 = AddPlayerInternal("99+, AQs+, AKo");
        p2.ConfigurePositions(SelectedFormat, "BB");
        p2.LoadStandardPositionRange(SelectedFormat, SelectedStackDepth, _autoLibrary);

        SelectedPlayer = Players[0];
        _suppressAutoRecalc = false;

        RefreshPresets();
        RefreshStackDepthOptions();
        ReloadSavedRanges();
        UpdateCardRemoval();
        UpdateActivePlayerPreview(resetHistory: true);

        if (runInitialCalculation)
        {
            ScheduleEquityCalculation();
        }
    }

    public ObservableCollection<PlayerSlotViewModel> Players { get; }
    public event Action<PlayerSlotViewModel>? PlayerLibraryRequested;
    public ObservableCollection<PresetItemViewModel> FilteredPresets { get; }
    public ObservableCollection<SavedRangeItemViewModel> SavedRanges { get; }
    public ObservableCollection<StackDepthItemViewModel> StackDepthOptions { get; }
    public IReadOnlyList<BoardPreset> BoardPresets { get; }
    public InteractiveMatrixViewModel ActivePlayerMatrix => SelectedPlayer?.Matrix ?? _fallbackMatrix;
    public PostflopAnalyzerViewModel Postflop { get; }
    public TrainingViewModel Training { get; }
    public IReadOnlyList<string> PresetCategories { get; }

    public RelayCommand SwitchToFlopECommand { get; }
    public RelayCommand SwitchToEquitECommand { get; }
    public RelayCommand SwitchToTrainingCommand { get; }
    public RelayCommand<string> SelectFormatCommand { get; }
    public RelayCommand<int> SelectStackDepthCommand { get; }
    public RelayCommand SendActiveToPostflopCommand { get; }

    public RelayCommand AddPlayerCommand { get; }
    public RelayCommand<PlayerSlotViewModel> RemovePlayerCommand { get; }
    public RelayCommand ClearBoardCommand { get; }
    public RelayCommand ClearDeadCardsCommand { get; }
    public RelayCommand<BoardCardSlotViewModel> RemoveDeadCardCommand { get; }
    public RelayCommand RandomBoardCommand { get; }
    public RelayCommand RandomFlopCommand { get; }
    public RelayCommand RandomTurnCommand { get; }
    public RelayCommand RandomRiverCommand { get; }
    public RelayCommand RandomFullBoardCommand { get; }
    public RelayCommand<BoardPreset> ApplyBoardPresetCommand { get; }
    public RelayCommand<PlayerSlotViewModel> SelectPlayerTargetCommand { get; }
    public RelayCommand<PresetItemViewModel> ApplyPresetCommand { get; }
    public RelayCommand<SavedRangeItemViewModel> ApplySavedRangeCommand { get; }
    public RelayCommand<SavedRangeItemViewModel> DeleteSavedRangeCommand { get; }
    public RelayCommand QuickSaveActiveRangeCommand { get; }

    public AppUserSettings CurrentSettings => _currentSettings;

    public void ApplySettings(AppUserSettings settings)
    {
        _currentSettings = settings;
        AppSettingsService.Save(settings);
        Postflop.ApplyUserSettings(settings);
    }

    public AppSection ActiveSection
    {
        get => _activeSection;
        set
        {
            if (SetProperty(ref _activeSection, value))
            {
                if (value is AppSection.FlopE or AppSection.EquitE)
                {
                    _lastAnalysisSection = value;
                }

                OnPropertyChanged(nameof(IsFlopEMode));
                OnPropertyChanged(nameof(IsEquitEMode));
                OnPropertyChanged(nameof(IsTrainingMode));
            }
        }
    }

    public bool IsFlopEMode => ActiveSection == AppSection.FlopE;
    public bool IsEquitEMode => ActiveSection == AppSection.EquitE;
    public bool IsTrainingMode => ActiveSection == AppSection.Training;

    public void HandlePShortcut()
    {
        if (ActiveSection == AppSection.Training)
        {
            ActiveSection = _lastAnalysisSection;
            return;
        }

        ActiveSection = ActiveSection == AppSection.FlopE
            ? AppSection.EquitE
            : AppSection.FlopE;
    }

    public bool IsCompactLayout
    {
        get => _isCompactLayout;
        set
        {
            if (SetProperty(ref _isCompactLayout, value))
            {
                OnPropertyChanged(nameof(IsWideLayout));
                OnPropertyChanged(nameof(EquitPlayerColumns));
            }
        }
    }

    public bool IsWideLayout => !IsCompactLayout;
    public int EquitPlayerColumns => IsCompactLayout ? 1 : 2;

    public GameFormat SelectedFormat
    {
        get => _selectedFormat;
        set
        {
            if (SetProperty(ref _selectedFormat, value))
            {
                OnPropertyChanged(nameof(IsCashGame));
                OnPropertyChanged(nameof(IsMtt));
                OnPropertyChanged(nameof(IsExpresso));
                OnPropertyChanged(nameof(FormatSummaryLabel));

                AvailableStackDepths = AutoRangeLibrary.GetStackDepths(value);
                if (!AvailableStackDepths.Contains(_selectedStackDepth))
                {
                    _selectedStackDepth = value switch
                    {
                        GameFormat.Expresso => 14,
                        GameFormat.Mtt => 50,
                        _ => 100
                    };
                    OnPropertyChanged(nameof(SelectedStackDepth));
                }

                RefreshStackDepthOptions();
                RefreshAllLinkedPlayers();
            }
        }
    }

    public bool IsCashGame => SelectedFormat == GameFormat.CashGame;
    public bool IsMtt => SelectedFormat == GameFormat.Mtt;
    public bool IsExpresso => SelectedFormat == GameFormat.Expresso;

    public string FormatSummaryLabel => SelectedFormat switch
    {
        GameFormat.CashGame => $"Cash Game · {SelectedStackDepth}bb",
        GameFormat.Mtt => $"MTT · {SelectedStackDepth}bb",
        GameFormat.Expresso => $"Expresso · {SelectedStackDepth}bb",
        _ => $"{SelectedStackDepth}bb"
    };

    public IReadOnlyList<int> AvailableStackDepths
    {
        get => _availableStackDepths;
        private set => SetProperty(ref _availableStackDepths, value);
    }

    public int SelectedStackDepth
    {
        get => _selectedStackDepth;
        set
        {
            if (SetProperty(ref _selectedStackDepth, value))
            {
                OnPropertyChanged(nameof(FormatSummaryLabel));
                RefreshStackDepthOptions();
                RefreshAllLinkedPlayers();
            }
        }
    }

    public PlayerSlotViewModel? SelectedPlayer
    {
        get => _selectedPlayer;
        set
        {
            if (SetProperty(ref _selectedPlayer, value))
            {
                foreach (var p in Players)
                {
                    p.IsTarget = ReferenceEquals(p, value);
                }

                OnPropertyChanged(nameof(TargetPlayerHeader));
                OnPropertyChanged(nameof(ActivePlayerMatrix));
                UpdateActivePlayerPreview(resetHistory: true);
            }
        }
    }

    public string TargetPlayerHeader =>
        SelectedPlayer is null ? "Aucun joueur" : $"Cible : {SelectedPlayer.DisplayName}";

    public string BoardText
    {
        get => _boardText;
        set
        {
            if (SetProperty(ref _boardText, value))
            {
                UpdateCardRemoval();
                OnPropertyChanged(nameof(BoardSlots));
                OnPropertyChanged(nameof(FlopSlots));
                OnPropertyChanged(nameof(TurnSlot));
                OnPropertyChanged(nameof(RiverSlot));
                ScheduleEquityCalculation();
            }
        }
    }

    public IReadOnlyList<BoardCardSlotViewModel> BoardSlots => BoardCardSlotViewModel.BuildSlots(BoardText);
    public IReadOnlyList<BoardCardSlotViewModel> FlopSlots => BoardSlots.Take(3).ToArray();
    public BoardCardSlotViewModel TurnSlot => BoardSlots[3];
    public BoardCardSlotViewModel RiverSlot => BoardSlots[4];

    public string DeadCardsText
    {
        get => _deadCardsText;
        set
        {
            if (SetProperty(ref _deadCardsText, value))
            {
                OnPropertyChanged(nameof(DeadCardsList));
                OnPropertyChanged(nameof(DeadCardSlots));
                OnPropertyChanged(nameof(HasDeadCards));
                OnPropertyChanged(nameof(CanAddDeadCard));
                OnPropertyChanged(nameof(DeadCardsSummaryText));
                UpdateCardRemoval();
                ScheduleEquityCalculation();
            }
        }
    }

    public IReadOnlyList<Card> DeadCardsList
    {
        get
        {
            try { return Card.ParseCards(DeadCardsText); } catch { return []; }
        }
    }

    public IReadOnlyList<BoardCardSlotViewModel> DeadCardSlots => BoardCardSlotViewModel.BuildDynamicCards(DeadCardsText, 6);
    public bool HasDeadCards => DeadCardsList.Count > 0;
    public bool CanAddDeadCard => DeadCardSlots.Count < 6;

    private void RemoveDeadCard(BoardCardSlotViewModel? slot)
    {
        if (slot?.CardValue is not Card card) return;
        DeadCardsText = string.Join(" ", DeadCardsList.Where(c => c != card).Select(c => c.ToString()));
    }

    public string DeadCardsSummaryText =>
        DeadCardsList.Count == 0
            ? "Cartes mortes : aucune"
            : $"Cartes mortes · {DeadCardsList.Count} : {string.Join(" ", DeadCardsList)}";

    public string BoardError { get => _boardError; private set => SetProperty(ref _boardError, value); }
    public bool IsCalculating { get => _isCalculating; private set => SetProperty(ref _isCalculating, value); }

    public string SelectedPresetCategory
    {
        get => _selectedPresetCategory;
        set
        {
            if (SetProperty(ref _selectedPresetCategory, value))
            {
                RefreshPresets();
            }
        }
    }

    public string QuickSaveName { get => _quickSaveName; set => SetProperty(ref _quickSaveName, value); }
    public string QuickSaveCategory { get => _quickSaveCategory; set => SetProperty(ref _quickSaveCategory, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

    public JsonRangeRepository Repository => _repository;
    public AutoRangeLibrary AutoLibrary => _autoLibrary;

    public IReadOnlyDictionary<Card, string> GetAllocatedCardsForEquitE(string? excludeOwner)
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

        foreach (var p in Players)
        {
            if (string.Equals(excludeOwner, p.ShortBadge, StringComparison.Ordinal)) continue;
            if (p.IsExactHandMode)
            {
                foreach (var c in p.ExactCards) map.TryAdd(c, p.ShortBadge);
            }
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

    public void ReloadSavedRanges()
    {
        SavedRanges.Clear();
        foreach (var item in _repository.LoadAll())
        {
            SavedRanges.Add(new SavedRangeItemViewModel(item));
        }
    }

    public void HandleSpaceShortcut()
    {
        if (IsFlopEMode)
        {
            Postflop.DrawRandomBoardStep();
        }
        else
        {
            DrawRandomBoardStep();
        }
    }

    public void HandleEscapeShortcut()
    {
        if (IsFlopEMode)
        {
            Postflop.HandleEscape();
        }
        else
        {
            BoardText = string.Empty;
        }
    }

    public void HandleUndoShortcut()
    {
        if (IsFlopEMode) Postflop.MatrixController.Undo();
        else ActivePlayerMatrix.Undo();
    }

    public void HandleRedoShortcut()
    {
        if (IsFlopEMode) Postflop.MatrixController.Redo();
        else ActivePlayerMatrix.Redo();
    }

    private void ScheduleEquityCalculation()
    {
        if (!_suppressAutoRecalc)
        {
            _ = CalculateEquityAsync();
        }
    }

    public async Task CalculateEquityAsync()
    {
        _calcCts?.Cancel();
        _calcCts?.Dispose();
        _calcCts = new CancellationTokenSource();
        var token = _calcCts.Token;

        if (!TryBuildInputs(out var ranges, out var boardCards, out var deadCards, out string? error))
        {
            foreach (var p in Players) p.ClearResult();
            StatusText = error ?? "Vérifiez les entrées.";
            return;
        }

        IsCalculating = true;
        var sw = Stopwatch.StartNew();

        try
        {
            // Short coalesce window keeps rapid red/blue dual-slider drags completely fluid
            await Task.Delay(20, token);

            var result = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return EquityCalculator.Calculate(
                    ranges!,
                    boardCards,
                    deadCards,
                    new EquityOptions
                    {
                        MonteCarloSamples = EquitEMonteCarloSamples,
                        ExactRunoutThreshold = EquitEExactRunoutThreshold,
                        UseParallel = true
                    },
                    token);
            }, token);

            if (token.IsCancellationRequested) return;

            sw.Stop();
            for (int i = 0; i < Players.Count && i < result.Players.Count; i++)
            {
                Players[i].ApplyEquityResult(result.Players[i]);
            }

            string modeLabel = result.Mode == CalculationMode.Exact
                ? "Énumération exacte · moins de 1 000 000 runouts"
                : "Monte Carlo · 1 000 000 itérations";

            StatusText = $"{FormatSummaryLabel} · {modeLabel} · {result.RunoutsEvaluated:N0} runouts · {sw.ElapsedMilliseconds} ms";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            foreach (var p in Players) p.ClearResult();
            StatusText = $"Erreur : {ex.Message}";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsCalculating = false;
            }
        }
    }

    private void OnPlayerRangeChanged(PlayerSlotViewModel player)
    {
        UpdateCardRemoval();
        if (!Players.Any(p => p.Matrix.IsDragPainting))
        {
            ScheduleEquityCalculation();
        }
    }

    private void OnPlayerPositionSelected(PlayerSlotViewModel player, string position)
    {
        if (player.IsExactHandMode)
        {
            // Keep exact 2 cards intact and only update contextual position backup range
            string backup = _autoLibrary.ResolveStandardPositionRangeText(SelectedFormat, SelectedStackDepth, position);
            player.UpdateSavedPositionRangeBackup(backup);
            if (ReferenceEquals(player, SelectedPlayer))
            {
                ActivePlayerMatrix.UpdateTitleOnly($"Matrice — {player.DisplayName} · {player.ModeBadgeText}");
            }
            return;
        }

        player.LoadStandardPositionRange(SelectedFormat, SelectedStackDepth, _autoLibrary);
    }

    private void RefreshAllLinkedPlayers()
    {
        _suppressAutoRecalc = true;
        try
        {
            foreach (var player in Players)
            {
                player.ConfigurePositions(SelectedFormat);
                if (!player.IsExactHandMode && !player.IsPositionCustomized)
                {
                    player.LoadStandardPositionRange(SelectedFormat, SelectedStackDepth, _autoLibrary);
                }
            }
        }
        finally
        {
            _suppressAutoRecalc = false;
        }

        UpdateCardRemoval();
        UpdateActivePlayerPreview(resetHistory: false);
        ScheduleEquityCalculation();
    }

    private void RefreshStackDepthOptions()
    {
        StackDepthOptions.Clear();
        foreach (int bb in AvailableStackDepths)
        {
            StackDepthOptions.Add(new StackDepthItemViewModel(bb, bb == SelectedStackDepth));
        }
    }

    private void DrawRandomBoardStep()
    {
        Card[] current = [];
        try { current = Card.ParseCards(BoardText); } catch { current = []; }

        var blocked = GetBlockedCardsForBoard();
        var next = BoardGenerator.DrawRandomStep(current, blocked);
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    private void DrawRandomFlop()
    {
        var next = BoardGenerator.DrawRandomFlop(GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    private void DrawRandomTurn()
    {
        Card[] current = [];
        try { current = Card.ParseCards(BoardText); } catch { current = []; }
        var next = BoardGenerator.DrawRandomTurn(current, GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    private void DrawRandomRiver()
    {
        Card[] current = [];
        try { current = Card.ParseCards(BoardText); } catch { current = []; }
        var next = BoardGenerator.DrawRandomRiver(current, GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    private void DrawFullBoard()
    {
        Card[] current = [];
        try { current = Card.ParseCards(BoardText); } catch { current = []; }
        var next = BoardGenerator.DrawFullBoard(current, GetBlockedCardsForBoard());
        BoardText = string.Join(" ", next.Select(c => c.ToString()));
    }

    private void ApplyBoardPreset(BoardPreset? preset)
    {
        if (preset is null) return;
        try
        {
            var sample = BoardGenerator.DrawRandomFlopForPreset(preset.Id, GetBlockedCardsForBoard());
            BoardText = string.Join(" ", sample.Select(c => c.ToString()));
        }
        catch (Exception ex)
        {
            BoardError = ex.Message;
        }
    }

    private Card[] GetBlockedCardsForBoard()
    {
        var list = new List<Card>(16);
        try { list.AddRange(Card.ParseCards(DeadCardsText)); } catch { }

        foreach (var p in Players)
        {
            if (p.IsExactHandMode)
            {
                foreach (var c in p.ExactCards)
                {
                    if (!list.Contains(c)) list.Add(c);
                }
            }
        }

        return [.. list];
    }

    private CardMask GetBlockedCardMaskForPlayer(PlayerSlotViewModel targetPlayer)
    {
        ulong mask = 0;
        try { foreach (var c in Card.ParseCards(BoardText)) mask |= c.Mask; } catch { }
        try { foreach (var c in Card.ParseCards(DeadCardsText)) mask |= c.Mask; } catch { }

        foreach (var p in Players)
        {
            if (p.IsExactHandMode && !ReferenceEquals(p, targetPlayer))
            {
                foreach (var c in p.ExactCards) mask |= c.Mask;
            }
        }

        return new CardMask(mask);
    }

    private CardMask GetBlockedCardMaskForActivePlayer() =>
        SelectedPlayer is not null ? GetBlockedCardMaskForPlayer(SelectedPlayer) : CardMask.Empty;

    private void SendActivePlayerToPostflop()
    {
        if (SelectedPlayer is not null && SelectedPlayer.IsValid)
        {
            if (SelectedPlayer.IsExactHandMode && SelectedPlayer.ExactCards.Count == 2)
            {
                Postflop.SetExactHand(SelectedPlayer.ExactCards);
            }
            else
            {
                Postflop.IsExactHandMode = false;
                Postflop.RangeText = SelectedPlayer.RangeText;
            }
        }

        if (!string.IsNullOrWhiteSpace(BoardText))
        {
            Postflop.BoardText = BoardText;
        }

        ActiveSection = AppSection.FlopE;
    }

    private void UpdateActivePlayerPreview(bool resetHistory)
    {
        SelectedPlayer?.SyncMatrix(resetHistory);
    }

    private void AddPlayer()
    {
        if (Players.Count >= 4) return;

        var available = AutoRangeLibrary.GetStandardPositions(SelectedFormat);
        var used = Players.Select(p => p.SelectedPosition).ToHashSet(StringComparer.Ordinal);
        string[] order = ["CO", "HJ", "UTG", "SB", "BTN", "BB"];
        string nextPos = order.FirstOrDefault(p => available.Contains(p) && !used.Contains(p)) ?? available[0];

        _suppressAutoRecalc = true;
        var slot = AddPlayerInternal("TT+, AJs+, KQo");
        slot.ConfigurePositions(SelectedFormat, nextPos);
        slot.LoadStandardPositionRange(SelectedFormat, SelectedStackDepth, _autoLibrary);
        _suppressAutoRecalc = false;

        RefreshPlayerRemoveFlags();
        AddPlayerCommand.RaiseCanExecuteChanged();
        UpdateCardRemoval();
        ScheduleEquityCalculation();
    }

    private void RemovePlayer(PlayerSlotViewModel? player)
    {
        if (player is null || Players.Count <= 2) return;
        int idx = Players.IndexOf(player);
        if (idx < 0) return;

        Players.RemoveAt(idx);
        for (int i = 0; i < Players.Count; i++)
        {
            Players[i].Index = i;
        }

        if (ReferenceEquals(SelectedPlayer, player))
        {
            SelectedPlayer = Players[Math.Clamp(idx - 1, 0, Players.Count - 1)];
        }

        RefreshPlayerRemoveFlags();
        AddPlayerCommand.RaiseCanExecuteChanged();
        UpdateCardRemoval();
        ScheduleEquityCalculation();
    }

    private void RefreshPlayerRemoveFlags()
    {
        bool canRemove = Players.Count > 2;
        foreach (var p in Players)
        {
            p.CanRemove = canRemove;
        }
    }

    private PlayerSlotViewModel AddPlayerInternal(string initialRange)
    {
        var slot = new PlayerSlotViewModel(
            Players.Count,
            initialRange,
            OnPlayerRangeChanged,
            OnPlayerPositionSelected,
            GetBlockedCardMaskForPlayer,
            ScheduleEquityCalculation);
        slot.Matrix.OpenLibraryRequested += _ => PlayerLibraryRequested?.Invoke(slot);
        Players.Add(slot);
        RefreshPlayerRemoveFlags();
        return slot;
    }

    private void ApplyPreset(PresetItemViewModel? preset)
    {
        if (preset is null || SelectedPlayer is null) return;
        SelectedPlayer.ApplyManualRangeEdit(preset.RangeText);
        StatusText = $"Range prédéfinie « {preset.Name} » appliquée à {SelectedPlayer.DisplayName}.";
    }

    private void ApplySavedRange(SavedRangeItemViewModel? item)
    {
        if (item is null || SelectedPlayer is null) return;
        SelectedPlayer.ApplyManualRangeEdit(item.RangeText);
        StatusText = $"Range « {item.Name} » appliquée à {SelectedPlayer.DisplayName}.";
    }

    private void DeleteSavedRange(SavedRangeItemViewModel? item)
    {
        if (item is not null && _repository.Delete(item.Id))
        {
            ReloadSavedRanges();
            StatusText = $"Range « {item.Name} » supprimée.";
        }
    }

    private void QuickSaveActiveRange()
    {
        if (SelectedPlayer is null) return;

        if (string.IsNullOrWhiteSpace(QuickSaveName))
        {
            StatusText = "Saisissez un nom pour enregistrer la range.";
            return;
        }

        if (!SelectedPlayer.IsValid || SelectedPlayer.ParsedRange.IsEmpty)
        {
            StatusText = "La range du joueur sélectionné est vide ou invalide.";
            return;
        }

        try
        {
            var saved = _repository.Save(QuickSaveName, SelectedPlayer.RangeText, QuickSaveCategory);
            QuickSaveName = string.Empty;
            ReloadSavedRanges();
            StatusText = $"Range « {saved.Name} » enregistrée et prête à être réutilisée.";
        }
        catch (Exception ex)
        {
            StatusText = $"Erreur d'enregistrement : {ex.Message}";
        }
    }

    private void RefreshPresets()
    {
        FilteredPresets.Clear();
        foreach (var preset in PresetRanges.All)
        {
            if (SelectedPresetCategory != "Toutes" && preset.Category != SelectedPresetCategory) continue;
            FilteredPresets.Add(new PresetItemViewModel(preset, PercentageFormatter.Format(preset.Percentage)));
        }
    }

    private void UpdateCardRemoval()
    {
        CardMask deadMask = CardMask.Empty;
        try
        {
            var board = Card.ParseCards(BoardText);
            if (board.Length > 5)
            {
                BoardError = "Le board ne peut pas dépasser 5 cartes.";
                return;
            }

            var dead = Card.ParseCards(DeadCardsText);
            var bMask = CardMask.FromCards(board);
            var dMask = CardMask.FromCards(dead);
            if (bMask.Overlaps(dMask))
            {
                BoardError = "Le board et les cartes mortes se chevauchent.";
                return;
            }

            deadMask = bMask | dMask;

            // Verify exact hand cards don't overlap board, dead cards, or each other
            var seenExact = new Dictionary<Card, string>();
            foreach (var p in Players)
            {
                if (!p.IsExactHandMode) continue;
                foreach (var c in p.ExactCards)
                {
                    if (bMask.Contains(c))
                    {
                        BoardError = $"Conflit de carte : {c} est à la fois dans {p.DisplayName} et sur le board.";
                        return;
                    }
                    if (dMask.Contains(c))
                    {
                        BoardError = $"Conflit de carte : {c} est à la fois dans {p.DisplayName} et dans les cartes mortes.";
                        return;
                    }
                    if (seenExact.TryGetValue(c, out string? other))
                    {
                        BoardError = $"Conflit de carte : {c} est assignée à {other} et à {p.DisplayName}.";
                        return;
                    }
                    seenExact[c] = p.DisplayName;
                }
            }

            BoardError = string.Empty;
        }
        catch (Exception ex)
        {
            BoardError = ex.Message;
        }

        // Apply strict per-player card removal including other players' exact hands!
        foreach (var p in Players)
        {
            var playerDead = deadMask;
            foreach (var other in Players)
            {
                if (!ReferenceEquals(other, p) && other.IsExactHandMode)
                {
                    playerDead |= other.ExactHandMask;
                }
            }

            p.UpdateBoardRemoval(playerDead);
        }
    }

    private bool CanCalculate() =>
        Players.Count >= 2 &&
        string.IsNullOrEmpty(BoardError) &&
        Players.All(p => p.IsValid && !p.ParsedRange.IsEmpty && (!p.IsExactHandMode || p.ExactCards.Count == 2));

    private bool TryBuildInputs(
        out HandRange[]? ranges,
        out Card[]? boardCards,
        out Card[]? deadCards,
        out string? error)
    {
        ranges = null;
        boardCards = null;
        deadCards = null;

        if (!string.IsNullOrEmpty(BoardError))
        {
            error = BoardError;
            return false;
        }

        try
        {
            boardCards = Card.ParseCards(BoardText);
            deadCards = Card.ParseCards(DeadCardsText);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }

        var list = new HandRange[Players.Count];
        for (int i = 0; i < Players.Count; i++)
        {
            if (Players[i].IsExactHandMode && Players[i].ExactCards.Count != 2)
            {
                error = $"{Players[i].DisplayName} : sélectionnez 2 cartes exactes.";
                return false;
            }

            if (!Players[i].IsValid || Players[i].ParsedRange.IsEmpty)
            {
                error = $"{Players[i].DisplayName} : range vide ou invalide.";
                return false;
            }

            list[i] = Players[i].ParsedRange;
        }

        ranges = list;
        error = null;
        return true;
    }
}

public sealed class RelayCommand<T> : System.Windows.Input.ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => System.Windows.Input.CommandManager.RequerySuggested += value;
        remove => System.Windows.Input.CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute is null || _canExecute(ConvertParam(parameter));
    public void Execute(object? parameter) => _execute(ConvertParam(parameter));

    private static T? ConvertParam(object? parameter)
    {
        if (parameter is T typed) return typed;
        if (parameter is not null && typeof(T) == typeof(int) && int.TryParse(parameter.ToString(), out int parsed))
        {
            return (T)(object)parsed;
        }

        return default;
    }
}
