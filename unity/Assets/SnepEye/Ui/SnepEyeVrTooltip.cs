using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>Infobulle au survol (laser pointé dessus) d'un élément de menu VR. À mettre sur l'objet qui porte l'Image cliquable.</summary>
    public class SnepEyeVrTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Func<string> text;
        public float offsetY = 82f;
        GameObject tip;
        Text label;

        public void OnPointerEnter(PointerEventData e)
        {
            if (tip == null)
            {
                var rt = SnepEyeVrUi.Rect(transform, "Infobulle", new Vector2(0f, offsetY), new Vector2(300f, 40f));
                var bg = rt.gameObject.AddComponent<Image>();
                bg.raycastTarget = false;
                SnepEyeTheme.Attach(rt.gameObject, SnepEyeRole.Surface);
                label = SnepEyeVrUi.Label(rt, "", Vector2.zero, new Vector2(300f, 40f), 22);
                tip = rt.gameObject;
            }
            string s = text != null ? text() : "";
            label.text = SnepEyeLoc.T(s);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.alignment = TextAnchor.MiddleCenter;
            // la largeur suit le texte reellement affiche (et non un nombre de lettres suppose) : plus de longue barre vide
            float w = Mathf.Clamp(label.preferredWidth + 36f, 90f, 900f);
            ((RectTransform)tip.transform).sizeDelta = new Vector2(w, 40f);
            ((RectTransform)label.transform).sizeDelta = new Vector2(w, 40f);
            tip.SetActive(s.Length > 0);
        }

        public void OnPointerExit(PointerEventData e) { if (tip != null) tip.SetActive(false); }
    }
}
