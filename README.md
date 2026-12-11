# PokEV

Logiciel de poker (Texas Hold'em) qui calcule ton équité face à des mains et/ou des ranges adverses, et analyse comment une main ou une range touche un flop.

## Modules

- **Equit-E** : équité main/range contre une ou plusieurs ranges adverses (multiway).
- **Flop-E** : analyse de la façon dont une range touche un flop (combos, filtres, textures).
- **Training** : entraînement.
- **Calculateur EV / cotes**.

## Structure

- `src/PokEV.Engine` : moteur (cartes, combos, ranges, évaluation des mains, équité).
- `src/PokEV.Desktop` : application WPF (Windows).
- `tests/PokEV.Engine.Tests` : tests xUnit du moteur.

## Lancer

Prérequis : SDK .NET 11, Windows.

```powershell
dotnet run --project src/PokEV.Desktop
```

## Tests

```powershell
dotnet test
```
