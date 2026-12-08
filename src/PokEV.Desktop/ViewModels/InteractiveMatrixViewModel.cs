using System.Collections.ObjectModel;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

/// <summary>
/// Interactive 13x13 matrix controller supporting real-time click/drag painting,
/// Ctrl+↖ slice preview, 0%-100% preflop strength slider, and Ctrl+Z / Ctrl+Y undo/redo history.
/// </summary>
public sealed class InteractiveMatrixViewModel : ObservableObject
{
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();

    private Action<string>? _onRangeEdited;
    private HandRange _currentRange = HandRange.Empty;
    private string _currentRangeText = string.Empty;
    private string _title = "Matrice 13×13";
    private string _summaryText = "0 combos (0.000 %)";
    private string _pairsStat = "0 (0.000 %)";
    private string _suitedStat = "0 (0.000 %)";
    private string _offsuitStat = "0 (0.000 %)";
    private double _brushWeightPercent = 100.0;
    private double _strengthPercent;
    private double _dragPaintWeight = 1.0;
    private string? _pendingUndoSnapshot;
    private MatrixCellViewModel? _lastWheelUndoCell;
    private bool _suppressSliderCallback;
    private bool _isReadOnlyOverlay;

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
        ClearCommand = new RelayCommand(ClearAll);
    }

    public ObservableCollection<MatrixCellViewModel> Cells { get; }

    public RelayCommand<string> SetBrushWeightCommand { get; }
    public RelayCommand UndoCommand { get; }
    public RelayCommand RedoCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand ClearCommand { get; }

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

    public double StrengthPercent
    {
        get => _strengthPercent;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), 0.0, 100.0);
            if (SetProperty(ref _strengthPercent, clamped) && !_suppressSliderCallback && !IsReadOnlyOverlay)
            {
                ApplyStrengthSlider(clamped);
            }
        }
    }

    public string SliderSummaryText => $"{PercentageFormatter.Format(StrengthPercent)} · {_currentRange.Count:N0} combos";

    public void AttachEditorTarget(Action<string>? onRangeEdited)
    {
        _onRangeEdited = onRangeEdited;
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

    public void DisplayEditableRange(HandRange range, string rangeText, string title, bool recordHistory = false)
    {
        if (recordHistory && !string.Equals(_currentRangeText, rangeText, StringComparison.Ordinal))
        {
            PushUndo(_currentRangeText);
        }

        IsReadOnlyOverlay = false;
        _lastWheelUndoCell = null;
        _currentRangeText = rangeText;
        UpdateVisualCells(range, title, syncSlider: true);
    }

    public void DisplayFilteredOverlay(HandRange subset, string title)
    {
        IsReadOnlyOverlay = true;
        UpdateVisualCells(subset, title, syncSlider: false);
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
        if (IsReadOnlyOverlay) return;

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
        if (IsReadOnlyOverlay) return;
        ApplyPaintToCell(cell);
    }

    public void EndCellPaint()
    {
        if (_pendingUndoSnapshot is not null && !string.Equals(_pendingUndoSnapshot, _currentRangeText, StringComparison.Ordinal))
        {
            PushUndo(_pendingUndoSnapshot);
        }

        _pendingUndoSnapshot = null;
    }

    public void SelectPlusFromCell(MatrixCellViewModel cell)
    {
        if (IsReadOnlyOverlay) return;

        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        double weight = BrushWeightPercent > 0 ? BrushWeightPercent / 100.0 : 1.0;
        var updated = HandMatrix.SelectPlusRange(_currentRange, cell.Row, cell.Col, weight);
        CommitUpdatedRange(updated);
    }

    public void AdjustCellWeightByStep(MatrixCellViewModel cell, int stepDelta)
    {
        if (IsReadOnlyOverlay || stepDelta == 0) return;

        if (!ReferenceEquals(_lastWheelUndoCell, cell))
        {
            PushUndo(_currentRangeText);
            _lastWheelUndoCell = cell;
        }

        double current = cell.IsSelected ? cell.AverageWeight : 0.0;
        int nextStep;
        if (stepDelta > 0)
        {
            nextStep = (int)Math.Floor(current * 10.0 + 1e-6) + stepDelta;
        }
        else
        {
            nextStep = (int)Math.Ceiling(current * 10.0 - 1e-6) + stepDelta;
        }

        double nextWeight = Math.Clamp(nextStep, 0, 10) / 10.0;
        if (Math.Abs(nextWeight - current) < 1e-6 && ((stepDelta > 0 && current >= 1.0 - 1e-6) || (stepDelta < 0 && current <= 1e-6)))
        {
            return;
        }

        var updated = HandMatrix.SetCellWeight(_currentRange, cell.Row, cell.Col, nextWeight);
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

    private void ClearAll()
    {
        if (IsReadOnlyOverlay) return;
        _lastWheelUndoCell = null;
        PushUndo(_currentRangeText);
        CommitUpdatedRange(HandRange.Empty);
    }

    private void ApplyStrengthSlider(double percent)
    {
        _lastWheelUndoCell = null;
        if (_pendingUndoSnapshot is null)
        {
            // Direct single-click jump on slider track without DragStarted
            PushUndo(_currentRangeText);
        }

        var updated = PreflopHandRanking.GetTopPercentageRange(percent);
        _currentRange = updated;
        string formatted = HandMatrix.FormatCompact(updated);
        _currentRangeText = formatted;
        UpdateVisualCells(updated, Title, syncSlider: false);
        _onRangeEdited?.Invoke(formatted);
    }

    private void ApplyPaintToCell(MatrixCellViewModel cell)
    {
        var updated = HandMatrix.SetCellWeight(_currentRange, cell.Row, cell.Col, _dragPaintWeight);
        CommitUpdatedRange(updated);
    }

    private void CommitUpdatedRange(HandRange updated)
    {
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

        PairsStat = $"{pCount} ({PercentageFormatter.Format(pW / Combo.TotalCombos * 100.0)})";
        SuitedStat = $"{sCount} ({PercentageFormatter.Format(sW / Combo.TotalCombos * 100.0)})";
        OffsuitStat = $"{oCount} ({PercentageFormatter.Format(oW / Combo.TotalCombos * 100.0)})";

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
            _strengthPercent = Math.Round(pct, 1);
            OnPropertyChanged(nameof(StrengthPercent));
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

    private void NotifyHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
    }
}
