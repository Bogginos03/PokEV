using System.Runtime.CompilerServices;

namespace PokEV.Engine.Combos;

/// <summary>
/// A two-card combo paired with a selection weight in [0.0, 1.0].
/// </summary>
public readonly record struct WeightedCombo
{
    public Combo Combo { get; }
    public double Weight { get; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public WeightedCombo(Combo combo, double weight)
    {
        if (double.IsNaN(weight) || weight < 0.0 || weight > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "Combo weight must be between 0.0 and 1.0.");
        }

        Combo = combo;
        Weight = weight;
    }

    public ulong RawMask
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Combo.RawMask;
    }

    public override string ToString() =>
        Weight >= 1.0 - 1e-9
            ? Combo.ToString()
            : $"{Weight * 100.0:0.##}%:{Combo}";
}
