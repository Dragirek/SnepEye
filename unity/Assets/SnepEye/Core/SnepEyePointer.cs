using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SnepEye
{
    /// <summary>
    /// Pointeur laser piloté par la télécommande gyroscopique. Vise les objets qui ont un Collider et un composant
    /// ISnepEyePointerTarget (fenêtres Windows, touches du clavier virtuel, boutons de fenêtre) ainsi que les Canvas en World Space listés
    /// ci-dessous (boutons Unity UI). Bouton gauche = clic gauche, bouton droit = clic droit.
    /// Fiabilité des clics : (1) les appuis plus courts qu'une image ne sont jamais perdus (compteurs dans SnepEyeRemote), (2) le rayon est
    /// "figé" sur ce que tu visais juste AVANT l'appui (appuyer sur un bouton fait bouger la main), avec une petite zone morte pendant l'appui.
    /// </summary>
    public class SnepEyePointer : MonoBehaviour
    {
        public SnepEyeRemote remote;
        public SnepEyePassthrough passthrough;
        public Transform head;                                   // vide : la vue réelle du passthrough
        [Tooltip("Position de la main par rapport à la tête (tourne avec le cap de la tête) : droite, bas, avant")]
        public Vector3 originOffset = new Vector3(0.2f, -0.3f, 0.1f);
        public float maxDistance = 6f;
        [Tooltip("Canvas en World Space que la télécommande doit pouvoir cliquer")]
        public Canvas[] canvases;
        [Header("Fiabilité des clics")]
        [Tooltip("Pendant un appui, le rayon ne bouge pas tant que la main reste dans ce cône (degrés). 0 = désactivé.")]
        public float clickDeadzoneDeg = 1.3f;
        [Tooltip("Au moment de l'appui, on vise ce que tu visais il y a ce temps (secondes) : l'appui lui-même fait bouger la main.")]
        public float clickLookbackSec = 0.09f;
        [Header("Lissage supplémentaire")]
        [Tooltip("Désactivé par défaut : le filtre (stabilité + anticipation) est déjà dans SnepEyeRemote et ajouter un lissage ici ajoute du retard.")]
        public bool extraSmoothing = false;
        public float minCutoffHz = 1.5f;     // plus bas = plus stable à l'arrêt
        public float beta = 0.04f;           // plus haut = plus réactif en mouvement
        public float recenterHoldSeconds = 0.6f;

        /// <summary>Dernier rayon du laser (origine = main, direction lissée) : utilisé pour déplacer / redimensionner les écrans.</summary>
        public static Ray LastRay;

        /// <summary>Ajoute un Canvas World Space cliquable au pointeur (menus créés par code).</summary>
        public void AddCanvas(Canvas c)
        {
            if (c == null) return;
            var l = new List<Canvas>(canvases ?? new Canvas[0]);
            if (!l.Contains(c)) l.Add(c);
            canvases = l.ToArray();
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem));
        }

        struct Hit
        {
            public ISnepEyePointerTarget target;
            public Vector3 point;
            public GameObject ui;
            public Vector3 uiPoint;
            public bool blocked;   // un menu est touché (même sur une zone vide) : rien derrière ne peut être cliqué
            public RaycastResult uiRes;
        }

        LineRenderer laser;
        Vector3 dirSmooth = Vector3.forward;
        bool haveDir;
        float yawOffset;
        float bothHeld;
        bool firstRecenterDone;
        ISnepEyePointerTarget hovered, pressedL, pressedR;
        bool heldL, heldR, pendingUpL, pendingUpR;
        // visée figée pendant un appui
        bool pressActive;
        Vector3 pressDir;
        readonly List<float> histT = new List<float>();
        readonly List<Vector3> histD = new List<Vector3>();
        // Unity UI
        readonly List<RaycastResult> results = new List<RaycastResult>();
        GameObject uiHover, uiPressL, uiPressR;
        Camera eventCam;
        // visée par les yeux
        Transform gazeDot;
        GameObject dwellUi;
        ISnepEyePointerTarget dwellTarget;
        float dwellTime;
        bool dwellFired;
        PointerEventData uiData;
        RaycastResult uiRes, pressRes;   // le résultat du raycast garde le GraphicRaycaster : c'est lui qui donne la caméra (pressEventCamera est en lecture seule)

        void Start()
        {
            if (remote == null) remote = FindFirstObjectByType<SnepEyeRemote>();
            if (passthrough == null) passthrough = FindFirstObjectByType<SnepEyePassthrough>();
            if (EventSystem.current == null && canvases != null && canvases.Length > 0)
                new GameObject("EventSystem", typeof(EventSystem));   // nécessaire pour cliquer les boutons Unity UI
            var go = new GameObject("PointerLaser");
            go.transform.SetParent(transform, false);
            laser = go.AddComponent<LineRenderer>();
            laser.positionCount = 2;
            laser.startWidth = 0.004f;
            laser.endWidth = 0.002f;
            laser.useWorldSpace = true;
            Shader sh = Shader.Find("SnepEye/Flat");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            var m = new Material(sh);
            m.color = new Color(0.2f, 0.9f, 1f, 1f);
            laser.material = m;
            ApplyLaser();
            SnepEyeSettings.Changed += ApplyLaser;
        }

        void OnDestroy() { SnepEyeSettings.Changed -= ApplyLaser; }

        /// <summary>Couleur et épaisseur du rayon : style "Rayon" des paramètres (couleur d'accent, transparence, épaisseur).</summary>
        void ApplyLaser()
        {
            if (laser == null) return;
            var st = SnepEyeSettings.StyleFor(SnepEyeElem.Laser);
            Color c = st.accent;
            c.a = Mathf.Clamp01(Mathf.Max(0.25f, st.alpha));
            laser.startWidth = Mathf.Clamp(st.lineWidth, 0.001f, 0.02f);
            laser.endWidth = laser.startWidth * 0.5f;
            laser.startColor = c;
            laser.endColor = c;
            if (laser.material != null) laser.material.color = c;
        }

        float Yaw(Vector3 v) { return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }

        /// <summary>Direction visée il y a 'age' secondes (la plus ancienne connue si l'historique est plus court).</summary>
        Vector3 DirAgo(float age, float now)
        {
            for (int i = histT.Count - 1; i >= 0; i--)
                if (histT[i] <= now - age) return histD[i];
            return histD.Count > 0 ? histD[0] : dirSmooth;
        }

        void Update()
        {
            if (head == null && passthrough != null) head = passthrough.HeadView;
            if (head == null || laser == null) return;

            // Visée par les yeux (option des réglages, yeux étalonnés) : le regard remplace la direction de la télécommande ; ses boutons gauche / droit servent toujours à cliquer.
            bool gaze = false;
            Vector3 dRaw = Vector3.forward;
            bool blinkHold = false;
            if (SnepEyeSettings.Current.gazeAim)
            {
                var et = SnepEyeEyeTracking.Instance;
                if (et != null && et.Enabled && et.Receiving)
                {
                    var gz = et.Gaze;
                    if (gz.valid && gz.calibrated)
                    {
                        gaze = true;
                        blinkHold = gz.blinkL && gz.blinkR;   // yeux fermés : le point reste où il était
                        dRaw = head.rotation * et.GazeDirectionLocal;
                    }
                }
            }
            if (!gaze && (remote == null || !remote.TryGetPointDirection(out dRaw))) { laser.enabled = false; SetGazeDot(false, Vector3.zero, 1f); ReleaseAll(); return; }

            bool left = remote != null && remote.Left, right = remote != null && remote.Right;
            Vector3 headFwd = head.forward; headFwd.y = 0f;
            if (headFwd.sqrMagnitude < 1e-4f) headFwd = Vector3.forward;

            // Recentrage : le cap de la télécommande est arbitraire. Au premier contact, ou en maintenant les 2 boutons.
            bothHeld = (left && right) ? bothHeld + Time.unscaledDeltaTime : 0f;
            if (!gaze && (!firstRecenterDone || bothHeld > recenterHoldSeconds))
            {
                Vector3 flat = new Vector3(dRaw.x, 0f, dRaw.z);
                if (flat.sqrMagnitude > 0.05f) { yawOffset = Yaw(headFwd) - Yaw(flat); firstRecenterDone = true; }
                bothHeld = -999f;   // un seul recentrage par appui
            }

            Vector3 d = gaze ? dRaw : Quaternion.Euler(0f, yawOffset, 0f) * dRaw;
            // Lissage adaptatif (type "One Euro") : stable à l'arrêt, sans retard en mouvement rapide
            if (!haveDir) { dirSmooth = d; haveDir = true; }
            else if (gaze)
            {
                // le regard tremble : lissage doux (le point suit sans à-coups), figé pendant un clignement
                if (!blinkHold) dirSmooth = Vector3.Slerp(dirSmooth, d, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f)).normalized;
            }
            else if (!extraSmoothing) { dirSmooth = d; }
            else
            {
                float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
                float speed = Vector3.Angle(dirSmooth, d) / dt;   // deg/s
                float cutoff = minCutoffHz + beta * speed;
                float tau = 1f / (2f * Mathf.PI * cutoff);
                dirSmooth = Vector3.Slerp(dirSmooth, d, dt / (dt + tau)).normalized;
            }

            // historique de la visée (0,4 s)
            float now = Time.unscaledTime;
            histT.Add(now); histD.Add(dirSmooth);
            while (histT.Count > 1 && histT[0] < now - 0.4f) { histT.RemoveAt(0); histD.RemoveAt(0); }

            // boutons : appuis / relâchements depuis la dernière image (aucun appui court n'est perdu)
            int dl, ul, dr, ur;
            dl = ul = dr = ur = 0;
            if (remote != null) { remote.ConsumeEdges(0, out dl, out ul); remote.ConsumeEdges(1, out dr, out ur); }
            bool wantDownL = dl > 0 || (left && !heldL);
            bool wantDownR = dr > 0 || (right && !heldR);

            // Au premier appui : on fige la visée sur ce qui était visé juste avant (sauf si la main bougeait vite : on vise alors là où elle est)
            if ((wantDownL || wantDownR) && !pressActive)
            {
                Vector3 back = DirAgo(Mathf.Max(0f, clickLookbackSec), now);
                pressDir = Vector3.Angle(back, dirSmooth) <= 3.5f ? back : dirSmooth;
                pressActive = clickDeadzoneDeg > 0f;
            }
            Vector3 aim = dirSmooth;
            if (pressActive)
            {
                float ang = Vector3.Angle(pressDir, dirSmooth);
                aim = ang <= clickDeadzoneDeg ? pressDir : Vector3.Slerp(pressDir, dirSmooth, 1f - clickDeadzoneDeg / ang).normalized;
            }

            var gs = SnepEyeSettings.Current;
            Vector3 off = originOffset;
            if (gs.rayOrigin == 1) off.x = -off.x;                          // main gauche
            else if (gs.rayOrigin == 2) off = new Vector3(0f, -0.06f, 0.12f);   // entre les yeux, juste devant
            if (gaze) off = new Vector3(0f, -0.02f, 0.1f);                     // le regard part des yeux
            Vector3 origin = head.position + Quaternion.Euler(0f, Yaw(headFwd), 0f) * off;
            var ray = new Ray(origin, aim);
            LastRay = ray;

            Camera ec = passthrough != null && passthrough.HeadView != null ? passthrough.HeadView.GetComponent<Camera>() : null;
            eventCam = ec;
            Hit hit = Resolve(ray, ec);

            bool onSomething = hit.ui != null || hit.blocked || hit.target != null;
            Vector3 end = (hit.ui != null || hit.blocked) ? hit.uiPoint : (hit.target != null ? hit.point : origin + aim * 2f);
            // Visée par les yeux : pas de trait ; un point seulement quand le regard est sur un menu ou un objet Unity, jamais devant le passthrough (les gens ne sont pas gênés).
            laser.enabled = gs.rayShow && !gaze;
            SetGazeDot(gaze && onSomething, end, Mathf.Max(0.3f, Vector3.Distance(origin, end)));
            if (gs.rayShow && !gaze)
            {
                laser.SetPosition(0, origin);
                laser.SetPosition(1, end);
            }

            // ---- survol ----
            if (hit.target != hovered)
            {
                if (hovered != null) hovered.OnPointerExit();
                hovered = hit.target;
                if (hovered != null) hovered.OnPointerEnter();
            }
            if (hovered != null) hovered.OnPointerHover(hit.point);
            UiHover(hit.ui);

            // ---- clic en fixant (visée par les yeux, option : 0 = désactivé) ----
            float dwell = gaze ? SnepEyeSettings.Current.gazeDwell : 0f;
            if (dwell > 0.05f && onSomething && !blinkHold)
            {
                if (hit.ui == dwellUi && hit.target == dwellTarget) dwellTime += Time.unscaledDeltaTime;
                else { dwellUi = hit.ui; dwellTarget = hit.target; dwellTime = 0f; dwellFired = false; }
                if (!dwellFired && dwellTime >= dwell && !heldL) { dwellFired = true; wantDownL = true; }   // un clic gauche, une seule fois par cible regardée
            }
            else { dwellUi = null; dwellTarget = null; dwellTime = 0f; dwellFired = false; }

            // ---- boutons ----
            HandleButton(0, left, wantDownL, ul > 0 || (!left && heldL), ref hit, ec);
            HandleButton(1, right, wantDownR, ur > 0 || (!right && heldR), ref hit, ec);
            if (heldL && uiPressL != null) UiDrag(ray, uiPressL);   // curseurs (Slider) : suit le laser tant que le bouton est maintenu
            if (heldL && pressedL is ISnepEyePointerDrag dragL) dragL.OnDrag(ray);
            if (heldR && pressedR is ISnepEyePointerDrag dragR) dragR.OnDrag(ray);
            if (!heldL && !heldR) pressActive = false;
        }

        /// <summary>Traite un bouton : appui, relâchement, ou appui très court (appui maintenant, relâchement à l'image suivante).</summary>
        void HandleButton(int b, bool state, bool wantDown, bool wantUp, ref Hit hit, Camera ec)
        {
            bool held = b == 0 ? heldL : heldR;
            bool pending = b == 0 ? pendingUpL : pendingUpR;
            if (pending)
            {
                pending = false;
                if (held) { DoUp(b, ref hit); held = false; }
            }
            if (held && wantUp && !wantDown) { DoUp(b, ref hit); held = false; }
            else if (held && wantUp && wantDown) { DoUp(b, ref hit); DoDown(b, ref hit, ec); held = true; pending = !state; }
            else if (!held && wantDown) { DoDown(b, ref hit, ec); held = true; pending = !state; }
            if (b == 0) { heldL = held; pendingUpL = pending; } else { heldR = held; pendingUpR = pending; }
        }

        void DoDown(int b, ref Hit hit, Camera ec)
        {
            var tgt = hovered;
            if (b == 0) pressedL = tgt; else pressedR = tgt;
            if (tgt != null) tgt.OnPointerDown(hit.point, b);
            if (hit.ui != null && uiData != null && ec != null)
            {
                uiData.position = ec.WorldToScreenPoint(hit.uiPoint);
                uiRes = hit.uiRes;
            }
            if (b == 0) UiDown(ref uiPressL, hit.ui, 0); else UiDown(ref uiPressR, hit.ui, 1);
        }

        void DoUp(int b, ref Hit hit)
        {
            var tgt = b == 0 ? pressedL : pressedR;
            if (tgt != null) tgt.OnPointerUp(hit.point, b);
            if (b == 0) { pressedL = null; UiUp(ref uiPressL, hit.ui, 0); }
            else { pressedR = null; UiUp(ref uiPressR, hit.ui, 1); }
        }

        /// <summary>Ce que le rayon touche : objet 3D le plus proche, ou Canvas Unity UI s'il est plus proche.</summary>
        Hit Resolve(Ray ray, Camera ec)
        {
            var h = new Hit();
            h.point = ray.origin + ray.direction * maxDistance;
            float best = maxDistance;
            if (Physics.Raycast(ray, out RaycastHit rh, maxDistance))
            {
                var t = rh.collider.GetComponentInParent<ISnepEyePointerTarget>();
                if (t != null) { h.target = t; h.point = rh.point; best = rh.distance; }
            }
            if (canvases != null && ec != null && EventSystem.current != null)
                foreach (var c in canvases)
                {
                    if (c == null || !c.gameObject.activeInHierarchy || !c.enabled) continue;
                    if (c.worldCamera != ec) c.worldCamera = ec;
                    var rt = (RectTransform)c.transform;
                    if (SnepEyeBackFace.IsBehind(rt, ray.origin, 0f)) continue;   // le dos d'un menu est vide : le rayon le traverse
                    var plane = new Plane(rt.forward, rt.position);
                    if (!plane.Raycast(ray, out float dist) || dist <= 0f || dist >= best) continue;
                    Vector3 wp = ray.GetPoint(dist);
                    Vector3 lp = rt.InverseTransformPoint(wp);
                    if (!rt.rect.Contains(new Vector2(lp.x, lp.y))) continue;
                    if (uiData == null) uiData = new PointerEventData(EventSystem.current);
                    uiData.position = ec.WorldToScreenPoint(wp);
                    results.Clear();
                    EventSystem.current.RaycastAll(uiData, results);
                    // Ce menu est le plus proche sur le rayon : seuls SES éléments comptent. S'il n'y en a pas à cet endroit
                    // (zone vide du fond), le menu BLOQUE quand même le rayon : on ne clique jamais ce qui se trouve derrière.
                    int mine = -1;
                    for (int ri = 0; ri < results.Count && mine < 0; ri++)
                    {
                        var rc = results[ri].gameObject != null ? results[ri].gameObject.GetComponentInParent<Canvas>() : null;
                        if (rc != null && rc.rootCanvas == c) mine = ri;
                    }
                    best = dist;
                    h.target = null;
                    h.uiPoint = wp;
                    h.blocked = true;
                    if (mine >= 0) { h.ui = results[mine].gameObject; h.uiRes = results[mine]; }
                    else { h.ui = null; h.uiRes = default(RaycastResult); }
                }
            return h;
        }

        /// <summary>Le point du regard : une petite sphère sans collider, de taille angulaire constante ; cachée quand le regard n'est sur rien d'Unity.</summary>
        void SetGazeDot(bool on, Vector3 pos, float dist)
        {
            if (!on)
            {
                if (gazeDot != null && gazeDot.gameObject.activeSelf) gazeDot.gameObject.SetActive(false);
                return;
            }
            if (gazeDot == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "PointRegard";
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);   // sinon le rayon le toucherait lui-même
                go.transform.SetParent(transform, false);
                var r = go.GetComponent<Renderer>();
                Shader sh = Shader.Find("SnepEye/Flat");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                var m = new Material(sh);
                m.color = new Color(0.2f, 1f, 0.35f, 1f);
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                gazeDot = go.transform;
            }
            if (!gazeDot.gameObject.activeSelf) gazeDot.gameObject.SetActive(true);
            gazeDot.position = pos;
            float grow = 1f;
            float dw = SnepEyeSettings.Current.gazeDwell;
            if (dw > 0.05f && !dwellFired) grow = 1f + Mathf.Clamp01(dwellTime / dw);   // le point grossit pendant que tu fixes, jusqu'au clic
            gazeDot.localScale = Vector3.one * (0.011f * dist * grow);
        }

        void ReleaseAll()
        {
            if (hovered != null) { hovered.OnPointerExit(); hovered = null; }
            pressedL = pressedR = null;
            heldL = heldR = pendingUpL = pendingUpR = false;
            pressActive = false;
        }

        // ---- Unity UI (boutons...) ----
        /// <summary>Élément Unity UI actuellement visé par le laser (null si aucun).</summary>
        public GameObject HoverUi { get { return uiHover; } }

        void UiHover(GameObject go)
        {
            if (go == uiHover) return;
            if (uiHover != null && uiData != null) ExecuteEvents.Execute(uiHover, uiData, ExecuteEvents.pointerExitHandler);
            uiHover = go;
            if (uiHover != null && uiData != null) ExecuteEvents.Execute(uiHover, uiData, ExecuteEvents.pointerEnterHandler);
        }

        void UiDown(ref GameObject slot, GameObject go, int button)
        {
            if (go == null || uiData == null) { slot = null; return; }
            uiData.button = button == 0 ? PointerEventData.InputButton.Left : PointerEventData.InputButton.Right;
            slot = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
            if (slot == null) slot = ExecuteEvents.GetEventHandler<IPointerDownHandler>(go);   // curseur (Slider)
            if (slot == null) slot = go;
            pressRes = uiRes;
            uiData.pointerPressRaycast = uiRes;
            uiData.pointerCurrentRaycast = uiRes;
            uiData.pointerPress = slot;
            ExecuteEvents.Execute(slot, uiData, ExecuteEvents.pointerDownHandler);
        }

        void UiDrag(Ray ray, GameObject slot)
        {
            if (uiData == null || eventCam == null || slot == null) return;
            var cv = slot.GetComponentInParent<Canvas>();
            if (cv == null) return;
            var rt = (RectTransform)cv.transform;
            var plane = new Plane(rt.forward, rt.position);
            float d;
            if (!plane.Raycast(ray, out d) || d <= 0f) return;
            uiData.position = eventCam.WorldToScreenPoint(ray.GetPoint(d));
            uiData.pointerPressRaycast = pressRes;
            uiData.button = PointerEventData.InputButton.Left;
            ExecuteEvents.Execute(slot, uiData, ExecuteEvents.dragHandler);
        }

        void UiUp(ref GameObject slot, GameObject go, int button)
        {
            if (slot == null || uiData == null) return;
            uiData.button = button == 0 ? PointerEventData.InputButton.Left : PointerEventData.InputButton.Right;
            ExecuteEvents.Execute(slot, uiData, ExecuteEvents.pointerUpHandler);
            GameObject under = go != null ? (ExecuteEvents.GetEventHandler<IPointerClickHandler>(go) ?? go) : null;
            if (under == slot) ExecuteEvents.Execute(slot, uiData, ExecuteEvents.pointerClickHandler);   // relâché sur le même bouton : clic
            slot = null;
        }
    }
}
