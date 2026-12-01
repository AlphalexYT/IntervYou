using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Fait clignoter le curseur de TOUS les TextField du jeu (parcours étudiant ET enseignant).
// Rien à brancher : le script se crée tout seul au démarrage et écoute le focus sur chaque UIDocument.
//  - Champ sur fond foncé (ex. thème .nuit) : curseur BLANC.
//  - Champ sur fond clair : on garde la couleur du curseur (sinon il serait invisible).
//  - Le curseur reste visible pendant qu'on tape, puis recommence à clignoter.
public class CurseurClignotant : MonoBehaviour
{
    private const float DemiPeriode = 0.5f;          // 0,5 s visible, 0,5 s caché
    private const float IntervalleRecherche = 1f;    // cherche les nouveaux UIDocument chaque seconde

    private static CurseurClignotant instance;

    private readonly HashSet<IPanel> panneauxBranches = new HashSet<IPanel>();
    private float prochaineRecherche;

    private TextField champActif;
    private Color couleurOrigine;   // couleur du curseur avant qu'on y touche (remise à la sortie du champ)
    private Color couleurCurseur;   // couleur affichée quand le curseur est visible
    private float debut;            // moment où le cycle visible/caché a recommencé
    private bool dernierEtatVisible;

    // ---------------- Création automatique ----------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Creer()
    {
        if (instance != null) return;

        GameObject objet = new GameObject("[CurseurClignotant]");
        DontDestroyOnLoad(objet);
        instance = objet.AddComponent<CurseurClignotant>();
    }

    // ---------------- Boucle ----------------

    [Obsolete]
    private void Update()
    {
        if (Time.unscaledTime >= prochaineRecherche)
        {
            prochaineRecherche = Time.unscaledTime + IntervalleRecherche;
            BrancherPanneaux();
        }

        if (champActif == null) return;

        // Le champ a disparu (changement de scène, élément retiré)
        if (champActif.panel == null)
        {
            champActif = null;
            return;
        }

        bool visible = ((Time.unscaledTime - debut) % (DemiPeriode * 2f)) < DemiPeriode;
        Color couleur = visible ? couleurCurseur : new Color(couleurCurseur.r, couleurCurseur.g, couleurCurseur.b, 0f);

        
        // On réapplique à chaque image : un changement de style (ex. :focus) peut remettre la couleur du USS
        champActif.textSelection.cursorColor = couleur;

        if (visible != dernierEtatVisible)
        {
            dernierEtatVisible = visible;
            Redessiner(champActif);
        }
    }

    // ---------------- Branchement sur les panneaux UI ----------------

    // Tous les UIDocument d'un même PanelSettings partagent un panneau : on écoute le panneau entier
    private void BrancherPanneaux()
    {
        foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
        {
            if (doc == null || doc.rootVisualElement == null) continue;

            IPanel panneau = doc.rootVisualElement.panel;
            if (panneau == null || panneauxBranches.Contains(panneau)) continue;

            panneauxBranches.Add(panneau);
            VisualElement racine = panneau.visualTree;
            racine.RegisterCallback<FocusInEvent>(SurFocusIn, TrickleDown.TrickleDown);
            racine.RegisterCallback<FocusOutEvent>(SurFocusOut, TrickleDown.TrickleDown);
            racine.RegisterCallback<KeyDownEvent>(SurTouche, TrickleDown.TrickleDown);
        }
    }

    [Obsolete]
    private void SurFocusIn(FocusInEvent evt)
    {
        TextField champ = TrouverChamp(evt.target as VisualElement);
        if (champ == null || champ == champActif) return;

        Restaurer();

        champActif = champ;
        couleurOrigine = champ.textSelection.cursorColor;
        couleurCurseur = FondFonce(champ) ? Color.white : CouleurVisible(couleurOrigine);
        RecommencerCycle();
    }

    private void SurFocusOut(FocusOutEvent evt)
    {
        TextField champ = TrouverChamp(evt.target as VisualElement);
        if (champ != null && champ == champActif)
        {
            Restaurer();
            champActif = null;
        }
    }

    // Pendant qu'on tape, le curseur reste visible
    private void SurTouche(KeyDownEvent evt)
    {
        if (champActif != null)
            RecommencerCycle();
    }

    // ---------------- Outils ----------------

    private void RecommencerCycle()
    {
        debut = Time.unscaledTime;
        dernierEtatVisible = false;   // force un redessin à la prochaine image
    }

    // Remet la couleur d'origine du curseur sur le champ qu'on quitte
    private void Restaurer()
    {
        if (champActif == null) return;
        champActif.textSelection.cursorColor = couleurOrigine;
        Redessiner(champActif);
    }

    private static TextField TrouverChamp(VisualElement element)
    {
        if (element == null) return null;
        return element as TextField ?? element.GetFirstAncestorOfType<TextField>();
    }

    // Le fond de la zone de saisie est-il foncé ?
    private static bool FondFonce(TextField champ)
    {
        VisualElement zone = champ.Q(className: "unity-base-text-field__input") ?? champ;
        Color fond = zone.resolvedStyle.backgroundColor;
        if (fond.a < 0.1f) return false;   // fond transparent : on ne devine pas

        float luminosite = 0.299f * fond.r + 0.587f * fond.g + 0.114f * fond.b;
        return luminosite < 0.5f;
    }

    // Si la couleur d'origine est transparente, on prend une couleur visible
    private static Color CouleurVisible(Color c)
    {
        return c.a < 0.1f ? new Color(0.11f, 0.22f, 0.42f, 1f) : c;
    }

    // Le curseur est dessiné par l'élément texte interne du champ
    private static void Redessiner(TextField champ)
    {
        champ.MarkDirtyRepaint();
        VisualElement zone = champ.Q(className: "unity-base-text-field__input") ?? champ;   // pas le Label du champ
        zone.MarkDirtyRepaint();
        TextElement texte = zone.Q<TextElement>();
        if (texte != null) texte.MarkDirtyRepaint();
    }
}
