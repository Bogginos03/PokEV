using System.Collections.ObjectModel;
using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

public sealed class MatrixCellViewModel : ObservableObject
{
    private static readonly Brush PairUnselectedBrush = CreateFrozenBrush(0xFE, 0xF3, 0xC7);
    private static readonly Brush SuitedUnselectedBrush = CreateFrozenBrush(0xEC, 0xFD, 0xF5);
    private static readonly Brush OffsuitUnselectedBrush = CreateFrozenBrush(0xEE, 0xF2, 0xFF);

    private static readonly Brush PairUnselectedBorder = CreateFrozenBrush(0xFD, 0xE6, 0x8A);
    private static readonly Brush SuitedUnselectedBorder = CreateFrozenBrush(0xA7, 0xF3, 0xD0);
    private static readonly Brush OffsuitUnselectedBorder = CreateFrozenBrush(0xC7, 0xD2, 0xFE);

    private static readonly Brush PairSelectedBorder = CreateFrozenBrush(0xB4, 0x53, 0x09);
    private static readonly Brush SuitedSelectedBorder = CreateFrozenBrush(0x04, 0x78, 0x57);
    private static readonly Brush OffsuitSelectedBorder = CreateFrozenBrush(0x43, 0x38, 0xCA);

    private static readonly Brush PreviewHighlightBorder = CreateFrozenBrush(0x1D, 0x4E, 0xD8);
    private static readonly Brush PreviewUnselectedBg = CreateFrozenBrush(0xDB, 0xEA, 0xFE);

    private static readonly Brush DarkTextBrush = CreateFrozenBrush(0x1E, 0x29, 0x3B);
    private static readonly Brush PairMutedTextBrush = CreateFrozenBrush(0x92, 0x40, 0x0E);
    private static readonly Brush SuitedMutedTextBrush = CreateFrozenBrush(0x06, 0x5F, 0x46);
    private static readonly Brush OffsuitMutedTextBrush = CreateFrozenBrush(0x37, 0x30, 0xA3);
    private static readonly Brush LightTextBrush = CreateFrozenBrush(0xFF, 0xFF, 0xFF);

    private int _activeCombos;
    private double _averageWeight;
    private bool _isUniform;
    private bool _isPreviewHighlighted;

    public MatrixCellViewModel(int row, int col)
    {
        Row = row;
        Col = col;
        Label = HandMatrix.GetCellLabel(row, col);
        MaxCombos = HandMatrix.GetCellMaxCombos(row, col);
        IsPair = row == col;
        IsSuited = row < col;
        IsOffsuit = row > col;
    }

    public int Row { get; }
    public int Col { get; }
    public string Label { get; }
    public int MaxCombos { get; }
    public bool IsPair { get; }
    public bool IsSuited { get; }
    public bool IsOffsuit { get; }

    public int ActiveCombos
    {
        get => _activeCombos;
        private set => SetProperty(ref _activeCombos, value);
    }

    public double AverageWeight
    {
        get => _averageWeight;
        private set => SetProperty(ref _averageWeight, value);
    }

    public bool IsSelected => ActiveCombos > 0;
    public double FillFraction => IsSelected ? Math.Clamp(AverageWeight, 0.0, 1.0) : 0.0;

    public Brush FillAccentBrush => IsPair
        ? PairSelectedBorder
        : (IsSuited ? SuitedSelectedBorder : OffsuitSelectedBorder);

    public bool IsPreviewHighlighted
    {
        get => _isPreviewHighlighted;
        set
        {
            if (SetProperty(ref _isPreviewHighlighted, value))
            {
                OnPropertyChanged(nameof(CellBackground));
                OnPropertyChanged(nameof(CellBorder));
                OnPropertyChanged(nameof(CellBorderThickness));
                OnPropertyChanged(nameof(CellTextBrush));
            }
        }
    }

    public Brush CellBackground
    {
        get
        {
            if (!IsSelected)
            {
                if (IsPreviewHighlighted) return PreviewUnselectedBg;
                return IsPair ? PairUnselectedBrush : (IsSuited ? SuitedUnselectedBrush : OffsuitUnselectedBrush);
            }

            double t = Math.Clamp(AverageWeight, 0.08, 1.0);
            Color baseTint = IsPair
                ? Color.FromRgb(0xFE, 0xF3, 0xC7)
                : IsSuited
                    ? Color.FromRgb(0xD1, 0xFA, 0xE5)
                    : Color.FromRgb(0xE0, 0xE7, 0xFF);

            Color richColor = IsPair
                ? Color.FromRgb(0xD9, 0x77, 0x06)
                : IsSuited
                    ? Color.FromRgb(0x05, 0x96, 0x69)
                    : Color.FromRgb(0x4F, 0x46, 0xE5);

            byte r = (byte)(baseTint.R + (richColor.R - baseTint.R) * t);
            byte g = (byte)(baseTint.G + (richColor.G - baseTint.G) * t);
            byte b = (byte)(baseTint.B + (richColor.B - baseTint.B) * t);

            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    public Brush CellBorder
    {
        get
        {
            if (IsPreviewHighlighted) return PreviewHighlightBorder;
            if (!IsSelected) return IsPair ? PairUnselectedBorder : (IsSuited ? SuitedUnselectedBorder : OffsuitUnselectedBorder);
            return IsPair ? PairSelectedBorder : (IsSuited ? SuitedSelectedBorder : OffsuitSelectedBorder);
        }
    }

    public double CellBorderThickness => IsPreviewHighlighted ? 2.0 : 1.0;

    public Brush CellTextBrush
    {
        get
        {
            if (IsSelected && AverageWeight >= 0.50) return LightTextBrush;
            if (IsPreviewHighlighted) return DarkTextBrush;
            return IsPair ? PairMutedTextBrush : (IsSuited ? SuitedMutedTextBrush : OffsuitMutedTextBrush);
        }
    }

    public string SubLabel
    {
        get
        {
            if (!IsSelected) return string.Empty;
            if (_isUniform) return AverageWeight >= 0.999 ? string.Empty : $"{AverageWeight * 100:0}%";
            return $"{ActiveCombos}/{MaxCombos}";
        }
    }

    public string TooltipText
    {
        get
        {
            string kind = IsPair ? "Paire" : (IsSuited ? "Suited" : "Offsuit");
            return IsSelected
                ? $"{Label} ({kind}) : {ActiveCombos}/{MaxCombos} combos · fréquence {PercentageFormatter.Format(AverageWeight * 100.0)}\nShift+Molette : ajuster combos · Ctrl+Clic / Double-clic : {Label}+"
                : $"{Label} ({kind}) : 0/{MaxCombos} combos\nShift+Molette : ajuster combos · Ctrl+Clic / Double-clic : {Label}+";
        }
    }

    public void UpdateFromCell(MatrixCell cell)
    {
        _isUniform = cell.IsUniform;
        ActiveCombos = cell.ActiveCombos;
        AverageWeight = cell.AverageWeight;
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(FillFraction));
        OnPropertyChanged(nameof(CellBackground));
        OnPropertyChanged(nameof(CellBorder));
        OnPropertyChanged(nameof(CellTextBrush));
        OnPropertyChanged(nameof(SubLabel));
        OnPropertyChanged(nameof(TooltipText));
    }

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public sealed class RangeEditorViewModel : ObservableObject
{
    private readonly JsonRangeRepository _repository;
    private string _rangeText = string.Empty;
    private string? _parseError;
    private bool _suppressMatrixCallback;
    private string _saveName = string.Empty;
    private string _saveCategory = "Mes ranges";
    private string _statusMessage = "Clic gauche : peindre · Ctrl + survol/clic (↖) : plage X+ · Curseur 0–100% · Ctrl+Z / Ctrl+Y : annuler / rétablir.";

    public RangeEditorViewModel(
        string initialRangeText,
        JsonRangeRepository repository,
        string playerTitle = "Éditeur de Range")
    {
        _repository = repository;
        PlayerTitle = playerTitle;
        Matrix = new InteractiveMatrixViewModel();
        Matrix.AttachEditorTarget(OnMatrixEdited);

        SavedRanges = new ObservableCollection<SavedRangeItemViewModel>();
        Presets = PresetRanges.All
            .Select(p => new PresetItemViewModel(p, PercentageFormatter.Format(p.Percentage)))
            .ToList();

        ApplyPresetCommand = new RelayCommand<PresetItemViewModel>(p =>
        {
            if (p is not null)
            {
                RangeText = p.RangeText;
                StatusMessage = $"Preset « {p.Name} » chargé.";
            }
        });
        LoadSavedRangeCommand = new RelayCommand<SavedRangeItemViewModel>(item =>
        {
            if (item is not null)
            {
                RangeText = item.RangeText;
                SaveName = item.Name;
                SaveCategory = item.Category;
                StatusMessage = $"Range enregistrée « {item.Name} » chargée.";
            }
        });
        SaveRangeCommand = new RelayCommand(SaveCurrentRange);
        DeleteSavedRangeCommand = new RelayCommand<SavedRangeItemViewModel>(DeleteSavedRange);

        ReloadSavedRanges();
        _rangeText = initialRangeText;
        SyncMatrixFromText(initialRangeText, recordHistory: false);
        Matrix.ResetHistory(initialRangeText);
    }

    public string PlayerTitle { get; }
    public InteractiveMatrixViewModel Matrix { get; }
    public ObservableCollection<SavedRangeItemViewModel> SavedRanges { get; }
    public IReadOnlyList<PresetItemViewModel> Presets { get; }

    public RelayCommand<PresetItemViewModel> ApplyPresetCommand { get; }
    public RelayCommand<SavedRangeItemViewModel> LoadSavedRangeCommand { get; }
    public RelayCommand SaveRangeCommand { get; }
    public RelayCommand<SavedRangeItemViewModel> DeleteSavedRangeCommand { get; }

    public string RangeText
    {
        get => _rangeText;
        set
        {
            if (SetProperty(ref _rangeText, value) && !_suppressMatrixCallback)
            {
                SyncMatrixFromText(value, recordHistory: true);
            }
        }
    }

    public string? ParseError
    {
        get => _parseError;
        private set => SetProperty(ref _parseError, value);
    }

    public string SaveName { get => _saveName; set => SetProperty(ref _saveName, value); }
    public string SaveCategory { get => _saveCategory; set => SetProperty(ref _saveCategory, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }

    private void OnMatrixEdited(string newText)
    {
        _suppressMatrixCallback = true;
        RangeText = newText;
        _suppressMatrixCallback = false;
        ParseError = null;
        OnPropertyChanged(nameof(Matrix));
    }

    private void SyncMatrixFromText(string text, bool recordHistory)
    {
        try
        {
            var parsed = RangeParser.Parse(text);
            ParseError = null;
            Matrix.DisplayEditableRange(parsed, text, PlayerTitle, recordHistory);
        }
        catch (RangeParseException ex)
        {
            ParseError = ex.Message;
        }
    }

    private void SaveCurrentRange()
    {
        if (string.IsNullOrWhiteSpace(SaveName))
        {
            StatusMessage = "Veuillez saisir un nom pour enregistrer la range.";
            return;
        }

        if (string.IsNullOrWhiteSpace(RangeText) || !string.IsNullOrEmpty(ParseError))
        {
            StatusMessage = "Impossible d'enregistrer une range vide ou invalide.";
            return;
        }

        try
        {
            var saved = _repository.Save(SaveName, RangeText, SaveCategory);
            ReloadSavedRanges();
            StatusMessage = $"Range « {saved.Name} » enregistrée dans « {saved.Category} ».";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Erreur : {ex.Message}";
        }
    }

    private void DeleteSavedRange(SavedRangeItemViewModel? item)
    {
        if (item is not null && _repository.Delete(item.Id))
        {
            ReloadSavedRanges();
            StatusMessage = $"Range « {item.Name} » supprimée.";
        }
    }

    private void ReloadSavedRanges()
    {
        SavedRanges.Clear();
        foreach (var item in _repository.LoadAll())
        {
            SavedRanges.Add(new SavedRangeItemViewModel(item));
        }
    }
}
