using UnityEngine;
using UnityEngine.UIElements;

// ===== POUR LE COÉQUIPIER QUI INTÈGRE LE JEU 3D =====
//
// Ce script montre comment afficher le rendu 3D dans le cadran
// de l'écran d'entrevue de Salim (l'élément nommé "Viewport3D").
//
// À attacher à l'objet EcranEntrevue.
//
// Principe :
//   1. Une caméra filme les personnages 3D.
//   2. Cette caméra dessine dans une Render Texture.
//   3. On affiche cette Render Texture dans le cadran "Viewport3D".
public class IntegrationScene3D : MonoBehaviour
{
    // À remplir dans l'inspecteur :
    public Camera cameraEntrevue;        // la caméra qui filme les personnages 3D
    public RenderTexture renderTexture;  // clic droit dans Project > Create > Render Texture

    void Start()
    {
        // 1-2. La caméra 3D dessine dans la Render Texture
        if (cameraEntrevue != null && renderTexture != null)
            cameraEntrevue.targetTexture = renderTexture;

        // 3. On affiche la Render Texture dans le cadran "Viewport3D"
        var racine = GetComponent<UIDocument>().rootVisualElement;
        var viewport = racine.Q<VisualElement>("Viewport3D");

        if (viewport != null && renderTexture != null)
            viewport.style.backgroundImage = Background.FromRenderTexture(renderTexture);
    }
}