# Clips de démonstration de Mue

Moteur commun du skill `videos-demo` : `render.mjs`, `verify.mjs`, `motion-lib.mjs`, `shared/engine.js`,
`shared/kit.js` et `shared/kit.css` sont des copies, mises à jour par `Update-VideoDemo.ps1` du skill et jamais
modifiées ici. Réglages du projet : `motion.config.json`. Contrôle : `node verify.mjs`.

Chaque clip est une page HTML dont `render(t)` pose l'état exact de
l'instant t. `render.mjs` la capture image par image dans Chromium headless, puis ffmpeg produit le MP4
1080p 60 i/s et le GIF 960 px 20 i/s.

```
npm install
node render.mjs                                         # tout, clair et sombre, dans ../Mue-media/videos à côté du dépôt
node render.mjs --clip 02-blockers --theme dark
node render.mjs --clip 01-update-flow --stills 1.5,4    # images clés dans out/stills
node render.mjs --serve                                 # http://localhost:4174/clips/01-update-flow.html
```

| Fichier | Rôle |
|---|---|
| `shared/engine.js` | Timeline déterministe (copie de DockPad, barre de lecture ambre) |
| `shared/ui.js` | Appli hôte « Notebook », pastille, UpdatesDialog et UpdateBlockersDialog recopiés des XAML de Mue.Wpf 0.3.0 |
| `shared/mue.css` | Jetons `Brush.*` de Mue avec l'ambre du logo en accent |
| `clips/` | `01-update-flow`, `02-blockers`, `03-badge`, `04-confirmation` |

Les textes viennent de `Strings.resx` (0.3.0). Quand une fenêtre change dans Mue, mettre à jour `ui.js`
d'après le XAML, puis comparer une image clé à une capture de la vraie fenêtre.

Pour la refonte 0.8.0, les captures de contrôle viennent des tests natifs `InstallationWindowTests`, sous
`artifacts/redesign/`. Les anciens clips ci-dessus restent des démonstrations de la 0.3.0.
`node capture-installation-reference.mjs <Main.dc.html> <sortie>` rend les sept états de la nouvelle maquette
en clair et sombre, sans son `support.js` et sans accès réseau. Les images `*-client.png` omettent les 32 px
de barre de titre pour les comparer aux captures de zone cliente des deux adaptateurs.

Choix : la fenêtre des programmes à fermer fait 620 px de haut au lieu de 540, pour montrer trois groupes
sans défilement (la fenêtre est redimensionnable).
