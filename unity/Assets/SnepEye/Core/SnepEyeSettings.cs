using System;
using System.IO;
using UnityEngine;

namespace SnepEye
{
    /// <summary>Les parties de l'interface qui peuvent avoir leur propre style. Global = le style commun à tout.</summary>
    public enum SnepEyeElem { Global = 0, Dock = 1, Menus = 2, Keyboard = 3, Screens = 4, Laser = 5 }

    /// <summary>Un style : couleurs, transparence, arrondi, texture de fond. Pour le rayon : accent = couleur, lineWidth = épaisseur.</summary>
    [Serializable]
    public class SnepEyeStyle
    {
        // Style d'usine = Eclipse (noir, gris foncé, jaune)
        public Color bg = new Color(0f, 0f, 0f, 1f);                  // fond des panneaux
        public Color button = new Color(0.149f, 0.149f, 0.149f, 1f);  // boutons, touches, poignées
        public Color accent = new Color(1f, 0.902f, 0f, 1f);          // survol, sélection, curseurs, rayon
        public Color text = new Color(1f, 1f, 1f, 1f);
        public float alpha = 0.9f;         // opacité des fonds : 1 = opaque, plus bas = plus transparent
        public int corner = 32;            // arrondi des coins du panneau, en pixels ; les cadres et boutons qu'il contient s'arrondissent en concentrique (voir SnepEyeTheme.Radius)
        public string texture = "";        // "" = aucune ; grid, dots, carbon, stripes, gradient, noise ; ou file:nom d'une image du dossier d'images
        public float texAlpha = 0.18f;     // opacité de l'image de fond
        public int texMode = 1;            // 0 étirer, 1 répéter, 2 miroir, 3 centrée (sans répétition), 4 remplir (recadrée)
        public float texScale = 1f;        // échelle de l'image (répétition, miroir, centrée)
        public float lineWidth = 0.004f;   // épaisseur du rayon (m)

        public SnepEyeStyle Clone() { return (SnepEyeStyle)MemberwiseClone(); }

        /// <summary>Copie l'apparence (couleurs, transparence, arrondi, image de fond) ; l'épaisseur du rayon reste celle de la cible.</summary>
        public void CopyLookFrom(SnepEyeStyle o)
        {
            bg = o.bg; button = o.button; accent = o.accent; text = o.text;
            alpha = o.alpha; corner = o.corner;
            texture = o.texture; texAlpha = o.texAlpha; texMode = o.texMode; texScale = o.texScale;
        }

        /// <summary>Mêmes quatre couleurs (fond, boutons, accent, texte) ?</summary>
        public bool SameColors(Color b, Color bt, Color a, Color t)
        {
            return Near(bg, b) && Near(button, bt) && Near(accent, a) && Near(text, t);
        }

        static bool Near(Color x, Color y) { return Mathf.Abs(x.r - y.r) < 0.006f && Mathf.Abs(x.g - y.g) < 0.006f && Mathf.Abs(x.b - y.b) < 0.006f; }
    }

    /// <summary>Un style nommé par l'utilisateur (menu Style > Couleurs > Mes styles).</summary>
    [Serializable]
    public class SnepEyeCustomStyle
    {
        public string name = "";
        public SnepEyeStyle style = new SnepEyeStyle();
    }

    /// <summary>Style d'un élément. Tant que 'separate' est faux, l'élément utilise le style commun.</summary>
    [Serializable]
    public class SnepEyeElemStyle
    {
        public bool separate;
        public SnepEyeStyle style = new SnepEyeStyle();
    }

    /// <summary>Tout ce qui est enregistré dans settings.json (paramètres globaux, partagés par tous les projets Unity).</summary>
    [Serializable]
    public class SnepEyeSettingsData
    {
        public int version = 2;
        public string language = "";       // "" = automatique (langue de Windows)
        public SnepEyeStyle global = new SnepEyeStyle();
        public SnepEyeElemStyle dock = new SnepEyeElemStyle();
        public SnepEyeElemStyle menus = new SnepEyeElemStyle();
        public SnepEyeElemStyle keyboard = new SnepEyeElemStyle();
        public SnepEyeElemStyle screens = new SnepEyeElemStyle();
        public SnepEyeElemStyle laser = new SnepEyeElemStyle();
        public System.Collections.Generic.List<SnepEyeCustomStyle> customStyles = new System.Collections.Generic.List<SnepEyeCustomStyle>();

        // Dock
        public bool dockAtFeet = true;     // toujours vrai (plus de réglage) : accroché à tes pieds, invisible tant que tu ne baisses pas la tête
        public float dockDistance = 0.30f; // devant tes pieds (m)
        public float dockRevealStart = 75f;// angle de la tête vers le bas où il commence à apparaître (deg), jusqu'à 90 ; il est plein quelques degrés plus bas
        public float dockRevealFull = 85f; // ancien réglage, plus utilisé
        public int dockLayoutV = 0;        // 1 : nouvelles valeurs d'origine du dock (30 cm, 40 cm assis, 75 deg) déjà appliquées
        public float dockScale = 1f;
        public float dockTilt = 0f;        // inclinaison en plus (deg) ; 0 = face à tes yeux
        public int dockMaxApps = 6;        // applications visibles dans la barre en meme temps ; les autres defilent (fleches)
        public float dockSeatedDrop = 0.40f; // assis : le dock est sous tes yeux de cette hauteur (m) ; debout il est au sol
        public bool seated = false;        // mode assis : le dock se place a hauteur des mains et le sol suppose est ajuste a la hauteur des yeux assis

        // Informations dans le dock (heure, date, batterie du PC) ; le format de l'heure est aussi celui de l'application Horloge
        // Par defaut : heure, date (« 5 novembre ») et batterie (« Secteur » sur un PC fixe) ; sans rien d'autre dans le dock. Les reglages deja enregistres restent tels quels.
        public bool dockShowClock = true;
        public int dockClockStyle = 0;     // 0 numerique, 1 analogique, 2 les deux
        public int dockFaceStyle = 0;      // visuel du cadran analogique (0..5)
        public bool dockShowDate = true;
        public bool dockShowBattery = true;
        public int dockBatteryStyle = 2;   // 0 texte, 1 icone, 2 icone + pourcentage + temps restant
        public bool clock24h = SnepEyeClockFmt.CultureIs24h();   // faux : 12 h avec AM / PM
        public bool clockSeconds = false;
        public int dateFormat = 5;         // voir SnepEyeClockFmt.DateFormats (5 = « 5 novembre »)

        public float keyboardSize = 0.6f;    // 40 % plus petit que l'ancien clavier (1 = ancienne taille ; ancien reglage « keyboardScale » ignore)

        // Sons d'interface (clic, ouvrir, fermer, deplacer...) : fabriques par le code, joues sur la sortie par defaut de Windows
        public bool uiSound = true;
        public float uiSoundVolume = 0.5f;
        public int uiSoundTheme = 0;       // 0 doux, 1 cristal, 2 retro
        public bool uiSoundClick = true;   // boutons, interrupteurs
        public bool uiSoundWindow = true;  // ouvrir, fermer, reduire
        public bool uiSoundMove = true;    // saisir et poser une fenetre ou un ecran
        public bool uiSoundSlider = true;  // crans des curseurs

        // Boutons de fenêtre (fermer / réduire) de tous les écrans et menus
        public int chromeStyle = 2;        // 0 = style Windows, 1 = style Mac, 2 = style Quest (une seule rangee sous la fenetre, par defaut)
        public int chromeV = 0;            // 1 : le style Quest est devenu le style d'origine (une seule fois pour les anciens fichiers)
        public int chromeCorner = 1;       // 0 haut gauche, 1 haut droite, 2 bas gauche, 3 bas droite
        public float chromeScale = 1f;     // taille des boutons réduire / fermer / redimensionner (1 = normal)

        // Clavier virtuel : disposition, pavé numérique, animation lumineuse
        public bool kbAzerty = true;       // vrai : AZERTY, faux : QWERTY
        public bool kbNumpad = false;
        public int kbAnim = 0;             // 0 aucune, 1 vague, 2 cycle, 3 respiration, 4 réactif, 5 scintillement, 6 onde
        public int kbAnimDir = 0;          // sens de la vague : 0 droite, 1 gauche, 2 bas, 3 haut, 4 depuis le centre
        public int kbAnimPalette = 0;      // 0 arc-en-ciel, 1.. autres palettes
        public float kbAnimSpeed = 1f;     // 0.1 .. 4
        public float kbAnimStrength = 0.7f;// 0 .. 1 : part de la couleur animée mélangée à la touche

        // Performances
        public int perfFps = 0;            // 0 suit l'écran, 1 = 60, 2 = 90, 3 = 120, 4 = illimité
        public int perfMsaa = 1;           // ancien reglage (oui/non), remplace par perfAa ; garde pour ne pas casser les anciens fichiers
        public int perfAa = 2;             // lissage des bords (MSAA materiel, net : ne floute pas l'image comme le FXAA) : 0 aucun, 1 = x2, 2 = x4, 3 = x8
        public float perfRenderScale = 1f; // 0.5 .. 1 : résolution de l'interface des yeux (appliqué au lancement suivant)
        public float eyeHeightCm = 165f;   // hauteur de tes yeux debout (cm) : sert quand le sol n'est pas detecte, et au bouton « Sol ici »
        public float eyeHeightSeatedCm = 120f;   // idem assis
        public float openDistance = 0.6f;     // distance (m) a laquelle s'ouvrent les fenetres et menus (devant toi)
        public float uiScale = 1f;            // taille generale de l'interface : 1 = 100 % (fenetres d'environ 40 cm), 0,4 .. 3
        public bool menusFollow = false;   // « Suivi actif » : tous les menus te suivent quand tu te deplaces ; sinon ils restent ancres dans la piece
        public float moveScale = 1f;       // échelle des déplacements de la tête (0,25 .. 4) : corrige un suivi qui sous- ou sur-estime les pas (base entre les objectifs mal réglée)

        // Télécommande
        public int rayOrigin = 0;               // d'ou part le rayon : 0 main droite, 1 main gauche, 2 entre les yeux (la telecommande n'a pas de position : la "main" est virtuelle)
        public bool rayShow = true;             // faux : le trait du rayon n'est plus dessine (la visee marche pareil) ; un peu moins de calcul
        public bool gazeAim = false;            // vrai : les yeux (étalonnés) visent a la place de la telecommande, dont les boutons gauche / droit servent toujours a cliquer
        public float gazeDwell = 0f;            // visée par les yeux : clic gauche quand le regard reste sur un bouton ce nombre de secondes (0 = jamais, on clique avec la telecommande)
        public float remoteMinCutoff = 2f;
        public float remoteBeta = 0.15f;
        public float remotePredictMs = 10f;
    }

    /// <summary>
    /// Paramètres globaux de l'interface. Les changements sont d'abord un APERÇU : ils s'appliquent tout de suite mais ne sont gardés
    /// qu'après Save(). Revert() revient au dernier enregistrement, ResetDefaults() aux valeurs d'usine (aperçu aussi).
    /// Fichier : %APPDATA%\SnepEye\settings.json
    /// </summary>
    public static class SnepEyeSettings
    {
        static SnepEyeSettingsData cur;
        static string savedJson = "";

        /// <summary>Déclenché à chaque changement (couleur, langue, dock...). Les éléments d'interface s'y abonnent.</summary>
        public static event Action Changed;

        static string folderCache;
        public static string FolderPath
        {
            get
            {
                if (folderCache == null)
                {
                    string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    folderCache = MoveLegacyFolder(Path.Combine(root, "AR6DoF"), Path.Combine(root, "SnepEye"));
                }
                return folderCache;
            }
        }

        /// <summary>Renommage du projet : l'ancien dossier (AR6DoF) est déplacé tout seul vers le nouveau (SnepEye) la première fois, pour ne perdre ni réglages ni fichiers.</summary>
        public static string MoveLegacyFolder(string oldPath, string newPath)
        {
            try { if (!Directory.Exists(newPath) && Directory.Exists(oldPath)) Directory.Move(oldPath, newPath); } catch (Exception) { }
            return newPath;
        }

        /// <summary>Pareil pour un fichier (ancien nom ar6dof_*, nouveau nom snepeye_*).</summary>
        public static string MoveLegacyFile(string oldPath, string newPath)
        {
            try { if (!File.Exists(newPath) && File.Exists(oldPath)) File.Move(oldPath, newPath); } catch (Exception) { }
            return newPath;
        }
        static string FilePath { get { return Path.Combine(FolderPath, "settings.json"); } }

        public static SnepEyeSettingsData Current
        {
            get
            {
                if (cur == null) Load();
                return cur;
            }
        }

        public static void Load()
        {
            var d = new SnepEyeSettingsData();
            try
            {
                if (File.Exists(FilePath)) JsonUtility.FromJsonOverwrite(File.ReadAllText(FilePath), d);
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("SnepEye : settings.json illisible (" + e.Message + "), valeurs par defaut."); d = new SnepEyeSettingsData(); }
            Fix(d);
            cur = d;
            savedJson = JsonUtility.ToJson(cur);
        }

        static void Fix(SnepEyeSettingsData d)
        {
            if (d.global == null) d.global = new SnepEyeStyle();
            if (d.dock == null) d.dock = new SnepEyeElemStyle();
            if (d.menus == null) d.menus = new SnepEyeElemStyle();
            if (d.keyboard == null) d.keyboard = new SnepEyeElemStyle();
            if (d.screens == null) d.screens = new SnepEyeElemStyle();
            if (d.laser == null) d.laser = new SnepEyeElemStyle();
            if (d.dock.style == null) d.dock.style = new SnepEyeStyle();
            if (d.menus.style == null) d.menus.style = new SnepEyeStyle();
            if (d.keyboard.style == null) d.keyboard.style = new SnepEyeStyle();
            if (d.screens.style == null) d.screens.style = new SnepEyeStyle();
            if (d.laser.style == null) d.laser.style = new SnepEyeStyle();
            if (d.customStyles == null) d.customStyles = new System.Collections.Generic.List<SnepEyeCustomStyle>();
            d.customStyles.RemoveAll(x => x == null || x.style == null);
            if (d.dockLayoutV < 1)
            {   // nouvelles valeurs d'origine du dock : 30 cm devant les pieds, 40 cm sous les yeux assis, apparition a 75 deg
                d.dockDistance = 0.30f; d.dockSeatedDrop = 0.40f; d.dockRevealStart = 75f;
                d.dockLayoutV = 1;
            }
            d.dockAtFeet = true;
            d.dockDistance = Mathf.Clamp(d.dockDistance, 0.1f, 0.8f);
            d.dockRevealStart = Mathf.Clamp(d.dockRevealStart, 30f, 90f);
            d.dockSeatedDrop = Mathf.Clamp(d.dockSeatedDrop, 0.1f, 0.8f);
            d.dockClockStyle = Mathf.Clamp(d.dockClockStyle, 0, 2);
            d.dockBatteryStyle = Mathf.Clamp(d.dockBatteryStyle, 0, 2);
            d.dockFaceStyle = Mathf.Clamp(d.dockFaceStyle, 0, 5);
            d.dateFormat = Mathf.Clamp(d.dateFormat, 0, SnepEyeClockFmt.DateFormats.Length - 1);
            if (d.chromeV < 1) { d.chromeStyle = 2; d.chromeV = 1; }   // nouveau style d'origine : Quest
            d.chromeStyle = Mathf.Clamp(d.chromeStyle, 0, 2);
            d.uiSoundVolume = Mathf.Clamp01(d.uiSoundVolume);
            d.uiSoundTheme = Mathf.Clamp(d.uiSoundTheme, 0, 2);
            if (d.version < 2)
            {   // anciens fichiers : si le style n'a jamais été changé (cyan d'origine), on passe au nouveau style d'usine Eclipse
                var g = d.global;
                if (Mathf.Abs(g.accent.r - 0.25f) < 0.01f && Mathf.Abs(g.accent.g - 0.85f) < 0.01f && Mathf.Abs(g.bg.r - 0.08f) < 0.01f && Mathf.Abs(g.button.b - 0.32f) < 0.01f)
                    d.global = new SnepEyeStyle();
                d.version = 2;
            }
        }

        /// <summary>Vrai si des changements n'ont pas été enregistrés.</summary>
        public static bool Dirty { get { return cur != null && JsonUtility.ToJson(cur) != savedJson; } }

        public static bool Save()
        {
            try
            {
                Directory.CreateDirectory(FolderPath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(Current, true));
                savedJson = JsonUtility.ToJson(cur);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("SnepEye : impossible d'ecrire " + FilePath + " : " + e.Message);
                return false;
            }
        }

        // ---- opérations sur CERTAINS champs seulement (une page des réglages VR) : le reste de l'aperçu n'est pas touché ----
        static SnepEyeSettingsData SavedCopy()
        {
            var d = new SnepEyeSettingsData();
            try { JsonUtility.FromJsonOverwrite(savedJson, d); } catch (Exception) { }
            Fix(d);
            return d;
        }

        /// <summary>Copie des réglages tels qu'enregistrés (pour comparer avec les réglages en aperçu).</summary>
        public static SnepEyeSettingsData SavedSnapshot() { return SavedCopy(); }

        /// <summary>Vrai si l'un de ces champs a été modifié depuis le dernier enregistrement.</summary>
        public static bool DirtyFields(string[] fields)
        {
            if (cur == null) return false;
            return SnepEyeScope.Sig(cur, fields) != SnepEyeScope.Sig(SavedCopy(), fields);
        }

        /// <summary>Enregistre ces champs seulement : le fichier garde les autres tels qu'ils étaient enregistrés.</summary>
        public static bool SaveFields(string[] fields)
        {
            try
            {
                var saved = SavedCopy();
                SnepEyeScope.Copy(Current, saved, fields);
                Directory.CreateDirectory(FolderPath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(saved, true));
                savedJson = JsonUtility.ToJson(saved);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("SnepEye : impossible d'ecrire " + FilePath + " : " + e.Message);
                return false;
            }
        }

        /// <summary>Remet ces champs à leur dernier enregistrement.</summary>
        public static void RevertFields(string[] fields)
        {
            SnepEyeScope.Copy(SavedCopy(), Current, fields);
            Notify();
        }

        /// <summary>Remet ces champs aux valeurs d'usine (aperçu : il faut encore enregistrer).</summary>
        public static void ResetFields(string[] fields)
        {
            SnepEyeScope.Copy(new SnepEyeSettingsData(), Current, fields);
            Notify();
        }

        /// <summary>Abandonne les changements non enregistrés.</summary>
        public static void Revert()
        {
            var d = new SnepEyeSettingsData();
            try { JsonUtility.FromJsonOverwrite(savedJson, d); } catch (Exception) { }
            Fix(d);
            cur = d;
            Notify();
        }

        /// <summary>Valeurs d'usine (en aperçu : il faut encore enregistrer).</summary>
        public static void ResetDefaults()
        {
            cur = new SnepEyeSettingsData();
            Notify();
        }

        public static void Notify()
        {
            SnepEyeVrUi.ApplyUiScale();   // taille generale de l'interface : les fenetres deja ouvertes suivent
            var h = Changed;
            if (h != null) h();
        }

        public static SnepEyeElemStyle ElemOf(SnepEyeElem e)
        {
            var d = Current;
            switch (e)
            {
                case SnepEyeElem.Dock: return d.dock;
                case SnepEyeElem.Menus: return d.menus;
                case SnepEyeElem.Keyboard: return d.keyboard;
                case SnepEyeElem.Screens: return d.screens;
                case SnepEyeElem.Laser: return d.laser;
                default: return null;
            }
        }

        /// <summary>Style réellement utilisé par un élément : le sien s'il est séparé, sinon le style commun.</summary>
        public static SnepEyeStyle StyleFor(SnepEyeElem e)
        {
            var es = ElemOf(e);
            if (es != null && es.separate && es.style != null) return es.style;
            return Current.global;
        }
    }
}
