using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Forgotten password with a security question. The fields are added by code to the existing screens:
//  - Sign-up: "Security question" + "Answer" under the password fields.
//  - Login: a "Forgot your password?" link that opens a 2-step window
//      1) email  -> shows the student's question
//      2) answer + new password + confirm -> password changed
//  - My Account: a section to choose or change the question.
public static class RecuperationMotDePasse
{
    private const string NomChampQuestion = "ChampQuestionSecurite";
    private const string NomChampReponse = "ChampReponseSecurite";
    private const string TexteChoisir = "Choose a question...";

    private static readonly Color Bleu = new Color(0.09f, 0.47f, 0.79f);
    private static readonly Color Rouge = new Color(0.80f, 0.15f, 0.15f);
    private static readonly Color Vert = new Color(0.10f, 0.55f, 0.25f);

    private static readonly EtudiantAuthService service = new EtudiantAuthService();

    // ---------------------------------------------------------------- Sign-up

    public static void AjouterChampsInscription(VisualElement racine)
    {
        // Juste après "Confirm Password"
        TextField repere = racine.Q<TextField>("ChampConfirmation");
        VisualElement parent = repere.parent;
        int index = parent.IndexOf(repere) + 1;
        parent.Insert(index++, CreerEtiquette("Security question (to recover your password)", repere));
        parent.Insert(index++, CreerListeQuestions(repere));
        parent.Insert(index++, CreerEtiquette("Answer", repere));
        parent.Insert(index, CreerChamp(NomChampReponse, false, repere));
    }

    public static void LireChampsInscription(VisualElement racine, out string question, out string reponse)
    {
        question = QuestionChoisie(racine);
        reponse = racine.Q<TextField>(NomChampReponse).value;
    }

    public static void ViderChampsInscription(VisualElement racine)
    {
        racine.Q<DropdownField>(NomChampQuestion).value = TexteChoisir;
        racine.Q<TextField>(NomChampReponse).value = "";
    }

    private static string QuestionChoisie(VisualElement racine)
    {
        string valeur = racine.Q<DropdownField>(NomChampQuestion).value;
        return valeur == TexteChoisir ? "" : valeur;
    }

    // ---------------------------------------------------------------- Login

    public static void AjouterLienOublie(VisualElement racine)
    {
        TextField champMotDePasse = racine.Q<TextField>("ChampMotDePasse");
        Label lien = new Label("Forgot your password?") { name = "LienMotDePasseOublie" };
        lien.AddToClassList("lien-connexion");
        lien.style.color = Bleu;
        lien.style.marginTop = 4;
        lien.style.marginBottom = 6;
        lien.style.alignSelf = Align.FlexEnd;
        lien.RegisterCallback<ClickEvent>(evt => OuvrirFenetre(racine, champMotDePasse));
        champMotDePasse.parent.Insert(champMotDePasse.parent.IndexOf(champMotDePasse) + 1, lien);
    }

    private static void OuvrirFenetre(VisualElement racine, TextField modele)
    {
        racine.Q("FenetreMotDePasseOublie")?.RemoveFromHierarchy();

        // Fond qui couvre tout l'écran + carte blanche au centre
        VisualElement fond = new VisualElement { name = "FenetreMotDePasseOublie" };
        fond.style.position = Position.Absolute;
        fond.style.left = 0; fond.style.top = 0; fond.style.right = 0; fond.style.bottom = 0;
        fond.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
        fond.style.alignItems = Align.Center;
        fond.style.justifyContent = Justify.Center;

        VisualElement carte = new VisualElement();
        carte.style.width = 440;
        carte.style.backgroundColor = Color.white;
        carte.style.paddingTop = 22; carte.style.paddingBottom = 22;
        carte.style.paddingLeft = 26; carte.style.paddingRight = 26;
        Arrondir(carte, 10);
        fond.Add(carte);

        Label titre = new Label("Reset your password");
        titre.style.fontSize = 20;
        titre.style.unityFontStyleAndWeight = FontStyle.Bold;
        titre.style.color = new Color(0.07f, 0.16f, 0.29f);
        titre.style.marginBottom = 10;
        carte.Add(titre);

        Label consigne = Texte("Enter the email of your account.");
        consigne.style.marginBottom = 8;
        carte.Add(consigne);

        // Étape 1 : courriel (repris de l'écran de connexion)
        TextField courrielConnexion = racine.Q<TextField>("ChampCourriel");
        TextField courriel = CreerChamp("ChampCourrielOublie", false, modele);
        courriel.value = courrielConnexion.value;
        carte.Add(CreerEtiquette("Email", modele));
        carte.Add(courriel);

        // Étape 2 (cachée au début)
        VisualElement etape2 = new VisualElement();
        etape2.style.display = DisplayStyle.None;
        Label question = Texte("");
        question.style.unityFontStyleAndWeight = FontStyle.Bold;
        question.style.marginTop = 8;
        question.style.marginBottom = 4;
        TextField reponse = CreerChamp("ChampReponseOublie", false, modele);
        TextField nouveau = CreerChamp("ChampNouveauOublie", true, modele);
        TextField confirmation = CreerChamp("ChampConfirmationOublie", true, modele);
        etape2.Add(question);
        etape2.Add(CreerEtiquette("Your answer", modele));
        etape2.Add(reponse);
        etape2.Add(CreerEtiquette("New password (at least " + EtudiantAuthService.MinimumPasswordLength + " characters)", modele));
        etape2.Add(nouveau);
        etape2.Add(CreerEtiquette("Confirm the new password", modele));
        etape2.Add(confirmation);
        carte.Add(etape2);

        Label message = Texte("");
        message.style.marginTop = 8;
        carte.Add(message);

        VisualElement boutons = new VisualElement();
        boutons.style.flexDirection = FlexDirection.Row;
        boutons.style.justifyContent = Justify.FlexEnd;
        boutons.style.marginTop = 14;
        Button annuler = new Button(fond.RemoveFromHierarchy) { text = "Cancel" };
        Button suivant = new Button { text = "Next" };
        suivant.style.backgroundColor = Bleu;
        suivant.style.color = Color.white;
        suivant.style.paddingLeft = 14; suivant.style.paddingRight = 14;
        suivant.style.paddingTop = 6; suivant.style.paddingBottom = 6;
        Arrondir(suivant, 6);
        boutons.Add(annuler);
        boutons.Add(suivant);
        carte.Add(boutons);

        string courrielTrouve = null;
        bool termine = false;
        suivant.clicked += () =>
        {
            if (termine)
            {
                fond.RemoveFromHierarchy();
                return;
            }

            if (courrielTrouve == null)
            {
                // Étape 1 : trouver la question
                if (string.IsNullOrWhiteSpace(courriel.value)) { Ecrire(message, "Enter your email.", true); return; }
                string q = service.QuestionDe(courriel.value);
                if (string.IsNullOrEmpty(q))
                {
                    Ecrire(message, "No security question was found for this email. If you have an account, ask your teacher for help.", true);
                    return;
                }
                courrielTrouve = courriel.value.Trim();
                courriel.SetEnabled(false);
                question.text = q;
                consigne.text = "Answer your security question, then choose a new password.";
                etape2.style.display = DisplayStyle.Flex;
                suivant.text = "Change password";
                Ecrire(message, "", false);
                return;
            }

            // Étape 2 : vérifier la réponse et changer le mot de passe
            if (nouveau.value != confirmation.value) { Ecrire(message, "Passwords do not match.", true); return; }
            string erreur = service.ReinitialiserMotDePasse(courrielTrouve, reponse.value, nouveau.value);
            if (erreur != null) { Ecrire(message, erreur, true); return; }

            termine = true;
            etape2.style.display = DisplayStyle.None;
            annuler.style.display = DisplayStyle.None;
            consigne.text = "Your password has been changed. You can now log in with the new one.";
            Ecrire(message, "", false);
            suivant.text = "Back to login";
            courrielConnexion.value = courrielTrouve;
            racine.Q<TextField>("ChampMotDePasse").value = "";
        };

        racine.Add(fond);
    }

    // ---------------------------------------------------------------- My Account

    // Section "Security question" sous les boutons du mot de passe (créée la première fois).
    public static void AjouterSectionCompte(VisualElement racine)
    {
        VisualElement section = racine.Q("SectionQuestionSecurite");
        if (section == null)
            section = CreerSectionCompte(racine);

        Ecrire(section.Q<Label>("MessageQuestionSecurite"), "", false);
        MettreAJourEtat(section);
    }

    private static VisualElement CreerSectionCompte(VisualElement racine)
    {
        Button changer = racine.Q<Button>("BoutonChangerMotDePasse");
        Button voir = racine.Q<Button>("BoutonVoirMotDePasse");
        TextField modele = racine.Q<TextField>("ChampNouveauMotDePasse");
        VisualElement rangeeBoutons = changer.parent;

        VisualElement section = new VisualElement { name = "SectionQuestionSecurite" };
        section.style.marginTop = 18;
        section.style.width = Length.Percent(100);

        Label titre = new Label("Security question");
        titre.AddToClassList("panneau-titre");
        titre.style.marginBottom = 4;
        section.Add(titre);

        Label etat = Texte("");
        etat.name = "EtatQuestionSecurite";
        etat.AddToClassList("etiquette-champ");
        etat.style.marginBottom = 10;
        section.Add(etat);

        section.Add(CreerEtiquette("Question", modele));
        section.Add(CreerListeQuestions(modele));
        section.Add(CreerEtiquette("Answer", modele));
        TextField champReponse = CreerChamp("ChampReponseCompte", false, modele);
        section.Add(champReponse);
        section.Add(CreerEtiquette("Current password", modele));
        TextField champMotDePasse = CreerChamp("ChampMotDePasseQuestion", true, modele);
        section.Add(champMotDePasse);

        Label message = Texte("");
        message.name = "MessageQuestionSecurite";
        message.style.marginTop = 4;

        Button enregistrer = new Button { text = "Save security question" };
        enregistrer.AddToClassList("bouton");
        enregistrer.style.marginTop = 4;
        enregistrer.style.alignSelf = Align.FlexStart;
        enregistrer.clicked += () =>
        {
            string erreur = service.DefinirQuestionSecurite(SessionEtudiant.Id, champMotDePasse.value, QuestionChoisie(section), champReponse.value);
            if (erreur != null) { Ecrire(message, erreur, true); return; }

            champReponse.value = "";
            champMotDePasse.value = "";
            Ecrire(message, "Security question saved.", false);
            MettreAJourEtat(section);
        };
        section.Add(enregistrer);
        section.Add(message);

        // "Update password" et "Show passwords" : même taille que "Save security question"
        foreach (Button b in new[] { changer, voir })
        {
            b.style.height = 38;
            b.style.flexShrink = 0;
            b.style.paddingTop = 0; b.style.paddingBottom = 0;
            b.style.paddingLeft = 18; b.style.paddingRight = 18;
            b.style.fontSize = 14;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.unityTextAlign = TextAnchor.MiddleCenter;
            Arrondir(b, 8);
        }
        rangeeBoutons.style.flexShrink = 0;
        rangeeBoutons.style.minHeight = 38;
        rangeeBoutons.style.marginBottom = 8;

        // Sous la rangée de boutons (pas dedans : elle est horizontale)
        rangeeBoutons.parent.Insert(rangeeBoutons.parent.IndexOf(rangeeBoutons) + 1, section);
        return section;
    }

    private static void MettreAJourEtat(VisualElement section)
    {
        Label etat = section.Q<Label>("EtatQuestionSecurite");
        DropdownField liste = section.Q<DropdownField>(NomChampQuestion);
        string actuelle = service.QuestionDe(SessionEtudiant.Id);
        if (string.IsNullOrEmpty(actuelle))
        {
            etat.text = "You have no security question yet. Choose one: it lets you reset your password if you forget it.";
            etat.style.color = Rouge;
            liste.value = TexteChoisir;
        }
        else
        {
            etat.text = "Current question: " + actuelle;
            etat.style.color = new Color(0.28f, 0.33f, 0.41f);
            liste.value = Array.IndexOf(EtudiantAuthService.QuestionsSecurite, actuelle) >= 0 ? actuelle : TexteChoisir;
        }
    }

    // ---------------------------------------------------------------- Helpers

    private static DropdownField CreerListeQuestions(VisualElement modele)
    {
        var choix = new List<string> { TexteChoisir };
        choix.AddRange(EtudiantAuthService.QuestionsSecurite);
        DropdownField liste = new DropdownField(choix, 0) { name = NomChampQuestion };
        CopierClasses(modele, liste);
        liste.style.height = 40;
        liste.style.marginBottom = 14;
        liste.style.maxWidth = 420;

        // Même look que les champs texte
        VisualElement entree = liste.Q(className: "unity-base-popup-field__input");
        Color bordure = new Color(0.780f, 0.816f, 0.878f);
        entree.style.backgroundColor = new Color(0.976f, 0.980f, 0.988f);
        entree.style.color = new Color(0.110f, 0.216f, 0.420f);
        entree.style.borderTopWidth = 1; entree.style.borderBottomWidth = 1;
        entree.style.borderLeftWidth = 1; entree.style.borderRightWidth = 1;
        entree.style.borderTopColor = bordure; entree.style.borderBottomColor = bordure;
        entree.style.borderLeftColor = bordure; entree.style.borderRightColor = bordure;
        entree.style.paddingLeft = 12;
        entree.style.fontSize = 14;
        Arrondir(entree, 8);
        return liste;
    }

    private static TextField CreerChamp(string nom, bool motDePasse, VisualElement modele)
    {
        TextField champ = new TextField { name = nom, isPasswordField = motDePasse };
        CopierClasses(modele, champ);
        return champ;
    }

    // Reprend les classes de l'étiquette placée juste avant le champ modèle (même look)
    private static Label CreerEtiquette(string texte, VisualElement champModele)
    {
        Label etiquette = Texte(texte);
        etiquette.AddToClassList("etiquette-champ");
        int i = champModele.parent.IndexOf(champModele);
        if (i > 0 && champModele.parent[i - 1] is Label avant)
            foreach (string c in avant.GetClasses())
                etiquette.AddToClassList(c);
        return etiquette;
    }

    private static Label Texte(string texte)
    {
        Label label = new Label(texte);
        label.style.whiteSpace = WhiteSpace.Normal;
        return label;
    }

    private static void CopierClasses(VisualElement source, VisualElement cible)
    {
        foreach (string c in source.GetClasses())
            if (!c.StartsWith("unity-"))
                cible.AddToClassList(c);
    }

    private static void Arrondir(VisualElement e, float r)
    {
        e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
        e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
    }

    private static void Ecrire(Label label, string texte, bool erreur)
    {
        label.text = texte;
        label.style.color = erreur ? Rouge : Vert;
    }
}
