[← Retour à l'index](../index.md)

# Eye tracking (yeux, clignements)

Deux caméras d'oeil infrarouges (ex. GC0308 320x240 @ 120 fps, avec LED IR) -> position de la pupille et du reflet IR -> angle du regard de chaque oeil
(yaw / pitch par rapport à la tête), clignements, ouverture des paupières -> Unity, pour des animations de fursuit liées aux yeux.
- **Désactivé par défaut** : `ar6dof_probe` pose la question *Eye tracking* ; répondre 0 = rien n'est créé (ni caméra, ni thread, ni socket).
  Côté Unity, tant que l'onglet *Yeux* (réglages en VR) n'est pas activé, aucun port n'est ouvert non plus.
- Réponses 1 : numéros des caméras gauche / droite (ceux de la liste affichée au démarrage), cadence de traitement (60 = très léger, 120 = maximum).
  Un fichier `ar6dof_eye.txt` (créé à côté de l'exe) règle la détection et le lissage ; `ar6dof_eye_cal.txt` garde l'étalonnage.
  Le mode demandé aux caméras d'œil est `cam_width` / `cam_height` / `cam_fps` (par défaut 320×240 à 120 i/s, MJPG). Si la caméra ne donne pas d'image dans ce mode (une GC0308 courante fait 640×480 YUY2 à 30 i/s), le programme essaie d'autres modes (format par défaut, YUY2, 640×480, rien d'imposé) et **écrit chaque essai dans le Journal**, puis le mode finalement obtenu (`[yeux] camera gauche : mode obtenu …`). Les mêmes clés existent dans `ar6dof_mouth.txt` pour la bouche. Si le fichier existe déjà, ajoutez simplement les lignes (`cam_width=640`, `cam_height=480`, `cam_fps=0`).
- Algorithme maison : pupille sombre sous éclairage IR (seuil adaptatif, morphologie, ellipse), reflet IR (glint) pour compenser le glissement du casque,
  carte polynomiale pupille -> angle apprise sur 9 points, lissage One Euro, détection des clignements. Une pupille suivie coûte ~0,3 ms par image.
- **Clignements et ouverture des paupières** : toujours calculés avec le regard (paquet UDP 9883 : un drapeau de clignement par oeil + une ouverture de 0 = fermé à 1 = grand ouvert). Ce n'est pas une mesure de la paupière : l'ouverture se déduit de la taille de la pupille par rapport à sa plus grande taille récente, et la pupille perdue plus de 2 images de suite compte comme un clignement. Le calcul ne coûte que quelques opérations par image (la pupille est de toute façon déjà détectée), donc il n'a pas d'interrupteur à part : le vrai coût est celui de l'eye tracking, qui reste désactivé par défaut. Dans Unity : `Ar6dofEyeTracker.Instance.Gaze` (`blinkL`, `blinkR`, `openL`, `openR`) ; l'onglet *Yeux* des réglages affiche le clignement et le % d'ouverture de chaque oeil.
- `tests/eye_math_test.cpp` (maths, g++) et `tests/eye_pupil_ref.py` (détecteur de référence sur images synthétiques, Python + OpenCV).
- Ports UDP locaux : 9883 regard (44 octets), 9884 commandes, 9885 évènements. Voir `src/eye_math.h`.

## Affinage de la pupille (v82–v86)
Après la détection (seuil adaptatif, contour le plus « rond »), `eye_pupil.h` affine le centre : 32 rayons partent du centre, sur chacun on cherche au 1/10 de pixel où la luminosité passe à mi-chemin entre l'intérieur de la pupille et l'iris, puis une ellipse est ajustée sur ces points (les rayons aberrants - cil, paupière - sont écartés). Si l'affinage n'est pas cohérent avec la détection de départ (contraste trop faible, ellipse trop différente), la détection de départ est gardée. Option `PupilConfig::refine` (vrai par défaut).
Mesuré sur des yeux simulés (`tests/eye_pupil_test.cpp`) : erreur du centre 0,090 px -> 0,020 px quand la pupille est entière. **Limite** : quand la paupière cache une partie de la pupille, l'erreur reste de l'ordre de 1,6 px (le centre réel est caché) ; cette situation n'est pas résolue.

