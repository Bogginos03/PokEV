using PokEV.Engine.Cards;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Combos;

/// <summary>
/// Immutable, canonical collection of weighted starting-hand combos with O(N) card removal.
/// Combos are deduplicated and ordered by canonical Combo.Id.
/// </summary>
public sealed class HandRange
{
    private readonly WeightedCombo[] _combos;

    public static HandRange Empty { get; } = new([]);

    public static HandRange All { get; } = CreateAll();

    public static HandRange Parse(string? text) => RangeParser.Parse(text);

    private HandRange(WeightedCombo[] sortedUniqueCombos)
    {
        _combos = sortedUniqueCombos;
        double sum = 0.0;
        for (int i = 0; i < _combos.Length; i++)
        {
            sum += _combos[i].Weight;
        }

        TotalWeight = sum;
    }

    public ReadOnlySpan<WeightedCombo> CombosSpan => _combos;

    public IReadOnlyList<WeightedCombo> Combos => _combos;

    public int Count => _combos.Length;

    public double TotalWeight { get; }

    public bool IsEmpty => _combos.Length == 0;

    /// <summary>
    /// Creates a HandRange from weighted combos. Duplicate combos use the latest specified weight.
    /// Zero-weight combos are excluded.
    /// </summary>
    public static HandRange FromCombos(IEnumerable<WeightedCombo> combos)
    {
        ArgumentNullException.ThrowIfNull(combos);

        Span<double> weights = stackalloc double[Combo.TotalCombos];
        weights.Fill(-1.0);
        int activeCount = 0;

        foreach (var item in combos)
        {
            int id = item.Combo.Id;
            bool wasActive = weights[id] > 0.0;
            weights[id] = item.Weight;
            bool isActive = item.Weight > 0.0;

            if (!wasActive && isActive)
            {
                activeCount++;
            }
            else if (wasActive && !isActive)
            {
                activeCount--;
            }
        }

        if (activeCount == 0)
        {
            return Empty;
        }

        var result = new WeightedCombo[activeCount];
        var allCombos = Combo.All;
        int writeIdx = 0;
        for (int id = 0; id < Combo.TotalCombos; id++)
        {
            double w = weights[id];
            if (w > 0.0)
            {
                result[writeIdx++] = new WeightedCombo(allCombos[id], w);
            }
        }

        return new HandRange(result);
    }

    /// <summary>
    /// Returns a new HandRange keeping only combos that do not share any card with <paramref name="deadCards"/>.
    /// </summary>
    public HandRange ApplyCardRemoval(CardMask deadCards) => ApplyCardRemoval(deadCards.Bits);

    /// <summary>
    /// Returns a new HandRange keeping only combos that do not share any card with <paramref name="deadBits"/>.
    /// </summary>
    public HandRange ApplyCardRemoval(ulong deadBits)
    {
        if (deadBits == 0 || _combos.Length == 0)
        {
            return this;
        }

        // Fast count pass to allocate exact array size once
        int kept = 0;
        for (int i = 0; i < _combos.Length; i++)
        {
            if ((_combos[i].RawMask & deadBits) == 0)
            {
                kept++;
            }
        }

        if (kept == _combos.Length)
        {
            return this;
        }

        if (kept == 0)
        {
            return Empty;
        }

        var filtered = new WeightedCombo[kept];
        int writeIdx = 0;
        for (int i = 0; i < _combos.Length; i++)
        {
            var wc = _combos[i];
            if ((wc.RawMask & deadBits) == 0)
            {
                filtered[writeIdx++] = wc;
            }
        }

        return new HandRange(filtered);
    }

    public HandRange ApplyCardRemoval(IEnumerable<Card> deadCards)
    {
        ArgumentNullException.ThrowIfNull(deadCards);
        return ApplyCardRemoval(CardMask.FromCards(deadCards));
    }

    public HandRange Filter(Func<WeightedCombo, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (_combos.Length == 0)
        {
            return Empty;
        }

        var list = new List<WeightedCombo>(_combos.Length);
        for (int i = 0; i < _combos.Length; i++)
        {
            if (predicate(_combos[i]))
            {
                list.Add(_combos[i]);
            }
        }

        return list.Count == 0 ? Empty : new HandRange([.. list]);
    }

    public double GetWeight(Combo combo)
    {
        int id = combo.Id;
        int lo = 0;
        int hi = _combos.Length - 1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            int midId = _combos[mid].Combo.Id;
            if (midId == id)
            {
                return _combos[mid].Weight;
            }

            if (midId < id)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return 0.0;
    }

    public bool Contains(Combo combo) => GetWeight(combo) > 0.0;

    private static HandRange CreateAll()
    {
        var all = Combo.All;
        var result = new WeightedCombo[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            result[i] = new WeightedCombo(all[i], 1.0);
        }

        return new HandRange(result);
    }
}
