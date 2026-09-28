using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class S_Credits : MonoBehaviour
{
    [SerializeField] private float dureeLogo = 3f;
    [SerializeField] private string sceneEtudiant = "Parcours_Etudiant";
    [SerializeField] private string sceneEnseignant = "Parcours_Enseignant";

    private VisualElement ecranLogo;
    private VisualElement ecranChoix;

    private void OnEnable()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        ecranLogo = root.Q<VisualElement>("ecran-logo");
        ecranChoix = root.Q<VisualElement>("ecran-choix");

        root.Q<Button>("btn-etudiant").clicked += () => Charger(sceneEtudiant);
        root.Q<Button>("btn-enseignant").clicked += () => Charger(sceneEnseignant);

        ecranLogo.style.display = DisplayStyle.Flex;
        ecranChoix.style.display = DisplayStyle.None;
        StartCoroutine(AfficherChoix());
    }

    private IEnumerator AfficherChoix()
    {
        yield return new WaitForSeconds(dureeLogo);
        ecranLogo.style.display = DisplayStyle.None;
        ecranChoix.style.display = DisplayStyle.Flex;
    }

    private void Charger(string nomScene)
    {
        if (Application.CanStreamedLevelBeLoaded(nomScene))
            SceneManager.LoadScene(nomScene);
        else
            Debug.LogWarning($"La scène '{nomScene}' n'existe pas encore ou n'est pas dans Build Settings.");
    }
}