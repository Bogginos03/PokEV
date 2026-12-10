using System.Collections.ObjectModel;
using System.Windows.Input;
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

    private static readonly Brush ShiftCopyHighlightBorder = CreateFrozenBrush(0x05, 0x96, 0x69);
    private static readonly Brush ShiftCopyHighlightBg = CreateFrozenBrush(0xD1, 0xFA, 0xE5);

    private static readonly Brush DarkTextBrush = CreateFrozenBrush(0x0F, 0x17, 0x2A);
    private static readonly Brush PairMutedTextBrush = CreateFrozenBrush(0x92, 0x40, 0x0E);
    private static readonly Brush SuitedMutedTextBrush = CreateFrozenBrush(0x06, 0x5F, 0x46);
    private static readonly Brush OffsuitMutedTextBrush = CreateFrozenBrush(0x37, 0x30, 0xA3);
    private static readonly Brush LightTextBrush = CreateFrozenBrush(0xFF, 0xFF, 0xFF);
    private static readonly Brush ContrastFocusBorder = CreateFrozenBrush(0x0F, 0x17, 0x2A);

    private int _activeCombos;
    private double _averageWeight;
    private double _totalWeight;
    private double _handFrequency;
    private bool _isUniform;
    private bool _isPreviewHighlighted;
    private bool _isShiftCopyHighlighted;
    private Color? _filterOverrideColor;
    private Color? _isolatedBaseColor;
    private Color? _filterUnderlineColor;
    private bool _isDimmedGray;
    private bool _isFilterMode;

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
    public bool IsOutOfRangeFilterDisabled => _isFilterMode && !IsSelected;
    public double CellOpacity => IsOutOfRangeFilterDisabled ? 0.30 : 1.0;
    public Cursor CellCursor => IsOutOfRangeFilterDisabled ? Cursors.Arrow : Cursors.Hand;
    public double FillFraction => _filterUnderlineColor is not null && IsSelected
        ? 1.0
        : (IsSelected ? Math.Clamp(AverageWeight, 0.0, 1.0) : 0.0);
    public double UnderlineHeight => _filterUnderlineColor is not null && IsSelected ? 4.0 : 2.5;

    public Brush FillAccentBrush
    {
        get
        {
            if (_filterUnderlineColor is Color ul)
            {
                return CreateFrozenBrush(ul.R, ul.G, ul.B);
            }

            if (_isolatedBaseColor is Color iso)
            {
                return CreateFrozenBrush(iso.R, iso.G, iso.B);
            }

            if (_filterOverrideColor is Color fc)
            {
                return CreateFrozenBrush(fc.R, fc.G, fc.B);
            }

            if (_isDimmedGray)
            {
                return CreateFrozenBrush(0x94, 0xA3, 0xB8);
            }

            return IsPair ? PairSelectedBorder : (IsSuited ? SuitedSelectedBorder : OffsuitSelectedBorder);
        }
    }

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

    public bool IsShiftCopyHighlighted
    {
        get => _isShiftCopyHighlighted;
        set
        {
            if (SetProperty(ref _isShiftCopyHighlighted, value))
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
            Color c = GetEffectiveBackgroundColor();
            return CreateFrozenBrush(c.R, c.G, c.B);
        }
    }

    private Color GetEffectiveBackgroundColor()
    {
        if (IsShiftCopyHighlighted && !IsSelected)
        {
            return Color.FromRgb(0xD1, 0xFA, 0xE5);
        }

        if (!IsSelected)
        {
            if (IsOutOfRangeFilterDisabled) return Color.FromRgb(0xE2, 0xE8, 0xF0);
            if (IsPreviewHighlighted) return Color.FromRgb(0xDB, 0xEA, 0xFE);
            return IsPair
                ? Color.FromRgb(0xFE, 0xF3, 0xC7)
                : IsSuited
                    ? Color.FromRgb(0xEC, 0xFD, 0xF5)
                    : Color.FromRgb(0xEE, 0xF2, 0xFF);
        }

        if (_isolatedBaseColor is Color iso)
        {
            double isoStrength = 0.55 + 0.45 * Math.Clamp(AverageWeight, 0.15, 1.0);
            byte ir = (byte)(0xFF + (iso.R - 0xFF) * isoStrength);
            byte ig = (byte)(0xFF + (iso.G - 0xFF) * isoStrength);
            byte ib = (byte)(0xFF + (iso.B - 0xFF) * isoStrength);
            return Color.FromRgb(ir, ig, ib);
        }

        if (_isDimmedGray)
        {
            return Color.FromRgb(0xE2, 0xE8, 0xF0);
        }

        double t = Math.Clamp(AverageWeight, 0.08, 1.0);
        if (_filterOverrideColor is Color fc)
        {
            double highlightStrength = 0.45 + 0.55 * t;
            byte fr = (byte)(0xFF + (fc.R - 0xFF) * highlightStrength);
            byte fg = (byte)(0xFF + (fc.G - 0xFF) * highlightStrength);
            byte fb = (byte)(0xFF + (fc.B - 0xFF) * highlightStrength);
            return Color.FromRgb(fr, fg, fb);
        }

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
        return Color.FromRgb(r, g, b);
    }

    public Brush CellBorder
    {
        get
        {
            if (IsShiftCopyHighlighted) return ShiftCopyHighlightBorder;
            if (IsPreviewHighlighted) return IsSelected ? ContrastFocusBorder : PreviewHighlightBorder;
            if (!IsSelected)
            {
                if (IsOutOfRangeFilterDisabled) return CreateFrozenBrush(0xCB, 0xD5, 0xE1);
                return IsPair ? PairUnselectedBorder : (IsSuited ? SuitedUnselectedBorder : OffsuitUnselectedBorder);
            }
            if (_isolatedBaseColor is Color) return CreateFrozenBrush(0xA2, 0x1C, 0xAF);
            if (_isDimmedGray) return CreateFrozenBrush(0x94, 0xA3, 0xB8);
            if (_filterOverrideColor is Color fc) return CreateFrozenBrush((byte)(fc.R * 0.72), (byte)(fc.G * 0.72), (byte)(fc.B * 0.72));
            return IsPair ? PairSelectedBorder : (IsSuited ? SuitedSelectedBorder : OffsuitSelectedBorder);
        }
    }

    public double CellBorderThickness =>
        (IsShiftCopyHighlighted || IsPreviewHighlighted) ? 2.2 :
        ((_isolatedBaseColor is not null || _filterOverrideColor is not null) && IsSelected ? 1.6 : 1.0);

    public Brush CellTextBrush
    {
        get
        {
            if (IsOutOfRangeFilterDisabled) return CreateFrozenBrush(0x94, 0xA3, 0xB8);
            if (IsSelected)
            {
                Color bg = GetEffectiveBackgroundColor();
                double luminance = (0.299 * bg.R) + (0.587 * bg.G) + (0.114 * bg.B);
                return luminance < 156.0 ? LightTextBrush : DarkTextBrush;
            }
            if (IsShiftCopyHighlighted || IsPreviewHighlighted) return DarkTextBrush;
            return IsPair ? PairMutedTextBrush : (IsSuited ? SuitedMutedTextBrush : OffsuitMutedTextBrush);
        }
    }

    public string SubLabel
    {
        get
        {
            if (!IsSelected) return string.Empty;
            if (_isUniform) return _handFrequency >= 0.999 ? string.Empty : $"{_handFrequency * 100:0}%";
            return $"{ActiveCombos}/{MaxCombos}";
        }
    }

    public string BottomLeftFrequencyText
    {
        get
        {
            if (!IsSelected) return string.Empty;
            return _handFrequency < 0.999 ? $"{_handFrequency * 100:0}%" : string.Empty;
        }
    }

    public string BottomRightCombosText
    {
        get
        {
            if (!IsSelected) return string.Empty;
            if (ActiveCombos < MaxCombos)
            {
                return $"{ActiveCombos}/{MaxCombos}";
            }

            return _handFrequency < 0.999 ? $"{ActiveCombos}" : string.Empty;
        }
    }

    public bool HasBottomMeta => !string.IsNullOrEmpty(BottomLeftFrequencyText) || !string.IsNullOrEmpty(BottomRightCombosText);

    public double HandFrequency => _handFrequency;

    public string TooltipText
    {
        get
        {
            string kind = IsPair ? "Paire" : (IsSuited ? "Suited" : "Offsuit");
            return IsSelected
                ? $"{Label} · {kind} : {ActiveCombos}/{MaxCombos} combos · freq. {PercentageFormatter.Format(_handFrequency * 100.0)} · {_totalWeight:0.##} c. effectifs\nShift+Molette : ajuster · Shift+Glisser : copier le poids · Ctrl+Clic : {Label}+ · Alt+S/C/H/D : enseigne"
                : $"{Label} · {kind} : 0/{MaxCombos} combos\nShift+Molette : ajuster · Shift+Glisser : copier le poids · Ctrl+Clic : {Label}+ · Alt+S/C/H/D : enseigne";
        }
    }

    public void UpdateFromCell(
        MatrixCell cell,
        Color? filterOverrideColor = null,
        bool isDimmedGray = false,
        bool isFilterMode = false,
        Color? isolatedBaseColor = null,
        Color? filterUnderlineColor = null)
    {
        _isUniform = cell.IsUniform;
        _totalWeight = cell.TotalWeight;
        _handFrequency = cell.HandFrequency;
        _filterOverrideColor = filterOverrideColor;
        _isolatedBaseColor = isolatedBaseColor;
        _filterUnderlineColor = filterUnderlineColor;
        _isDimmedGray = isDimmedGray;
        _isFilterMode = isFilterMode;
        ActiveCombos = cell.ActiveCombos;
        AverageWeight = cell.AverageWeight;
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(IsOutOfRangeFilterDisabled));
        OnPropertyChanged(nameof(CellOpacity));
        OnPropertyChanged(nameof(CellCursor));
        OnPropertyChanged(nameof(CellBorderThickness));
        OnPropertyChanged(nameof(FillFraction));
        OnPropertyChanged(nameof(UnderlineHeight));
        OnPropertyChanged(nameof(FillAccentBrush));
        OnPropertyChanged(nameof(CellBackground));
        OnPropertyChanged(nameof(CellBorder));
        OnPropertyChanged(nameof(CellTextBrush));
        OnPropertyChanged(nameof(SubLabel));
        OnPropertyChanged(nameof(BottomLeftFrequencyText));
        OnPropertyChanged(nameof(BottomRightCombosText));
        OnPropertyChanged(nameof(HasBottomMeta));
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
    private string _statusMessage = "Clic gauche : peindre · Ctrl + survol/clic : plage X+ · Curseur 0–100% · Ctrl+Z / Ctrl+Y : annuler / rétablir.";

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
