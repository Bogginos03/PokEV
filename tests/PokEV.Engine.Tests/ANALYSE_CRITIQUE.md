# Analyse critique des statistiques de PokEV

Ce que les tests garantissent, ce qui peut être amélioré, et surtout ce qui peut **tromper** dans les chiffres
affichés, en particulier dans la façon dont Vilain réagit à nos actions.

## 1. Ce que les tests vérifient (`ReliabilityAndModelTests.cs`)

| Point | Test | Garantie |
|---|---|---|
| Monte Carlo vs énumération exacte | `MonteCarlo_StaysWithinFourStandardErrorsOfExactEnumeration` | L'écart reste < 4 erreurs-types (`PlayerEquity.StandardError`). |
| Valeur de référence | `Turn_FlushDrawPlusGutshotVsSet_MatchesHandCountedOuts` | L'équité égale le compte d'outs fait à la main. |
| Split pots | `BoardPlays_EveryoneSplits_IncludingThreeWay` | Le board joue : 50/50 et 33/33/33. |
| Card removal | `Blockers_WeightOpponentCombosByWhatIsLeft` | Les combos de Vilain bloqués par nos cartes et le board sont retirés. |
| EV | `EvBreakdown_*` | Fold equity + équité sur le pot + value − value cut − déni d'équité = EV du bet, partout. |
| Profils | `Profiles_*` | Reg par défaut ; Tight ≤ Reg ≤ Aggro ≤ Station sur chaque seuil ; la station folde moins aux gros bets. |

## 2. Ce qui peut tromper

### 2.1 La réaction de Vilain est un modèle, pas une observation
- **Seuils en marche d'escalier.** Une catégorie entière folde dès que la mise atteint son seuil. Dans la réalité, la
  fréquence de fold monte progressivement. Résultat : l'EV fait des sauts quand le sizing traverse un seuil, et le
  « sizing max EV » se colle souvent **juste sous** un seuil. Ce sizing optimal est un artefact du modèle :
  vérifiez que l'EV reste bonne à ±10 % de sizing avant de le croire.
- **Catégories grossières.** Toutes les « mains moyennes » réagissent pareil, alors qu'une top paire kicker faible et
  une seconde paire n'ont pas la même défense.
- **Indépendance vis-à-vis du board et de l'historique.** Le même profil s'applique sur un board sec et sur un board
  très connecté, et que Vilain ait 3-bet ou payé préflop. Un vrai joueur défend plus sur les boards qui touchent sa
  range.
- **Pas d'adaptation.** Vilain ne réagit pas à notre image, à nos fréquences ni à la taille de son stack.

### 2.2 Le raise de Vilain
- **Un seul sizing de raise** (multiplicateur fixe). Un min-raise et un shove n'ont pas la même EV pour nous.
- **Après un raise, on folde ou on paie, puis la main s'arrête.** On ne modélise ni la relance de notre part ni la
  suite de la main. Le **déni d'équité** (équité perdue quand on folde face au raise) est donc une borne
  approximative. Contre un Aggro qui bluff-raise ses tirages, il peut être surestimé si en réalité on devrait payer.
- **La composition du raise compte autant que sa fréquence.** Contre un raise de station ou de tight, folder une main
  moyenne est correct. Contre un Aggro, c'est souvent une erreur. L'EV affichée suppose qu'on réagit selon le
  réglage « on paie / on folde le raise », pas de façon optimale.

### 2.3 Value et value cut
- La **value** suppose que les mains moins bonnes qui paient le font à chaque street. Sur plusieurs streets, une
  partie de ces calls disparaîtra.
- La **value cut** compte la mise perdue contre les mains meilleures qui paient. Si Vilain **slowplay** ses nuts
  (fréquence de raise faible en position), la value cut est réelle mais **invisible dans les fréquences de raise** :
  un « 0 % de raise » ne veut pas dire que sa range de call est faible.

### 2.4 Équité et réalisation
- L'équité brute suppose qu'on voit toutes les cartes jusqu'à la river. Hors de position ou avec une main faible,
  on réalise moins que cette équité. L'option **EQR** corrige globalement, sans tenir compte de la main.
- Le Monte Carlo à 300 000 tirages a une erreur-type de 0,1 % au maximum (`sqrt(0,25/300 000)`). Les décimales au-delà
  ne sont pas significatives.
- Les **poids partiels** de la matrice (ex. 50 % de AJo) sont pris tels quels. Une range mal construite donne une
  équité précise mais fausse : la fiabilité du calcul ne remplace pas la qualité de la range.

### 2.5 Hotness et filtres
- La Hotness classe les combos en groupes exclusifs (deux paires+, overpair, top paire…). Une main à la fois
  **paire + tirage** est rangée dans sa paire, donc le % « tirages » est sous-estimé par rapport à Flopzilla, qui
  compte parfois une main dans plusieurs lignes.
- Une paire du board seule ne compte pas comme main faite (test `Hotness_BoardPairAloneIsNotAMadeHand`). C'est
  voulu, mais cela diffère d'un simple classement par catégorie de main.
- La range restante après filtres dépend entièrement de nos hypothèses sur les streets précédentes : une erreur au
  flop se propage au turn et à la river sans aucun signal.

## 3. Améliorations prioritaires

1. **Fold en courbe** (logistique autour du seuil) au lieu d'une marche, pour supprimer les faux optimums de sizing.
2. **Profils dépendant de la texture** (sec / connecté / monotone) et de l'action préflop.
3. **Arbre à deux niveaux pour le raise** : notre meilleure réponse (fold / call / 4-bet) calculée par EV, avec
   plusieurs sizings de raise.
4. **EV sur plusieurs streets** : value sur 2-3 streets, réalisation d'équité qui dépend de la main.
5. **Intervalle de confiance affiché** (± 2 erreurs-types) à côté des équités Monte Carlo.
6. **Calibration** sur des historiques de mains réelles (fréquences de fold observées par sizing) plutôt que sur des
   valeurs par défaut.
