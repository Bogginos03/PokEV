namespace PokEV.Engine.Cards;

/// <summary>
/// Predefined training board textures for rapid 1-click study.
/// </summary>
public sealed record BoardPreset(
    string Id,
    string Name,
    string BoardText,
    string Description);

public static class PresetBoards
{
    public static IReadOnlyList<BoardPreset> All { get; } =
    [
        new("dry-high", "Dry High", "As Kd 7c", "Board sec avec cartes hautes (A-K-7 rainbow)"),
        new("wet-conn", "Wet Connected", "Jh Ts 9h", "Board très connecté avec tirages quinte et couleur (J-T-9 bicolore)"),
        new("paired-low", "Paired Low", "6s 6d 2c", "Board pairé bas (6-6-2 rainbow)"),
        new("monotone", "Monotone", "Qs 8s 4s", "Board monocolore (Q-8-4 tout à pique)"),
        new("low-conn", "Low Connected", "7d 6h 5s", "Board bas très connecté favorisant les ranges de défense")
    ];
}

/// <summary>
/// Helper to draw complete or incremental random boards (Flop -> Turn -> River).
/// </summary>
public static class BoardGenerator
{
    public static Card[] DrawRandomStep(
        IReadOnlyList<Card> currentBoard,
        IReadOnlyList<Card>? deadCards = null,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(currentBoard);
        random ??= Random.Shared;

        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;

        // 0..2 -> complete to 3-card Flop
        // 3    -> draw Turn (4 cards)
        // 4    -> draw River (5 cards)
        // 5+   -> deal a fresh 3-card Flop
        int targetCount = currentBoard.Count switch
        {
            < 3 => 3,
            3 => 4,
            4 => 5,
            _ => 3
        };

        var result = new List<Card>(targetCount);
        var usedMask = deadMask;

        if (currentBoard.Count is >= 1 and < 5)
        {
            for (int i = 0; i < currentBoard.Count; i++)
            {
                var c = currentBoard[i];
                if (!usedMask.Contains(c))
                {
                    result.Add(c);
                    usedMask = usedMask.Add(c);
                }
            }
        }

        var available = new List<Card>(Card.DeckSize);
        for (int i = 0; i < Card.DeckSize; i++)
        {
            var c = new Card(i);
            if (!usedMask.Contains(c))
            {
                available.Add(c);
            }
        }

        int needed = targetCount - result.Count;
        if (available.Count < needed)
        {
            throw new InvalidOperationException("Not enough remaining cards in the deck to complete the board.");
        }

        for (int i = 0; i < needed; i++)
        {
            int pick = random.Next(available.Count - i);
            result.Add(available[pick]);
            available[pick] = available[available.Count - 1 - i];
        }

        return [.. result];
    }
}
