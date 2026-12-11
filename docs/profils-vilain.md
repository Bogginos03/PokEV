# Profils Vilain : valeurs par défaut

Source de vérité : `AppSettingsService.CreateDefaultProfiles()` et `GetDefaultRaisePercents()`.
Les valeurs sont modifiables dans **Paramètres → Profils Vilain** (ligne 1 = fold, ligne 2 = raise).

## Comment lire les valeurs

- **Seuil de fold (% pot)** : la catégorie de main folde dès que notre mise atteint ce pourcentage du pot.
  `0` (ou `∞`) = ne folde jamais. Exemple : Reg, main moyenne = 65 → paie un bet de 50 % pot, folde à 75 %.
- **% raise** : part des mains qui **continuent** (qui ne foldent pas) et qui relancent au lieu de payer.
- **Position** (`VillainProfileModel`) : Vilain en position folde plus tard (seuils × 1,15 : il float) et relance
  moins (× 0,75 : il slowplay). Hors de position, il folde un peu plus tôt (× 0,90) et check-raise plus (× 1,25).

## Seuils de fold (% pot)

| Catégorie      | Tight | Reg | Aggro | Calling station |
|----------------|------:|----:|------:|----------------:|
| Nuts           | ∞     | ∞   | ∞     | ∞               |
| Forte          | 120   | 150 | 180   | 300             |
| Moyenne        | 50    | 65  | 80    | 200             |
| Bluff catcher  | 25    | 40  | 50    | 120             |
| Tirage         | 55    | 75  | 100   | 150             |
| Trash / air    | 10    | 20  | 30    | 55              |

Pour chaque catégorie : Tight ≤ Reg ≤ Aggro ≤ Station. Ce sont les seuils qui rendent les profils cohérents
entre eux : face à un overbet de 150 % pot, la station paie encore toutes ses paires moyennes, le reg ne garde que
ses mains fortes, et le tight ne garde que les nuts et les mains fortes.

## % raise (parmi les mains qui continuent)

| Catégorie      | Tight | Reg | Aggro | Calling station |
|----------------|------:|----:|------:|----------------:|
| Nuts           | 30    | 35  | 50    | 10              |
| Forte          | 10    | 15  | 30    | 5               |
| Moyenne        | 0     | 0   | 5     | 0               |
| Bluff catcher  | 0     | 0   | 0     | 0               |
| Tirage         | 0     | 15  | 35    | 0               |
| Trash / air    | 0     | 5   | 20    | 0               |

- **Tight** ne relance que pour la value (nuts, mains fortes) : un raise du tight, c'est une main forte.
- **Reg** relance la value et une partie des tirages (semi-bluffs), avec très peu de bluffs purs.
- **Aggro** relance beaucoup plus de tirages et d'air : son raise est polarisé et contient des bluffs.
- **Calling station** ne relance presque jamais : il paie. Son raise vaut quasiment toujours les nuts.

## Pourquoi ces chiffres

Ce sont des ordres de grandeur pour un cash-game 6-max NL micro/small-stakes, pas des sorties de solveur. Ils
servent à comparer des scénarios (« et s'il est station ? »). Ajustez-les selon vos notes sur le joueur. Les limites
de ce modèle sont décrites dans `tests/PokEV.Engine.Tests/ANALYSE_CRITIQUE.md`.
