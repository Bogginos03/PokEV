using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Desktop.ViewModels;

public sealed record TrainingAnswerRecord(
    int QuestionIndex,
    string SpotSummary,
    string UserGuessText,
    string ActualText,
    string ErrorText,
    string PointsAddedText,
    Brush BadgeBgBrush,
    Brush BadgeBorderBrush,
    Brush BadgeTextBrush);

public enum PerformanceCurveFilter
{
    All = 0,
    EquityOnly = 1,
    HitRateOnly = 2
}

public sealed record TrainingSessionRowViewModel(
    string DateText,
    string ModeLabel,
    string ScoreText,
    string AverageErrorText,
    Brush ModeBrush);

public sealed class TrainingViewModel : ObservableObject
{
    public const int QuestionsPerSession = 10;

    private static readonly SolidColorBrush GreenBg = CreateBrush(0xEC, 0xFD, 0xF5);
    private static readonly SolidColorBrush GreenBorder = CreateBrush(0xA7, 0xF3, 0xD0);
    private static readonly SolidColorBrush GreenText = CreateBrush(0x05, 0x96, 0x69);

    private static readonly SolidColorBrush YellowBg = CreateBrush(0xFE, 0xFC, 0xE8);
    private static readonly SolidColorBrush YellowBorder = CreateBrush(0xFE, 0xF0, 0x8A);
    private static readonly SolidColorBrush YellowText = CreateBrush(0xCA, 0x8A, 0x04);

    private static readonly SolidColorBrush OrangeBg = CreateBrush(0xFF, 0xF7, 0xED);
    private static readonly SolidColorBrush OrangeBorder = CreateBrush(0xFD, 0xBA, 0x74);
    private static readonly SolidColorBrush OrangeText = CreateBrush(0xEA, 0x58, 0x0C);

    private static readonly SolidColorBrush RedBg = CreateBrush(0xFE, 0xF2, 0xF2);
    private static readonly SolidColorBrush RedBorder = CreateBrush(0xFE, 0xCA, 0xCA);
    private static readonly SolidColorBrush RedText = CreateBrush(0xDC, 0x26, 0x26);

    private static readonly SolidColorBrush EquityModeBrush = CreateBrush(0x25, 0x63, 0xEB);
    private static readonly SolidColorBrush HitRateModeBrush = CreateBrush(0x05, 0x96, 0x69);

    private readonly TrainingQuizService _quizService;
    private readonly JsonTrainingHistoryRepository _historyRepository;
    private IReadOnlyList<TrainingSessionRecord> _allSavedSessions = [];
    private CancellationTokenSource? _genCts;

    private bool _isPerformanceView;
    private TrainingMode _selectedMode = TrainingMode.Equity;
    private EquityQuestionScope _selectedEquityScope = EquityQuestionScope.Mixed;
    private TrainingPeriod _selectedPeriod = TrainingPeriod.OneMonth;
    private PerformanceCurveFilter _selectedCurveFilter = PerformanceCurveFilter.All;

    private TrainingQuestion? _currentQuestion;
    private int _questionNumber = 1;
    private double _totalScore;
    private double _totalAbsoluteError;
    private bool _isAnswerSubmitted;
    private bool _isSessionComplete;
    private bool _isGeneratingQuestion;
    private bool _sessionSaved;

    private double _estimatedPercent = 50.0;

    private string _spotTitle = string.Empty;
    private string _spotSubtitle = string.Empty;
    private string _heroPosition = "BTN";
    private string _heroRangeName = string.Empty;
    private string _villainPosition = "BB";
    private string _villainRangeName = string.Empty;
    private bool _isPreflopSpot;
    private string _questionPrompt = string.Empty;

    private string _actualPercentText = "—";
    private string _submittedGuessText = "—";
    private string _errorPointsText = "—";
    private string _pointsAddedText = "—";
    private string _explanationText = string.Empty;

    private Brush _severityBgBrush = GreenBg;
    private Brush _severityBorderBrush = GreenBorder;
    private Brush _severityTextBrush = GreenText;

    private bool _isSecondaryMatrixLocked;

    private string _bestScoreOverallText = "—";
    private string _bestScoreEquityText = "—";
    private string _bestScoreHitRateText = "—";
    private string _averageScoreText = "—";
    private string _sessionCountText = "0";
    private string _progressionText = "—";

    public TrainingViewModel(AutoRangeLibrary library, JsonTrainingHistoryRepository? historyRepository = null)
    {
        _quizService = new TrainingQuizService(library);
        _historyRepository = historyRepository ?? new JsonTrainingHistoryRepository();

        FlopCards = new ObservableCollection<BoardCardSlotViewModel>();
        HeroCards = new ObservableCollection<BoardCardSlotViewModel>();
        History = new ObservableCollection<TrainingAnswerRecord>();
        EquityChartSessions = new ObservableCollection<TrainingSessionRecord>();
        HitRateChartSessions = new ObservableCollection<TrainingSessionRecord>();
        RecentSessions = new ObservableCollection<TrainingSessionRowViewModel>();

        HeroRangeMatrix = new MiniMatrixViewModel();
        VillainRangeMatrix = new MiniMatrixViewModel();

        ShowQuizCommand = new RelayCommand(() => IsPerformanceView = false);
        ShowPerformanceCommand = new RelayCommand(() =>
        {
            RefreshPerformanceDashboard();
            IsPerformanceView = true;
        });

        SwitchModeCommand = new RelayCommand<string>(s =>
        {
            if (Enum.TryParse<TrainingMode>(s, out var m))
            {
                if (IsPerformanceView) IsPerformanceView = false;
                if (m != SelectedMode) SelectedMode = m;
            }
        });
        SwitchEquityScopeCommand = new RelayCommand<string>(s =>
        {
            if (Enum.TryParse<EquityQuestionScope>(s, out var scope) && scope != SelectedEquityScope)
            {
                SelectedEquityScope = scope;
            }
        });
        SelectPeriodCommand = new RelayCommand<string>(s =>
        {
            if (Enum.TryParse<TrainingPeriod>(s, out var p) && p != SelectedPeriod)
            {
                SelectedPeriod = p;
            }
        });
        SelectCurveFilterCommand = new RelayCommand<string>(s =>
        {
            if (Enum.TryParse<PerformanceCurveFilter>(s, out var cf) && cf != SelectedCurveFilter)
            {
                SelectedCurveFilter = cf;
            }
        });

        SubmitAnswerCommand = new RelayCommand(SubmitAnswer, () => !IsAnswerSubmitted && !IsGeneratingQuestion && _currentQuestion is not null);
        NextQuestionCommand = new RelayCommand(() => _ = AdvanceOrFinishAsync(), () => IsAnswerSubmitted && !IsGeneratingQuestion);
        RestartSessionCommand = new RelayCommand(StartNewSession);

        LoadHistoryAndRefreshDashboard();
        StartNewSession();
    }

    public ObservableCollection<BoardCardSlotViewModel> FlopCards { get; }
    public ObservableCollection<BoardCardSlotViewModel> HeroCards { get; }
    public ObservableCollection<TrainingAnswerRecord> History { get; }
    public ObservableCollection<TrainingSessionRecord> EquityChartSessions { get; }
    public ObservableCollection<TrainingSessionRecord> HitRateChartSessions { get; }
    public ObservableCollection<TrainingSessionRowViewModel> RecentSessions { get; }

    public MiniMatrixViewModel HeroRangeMatrix { get; }
    public MiniMatrixViewModel VillainRangeMatrix { get; }

    public RelayCommand ShowQuizCommand { get; }
    public RelayCommand ShowPerformanceCommand { get; }
    public RelayCommand<string> SwitchModeCommand { get; }
    public RelayCommand<string> SwitchEquityScopeCommand { get; }
    public RelayCommand<string> SelectPeriodCommand { get; }
    public RelayCommand<string> SelectCurveFilterCommand { get; }
    public RelayCommand SubmitAnswerCommand { get; }
    public RelayCommand NextQuestionCommand { get; }
    public RelayCommand RestartSessionCommand { get; }

    public bool IsPerformanceView
    {
        get => _isPerformanceView;
        set
        {
            if (SetProperty(ref _isPerformanceView, value))
            {
                OnPropertyChanged(nameof(IsQuizSubView));
                OnPropertyChanged(nameof(ShowEquityScopeSelector));
            }
        }
    }

    public bool IsQuizSubView => !IsPerformanceView;
    public bool ShowEquityScopeSelector => IsEquityMode && IsQuizSubView;

    public TrainingMode SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (SetProperty(ref _selectedMode, value))
            {
                OnPropertyChanged(nameof(IsEquityMode));
                OnPropertyChanged(nameof(IsHitRateMode));
                OnPropertyChanged(nameof(ShowEquityScopeSelector));
                StartNewSession();
            }
        }
    }

    public bool IsEquityMode => SelectedMode == TrainingMode.Equity;
    public bool IsHitRateMode => SelectedMode == TrainingMode.RangeHitRate;

    public EquityQuestionScope SelectedEquityScope
    {
        get => _selectedEquityScope;
        set
        {
            if (SetProperty(ref _selectedEquityScope, value))
            {
                OnPropertyChanged(nameof(IsScopeMixed));
                OnPropertyChanged(nameof(IsScopePreflop));
                OnPropertyChanged(nameof(IsScopeFlop));
                StartNewSession();
            }
        }
    }

    public bool IsScopeMixed => SelectedEquityScope == EquityQuestionScope.Mixed;
    public bool IsScopePreflop => SelectedEquityScope == EquityQuestionScope.PreflopOnly;
    public bool IsScopeFlop => SelectedEquityScope == EquityQuestionScope.FlopOnly;

    public TrainingPeriod SelectedPeriod
    {
        get => _selectedPeriod;
        set
        {
            if (SetProperty(ref _selectedPeriod, value))
            {
                OnPropertyChanged(nameof(IsPeriodOneMonth));
                OnPropertyChanged(nameof(IsPeriodOneYear));
                OnPropertyChanged(nameof(IsPeriodAll));
                RefreshPerformanceDashboard();
            }
        }
    }

    public bool IsPeriodOneMonth => SelectedPeriod == TrainingPeriod.OneMonth;
    public bool IsPeriodOneYear => SelectedPeriod == TrainingPeriod.OneYear;
    public bool IsPeriodAll => SelectedPeriod == TrainingPeriod.All;

    public PerformanceCurveFilter SelectedCurveFilter
    {
        get => _selectedCurveFilter;
        set
        {
            if (SetProperty(ref _selectedCurveFilter, value))
            {
                OnPropertyChanged(nameof(IsCurveAll));
                OnPropertyChanged(nameof(IsCurveEquity));
                OnPropertyChanged(nameof(IsCurveHitRate));
                OnPropertyChanged(nameof(ShowEquityCurve));
                OnPropertyChanged(nameof(ShowHitRateCurve));
            }
        }
    }

    public bool IsCurveAll => SelectedCurveFilter == PerformanceCurveFilter.All;
    public bool IsCurveEquity => SelectedCurveFilter == PerformanceCurveFilter.EquityOnly;
    public bool IsCurveHitRate => SelectedCurveFilter == PerformanceCurveFilter.HitRateOnly;
    public bool ShowEquityCurve => SelectedCurveFilter is PerformanceCurveFilter.All or PerformanceCurveFilter.EquityOnly;
    public bool ShowHitRateCurve => SelectedCurveFilter is PerformanceCurveFilter.All or PerformanceCurveFilter.HitRateOnly;

    public int QuestionNumber
    {
        get => _questionNumber;
        private set
        {
            if (SetProperty(ref _questionNumber, value))
            {
                OnPropertyChanged(nameof(ProgressText));
                OnPropertyChanged(nameof(ProgressFraction));
                OnPropertyChanged(nameof(NextButtonText));
            }
        }
    }

    public string ProgressText => $"Question {QuestionNumber} / {QuestionsPerSession}";
    public double ProgressFraction => (double)QuestionNumber / QuestionsPerSession;
    public string NextButtonText => QuestionNumber >= QuestionsPerSession ? "Voir le bilan final →" : "Question suivante →";

    public double TotalScore
    {
        get => _totalScore;
        private set
        {
            if (SetProperty(ref _totalScore, value))
            {
                OnPropertyChanged(nameof(TotalScoreText));
                OnPropertyChanged(nameof(FinalRatingText));
            }
        }
    }

    public string TotalScoreText => $"{TotalScore.ToString("0.0", CultureInfo.CurrentCulture)} pts";

    public string AverageErrorText
    {
        get
        {
            int count = History.Count;
            if (count == 0) return "0.000 %";
            return PercentageFormatter.Format(_totalAbsoluteError / count);
        }
    }

    public string FinalRatingText => TotalScore switch
    {
        <= 25.0 => "Précision exceptionnelle · niveau solveur",
        <= 80.0 => "Très solide lecture des équités et ranges",
        <= 180.0 => "Bonne base · encore quelques écarts à affiner",
        _ => "Continuez à vous entraîner pour vous rapprocher de 0"
    };

    public bool IsAnswerSubmitted
    {
        get => _isAnswerSubmitted;
        private set
        {
            if (SetProperty(ref _isAnswerSubmitted, value))
            {
                OnPropertyChanged(nameof(CanSubmitAnswer));
                SubmitAnswerCommand.RaiseCanExecuteChanged();
                NextQuestionCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsSessionComplete
    {
        get => _isSessionComplete;
        private set
        {
            if (SetProperty(ref _isSessionComplete, value))
            {
                OnPropertyChanged(nameof(IsQuizActive));
            }
        }
    }

    public bool IsQuizActive => !IsSessionComplete;

    public bool IsGeneratingQuestion
    {
        get => _isGeneratingQuestion;
        private set
        {
            if (SetProperty(ref _isGeneratingQuestion, value))
            {
                OnPropertyChanged(nameof(CanSubmitAnswer));
                SubmitAnswerCommand.RaiseCanExecuteChanged();
                NextQuestionCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanSubmitAnswer => !IsAnswerSubmitted && !IsGeneratingQuestion && _currentQuestion is not null;

    public double EstimatedPercent
    {
        get => _estimatedPercent;
        set
        {
            double rounded = Math.Clamp(Math.Round(value, 1), 0.0, 100.0);
            if (SetProperty(ref _estimatedPercent, rounded))
            {
                OnPropertyChanged(nameof(EstimatedPercentText));
            }
        }
    }

    public string EstimatedPercentText => PercentageFormatter.Format(EstimatedPercent);

    public string SpotTitle { get => _spotTitle; private set => SetProperty(ref _spotTitle, value); }
    public string SpotSubtitle { get => _spotSubtitle; private set => SetProperty(ref _spotSubtitle, value); }
    public string HeroPosition { get => _heroPosition; private set => SetProperty(ref _heroPosition, value); }
    public string HeroRangeName { get => _heroRangeName; private set => SetProperty(ref _heroRangeName, value); }
    public string VillainPosition { get => _villainPosition; private set => SetProperty(ref _villainPosition, value); }
    public string VillainRangeName { get => _villainRangeName; private set => SetProperty(ref _villainRangeName, value); }
    public bool IsPreflopSpot { get => _isPreflopSpot; private set { if (SetProperty(ref _isPreflopSpot, value)) OnPropertyChanged(nameof(HasFlopCards)); } }
    public bool HasFlopCards => !IsPreflopSpot && FlopCards.Count == 3;
    public bool HasHeroCards => HeroCards.Count == 2;
    public bool HeroUsesFullRange => IsEquityMode && !HasHeroCards;
    public string QuestionPrompt { get => _questionPrompt; private set => SetProperty(ref _questionPrompt, value); }

    public bool IsSecondaryMatrixLocked
    {
        get => _isSecondaryMatrixLocked;
        private set => SetProperty(ref _isSecondaryMatrixLocked, value);
    }

    public string ActualPercentText { get => _actualPercentText; private set => SetProperty(ref _actualPercentText, value); }
    public string SubmittedGuessText { get => _submittedGuessText; private set => SetProperty(ref _submittedGuessText, value); }
    public string ErrorPointsText { get => _errorPointsText; private set => SetProperty(ref _errorPointsText, value); }
    public string PointsAddedText { get => _pointsAddedText; private set => SetProperty(ref _pointsAddedText, value); }
    public string ExplanationText { get => _explanationText; private set => SetProperty(ref _explanationText, value); }

    public Brush SeverityBgBrush { get => _severityBgBrush; private set => SetProperty(ref _severityBgBrush, value); }
    public Brush SeverityBorderBrush { get => _severityBorderBrush; private set => SetProperty(ref _severityBorderBrush, value); }
    public Brush SeverityTextBrush { get => _severityTextBrush; private set => SetProperty(ref _severityTextBrush, value); }

    public string BestScoreOverallText { get => _bestScoreOverallText; private set => SetProperty(ref _bestScoreOverallText, value); }
    public string BestScoreEquityText { get => _bestScoreEquityText; private set => SetProperty(ref _bestScoreEquityText, value); }
    public string BestScoreHitRateText { get => _bestScoreHitRateText; private set => SetProperty(ref _bestScoreHitRateText, value); }
    public string AverageScoreText { get => _averageScoreText; private set => SetProperty(ref _averageScoreText, value); }
    public string SessionCountText { get => _sessionCountText; private set => SetProperty(ref _sessionCountText, value); }
    public string ProgressionText { get => _progressionText; private set => SetProperty(ref _progressionText, value); }

    public void StartNewSession()
    {
        History.Clear();
        QuestionNumber = 1;
        TotalScore = 0.0;
        _totalAbsoluteError = 0.0;
        _sessionSaved = false;
        OnPropertyChanged(nameof(AverageErrorText));
        IsSessionComplete = false;
        _ = LoadQuestionAsync();
    }

    private void SubmitAnswer()
    {
        if (_currentQuestion is null || IsAnswerSubmitted) return;

        var breakdown = TrainingQuizService.ComputeScore(_currentQuestion.ActualPercent, EstimatedPercent);
        TotalScore += breakdown.PointsAdded;
        _totalAbsoluteError += breakdown.AbsoluteErrorPercent;
        OnPropertyChanged(nameof(AverageErrorText));

        var (bg, border, fg) = GetSeverityPalette(breakdown.AbsoluteErrorPercent);
        SeverityBgBrush = bg;
        SeverityBorderBrush = border;
        SeverityTextBrush = fg;

        ActualPercentText = PercentageFormatter.Format(_currentQuestion.ActualPercent);
        SubmittedGuessText = EstimatedPercentText;
        ErrorPointsText = PercentageFormatter.Format(breakdown.AbsoluteErrorPercent);
        PointsAddedText = $"+{breakdown.PointsAdded.ToString("0.0", CultureInfo.CurrentCulture)} pts";
        ExplanationText = _currentQuestion.ExplanationText;

        if (_currentQuestion.Mode == TrainingMode.RangeHitRate)
        {
            VillainRangeMatrix.Update(_currentQuestion.PostflopHitRange, "Combos qui touchent");
            IsSecondaryMatrixLocked = false;
        }

        string boardTag = _currentQuestion.FlopCards.Length == 0
            ? "Préflop"
            : string.Join(" ", _currentQuestion.FlopCards.Select(c => c.ToString()));

        History.Add(new TrainingAnswerRecord(
            QuestionNumber,
            $"Q{QuestionNumber} · {_currentQuestion.SpotTitle} · {boardTag}",
            SubmittedGuessText,
            ActualPercentText,
            ErrorPointsText,
            PointsAddedText,
            bg,
            border,
            fg));

        IsAnswerSubmitted = true;

        if (QuestionNumber >= QuestionsPerSession && !_sessionSaved)
        {
            _sessionSaved = true;
            var record = new TrainingSessionRecord(
                Guid.NewGuid().ToString("N"),
                _currentQuestion.Mode,
                DateTimeOffset.UtcNow,
                Math.Round(TotalScore, 2),
                History.Count > 0 ? _totalAbsoluteError / History.Count : 0.0,
                QuestionsPerSession);

            _historyRepository.Append(record);
            LoadHistoryAndRefreshDashboard();
        }
    }

    private async Task AdvanceOrFinishAsync()
    {
        if (QuestionNumber >= QuestionsPerSession)
        {
            IsSessionComplete = true;
            return;
        }

        QuestionNumber++;
        await LoadQuestionAsync();
    }

    private async Task LoadQuestionAsync()
    {
        _genCts?.Cancel();
        _genCts?.Dispose();
        _genCts = new CancellationTokenSource();
        var token = _genCts.Token;

        IsGeneratingQuestion = true;
        IsAnswerSubmitted = false;
        EstimatedPercent = SelectedMode == TrainingMode.RangeHitRate ? 25.0 : 50.0;

        var mode = SelectedMode;
        var scope = SelectedEquityScope;
        int qIdx = QuestionNumber;

        try
        {
            var question = await Task.Run(() => _quizService.GenerateQuestion(mode, scope, qIdx), token);
            if (token.IsCancellationRequested) return;

            ApplyQuestion(question);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsGeneratingQuestion = false;
            }
        }
    }

    private void ApplyQuestion(TrainingQuestion q)
    {
        _currentQuestion = q;
        SpotTitle = q.SpotTitle;
        SpotSubtitle = q.SpotSubtitle;
        HeroPosition = q.HeroPosition;
        HeroRangeName = q.HeroRangeName;
        VillainPosition = q.VillainPosition;
        VillainRangeName = q.VillainRangeName;
        QuestionPrompt = q.QuestionPrompt;

        FlopCards.Clear();
        for (int i = 0; i < q.FlopCards.Length; i++)
        {
            FlopCards.Add(new BoardCardSlotViewModel(i, q.FlopCards[i]));
        }

        IsPreflopSpot = q.IsPreflopSpot;
        OnPropertyChanged(nameof(HasFlopCards));

        HeroCards.Clear();
        if (q.HeroHand is Combo hc)
        {
            HeroCards.Add(new BoardCardSlotViewModel(0, hc.Card1));
            HeroCards.Add(new BoardCardSlotViewModel(1, hc.Card2));
        }
        OnPropertyChanged(nameof(HasHeroCards));
        OnPropertyChanged(nameof(HeroUsesFullRange));

        HeroRangeMatrix.Update(q.HeroRange, $"{q.HeroPosition} · {q.HeroRangeName}");
        if (q.Mode == TrainingMode.Equity)
        {
            VillainRangeMatrix.Update(q.VillainRange, $"{q.VillainPosition} · {q.VillainRangeName}");
            IsSecondaryMatrixLocked = false;
        }
        else
        {
            VillainRangeMatrix.Update(HandRange.Empty, "Combos touchés · masqué avant validation");
            IsSecondaryMatrixLocked = true;
        }

        SubmitAnswerCommand.RaiseCanExecuteChanged();
        NextQuestionCommand.RaiseCanExecuteChanged();
    }

    private void LoadHistoryAndRefreshDashboard()
    {
        _allSavedSessions = _historyRepository.LoadAll();
        RefreshPerformanceDashboard();
    }

    private void RefreshPerformanceDashboard()
    {
        var filtered = JsonTrainingHistoryRepository.FilterByPeriod(_allSavedSessions, SelectedPeriod);

        EquityChartSessions.Clear();
        HitRateChartSessions.Clear();
        RecentSessions.Clear();

        foreach (var s in filtered)
        {
            if (s.Mode == TrainingMode.Equity)
            {
                EquityChartSessions.Add(s);
            }
            else
            {
                HitRateChartSessions.Add(s);
            }
        }

        foreach (var s in filtered.OrderByDescending(x => x.CompletedAt).Take(12))
        {
            RecentSessions.Add(new TrainingSessionRowViewModel(
                s.CompletedAt.LocalDateTime.ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture),
                s.Mode == TrainingMode.Equity ? "Équité Préflop / Flop" : "Lecture de Range",
                $"{s.TotalScore.ToString("0.0", CultureInfo.CurrentCulture)} pts",
                PercentageFormatter.Format(s.AverageErrorPercent),
                s.Mode == TrainingMode.Equity ? EquityModeBrush : HitRateModeBrush));
        }

        SessionCountText = filtered.Count.ToString(CultureInfo.InvariantCulture);

        if (filtered.Count == 0)
        {
            BestScoreOverallText = "—";
            BestScoreEquityText = "—";
            BestScoreHitRateText = "—";
            AverageScoreText = "—";
            ProgressionText = "Aucune session";
            return;
        }

        BestScoreOverallText = $"{filtered.Min(s => s.TotalScore).ToString("0.0", CultureInfo.CurrentCulture)} pts";
        AverageScoreText = $"{filtered.Average(s => s.TotalScore).ToString("0.0", CultureInfo.CurrentCulture)} pts";

        var eqScores = filtered.Where(s => s.Mode == TrainingMode.Equity).ToList();
        BestScoreEquityText = eqScores.Count > 0
            ? $"{eqScores.Min(s => s.TotalScore).ToString("0.0", CultureInfo.CurrentCulture)} pts"
            : "—";

        var hitScores = filtered.Where(s => s.Mode == TrainingMode.RangeHitRate).ToList();
        BestScoreHitRateText = hitScores.Count > 0
            ? $"{hitScores.Min(s => s.TotalScore).ToString("0.0", CultureInfo.CurrentCulture)} pts"
            : "—";

        if (filtered.Count < 2)
        {
            ProgressionText = "1re session enregistrée";
        }
        else
        {
            int half = filtered.Count / 2;
            double firstAvg = filtered.Take(half).Average(s => s.TotalScore);
            double recentAvg = filtered.Skip(half).Average(s => s.TotalScore);
            double delta = recentAvg - firstAvg; // Negative means closer to 0 (improvement!)
            ProgressionText = delta <= 0
                ? $"Amélioration : {delta.ToString("0.0", CultureInfo.CurrentCulture)} pts"
                : $"+{delta.ToString("0.0", CultureInfo.CurrentCulture)} pts vs début";
        }
    }

    /// <summary>
    /// Error color code:
    /// &lt; 3% Green, 3%..6% Yellow, 6%..12% Orange, &gt;= 12% Red.
    /// </summary>
    public static (Brush Bg, Brush Border, Brush Text) GetSeverityPalette(double absErrorPercent) =>
        absErrorPercent switch
        {
            < 3.0 => (GreenBg, GreenBorder, GreenText),
            < 6.0 => (YellowBg, YellowBorder, YellowText),
            < 12.0 => (OrangeBg, OrangeBorder, OrangeText),
            _ => (RedBg, RedBorder, RedText)
        };

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var bsh = new SolidColorBrush(Color.FromRgb(r, g, b));
        bsh.Freeze();
        return bsh;
    }
}
