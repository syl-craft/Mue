# Changelog

## [1.36.0] — 2026-12-23

### Nouveautés

- **Créer une tuile en une saisie.** Un clic sur une cellule libre ouvre la fenêtre « Nouvelle tuile » : collez un chemin, un programme ou une adresse, DockPad reconnaît le type, propose le nom et l'icône, et montre l'aperçu de la tuile. « Personnaliser » règle le nom, les couleurs et l'icône ; « Avancé » ouvre l'éditeur complet. Les erreurs s'affichent sous le champ, et une adresse sans protocole passe en HTTPS.
- **Raccourcis et Favoris côte à côte.** Les deux modes sont visibles dans la barre d'outils, en bascule : un clic choisit le mode, la recherche indique celui qu'elle filtre, et chaque grille garde sa page.
- **Déposer dans une cellule libre.** Au survol, une cellule libre affiche « Cliquer ou déposer ». Un dossier, un fichier, un raccourci Internet ou un lien déposé dessus crée la tuile à cet endroit.
- **Découvrir DockPad.** Un panneau à droite de la grille liste les gestes utiles (raccourci global, dépôt, overlay clavier, pages, Usage IA, MCP…) et les coche à mesure que vous les faites ; « Montrer » désigne la zone concernée. Il se replie en pastille, se masque, et se rouvre depuis le menu ☰.
## [1.35.3] — 2026-12-23

### Corrections

- **Les mises à jour s'installent à nouveau.** Depuis la 1.35.0, l'installation revenait en arrière sans rien dire : les programmes lancés depuis DockPad (terminaux, DockPad Terminal Control…) gardaient son dossier d'installation ouvert. DockPad et tout ce qu'il lance travaillent maintenant hors de ce dossier. Pour passer à cette version, fermez une dernière fois les programmes lancés par l'ancienne.
- **La mise à jour montre ce qui la bloque.** Une fenêtre animée regroupe les programmes à fermer, suit leur fermeture une à une, ferme de nouveau ceux qui se relancent (relais MCP des sessions IA), puis déroule les étapes de l'installation. Si elle échoue quand même, DockPad explique au redémarrage ce qui l'a empêchée et propose de fermer le programme fautif puis de réessayer.

## [1.35.2] — 2026-12-22

### Corrections

- **Lancer depuis la recherche marche à tous les coups.** Après une recherche, Entrée, le clic ou le double-clic sur un résultat ne lançaient parfois rien : le clic fermait la liste avant le lancement, et Entrée était ignorée quand la liste était fermée ou qu'aucune ligne n'était sélectionnée. Entrée lance maintenant le résultat sélectionné, ou le premier, et un clic lance la ligne touchée.
- **Un bandeau confirme chaque lancement.** « Lancement de {nom}… » s'affiche en haut de la grille pendant le démarrage ; en cas d'échec, il passe en rouge avec la raison. Un second lancement est ignoré tant que le premier n'a pas rendu la main.
- **Le bouton Parcourir est visible.** Dans les fenêtres de création de tuile et d'entrée du menu contextuel, le bouton « … » se réduisait à un point sans bord : il est maintenant encadré, lisible et porte l'infobulle « Parcourir… ».

## [1.35.1] — 2026-12-21

### Corrections

- **Les serveurs MCP de DockPad s'arrêtent avec la session Claude qui les a lancés.** Quand Claude Code se fermait sans refermer proprement la connexion, son serveur `DockPad.exe --mcp` restait en mémoire, environ 20 Mo chacun : des dizaines pouvaient s'accumuler au fil des jours. Chaque serveur surveille maintenant le programme qui l'a lancé et s'arrête à sa disparition.

## [1.35.0] — 2026-11-13

### Nouveautés

- **Barre Usage IA : carte de détail au survol des jauges.** Dans les quatre styles de la barre de droite et dans le bandeau du bas, survoler une jauge de quota ouvre une carte à la place de l'infobulle texte : l'IA et la fenêtre (session ou semaine), le pourcentage consommé en grand et le restant, l'heure de remise à zéro et le temps qu'il reste avant (« dans 38 min »), l'autre fenêtre de la même IA, et la mention d'un relevé ancien ou d'une alerte. La carte reste ouverte quand la souris passe dessus : son lien **Ouvrir la page de consommation ↗** mène à la page de l'IA, sans changer l'IA mise en avant. Au clavier, Tab atteint le lien et Échap ferme la carte. Le processeur et la mémoire gardent leur infobulle.

### Corrections

- **DockPad ne consomme plus de processeur en continu.** Chaque minute, la barre Usage IA relisait en entier les journaux de Claude Code et de Codex depuis le début du mois, plusieurs Go sur un poste très utilisé : jusqu'à un cœur et demi occupé en permanence, et des menus qui se figeaient par moments. DockPad ne lit plus que ce qui a été ajouté depuis la minute précédente ; les totaux affichés sont les mêmes.
- **Le menu clic droit d'une tuile dossier s'ouvre sans attendre.** Ses entrées et leurs icônes sont préparées à l'avance, et suivent toujours les changements faits dans le gestionnaire de menu contextuel.
- **Dans le bandeau du bas, une jauge dont le relevé est ancien passe en gris**, comme dans la barre de droite.

