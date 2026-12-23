# Nouveautés intégrées — Mue 0.9.0

Le parcours `UpdatesDialog.HandleLaunchAsync` conserve la fenêtre d’installation de 0.8.0 et son pied. Le succès affiche les nouveautés de **la version installée** ; les pastilles additionnent les nouveautés et corrections de toutes les versions **strictement après la précédente, jusqu’à l’installée incluse**. Les versions antérieures restent consultables. Les notes sont celles publiées par l’application : Mue ne traduit pas son CHANGELOG.

## Données et adoption par DockPad, PicaLite et AlterVNC

1. Passer les quatre paquets utilisés à **0.9.0**. AlterVNC doit conserver Avalonia **12.2.2** ; .NET 8 et .NET 10 restent pris en charge.
2. Garder `HandleLaunchAsync` après l’ouverture de la fenêtre propriétaire et un magasin implémentant `IUpdateInstallationStore` (les magasins mémoire/fichier de Mue le font). Les notes et l’historique sont enregistrés avant l’installation puis lus dans `UpdateLaunchOutcome.History`, même hors ligne. Les anciens reçus restent lisibles.
3. Publier les notes via le paramètre de notes Markdown du packaging Velopack, avec titres `### Nouveautés` et `### Corrections`. Ajouter `![texte alternatif](https://…)` à une puce ou au paragraphe suivant. Des URL HTTPS stables vers le dépôt média conviennent. Sans images, aucune modification supplémentaire n’est nécessaire : Mue affiche le texte.
4. Les hôtes fournissant toutes les traductions ou brosses ajoutent les clés `Notes_*` et `Brush.Notes*` indiquées par `UpdateTextKeys.Missing` / `UpdateStyleKeys.Missing`. Les ressources Mue fournissent déjà français et anglais ; ce sont les deux langues intégrées. Les nouvelles couleurs suivent les constantes LIGHT/DARK des maquettes et restent surchargeables. Les hôtes WPF qui gèrent leur chrome incluent `ReleaseNotesDialog` dans leur traitement de `MueStyles.WindowOpened`.

### Historique disponible dans Velopack

Le modèle `VelopackAsset` 1.2.161 contient bien `NotesMarkdown` par asset. Mue mémorise les entrées `Type: Full` des `releases.{channel}.json` **déjà téléchargés** par son backend GitHub, sans requête GitHub supplémentaire et sans contourner `LatestReleaseOnly`. Un flux n’est pas nécessairement l’historique complet du projet : il ne contient que les versions que la publication y conserve. Les deltas ne doublonnent pas les comptes. Un backend construit à partir d’un `UpdateManager` externe conserve au minimum les notes de la cible ; fournir une source pour davantage d’historique.

Pour un historique complet et indépendant du réseau, embarquer le CHANGELOG et fournir une source :

```csharp
sealed class ChangelogSource(string markdown) : IUpdateNotesSource
{
    public Task<IReadOnlyList<UpdateVersionNotes>> GetNotesAsync(CancellationToken token = default)
        => Task.FromResult(UpdateHistory.ParseChangelog(markdown));
}

var updates = new UpdateService(backend, new UpdateServiceOptions
{
    PendingStore = pendingStore,
    NotesSource = new ChangelogSource(changelogMarkdown)
});
```

`IUpdateDialogHost.NotesSource` permet aussi une surcharge au moment d’ouvrir le succès, par exemple un CHANGELOG embarqué dans la nouvelle version. Une source configurée sur le service est conservée dans le reçu avant installation ; une source fournie seulement par l’hôte est consultée à l’ouverture. **Premier passage depuis Mue 0.8 ou antérieur :** l’ancien reçu ne contient que les notes de la cible. Pour obtenir immédiatement les compteurs cumulés et les anciennes versions, fournir `host.NotesSource` dans la nouvelle application (CHANGELOG embarqué, par exemple). Sans cette source, cette première confirmation ne montre que les données du reçu ; les mises à jour préparées ensuite par Mue 0.9 conservent l’historique disponible dans les flux. Délai de 15 s et repli sur le reçu/cible si la source échoue. Les versions futures sont écartées. Une version inconnue précédente ne produit aucun cumul inventé : seule l’installée compte.

Une application peut ouvrir directement `new ReleaseNotesDialog(history, host)` avec le patron habituel WPF (`Owner`, `ShowDialog`) ou Avalonia (`ShowDialog(owner)`). Le lien GitHub appelle `host.ReleasePage(version)` pour la version choisie et `LatestReleasePage` sans sélection. Lorsque l’historique est vide, le bouton du succès appelle directement l’ancien `ReleasePage`.

## Markdown et médias

[Markdig 1.8.0](https://www.nuget.org/packages/Markdig/), sous MIT, remplace le parseur par expressions régulières. Le cœur ne dépend d’aucun toolkit graphique. HTML désactivé ; les schémas exécutables, chemins locaux et images HTTP restent inertes. Le rendu partagé `src/Shared/ReleaseNotes*` utilise des TextBlock/Run, boutons, ListBox et images natifs. Gras initial, italique, code, liens et images sont conservés dans le modèle ; la date du titre de release est une métadonnée.

[SkiaSharp 3.119.4](https://www.nuget.org/packages/SkiaSharp/), sous MIT, décode les images/GIF dans les deux adaptateurs. Avalonia 12.2.2 utilise déjà cette version ; WPF ajoute cette dépendance et ses binaires natifs. Ce coût de distribution évite deux implémentations de composition GIF distinctes. Skia gère palettes, transparence, disposal et délais, y compris les trames partielles ; le tampon précédent est réutilisé. Il n’y a pas de copie décodée de toutes les trames, ni de WebView. Le décodage s’exécute par `Task.Run` ; seule la copie du tampon dans la bitmap native passe sur le thread UI.

Les délais sont respectés avec un minimum de 40 ms (25 images/s maximum). Une image dépassant 8 millions de pixels est ignorée ; un budget global de 128 Mio limite les tampons comptabilisés (trois copies par pixel, hors surcoûts natifs/GPU). Un GIF de plus de 2 000 trames reste fixe. Un média invalide, trop grand ou indisponible disparaît, le texte reste. Si tous les médias échouent, le diaporama devient une liste.

`UpdateMediaCache` utilise `%LOCALAPPDATA%/<AppName>/Mue/media` par défaut, des noms SHA-256 des URL et des écritures temporaires atomiques. Seuls HTTPS et les redirections HTTPS sont acceptés par le client par défaut, avec au plus six sauts. Téléchargement en flux, **15 secondes et 20 Mio** par fichier, y compris sans Content-Length. Les fichiers déjà présents sont réutilisés sans réseau. Les erreurs ne produisent pas de dialogue. `IUpdateDialogHost.MediaCache` permet de fournir `new UpdateMediaCache(cheminLocal)` ; le nom de l’application sert uniquement au chemin de repli. Aucun ramasse-miettes de cache global n’est prévu en 0.9.0 : l’hôte peut supprimer ce dossier lorsque les fenêtres sont fermées.

## Mouvement et accessibilité

Le diaporama utilise six secondes par image, recommence son délai après une sélection manuelle et se suspend quand la fenêtre est masquée/minimisée. Les flèches sont de vrais boutons de 44 px avec noms localisés ; les barres sont également des boutons. La ListBox des versions garde les flèches clavier, Home/End et la sélection native. Les médias exposent leur texte alternatif. Les liens ne lancent que les URL HTTPS autorisées, via le navigateur externe.

Windows : `SystemParameters.ClientAreaAnimation` / `SPI_GETCLIENTAREAANIMATION`. Avalonia reprend `UpdateMotionPreferences` de 0.8.0 (Windows et `NSWorkspace.accessibilityDisplayShouldReduceMotion` sur macOS). Les changements sont relus pendant l’affichage. En mouvement réduit : première trame et navigation manuelle. Les décodeurs et timers sont arrêtés/libérés à la fermeture, au retrait du diaporama et au changement de version. Les GIF hors de la zone de défilement sont suspendus. Sur Linux, la préférence système n’est pas encore interrogée par ce mécanisme, comme dans 0.8.0.

## Vérification

Les fixtures `tests/Fixtures/DockPad-1.36.md` reprennent sans reformulation les cinq premières versions du vrai CHANGELOG DockPad au 23 décembre 2026 : **4 nouveautés, 6 corrections** depuis 1.35.0. Les tests de fenêtre partagés réutilisent RenderTargetBitmap et les hôtes existants de Mue. Les médias de capture sont injectés dans un cache HTTPS local : aucun lancement de DockPad ni dépendance au réseau.

```powershell
$env:MUE_NEWS_CAPTURES = 'C:/Users/Sylvain/Documents/Perso/Claude/Mue/Mue-media/captures/nouveautes'
$env:MUE_NEWS_MEDIA = 'C:/Users/Sylvain/Documents/Perso/Claude/DockPad/DockPad-media'
dotnet test Mue.sln -m:4
# Mesures isolées, sans les autres scénarios de tests :
$env:MUE_NEWS_MEASURE = '1'
dotnet test tests/Mue.Tests.Wpf/Mue.Tests.Wpf.csproj -m:4 --filter FullyQualifiedName~MeasureAnimationCpu
dotnet test tests/Mue.Avalonia.Tests/Mue.Avalonia.Tests.csproj -m:4 -f net8.0 --filter FullyQualifiedName~MeasureAnimationCpu
```

Les captures françaises sont dans le dossier externe indiqué, fichiers `{wpf,avalonia}-{termine,nouveautes}-{clair,sombre}-fr.png`. Les zones clientes font 720 × 668 et 1 000 × 688, soit les maquettes privées de leur barre de titre de 32 px. La police et le chrome restent natifs ; les notes réelles plus longues imposent davantage de défilement que les textes abrégés de la maquette. Les illustrations claires fournies restent claires dans le thème sombre. Les captures n’appartiennent pas au dépôt.

### Mesure processeur du 23 décembre 2026

Protocole : `Process.TotalProcessorTime` rapporté au temps réel, un seul test, une seconde de préchauffage puis trois fenêtres de quatre secondes. GIF fourni `12-explorer-drop-light.gif`, **960 × 540, 200 trames, délais de 50 ms**, affiché à 330 px de haut, compilation Debug .NET 8, Windows, 22 processeurs logiques. WPF est mesuré en rendu logiciel, comme le banc de captures stabilisé ; les applications conservent leur mode de rendu habituel. La lecture de plusieurs trames et l’arrêt après fermeture sont vérifiés.

| Mode | WPF, % d’un cœur | WPF, % total | Avalonia, % d’un cœur | Avalonia, % total |
|---|---:|---:|---:|---:|
| GIF animé | 71,70 | 3,259 | 8,92 | 0,405 |
| Mouvement réduit | 0,78 | 0,035 | 0,39 | 0,018 |
| Fenêtre masquée | 0,00 | 0,000 | 1,95 | 0,089 |

Le coût WPF de lecture reste sensible sur un cœur ; la bitmap est réutilisée et l’interpolation rapide réduit le coût, mais ce résultat ne constitue pas un budget garanti. Avalonia est mesuré **dans l’hôte Headless existant**, avec pompage/rendu forcé toutes les 20 ms, y compris au masquage : son résiduel masqué inclut ce banc de test. Ce n’est pas une mesure d’AlterVNC sur son moteur de rendu de production. Les valeurs sont des observations courtes, dépendantes du poste et du média. Les fichiers bruts `wpf-processeur.txt` et `avalonia-processeur.txt` sont à côté des captures ; aucune application hôte n’a été lancée.

### Bilan de validation

- Build solution, tests et packs via `pack.ps1`, toujours `-m:4` : cœur 235 réussis, WPF 83, Avalonia .NET 8 et .NET 10 108 chacun, soit **534 réussites** ; neuf tests natifs macOS sont ignorés sous Windows.
- Les captures WPF utilisent `RenderMode.SoftwareOnly` dans **le seul hôte de test** : cela évite une attente native de `Window.Flush` observée pendant la validation sur un bureau partagé avec d’autres suites WPF. Le produit ne force aucun mode de rendu.
- Comparaison visuelle effectuée pour les huit captures clair/sombre françaises avec les maquettes Main/Notes : structure, palettes, compteurs, pied fixe, médias, sélection et hiérarchie sont repris. Les différences de polices/anticrénelage et barres de défilement restent natives ; le texte réel est plus long que la maquette. Les images d’exemple sont celles fournies, y compris dans le thème sombre.
