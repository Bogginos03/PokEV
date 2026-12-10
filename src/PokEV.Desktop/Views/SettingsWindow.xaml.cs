using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PokEV.Engine.Evaluation;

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
            TrashFoldPct = ParseVal(TrashText, fallback.TrashFoldPct)
        };
    }

    private static string FormatVal(double v) =>
        v <= 0.0 || double.IsInfinity(v) ? "∞" : Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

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

public partial class SettingsWindow : Window
{
    private readonly ObservableCollection<EditableProfileRowViewModel> _profileRows = [];

    public AppUserSettings ResultSettings { get; private set; }

    public SettingsWindow(AppUserSettings current)
    {
        InitializeComponent();
        ResultSettings = current;
        OpenRangeDnaCheck.IsChecked = current.OpenRangeDnaByDefault;
        ShowEqrFeatureCheck.IsChecked = current.ShowEqrFeature;

        ProfilesListControl.ItemsSource = _profileRows;
        LoadProfileRows(current.GetEffectiveProfiles());
        ImportExportBox.Text = AppSettingsService.ExportProfilesText(CollectProfiles());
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
        if (e.Key == Key.Escape)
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
        ResultSettings = new AppUserSettings(
            OpenRangeDnaByDefault: OpenRangeDnaCheck.IsChecked == true,
            ShowEqrFeature: ShowEqrFeatureCheck.IsChecked == true,
            VillainProfiles: CollectProfiles());
        DialogResult = true;
        Close();
    }
}
