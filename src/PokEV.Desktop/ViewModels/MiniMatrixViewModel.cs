using System.Collections.ObjectModel;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

/// <summary>
/// Read-only real-time 13x13 matrix preview with dedicated Paires / Suited / Offsuit counters.
/// </summary>
public sealed class MiniMatrixViewModel : ObservableObject
{
    private string _title = "Aperçu 13×13";
    private string _summaryText = "0 combos (0.0%)";
    private string _pairsStat = "0 (0.0%)";
    private string _suitedStat = "0 (0.0%)";
    private string _offsuitStat = "0 (0.0%)";

    public MiniMatrixViewModel()
    {
        Cells = new ObservableCollection<MatrixCellViewModel>();
        for (int r = 0; r < HandMatrix.Size; r++)
        {
            for (int c = 0; c < HandMatrix.Size; c++)
            {
                Cells.Add(new MatrixCellViewModel(r, c));
            }
        }
    }

    public ObservableCollection<MatrixCellViewModel> Cells { get; }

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

    public void Update(HandRange range, string title)
    {
        Title = title;
        double pct = range.TotalWeight / Combo.TotalCombos * 100.0;
        SummaryText = $"{range.Count} combos · {pct:0.1}%";

        int pCount = 0, sCount = 0, oCount = 0;
        double pW = 0, sW = 0, oW = 0;
        foreach (var wc in range.CombosSpan)
        {
            if (wc.Combo.IsPair)
            {
                pCount++;
                pW += wc.Weight;
            }
            else if (wc.Combo.IsSuited)
            {
                sCount++;
                sW += wc.Weight;
            }
            else
            {
                oCount++;
                oW += wc.Weight;
            }
        }

        PairsStat = $"{pCount} ({pW / Combo.TotalCombos * 100.0:0.1}%)";
        SuitedStat = $"{sCount} ({sW / Combo.TotalCombos * 100.0:0.1}%)";
        OffsuitStat = $"{oCount} ({oW / Combo.TotalCombos * 100.0:0.1}%)";

        var matrix = HandMatrix.FromRange(range);
        for (int r = 0; r < HandMatrix.Size; r++)
        {
            for (int c = 0; c < HandMatrix.Size; c++)
            {
                Cells[r * HandMatrix.Size + c].UpdateFromCell(matrix[r, c]);
            }
        }
    }
}
