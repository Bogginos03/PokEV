using System.Windows;
using System.Windows.Input;

namespace PokEV.Desktop.Views;

public sealed record ShortcutGuideEntry(string Shortcut, string Description);

public partial class ShortcutsHelpWindow : Window
{
    public ShortcutsHelpWindow()
    {
        InitializeComponent();

        CommonList.ItemsSource = new ShortcutGuideEntry[]
        {
            new("Shift + Molette", "Ajuster progressivement les combos et le poids d'une case survolée : vers l'avant +, vers l'arrière −."),
            new("Shift + Clic & Glisser", "Copier le poids d'une case vers un intervalle avec flèche verte et aperçu en surbrillance."),
            new("Ctrl + Survol / Clic", "Afficher la flèche directionnelle ↖ ← ↑ et sélectionner toute la plage X+ d'un clic."),
            new("Alt + S / C / H / D", "Activer le pinceau d'enseigne ♠ S · ♣ C · ♥ H · ♦ D pour ne peindre que les combos de l'enseigne choisie."),
            new("Clic gauche + Glisser", "Ajouter et peindre rapidement des mains à la volée de façon continue sur la matrice 13×13."),
            new("Clic droit sur case", "Ouvrir le sélecteur de combos précis par enseignes sur la case survolée."),
            new("P", "Basculer entre Flop-E et Equit-E (ou revenir au dernier mode d'analyse depuis Training)."),
            new("Ctrl + Z / Ctrl + Y", "Annuler ou rétablir la dernière modification sur la matrice."),
            new("Espace", "Tirer aléatoirement la street suivante du board."),
            new("Échap", "Réinitialiser le board et les filtres actifs.")
        };

        FlopEList.ItemsSource = new ShortcutGuideEntry[]
        {
            new("Touches 1 à 5", "Activer un filtre de couleur et peindre directement ses mains sur la matrice ou les colonnes."),
            new("0 ou Re-clic / Re-appui", "Désactiver le filtre actif et revenir immédiatement en mode édition de range."),
            new("Moitié droite du filtre", "Cliquer à partir du milieu d'une boîte de filtre pour le sélectionner sans ouvrir la saisie texte."),
            new("Glisser sur catégories", "Maintenir le clic gauche dans Main actuelle et descendre sur Tirages au Flop pour sélectionner sans relâcher."),
            new("Clic droit sur catégorie", "Isoler uniquement les mains de cette catégorie en magenta sur la matrice 13×13, soulignées de la couleur du filtre actif."),
            new("A", "Tout afficher : désactiver immédiatement l'isolation de catégorie et réafficher toute la matrice."),
            new("R", "Dans l'éditeur de filtre, sélectionner tout le reste des mains non encore assignées dans le filtre actif."),
            new("⇄ Reverse", "Inverser la sélection uniquement sur le filtre de couleur actif."),
            new("Flop / Turn / River", "Analyser et filtrer street par street avec continuité stricte Flop → Turn → River.")
        };

        EquitEList.ItemsSource = new ShortcutGuideEntry[]
        {
            new("Clic boîte joueur", "Cliquer n'importe où sur une boîte Joueur pour l'activer dans la matrice 13×13."),
            new("Pills UTG – BB", "Cliquer sur une position pour charger automatiquement son Open Raise standard."),
            new("Double curseur", "Glisser les poignées rouge ou bleue pour ajuster la tranche de force en temps réel."),
            new("2 Cartes", "Ouvrir la grille des 52 cartes avec remplacement automatique pour tester une main exacte."),
            new("Calcul 1M auto", "Recalcul automatique en arrière-plan à 1 000 000 d'itérations · exact < 1 000 000 runouts.")
        };
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
