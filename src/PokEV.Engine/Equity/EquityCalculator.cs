using System.Numerics;
using System.Runtime.CompilerServices;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Equity;

/// <summary>
/// Multi-player Texas Hold'em equity calculator supporting weighted ranges, card removal,
/// exact enumeration (&lt; 50,000 runouts by default), and parallel Monte Carlo simulation.
/// </summary>
public static class EquityCalculator
{
    public static EquityResult Calculate(
        IReadOnlyList<string> playerRanges,
        string? board = null,
        string? deadCards = null,
        EquityOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playerRanges);

        var parsedRanges = new HandRange[playerRanges.Count];
        for (int i = 0; i < playerRanges.Count; i++)
        {
            parsedRanges[i] = RangeParser.Parse(playerRanges[i]);
        }

        var boardCards = Card.ParseCards(board);
        var dead = Card.ParseCards(deadCards);
        return Calculate(parsedRanges, boardCards, dead, options, cancellationToken);
    }

    public static EquityResult Calculate(
        IReadOnlyList<HandRange> playerRanges,
        IReadOnlyList<Card>? board = null,
        IReadOnlyList<Card>? deadCards = null,
        EquityOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playerRanges);
        if (playerRanges.Count < 2)
        {
            throw new ArgumentException("At least 2 players are required for equity calculation.", nameof(playerRanges));
        }

        options ??= new EquityOptions();
        if (options.ExactRunoutThreshold < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "ExactRunoutThreshold cannot be negative.");
        }

        if (options.MonteCarloSamples <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MonteCarloSamples must be positive.");
        }

        int boardCount = board?.Count ?? 0;
        if (boardCount > 5)
        {
            throw new ArgumentException($"Board cannot contain more than 5 cards (got {boardCount}).", nameof(board));
        }

        var boardMask = board is { Count: > 0 } ? CardMask.FromCards(board) : CardMask.Empty;
        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;

        if (boardMask.Overlaps(deadMask))
        {
            throw new ArgumentException("Board cards and dead cards cannot overlap.");
        }

        var baseDeadMask = boardMask | deadMask;
        int playerCount = playerRanges.Count;
        int cardsToDeal = 5 - boardCount;
        int remainingAfterAllHands = Card.DeckSize - baseDeadMask.Count - (2 * playerCount);

        if (remainingAfterAllHands < cardsToDeal)
        {
            throw new ArgumentException(
                $"Not enough cards in the deck ({remainingAfterAllHands} remaining after hole/dead/board cards, need {cardsToDeal} for board completion).");
        }

        var filteredRanges = new HandRange[playerCount];
        for (int i = 0; i < playerCount; i++)
        {
            var range = playerRanges[i] ?? throw new ArgumentNullException(nameof(playerRanges), $"Player {i} range is null.");
            var filtered = range.ApplyCardRemoval(baseDeadMask);
            if (filtered.IsEmpty)
            {
                throw new ArgumentException($"Player {i} has no valid combinations remaining after board/dead card removal.");
            }

            filteredRanges[i] = filtered;
        }

        long boardRunoutsPerMatchup = Binomial(remainingAfterAllHands, cardsToDeal);

        // Scan valid non-overlapping matchups up to the threshold limit
        long maxMatchupsBeforeThreshold = options.ExactRunoutThreshold > 0
            ? (options.ExactRunoutThreshold - 1) / boardRunoutsPerMatchup
            : -1;

        var exactMatchups = maxMatchupsBeforeThreshold >= 0
            ? CollectMatchupsUpToLimit(filteredRanges, maxMatchupsBeforeThreshold + 1)
            : null;

        if (exactMatchups is not null && exactMatchups.Count == 0)
        {
            throw new ArgumentException("No valid non-overlapping hand combinations exist across players.");
        }

        if (exactMatchups is not null && exactMatchups.Count <= maxMatchupsBeforeThreshold)
        {
            return RunExact(
                filteredRanges,
                exactMatchups,
                boardMask.Bits,
                baseDeadMask.Bits,
                cardsToDeal,
                boardRunoutsPerMatchup,
                options,
                cancellationToken);
        }

        return RunMonteCarlo(
            filteredRanges,
            boardMask.Bits,
            baseDeadMask.Bits,
            cardsToDeal,
            options,
            cancellationToken);
    }

    private readonly record struct ValidMatchup(ulong[] HandMasks, ulong CombinedHandsMask, double Weight);

    private static List<ValidMatchup>? CollectMatchupsUpToLimit(HandRange[] filteredRanges, long stopAtCount)
    {
        int playerCount = filteredRanges.Length;
        var matchups = new List<ValidMatchup>((int)Math.Min(stopAtCount, 4096));
        var currentMasks = new ulong[playerCount];

        bool Recurse(int playerIdx, ulong usedMask, double accumulatedWeight)
        {
            var combos = filteredRanges[playerIdx].CombosSpan;
            if (playerIdx == playerCount - 1)
            {
                for (int i = 0; i < combos.Length; i++)
                {
                    ulong handMask = combos[i].RawMask;
                    if ((handMask & usedMask) != 0)
                    {
                        continue;
                    }

                    var handMasks = new ulong[playerCount];
                    Array.Copy(currentMasks, handMasks, playerCount - 1);
                    handMasks[playerCount - 1] = handMask;

                    matchups.Add(new ValidMatchup(
                        handMasks,
                        usedMask | handMask,
                        accumulatedWeight * combos[i].Weight));

                    if (matchups.Count >= stopAtCount)
                    {
                        return false;
                    }
                }

                return true;
            }

            for (int i = 0; i < combos.Length; i++)
            {
                ulong handMask = combos[i].RawMask;
                if ((handMask & usedMask) != 0)
                {
                    continue;
                }

                currentMasks[playerIdx] = handMask;
                if (!Recurse(playerIdx + 1, usedMask | handMask, accumulatedWeight * combos[i].Weight))
                {
                    return false;
                }
            }

            return true;
        }

        Recurse(0, 0UL, 1.0);
        return matchups;
    }

    private static EquityResult RunExact(
        HandRange[] filteredRanges,
        List<ValidMatchup> matchups,
        ulong boardMask,
        ulong baseDeadMask,
        int cardsToDeal,
        long boardRunoutsPerMatchup,
        EquityOptions options,
        CancellationToken cancellationToken)
    {
        int playerCount = filteredRanges.Length;
        long totalRunouts = matchups.Count * boardRunoutsPerMatchup;

        var winTotal = new double[playerCount];
        var tieTotal = new double[playerCount];
        var tieEqTotal = new double[playerCount];
        double totalWeight = 0.0;

        bool runParallel = options.UseParallel && totalRunouts >= 2000 && matchups.Count > 1;
        if (runParallel)
        {
            object mergeLock = new();
            var parallelOptions = new ParallelOptions { CancellationToken = cancellationToken };
            Parallel.For(
                0,
                matchups.Count,
                parallelOptions,
                () => (
                    Win: new double[playerCount],
                    Tie: new double[playerCount],
                    TieEq: new double[playerCount],
                    Scores: new int[playerCount],
                    PlayerBoardMasks: new ulong[playerCount],
                    Weight: 0.0),
                (mIdx, _, local) =>
                {
                    if ((mIdx & 31) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    var matchup = matchups[mIdx];
                    for (int p = 0; p < playerCount; p++)
                    {
                        local.PlayerBoardMasks[p] = matchup.HandMasks[p] | boardMask;
                    }

                    EvaluateMatchupRunouts(
                        local.PlayerBoardMasks,
                        baseDeadMask | matchup.CombinedHandsMask,
                        cardsToDeal,
                        matchup.Weight,
                        local.Scores,
                        local.Win,
                        local.Tie,
                        local.TieEq,
                        ref local.Weight);

                    return local;
                },
                local =>
                {
                    lock (mergeLock)
                    {
                        totalWeight += local.Weight;
                        for (int p = 0; p < playerCount; p++)
                        {
                            winTotal[p] += local.Win[p];
                            tieTotal[p] += local.Tie[p];
                            tieEqTotal[p] += local.TieEq[p];
                        }
                    }
                });
        }
        else
        {
            var scores = new int[playerCount];
            var playerBoardMasks = new ulong[playerCount];
            for (int mIdx = 0; mIdx < matchups.Count; mIdx++)
            {
                if ((mIdx & 31) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var matchup = matchups[mIdx];
                for (int p = 0; p < playerCount; p++)
                {
                    playerBoardMasks[p] = matchup.HandMasks[p] | boardMask;
                }

                EvaluateMatchupRunouts(
                    playerBoardMasks,
                    baseDeadMask | matchup.CombinedHandsMask,
                    cardsToDeal,
                    matchup.Weight,
                    scores,
                    winTotal,
                    tieTotal,
                    tieEqTotal,
                    ref totalWeight);
            }
        }

        return BuildResult(
            CalculationMode.Exact,
            totalRunouts,
            totalRunouts,
            filteredRanges,
            winTotal,
            tieTotal,
            tieEqTotal,
            totalWeight);
    }

    private static void EvaluateMatchupRunouts(
        ulong[] playerBoardMasks,
        ulong usedMask,
        int cardsToDeal,
        double matchupWeight,
        int[] scores,
        double[] winAcc,
        double[] tieAcc,
        double[] tieEqAcc,
        ref double totalWeightAcc)
    {
        if (cardsToDeal == 0)
        {
            ScoreShowdown(playerBoardMasks, 0UL, matchupWeight, scores, winAcc, tieAcc, tieEqAcc);
            totalWeightAcc += matchupWeight;
            return;
        }

        Span<ulong> remMasks = stackalloc ulong[Card.DeckSize];
        int remCount = 0;
        ulong available = (~usedMask) & CardMask.AllCardsBits;
        while (available != 0)
        {
            int idx = BitOperations.TrailingZeroCount(available);
            remMasks[remCount++] = 1UL << idx;
            available &= available - 1;
        }

        switch (cardsToDeal)
        {
            case 1:
                for (int i = 0; i < remCount; i++)
                {
                    ScoreShowdown(playerBoardMasks, remMasks[i], matchupWeight, scores, winAcc, tieAcc, tieEqAcc);
                    totalWeightAcc += matchupWeight;
                }
                break;

            case 2:
                for (int i = 0; i < remCount - 1; i++)
                {
                    ulong m1 = remMasks[i];
                    for (int j = i + 1; j < remCount; j++)
                    {
                        ScoreShowdown(playerBoardMasks, m1 | remMasks[j], matchupWeight, scores, winAcc, tieAcc, tieEqAcc);
                        totalWeightAcc += matchupWeight;
                    }
                }
                break;

            case 3:
                for (int i = 0; i < remCount - 2; i++)
                {
                    ulong m1 = remMasks[i];
                    for (int j = i + 1; j < remCount - 1; j++)
                    {
                        ulong m2 = m1 | remMasks[j];
                        for (int k = j + 1; k < remCount; k++)
                        {
                            ScoreShowdown(playerBoardMasks, m2 | remMasks[k], matchupWeight, scores, winAcc, tieAcc, tieEqAcc);
                            totalWeightAcc += matchupWeight;
                        }
                    }
                }
                break;

            case 4:
                for (int i = 0; i < remCount - 3; i++)
                {
                    ulong m1 = remMasks[i];
                    for (int j = i + 1; j < remCount - 2; j++)
                    {
                        ulong m2 = m1 | remMasks[j];
                        for (int k = j + 1; k < remCount - 1; k++)
                        {
                            ulong m3 = m2 | remMasks[k];
                            for (int l = k + 1; l < remCount; l++)
                            {
                                ScoreShowdown(playerBoardMasks, m3 | remMasks[l], matchupWeight, scores, winAcc, tieAcc, tieEqAcc);
                                totalWeightAcc += matchupWeight;
                            }
                        }
                    }
                }
                break;

            case 5:
                for (int i = 0; i < remCount - 4; i++)
                {
                    ulong m1 = remMasks[i];
                    for (int j = i + 1; j < remCount - 3; j++)
                    {
                        ulong m2 = m1 | remMasks[j];
                        for (int k = j + 1; k < remCount - 2; k++)
                        {
                            ulong m3 = m2 | remMasks[k];
                            for (int l = k + 1; l < remCount - 1; l++)
                            {
                                ulong m4 = m3 | remMasks[l];
                                for (int m = l + 1; m < remCount; m++)
                                {
                                    ScoreShowdown(playerBoardMasks, m4 | remMasks[m], matchupWeight, scores, winAcc, tieAcc, tieEqAcc);
                                    totalWeightAcc += matchupWeight;
                                }
                            }
                        }
                    }
                }
                break;
        }
    }

    private static EquityResult RunMonteCarlo(
        HandRange[] filteredRanges,
        ulong boardMask,
        ulong baseDeadMask,
        int cardsToDeal,
        EquityOptions options,
        CancellationToken cancellationToken)
    {
        int playerCount = filteredRanges.Length;
        int totalSamples = options.MonteCarloSamples;

        var aliasTables = new AliasTable[playerCount];
        for (int p = 0; p < playerCount; p++)
        {
            aliasTables[p] = AliasTable.Create(filteredRanges[p].CombosSpan);
        }

        // Precompute remaining deck card masks excluding board & dead cards
        var baseRemList = new List<ulong>(Card.DeckSize);
        ulong availableBase = (~baseDeadMask) & CardMask.AllCardsBits;
        while (availableBase != 0)
        {
            int idx = BitOperations.TrailingZeroCount(availableBase);
            baseRemList.Add(1UL << idx);
            availableBase &= availableBase - 1;
        }

        ulong[] baseRemainingMasks = [.. baseRemList];

        // Check quickly if rejection sampling has very high collision rate; if so, prebuild exact valid-matchup alias table when feasible
        AliasTable? jointMatchupTable = null;
        ValidMatchup[]? jointMatchups = null;
        var probeRng = new Xoshiro256StarStar(options.Seed ?? (ulong)Random.Shared.NextInt64());
        if (!CanSampleWithModerateRejection(filteredRanges, aliasTables, ref probeRng))
        {
            var collected = CollectMatchupsUpToLimit(filteredRanges, 500_000);
            if (collected is not null)
            {
                if (collected.Count == 0)
                {
                    throw new ArgumentException("No valid non-overlapping hand combinations exist across players.");
                }

                if (collected.Count < 500_000)
                {
                    jointMatchups = [.. collected];
                    var jointWeights = new double[jointMatchups.Length];
                    for (int i = 0; i < jointMatchups.Length; i++)
                    {
                        jointWeights[i] = jointMatchups[i].Weight;
                    }

                    jointMatchupTable = AliasTable.Create(jointWeights);
                }
            }
        }

        int workerCount = options.UseParallel ? Math.Min(Environment.ProcessorCount, totalSamples) : 1;
        ulong baseSeed = options.Seed ?? (ulong)Random.Shared.NextInt64();

        var winTotal = new double[playerCount];
        var tieTotal = new double[playerCount];
        var tieEqTotal = new double[playerCount];
        object mergeLock = new();

        void RunWorker(int workerIndex)
        {
            int start = (int)((long)workerIndex * totalSamples / workerCount);
            int end = (int)((long)(workerIndex + 1) * totalSamples / workerCount);
            int workerSamples = end - start;
            if (workerSamples <= 0)
            {
                return;
            }

            var rng = new Xoshiro256StarStar(SplitMix64(baseSeed + (ulong)workerIndex * 0x9E3779B97F4A7C15UL));
            var localWin = new double[playerCount];
            var localTie = new double[playerCount];
            var localTieEq = new double[playerCount];
            var scores = new int[playerCount];
            var playerBoardMasks = new ulong[playerCount];
            Span<ulong> deckScratch = stackalloc ulong[Card.DeckSize];
            int remainingAfterPlayers = baseRemainingMasks.Length - (2 * playerCount);
            bool useSwapSampling = remainingAfterPlayers < 16;

            for (int s = 0; s < workerSamples; s++)
            {
                if ((s & 4095) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                ulong playersMask = 0;
                if (jointMatchupTable is not null && jointMatchups is not null)
                {
                    var matchup = jointMatchups[jointMatchupTable.Sample(ref rng)];
                    playersMask = matchup.CombinedHandsMask;
                    for (int p = 0; p < playerCount; p++)
                    {
                        playerBoardMasks[p] = matchup.HandMasks[p] | boardMask;
                    }
                }
                else
                {
                    while (true)
                    {
                        ulong used = 0;
                        bool collision = false;
                        for (int p = 0; p < playerCount; p++)
                        {
                            ulong handMask = filteredRanges[p].CombosSpan[aliasTables[p].Sample(ref rng)].RawMask;
                            if ((handMask & used) != 0)
                            {
                                collision = true;
                                break;
                            }

                            used |= handMask;
                            playerBoardMasks[p] = handMask | boardMask;
                        }

                        if (!collision)
                        {
                            playersMask = used;
                            break;
                        }
                    }
                }

                ulong runoutMask = 0;
                if (cardsToDeal > 0)
                {
                    if (!useSwapSampling)
                    {
                        ulong forbidden = playersMask;
                        int baseLen = baseRemainingMasks.Length;
                        for (int c = 0; c < cardsToDeal; c++)
                        {
                            ulong drawn;
                            do
                            {
                                drawn = baseRemainingMasks[rng.NextInt(baseLen)];
                            } while ((drawn & forbidden) != 0);

                            forbidden |= drawn;
                            runoutMask |= drawn;
                        }
                    }
                    else
                    {
                        int count = 0;
                        for (int i = 0; i < baseRemainingMasks.Length; i++)
                        {
                            ulong m = baseRemainingMasks[i];
                            if ((m & playersMask) == 0)
                            {
                                deckScratch[count++] = m;
                            }
                        }

                        for (int c = 0; c < cardsToDeal; c++)
                        {
                            int pick = c + rng.NextInt(count - c);
                            ulong cardMask = deckScratch[pick];
                            deckScratch[pick] = deckScratch[c];
                            runoutMask |= cardMask;
                        }
                    }
                }

                ScoreShowdown(playerBoardMasks, runoutMask, 1.0, scores, localWin, localTie, localTieEq);
            }

            lock (mergeLock)
            {
                for (int p = 0; p < playerCount; p++)
                {
                    winTotal[p] += localWin[p];
                    tieTotal[p] += localTie[p];
                    tieEqTotal[p] += localTieEq[p];
                }
            }
        }

        if (workerCount == 1)
        {
            RunWorker(0);
        }
        else
        {
            Parallel.For(0, workerCount, new ParallelOptions { CancellationToken = cancellationToken }, RunWorker);
        }

        return BuildResult(
            CalculationMode.MonteCarlo,
            totalSamples,
            exactTotalRunouts: null,
            filteredRanges,
            winTotal,
            tieTotal,
            tieEqTotal,
            totalSamples);
    }

    private static bool CanSampleWithModerateRejection(
        HandRange[] filteredRanges,
        AliasTable[] aliasTables,
        ref Xoshiro256StarStar rng)
    {
        const int ProbeAttempts = 64;
        int successes = 0;
        for (int attempt = 0; attempt < ProbeAttempts; attempt++)
        {
            ulong used = 0;
            bool ok = true;
            for (int p = 0; p < filteredRanges.Length; p++)
            {
                ulong handMask = filteredRanges[p].CombosSpan[aliasTables[p].Sample(ref rng)].RawMask;
                if ((handMask & used) != 0)
                {
                    ok = false;
                    break;
                }

                used |= handMask;
            }

            if (ok)
            {
                successes++;
                if (successes >= 4)
                {
                    return true;
                }
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ScoreShowdown(
        ulong[] playerBoardMasks,
        ulong runoutMask,
        double weight,
        int[] scores,
        double[] winAcc,
        double[] tieAcc,
        double[] tieEqAcc)
    {
        int playerCount = playerBoardMasks.Length;
        int bestScore = int.MinValue;
        int winnerCount = 0;

        for (int p = 0; p < playerCount; p++)
        {
            int score = HandEvaluator.EvaluateMaskUnchecked(playerBoardMasks[p] | runoutMask);
            scores[p] = score;
            if (score > bestScore)
            {
                bestScore = score;
                winnerCount = 1;
            }
            else if (score == bestScore)
            {
                winnerCount++;
            }
        }

        if (winnerCount == 1)
        {
            for (int p = 0; p < playerCount; p++)
            {
                if (scores[p] == bestScore)
                {
                    winAcc[p] += weight;
                    break;
                }
            }
        }
        else
        {
            double share = weight / winnerCount;
            for (int p = 0; p < playerCount; p++)
            {
                if (scores[p] == bestScore)
                {
                    tieAcc[p] += weight;
                    tieEqAcc[p] += share;
                }
            }
        }
    }

    private static EquityResult BuildResult(
        CalculationMode mode,
        long runoutsEvaluated,
        long? exactTotalRunouts,
        HandRange[] filteredRanges,
        double[] winTotal,
        double[] tieTotal,
        double[] tieEqTotal,
        double totalWeight)
    {
        var players = new PlayerEquity[filteredRanges.Length];
        for (int p = 0; p < filteredRanges.Length; p++)
        {
            double winRate = totalWeight > 0 ? PercentageFormatter.ClampUnit(winTotal[p] / totalWeight) : 0.0;
            double tieRate = totalWeight > 0 ? PercentageFormatter.ClampUnit(tieTotal[p] / totalWeight) : 0.0;
            double tieEq = totalWeight > 0 ? PercentageFormatter.ClampUnit(tieEqTotal[p] / totalWeight) : 0.0;
            double equity = PercentageFormatter.ClampUnit(winRate + tieEq);

            players[p] = new PlayerEquity(
                PlayerIndex: p,
                Equity: equity,
                WinRate: winRate,
                TieRate: tieRate,
                TieEquity: tieEq,
                AvailableCombos: filteredRanges[p].Count,
                AvailableWeight: filteredRanges[p].TotalWeight,
                StandardError: mode == CalculationMode.MonteCarlo && totalWeight > 0
                    ? Math.Sqrt(equity * (1.0 - equity) / totalWeight)
                    : 0.0);
        }

        return new EquityResult(mode, runoutsEvaluated, exactTotalRunouts, players);
    }

    private static long Binomial(int n, int k)
    {
        if (k < 0 || k > n) return 0;
        if (k == 0 || k == n) return 1;
        k = Math.Min(k, n - k);

        long result = 1;
        for (int i = 1; i <= k; i++)
        {
            result = result * (n - k + i) / i;
        }

        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    /// <summary>
    /// Vose's Alias Method for O(1) weighted discrete sampling.
    /// </summary>
    private sealed class AliasTable
    {
        private readonly double[] _prob;
        private readonly int[] _alias;
        private readonly int _length;

        private AliasTable(double[] prob, int[] alias)
        {
            _prob = prob;
            _alias = alias;
            _length = prob.Length;
        }

        public static AliasTable Create(ReadOnlySpan<WeightedCombo> combos)
        {
            var weights = new double[combos.Length];
            for (int i = 0; i < combos.Length; i++)
            {
                weights[i] = combos[i].Weight;
            }

            return Create(weights);
        }

        public static AliasTable Create(ReadOnlySpan<double> weights)
        {
            int n = weights.Length;
            var prob = new double[n];
            var alias = new int[n];
            var scaled = new double[n];

            double sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                sum += weights[i];
            }

            var small = new Stack<int>(n);
            var large = new Stack<int>(n);

            for (int i = 0; i < n; i++)
            {
                scaled[i] = weights[i] * n / sum;
                if (scaled[i] < 1.0)
                {
                    small.Push(i);
                }
                else
                {
                    large.Push(i);
                }
            }

            while (small.Count > 0 && large.Count > 0)
            {
                int l = small.Pop();
                int g = large.Pop();

                prob[l] = scaled[l];
                alias[l] = g;

                scaled[g] = (scaled[g] + scaled[l]) - 1.0;
                if (scaled[g] < 1.0)
                {
                    small.Push(g);
                }
                else
                {
                    large.Push(g);
                }
            }

            while (large.Count > 0)
            {
                int g = large.Pop();
                prob[g] = 1.0;
                alias[g] = g;
            }

            while (small.Count > 0)
            {
                int l = small.Pop();
                prob[l] = 1.0;
                alias[l] = l;
            }

            return new AliasTable(prob, alias);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Sample(ref Xoshiro256StarStar rng)
        {
            int column = rng.NextInt(_length);
            return rng.NextDouble() < _prob[column] ? column : _alias[column];
        }
    }

    private struct Xoshiro256StarStar
    {
        private ulong _s0, _s1, _s2, _s3;

        public Xoshiro256StarStar(ulong seed)
        {
            _s0 = SplitMix64(seed);
            _s1 = SplitMix64(_s0);
            _s2 = SplitMix64(_s1);
            _s3 = SplitMix64(_s2);
            if ((_s0 | _s1 | _s2 | _s3) == 0)
            {
                _s0 = 1;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong NextUInt64()
        {
            ulong result = BitOperations.RotateLeft(_s1 * 5, 7) * 9;
            ulong t = _s1 << 17;

            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;

            _s2 ^= t;
            _s3 = BitOperations.RotateLeft(_s3, 45);

            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextInt(int maxExclusive) =>
            (int)(((ulong)(uint)maxExclusive * (NextUInt64() >> 32)) >> 32);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));
    }
}
