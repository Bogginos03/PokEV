# PokEV

Logiciel de poker (Texas Hold'em) qui calcule ton équité face à des mains et/ou des ranges adverses, et analyse comment une main ou une range touche un flop.

## Modules

- **Equit-E** : équité main/range contre une ou plusieurs ranges adverses (multiway).
- **Flop-E** : analyse de la façon dont une range touche un flop (combos, filtres, textures).
- **Training** : entraînement.
- **Calculateur EV / cotes** : EV du bet décomposée (fold equity, value, value cut, déni d'équité) et comparateur de sizings.
- **Hotness** (Flop-E, touche H) : comment la range Vilain restante touche le board, par catégorie, avec heatmap 13×13.
- **Paramètres** : 4 thèmes (Classique clair/sombre, Futuriste, Rétro), raccourcis clavier modifiables, profils Vilain (Reg, Tight, Calling station, Aggro ; voir `docs/profils-vilain.md`).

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
