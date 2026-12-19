using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>Une application proposée par Apps.</summary>
    public class SnepEyeAppEntry
    {
        public string id, title, desc, glyph;
        public bool game;     // vrai : affichee dans l'onglet Jeux du Hub
        public bool meme;     // vrai : affichee dans l'onglet Memes du Hub (ni Applications ni Jeux)
        public float yaw;
        public Func<SnepEyeDock, SnepEyeAppWindow> make;
    }

    /// <summary>
    /// Liste des applications. Pour en ajouter une : une classe qui dérive de SnepEyeAppWindow (voir SnepEyeVoiceApp pour un exemple court)
    /// et une ligne ici. Une application est dans la barre de tâches seulement tant qu'elle est ouverte ; fermée, elle ne consomme rien.
    /// </summary>
    public static class SnepEyeCatalog
    {
        public static readonly List<SnepEyeAppEntry> Entries = new List<SnepEyeAppEntry>
        {
            new SnepEyeAppEntry { id = "voice", title = "Changeur de voix", glyph = "mic", yaw = -35f,
                desc = "Voix modifiee (hauteur, robot, echo, filtres...) avec presets et vision du son.",
                make = d => new SnepEyeVoiceApp(d) },
            new SnepEyeAppEntry { id = "soundboard", title = "Soundboard", glyph = "pads", yaw = -71f,
                desc = "Des boutons pour lancer des sons et des effets sur les enceintes, sans couper les precedents. Grille, liste, flux ou cercle.",
                make = d => new SnepEyeSoundboardApp(d) },
            new SnepEyeAppEntry { id = "mixer", title = "Table de mixage", glyph = "mixer", yaw = -107f,
                desc = "Volumes, muets et niveaux de la voix, des sons et de la musique, spectre, et lecteur de musique avec liste de lecture.",
                make = d => new SnepEyeMixerApp(d) },
            new SnepEyeAppEntry { id = "camera", title = "Appareil photo", glyph = "camera", yaw = 71f,
                desc = "Apercu en direct de ce que tu vois, photo a la resolution de la camera (minuteur, avec ou sans les interfaces) et Scanner : QR code, texte, traduction. Les photos vont dans Images\\SnepEye\\Photos.",
                make = d => new SnepEyeCameraApp(d) },
            new SnepEyeAppEntry { id = "objects", title = "Objets 3D", glyph = "cube", yaw = 107f,
                desc = "Pose des modeles 3D (.obj), des stickers et des formes dans le monde. Deplacement au laser, reglages, suppression.",
                make = d => new SnepEyeObjectsApp(d) },
            new SnepEyeAppEntry { id = "weather", title = "Meteo", glyph = "weather", yaw = 143f,
                desc = "Meteo de ta position en 3D : soleil, nuages, pluie, neige, vent et previsions.",
                make = d => new SnepEyeWeatherApp(d) },
            new SnepEyeAppEntry { id = "mirror", title = "Miroir", glyph = "mirror", yaw = -179f,
                desc = "Une camera libre (derriere ta tete, sur la queue...) dans une fenetre : effet miroir, retournement, taille. Elle ne tourne que fenetre affichee.",
                make = d => new SnepEyeMirrorApp(d) },
            new SnepEyeAppEntry { id = "clock", title = "Horloge", glyph = "clock", yaw = 179f,
                desc = "Heure avec plein de cadrans, chronometre, minuteur et alarmes (a renommer, AM / PM). Les alarmes sonnent meme application fermee.",
                make = d => new SnepEyeClockApp(d) },
            new SnepEyeAppEntry { id = "calendar", title = "Calendrier", glyph = "calendar", yaw = 36f,
                desc = "Evenements avec rappel avant leur debut. Scanne une affiche, le programme d'une convention ou un QR code devant toi pour les creer. Le scan ne tourne que quand tu le lances.",
                make = d => new SnepEyeCalendarApp(d) },
            new SnepEyeAppEntry { id = "dvd", title = "DVD", glyph = "disc", yaw = 125f, meme = true,
                desc = "Un logo DVD qui rebondit sur un ecran statique pose dans le monde : plat, ultra-large, incurve, ancien ou portrait.",
                make = d => new SnepEyeMemesApp(d) },

            // ---- jeux (onglet Jeux du Hub)
            new SnepEyeAppEntry { id = "slots", title = "Machine a sous", glyph = "slots", yaw = -143f, game = true,
                desc = "Une machine a sous cartoon avec des jetons virtuels : aucun argent, juste pour le fun.",
                make = d => new SnepEyeSlotsApp(d) },
            new SnepEyeAppEntry { id = "dice", title = "Des", glyph = "dice", yaw = -17f, game = true,
                desc = "Lance de 1 a 6 des : pile ou face, d4, d6, d8, d10, d12, d20 ou d100.",
                make = d => new SnepEyeDiceApp(d) },
            new SnepEyeAppEntry { id = "tictactoe", title = "Morpion", glyph = "tictactoe", yaw = 17f, game = true,
                desc = "Morpion contre le PC : trois niveaux, du facile a l'imbattable.",
                make = d => new SnepEyeTicTacToeApp(d) },
            new SnepEyeAppEntry { id = "battleship", title = "Bataille navale", glyph = "ship", yaw = -53f, game = true,
                desc = "Bataille navale contre le PC : place ta flotte et coule la sienne.",
                make = d => new SnepEyeBattleshipApp(d) },
            new SnepEyeAppEntry { id = "chess", title = "Echecs", glyph = "chess", yaw = 53f, game = true,
                desc = "Echecs contre le PC : toutes les regles, trois niveaux, tu peux jouer les blancs ou les noirs.",
                make = d => new SnepEyeChessApp(d) },
            new SnepEyeAppEntry { id = "checkers", title = "Dames", glyph = "checkers", yaw = 89f, game = true,
                desc = "Jeu de dames contre le PC (8 x 8, prise obligatoire, regles francaises ou americaines) : trois niveaux.",
                make = d => new SnepEyeCheckersApp(d) },
            new SnepEyeAppEntry { id = "connect4", title = "Puissance 4", glyph = "connect4", yaw = -89f, game = true,
                desc = "Puissance 4 contre le PC : aligne quatre jetons avant lui, trois niveaux.",
                make = d => new SnepEyeConnect4App(d) },
            new SnepEyeAppEntry { id = "mines", title = "Demineur", glyph = "mines", yaw = -125f, game = true,
                desc = "Demineur : ouvre toutes les cases sans mine et pose des drapeaux sur les autres. Trois tailles.",
                make = d => new SnepEyeMinesApp(d) },
            new SnepEyeAppEntry { id = "rubik", title = "Rubik's Cube", glyph = "rubik", yaw = 161f, game = true,
                desc = "Rubik's Cube en 3D : tourne-le en glissant, melange-le, ou regarde le solveur le resoudre en direct (pause, vitesse, compteur de mouvements).",
                make = d => new SnepEyeRubikApp(d) },
            new SnepEyeAppEntry { id = "piano", title = "Piano", glyph = "piano", yaw = -161f, game = true,
                desc = "Piano de deux octaves : joue au laser, ecoute des morceaux ou apprends-les touche par touche.",
                make = d => new SnepEyePianoApp(d) },
        };

        public static SnepEyeAppEntry Find(string id)
        {
            foreach (var e in Entries) if (e.id == id) return e;
            return null;
        }
    }

    /// <summary>
    /// Hub : trois onglets, Applications, Jeux et Memes, avec l'icône et le nom de chacune comme dans la barre de tâches. Toucher une icône ouvre l'application
    /// (elle apparaît alors dans la barre) ; la toucher de nouveau la range. Placé juste à gauche de la roue des réglages.
    /// </summary>
    public class SnepEyeAppsApp : SnepEyeAppWindow
    {
        const int Cols = 4;
        const float TileH = 132f, TileGap = 10f;

        int tab;     // 0 Applications, 1 Jeux, 2 Memes

        public SnepEyeAppsApp(SnepEyeDock d) : base(d, "apps", "Hub", "apps", "Applications et jeux : touche-en un pour l'ouvrir ou le ranger", 720f) { }

        string deviceSig = "";

        string DeviceSignature()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var m in dock.DeviceMenus) sb.Append(m.DisplayName).Append('|');
            return sb.ToString();
        }

        // un appareil cree, renomme ou supprime : la liste se refait
        protected override void OnTick()
        {
            string sig = DeviceSignature();
            if (sig != deviceSig) Rebuild();
        }

        protected override void BuildMain()
        {
            Tabs(new[] { "Applications", "Jeux", "Memes" }, tab, t => tab = t);
            Para(tab == 0
                ? "Touche une application pour l'ouvrir ; elle prend alors sa place dans la barre. La toucher de nouveau la range : une application rangee ne consomme rien."
                : (tab == 1
                    ? "Touche un jeu pour l'ouvrir ; il prend sa place dans la barre. Un jeu range ou ferme ne consomme rien."
                    : "Touche un meme pour l'ouvrir ; il prend sa place dans la barre. Rien n'existe dans le monde tant que tu n'as rien pose."), 56, 18);
            float tileW = (IW - (Cols - 1) * TileGap) / Cols;
            int shown = 0;
            for (int i = 0; i < SnepEyeCatalog.Entries.Count; i++)
            {
                var e = SnepEyeCatalog.Entries[i];
                if ((e.meme ? 2 : (e.game ? 1 : 0)) != tab) continue;
                string id = e.id;
                Tile(shown++, tileW, e.glyph, e.title, e.desc, () => dock.ToggleApp(id), () => dock.IsOpen(id));
            }
            if (tab != 0)
            {
                if (tab == 1) Para("Les jeux se jouent au laser, comme le reste. Fermes ou ranges, ils ne consomment rien.", 40, 18);
                else Para("D'autres memes arriveront ici.", 40, 18);
                return;
            }

            Section("Appareils Bluetooth");
            deviceSig = DeviceSignature();
            var menus = dock.DeviceMenus;
            int k = 0;
            foreach (var m in menus)
            {
                var mm = m;
                Tile(k++, tileW, "bluetooth", m.DisplayName, "Menu de cet appareil Bluetooth : touche pour l'afficher ou le ranger.", () => dock.ToggleDeviceMenu(mm), () => dock.IsDocked(mm), false);
            }
            Tile(k, tileW, "plus", "Nouvel appareil", "Cree un menu pour un appareil Bluetooth (ventilateur, LED, telecommande...) : tu choisis l'appareil et ses boutons.", () => dock.NewDeviceMenu(), null, true);

            Section("Prochainement");
            Para("Apprentissage guide de la bouche, matrice de LED sur ESP32, servomoteurs.", 56, 18);
        }

        float rowCy;

        void Tile(int index, float tileW, string glyph, string title, string desc, Action click, Func<bool> isOpen, bool translate = true)
        {
            int col = index % Cols;
            if (col == 0) rowCy = RowY(TileH);
            AppTile(glyph, title, desc, click, isOpen, -IW * 0.5f + tileW * 0.5f + col * (tileW + TileGap), rowCy, tileW, translate);
        }

        void AppTile(string glyph, string title, string desc, Action click, Func<bool> isOpen, float cx, float cy, float w, bool translate)
        {
            Text lbl;
            var b = BtnAt(cx, cy, w, TileH, "", () => click(), out lbl, 18);
            var rt = (RectTransform)b.transform;
            lbl.text = "";

            var g = new GameObject("Glyphe", typeof(RectTransform));
            g.transform.SetParent(rt, false);
            var grt = (RectTransform)g.transform;
            grt.anchoredPosition = new Vector2(0f, 14f);
            grt.sizeDelta = new Vector2(74f, 74f);
            var gi = g.AddComponent<Image>();
            gi.sprite = SnepEyeDock.Glyph(glyph);
            gi.raycastTarget = false;
            SnepEyeTheme.Attach(g, SnepEyeRole.Text);

            string shown = translate || title == "Nouvel appareil" ? SnepEyeLoc.T(title) : title;
            var nl = SnepEyeVrUi.Label(rt, shown, new Vector2(0f, -42f), new Vector2(w - 10f, 28f), 18);
            SnepEyeFitText.Ensure(nl, 18);

            // pas d'infobulle : le nom et l'icone suffisent

            if (isOpen == null) return;
            var ind = new GameObject("Indicateur", typeof(RectTransform));
            ind.transform.SetParent(rt, false);
            var irt = (RectTransform)ind.transform;
            irt.anchoredPosition = new Vector2(0f, -TileH * 0.5f + 6f);
            irt.sizeDelta = new Vector2(w * 0.4f, 6f);
            var ii = ind.AddComponent<Image>();
            ii.raycastTarget = false;
            SnepEyeTheme.Attach(ind, SnepEyeRole.Accent, 3);

            GameObject indGo = ind;
            refreshers.Add(() => indGo.SetActive(isOpen()));
        }
    }
}
