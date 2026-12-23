# Fenêtre d’installation animée — 0.8.0

WPF et Avalonia compilent les mêmes fichiers de `src/Shared` : structure, regroupements, boutons et résolution des bloqueurs. `UpdateInstallationPresentation` calcule les états, textes, étapes et avancements sans référence à une fenêtre. Seules les primitives natives de mouvement diffèrent : WPF `DoubleAnimation`/keyframes, Avalonia `Animation`/`Transitions`.

La fenêtre mesure 720 × 660 par défaut. La liste défile, et le bandeau et le pied adoptent une disposition compacte aux petites largeurs. Les contrôles gardent leur accès clavier, les boutons icônes sont nommés, les états sont traduits et exposés aux lecteurs d’écran ; les changements emploient des régions actives polies quand la plateforme les prend en charge.

## Contrat de l’hôte

```csharp
var dialogOptions = new Mue.Wpf.UpdatesDialogOptions
{
    ApplicationIcon = applicationImage, // WPF : ImageSource ; Avalonia : IImage
    ShowSuccessWindow = true,          // false masque seulement la confirmation de succès
};
var dialog = new Mue.Wpf.UpdatesDialog(service, dialogHost, dialogOptions);
// Au prochain lancement, après ouverture de mainWindow, sur le thread UI :
await Mue.Wpf.UpdatesDialog.HandleLaunchAsync(service, dialogHost, mainWindow, dialogOptions);
// Même API avec Mue.Avalonia.UpdatesDialog / UpdatesDialogOptions.
```

L’icône appartient à l’hôte ; absente, elle est remplacée par un glyphe neutre. Un hôte construisant directement `UpdateBlockersDialog` peut renseigner `ApplicationIcon`, `CurrentVersion` et `TargetVersion`. `UpdateTexts.AppName` fournit le nom de l’application ; les textes anglais et français sont complets (152 clés).

Après `VerifyLaunch` réussi, `HandleLaunchAsync` affiche le résultat vert, la durée depuis `Apply`, jusqu’à cinq puces des notes réellement téléchargées, et les boutons de nouveautés et de fermeture. Passer les mêmes options à cette méthode pour désactiver la confirmation. Un lancement ordinaire ne montre rien. Il est également possible d’appeler `VerifyLaunch` avant : `LastLaunch` conserve le constat dans l’instance sans changer sa consommation unique.

`MemoryUpdatePendingStore` et `FileUpdatePendingStore` implémentent l’extension facultative `IUpdateInstallationStore`. Le fichier texte du marqueur garde son format ; un fichier adjacent `.installation.json` conserve `UpdateInstallationReceipt` (version précédente, version visée, date de départ, notes). Un ancien marqueur ou un magasin personnalisé limité à `IUpdatePendingStore` reste valide : la confirmation omet les métadonnées indisponibles. L’hôte peut implémenter cette extension sur son propre magasin. Une erreur sur ces métadonnées est journalisée et ne bloque pas l’installation.

Les constructeurs existants et le résultat de `ShowBlockers` conservent leur contrat. Quand l’hôte remplace cet affichage, il garde la responsabilité de sa présentation pendant la préparation ; le parcours intégré reste dans la même fenêtre, de la recherche des bloqueurs au transfert à l’installeur. Les demandes de fermeture restent concurrentes. L’accord sur le résumé, le contrôle final des identités et la limite de trois générations relancées sont conservés. Le parent identifié n’est jamais fermé automatiquement.

## Palette et mouvement

Les nouveaux jetons communs sont tous surchargeables par l’hôte :

| Clé | Clair | Sombre |
| --- | --- | --- |
| `Brush.Success` | `#0F7B0F` | `#6CCB5F` |
| `Brush.Warning` | `#AD5400` | `#FFB15C` |
| `Brush.WarningSurface` | `#FFF1E0` | `#3A2A17` |
| `Brush.GroupRelay` | `#8764B8` | `#B69CE0` |
| `Brush.GroupDirectory` | `#0078D4` | `#4CA6FF` |
| `Brush.GroupFiles` | `#8764B8` | `#B69CE0` |
| `Brush.ProgressTrack` | `#E3E3E3` | `#3A3A3A` |
| `Brush.Footer` | `#FAFAFA` | `#1C1C1C` |
| `Brush.ActionForeground` | `#FFFFFF` | `#0A1A2A` |
| `Brush.DangerForeground` | `#FFFFFF` | `#202020` |

Les valeurs reprennent LIGHT/DARK, avec un orange clair assombri pour AA. Les fonds des boutons survolés/enfoncés ont été ajustés pour garder le texte rouge et bleu à 4,5:1. Les tests de contraste couvrent les nouvelles paires ; WPF emploie les couleurs système en contraste élevé. Les hôtes conservant leurs propres palettes peuvent appeler `MueStyles.AddMissingDefaults` pour recevoir les nouvelles clés manquantes.

L’anneau évolue sur 0,8 s ; les points s’éjectent sur 0,7 s ; les coches apparaissent sur 0,5 s ; les entrées montent sur 0,35 s. Les tourniquets tournent en 0,9 s, la recherche en 1,6 s et la note respire en 1,8 s. WPF reproduit le dépassement de la coche avec trois images clés. Windows suit `SystemParameters.ClientAreaAnimation` (Avalonia lit l’équivalent SPI) ; macOS lit [la préférence NSWorkspace de réduction des animations](https://developer.apple.com/documentation/appkit/nsworkspace/accessibilitydisplayshouldreducemotion). Les changements sont relus pendant l’affichage ; les horloges sont arrêtées à la fermeture. En mode réduit, les valeurs finales s’appliquent directement, sans attente supplémentaire.

## Comparaison visuelle

Les tests `InstallationWindowTests`, partagés entre les deux adaptateurs, génèrent les sept états : recherche, à fermer, fermeture, relancé, installation, installé, échec. Les données, fermetures et scans sont factices. Les images couvrent clair/sombre et 100/125/150 %, avec une zone cliente de 720 × 628 correspondant à la maquette de 720 × 660 privée de sa barre de titre de 32 px.

```powershell
dotnet build Mue.sln -m:4
dotnet test Mue.sln -m:4
# Depuis tools/MotionDemo, avec les dépendances de cet outil installées :
node capture-installation-reference.mjs <Main.dc.html> ../../artifacts/redesign/reference
```

Le rendu de référence utilise les palettes et `renderVals` du fichier fourni. Il développe les éléments `sc-if`/`sc-for` sans avoir besoin du `support.js` externe et interdit les accès réseau. Les transitions sont arrêtées à leur état final pour comparer des états stables.

Les captures vivent sous `artifacts/redesign/wpf/net8/`, `artifacts/redesign/avalonia/net8/` et `net10/`, puis `clair-1`, `sombre-1.25`, etc. La référence se trouve dans `artifacts/redesign/reference/{clair,sombre}/` ; les fichiers `*-client.png` omettent la barre de titre. Ces fichiers restent hors git.

| Avant / Before | Après / After | Pourquoi |
| --- | --- | --- |
| Cartes trop hautes, résultats dupliqués | Lignes de 28 px, résultats gardés dans leur groupe, compteur près du titre | Retrouver la densité et les deux groupes de la maquette |
| Bouton Reporter étiré, barre WPF verte | Pied compact, recherche ronde, indicateur natif peint avec les jetons | Suivre la disposition et la palette validées |
| Version et produit de démonstration | Nom et versions fournis par l’hôte ; raisons issues du scan | Réutilisation dans toutes les applications |
| Barre de titre HTML dessinée | Barre native du système, exclue des captures de zone cliente | Conserver déplacement, fermeture, mise à l’échelle et accessibilité natifs |
| Pourcentages et délai de copie scénarisés | Jalons réels, « En cours… », succès seulement après `VerifyLaunch` | Le contrat du backend ne fournit ni pourcentage de copie ni événements après l’arrêt de l’hôte |
| Reconnexion spécifique aux clients de la démonstration | Parents réels et explication générique des sessions | L’hôte ne fournit pas de commande de reconnexion propre à chaque client |

La validation automatique couvre la logique, les consentements, les marqueurs, les ressources, les états accessibles et les valeurs finales en mouvement réduit. Le rendu à 125/150 % est obtenu avec la densité des bitmaps, sans modifier le réglage de la machine. Les particularités du chrome système et le réglage macOS doivent encore être observés sur une vraie session macOS ; aucune application hôte réelle n’est lancée par ces captures.

La version 0.9.0 remplace le contenu du succès par les [nouveautés intégrées](release-notes.md), dans la même fenêtre et avec le même pied. Les autres états et la résolution des bloqueurs gardent le parcours 0.8.0.
