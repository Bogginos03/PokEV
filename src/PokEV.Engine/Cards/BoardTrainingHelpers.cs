using System.Collections.Concurrent;

namespace PokEV.Engine.Cards;

/// <summary>
/// Predefined training board textures for rapid 1-click study and aggregated flop-range analysis.
/// </summary>
public sealed record BoardPreset(
    string Id,
    string Name,
    string BoardText,
    string Description,
    string DetailedExplanation,
    string ExamplesText)
{
    public BoardPreset(string id, string name, string boardText, string description)
        : this(id, name, boardText, description, description, boardText)
    {
    }
}

public readonly record struct FlopTriplet(int C0, int C1, int C2, ulong Mask);

public static class PresetBoards
{
    private static readonly ConcurrentDictionary<string, FlopTriplet[]> FlopCache = new(StringComparer.Ordinal);

    public static IReadOnlyList<BoardPreset> All { get; } =
    [
        new(
            "dry-high",
            "Dry High",
            "As Kd 7c",
            "Board sec avec cartes hautes (A-K-7 rainbow)",
            "Flop Dry High : 3 hauteurs distinctes, arc-en-ciel (rainbow), avec carte haute (Q/K/A) et faible connectivité.",
            "ex. As Kd 7c, Qh 8d 2c, Ks 9c 3d"),
        new(
            "wet-conn",
            "Wet Connected",
            "Jh Ts 9h",
            "Board très connecté avec tirages quinte et couleur (J-T-9 bicolore)",
            "Flop Wet Connected : 3 cartes moyennes/hautes connectées (écart ≤ 4) et bicolore (tirage couleur possible).",
            "ex. Jh Ts 9h, Qd Js 8d, 9c 8c 7h"),
        new(
            "paired-low",
            "Paired Low",
            "6s 6d 2c",
            "Board pairé bas (6-6-2 rainbow)",
            "Flop Paired Low : board contenant une paire avec toutes les cartes basses (≤ 8).",
            "ex. 6s 6d 2c, 7h 7c 4s, 5d 3h 3c"),
        new(
            "monotone",
            "Monotone",
            "Qs 8s 4s",
            "Board monocolore (Q-8-4 tout à pique)",
            "Flop Monotone : 3 cartes de la même couleur (tirage couleur ou couleur faite immédiate).",
            "ex. As 9s 4s, Kh 7h 2h, Qs 8s 4s"),
        new(
            "low-conn",
            "Low Connected",
            "7d 6h 5s",
            "Board bas très connecté favorisant les ranges de défense",
            "Flop Low Connected : 3 cartes basses (≤ 8) non monotones et connectées (écart ≤ 4).",
            "ex. 7d 6h 5s, 8c 6c 5d, 6h 5s 4d")
    ];

    public static bool MatchesFlop(string presetId, Card c0, Card c1, Card c2) =>
        MatchesIndices(presetId, c0.Index, c1.Index, c2.Index);

    public static bool MatchesIndices(string presetId, int b0, int b1, int b2)
    {
        int r0 = b0 >> 2, r1 = b1 >> 2, r2 = b2 >> 2;
        if (r0 < r1) (r0, r1) = (r1, r0);
        if (r1 < r2) (r1, r2) = (r2, r1);
        if (r0 < r1) (r0, r1) = (r1, r0);

        int s0 = b0 & 3, s1 = b1 & 3, s2 = b2 & 3;
        int distinctSuits = 1 + (s1 != s0 ? 1 : 0) + (s2 != s0 && s2 != s1 ? 1 : 0);
        int distinctRanks = 1 + (r1 != r0 ? 1 : 0) + (r2 != r1 ? 1 : 0);

        return presetId switch
        {
            "dry-high" =>
                distinctRanks == 3 &&
                distinctSuits == 3 &&
                r0 >= (int)Rank.Queen &&
                (r1 - r2) >= 3 &&
                (r0 - r2) >= 5 &&
                (r0 != (int)Rank.Ace || r1 >= (int)Rank.Six),

            "wet-conn" =>
                distinctRanks == 3 &&
                distinctSuits == 2 &&
                r0 >= (int)Rank.Nine &&
                r2 >= (int)Rank.Six &&
                (r0 - r2) <= 4,

            "paired-low" =>
                distinctRanks == 2 &&
                r0 <= (int)Rank.Eight,

            "monotone" =>
                distinctSuits == 1,

            "low-conn" =>
                distinctRanks == 3 &&
                distinctSuits >= 2 &&
                r0 <= (int)Rank.Eight &&
                (r0 - r2) <= 4,

            _ => false
        };
    }

    public static IReadOnlyList<FlopTriplet> GetMatchingFlops(string presetId)
    {
        return FlopCache.GetOrAdd(presetId, static id =>
        {
            var list = new List<FlopTriplet>(2048);
            for (int c0 = 0; c0 < Card.DeckSize - 2; c0++)
            {
                ulong m0 = 1UL << c0;
                for (int c1 = c0 + 1; c1 < Card.DeckSize - 1; c1++)
                {
                    ulong m1 = m0 | (1UL << c1);
                    for (int c2 = c1 + 1; c2 < Card.DeckSize; c2++)
                    {
                        if (MatchesIndices(id, c0, c1, c2))
                        {
                            list.Add(new FlopTriplet(c0, c1, c2, m1 | (1UL << c2)));
                        }
                    }
                }
            }

            return [.. list];
        });
    }
}

/// <summary>
/// Helper to draw complete or per-street random boards (Flop -> Turn -> River).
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

        var seedBoard = currentBoard.Count >= 5 ? Array.Empty<Card>() : currentBoard;
        return DrawToTargetCount(seedBoard, targetCount, deadCards, random);
    }

    public static Card[] DrawRandomFlop(
        IReadOnlyList<Card>? deadCards = null,
        Random? random = null)
    {
        return DrawToTargetCount([], 3, deadCards, random ?? Random.Shared);
    }

    public static Card[] DrawRandomTurn(
        IReadOnlyList<Card> currentBoard,
        IReadOnlyList<Card>? deadCards = null,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(currentBoard);
        var seed = currentBoard.Count >= 3 ? currentBoard.Take(3).ToArray() : currentBoard;
        return DrawToTargetCount(seed, 4, deadCards, random ?? Random.Shared);
    }

    public static Card[] DrawRandomRiver(
        IReadOnlyList<Card> currentBoard,
        IReadOnlyList<Card>? deadCards = null,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(currentBoard);
        var seed = currentBoard.Count >= 4 ? currentBoard.Take(4).ToArray() : currentBoard;
        return DrawToTargetCount(seed, 5, deadCards, random ?? Random.Shared);
    }

    public static Card[] DrawFullBoard(
        IReadOnlyList<Card>? currentBoard = null,
        IReadOnlyList<Card>? deadCards = null,
        Random? random = null)
    {
        var seed = currentBoard is { Count: >= 1 and < 5 } ? currentBoard : Array.Empty<Card>();
        return DrawToTargetCount(seed, 5, deadCards, random ?? Random.Shared);
    }

    public static Card[] DrawRandomFlopForPreset(
        string presetId,
        IReadOnlyList<Card>? deadCards = null,
        Random? random = null)
    {
        random ??= Random.Shared;
        ulong deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards).Bits : 0UL;
        var allMatching = PresetBoards.GetMatchingFlops(presetId);

        var valid = new List<FlopTriplet>(allMatching.Count);
        for (int i = 0; i < allMatching.Count; i++)
        {
            if ((allMatching[i].Mask & deadMask) == 0)
            {
                valid.Add(allMatching[i]);
            }
        }

        if (valid.Count == 0)
        {
            throw new InvalidOperationException("Aucun flop valide pour cette texture après retrait des cartes bloquées.");
        }

        var pick = valid[random.Next(valid.Count)];
        return
        [
            Card.FromIndexUnsafe(pick.C2),
            Card.FromIndexUnsafe(pick.C1),
            Card.FromIndexUnsafe(pick.C0)
        ];
    }

    private static Card[] DrawToTargetCount(
        IReadOnlyList<Card> seedBoard,
        int targetCount,
        IReadOnlyList<Card>? deadCards,
        Random random)
    {
        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;
        var result = new List<Card>(targetCount);
        var usedMask = deadMask;

        for (int i = 0; i < seedBoard.Count && result.Count < targetCount; i++)
        {
            var c = seedBoard[i];
            if (!usedMask.Contains(c))
            {
                result.Add(c);
                usedMask = usedMask.Add(c);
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
