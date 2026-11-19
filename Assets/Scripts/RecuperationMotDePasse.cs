using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Forgotten password with a security question.
// Everything is built by code: no change needed in Connexion.uxml, Inscription.uxml or MonCompte.uxml.
//  - Sign-up: adds "Security question" + "Answer" under the password fields.
//  - Login: adds a "Forgot your password?" link that opens a 2-step window
//      1) email  -> shows the student's question
//      2) answer + new password + confirm -> password changed
//  - My Account: a section to choose or change the question (for accounts created before this feature).
public static class RecuperationMotDePasse
{
    public const string NomChampQuestion = "ChampQuestionSecurite";
    public const string NomChampReponse = "ChampReponseSecurite";
    private const string TexteChoisir = "Choose a question...";

    private static readonly Color Bleu = new Color(0.09f, 0.47f, 0.79f);
    private static readonly Color Rouge = new Color(0.80f, 0.15f, 0.15f);
    private static readonly Color Vert = new Color(0.10f, 0.55f, 0.25f);

    // ---------------------------------------------------------------- Sign-up

    public static void AjouterChampsInscription(VisualElement racine)
    {
        if (racine == null || racine.Q<DropdownField>(NomChampQuestion) != null)
            return;

        // On se place juste après le dernier champ mot de passe (confirmation si elle existe)
        TextField repere = racine.Q<TextField>("ChampConfirmation") ?? racine.Q<TextField>("ChampMotDePasse");
        if (repere == null || repere.parent == null)
            return;

        VisualElement parent = repere.parent;
        int index = parent.IndexOf(repere) + 1;

        Label etiquetteQuestion = CreerEtiquette("Security question (to recover your password)", repere);
        DropdownField question = CreerListeQuestions(repere);
        Label etiquetteReponse = CreerEtiquette("Answer", repere);
        TextField reponse = CreerChamp(NomChampReponse, false, repere);

        parent.Insert(index++, etiquetteQuestion);
        parent.Insert(index++, question);
        parent.Insert(index++, etiquetteReponse);
        parent.Insert(index, reponse);
    }

    /// <summary>Reads the 2 sign-up fields. Question = null if the fields are missing.</summary>
    public static void LireChampsInscription(VisualElement racine, out string question, out string reponse)
    {
        question = null;
        reponse = null;
        DropdownField liste = racine == null ? null : racine.Q<DropdownField>(NomChampQuestion);
        TextField champ = racine == null ? null : racine.Q<TextField>(NomChampReponse);
        if (liste == null || champ == null)
            return;
        question = liste.value == TexteChoisir ? string.Empty : liste.value;
        reponse = champ.value;
    }

    public static void ViderChampsInscription(VisualElement racine)
    {
        DropdownField liste = racine == null ? null : racine.Q<DropdownField>(NomChampQuestion);
        if (liste != null) liste.value = TexteChoisir;
        TextField champ = racine == null ? null : racine.Q<TextField>(NomChampReponse);
        if (champ != null) champ.value = string.Empty;
    }

    // ---------------------------------------------------------------- Login

    public static void AjouterLienOublie(VisualElement racine, Func<EtudiantAuthService> auth)
    {
        if (racine == null || racine.Q<Label>("LienMotDePasseOublie") != null)
            return;

        TextField champMotDePasse = racine.Q<TextField>("ChampMotDePasse");
        if (champMotDePasse == null || champMotDePasse.parent == null)
            return;

        Label lien = new Label("Forgot your password?");
        lien.name = "LienMotDePasseOublie";
        lien.AddToClassList("lien-connexion");
        lien.style.color = Bleu;
        lien.style.marginTop = 4;
        lien.style.marginBottom = 6;
        lien.style.alignSelf = Align.FlexEnd;
        lien.RegisterCallback<ClickEvent>(evt => OuvrirFenetre(racine, auth, champMotDePasse));

        VisualElement parent = champMotDePasse.parent;
        parent.Insert(parent.IndexOf(champMotDePasse) + 1, lien);
    }

    private static void OuvrirFenetre(VisualElement racine, Func<EtudiantAuthService> auth, TextField modele)
    {
        VisualElement ancienne = racine.Q<VisualElement>("FenetreMotDePasseOublie");
        if (ancienne != null)
            ancienne.RemoveFromHierarchy();

        // Fond qui couvre tout l'écran
        VisualElement fond = new VisualElement();
        fond.name = "FenetreMotDePasseOublie";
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

        Label consigne = new Label("Enter the email of your account.");
        consigne.style.whiteSpace = WhiteSpace.Normal;
        consigne.style.marginBottom = 8;
        carte.Add(consigne);

        // Étape 1
        TextField courriel = CreerChamp("ChampCourrielOublie", false, modele);
        TextField courrielConnexion = racine.Q<TextField>("ChampCourriel");
        if (courrielConnexion != null) courriel.value = courrielConnexion.value;
        carte.Add(CreerEtiquette("Email", modele));
        carte.Add(courriel);

        // Étape 2 (cachée au début)
        VisualElement etape2 = new VisualElement();
        etape2.style.display = DisplayStyle.None;
        Label question = new Label();
        question.style.unityFontStyleAndWeight = FontStyle.Bold;
        question.style.whiteSpace = WhiteSpace.Normal;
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

        Label message = new Label();
        message.style.whiteSpace = WhiteSpace.Normal;
        message.style.marginTop = 8;
        carte.Add(message);

        VisualElement boutons = new VisualElement();
        boutons.style.flexDirection = FlexDirection.Row;
        boutons.style.justifyContent = Justify.FlexEnd;
        boutons.style.marginTop = 14;
        Button annuler = new Button(() => fond.RemoveFromHierarchy()) { text = "Cancel" };
        Button suivant = new Button { text = "Next" };
        StyliserBouton(suivant);
        boutons.Add(annuler);
        boutons.Add(suivant);
        carte.Add(boutons);

        string courrielTrouve = null;
        bool termine = false;

        suivant.clicked += () =>
        {
            EtudiantAuthService service = auth == null ? null : auth();
            if (service == null) { Ecrire(message, "Database unavailable.", true); return; }

            if (termine) { fond.RemoveFromHierarchy(); return; }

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
                Ecrire(message, string.Empty, false);
                return;
            }

            // Étape 2 : vérifier la réponse et changer le mot de passe
            if (nouveau.value != confirmation.value) { Ecrire(message, "Passwords do not match.", true); return; }
            string erreur = service.ReinitialiserMotDePasse(courrielTrouve, reponse.value, nouveau.value);
            if (erreur != string.Empty) { Ecrire(message, erreur, true); return; }

            termine = true;
            etape2.style.display = DisplayStyle.None;
            consigne.text = "Your password has been changed. You can now log in with the new one.";
            Ecrire(message, string.Empty, false);
            annuler.style.display = DisplayStyle.None;
            suivant.text = "Back to login";
            if (courrielConnexion != null) courrielConnexion.value = courrielTrouve;
            TextField motDePasseConnexion = racine.Q<TextField>("ChampMotDePasse");
            if (motDePasseConnexion != null) motDePasseConnexion.value = string.Empty;
        };

        racine.Add(fond);
    }

    // ---------------------------------------------------------------- My Account

    public static void AjouterSectionCompte(VisualElement racine, Func<EtudiantAuthService> auth, Func<int> idEtudiant)
    {
        if (racine == null)
            return;

        VisualElement section = racine.Q<VisualElement>("SectionQuestionSecurite");
        if (section == null)
        {
            Button repere = racine.Q<Button>("BoutonChangerMotDePasse");
            TextField modele = racine.Q<TextField>("ChampNouveauMotDePasse");
            if (repere == null || repere.parent == null)
                return;

            section = new VisualElement();
            section.name = "SectionQuestionSecurite";
            section.style.marginTop = 18;

            Label titre = new Label("Security question");
            titre.style.fontSize = 16;
            titre.style.unityFontStyleAndWeight = FontStyle.Bold;
            titre.style.marginBottom = 2;
            section.Add(titre);

            Label etat = new Label();
            etat.name = "EtatQuestionSecurite";
            etat.style.whiteSpace = WhiteSpace.Normal;
            etat.style.marginBottom = 6;
            section.Add(etat);

            section.Add(CreerEtiquette("Question", modele));
            section.Add(CreerListeQuestions(modele));
            section.Add(CreerEtiquette("Answer", modele));
            section.Add(CreerChamp("ChampReponseCompte", false, modele));
            section.Add(CreerEtiquette("Current password", modele));
            section.Add(CreerChamp("ChampMotDePasseQuestion", true, modele));

            Label message = new Label();
            message.name = "MessageQuestionSecurite";
            message.style.whiteSpace = WhiteSpace.Normal;
            message.style.marginTop = 4;

            Button enregistrer = new Button { text = "Save security question" };
            enregistrer.style.marginTop = 8;
            StyliserBouton(enregistrer);
            enregistrer.clicked += () =>
            {
                EtudiantAuthService service = auth == null ? null : auth();
                if (service == null) { Ecrire(message, "Database unavailable.", true); return; }

                DropdownField liste = section.Q<DropdownField>(NomChampQuestion);
                TextField champReponse = section.Q<TextField>("ChampReponseCompte");
                TextField champMdp = section.Q<TextField>("ChampMotDePasseQuestion");
                string q = liste.value == TexteChoisir ? string.Empty : liste.value;

                string erreur = service.DefinirQuestionSecurite(idEtudiant(), champMdp.value, q, champReponse.value);
                if (erreur != string.Empty) { Ecrire(message, erreur, true); return; }

                champReponse.value = string.Empty;
                champMdp.value = string.Empty;
                Ecrire(message, "Security question saved.", false);
                MettreAJourEtat(section, service, idEtudiant());
            };
            section.Add(enregistrer);
            section.Add(message);

            VisualElement parent = repere.parent;
            int apres = parent.IndexOf(repere) + 1;
            Label messageMdp = racine.Q<Label>("MessageMotDePasse");
            if (messageMdp != null && messageMdp.parent == parent && parent.IndexOf(messageMdp) >= apres)
                apres = parent.IndexOf(messageMdp) + 1;
            parent.Insert(apres, section);
        }

        Label msg = section.Q<Label>("MessageQuestionSecurite");
        if (msg != null) Ecrire(msg, string.Empty, false);
        MettreAJourEtat(section, auth == null ? null : auth(), idEtudiant());
    }

    private static void MettreAJourEtat(VisualElement section, EtudiantAuthService service, int id)
    {
        Label etat = section.Q<Label>("EtatQuestionSecurite");
        DropdownField liste = section.Q<DropdownField>(NomChampQuestion);
        string actuelle = service == null ? null : service.QuestionDe(id);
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
        List<string> choix = new List<string> { TexteChoisir };
        choix.AddRange(EtudiantAuthService.QuestionsSecurite);
        DropdownField liste = new DropdownField(choix, 0);
        liste.name = NomChampQuestion;
        CopierClasses(modele, liste);
        return liste;
    }

    private static TextField CreerChamp(string nom, bool motDePasse, VisualElement modele)
    {
        TextField champ = new TextField();
        champ.name = nom;
        champ.isPasswordField = motDePasse;
        CopierClasses(modele, champ);
        if (modele == null)
            champ.AddToClassList("champ");
        return champ;
    }

    private static Label CreerEtiquette(string texte, VisualElement champModele)
    {
        Label etiquette = new Label(texte);
        etiquette.AddToClassList("etiquette-champ");
        etiquette.style.whiteSpace = WhiteSpace.Normal;
        // Reprend les classes de l'étiquette placée juste avant le champ modèle (même look)
        if (champModele != null && champModele.parent != null)
        {
            int i = champModele.parent.IndexOf(champModele);
            if (i > 0 && champModele.parent[i - 1] is Label avant)
                foreach (string c in avant.GetClasses())
                    etiquette.AddToClassList(c);
        }
        return etiquette;
    }

    private static void CopierClasses(VisualElement source, VisualElement cible)
    {
        if (source == null)
            return;
        foreach (string c in source.GetClasses())
            if (!c.StartsWith("unity-"))
                cible.AddToClassList(c);
    }

    private static void StyliserBouton(Button bouton)
    {
        bouton.style.backgroundColor = Bleu;
        bouton.style.color = Color.white;
        bouton.style.paddingLeft = 14; bouton.style.paddingRight = 14;
        bouton.style.paddingTop = 6; bouton.style.paddingBottom = 6;
        Arrondir(bouton, 6);
    }

    private static void Arrondir(VisualElement e, float r)
    {
        e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
        e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
    }

    private static void Ecrire(Label label, string texte, bool erreur)
    {
        if (label == null) return;
        label.text = texte;
        label.style.color = erreur ? Rouge : Vert;
    }
}
