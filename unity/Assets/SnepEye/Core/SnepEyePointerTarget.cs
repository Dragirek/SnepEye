using UnityEngine;

namespace SnepEye
{
    /// <summary>Un objet que la télécommande peut viser et cliquer (fenêtre Windows, touche du clavier virtuel...). Il doit avoir un Collider.</summary>
    public interface ISnepEyePointerTarget
    {
        void OnPointerEnter();
        void OnPointerExit();
        void OnPointerHover(Vector3 worldPoint);
        /// <summary>button : 0 = bouton gauche, 1 = bouton droit.</summary>
        void OnPointerDown(Vector3 worldPoint, int button);
        void OnPointerUp(Vector3 worldPoint, int button);
    }

    /// <summary>Objet qui suit le laser tant que le bouton est maintenu, même si le laser sort de son Collider (déplacer / redimensionner).</summary>
    public interface ISnepEyePointerDrag
    {
        void OnDrag(Ray ray);
    }
}
