using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using PokEV.Desktop.ViewModels;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.Views;

/// <summary>
/// Flopzilla-style "Hotness": how the villain range still alive on this street hits the board (exclusive groups,
/// % and combos), where my own hand lands, and a 13×13 heatmap. Follows the board live, street after street.
/// </summary>
public sealed class HotnessWindow : Window
{
    private readonly PostflopAnalyzerViewModel _vm;
    private readonly DispatcherTimer _debounce;
    private readonly StackPanel _rows = new();
    private readonly TextBlock _header = new() { FontSize = 12, Foreground = Hex("#475569"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _hero = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Hex("#1E3A8A"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly UniformGrid _heat = new() { Rows = 13, Columns = 13, Width = 13 * 34, Height = 13 * 26 };

    public HotnessWindow(PostflopAnalyzerViewModel vm)
    {
        _vm = vm;
        Title = "Hotness · Flop-E";
        Width = 920;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Hex("#F4F6FA");

        var left = new StackPanel { Width = 400, Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(new TextBlock { Text = "Range Vilain restante × board", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Hex("#0F172A") });
        left.Children.Add(_header);
        left.Children.Add(_rows);
        left.Children.Add(_hero);

        var right = new StackPanel();
        right.Children.Add(new TextBlock { Text = "Heatmap (force moyenne des combos vivants)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Hex("#334155"), Margin = new Thickness(0, 0, 0, 6) });
        right.Children.Add(_heat);

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(left, Dock.Left);
        root.Children.Add(left);
        root.Children.Add(right);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };

        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, (_, _) => { _debounce!.Stop(); Refresh(); }, Dispatcher);
        _vm.PropertyChanged += OnVmChanged;
        Closed += (_, _) => _vm.PropertyChanged -= OnVmChanged;
        Refresh();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        _debounce.Stop();
        _debounce.Start();
    }

    private void Refresh()
    {
        _rows.Children.Clear();
        _heat.Children.Clear();
        var board = _vm.BoardCardsList;
        if (board.Count < 3)
        {
            _header.Text = "Entrez au moins un flop pour voir comment la range touche le board.";
            _hero.Text = string.Empty;
            return;
        }

        var range = _vm.RemainingVillainRange;
        var mine = _vm.MyCardsList;
        var result = HotnessAnalyzer.Analyze(range, board, mine);
        string street = board.Count switch { 3 => "Flop", 4 => "Turn", _ => "River" };
        _header.Text = $"{street} {string.Join(" ", board)} · {result.AvailableCombos} combos vivants (filtres des streets précédentes et cartes retirées). " +
                       $"Hotness moyenne : {result.AverageHeat * 100:0}%";

        foreach (var row in result.Rows)
        {
            _rows.Children.Add(BuildRow(row));
        }

        _hero.Text = mine.Count == 2
            ? $"Ma main {mine[0]}{mine[1]} : {(HeroGroup(mine, board) is HotnessGroup g ? HotnessAnalyzer.GetLabel(g) : "—")}"
            : "Ajoutez « Mes cartes » pour voir où tombe votre main.";

        for (int r = 0; r < 13; r++)
        {
            for (int c = 0; c < 13; c++)
            {
                _heat.Children.Add(BuildCell(r, c, result.CellHeat[r, c]));
            }
        }
    }

    private static HotnessGroup? HeroGroup(IReadOnlyList<Card> mine, IReadOnlyList<Card> board)
    {
        var single = HandRange.FromCombos([new WeightedCombo(new Combo(mine[0], mine[1]), 1.0)]);
        return HotnessAnalyzer.Analyze(single, board).Rows.FirstOrDefault(r => r.ComboCount > 0)?.Group;
    }

    private static UIElement BuildRow(HotnessRow row)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

        var label = new TextBlock { Text = row.Label, FontSize = 12, Foreground = Hex("#0F172A"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var track = new Border { Background = Hex("#E2E8F0"), Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
        var bar = new Border { Background = HeatBrush(HotnessAnalyzer.GetScore(row.Group)), CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        track.Child = bar;
        track.SizeChanged += (_, e) => bar.Width = e.NewSize.Width * row.Percentage / 100.0;
        var value = new TextBlock { Text = $"{row.Percentage:0.0}% · {row.WeightedCombos:0.#}", FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Foreground = Hex("#334155"), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(track, 1);
        Grid.SetColumn(value, 2);
        grid.Children.Add(label);
        grid.Children.Add(track);
        grid.Children.Add(value);
        grid.ToolTip = $"{row.ComboCount} combos ({row.WeightedCombos:0.##} pondérés)";
        return grid;
    }

    private static UIElement BuildCell(int r, int c, double? heat)
    {
        var bg = heat is double h ? HeatBrush(h) : Hex("#F1F5F9");
        var text = PokEV.Engine.Theming.ThemeCatalog.BestTextOn(
            new(bg.Color.R, bg.Color.G, bg.Color.B), new(0x0F, 0x17, 0x2A), new(0xFF, 0xFF, 0xFF));
        return new Border
        {
            Background = bg,
            BorderBrush = Hex("#FFFFFF"),
            BorderThickness = new Thickness(0.5),
            ToolTip = heat is double v ? $"{HandMatrix.GetCellLabel(r, c)} · {v * 100:0}%" : null,
            Child = new TextBlock
            {
                Text = HandMatrix.GetCellLabel(r, c),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(text.R, text.G, text.B)),
                Opacity = heat is null ? 0.45 : 1.0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    /// <summary>Cold blue (air) → amber → red (very strong).</summary>
    private static SolidColorBrush HeatBrush(double score)
    {
        Color cold = Color.FromRgb(0xBF, 0xDB, 0xFE), mid = Color.FromRgb(0xF5, 0x9E, 0x0B), hot = Color.FromRgb(0xDC, 0x26, 0x26);
        double t = Math.Clamp(score, 0.0, 1.0);
        var (a, b, k) = t < 0.5 ? (cold, mid, t / 0.5) : (mid, hot, (t - 0.5) / 0.5);
        return new SolidColorBrush(Color.FromRgb(Lerp(a.R, b.R, k), Lerp(a.G, b.G, k), Lerp(a.B, b.B, k)));
    }

    private static byte Lerp(byte a, byte b, double k) => (byte)Math.Round(a + (b - a) * k);

    private static SolidColorBrush Hex(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}
