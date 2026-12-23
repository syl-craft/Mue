# Mue — guide d'intégration

[← README](https://github.com/syl-craft/Mue/blob/main/README.fr.md) · [English](guide.md)

Tout ce qu'il faut pour intégrer Mue dans une appli : contrat de l'hôte, accord, ligne de commande, textes, thèmes, ressources WPF et Avalonia, détection des bloqueurs, publication locale et tests.

- [Intégration par un hôte](#intégration-par-un-hôte)
- [Ligne de commande](#ligne-de-commande)
- [Textes et langues](#textes-et-langues)
- [Thèmes](#thèmes)
- [Crédit](#crédit)
- [Ressources WPF requises](#ressources-wpf-requises)
- [Intégration Avalonia](#intégration-avalonia)
- [Détection des bloqueurs](#détection-des-bloqueurs)
- [Appli d'exemple](#appli-dexemple)
- [Publication locale](#publication-locale)
- [Tests](#tests)

## Intégration par un hôte

Les textes anglais et français sont intégrés. Configurer un fournisseur est facultatif :

```csharp
UpdateTexts.AppName = "Mon application";
UpdateTexts.Configure(new HostUpdateTexts());
var service = new UpdateService(backend, new UpdateServiceOptions
{
    Log = log,
    Schedule = schedule,
    CanSearch = () => true,
    Time = TimeProvider.System,
    PendingStore = new FileUpdatePendingStore(profilePendingPath),
});
var dialog = new Mue.Wpf.UpdatesDialog(service, dialogHost);
dialog.ShowDialog();
```

Les noms HostUpdateTexts, backend, log, schedule et dialogHost représentent les implémentations
de l'hôte. Celui-ci fournit :

- **IUpdateTexts** : `TryGet` indique les clés connues ; `T`, `F`, `Formatting` et `LanguageChanged` gardent leur rôle.
  Les clés inconnues retombent sur les ressources de Mue selon `CurrentUICulture`. `Configure(null)` rétablit les textes intégrés.
  Les ressources françaises voyagent dans les assemblies satellites des paquets ; SmartFormat porte les pluriels.
  `UpdateTexts.AppName` vaut par défaut le nom de l'assembly d'entrée. Le jeton littéral
  `{AppName}` des ressources de Mue est remplacé avant `T` et le formatage `F` ; les textes
  fournis par l'hôte restent intacts.
- **IUpdateLog** : journalisation des erreurs. SilentUpdateLog convient à un hôte sans journal.
- **IUpdateSchedule** : préférence Automatic, dernière recherche et persistance de RecordCheck.
  MemoryUpdateSchedule convient aux fixtures.
- **IUpdateBackend** : état de l'installation, version, recherche, téléchargement et application.
  Mue.Velopack fournit VelopackBackend ; FakeUpdateBackend permet les essais sans réseau.
- **IUpdateBlockerClassifier** : identification des relais et exclusions propres à l'application.
  ProgramClassifier traite les processus comme des programmes ordinaires.
- **IUpdateDialogHost** : vérification sans effet de bord (`CheckAsync`), préparation (`PrepareAsync`), transfert avant application, reprise en cas d'échec,
  sortie, erreurs, liens de release, journal, classificateur et IUpdateBlockerFinder.
  Le propriétaire est un object ; le contrat ne dépend pas de WPF.

L'hôte résident appelle StartPolling puis Dispose à l'arrêt. La recherche commence après
20 secondes, réévalue toutes les 15 minutes la permission et la préférence, et respecte six heures
entre recherches. Avec `UpdateServiceOptions.AutomaticCheck = AutomaticCheck.AtStartup`, elle ne
cherche qu'une fois, 20 secondes après le lancement, même si la dernière recherche date de moins de
six heures, puis plus jamais. Aucun téléchargement ne déclenche à lui seul l'application de la mise à jour.

`ShutdownBehavior` décrit le comportement de l'installeur : `Refuse` refuse les programmes
encore ouverts, `AskToQuit` leur demande de quitter, `Kill` les arrête. Le backend Velopack
choisit `AskToQuit` sur macOS, `Kill` ailleurs. DockPad choisit `Refuse` pour ses binaires
adaptés à **Velopack 1.2.161** : ne pas monter cette dépendance implicitement.

`CheckAsync(owner, token)` retourne `UpdatePreparationCheck(CanContinue, Summary)` sans fermer
ni libérer de session. Après téléchargement : vérification, recherche des bloqueurs, dialogue
si nécessaire, contrôle final sans enrichissement, puis une seule préparation, `BeforeApply`,
`Apply`, `ExitAfterApply`. Reporter ou fermer le dialogue des bloqueurs ne prépare pas l'hôte.
Le résumé facultatif apparaît dans les deux fenêtres ; nul, son emplacement reste replié.

### Accord et programmes ignorés

1. `CheckAsync` annonce les effets de la préparation dans `Summary`, sans les exécuter.
2. Sans résumé et sans bloqueur, le parcours continue directement. Sans résumé, une liste
   vidée par **Réessayer** ou par une fermeture vaut accord, comme auparavant.
3. Avec un résumé non nul (même vide), le dialogue s'ouvre toujours. Sans bloqueur, il affiche
   **Confirmer l'installation**, le résumé et **Confirmer et installer**. Seul ce bouton vaut accord.
4. Avec des bloqueurs, le résumé reste visible. **Fermer N programmes et installer** autorise
   leur fermeture. Si **Réessayer** ou cette fermeture vide la liste, le dialogue reste ouvert
   en confirmation ; l'utilisateur confirme avant toute préparation.
5. Pour `Kill` ou `AskToQuit`, décocher un groupe accepte de le laisser à l'installeur.
   Le bouton ferme les groupes cochés, puis poursuit si seuls les ignorés restent.
   Sans groupe coché, **Installer sans les fermer** donne cet accord directement.
   Un processus `Unavailable` peut lui aussi être ignoré ; il ne peut pas être fermé.
6. Les programmes cochés qui restent ouverts passent dans la liste des restants, avec
   **Forcer l'arrêt et installer**. `Kill` annonce un arrêt forcé par l'installeur ; `AskToQuit`
   annonce une demande de quitter, avec un risque d'interruption sans enregistrement.
   `Refuse` exige toujours la disparition de tous les bloqueurs et ne permet pas d'ignorer.
7. Le contrôle final (`enrich: false`) accepte seulement les identités ignorées lors de l'accord
   (PID et heure de démarrage). Un nouveau processus, même avec un PID réutilisé, bloque.
   Ensuite seulement : `PrepareAsync`, `BeforeApply`, `Apply`, `ExitAfterApply`.

**Options (0.4.0).** `new UpdatesDialog(service, host, new UpdatesDialogOptions { SeparateInstallStep = true })`
sépare le parcours en deux : **Télécharger** télécharge seulement et s'arrête sur *Nouvelle version prête* ;
**Redémarrer et installer** lance ensuite la préparation et l'installation. Sans options, un seul clic télécharge
et installe, comme en 0.3.0. `UpdatesDialogOptions.ShowBlockers` remplace l'affichage des bloqueurs (tests). Les
constructeurs 0.3.0 restent ; seul l'appel littéral `new UpdatesDialog(service, host, null)` devient ambigu à la
compilation.

**Aide en confirmation.** Avec `Kill` ou `AskToQuit`, la fenêtre de confirmation prévient que les programmes qui
utiliseraient les fichiers de l'appli d'ici là seront arrêtés ou recevront une demande de quitter. Avec `Refuse`,
elle n'affiche que le résumé.

**Un groupe par programme.** Plusieurs instances d'un même programme forment un seul groupe : on les ferme ou on
les ignore ensemble.

**Reporter**, Échap ou la fermeture de la fenêtre ne donnent aucun accord et n'appellent jamais
`PrepareAsync`. `UpdateBlockersDialog` reçoit désormais un `UpdateBlockerScan`, et son délégué
`refresh` retourne ce même type. `scan.Incomplete` affiche un avertissement séparé de l'état de
fermeture incomplète (`incomplete`, utilisé par les fixtures). `IgnoredBlockers` expose les identités
acceptées pour le contrôle final. `UpdatePresentation.CloseResultText` traduit les cinq résultats
de `CloseAsync`.

`Apply` écrit la version attendue avant de lancer le backend et la retire si celui-ci lève.
Pour une vérification sans interface au démarrage résident, appeler `service.VerifyLaunch()` une fois : `None`, `Succeeded` ou
`RolledBack`, avec versions attendue et courante. Le marqueur est consommé. Seule l'égalité
textuelle, sans préfixe `v`, est examinée. Le stockage par défaut est en mémoire ; utiliser
`FileUpdatePendingStore` dans le profil pour traverser les redémarrages.

`BlockerQuery` contient les chemins à examiner (dossiers ou fichiers), et exclut le processus
courant sauf `IncludeCurrentProcess`. `Find(query, classifier, enrich)` retourne un
`UpdateBlockerScan` ; une détection en échec lève. `Incomplete` signale au moins un processus
`Unavailable`, gardé lorsqu'il est signalé par Restart Manager mais reste illisible. Son
arrêt retourne `AccessDenied`. `CloseAsync` retourne `Closed`, `StillRunning`, `AccessDenied`,
`Gone` ou `IdentityChanged`, avec contrôle PID/date à chaque tentative.

Les recherches reçoivent un jeton annulé par `Dispose`. Une recherche automatique est aussi
annulée à la désactivation, ou au cycle suivant si `CanSearch` devient faux. L'annulation
n'affiche pas d'erreur. `VelopackBackendOptions.UserAgent` vaut `Mue` par défaut ;
`LatestReleaseOnly = true` limite GitHub à `/releases/latest`, sans repli vers une autre release.
Cette option vaut `false` par défaut, notamment pour DockPad.

UpdatesDialog n'a pas de constructeur sans paramètre : la fabrique appartient à l'hôte.
L'extension XAML `{mue:T Clé}` crée une liaison OneWay vers un indexeur singleton, actualisé sur
LanguageChanged. L'hôte reste responsable du thread d'interface pour les changements de langue.


### Démarrage, dossiers courants et retour arrière (0.8.0)

Recommandé, très tôt au démarrage, **avant tout lancement de processus enfant** :

```csharp
Mue.UpdatePaths.LeaveInstallDirectory();
```

Cette méthode passe du dossier de contenu de l'application (ou d'un sous-dossier) au profil utilisateur.
Elle retourne `true` si le dossier a changé, `false` s'il était déjà ailleurs ou si le changement est impossible.
Elle ne change pas les dossiers courants des enfants déjà lancés. L'hôte doit employer des chemins absolus pour
ses ressources, par exemple `AppContext.BaseDirectory`, et peut fournir explicitement la racine à quitter.

Après ouverture de la fenêtre principale de DockPad, sur le thread WPF, **remplacer** l'appel isolé à `VerifyLaunch()` par :

```csharp
await Mue.Wpf.UpdatesDialog.HandleLaunchAsync(service, dialogHost, mainWindow);
```

Pour PicaLite/AlterVNC, même appel avec `Mue.Avalonia.UpdatesDialog`. Un seul appel suffit ; conserver
`FileUpdatePendingStore` dans le profil pour retrouver la version attendue après redémarrage.
Un lancement ordinaire ne montre aucune fenêtre et ne consulte ni journal ni processus. Un lancement réussi affiche
la confirmation décrite ci-dessous (désactivable). Après `RolledBack`, la fenêtre indique
la version visée, la cause estimée et les programmes à fermer, puis propose **Réessayer l'installation** / **Plus tard**.
Réessayer ouvre le parcours normal : recherche de la version actuellement proposée par la source, téléchargement
(éventuellement depuis le cache Velopack), vérification de l'hôte, accord sur son résumé, contrôle final, préparation
et installation. Ce choix n'applique jamais un paquet arbitraire extrait du journal.

Pour une présentation propre à l'hôte : `await service.GetRollbackDiagnosisAsync(dialogHost)` fournit
`Launch`, `Cause` (`FilesInUse`, `InstallerError`, `Unknown`), `Scan` et `ScanFailed`. Il reste utilisable après
`VerifyLaunch()`, qui conserve son contrat de consommation unique du marqueur. Le diagnostic n'exécute aucune préparation.
Lecture en arrière-plan, 64 Kio maximum, attente du journal limitée à une seconde et du scan à trois secondes ;
un journal absent, verrouillé, illisible ou un scan défaillant laisse l'explication générique visible. Le backend
implémente facultativement `IUpdateRollbackLog` ; le cœur ne référence jamais Velopack.
Sous Windows, le chemin est `%LOCALAPPDATA%\velopack\velopack_<AppId>.log` (identifiant du paquet, pas `UpdateTexts.AppName`).
La cause est une indication issue de la dernière tentative présente dans la fin du journal, pas une preuve
que les programmes encore présents sont ceux qui ont bloqué cette tentative.

Le scan Windows ajoute la raison `WorkingDirectory` lorsqu'un processus retient le dossier d'installation ou
un sous-dossier. Lecture du PEB x64, ou du PEB WOW64 d'un enfant 32 bits, avec vérification de l'heure de démarrage
sur le même handle ; erreurs d'accès ignorées. Les images et fichiers ouverts restent détectés ; les raisons sont combinables.
L'enrichissement x64 lit également les lignes de commande et les parents nativement, sans interrogation WMI globale.
Les processus élevés/protégés peuvent être illisibles. Depuis un hôte 32 bits ou ARM64, cette lecture est ignorée proprement.
Les dossiers courants ne peuvent pas être ignorés pour les confier à Velopack : il ne les voit pas. Pour un terminal,
l'utilisateur est invité à **fermer sa fenêtre**. La fermeture douce peut rester sans effet pour une console sans
fenêtre principale ; l'utilisateur la ferme ou accepte ensuite l'arrêt forcé proposé par le parcours existant.

Après fermeture de relais, la vérification attend 2,5 secondes pour laisser leurs superviseurs réagir.
Les deux fenêtres montrent la fermeture et la vérification en cours, puis **Fermé ✓** ou **Échec de la fermeture**.
`UpdateBlocker.State` (`Idle`, `Closing`, `Checking`, `Closed`, `Failed`) prépare l'animation future sans l'imposer.
Lorsqu'un groupe fermé réapparaît avec de nouvelles identités, la fenêtre annonce **Relancé par <parent>** et
reprend la fermeture autorisée jusqu'à trois fois. Ensuite elle demande de fermer le parent ou de revenir plus tard.
Elle ne ferme jamais le parent automatiquement. L'observation porte sur les scans ; une relance plus tardive reste
possible et sera refusée par le contrôle final si elle est déjà présente à cet instant.

**macOS :** le parcours de retour arrière et les nouveaux états fonctionnent, mais la lecture des dossiers courants
et le chemin automatique du journal Velopack ne sont pas fournis. Le scan natif existant reste inchangé ; sans journal
fourni par un backend, le diagnostic explique que la cause est inconnue.

### Fenêtre animée d’installation (0.8.0)

WPF et Avalonia partagent la structure et les décisions d’affichage : anneau de 184 px, groupes et raisons,
états par processus, étapes, confirmation et diagnostic. La fenêtre mesure 720 × 660 par défaut et sa liste défile.

```csharp
var dialogOptions = new Mue.Wpf.UpdatesDialogOptions
{
    ApplicationIcon = applicationImage, // WPF : ImageSource ; Avalonia : IImage
    ShowSuccessWindow = true,
};
var dialog = new Mue.Wpf.UpdatesDialog(service, dialogHost, dialogOptions);
await Mue.Wpf.UpdatesDialog.HandleLaunchAsync(service, dialogHost, mainWindow, dialogOptions);
// Même API avec Mue.Avalonia.UpdatesDialog / UpdatesDialogOptions.
```

L’icône appartient à l’hôte ; sans image, un glyphe neutre apparaît. Pour une fenêtre de bloqueurs construite
directement : `ApplicationIcon`, `CurrentVersion` et `TargetVersion`. `UpdateTexts.AppName` fournit le nom de l’appli.
Passer `ShowSuccessWindow = false` à `HandleLaunchAsync` masque seulement la confirmation de succès.

Après redémarrage vérifié, la fenêtre montre la durée depuis `Apply` et les puces des notes réellement téléchargées.
Les magasins fournis implémentent l’extension facultative `IUpdateInstallationStore`, avec un fichier adjacent
`.installation.json` pour `FileUpdatePendingStore`. Les anciens marqueurs et les magasins personnalisés existants
restent valides ; les informations indisponibles sont omises. `UpdateService.LastLaunch` conserve le constat même
si l’hôte a déjà consommé le marqueur avec `VerifyLaunch`.

Le backend ne fournit pas de pourcentage de copie : les étapes suivent les événements réels et la réussite attend
le redémarrage. Les animations natives respectent les préférences Windows et macOS. Les boutons sont accessibles
au clavier et les changements d’état sont traduits et exposés aux lecteurs d’écran.

Voir [les jetons, la conservation des contrats, les captures et les écarts avec la maquette](installation-ui.md).

## Ligne de commande

Pour les scripts et les agents IA : installer ou mettre à jour sans aucune fenêtre. La mise à jour par la fenêtre
reste au clic.

**Première installation.** L'installateur Velopack de l'appli installe en silence (vérifié sur Velopack 1.2.161) :

```powershell
.\MonAppli-win-Setup.exe --silent                 # -s : aucune fenêtre, répond oui à toutes les questions
.\MonAppli-win-Setup.exe --silent --installto D:\Applis\MonAppli --log setup.log
```

**Mise à jour.** L'appli relaie un verbe de sa propre ligne de commande à `UpdateCommand`, avec le même
`IUpdateDialogHost` que la fenêtre :

```csharp
if (args.FirstOrDefault() == "update")
    return await UpdateCommand.RunAsync(service, host, args.Skip(1).ToArray(), Console.Out);
```

Même déroulé que la fenêtre (recherche, téléchargement, vérification de l'hôte, résumé, bloqueurs, contrôle final, une
seule préparation, installation), sans fenêtre. La commande ne compte jamais son propre processus parmi les bloqueurs.

| Option | Effet |
|---|---|
| `--check` | Recherche seulement |
| `--yes` | Accepte le résumé annoncé par l'hôte (`UpdatePreparationCheck.Summary`) |
| `--close-blockers` | Ferme les programmes qui utilisent les fichiers de l'appli, **fenêtres ouvertes de l'appli** comprises : fermeture douce, sauf les relais MCP, que le chercheur Windows arrête directement (comme dans la fenêtre) |
| `--restart` | Relance l'appli après l'installation (par défaut, pas de relancement : le script décide) |
| `--json` | Écrit un seul objet JSON |

| Code | `status` | Cas |
|---|---|---|
| 0 | `up-to-date` / `updated` | Déjà à jour, ou installation lancée |
| 10 | `available` | `--check` : une nouvelle version existe |
| 20 | `blocked` | Des programmes utilisent les fichiers de l'appli (sans `--close-blockers`, ou encore ouverts après fermeture) |
| 21 | `consent-required` | L'hôte annonce un résumé, sans `--yes` |
| 22 | `unavailable` | Appli non installée par Velopack |
| 23 | `refused` | L'hôte refuse (`CanContinue` ou `PrepareAsync` faux) |
| 1 | `error` | Échec de recherche, de téléchargement ou d'installation |

JSON : `status`, `current`, `available` (version visée), `summary`, `blockers` (`name`, `pid`, `detail`, `relay`,
`group`) et `message`. `relay` indique à un agent que la fermeture coupera des sessions MCP, peut-être la sienne.

- **Le code 0 `updated` arrive avant la fin de la copie** : Velopack remplace les fichiers une fois l'appli quittée.
  Pour savoir quand c'est fini, relancer `update --check --json` jusqu'à obtenir `status` `up-to-date` avec `current`
  égal à la version `available` obtenue.
- **Une appli fenêtrée (WinExe) n'est pas attendue** par un appel simple depuis PowerShell ou une invite cmd
  interactive. Vérifié sur l'appli d'exemple :

```powershell
$result = & .\MonAppli.exe update --json | Out-String   # attend, capture le JSON ; code dans $LASTEXITCODE
$p = Start-Process .\MonAppli.exe -ArgumentList "update --json" -Wait -PassThru -NoNewWindow -RedirectStandardOutput out.json
$p.ExitCode
```

  Dans un script `.cmd`, cmd attend une appli fenêtrée : `MonAppli.exe update --json > out.json` donne le code dans
  `%ERRORLEVEL%` et le JSON dans le fichier. Dans une invite cmd interactive, `start /wait "" MonAppli.exe update --json`
  donne le code mais pas la sortie. Une WinExe n'écrit dans la console qu'après `AttachConsole(ATTACH_PARENT_PROCESS)` :
  ne l'appeler **que si la sortie n'est pas redirigée** (`GetStdHandle(STD_OUTPUT_HANDLE)` vaut 0), sinon la console
  remplace la redirection et le JSON est perdu.
- **Appeler l'exe de `current\`.** Le lanceur stable à la racine d'une installation Velopack (le stub) démarre l'appli
  sans l'attendre et ne rend pas son code de sortie (constaté par DockPad sur Velopack 1.2.161). Les scripts appellent
  `%LocalAppData%\<packId>\current\MonAppli.exe update --json`. Le dossier d'installation est l'identifiant du paquet
  Velopack, qui peut différer du nom de l'appli et de son dossier de profil (PicaLite : `%LocalAppData%\PicaLiteApp`).
- **Une appli de la zone de notification** peut répondre `StillRunning` à une fermeture douce si sa fenêtre se cache au
  lieu de quitter. L'hôte gère ce cas : relayer `update` à l'instance ouverte, ou la faire quitter sur une fermeture douce.
- **macOS :** le mode silencieux n'est pas encore vérifié sur une vraie machine.

## Textes et langues

Mue fournit l'anglais et le français. **Une langue n'entre que complète** : un test vérifie que chaque langue
intégrée a exactement les clés des ressources neutres.

`UpdateTextKeys.All` énumère toutes les clés de texte. `UpdateTextKeys.Missing(texts)` retourne celles que votre
`IUpdateTexts` ne fournit pas. Il sert aux applis qui fournissent **tous** leurs textes (langue propre,
pseudo-langue) : ajoutez `Assert.Empty(UpdateTextKeys.Missing(mesTextes))` à vos tests, et une clé ajoutée par
une nouvelle version de Mue y apparaît au lieu d'une fenêtre aux langues mélangées. Pour une appli qui ne
surcharge qu'une partie des textes, ou aucun, la liste est non vide par conception : elle est informative.

**Langue choisie par l'appli.** Les textes intégrés de Mue suivent `CurrentUICulture`. Une appli qui choisit sa
langue sans suivre Windows règle cette culture et prévient Mue par `LanguageChanged` :

```csharp
var texts = new AppLanguageTexts();
UpdateTexts.Configure(texts);
texts.Switch(CultureInfo.GetCultureInfo("fr"));

/// <summary>Mue garde ses textes anglais et français, mais suit la langue choisie dans l'appli.</summary>
sealed class AppLanguageTexts : IUpdateTexts
{
    public CultureInfo Formatting { get; private set; } = CultureInfo.CurrentUICulture;
    public event EventHandler? LanguageChanged;

    // Aucune clé fournie : Mue répond avec ses propres textes, dans la langue de CurrentUICulture.
    public bool TryGet(string key, out string text) { text = ""; return false; }
    public string T(string key) => key;
    public string F(string key, params object?[] args) => key;

    public void Switch(CultureInfo culture)
    {
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        Formatting = culture;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }
}
```

## Thèmes

`Mue.UpdateStyleKeys.Required` est la liste unique des ressources lues par les fenêtres, commune à WPF et Avalonia
(`Mue.Wpf.MueStyleKeys` et `Mue.Avalonia.MueStyleKeys` y renvoient). Les jeux par défaut ont un accent bleu
neutre et respectent le contraste WCAG AA, en clair et en sombre.

**WPF.** Choisir le thème des valeurs par défaut de Mue et de la barre de titre de ses fenêtres :

```csharp
MueStyles.AddMissingDefaults(app, MueTheme.System); // ajoute les clés absentes ; System suit le mode clair/sombre de Windows
MueStyles.SetTheme(app, MueTheme.Dark);             // à chaque bascule de thème de l'appli
MueStyles.SetTheme(app, null);                      // rendre toute la main à l'appli
```

- **Tant que l'appli n'appelle ni `AddMissingDefaults` ni `SetTheme`, Mue.Wpf ne touche ni aux ressources, ni à la
  barre de titre, ni aux événements Windows.** Une appli qui fournit toute sa palette et peint ses barres de titre
  garde son rendu.
- Mue ne remplace que les valeurs qu'il a lui-même ajoutées : une clé fournie par l'appli n'est jamais touchée.
- `System` s'abonne aux changements de réglages Windows et se réapplique ; `SetTheme(app, null)` se désabonne et
  retire les valeurs ajoutées par Mue.
- Contraste élevé Windows : avec `System`, Mue complète les clés absentes avec les couleurs système, jamais avec
  son jeu clair ou sombre, et laisse la barre de titre à Windows.
- Barre de titre : sombre (mode sombre immersif DWM) quand le thème effectif est sombre. `MueStyles.ManageTitleBar
  = false` la laisse à l'appli ; `MueStyles.WindowOpened` lui donne chaque fenêtre de Mue avant son affichage.
- `AddMissingDefaults(app)` sans thème vaut désormais `System` (il ne fournissait que le clair en 0.3.0).

**Avalonia.** Les fenêtres suivent le `ThemeVariant` de l'application. Sous Windows, Avalonia peint la barre de
titre d'après `ActualThemeVariant`. **Limite connue, macOS :** la barre de titre suit l'apparence du système, pas
le `ThemeVariant` de l'appli.

## Crédit

La fenêtre de mise à jour affiche un crédit discret en bas à gauche : la plume de Mue et un lien « Mises à jour par
Mue » vers https://github.com/syl-craft/Mue (clé de texte `Update_Credit`, traduite). Il est affiché par défaut, y
compris avec les constructeurs 0.3.0. Pour le masquer par le code :

```csharp
new UpdatesDialog(service, host, new UpdatesDialogOptions { ShowCredit = false });
```

- Le lien a son propre style (WPF) et son propre type de contrôle (Avalonia) : les styles de l'appli qui visent
  `Button` ne s'y appliquent pas. Il s'atteint avec Tab, s'ouvre avec Entrée ou Espace, et se souligne au survol et au
  focus. Les lecteurs d'écran annoncent « Mises à jour par Mue, github.com/syl-craft/Mue », dans la langue courante.
- Le texte utilise `Brush.TextSubtle` sur le pied (`DialogFooter`, `Brush.SurfaceCard`). Les jeux par défaut de Mue
  respectent AA pour ce couple ; **une appli qui fournit sa palette le vérifie dans ses propres tests de contraste.**
- La plume garde les deux tons ambre du logo sur un pied sombre, et des tons plus foncés sur un pied clair, pour rester
  au-dessus de 3:1 (WCAG 1.4.11). En contraste élevé Windows (WPF), elle prend la couleur du texte système.

## Ressources WPF requises

Mue.Wpf reprend les ressources de l'application, sans embarquer de thème. Fournir ces styles :

- PrimaryButton, SecondaryButton et DangerButton : styles Button.
- DialogFooter : style Border.

Fournir les brosses suivantes, avec des valeurs adaptées au thème actif :

```text
Brush.Surface             Brush.SurfaceCard        Brush.SurfaceMuted
Brush.Text                Brush.TextLabel          Brush.TextDetail
Brush.TextSmall           Brush.TextSubtle         Brush.Separator
Brush.Border              Brush.Accent             Brush.AccentText
Brush.AccentTint          Brush.AccentSelected     Brush.AccentBorderSoft
Brush.Danger              Brush.DangerSurface      Brush.DangerBorder
Brush.WarnTextAlt         Brush.TextDisabled       Brush.AccentTintStrong
Brush.Success             Brush.Warning            Brush.WarningSurface
Brush.GroupRelay          Brush.GroupDirectory     Brush.GroupFiles
Brush.ProgressTrack       Brush.Footer             Brush.ActionForeground
Brush.DangerForeground
```

Les références dynamiques suivent les remplacements de ressources de l'hôte. Ses styles
implicites de contrôles (case à cocher, barre de progression, etc.) s'appliquent aussi.
BoolToVisibilityConverter est déclaré dans UpdatesDialog : l'hôte n'a pas à fournir cette clé.

`MueStyleKeys.Required` énumère le contrat exact et `MueStyleKeys.Missing(app.TryFindResource)`
permet de le tester. Un hôte sans thème peut appeler `MueStyles.AddMissingDefaults(app)` :
seules les clés absentes sont ajoutées aux ressources de l'application. Aucun dictionnaire
n'est fusionné dans les fenêtres. DockPad conserve entièrement ses palettes.

`UpdateBadge` est un bouton autonome, sans barre imposée : `VersionIndicator`, `Status`,
`HasRelease`, `Command` et événement `Click`. Sa cible transparente mesure 40 px de haut et sa
pastille 26 px ; les brosses dynamiques suivent le thème de l'hôte.

```xml
<mue:UpdateBadge VersionIndicator="{Binding Updates.VersionIndicator}"
                 Status="{Binding Updates.Status}" HasRelease="{Binding Updates.HasRelease}"
                 Command="{Binding OpenUpdates}" />
```

## Intégration Avalonia

Après les ressources et le thème de l'hôte, appeler explicitement
`Mue.Avalonia.MueStyles.AddMissingDefaults(app)` au démarrage. Les clés sont les mêmes que
`Mue.Wpf.MueStyleKeys.Required` ; les trois boutons et `DialogFooter` sont des `ControlTheme`
Avalonia ciblant respectivement `Button` et `Border`. Le repli clair/sombre ne fournit que les
clés absentes, dans le premier dictionnaire fusionné, derrière les ressources de l'hôte.
Les fenêtres ne fusionnent aucun dictionnaire et utilisent `DynamicResource`.

```csharp
var dialog = new Mue.Avalonia.UpdatesDialog(service, dialogHost);
await dialog.ShowDialog(owner);
```

`dialogHost` implémente le contrat générique `IUpdateDialogHost` ; les propriétaires reçus
sont des `Avalonia.Controls.Window`. Le thème de contrôles de l'hôte (Fluent ou autre) reste
responsable des cases à cocher et barres de progression. L'extension `{mue:T Clé}` suit
`UpdateTexts.LanguageChanged` sur le thread d'interface. `UpdateBadge` expose les mêmes
propriétés, `Command`, `CommandParameter` et `Click` que le contrôle WPF ; la cible est
entièrement cliquable sur 40 px et la pastille mesure 26 px.

Les tests `Mue.Avalonia.Tests` utilisent Skia et `Avalonia.Headless.XUnit` sur les deux cibles.
Ils écrivent les captures dans `artifacts/avalonia/net8.0` et `artifacts/avalonia/net10.0`,
dossier ignoré par git.

## Détection des bloqueurs

Le cœur ne référence ni WPF ni Velopack et ne cible pas Windows. Seul
WindowsUpdateBlockerFinder est réservé à Windows, avec System.Management 8.0.0 et les appels
natifs. UpdateBlockers conserve les opérations pures de sélection et d'identité ; la recherche
et la fermeture passent par IUpdateBlockerFinder.

Sur macOS 15+, `MacUpdateBlockerFinder` reçoit une `UpdateBlockerQuery` contenant des chemins
absolus de bundles `.app`, de dossiers ou d'exécutables. Les chemins sont résolus par `realpath`
avant le filtrage, avec une comparaison sensible à la casse. `IncludeCurrentProcess` permet
de lister le processus courant ; sa fermeture reste refusée.
La fermeture douce attend cinq secondes ; le constructeur
`new MacUpdateBlockerFinder(exitTimeout: TimeSpan.FromSeconds(7), log: log)` permet de régler ce délai.
Conserver les objets retournés par `Find` et utiliser la même instance pour `CloseAsync` :
elle garde leur audit token natif. Sans ce token, aucun signal n'est envoyé.
`Find(query, classifier, enrich)` retourne un `UpdateBlockerScan`. Un processus dont le chemin
est illisible est ignoré : rien ne le rattache aux chemins demandés (comme sous Windows, hors signalement
Restart Manager). Un exécutable retenu dont l'identité est illisible est listé avec `Unavailable`.
Ces bloqueurs ne sont pas présélectionnés, rendent le scan `Incomplete` et ne peuvent pas être fermés.
`CloseAsync(blocker, force, token)` retourne les cinq valeurs de `UpdateBlockerCloseResult` ;
l'annulation interrompt l'attente sans envoyer de signal supplémentaire.

## Appli d'exemple

`samples/Mue.Sample.Wpf` est une appli « Notebook » dont la mise à jour 1.3.0 est simulée par `FakeUpdateBackend`,
sans réseau. `Mue.Sample.Wpf.exe --capture artifacts/wpf` écrit des captures neutres des fenêtres de Mue (clair et
sombre, anglais et français) dans `artifacts/`, ignoré par git. `Mue.Sample.Wpf.exe update --json` lance la ligne de
commande sur la mise à jour simulée. L'exemple n'est pas empaqueté.

## Publication locale

Installer les SDK .NET 8 et .NET 10 et le support WPF sur Windows, puis exécuter :

```powershell
./pack.ps1
./pack.ps1 -Feed C:\mon-flux-nuget
./pack.ps1 -Feed C:\mon-flux-nuget -Version 0.3.0-b3.1 -SkipTests
```

Le script compile et teste la solution, puis empaquette les quatre projets en Release avec -m:4.
Le flux par défaut est C:\Users\Sylvain\nuget-local. Pour un projet consommateur, définir
RestoreAdditionalProjectSources à partir d'une propriété MueFeed surchargeable :

```xml
<PropertyGroup>
  <MueFeed Condition="'$(MueFeed)' == ''">C:\Users\Sylvain\nuget-local</MueFeed>
  <RestoreAdditionalProjectSources>$(RestoreAdditionalProjectSources);$(MueFeed)</RestoreAdditionalProjectSources>
</PropertyGroup>
```

Passer -p:MueFeed=... aux commandes dotnet pour changer de flux. Ne pas placer de chemin
local absolu dans un nuget.config versionné.

**Une version publiée ne se republie pas.** NuGet conserve les paquets dans ~/.nuget/packages
(ou NUGET_PACKAGES) : remplacer un .nupkg ne met pas à jour les consommateurs déjà restaurés.
Augmenter Version dans Directory.Build.props et mettre à jour le changelog avant une nouvelle
publication. Le script refuse d'écraser une version présente dans le flux.

## Tests

`dotnet build Mue.sln -m:4` puis `dotnet test Mue.sln -m:4 --filter "Category!=RealMachine"`.
Les tests Windows `RealMachine` consultent les vrais processus et Restart Manager ; les exécuter
sur une machine Windows hors bac à sable avec `--filter "Category=RealMachine"`. Ils ne sont pas
désactivés. Les tests natifs Mac portent `RealMachine` et `MacNative` ; ils sont ignorés hors
macOS 15+. Sur Mac, les lancer avec `dotnet test tests/Mue.Tests/Mue.Tests.csproj -m:4 --filter "Category=MacNative"`.
Les tests HTTP utilisent des réponses simulées, sans accès réseau.

Depuis 0.9.0, le succès affiche les nouveautés et ouvre un historique natif. Voir [sources, Markdown, médias et migration des hôtes](release-notes.md).
