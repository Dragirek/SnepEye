# Historique des versions

Les versions les plus récentes sont en haut. Le mode d'emploi et la description actuelle des fonctions sont dans `README.md` et `unity/README_UNITY.md`.

## v112 : taille de départ d'un nouvel écran
- Un nouvel écran (ajout, « remettre à la taille de départ ») est de nouveau large de 1,6 m, la taille de tes écrans réduits par la v111. La v111 les avait mis à 0,48 m (30 % de 1,6 m) alors que la réduction à 30 % ne devait s'appliquer qu'aux écrans déjà enregistrés. Un écran ajouté en v111 reste à 0,48 m : agrandis-le (coin du bas) ou retire-le et ajoute-le de nouveau.
- Non compilé ni testé dans Unity.

## v111 : écrans plus petits, ajout d'écran dans le panneau, mélange entièrement animé
- **Écrans du PC** : largeur de départ de 1,6 m à 0,48 m (70 % plus petit), pour les nouveaux écrans et pour « remettre à la taille de départ ». Les écrans déjà enregistrés sont réduits à 30 % de leur largeur UNE fois, au premier lancement (réglage `snepeye_screens_shrink110`).
- **Ajouter un écran** : le bouton du panneau de paramètres d'un écran change de PAGE dans ce même panneau (choix du moniteur, puis éventuellement d'une fenêtre d'application, avec Retour / Annuler) au lieu d'ouvrir un menu flottant qui pouvait se cacher derrière l'écran. Appelé depuis la page des réglages du casque, le panneau s'ouvre sur cette page, posé devant toi et plus près que les écrans.
- **Rubik, mélange** : plus aucun tour sans animation. Durée de 5 s au minimum, plus pour un grand puzzle (0,12 s par tour en moyenne : environ 36 s pour 300 tours à 100x100x100).
- Non compilé ni testé dans Unity.

## v110 : mélange en 5 secondes et complet
- **Mélanger** dure 5 s quelle que soit la taille du puzzle (durées en cloche normalisées). Grands cubes (8 et plus) : chaque couche de chaque axe est tournée une fois dans un ordre au hasard (avant : 70 tours au plus, donc des faces encore grossières à 100x100x100). Au plus 40 tours sont animés ; les autres sont joués sans animation entre deux tours animés.
- Non compilé ni testé dans Unity.

## v109 : Rubik sans fantôme noir, surlignage, chrono
- **Fantôme noir** : le corps noir du puzzle restait en entier pendant qu'une couche tournait. Il est maintenant coupé avec la couche (cube : trois pavés ; Pyraminx, Megaminx, Skewb : coupe par le plan de la couche).
- **Hauteur** : le puzzle est posé selon sa taille (plus bas qu'en v108 pour les puzzles à facettes) et le cube est un peu plus petit (14 cm). « Résolu ! » se pose au-dessus du puzzle au lieu de le traverser.
- **Visée** : liseré clair autour de l'autocollant visé (cube et puzzles à facettes, dans le joint noir) ; tolérance de 6 mm sur les puzzles à facettes.
- **Chrono** : temps restant estimé et temps écoulé pendant la résolution ; la liste des mouvements disparaît de la fenêtre.
- **Mélange** : durée des tours en cloche (lent au début et à la fin, rapide au milieu) ; la résolution garde sa cadence constante.
- Non compilé ni testé dans Unity ; la coupe du corps a été vérifiée hors Unity (surfaces fermées sur 200 coupes aléatoires d'un dodécaèdre).

## v108 : Pyraminx, Megaminx, Skewb ; Rubik sans pavés ; infobulle du dock
- **Rubik** : le jeu propose *Cube* (2 à 100), *Pyraminx*, *Megaminx* et *Skewb* (nouveaux `SnepEyeTwisty.cs` et `SnepEyeTwisty3D.cs`). Les pavés (domino, tour, plaque…) et le curseur d'épaisseur de tranche sont retirés. Les puzzles à facettes sont des emplacements fixes dont les couleurs sont permutées par chaque mouvement (permutation calculée une fois depuis la géométrie : aucune dérive) ; pas de solveur pour eux, la résolution rejoue l'historique à l'envers.
- **La fenêtre ne touche plus le cube** : le puzzle est monté à 16 cm au-dessus de la table (avant 10 cm : un coin du cube qui tourne descendait jusque dans la fenêtre, depuis que l'écart fenêtre/jeu avait été divisé par deux).
- **Barre des apps** : l'infobulle ne montre plus que le NOM de l'application (plus la longue description) et sa largeur suit le texte réellement affiché.
- Non vérifié : rien n'est compilé (Unity ni Windows). Vérifié hors Unity : accolades, et un portage Python de la géométrie des trois puzzles (36, 30 et 132 autocollants ; 8, 8 et 12 mouvements ; 26 autocollants par couche du Megaminx ; chaque mouvement est une vraie permutation ; l'historique inverse remet à zéro).
- **« Cube noir sous le Rubik »** : cause non trouvée par lecture du code ; voir le message de livraison.

## v107 : clavier plus petit, jeux debout, Rubik de 2 à 100, suivi qui ne se fige plus
- **Clavier 40 % plus petit de base** (réglage renommé `keyboardSize`, 0,6 par défaut : l'ancien réglage enregistré est ignoré une fois ; *Taille du clavier* descend maintenant jusqu'à 25 %).
- **Puissance 4 et Morpion debout** (comme un vrai puissance 4 : plateau vertical face à toi, les jetons tombent le long de la grille). Les autres jeux restent à plat.
- **Écart fenêtre ↔ jeu divisé par deux** (2 cm au lieu de 4).
- **Suivi : la pose ne se fige plus quand le suivi visuel est perdu** (`src/tracker.h`, `Coast`). Avant, à la perte (peu de points, mouvement rapide, image uniforme), la rotation et la position de la vision restaient sur la dernière valeur « bonne » alors que le gyro continuait de s'ajouter depuis l'image courante : la rotation retombait sur une orientation périmée et la position restait clouée, donc en te déplaçant les menus semblaient te suivre et le monde glissait. Maintenant la rotation continue sur l'IMU et la position glisse sur la dernière vitesse, qui s'éteint en ~0,3 s. **Non vérifié** (rien n'est compilé ni essayé avec le casque) : si le suivi reste étrange, les lignes `[suivi] diagnostic` de la console de `SnepEyeTracker.exe` disent pourquoi il est perdu.
- **Sol « estimé → détecté » plus rapide** : estimation toutes les 0,2 s tant que le sol n'est pas trouvé (0,5 s ensuite), seuils d'accumulation abaissés, validité après 2 estimations au lieu de 5 (≈ 0,4 s au lieu de 2,5 s une fois le sol vu), médiane sur 12 mesures au lieu de 25. Le sol doit quand même être vu par la caméra (baisse la tête une fois).
- **Étalonnage des yeux** : les consignes ne demandent plus de garder la tête immobile (la cible est collée au casque : seule compte la position du casque sur le visage).
- **Unity : aperçu yeux / bouche à l'endroit** (l'image partagée a ses lignes de haut en bas, Unity les lit de bas en haut : il manquait un retournement vertical).
- **Rubik** : puzzle générique de 2x2x2 à 100x100x100 et en pavé, rotation lente activée de base (désactivable), épaisseur de tranche réglable, solveur de Kociemba pour le 3x3x3 et retour arrière pour les autres tailles (nouveau `SnepEyePuzzle.cs`, `SnepEyeRubik3D.cs` et `SnepEyeRubikApp.cs` réécrits). Pas de puzzles non cuboïdes.
- Non vérifié : rien n'est compilé (Unity ni Windows). Vérifié hors Unity : l'équilibre des accolades, `tests/floor_test.cpp` (sol), et un portage Python de la logique du puzzle (mouvements, retour arrière, pont vers le solveur, tranches du milieu).

## v106 : rangement, noms plus clairs
- **Unity : `Assets/SnepEye` rangé par sujet** (Core, Tracking, Devices, Ui, Screens, Apps, Weather, Games, Shaders ; `Editor/` et `Resources/` inchangés). Aucun script n'a changé de contenu à cause de ça : Unity compile tous les dossiers pareil.
- **« probe » / « sonde » → « tracker »** : `SnepEyeProbePaths` devient `SnepEyeTrackerPaths`, les messages de la console Unity commencent par `[tracker]` (avant `[probe]`), « la sonde » devient `SnepEyeTracker` dans les textes, `EnsureProbe/StartProbe…` deviennent `EnsureTracker/StartTracker…`. Champs du composant Launcher : `restartRunningTracker`, `hideTrackerWindows`. « Sonde IMU » (le capteur) reste inchangé.
- **Noms de fichiers plus clairs** : `SnepEyeEyeTracker` → `SnepEyeEyeTracking`, `SnepEyeMouthTracker` → `SnepEyeMouthTracking` (plus de confusion avec `SnepEyeTracker.exe`) ; `SnepEyeGameApps/GameApps2` → `SnepEyeGamesClassic` / `SnepEyeGamesConnect4Mines` ; `SnepEyeGameLogic/GameLogic2` → `SnepEyeEnginesClassic` / `SnepEyeEnginesConnect4Mines` ; `src/main.cpp` → `src/tracker_main.cpp`.
- Non vérifié : rien n'est compilé (Unity ni Windows) ; renommage fait par script puis relu par recherche des restes.

## v105 : ménage
- `README.md` : titre corrigé (« SnepEye / SnepEye » après le renommage).
- **Workflow** : la compilation ne démarre que si `src/`, `CMakeLists.txt`, `vcpkg.json`, `calibration/` ou le workflow changent (le README l'annonçait déjà mais le workflow ne le faisait pas : chaque envoi de fichiers Unity ou de docs lançait 40 à 55 minutes de compilation pour rien).
- Ajout d'un `.gitignore` (dossiers de build, caches vcpkg, fichiers générés par Unity).

## v104 : tout s'appelle SnepEye, défilement corrigé, build plus rapide
- **Renommage complet en SnepEye** (plus aucun `ar6dof` / `AR6DoF` dans le dépôt, sauf deux valeurs internes gardées pour relire les anciens fichiers de calibration, l'ancien nom Bluetooth de la télécommande et le petit code qui renomme les anciens fichiers) :

  | Avant | Maintenant |
  |---|---|
  | `ar6dof_app` / `SnepEye.exe` | `SnepEye.exe` (inchangé : c'est le seul programme à ouvrir) |
  | `ar6dof_probe.exe` | `SnepEyeTracker.exe` |
  | `ar6dof_audio.exe` | `SnepEyeAudio.exe` |
  | `ar6dof_screen.dll` | `SnepEyeScreen.dll` (rangée dans `Unity-plugin/` du paquet) |
  | artefact `ar6dof-probe-win64` | artefact **`SnepEye`** (dossier unique : exe, DLL, `calibration/`, `Unity-plugin/`) |
  | `unity/Assets/AR6DoF/` (`Ar6dof*.cs`) | `unity/Assets/SnepEye/` (`SnepEye*.cs`), classes et menus `SnepEye…` |
  | `ar6dof_config.txt`, `ar6dof_eye*.txt`, `ar6dof_mouth*.txt`, `ar6dof_face_model.txt`, `ar6dof_calib.yml`, `ar6dof_audio.json`, `ar6dof_devices.json` | mêmes noms en `snepeye_…` : **renommés tout seuls au premier lancement** (rien à refaire) |
  | dossiers `%APPDATA%\AR6DoF`, `Documents\AR6DoF`, `Images\AR6DoF` | `…\SnepEye` : déplacés tout seuls |
  | `firmware/ar6dof_remote` (Bluetooth `AR6DoF-Remote`) | `firmware/snepeye_remote` (`SnepEye-Remote`) ; le programme accepte les deux noms, pas besoin de reflasher |
  | `src/app/ar6dof_app.cpp`, `src/audio/ar6dof_audio.cpp`, `src/screen/ar6dof_screen.cpp` | `snepeye_app.cpp`, `snepeye_audio.cpp`, `snepeye_screen.cpp` |

  Dans Unity : dossier `SnepEye` (programmes) à côté de `Assets`, scripts dans `Assets/SnepEye`. Les clés enregistrées par Unity (PlayerPrefs) changent de nom : les petits réglages Unity (cases yeux/bouche, volume des jeux…) repartent aux valeurs par défaut.
- **SnepEye Config** : titres de cartes qui suivent le défilement, boutons et textes qui ne passent plus devant le titre ni la barre du bas (clip entre fenêtres), clics qui ne traversent plus les bandeaux, glissière affichée seulement si la page dépasse vraiment (les listes déroulantes comptaient leur liste ouverte), page Face tracking : textes de la zone d'aperçu sur deux lignes, plus rognés.
- **Build GitHub** : paquets OpenCV compilés en Release seulement (triplet `x64-windows-release`, environ moitié moins de temps quand le cache est vide), cache sauvegardé même si la compilation échoue, dossier `vcpkg_installed` mis en cache, compilation des 4 cibles en parallèle.
- Non vérifié : rien n'est compilé (Unity ni Windows) ; le renommage est mécanique (script) et relu par recherche des restes.

## v103 : correctif de compilation
- `ar6dof_probe` ne compilait pas en v102 : `far` est une macro de `windows.h` (variable renommée dans `src/calib_session.h`). L'exe SnepEye et ar6dof_audio compilaient déjà.

## v102 : défilement dans l'exe, calibration à la RTAB-Map, Rubik's Cube à la main, bouton de taille
- **SnepEye Config** : chaque page **défile** (molette, glissière à droite) quand elle est plus longue que la fenêtre ; le titre et la barre « Enregistrer » restent fixes. La molette sur une liste fermée fait défiler la page au lieu de changer la caméra.
- **Étalonnage des yeux / de la bouche : retirés de l'exe** (le menu n'est pas visible dans le casque) ; ils se font uniquement dans Unity (Appareils). La page Visage garde l'aperçu des 3 flux.
- **Casque inutilisable (bouche sur l'écran VR)** : la sortie « bouche » visait l'écran Unity n° 1 ; avec seulement le PC et le casque, c'est l'écran du casque. Elle ne s'active plus quand il n'y a que 2 écrans ou que l'écran a la taille de l'écran du casque (réglage enregistré ignoré automatiquement).
- **Calibration de la caméra (exe)** : capture continue comme RTAB-Map : plus d'attente immobile, jusqu'à 120 vues enregistrées toutes seules (une vue est gardée si elle diffère des précédentes), 4 jauges de couverture (X, Y, taille, inclinaison), un seul message stable, bouton « Calibrer (prêt) » quand tout est couvert. Le calcul utilise les 60 vues les plus variées. Plus de « pose à imiter » ni de conseils qui clignotent.
- **Rubik's Cube** : on le tourne **à la main** (glisser sur une face = tourner sa couche, glisser à côté ou sur une couche du milieu = faire pivoter le cube, calage au quart de tour). Plus de boutons U D L R F B, plus de patron 2D, plus de plateau.
- **Taille** : l'écran et le clavier ont maintenant leur bouton « taille d'origine » en plus de la poignée et de la roue.
- Non vérifié : rien n'est compilé (Unity ni Windows) ; C# relu à la main ; la logique pure de couverture/sélection des vues a été testée avec un faux OpenCV ; le calcul de glissement du Rubik a été vérifié par un script (1619 cas, bon sens).

## v101 : visage appris dans Unity, visée par les yeux, Rubik's Cube
- **Bouche / visage (Unity > Appareils > Bouche)** : la page propose maintenant le même **apprentissage du visage** que SnepEye Config (≈ 50 consignes, 2 min 40) : Apprendre / Annuler / Refaire visage neutre / Effacer, avec la consigne en cours. Le résultat est un **rig continu** (45 formes + 9 valeurs) et non plus quelques réglages fixes : une carte « Rig du visage en direct » montre les 12 valeurs les plus actives. L'ancien étalonnage (neutre / ouverte / large / étroite) n'est plus affiché quand l'apprentissage est disponible. Nouveau composant **`Ar6dofFaceRig`** : à poser sur un avatar, il pilote ses blendshapes (noms normalisés) depuis ce rig. La sonde envoie `FSTATUS`, `FACE_PROMPT`, `FSESSION_DONE` (et `cancel` à l'annulation).
- **Visée par les yeux** (Appareils > Télécommande > « Visée par les yeux ») : si les yeux sont étalonnés, le regard remplace le rayon de la manette ; **pastille verte uniquement sur les menus et objets Unity** (jamais sur le passthrough), clic par fixation réglable (0 = désactivé, les boutons de la manette cliquent toujours).
- **Étalonnage des yeux** : les menus et réglages sont masqués pendant la calibration (rétablis ensuite), le fond est quasi transparent.
- **Image** : option « Rendu en miroir » (axe horizontal) ; avec « Rendu à l'envers » = rotation de 180° pour des écrans montés à l'envers (les deux yeux s'échangent tout seuls).
- **Taille** : le bouton réglages (engrenage) existe sur toutes les fenêtres et propose − / 100 % / + ; sur le clavier, « Taille − / Taille + » dans la rangée des réglages.
- **Nouvelle application : Rubik's Cube** (Hub > Jeux) : cube 3D sur la table, mélange, tours de face à la main (U D L R F B et inverses), **résolution automatique** (algorithme à deux phases de Kociemba, ≈ 20-26 mouvements, calculée dans un autre fil), jouée en direct avec **Pause (même en plein tour) / Reprendre / Stop**, vitesse réglable, compteurs de mouvements (toi / mélange / solveur), liste de la solution avec le coup en cours surligné, patron à plat. Fichiers : `Ar6dofRubikCore.cs`, `Ar6dofRubik3D.cs`, `Ar6dofRubikApp.cs`.
- **Ménage** : l'ancien historique v60-v61 des docs (doublon du CHANGELOG) est supprimé.
- Non vérifié : rien n'est compilé (Unity ni Windows) ; le solveur a été testé en C++/Python sur 900 mélanges, la version C# est une transcription relue à la main.

## v100 : échelle dans SnepEye, Bluetooth automatique, SnepEye.exe
- **Page Suivi de SnepEye Config : « Échelle et distance »**. La distance parcourue depuis le départ (3D et « à plat ») s'affiche en direct ; « Départ ici » remet l'origine ; tu avances de 50 ou 100 cm mesurés au mètre, tu tapes la distance réelle et « Corriger l'échelle » règle la base entre les deux caméras (les déplacements lui sont proportionnels) puis relance le suivi. Un « ? » ouvre un tutoriel illustré. La sonde écrit `track_status.json` (distance, base utilisée) 5 fois par seconde pendant le suivi.
- **Bluetooth** : si le Bluetooth de Windows est coupé, la sonde l'allume avant de chercher la télécommande et la passerelle des appareils (message dans le journal si Windows refuse). `src/ble_radio.h`.
- **`ar6dof_app.exe` devient `SnepEye.exe`** (sortie CMake ; les textes, docs et messages Unity suivent).
- **Calibration de référence** (`calibration/`) remplacée par la calibration refaite dans l'application (base 59,6 mm, modèle plumb_bob).

## v62 : calibration guidée de la caméra, dos des menus, échelle
- **Calibration guidée, dans `ar6dof_app.exe`** (page **Calibration**, plus rien dans Unity) : remplace RTAB-Map pour calibrer la caméra stéréo. Tu choisis ta grille (nombre de carreaux), tu **mesures la largeur de toute la grille** et l'application divise par le nombre de carreaux pour obtenir la taille exacte d'un carreau (c'est elle qui donne l'échelle en mm). Ensuite : **barre de progression**, aperçu de la caméra avec les coins détectés, mire « fantôme » à reproduire, **conseil illustré** pour chaque pose (16 poses : centre près / loin, quatre coins, quatre bords, tourné à gauche / à droite, penché haut / bas, très près, en diagonale), liste des poses cochées. Une vue n'est prise que si la mire est immobile, nette, entière dans les deux caméras et différente des précédentes. La page lance le suivi si besoin (la calibration se fait dans `ar6dof_probe`, qui suspend le suivi de position pendant la capture) et annule toute seule si tu quittes la page.
- **Calcul** (dans `ar6dof_probe`, `src/calib_session.h`) : choix du modèle de distorsion par **validation croisée** (vues mises de côté) avec préférence au modèle le plus simple et rejet des modèles dont la distorsion n'est pas inversible ; retrait des vues aberrantes ; calibrage des deux caméras puis stéréo, contrôle de rectification ; **note sur 100** (erreur de reprojection, alignement épipolaire, couverture de l'image, nombre de vues, fiabilité de l'inversion) et avertissements en clair. Durée : de 10 à 60 s environ. Format enregistré : `ar6dof_calib.yml` (modèle, intrinsèques, R, T, taille d'image **par œil**, cadence, taille du carreau, qualité) ; l'ancien fichier est gardé en `ar6dof_calib.prev.yml`. Les calibrations RTAB-Map existantes restent lues, et le bouton *Importer la calibration RTAB-Map* les convertit dans ce format.
- **Vérification à la règle** : tu tiens la mire de face, tu mesures la distance verre de l'objectif - mire, le système compare à sa propre estimation et propose *Corriger l'echelle* (T est multiplié par le rapport ; les intrinsèques ne dépendent pas de la taille des carreaux).
- **Calibration indépendante du mode caméra** : la calibration (faite dans un mode, par exemple 1600x1200 à 30 i/s) sert dans **tous** les modes (résolution, cadence). À chaque démarrage `ar6dof_probe` la ré-exprime pour le mode utilisé (`ResolveCalib` dans `src/calib.h` : focales et centre optique mis à l'échelle de l'image, distorsion et position des caméras inchangées) et réécrit `camera_model.json` pour ce mode (Unity le relit tout seul quand il change). Un mode peut **recadrer** le capteur au lieu de le réduire (fréquent en 120 i/s) : la focale réelle en pixels est alors un multiple de celle qu'on déduit de la taille. Ce **zoom du mode** est **appris automatiquement** en comparant la rotation vue par la caméra à celle du gyro de l'IMU (`DelayEstimator::EstimateZoom`) : il faut tourner la tête (≥ 50° cumulés) avec le suivi lancé, une fois par mode ; il est gardé dans `mode_zoom.yml` (lié à la calibration, oublié si tu recalibres). La page Calibration montre le zoom, sa provenance et permet de le saisir à la main, de figer l'apprentissage ou de l'oublier. Unity (Appareils > Image) affiche le mode et le zoom au lieu d'une alerte.
- **Dos des menus** : un menu ou un écran vu de derrière est maintenant invisible (et non cliquable) au lieu d'apparaître à l'envers (`Ar6dofBackFace.cs`, découpe dans `Ar6dofScreen.shader`).
- **Menus qui « reculent »** : l'audit du code n'a pas trouvé de bug de calcul ; l'hypothèse la plus probable est une **échelle fausse de la base stéréo** (mode caméra 120 i/s recadré au lieu d'être réduit, ou taille de carreau fausse à la calibration RTAB-Map). Le zoom du mode appris avec le gyro + la vérification à la règle de la page Calibration servent à le confirmer ou l'écarter : si l'échelle est juste après calibration, *Échelle des déplacements* peut revenir à 100 %. Non prouvé tant que tu n'as pas testé.
- **Test** : `tests/calib_session_test.cpp` calcule des calibrations sur une caméra stéréo simulée (grande focale, grand angle, rotation entre caméras, bruit) et vérifie focale, base et échelle ; il demande OpenCV (`g++ -std=c++17 -I src -I <opencv>/include/opencv4 tests/calib_session_test.cpp -lopencv_calib3d -lopencv_features2d -lopencv_imgproc -lopencv_flann -lopencv_core -lz -lpthread -ldl`) et n'est donc pas dans la boucle `tests/*_test.cpp` ci-dessous.
- **Tests de la page** : `tests/calib_mode_test.cpp` (calibration ré-exprimée pour un autre mode, apprentissage du zoom sur des mouvements simulés) et `tests/calib_view_test.cpp` (lecture des fichiers d'état du vrai moteur, projection des mires, aperçu ; lui passer le JSON produit par `AR6_DUMP_STATUS=/tmp/s.json calib_session_test`). La fenêtre Windows elle-même n'a été vérifiée que par compilation de contrôle avec de faux en-têtes Windows, pas exécutée.

## v61 : sol, gravité, menus ancrés, météo, lune, lissage des bords
- **Sol** : la sonde accumule maintenant les points 3D vus vers le bas dans un histogramme (`FloorMap`, `src/floor.h`, testé dans `tests/floor_test.cpp`) au lieu d'exiger assez de points sur une seule image ; le sol est le plus bas plan stable, il suffit de regarder le sol une fois. Sans détection, Unity suppose le sol à la *hauteur de tes yeux* (réglage debout / assis, Appareils > Tête). *Sol ici* place le sol à cette hauteur sous ta tête ; *Verrouiller le sol* fige maintenant y = 0 **dans Unity** (avant, seul le calcul de la sonde était figé, donc rien ne se voyait).
- **Casque penché au démarrage** : le suivi attend l'IMU (3 s au plus) avant d'aligner le monde sur la gravité, puis corrige doucement l'alignement en continu (`GravityRefine`, `src/fusion.h`, `tests/fusion_test.cpp`).
- **Remettre le cap à zéro** remet aussi le cap du monde dans Unity : les menus sont replacés devant toi.
- **Suivi actif** (réglage global, aussi le bouton de la barre rapide) : oui = tous les menus et le clavier te suivent quand tu te déplaces (`Ar6dofMenuFollow.cs`) ; non = ils restent ancrés dans la pièce.
- **Météo** : cadre de 380 px par défaut, île plus basse, nuages très hauts (niveau *Moyen* par défaut), cadre bleu aux coins arrondis (le découpage suit le rayon du cadre), liseré des objets plus fin, teinté et lissé (plus de bordure noire pixelisée), **phases de la Lune** respectées (lune éclairée selon le jour du cycle, invisible à la nouvelle lune).
- **Lissage des bords** (Interface > Performances) : MSAA matériel *Aucun / x2 / x4 / x8*, **net** (pas de FXAA, aucun flou), appliqué tout de suite ; x4 par défaut. Seules les textures des yeux sont lissées ; le coût dépend du GPU, mets *Aucun* si les images par seconde baissent.
- Non réglé : si les menus « reculent » quand tu t'approches, la cause n'est pas identifiée (échelle de la base stéréo ou retard) ; *Échelle des déplacements* / *Mesurer l'échelle* restent la correction.

## v60 : accumulation d'images, scanner, DJ, visuels, météo
- **Accumulation d'images** (`Ar6dofStack.cs`, essai chiffré dans `tests/stack_ref.py`) : pour le scanner et, au choix, pour l'appareil photo (*Qualité : 8 images accumulées* ou *grille x2*), on prend 8 images de la caméra, on les **aligne** (décalage cherché sur l'image réduite au quart, puis sur l'image entière avec une précision sous le pixel), on **écarte** celles qui ont bougé ou sont floues, puis chaque pixel est rangé à sa vraie place sur une grille deux fois plus fine. Calcul dans un autre fil (1 à 3 s). Effet réel : **beaucoup moins de bruit** (essai : 3,0 → 0,9), surtout dans une pièce sombre ; **un peu** plus de détail si la tête bouge de fractions de pixel entre les images. Limites : alignement par translation seulement (si la tête bouge beaucoup, les images écartées ne servent pas) ; aucun détail absent des images n'est inventé.
- **Scanner** : images accumulées en niveaux de gris, contraste étiré et image sombre relevée avant la lecture ; erreur « #< CLIXML » corrigée (le bruit de PowerShell n'est plus pris pour une erreur) ; « Voir le texte lu » indique les images gardées, la taille lue et la langue de l'OCR. Corrige aussi l'erreur Unity 6 « output Render Texture must have a depth buffer » (photo et aperçu).
- **Notifications** : un clic ferme la notification et ouvre l'application ; la musique repart après « suivant ».
- **DJ** : bouton *Ajouter des musiques* sur les platines (puis la bibliothèque s'ouvre pour charger). **Fenêtre visuelle dans les 4 onglets** du mixeur. 3 visuels de plus : *Maillage ondulant*, *Filaments*, *Barres et vagues* (originaux, inspirés du Lecteur Windows Media).
- **Météo** : cadre de 400 px par défaut, île plus basse sans réduire la scène, nuages plus hauts (formes longues et hautes retirées), réglage *Hauteur des nuages et effets*, relief 3D coupé aux bords du cadre (shaders), infos plus compactes (cases à 3 par ligne).
