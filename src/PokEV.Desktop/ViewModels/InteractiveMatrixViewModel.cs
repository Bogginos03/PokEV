using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

/// <summary>
/// Interactive 13x13 matrix controller supporting real-time click/drag painting,
/// Ctrl+Arrow slice preview, dual-handle 0%-100% strength interval,
/// Shift+Wheel weight adjustment, Shift+Drag weight copy, exact suit-combo popover,
/// and Undo/Redo history.
/// </summary>
public sealed class InteractiveMatrixViewModel : ObservableObject
{
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();

    private Action<string>? _onRangeEdited;
    private Func<CardMask>? _getBlockedCards;
    private Func<Combo, bool>? _isComboInActiveFilter;
    private Action<IReadOnlyList<Combo>, bool>? _setCombosInActiveFilter;
    private Func<Color?>? _getActiveFilterColor;
    private HandRange _currentRange = HandRange.Empty;
    private HandRange _editableBaseRange = HandRange.Empty;
    private string _currentRangeText = string.Empty;
    private string _title = "Matrice 13×13";
    private string _summaryText = "0 combos · 0.000 %";
    private string _pairsStat = "0 · 0.000 %";
    private string _suitedStat = "0 · 0.000 %";
    private string _offsuitStat = "0 · 0.000 %";
    private double _brushWeightPercent = 100.0;
    private double _strengthMinPercent;
    private double _strengthMaxPercent = 20.0;
    private double _dragPaintWeight = 1.0;
    private string? _pendingUndoSnapshot;
    private MatrixCellViewModel? _lastWheelUndoCell;
    private MatrixCellViewModel? _shiftCopyAnchor;
    private double _shiftCopyWeight;
    private bool _suppressSliderCallback;
    private bool _isReadOnlyOverlay;
    private bool _isFilterPaintMode;
    private bool _isDragPainting;
    private Action<MatrixCellViewModel, bool, bool>? _onFilterPaint;
    private MatrixCellViewModel? _activePopoverCell;
    private bool _isComboPopoverOpen;
    private string _comboPopoverTitle = string.Empty;
    private string _comboPopoverSubtitle = string.Empty;
    private int _comboPopoverColumns = 3;

    public InteractiveMatrixViewModel()
    {
        Cells = new ObservableCollection<MatrixCellViewModel>();
        for (int r = 0; r < HandMatrix.Size; r++)
        {
            for (int c = 0; c < HandMatrix.Size; c++)
            {
                Cells.Add(new MatrixCellViewModel(r, c));
            }
        }

        SetBrushWeightCommand = new RelayCommand<string>(s =>
        {
            if (double.TryParse(s, out double pct))
            {
                BrushWeightPercent = pct;
            }
        });
        UndoCommand = new RelayCommand(Undo, () => CanUndo);
        RedoCommand = new RelayCommand(Redo, () => CanRedo);
        SelectAllCommand = new RelayCommand(SelectAll);
        AddPocketPairsCommand = new RelayCommand(AddPocketPairs);
        AddBroadwayCommand = new RelayCommand(AddBroadway);
        AddSuitedCommand = new RelayCommand(AddSuited);
        ClearCommand = new RelayCommand(ClearAll);
        PreciseCombos = new ObservableCollection<PreciseComboItemViewModel>();
        TogglePreciseComboCommand = new RelayCommand<PreciseComboItemViewModel>(TogglePreciseCombo);
        SelectAllPreciseCombosCommand = new RelayCommand(SelectAllPreciseCombos);
        ClearAllPreciseCombosCommand = new RelayCommand(ClearAllPreciseCombos);
        CloseComboPopoverCommand = new RelayCommand(() => IsComboPopoverOpen = false);
    }

    public event Action<MatrixCellViewModel?>? HoveredCellChanged;
    public event Action? PaintStrokeCompleted;

    public bool IsDragPainting => _isDragPainting;

    public ObservableCollection<MatrixCellViewModel> Cells { get; }
    public ObservableCollection<PreciseComboItemViewModel> PreciseCombos { get; }

    public bool IsComboPopoverOpen
    {
        get => _isComboPopoverOpen;
        set
        {
            if (SetProperty(ref _isComboPopoverOpen, value) && !value)
            {
                _activePopoverCell = null;
            }
        }
    }

    public string ComboPopoverTitle
    {
        get => _comboPopoverTitle;
        private set => SetProperty(ref _comboPopoverTitle, value);
    }

    public string ComboPopoverSubtitle
    {
        get => _comboPopoverSubtitle;
        private set => SetProperty(ref _comboPopoverSubtitle, value);
    }

    public int ComboPopoverColumns
    {
        get => _comboPopoverColumns;
        private set => SetProperty(ref _comboPopoverColumns, value);
    }

    public RelayCommand<string> SetBrushWeightCommand { get; }
    public RelayCommand UndoCommand { get; }
    public RelayCommand RedoCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand AddPocketPairsCommand { get; }
    public RelayCommand AddBroadwayCommand { get; }
    public RelayCommand AddSuitedCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand<PreciseComboItemViewModel> TogglePreciseComboCommand { get; }
    public RelayCommand SelectAllPreciseCombosCommand { get; }
    public RelayCommand ClearAllPreciseCombosCommand { get; }
    public RelayCommand CloseComboPopoverCommand { get; }

    public bool CanUndo => !IsReadOnlyOverlay && _undoStack.Count > 0;
    public bool CanRedo => !IsReadOnlyOverlay && _redoStack.Count > 0;

    public bool IsReadOnlyOverlay
    {
        get => _isReadOnlyOverlay;
        private set
        {
            if (SetProperty(ref _isReadOnlyOverlay, value))
            {
                OnPropertyChanged(nameof(CanEdit));
                OnPropertyChanged(nameof(CanUndo));
                OnPropertyChanged(nameof(CanRedo));
            }
        }
    }

    public bool IsFilterPaintMode
    {
        get => _isFilterPaintMode;
        set
        {
            if (SetProperty(ref _isFilterPaintMode, value))
            {
                OnPropertyChanged(nameof(IsRangeEditMode));
            }
        }
    }

    public bool IsRangeEditMode
    {
        get => !IsFilterPaintMode;
        set
        {
            if (value == IsFilterPaintMode)
            {
                IsFilterPaintMode = !value;
            }
        }
    }

    public bool CanEdit => !IsReadOnlyOverlay;

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string PairsStat
    {
        get => _pairsStat;
        private set => SetProperty(ref _pairsStat, value);
    }

    public string SuitedStat
    {
        get => _suitedStat;
        private set => SetProperty(ref _suitedStat, value);
    }

    public string OffsuitStat
    {
        get => _offsuitStat;
        private set => SetProperty(ref _offsuitStat, value);
    }

    public double BrushWeightPercent
    {
        get => _brushWeightPercent;
        set => SetProperty(ref _brushWeightPercent, Math.Clamp(value, 0.0, 100.0));
    }

    public double StrengthMinPercent
    {
        get => _strengthMinPercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), 0.0, StrengthMaxPercent);
            if (SetProperty(ref _strengthMinPercent, clamped) && !_suppressSliderCallback && !IsReadOnlyOverlay)
            {
                ApplyStrengthInterval(_strengthMinPercent, _strengthMaxPercent);
            }
        }
    }

    public double StrengthMaxPercent
    {
        get => _strengthMaxPercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), StrengthMinPercent, 100.0);
            if (SetProperty(ref _strengthMaxPercent, clamped) && !_suppressSliderCallback && !IsReadOnlyOverlay)
            {
                ApplyStrengthInterval(_strengthMinPercent, _strengthMaxPercent);
            }
        }
    }

    public string SliderSummaryText =>
        $"{PercentageFormatter.Format(StrengthMinPercent, spaceBeforePercent: false)}–{PercentageFormatter.Format(StrengthMaxPercent, spaceBeforePercent: false)} · {_currentRange.Count:N0} c.";

    public void AttachEditorTarget(Action<string>? onRangeEdited)
    {
        _onRangeEdited = onRangeEdited;
    }

    public void AttachFilterPaintTarget(Action<MatrixCellViewModel, bool, bool>? onFilterPaint)
    {
        _onFilterPaint = onFilterPaint;
    }

    public void AttachBlockedCardsProvider(Func<CardMask>? getBlockedCards)
    {
        _getBlockedCards = getBlockedCards;
    }

    public void AttachFilterComboProvider(
        Func<Combo, bool>? isComboInActiveFilter,
        Action<IReadOnlyList<Combo>, bool>? setCombosInActiveFilter,
        Func<Color?>? getActiveFilterColor)
    {
        _isComboInActiveFilter = isComboInActiveFilter;
        _setCombosInActiveFilter = setCombosInActiveFilter;
        _getActiveFilterColor = getActiveFilterColor;
    }

    public void SetInitialStrengthInterval(double minPercent, double maxPercent)
    {
        _suppressSliderCallback = true;
        _strengthMinPercent = Math.Clamp(Math.Round(minPercent, 1), 0.0, 100.0);
        _strengthMaxPercent = Math.Clamp(Math.Round(maxPercent, 1), _strengthMinPercent, 100.0);
        OnPropertyChanged(nameof(StrengthMinPercent));
        OnPropertyChanged(nameof(StrengthMaxPercent));
        OnPropertyChanged(nameof(SliderSummaryText));
        _suppressSliderCallback = false;
    }

    public void ResetHistory(string initialRangeText)
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _pendingUndoSnapshot = null;
        _lastWheelUndoCell = null;
        _currentRangeText = initialRangeText;
        NotifyHistoryChanged();
    }

    public void DisplayEditableRange(HandRange range, string rangeText, string title, bool recordHistory = false, bool syncSlider = true)
    {
        if (recordHistory && !string.Equals(_currentRangeText, rangeText, StringComparison.Ordinal))
        {
            PushUndo(_currentRangeText);
        }

        IsReadOnlyOverlay = false;
        _lastWheelUndoCell = null;
        _currentRangeText = rangeText;
        _editableBaseRange = RangeParser.TryParse(rangeText, out var parsed) && parsed is not null ? parsed : range;
        UpdateVisualCells(range, title, syncSlider);
    }

    public void DisplayFilteredOverlay(HandRange subset, string title)
    {
        IsReadOnlyOverlay = true;
        UpdateVisualCells(subset, title, syncSlider: false);
    }

    public void DisplayFilterColors(
        HandRange inputRange,
        HandRange editableBaseRange,
        string baseRangeText,
        IReadOnlyDictionary<short, int> comboToFilterIndex,
        IReadOnlyList<Color> filterColors,
        string title,
        bool allowFilterPainting = true)
    {
        IsReadOnlyOverlay = !allowFilterPainting;
        _currentRange = inputRange;
        _editableBaseRange = editableBaseRange;
        _currentRangeText = baseRangeText;
        Title = title;

        double pct = PercentageFormatter.ClampPercent(inputRange.TotalWeight / Combo.TotalCombos * 100.0);
        SummaryText = $"{inputRange.Count:N0} combos · {PercentageFormatter.Format(pct)}";

        int pCount = 0, sCount = 0, oCount = 0;
        double pW = 0, sW = 0, oW = 0;
        foreach (var wc in inputRange.CombosSpan)
        {
            if (wc.Combo.IsPair) { pCount++; pW += wc.Weight; }
            else if (wc.Combo.IsSuited) { sCount++; sW += wc.Weight; }
            else { oCount++; oW += wc.Weight; }
        }

        PairsStat = $"{pCount} · {PercentageFormatter.Format(pW / Combo.TotalCombos * 100.0)}";
        SuitedStat = $"{sCount} · {PercentageFormatter.Format(sW / Combo.TotalCombos * 100.0)}";
        OffsuitStat = $"{oCount} · {PercentageFormatter.Format(oW / Combo.TotalCombos * 100.0)}";

        // Group cell combos per filter color (track both count and weighted sum so partial cells show exact ratio)
        var cellComboCounts = new Dictionary<(int Row, int Col), int[]>();
        var cellComboWeights = new Dictionary<(int Row, int Col), double[]>();
        foreach (var wc in inputRange.CombosSpan)
        {
            var coords = HandMatrix.GetCellCoordinates(wc.Combo);
            if (!cellComboCounts.TryGetValue(coords, out var counts))
            {
                counts = new int[filterColors.Count];
                cellComboCounts[coords] = counts;
                cellComboWeights[coords] = new double[filterColors.Count];
            }

            if (comboToFilterIndex.TryGetValue(wc.Combo.Id, out int fIdx) && (uint)fIdx < (uint)filterColors.Count)
            {
                counts[fIdx]++;
                cellComboWeights[coords][fIdx] += wc.Weight;
            }
        }

        var matrix = HandMatrix.FromRange(inputRange);
        for (int r = 0; r < HandMatrix.Size; r++)
        {
            for (int c = 0; c < HandMatrix.Size; c++)
            {
                var cell = matrix[r, c];
                Color? overrideColor = null;
                bool isDimmedGray = false;

                if (cell.IsSelected && cellComboCounts.TryGetValue((r, c), out var counts))
                {
                    int bestIdx = -1;
                    int bestCount = 0;
                    for (int i = 0; i < counts.Length; i++)
                    {
                        if (counts[i] > bestCount)
                        {
                            bestCount = counts[i];
                            bestIdx = i;
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        overrideColor = filterColors[bestIdx];
                        double wSum = cellComboWeights[(r, c)][bestIdx];
                        cell = cell with
                        {
                            ActiveCombos = bestCount,
                            TotalWeight = wSum,
                            AverageWeight = wSum / cell.MaxCombos,
                            IsUniform = bestCount == cell.MaxCombos && cell.IsUniform
                        };
                    }
                    else
                    {
                        isDimmedGray = true;
                    }
                }

                Cells[r * HandMatrix.Size + c].UpdateFromCell(cell, overrideColor, isDimmedGray, isFilterMode: true);
            }
        }

        OnPropertyChanged(nameof(SliderSummaryText));
    }

    public void NotifyHoveredCell(MatrixCellViewModel? cell)
    {
        HoveredCellChanged?.Invoke(cell);
    }

    public void BeginSliderGesture()
    {
        if (IsReadOnlyOverlay) return;
        _pendingUndoSnapshot = _currentRangeText;
    }

    public void EndSliderGesture()
    {
        if (_pendingUndoSnapshot is not null && !string.Equals(_pendingUndoSnapshot, _currentRangeText, StringComparison.Ordinal))
        {
            PushUndo(_pendingUndoSnapshot);
        }

        _pendingUndoSnapshot = null;
    }

    public void BeginCellPaint(MatrixCellViewModel cell, bool erase)
    {
        if (IsReadOnlyOverlay || cell.IsOutOfRangeFilterDisabled) return;

        _isDragPainting = true;

        if (IsFilterPaintMode && _onFilterPaint is not null)
        {
            _onFilterPaint(cell, erase, true);
            return;
        }

        _lastWheelUndoCell = null;
        _pendingUndoSnapshot = _currentRangeText;
        if (erase)
        {
            _dragPaintWeight = 0.0;
        }
        else
        {
            double brush = BrushWeightPercent / 100.0;
            bool sameWeightSelected = cell.IsSelected && Math.Abs(cell.AverageWeight - brush) < 0.01;
            _dragPaintWeight = sameWeightSelected ? 0.0 : brush;
        }

        ApplyPaintToCell(cell);
    }

    public void ContinueCellPaint(MatrixCellViewModel cell)
    {
        if (IsReadOnlyOverlay || cell.IsOutOfRangeFilterDisabled) return;

        if (IsFilterPaintMode && _onFilterPaint is not null)
        {
            _onFilterPaint(cell, false, false);
            return;
        }

        ApplyPaintToCell(cell);
    }

    public void EndCellPaint()
    {
        bool wasDragging = _isDragPainting;
        _isDragPainting = false;

        if (_pendingUndoSnapshot is not null && !string.Equals(_pendingUndoSnapshot, _currentRangeText, StringComparison.Ordinal))
        {
            PushUndo(_pendingUndoSnapshot);
        }

        _pendingUndoSnapshot = null;

        if (wasDragging)
        {
            PaintStrokeCompleted?.Invoke();
        }
    }

    public void SelectPlusFromCell(MatrixCellViewModel cell)
    {
        if (IsReadOnlyOverlay) return;

        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        double weight = BrushWeightPercent > 0 ? BrushWeightPercent / 100.0 : 1.0;
        var updated = HandMatrix.SelectPlusRange(_editableBaseRange, cell.Row, cell.Col, weight);
        CommitUpdatedRange(updated);
    }

    public void BeginShiftWeightCopy(MatrixCellViewModel anchor)
    {
        if (IsReadOnlyOverlay) return;

        _shiftCopyAnchor = anchor;
        _shiftCopyWeight = anchor.IsSelected ? Math.Clamp(Math.Round(anchor.AverageWeight, 4), 0.0, 1.0) : 0.0;
        UpdateShiftWeightCopy(anchor);
    }

    public void UpdateShiftWeightCopy(MatrixCellViewModel? target)
    {
        if (_shiftCopyAnchor is null || target is null)
        {
            ClearShiftCopyHighlight();
            return;
        }

        var interval = HandMatrix.GetIntervalCells(
            _shiftCopyAnchor.Row, _shiftCopyAnchor.Col,
            target.Row, target.Col);

        var set = new HashSet<(int, int)>(interval);
        foreach (var cell in Cells)
        {
            bool hit = set.Contains((cell.Row, cell.Col));
            if (cell.IsShiftCopyHighlighted != hit)
            {
                cell.IsShiftCopyHighlighted = hit;
            }
        }
    }

    public void CommitShiftWeightCopy(MatrixCellViewModel? target)
    {
        if (_shiftCopyAnchor is null || IsReadOnlyOverlay)
        {
            CancelShiftWeightCopy();
            return;
        }

        var end = target ?? _shiftCopyAnchor;
        var interval = HandMatrix.GetIntervalCells(
            _shiftCopyAnchor.Row, _shiftCopyAnchor.Col,
            end.Row, end.Col);

        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        var updated = HandMatrix.SetCellsWeight(_editableBaseRange, interval, _shiftCopyWeight);

        ClearShiftCopyHighlight();
        _shiftCopyAnchor = null;
        CommitUpdatedRange(updated);
    }

    public void CancelShiftWeightCopy()
    {
        ClearShiftCopyHighlight();
        _shiftCopyAnchor = null;
    }

    private void ClearShiftCopyHighlight()
    {
        foreach (var cell in Cells)
        {
            if (cell.IsShiftCopyHighlighted)
            {
                cell.IsShiftCopyHighlighted = false;
            }
        }
    }

    public void AdjustCellWeightByStep(MatrixCellViewModel cell, int stepDelta)
    {
        if (IsReadOnlyOverlay || IsFilterPaintMode || cell.IsOutOfRangeFilterDisabled || stepDelta == 0) return;

        if (!ReferenceEquals(_lastWheelUndoCell, cell))
        {
            PushUndo(_currentRangeText);
            _lastWheelUndoCell = cell;
        }

        double current = cell.IsSelected ? cell.AverageWeight : 0.0;
        int nextStep = stepDelta > 0
            ? (int)Math.Floor(current * 10.0 + 1e-6) + stepDelta
            : (int)Math.Ceiling(current * 10.0 - 1e-6) + stepDelta;

        double nextWeight = Math.Clamp(nextStep, 0, 10) / 10.0;
        if (Math.Abs(nextWeight - current) < 1e-6 && ((stepDelta > 0 && current >= 1.0 - 1e-6) || (stepDelta < 0 && current <= 1e-6)))
        {
            return;
        }

        var updated = HandMatrix.SetCellWeight(_editableBaseRange, cell.Row, cell.Col, nextWeight);
        CommitUpdatedRange(updated);
    }

    public void ResetWheelUndoGrouping()
    {
        _lastWheelUndoCell = null;
    }

    public void UpdateCtrlPreview(MatrixCellViewModel? hoveredCell, bool isCtrlDown)
    {
        if (!isCtrlDown || hoveredCell is null || IsReadOnlyOverlay)
        {
            foreach (var cell in Cells)
            {
                if (cell.IsPreviewHighlighted)
                {
                    cell.IsPreviewHighlighted = false;
                }
            }

            return;
        }

        int row = hoveredCell.Row;
        int col = hoveredCell.Col;

        for (int r = 0; r < HandMatrix.Size; r++)
        {
            for (int c = 0; c < HandMatrix.Size; c++)
            {
                bool inSlice = row == col
                    ? (r == c && r <= row)
                    : row < col
                        ? (r == row && c > row && c <= col)
                        : (c == col && r > col && r <= row);

                Cells[r * HandMatrix.Size + c].IsPreviewHighlighted = inSlice;
            }
        }
    }

    public void Undo()
    {
        if (!CanUndo) return;

        _redoStack.Push(_currentRangeText);
        string previous = _undoStack.Pop();
        NotifyHistoryChanged();
        ApplyExternalTextWithoutHistory(previous);
    }

    public void Redo()
    {
        if (!CanRedo) return;

        _undoStack.Push(_currentRangeText);
        string next = _redoStack.Pop();
        NotifyHistoryChanged();
        ApplyExternalTextWithoutHistory(next);
    }

    private void SelectAll()
    {
        if (IsReadOnlyOverlay) return;
        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        CommitUpdatedRange(HandRange.All);
    }

    private void AddPocketPairs()
    {
        if (IsReadOnlyOverlay) return;
        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        CommitUpdatedRange(HandMatrix.AddPocketPairs(_editableBaseRange));
    }

    private void AddBroadway()
    {
        if (IsReadOnlyOverlay) return;
        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        CommitUpdatedRange(HandMatrix.AddBroadway(_editableBaseRange));
    }

    private void AddSuited()
    {
        if (IsReadOnlyOverlay) return;
        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        CommitUpdatedRange(HandMatrix.AddSuited(_editableBaseRange));
    }

    private void ClearAll()
    {
        if (IsReadOnlyOverlay) return;
        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        CommitUpdatedRange(HandRange.Empty);
    }

    private void ApplyStrengthInterval(double minPercent, double maxPercent)
    {
        _lastWheelUndoCell = null;
        if (_pendingUndoSnapshot is null)
        {
            PushUndo(_currentRangeText);
        }

        var updated = PreflopHandRanking.GetPercentageIntervalRange(minPercent, maxPercent);
        _editableBaseRange = updated;
        _currentRange = updated;
        string formatted = HandMatrix.FormatCompact(updated);
        _currentRangeText = formatted;
        UpdateVisualCells(updated, Title, syncSlider: false);
        _onRangeEdited?.Invoke(formatted);
    }

    private void ApplyPaintToCell(MatrixCellViewModel cell)
    {
        var updated = HandMatrix.SetCellWeight(_editableBaseRange, cell.Row, cell.Col, _dragPaintWeight);
        CommitUpdatedRange(updated);
    }

    private void CommitUpdatedRange(HandRange updated)
    {
        _editableBaseRange = updated;
        string formatted = HandMatrix.FormatCompact(updated);
        _currentRangeText = formatted;
        UpdateVisualCells(updated, Title, syncSlider: true);
        _onRangeEdited?.Invoke(formatted);
    }

    private void ApplyExternalTextWithoutHistory(string text)
    {
        _currentRangeText = text;
        var parsed = RangeParser.TryParse(text, out var range) && range is not null ? range : HandRange.Empty;
        UpdateVisualCells(parsed, Title, syncSlider: true);
        _onRangeEdited?.Invoke(text);
    }

    private void UpdateVisualCells(HandRange range, string title, bool syncSlider)
    {
        _currentRange = range;
        Title = title;

        double pct = PercentageFormatter.ClampPercent(range.TotalWeight / Combo.TotalCombos * 100.0);
        SummaryText = $"{range.Count:N0} combos · {PercentageFormatter.Format(pct)}";

        int pCount = 0, sCount = 0, oCount = 0;
        double pW = 0, sW = 0, oW = 0;
        foreach (var wc in range.CombosSpan)
        {
            if (wc.Combo.IsPair) { pCount++; pW += wc.Weight; }
            else if (wc.Combo.IsSuited) { sCount++; sW += wc.Weight; }
            else { oCount++; oW += wc.Weight; }
        }

        PairsStat = $"{pCount} · {PercentageFormatter.Format(pW / Combo.TotalCombos * 100.0)}";
        SuitedStat = $"{sCount} · {PercentageFormatter.Format(sW / Combo.TotalCombos * 100.0)}";
        OffsuitStat = $"{oCount} · {PercentageFormatter.Format(oW / Combo.TotalCombos * 100.0)}";

        var matrix = HandMatrix.FromRange(range);
        for (int r = 0; r < HandMatrix.Size; r++)
        {
            for (int c = 0; c < HandMatrix.Size; c++)
            {
                Cells[r * HandMatrix.Size + c].UpdateFromCell(matrix[r, c]);
            }
        }

        if (syncSlider)
        {
            _suppressSliderCallback = true;
            _strengthMinPercent = 0.0;
            _strengthMaxPercent = Math.Round(pct, 1);
            OnPropertyChanged(nameof(StrengthMinPercent));
            OnPropertyChanged(nameof(StrengthMaxPercent));
            _suppressSliderCallback = false;
        }

        OnPropertyChanged(nameof(SliderSummaryText));
    }

    private void PushUndo(string snapshot)
    {
        if (_undoStack.Count > 0 && string.Equals(_undoStack.Peek(), snapshot, StringComparison.Ordinal))
        {
            return;
        }

        _undoStack.Push(snapshot);
        _redoStack.Clear();
        NotifyHistoryChanged();
    }

    public bool OpenComboPopover(MatrixCellViewModel cell)
    {
        if (IsReadOnlyOverlay || cell.IsOutOfRangeFilterDisabled)
        {
            return false;
        }

        _activePopoverCell = cell;
        ComboPopoverColumns = cell.IsPair ? 3 : (cell.IsSuited ? 4 : 3);

        var cellCombos = HandMatrix.GetCellCombos(cell.Row, cell.Col);
        PreciseCombos.Clear();
        foreach (var combo in cellCombos)
        {
            PreciseCombos.Add(new PreciseComboItemViewModel(combo));
        }

        RefreshComboPopoverStates();
        IsComboPopoverOpen = true;
        return true;
    }

    public void RefreshComboPopoverStates()
    {
        if (_activePopoverCell is null)
        {
            return;
        }

        CardMask blockedMask = _getBlockedCards?.Invoke() ?? CardMask.Empty;
        bool filterMode = IsFilterPaintMode && _isComboInActiveFilter is not null;
        Color? accentColor = filterMode ? _getActiveFilterColor?.Invoke() : null;

        int selectedCount = 0;
        int availableCount = 0;
        foreach (var item in PreciseCombos)
        {
            bool blockedByCards = item.Combo.Overlaps(blockedMask);
            bool inInputRange = !filterMode || _currentRange.Contains(item.Combo);
            bool blocked = blockedByCards || !inInputRange;

            bool selected = !blocked && (filterMode
                ? _isComboInActiveFilter!(item.Combo)
                : _editableBaseRange.GetWeight(item.Combo) > 0.0);

            if (!blocked) availableCount++;
            if (selected) selectedCount++;

            item.UpdateState(selected, blocked, accentColor);
        }

        string modeText = filterMode ? "Filtre actif" : "Range principale";
        ComboPopoverTitle = $"{_activePopoverCell.Label} · Combos précis";
        ComboPopoverSubtitle = $"{modeText} · {selectedCount}/{availableCount} sélectionnés · {PreciseCombos.Count - availableCount} bloqués";
    }

    private void TogglePreciseCombo(PreciseComboItemViewModel? item)
    {
        if (item is null || item.IsBlocked || IsReadOnlyOverlay || _activePopoverCell is null)
        {
            return;
        }

        if (IsFilterPaintMode && _setCombosInActiveFilter is not null)
        {
            _setCombosInActiveFilter([item.Combo], !item.IsSelected);
            RefreshComboPopoverStates();
            return;
        }

        double brush = BrushWeightPercent > 0.0 ? BrushWeightPercent / 100.0 : 1.0;
        double nextWeight = item.IsSelected ? 0.0 : brush;

        PushUndo(_currentRangeText);
        var updated = HandMatrix.SetCombosWeight(_editableBaseRange, [item.Combo], nextWeight);
        CommitUpdatedRange(updated);
        RefreshComboPopoverStates();
    }

    private void SelectAllPreciseCombos()
    {
        if (IsReadOnlyOverlay || _activePopoverCell is null)
        {
            return;
        }

        var available = PreciseCombos.Where(c => !c.IsBlocked).Select(c => c.Combo).ToList();
        if (available.Count == 0)
        {
            return;
        }

        if (IsFilterPaintMode && _setCombosInActiveFilter is not null)
        {
            _setCombosInActiveFilter(available, true);
            RefreshComboPopoverStates();
            return;
        }

        double brush = BrushWeightPercent > 0.0 ? BrushWeightPercent / 100.0 : 1.0;
        PushUndo(_currentRangeText);
        var updated = HandMatrix.SetCombosWeight(_editableBaseRange, available, brush);
        CommitUpdatedRange(updated);
        RefreshComboPopoverStates();
    }

    private void ClearAllPreciseCombos()
    {
        if (IsReadOnlyOverlay || _activePopoverCell is null)
        {
            return;
        }

        var available = PreciseCombos.Where(c => !c.IsBlocked).Select(c => c.Combo).ToList();
        if (IsFilterPaintMode && _setCombosInActiveFilter is not null)
        {
            if (available.Count > 0)
            {
                _setCombosInActiveFilter(available, false);
                RefreshComboPopoverStates();
            }
            return;
        }

        PushUndo(_currentRangeText);
        var updated = HandMatrix.SetCombosWeight(_editableBaseRange, PreciseCombos.Select(c => c.Combo), 0.0);
        CommitUpdatedRange(updated);
        RefreshComboPopoverStates();
    }

    private void NotifyHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>
/// Single exact-suit combo entry inside the matrix right-click suit selector popover.
/// Clearly differentiates Selected, Selectable, and Blocked/Unavailable states.
/// </summary>
public sealed class PreciseComboItemViewModel : ObservableObject
{
    private static readonly SolidColorBrush SpadesBrush = CreateBrush(0x0F, 0x17, 0x2A);
    private static readonly SolidColorBrush HeartsBrush = CreateBrush(0xDC, 0x26, 0x26);
    private static readonly SolidColorBrush DiamondsBrush = CreateBrush(0x25, 0x63, 0xEB);
    private static readonly SolidColorBrush ClubsBrush = CreateBrush(0x05, 0x96, 0x69);

    private static readonly SolidColorBrush SelectableBg = CreateBrush(0xFF, 0xFF, 0xFF);
    private static readonly SolidColorBrush SelectableBorder = CreateBrush(0xCB, 0xD5, 0xE1);
    private static readonly SolidColorBrush BlockedBg = CreateBrush(0xE2, 0xE8, 0xF0);
    private static readonly SolidColorBrush BlockedBorder = CreateBrush(0xCB, 0xD5, 0xE1);
    private static readonly SolidColorBrush DefaultSelectedBg = CreateBrush(0xDB, 0xEA, 0xFE);
    private static readonly SolidColorBrush DefaultSelectedBorder = CreateBrush(0x25, 0x63, 0xEB);
    private static readonly SolidColorBrush BlockedDotBrush = CreateBrush(0x94, 0xA3, 0xB8);

    private bool _isSelected;
    private bool _isBlocked;
    private Brush _backgroundBrush = SelectableBg;
    private Brush _borderBrush = SelectableBorder;
    private Thickness _borderThickness = new(1);
    private Brush _indicatorBrush = BlockedDotBrush;

    public PreciseComboItemViewModel(Combo combo)
    {
        Combo = combo;
        Card1Text = Card.RankToChar(combo.Card1.Rank).ToString();
        Card1Suit = SuitToSymbol(combo.Card1.Suit);
        Card1Brush = SuitToBrush(combo.Card1.Suit);

        Card2Text = Card.RankToChar(combo.Card2.Rank).ToString();
        Card2Suit = SuitToSymbol(combo.Card2.Suit);
        Card2Brush = SuitToBrush(combo.Card2.Suit);
    }

    public Combo Combo { get; }
    public string Card1Text { get; }
    public string Card1Suit { get; }
    public Brush Card1Brush { get; }
    public string Card2Text { get; }
    public string Card2Suit { get; }
    public Brush Card2Brush { get; }

    public bool IsSelected
    {
        get => _isSelected;
        private set => SetProperty(ref _isSelected, value);
    }

    public bool IsBlocked
    {
        get => _isBlocked;
        private set
        {
            if (SetProperty(ref _isBlocked, value))
            {
                OnPropertyChanged(nameof(IsAvailable));
                OnPropertyChanged(nameof(TileOpacity));
                OnPropertyChanged(nameof(TileCursor));
                OnPropertyChanged(nameof(TooltipText));
            }
        }
    }

    public bool IsAvailable => !IsBlocked;
    public double TileOpacity => IsBlocked ? 0.38 : 1.0;
    public Cursor TileCursor => IsBlocked ? Cursors.Arrow : Cursors.Hand;
    public Visibility IndicatorVisibility => IsSelected && !IsBlocked ? Visibility.Visible : Visibility.Collapsed;

    public Brush BackgroundBrush
    {
        get => _backgroundBrush;
        private set => SetProperty(ref _backgroundBrush, value);
    }

    public Brush BorderBrush
    {
        get => _borderBrush;
        private set => SetProperty(ref _borderBrush, value);
    }

    public Thickness BorderThickness
    {
        get => _borderThickness;
        private set => SetProperty(ref _borderThickness, value);
    }

    public Brush IndicatorBrush
    {
        get => _indicatorBrush;
        private set => SetProperty(ref _indicatorBrush, value);
    }

    public string TooltipText => IsBlocked
        ? $"{Combo} · Impossible ou bloqué par board, main ou carte morte"
        : (IsSelected
            ? $"{Combo} · Sélectionné · cliquer pour retirer"
            : $"{Combo} · Disponible · cliquer pour sélectionner");

    public void UpdateState(bool isSelected, bool isBlocked, Color? activeFilterColor)
    {
        IsBlocked = isBlocked;
        IsSelected = isSelected && !isBlocked;

        if (isBlocked)
        {
            BackgroundBrush = BlockedBg;
            BorderBrush = BlockedBorder;
            BorderThickness = new Thickness(1);
            IndicatorBrush = BlockedDotBrush;
        }
        else if (IsSelected)
        {
            if (activeFilterColor is Color fc)
            {
                byte r = (byte)(0xFF + (fc.R - 0xFF) * 0.18);
                byte g = (byte)(0xFF + (fc.G - 0xFF) * 0.18);
                byte b = (byte)(0xFF + (fc.B - 0xFF) * 0.18);
                BackgroundBrush = CreateBrush(r, g, b);
                var stroke = CreateBrush(fc.R, fc.G, fc.B);
                BorderBrush = stroke;
                IndicatorBrush = stroke;
            }
            else
            {
                BackgroundBrush = DefaultSelectedBg;
                BorderBrush = DefaultSelectedBorder;
                IndicatorBrush = DefaultSelectedBorder;
            }

            BorderThickness = new Thickness(1.8);
        }
        else
        {
            BackgroundBrush = SelectableBg;
            BorderBrush = SelectableBorder;
            BorderThickness = new Thickness(1);
            IndicatorBrush = BlockedDotBrush;
        }

        OnPropertyChanged(nameof(IndicatorVisibility));
        OnPropertyChanged(nameof(TooltipText));
    }

    private static string SuitToSymbol(Suit suit) => suit switch
    {
        Suit.Spades => "♠",
        Suit.Hearts => "♥",
        Suit.Diamonds => "♦",
        _ => "♣"
    };

    private static SolidColorBrush SuitToBrush(Suit suit) => suit switch
    {
        Suit.Hearts => HeartsBrush,
        Suit.Diamonds => DiamondsBrush,
        Suit.Clubs => ClubsBrush,
        _ => SpadesBrush
    };

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
