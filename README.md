# PokEV

Logiciel de poker (Texas Hold'em) qui calcule ton équité face à des mains et/ou des ranges adverses, et analyse comment une main ou une range touche un flop.

## Modules

- **Equit-E** : équité main/range contre une ou plusieurs ranges adverses (multiway).
- **Flop-E** : analyse de la façon dont une range touche un flop (combos, filtres, textures). Étape préflop (places, stack, open/call ou 3-bet/call → range Vilain, pot et stacks au flop, équité préflop) et « Réactions Vilain auto » : au Turn et à la River, la range Vilain ne garde que les mains qui ont payé la mise précédente (folds et raises retirés selon le profil).
- **Training** : quiz d'équité (main exacte ou range vs range, préflop et flop) sur des spots GTO de référence (open BTN, défense BB, 3-bets…) et short stack 10-25bb ; curseur au pas de 0,2 %.
- **Calculateur EV / cotes** : EV du bet décomposée (fold equity, value, value cut, déni d'équité) et comparateur de sizings.
- **Hotness** (Flop-E, touche H) : comment la range Vilain restante touche le board, par catégorie, avec heatmap 13×13.
- **Paramètres** : 4 thèmes (Classique clair/sombre, Futuriste, Rétro), raccourcis clavier modifiables, profils Vilain (Reg, Tight, Calling station, Aggro ; voir `docs/profils-vilain.md`) ; éditeur de matrice (masquer la zone sous les matrices d'Equit-E, taille des cellules jusqu'aux cellules carrées).

## Structure

- `src/PokEV.Engine` : moteur (cartes, combos, ranges, évaluation des mains, équité).
- `src/PokEV.Desktop` : application WPF (Windows).
- `tests/PokEV.Engine.Tests` : tests xUnit du moteur (+ `ANALYSE_CRITIQUE.md` : limites des statistiques).

## Lancer

Prérequis : SDK .NET 11, Windows.

```powershell
dotnet run --project src/PokEV.Desktop
```

## Tests

```powershell
dotnet test
```
