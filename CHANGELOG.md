# Historique

## 0.9.0 — 2026-12-23

### Nouveautés

- **Nouveautés intégrées après une mise à jour.** L’écran Terminé montre les images et GIF des nouveautés de la version installée, avec précédent/suivant, barres cliquables et avance toutes les six secondes. Sans média disponible, les nouveautés restent en texte. Les compteurs cumulent les versions intermédiaires depuis la version précédente.
- **Fenêtre Nouveautés de l’application.** Historique au clavier, version installée, dates, sections colorées, gras, code, liens HTTPS et cadres de médias, en contrôles natifs WPF et Avalonia. Le pied conserve GitHub et Fermer ; aucune note disponible conserve l’ouverture GitHub existante.
- **Sources et rendu partagés.** Markdig (MIT) produit les blocs/inlines/médias neutres ; `IUpdateNotesSource`, `UpdateHistory` et `UpdateVersionNotes` permettent de fournir un CHANGELOG embarqué. Le backend Velopack conserve les `NotesMarkdown` des versions complètes des flux lus ; le reçu d’installation garde cet historique au redémarrage.
- **Images hors ligne et mouvement réduit.** Cache HTTPS atomique dans les données locales de l’application (15 s, 20 Mio par fichier), décodage hors UI via SkiaSharp (MIT), une trame réutilisée par média, bornes de pixels et de mémoire. Première trame et diaporama manuel lorsque les mouvements sont réduits ; arrêt des GIF au masquage, au changement de version et à la fermeture.
- **Validation commune.** Tests du vrai CHANGELOG DockPad, cumul, reprise du reçu, liens, cache hors ligne, tailles/délais/redirections ; tests et captures des deux fenêtres dans les deux adaptateurs. Textes français/anglais complets (169 clés). Détails, mesures et intégration dans [la documentation](docs/release-notes.md).

## 0.8.0 — à paraître

- Refonte animée validée : WPF et Avalonia compilent la même structure et le même comportement pour la recherche des bloqueurs, les cartes par raison, les fermetures/relances et les étapes d’installation. Anneau 184 px, points pulsés puis éjectés, coches animées, tourniquets et bouton principal décrivant l’opération. Fenêtre 720 × 660, liste défilante, contrôles au clavier, noms accessibles et annonces d’état traduites.
- Animations natives (WPF DoubleAnimation/keyframes, Avalonia Animation/Transitions), sans dépendance ajoutée. Réglages Windows et macOS de réduction des animations suivis pendant l’affichage. Palettes LIGHT/DARK et dix jetons de couleur supplémentaires, surchargeables par l’hôte ; contraste AA vérifié, y compris les boutons survolés/enfoncés et le contraste élevé WPF.
- `UpdatesDialogOptions.ApplicationIcon` (`ImageSource` / `IImage`), glyphe de repli ; `ShowSuccessWindow` (vrai par défaut) et surcharge `HandleLaunchAsync(..., options)`. Succès confirmé par `VerifyLaunch` dans la même présentation : durée, nouveautés réelles, lien et fermeture. Le diagnostic rouge permet de fermer un programme non présélectionné puis de reprendre le parcours normal.
- Extension facultative `IUpdateInstallationStore`, `UpdateInstallationReceipt`, métadonnées de `UpdateLaunchOutcome` et `UpdateService.LastLaunch`. Les magasins fournis gardent versions, heure et notes à côté du marqueur existant ; format texte et magasins des hôtes conservés. Une erreur de métadonnées reste sans effet sur l’installation.
- Modèle `UpdateInstallationPresentation` indépendant des vues ; tests communs des fenêtres, des états, du consentement, des marqueurs et du mouvement réduit. Captures des sept états clair/sombre à 100/125/150 % dans `artifacts/redesign`, avec outil de rendu de la maquette HTML pour comparaison. Le backend ne donnant pas de progression de copie, l’installation annonce ses étapes et attend le redémarrage pour confirmer le succès.
- Windows : détection des dossiers courants par lecture du PEB (x64 et enfants WOW64 depuis un hôte x64), en plus des images et des fichiers ouverts. Lecteur injectable `IProcessWorkingDirectoryReader`, raison `UpdateBlockerReason` combinable ; les accès refusés sont ignorés et le contrôle PID/date reste obligatoire. L'enrichissement x64 lit aussi les parents et lignes de commande nativement, sans parcours WMI global. Les bloqueurs de dossier courant ne peuvent pas être délégués à l'installeur, qui ne sait pas les détecter.
- Fenêtres WPF et Avalonia : raison et action conseillée par processus, fermeture/vérification visibles, états `UpdateBlocker.State` et historique des résultats. Après fermeture autorisée d'un groupe, trois générations relancées sont refermées automatiquement ; la limite indique le parent à fermer, sans jamais arrêter ce parent. Suppression du report particulier des relais Windows dans la fenêtre Avalonia pour assurer la parité.
- Retour arrière : `UpdateService.GetRollbackDiagnosisAsync(host)` conserve le constat de `VerifyLaunch`, analyse la fin du journal du backend et refait un scan tolérant. `VelopackBackend` calcule le chemin avec l'AppId et lit au plus 64 Kio du journal Windows. `UpdatesDialog.HandleLaunchAsync(service, host, owner)` vérifie le lancement, montre l'échec et propose de reporter ou de réessayer par le parcours normal (recherche, téléchargement, accord, préparation, contrôle final).
- `UpdatePaths.LeaveInstallDirectory()` quitte le dossier d'installation au démarrage avant de lancer des enfants. Recommandé aux hôtes, en particulier DockPad et ses terminaux.
- Textes intégrés anglais/français complets (152 clés). Aucune rupture de signature existante ; ajout d'API et durcissement du consentement pour les dossiers courants. macOS garde la détection existante ; pas de détection des dossiers courants ni de chemin de journal Velopack automatique sur macOS. Un hôte Windows 32 bits ou ARM64 ne lit pas les dossiers courants.

## 0.7.1 — 2026-12-23

- `Mue.Avalonia` passe à Avalonia 12.2.2 (version exacte, comme avant pour 12.1.4) : une appli Avalonia doit employer la même version. Demandé par AlterVNC.

## 0.7.0 — 2026-12-21

- Option `UpdateServiceOptions.AutomaticCheck` : `Periodic` (défaut, inchangé : 20 s après le lancement, puis toutes les 15 min, au plus une fois toutes les 6 h) ou `AtStartup` (une seule recherche, 20 s après le lancement, même si la dernière date de moins de 6 h ; plus aucun réveil ensuite). La permission (`CanSearch`) et la préférence (`Automatic`) restent respectées. Demandé par AlterVNC.

## 0.6.4 — 2026-12-15

- Correctif : le bouton « Voir sur GitHub » d'`UpdatesDialog` n'avait aucune marge à gauche ni à droite du texte sous WPF (6 px sous Avalonia). Marge intérieure de 12 px des deux côtés. Signalé par PicaLite.

## 0.6.3 — 2026-11-07

- Correctif de la pastille : à l'appui sans nouvelle version, le fond `Brush.Border` rendait le texte invisible en contraste élevé (couleur du texte système des deux côtés, 1:1). L'appui garde le fond `Brush.SurfaceMuted` et prend un contour `Brush.Accent` (WPF et Avalonia). Test : chaque fond de la pastille garde son texte lisible (AA) en clair, en sombre et en contraste élevé. Signalé par PicaLite.

## 0.6.2 — 2026-11-07

- Style par défaut de la pastille `UpdateBadge` (WPF et Avalonia) : police de la fenêtre en 12 px au lieu de Consolas 11 ; au repos, marge intérieure 10 px et contour `Brush.Border` (la pastille WPF était un cercle dont « v1.2.0 » débordait, le contour Avalonia était invisible) ; texte `Brush.TextLabel`. Aspect avec nouvelle version inchangé hors police. Au repos, retour au survol (`SurfaceMuted`) et à l'appui (`Border`). Remarques de PicaLite.

## 0.6.1 — 2026-11-07

- Correctif : la clé `Common_Close` (bouton de fermeture des états hors ligne, à jour, recherche et échec) manquait aux ressources de Mue. Un hôte WPF qui ne la fournissait pas voyait « [Common_Close] ». Ajoutée en anglais (« Close ») et en français (« Fermer ») ; un hôte qui la fournit garde son texte. `UpdateTextKeys.All` passe à 90 clés. Un test vérifie que chaque libellé de `UpdatePresentation` existe dans les ressources de Mue. Signalé par PicaLite.

## 0.6.0 — 2026-11-07

- Crédit « Updates by Mue » dans `UpdatesDialog` (WPF et Avalonia) : plume de Mue et lien vers https://github.com/syl-craft/Mue, en bas à gauche, affiché par défaut, masquable avec `UpdatesDialogOptions.ShowCredit = false`. Nouvelle clé `Update_Credit` (89 clés), constante `UpdateCredit.Url`.
- Le lien a un style explicite (WPF) et un type propre, `CreditLinkButton` (Avalonia) : les styles de l'hôte qui visent `Button` ne s'y appliquent pas. Il s'atteint au clavier et son nom d'automatisation suit la langue. La plume suit le fond réel du pied (changement de thème ou de palette, contraste élevé) pendant que la fenêtre est ouverte.
- Plume lisible à 3:1 au moins : tons du logo sur pied sombre, tons foncés (`#B35C0A`, `#C9700F`) sur pied clair, texte système en contraste élevé (WPF).
- Correctif 0.4.0 : en thème sombre géré par Mue, le libellé « Check for updates automatically » restait noir, car la recherche d'un style de case à cocher trouvait celui de Windows. Seules les ressources de l'application comptent désormais.
- README de vitrine, court et structuré (fonctionnalités, démonstrations en grille, démarrage rapide, paquets) ; le guide d'intégration complet passe dans `docs/guide.md` et `docs/guide.fr.md`.
- README : la ligne de commande s'appelle sur l'exe de `current\`, le lanceur stable Velopack n'attendant pas l'appli et ne rendant pas son code de sortie (constat DockPad).

## 0.5.0 — 2026-11-07

- Ligne de commande pour les scripts et les agents IA : `UpdateCommand.RunAsync(service, host, args, output, token)`, options `--check`, `--yes`, `--close-blockers`, `--restart`, `--json`, codes de sortie 0, 10, 20, 21, 22, 23 et 1. Même déroulé que la fenêtre, sans fenêtre ; le processus courant n'est jamais un bloqueur. JSON : `status`, `current`, `available`, `summary`, `blockers` (`name`, `pid`, `detail`, `relay`, `group`), `message`.
- `IUpdateBackend.Apply(release, silent, restart)`, méthode par défaut qui renvoie à `Apply(release)` ; `UpdateService.Apply(silent, restart)`. `VelopackBackend` transmet `silent` et `restart` à Velopack ; la fenêtre garde `Apply()` (avec fenêtre de progression, relancement).
- README : première installation silencieuse (`Setup.exe --silent`, vérifié sur Velopack 1.2.161), formes PowerShell et cmd vérifiées pour attendre une appli WinExe, attente de la fin de la copie après le code 0. macOS : mode silencieux non vérifié sur une vraie machine.
- `samples/Mue.Sample.Wpf` : verbe `update` ; console du parent attachée seulement sans redirection.
- Revue Codex : processus courant exclu même si le backend l'inclut, un seul JSON sur toutes les issues (exceptions comprises), recherche refusée ou en cours jamais annoncée « à jour », annulation contrôlée à chaque étape.

## 0.4.1 — 2026-11-07

- `VelopackBackend` sans `VelopackApp.Run` ni locator explicite (tests qui lancent l'appli complète) : construction sans exception, `IsInstalled` faux (état `Unavailable`), `CurrentVersion` = `FallbackVersion`, aucune recherche ni requête réseau, y compris par le planificateur automatique. `DownloadAsync` et `Apply` lèvent `InvalidOperationException`. Rien ne change avec un locator.

## 0.4.0 — 2026-11-07

- Textes : `UpdateTextKeys.All` et `UpdateTextKeys.Missing(IUpdateTexts)`. Une langue n'entre que complète (test). Trois clés : `Update_ConfirmHelpForced`, `Update_ConfirmHelpAskToQuit`, `Update_Download`.
- Styles : liste unique `Mue.UpdateStyleKeys` (`Brushes`, `Styles`, `Required`) ; `Mue.Wpf.MueStyleKeys` et `Mue.Avalonia.MueStyleKeys` y renvoient. Enum `MueTheme { System, Light, Dark }`.
- Mue.Wpf : jeu sombre par défaut, `AddMissingDefaults(app, theme)`, `SetTheme(app, theme)` et `SetTheme(app, null)`, barre de titre sombre, `ManageTitleBar`, événement `WindowOpened`. Sans appel de l'hôte, aucun changement de ressource, de barre de titre ni d'abonnement. Mue ne remplace que les valeurs qu'il a ajoutées. Contraste élevé : couleurs système, barre de titre laissée à Windows.
- **Changement de comportement** : `AddMissingDefaults(app)` vaut `System` (clair seul en 0.3.0) et gère la barre de titre ; `ManageTitleBar = false` la laisse à l'hôte.
- Confirmation : avec `Kill` ou `AskToQuit`, l'aide reste visible (WPF et Avalonia).
- `UpdatesDialogOptions` (WPF et Avalonia) : `SeparateInstallStep` (téléchargement puis installation en deux clics) et `ShowBlockers`. Constructeurs 0.3.0 conservés ; l'appel littéral `new UpdatesDialog(service, host, null)` devient ambigu à la compilation (source seulement).
- Tests de contraste WCAG AA des jeux par défaut, WPF et Avalonia, clair et sombre, y compris les boutons survolés et enfoncés. Le rouge sombre par défaut passe de `#FF9B91` à `#FFB4AB` (4,3:1 sur un bouton danger enfoncé).
- Mue.Wpf range ses valeurs par défaut dans un dictionnaire fusionné en premier : une palette de l'hôte chargée après `AddMissingDefaults` l'emporte.
- La liste commune s'appelle `Mue.UpdateStyleKeys`, pour ne pas rendre ambigu `MueStyleKeys` chez un hôte qui importe `Mue` et `Mue.Wpf`.
- `samples/Mue.Sample.Wpf` : appli d'exemple et captures neutres (`--capture`), hors paquets.
- README en anglais (celui des paquets, images en liens absolus) et en français (`README.fr.md`), avec bannières, démarrage rapide compilé contre les paquets 0.3.0 et démonstrations animées hébergées dans le dépôt média `Mue-media`.
- Icône des paquets (`docs/images/mue-icon.png`, logo plume ambre) : `PackageIcon`.
- `tools/MotionDemo` : rendu des démonstrations animées (Chromium headless et ffmpeg), écrit dans `../Mue-media/videos`.

## 0.3.0 — 2026-11-07

- Nouveau paquet `Mue.Avalonia` (Avalonia 12.1.4, .NET 8 et .NET 10) : fenêtres de mise à jour et de bloqueurs, indicateur autonome 40/26 px, ressources dynamiques et repli clair/sombre de faible priorité. Même parcours que `Mue.Wpf`.
- Détection macOS : `MacUpdateBlockerFinder` (macOS 15+) sur le contrat 0.2.0. Un processus dont le chemin est illisible est ignoré, comme sous Windows sans signalement du Restart Manager ; un exécutable de l'appli dont l'identité est illisible reste `Unavailable`. La fermeture restitue les cinq résultats du contrat, accepte l'annulation et garde le signal lié à l'identité, avec un délai de cinq secondes.
- Un `Summary` non nul impose un accord explicite avant `PrepareAsync`, même sans bloqueur ou après une liste vidée par Réessayer. Sans résumé, le parcours reste inchangé.
- `Kill` et `AskToQuit` permettent d'ignorer les groupes décochés. Le contrôle final tolère leurs seules identités PID + heure de démarrage ; les nouveaux processus restent bloquants. Un bloqueur sans heure de démarrage ne peut jamais être ignoré : il faut le fermer. `Refuse` reste strict.
- Les textes fr/en deviennent génériques : `UpdateTexts.AppName` remplace `{AppName}` avant formatage dans les seules ressources de Mue. Les textes des hôtes restent prioritaires et intacts.
- Les aides `AskToQuit` annoncent la demande de quitter et le risque d'interruption sans enregistrement. Ajout des textes de confirmation, d'installation sans fermeture, de scan incomplet, de fermeture de fenêtre et des cinq résultats de fermeture (`UpdatePresentation.CloseResultText`).
- Pour les hôtes WPF : le constructeur de `UpdateBlockersDialog` et son rafraîchissement reçoivent un `UpdateBlockerScan`. `Incomplete` affiche un avertissement ; `IgnoredBlockers` expose les identités acceptées. Les hôtes `Refuse` sans résumé conservent leur parcours et leur rendu lorsque le scan est complet.

## 0.2.0 — 2026-11-06

- `ForcesShutdown` est remplacé par `ShutdownBehavior` : `Refuse`, `AskToQuit`, `Kill`.
- Textes fr/en intégrés et repli par clé ; `IUpdateTexts.TryGet` indique les traductions fournies par l'hôte.
- `IUpdatePendingStore`, stockage atomique `FileUpdatePendingStore` et `VerifyLaunch` pour constater succès ou retour arrière.
- `BlockerQuery` accepte plusieurs fichiers et dossiers ; `Find` retourne `UpdateBlockerScan`. Le classifieur reçoit la requête.
- Inspection Windows en accès limité, processus illisibles signalés par Restart Manager conservés avec `Unavailable`.
- `CloseAsync` accepte un jeton et retourne `UpdateBlockerCloseResult`, avec contrôle d'identité avant chaque arrêt.
- `IUpdateDialogHost.CheckAsync` vérifie sans préparer ; `PrepareAsync` ne s'exécute qu'une fois, après résolution des bloqueurs.
  Le résumé de vérification apparaît dans les deux dialogues ; absent, il n'occupe aucune place.
- `IUpdateBackend.CheckAsync` reçoit un jeton. Les recherches automatiques s'annulent lorsque la permission ou la préférence disparaît.
- Backend Velopack : requêtes annulables, `UserAgent`, option `LatestReleaseOnly` désactivée par défaut.
- `MueStyleKeys`, défauts de thème ajoutés explicitement avec `MueStyles.AddMissingDefaults`, contrôle autonome `UpdateBadge`.
- Tests de processus réels catégorisés `RealMachine` ; `pack.ps1 -Version` permet les préversions sans modifier le contrat publié.

## 0.1.0 — 2026-11-06

- Extraction du moteur de mise à jour de DockPad, de ses contrats d'hôte et de ses tests génériques.
- Paquets Mue, Mue.Velopack (Velopack 1.2.161) et Mue.Wpf pour .NET 8 et .NET 10.
- Dialogues WPF traduits par l'hôte et utilisant ses ressources de thème.
