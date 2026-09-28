using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class S_Credits : MonoBehaviour
{
    [SerializeField] private GameObject panelLogo;
    [SerializeField] private GameObject panelChoix;
    [SerializeField] private float dureeLogo = 3f;

    private void Start()
    {
        panelLogo.SetActive(true);
        panelChoix.SetActive(false);
        StartCoroutine(AfficherChoix());
    }

    private IEnumerator AfficherChoix()
    {
        yield return new WaitForSeconds(dureeLogo);
        panelLogo.SetActive(false);
        panelChoix.SetActive(true);
    }

    public void OuvrirEtudiant()   => Charger("Parcours_Etudiant");
    public void OuvrirEnseignant() => Charger("Parcours_Enseignant");

    private void Charger(string nomScene)
    {
        if (Application.CanStreamedLevelBeLoaded(nomScene))
            SceneManager.LoadScene(nomScene);
        else
            Debug.LogWarning($"La scène '{nomScene}' n'existe pas encore ou n'est pas dans Build Settings.");
    }
}