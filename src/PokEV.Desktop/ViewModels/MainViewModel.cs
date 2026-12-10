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

public sealed class MainViewModel : ObservableObject
{
    private readonly JsonRangeRepository _repository;
    private readonly string _autoConfigPath;
    private AutoRangeLibrary _autoLibrary;
    private CancellationTokenSource? _calcCts;

    private bool _isEquitEMode;
    private bool _isCompactLayout;
    private GameFormat _selectedFormat = GameFormat.CashGame;
    private IReadOnlyList<int> _availableStackDepths = [10, 25, 50, 100];
    private int _selectedStackDepth = 100;

    private PlayerSlotViewModel? _selectedPlayer;
    private string _boardText = string.Empty;
    private string _deadCardsText = string.Empty;
    private string _boardError = string.Empty;
    private string _statusText = "Prêt — choisissez vos ranges ou utilisez le mode Automatique.";
    private bool _autoCalculate = true;
    private bool _isCalculating;
    private int _selectedSampleCount = 300_000;
    private string _selectedPresetCategory = "Toutes";
    private string _quickSaveName = string.Empty;
    private string _quickSaveCategory = "Mes ranges";
    private bool _suppressActiveMatrixSync;

    public MainViewModel(
        JsonRangeRepository? repository = null,
        string? autoConfigPath = null,
        bool runInitialCalculation = true)
    {
        _repository = repository ?? new JsonRangeRepository();
        _autoConfigPath = autoConfigPath ?? Path.Combine(AppContext.BaseDirectory, "Config", "auto_ranges.json");
        _autoLibrary = AutoRangeLibrary.LoadOrCreateDefault(_autoConfigPath);

        Players = new ObservableCollection<PlayerSlotViewModel>();
        SavedRanges = new ObservableCollection<SavedRangeItemViewModel>();
        FilteredPresets = new ObservableCollection<PresetItemViewModel>();
        StackDepthOptions = new ObservableCollection<StackDepthItemViewModel>();
        BoardPresets = PresetBoards.All;

        ActivePlayerMatrix = new InteractiveMatrixViewModel();
        ActivePlayerMatrix.AttachEditorTarget(OnActivePlayerMatrixEdited);
        ActivePlayerMatrix.AttachBlockedCardsProvider(GetBlockedCardMaskForActivePlayer);
        ActivePlayerMatrix.PaintStrokeCompleted += () =>
        {
            if (AutoCalculate)
            {
                _ = CalculateEquityAsync();
            }
        };
        Postflop = new PostflopAnalyzerViewModel();

        PresetCategories =
        [
            "Toutes",
            .. PresetRanges.All.Select(p => p.Category).Distinct()
        ];

        SampleCountOptions = [100_000, 300_000, 1_000_000];

        SwitchToFlopECommand = new RelayCommand(() => IsEquitEMode = false);
        SwitchToEquitECommand = new RelayCommand(() => IsEquitEMode = true);
        SelectFormatCommand = new RelayCommand<string>(s =>
        {
            if (Enum.TryParse<GameFormat>(s, out var fmt))
            {
                SelectedFormat = fmt;
            }
        });
        SelectStackDepthCommand = new RelayCommand<int>(bb => SelectedStackDepth = bb);
        ReloadAutoConfigCommand = new RelayCommand(ReloadAutoConfig);
        SendActiveToPostflopCommand = new RelayCommand(SendActivePlayerToPostflop);

        CalculateCommand = new RelayCommand(() => _ = CalculateEquityAsync(), CanCalculate);
        AddPlayerCommand = new RelayCommand(AddPlayer, () => Players.Count < 6);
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

        var p1 = AddPlayerInternal("TT+, AJs+, KQo, 50%:A5s", isAutoMode: true);
        p1.ConfigureAutoOptions(SelectedFormat, "CO", "Open Raise Standard");
        p1.ApplyAutoRange(SelectedFormat, SelectedStackDepth, _autoLibrary);

        var p2 = AddPlayerInternal("99+, AQs+, AKo", isAutoMode: true);
        p2.ConfigureAutoOptions(SelectedFormat, "BB", "Defend BB");
        p2.ApplyAutoRange(SelectedFormat, SelectedStackDepth, _autoLibrary);

        SelectedPlayer = Players[0];

        RefreshPresets();
        RefreshStackDepthOptions();
        ReloadSavedRanges();
        UpdateCardRemoval();
        UpdateActivePlayerPreview(resetHistory: true);

        if (runInitialCalculation)
        {
            _ = CalculateEquityAsync();
        }
    }

    public ObservableCollection<PlayerSlotViewModel> Players { get; }
    public ObservableCollection<PresetItemViewModel> FilteredPresets { get; }
    public ObservableCollection<SavedRangeItemViewModel> SavedRanges { get; }
    public ObservableCollection<StackDepthItemViewModel> StackDepthOptions { get; }
    public IReadOnlyList<BoardPreset> BoardPresets { get; }
    public InteractiveMatrixViewModel ActivePlayerMatrix { get; }
    public PostflopAnalyzerViewModel Postflop { get; }
    public IReadOnlyList<string> PresetCategories { get; }
    public IReadOnlyList<int> SampleCountOptions { get; }

    public RelayCommand SwitchToFlopECommand { get; }
    public RelayCommand SwitchToEquitECommand { get; }
    public RelayCommand<string> SelectFormatCommand { get; }
    public RelayCommand<int> SelectStackDepthCommand { get; }
    public RelayCommand ReloadAutoConfigCommand { get; }
    public RelayCommand SendActiveToPostflopCommand { get; }

    public RelayCommand CalculateCommand { get; }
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

    public bool IsEquitEMode
    {
        get => _isEquitEMode;
        set
        {
            if (SetProperty(ref _isEquitEMode, value))
            {
                OnPropertyChanged(nameof(IsFlopEMode));
            }
        }
    }

    public bool IsFlopEMode => !IsEquitEMode;

    public bool IsCompactLayout
    {
        get => _isCompactLayout;
        set
        {
            if (SetProperty(ref _isCompactLayout, value))
            {
                OnPropertyChanged(nameof(IsWideLayout));
            }
        }
    }

    public bool IsWideLayout => !IsCompactLayout;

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
                RefreshAllAutoPlayers();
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
                RefreshAllAutoPlayers();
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
                if (AutoCalculate)
                {
                    _ = CalculateEquityAsync();
                }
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
                if (AutoCalculate)
                {
                    _ = CalculateEquityAsync();
                }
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
    public bool AutoCalculate { get => _autoCalculate; set => SetProperty(ref _autoCalculate, value); }
    public bool IsCalculating { get => _isCalculating; private set => SetProperty(ref _isCalculating, value); }

    public int SelectedSampleCount
    {
        get => _selectedSampleCount;
        set
        {
            if (SetProperty(ref _selectedSampleCount, value) && AutoCalculate)
            {
                _ = CalculateEquityAsync();
            }
        }
    }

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
        int samples = SelectedSampleCount;

        try
        {
            var result = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return EquityCalculator.Calculate(
                    ranges!,
                    boardCards,
                    deadCards,
                    new EquityOptions
                    {
                        MonteCarloSamples = samples,
                        ExactRunoutThreshold = EquityOptions.DefaultExactRunoutThreshold,
                        UseParallel = true
                    });
            }, token);

            if (token.IsCancellationRequested) return;

            sw.Stop();
            for (int i = 0; i < Players.Count && i < result.Players.Count; i++)
            {
                Players[i].ApplyEquityResult(result.Players[i]);
            }

            string modeLabel = result.Mode == CalculationMode.Exact
                ? "Énumération exacte · moins de 50 000 runouts"
                : "Simulation Monte Carlo";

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
            IsCalculating = false;
        }
    }

    private void OnActivePlayerMatrixEdited(string newRangeText)
    {
        if (SelectedPlayer is null) return;

        _suppressActiveMatrixSync = true;
        SelectedPlayer.ApplyManualRangeEdit(newRangeText);
        _suppressActiveMatrixSync = false;

        // Refresh title badge ("CO Open (Personnalisé)") without resetting undo stack
        ActivePlayerMatrix.DisplayEditableRange(
            SelectedPlayer.ParsedRange,
            newRangeText,
            $"Aperçu — {SelectedPlayer.DisplayName} · {SelectedPlayer.ModeBadgeText}",
            recordHistory: false);
    }

    private void OnPlayerRangeChanged(PlayerSlotViewModel player)
    {
        UpdateCardRemoval();
        if (ReferenceEquals(player, SelectedPlayer) && !_suppressActiveMatrixSync)
        {
            UpdateActivePlayerPreview(resetHistory: false);
        }

        if (AutoCalculate && !ActivePlayerMatrix.IsDragPainting)
        {
            _ = CalculateEquityAsync();
        }
    }

    private void OnPlayerAutoSelectionChanged(PlayerSlotViewModel player)
    {
        player.ApplyAutoRange(SelectedFormat, SelectedStackDepth, _autoLibrary);
    }

    private void RefreshAllAutoPlayers()
    {
        foreach (var player in Players)
        {
            player.ConfigureAutoOptions(SelectedFormat);
            if (player.IsAutoMode)
            {
                player.ApplyAutoRange(SelectedFormat, SelectedStackDepth, _autoLibrary);
            }
        }
    }

    private void RefreshStackDepthOptions()
    {
        StackDepthOptions.Clear();
        foreach (int bb in AvailableStackDepths)
        {
            StackDepthOptions.Add(new StackDepthItemViewModel(bb, bb == SelectedStackDepth));
        }
    }

    private void ReloadAutoConfig()
    {
        try
        {
            _autoLibrary = AutoRangeLibrary.LoadOrCreateDefault(_autoConfigPath);
            RefreshAllAutoPlayers();
            StatusText = $"Configuration rechargée depuis {_autoConfigPath}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Erreur chargement JSON : {ex.Message}";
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

    private CardMask GetBlockedCardMaskForActivePlayer()
    {
        ulong mask = 0;
        try { foreach (var c in Card.ParseCards(BoardText)) mask |= c.Mask; } catch { }
        try { foreach (var c in Card.ParseCards(DeadCardsText)) mask |= c.Mask; } catch { }

        foreach (var p in Players)
        {
            if (p.IsExactHandMode && !ReferenceEquals(p, SelectedPlayer))
            {
                foreach (var c in p.ExactCards) mask |= c.Mask;
            }
        }

        return new CardMask(mask);
    }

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

        IsEquitEMode = false;
    }

    private void UpdateActivePlayerPreview(bool resetHistory)
    {
        if (SelectedPlayer is null)
        {
            ActivePlayerMatrix.DisplayEditableRange(HandRange.Empty, string.Empty, "Matrice 13×13");
            return;
        }

        if (resetHistory)
        {
            ActivePlayerMatrix.ResetHistory(SelectedPlayer.RangeText);
        }

        ActivePlayerMatrix.DisplayEditableRange(
            SelectedPlayer.ParsedRange,
            SelectedPlayer.RangeText,
            $"Matrice — {SelectedPlayer.DisplayName} · {SelectedPlayer.ModeBadgeText}",
            recordHistory: false);

        if (ActivePlayerMatrix.IsComboPopoverOpen)
        {
            ActivePlayerMatrix.RefreshComboPopoverStates();
        }
    }

    private void AddPlayer()
    {
        if (Players.Count >= 6) return;

        var slot = AddPlayerInternal("random", isAutoMode: false);
        slot.ConfigureAutoOptions(SelectedFormat);
        AddPlayerCommand.RaiseCanExecuteChanged();
        if (AutoCalculate) _ = CalculateEquityAsync();
    }

    private PlayerSlotViewModel AddPlayerInternal(string initialRange, bool isAutoMode)
    {
        var slot = new PlayerSlotViewModel(
            Players.Count,
            initialRange,
            OnPlayerRangeChanged,
            OnPlayerAutoSelectionChanged,
            isAutoMode);
        Players.Add(slot);
        return slot;
    }

    private void RemovePlayer(PlayerSlotViewModel? player)
    {
        if (player is null || Players.Count <= 2) return;

        bool wasSelected = ReferenceEquals(SelectedPlayer, player);
        Players.Remove(player);
        for (int i = 0; i < Players.Count; i++)
        {
            Players[i].Index = i;
            Players[i].ConfigureAutoOptions(SelectedFormat);
        }

        if (wasSelected) SelectedPlayer = Players[0];

        AddPlayerCommand.RaiseCanExecuteChanged();
        if (AutoCalculate) _ = CalculateEquityAsync();
    }

    private void ApplyPreset(PresetItemViewModel? preset)
    {
        if (preset is null || SelectedPlayer is null) return;
        SelectedPlayer.IsExactHandMode = false;
        SelectedPlayer.IsAutoMode = false;
        SelectedPlayer.RangeText = preset.RangeText;
        StatusText = $"Range prédéfinie « {preset.Name} » appliquée à {SelectedPlayer.DisplayName}.";
    }

    private void ApplySavedRange(SavedRangeItemViewModel? item)
    {
        if (item is null || SelectedPlayer is null) return;
        SelectedPlayer.IsExactHandMode = false;
        SelectedPlayer.IsAutoMode = false;
        SelectedPlayer.RangeText = item.RangeText;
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
