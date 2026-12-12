using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PokEV.Desktop.Infrastructure;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Theming;

namespace PokEV.Desktop.Views;

public sealed class EditableProfileRowViewModel
{
    public EditableProfileRowViewModel(VillainProfilePreset source)
    {
        Id = source.Id;
        Name = source.Name;
        IsEnabled = source.IsEnabled;
        IsBuiltIn = source.IsBuiltIn;
        NutsText = FormatVal(source.NutsFoldPct);
        StrongText = FormatVal(source.StrongHandFoldPct);
        MediumText = FormatVal(source.MediumHandFoldPct);
        BluffCatchText = FormatVal(source.BluffCatchFoldPct);
        DrawText = FormatVal(source.DrawFoldPct);
        TrashText = FormatVal(source.TrashFoldPct);
        NutsRaiseText = FormatPct(source.GetRaisePercentForBucket(HandStrengthBucket.Nuts));
        StrongRaiseText = FormatPct(source.GetRaisePercentForBucket(HandStrengthBucket.StrongHand));
        MediumRaiseText = FormatPct(source.GetRaisePercentForBucket(HandStrengthBucket.MediumHand));
        BluffCatchRaiseText = FormatPct(source.GetRaisePercentForBucket(HandStrengthBucket.BluffCatchSdv));
        DrawRaiseText = FormatPct(source.GetRaisePercentForBucket(HandStrengthBucket.Draw));
        TrashRaiseText = FormatPct(source.GetRaisePercentForBucket(HandStrengthBucket.Trash));
    }

    public string Id { get; }
    public bool IsBuiltIn { get; }
    public bool CanToggleEnabled => !IsBuiltIn;

    public string Name { get; set; }
    public bool IsEnabled { get; set; }
    public string NutsText { get; set; }
    public string StrongText { get; set; }
    public string MediumText { get; set; }
    public string BluffCatchText { get; set; }
    public string DrawText { get; set; }
    public string TrashText { get; set; }
    public string NutsRaiseText { get; set; }
    public string StrongRaiseText { get; set; }
    public string MediumRaiseText { get; set; }
    public string BluffCatchRaiseText { get; set; }
    public string DrawRaiseText { get; set; }
    public string TrashRaiseText { get; set; }

    public VillainProfilePreset ToPreset(VillainProfilePreset fallback)
    {
        string safeName = string.IsNullOrWhiteSpace(Name) ? fallback.Name : Name.Trim();
        if (safeName.Length > 24) safeName = safeName[..24];
        return fallback with
        {
            Name = safeName,
            IsEnabled = IsBuiltIn || IsEnabled,
            NutsFoldPct = ParseVal(NutsText, fallback.NutsFoldPct),
            StrongHandFoldPct = ParseVal(StrongText, fallback.StrongHandFoldPct),
            MediumHandFoldPct = ParseVal(MediumText, fallback.MediumHandFoldPct),
            BluffCatchFoldPct = ParseVal(BluffCatchText, fallback.BluffCatchFoldPct),
            DrawFoldPct = ParseVal(DrawText, fallback.DrawFoldPct),
            TrashFoldPct = ParseVal(TrashText, fallback.TrashFoldPct),
            NutsRaisePct = ParsePct(NutsRaiseText, fallback.GetRaisePercentForBucket(HandStrengthBucket.Nuts)),
            StrongHandRaisePct = ParsePct(StrongRaiseText, fallback.GetRaisePercentForBucket(HandStrengthBucket.StrongHand)),
            MediumHandRaisePct = ParsePct(MediumRaiseText, fallback.GetRaisePercentForBucket(HandStrengthBucket.MediumHand)),
            BluffCatchRaisePct = ParsePct(BluffCatchRaiseText, fallback.GetRaisePercentForBucket(HandStrengthBucket.BluffCatchSdv)),
            DrawRaisePct = ParsePct(DrawRaiseText, fallback.GetRaisePercentForBucket(HandStrengthBucket.Draw)),
            TrashRaisePct = ParsePct(TrashRaiseText, fallback.GetRaisePercentForBucket(HandStrengthBucket.Trash))
        };
    }

    private static string FormatVal(double v) =>
        v <= 0.0 || double.IsInfinity(v) ? "∞" : Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

    private static string FormatPct(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

    private static double ParsePct(string? text, double fallback) =>
        double.TryParse((text ?? string.Empty).Trim().TrimEnd('%').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? Math.Clamp(v, 0.0, 100.0)
            : fallback;

    private static double ParseVal(string? text, double fallback)
    {
        string t = (text ?? string.Empty).Trim();
        if (t is "∞" or "inf" or "INF") return 0.0;
        string norm = t.Replace(',', '.');
        return double.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? (v <= 0.0 ? 0.0 : Math.Clamp(v, 0.0, 2000.0))
            : fallback;
    }
}

public sealed class ShortcutRowViewModel : ObservableObject
{
    private string _gesture;
    private bool _isConflict;

    public ShortcutRowViewModel(ShortcutAction action, string gesture)
    {
        Action = action;
        _gesture = gesture;
    }

    public ShortcutAction Action { get; }
    public string Label => Action.Label;
    public string DefaultText => string.IsNullOrEmpty(Action.DefaultGesture) ? "—" : Action.DefaultGesture;

    public string Gesture
    {
        get => _gesture;
        set
        {
            if (SetProperty(ref _gesture, value)) OnPropertyChanged(nameof(DisplayGesture));
        }
    }

    public string DisplayGesture => string.IsNullOrEmpty(_gesture) ? "(aucun)" : _gesture;

    public bool IsConflict { get => _isConflict; set => SetProperty(ref _isConflict, value); }
}

public partial class SettingsWindow : Window
{
    private readonly ObservableCollection<ShortcutRowViewModel> _shortcutRows = [];

    private readonly ObservableCollection<EditableProfileRowViewModel> _profileRows = [];

    public AppUserSettings ResultSettings { get; private set; }

    public SettingsWindow(AppUserSettings current)
    {
        InitializeComponent();
        ResultSettings = current;
        OpenRangeDnaCheck.IsChecked = current.OpenRangeDnaByDefault;
        ShowEqrFeatureCheck.IsChecked = current.ShowEqrFeature;
        HideEquityBelowMatrixCheck.IsChecked = current.HideEquityBelowMatrix;
        MatrixCellSizeSlider.Value = Math.Clamp(current.MatrixCellSizePercent, 0.0, 100.0);

        ProfilesListControl.ItemsSource = _profileRows;
        LoadProfileRows(current.GetEffectiveProfiles());
        ImportExportBox.Text = AppSettingsService.ExportProfilesText(CollectProfiles());

        ThemeCombo.ItemsSource = ThemeCatalog.All;
        ThemeCombo.DisplayMemberPath = nameof(ThemeDefinition.Name);
        ThemeCombo.SelectedItem = ThemeCatalog.Get(current.ThemeId ?? ThemeCatalog.DefaultThemeId);

        var map = ShortcutMap.Resolve(current.Shortcuts);
        foreach (var a in ShortcutMap.Actions) _shortcutRows.Add(new ShortcutRowViewModel(a, map[a.Id]));
        ShortcutsListControl.ItemsSource = _shortcutRows;
        RefreshConflicts();
    }

    private Dictionary<string, string> CurrentShortcutMap() =>
        _shortcutRows.ToDictionary(r => r.Action.Id, r => r.Gesture, StringComparer.Ordinal);

    private void RefreshConflicts()
    {
        var conflicts = ShortcutMap.FindConflicts(CurrentShortcutMap());
        var ids = conflicts.SelectMany(c => c.ActionIds).ToHashSet(StringComparer.Ordinal);
        foreach (var r in _shortcutRows) r.IsConflict = ids.Contains(r.Action.Id);
        ShortcutConflictText.Text = conflicts.Count == 0
            ? string.Empty
            : "⚠ Conflit : " + string.Join(" · ", conflicts.Select(c => $"{c.Gesture} → {string.Join(" / ", c.ActionIds.Select(ShortcutMap.GetLabel))}")) +
              ". Seule la première action recevra la touche ; corrigez avant d'enregistrer.";
    }

    private void ShortcutBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ShortcutRowViewModel row }) return;
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            row.Gesture = string.Empty;
        }
        else if (key == Key.Tab)
        {
            e.Handled = false; // keep keyboard navigation
            return;
        }
        else if (MainWindow.GestureFrom(e) is string g)
        {
            row.Gesture = g;
        }

        RefreshConflicts();
    }

    private void ResetShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ShortcutRowViewModel row })
        {
            row.Gesture = row.Action.DefaultGesture;
            RefreshConflicts();
        }
    }

    private void ResetAllShortcuts_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _shortcutRows) r.Gesture = r.Action.DefaultGesture;
        RefreshConflicts();
    }

    private void LoadProfileRows(IReadOnlyList<VillainProfilePreset> profiles)
    {
        _profileRows.Clear();
        foreach (var p in profiles)
        {
            _profileRows.Add(new EditableProfileRowViewModel(p));
        }
    }

    private List<VillainProfilePreset> CollectProfiles()
    {
        var defaultsById = AppSettingsService.CreateDefaultProfiles()
            .ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

        var list = new List<VillainProfilePreset>(_profileRows.Count);
        foreach (var row in _profileRows)
        {
            var fb = defaultsById.TryGetValue(row.Id, out var def) ? def : AppSettingsService.CreateDefaultProfiles()[0];
            list.Add(row.ToPreset(fb));
        }

        return AppSettingsService.NormalizeProfiles(list);
    }

    private void ResetProfiles_Click(object sender, RoutedEventArgs e)
    {
        var defaults = AppSettingsService.CreateDefaultProfiles();
        LoadProfileRows(defaults);
        ImportExportBox.Text = AppSettingsService.ExportProfilesText(defaults);
        ImportExportStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
        ImportExportStatusText.Text = "Profils rétablis aux valeurs par défaut.";
    }

    private void ExportProfiles_Click(object sender, RoutedEventArgs e)
    {
        var exported = AppSettingsService.ExportProfilesText(CollectProfiles());
        ImportExportBox.Text = exported;
        try
        {
            Clipboard.SetText(exported);
            ImportExportStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69));
            ImportExportStatusText.Text = "Profils exportés et copiés dans le presse-papiers !";
        }
        catch
        {
            ImportExportStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
            ImportExportStatusText.Text = "Texte généré ci-dessus (copiez-le manuellement).";
        }
    }

    private void ImportProfiles_Click(object sender, RoutedEventArgs e)
    {
        if (AppSettingsService.TryImportProfilesText(ImportExportBox.Text, out var parsed, out string error))
        {
            LoadProfileRows(parsed);
            ImportExportBox.Text = AppSettingsService.ExportProfilesText(parsed);
            ImportExportStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69));
            ImportExportStatusText.Text = "Profils importés avec succès ! Cliquez sur Enregistrer pour appliquer.";
        }
        else
        {
            ImportExportStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
            ImportExportStatusText.Text = error;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.FocusedElement is not TextBox { Tag: "shortcut" })
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (ShortcutMap.FindConflicts(CurrentShortcutMap()).Count > 0 &&
            MessageBox.Show(this, "Certains raccourcis sont en conflit. Enregistrer quand même ?", "Raccourcis",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        ResultSettings = ResultSettings with
        {
            ThemeId = (ThemeCombo.SelectedItem as ThemeDefinition)?.Id,
            Shortcuts = ShortcutMap.ToOverrides(CurrentShortcutMap())
        };
        ResultSettings = ResultSettings with
        {
            OpenRangeDnaByDefault = OpenRangeDnaCheck.IsChecked == true,
            ShowEqrFeature = ShowEqrFeatureCheck.IsChecked == true,
            HideEquityBelowMatrix = HideEquityBelowMatrixCheck.IsChecked == true,
            MatrixCellSizePercent = MatrixCellSizeSlider.Value,
            VillainProfiles = CollectProfiles()
        };
        DialogResult = true;
        Close();
    }
}
