using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Petites phrases dites par les intervieweurs autour des questions, pour que l'entrevue ressemble à une vraie :
//  - un accueil quand le candidat entre (ScenarioEntrevue) et un au revoir quand il repart ;
//  - une salutation avant la première question ;
//  - une courte réaction après chaque réponse ("Thank you.") avant la question suivante ;
//  - une phrase d'introduction avant une question de suivi (déclencheur) ;
//  - une conclusion à la fin.
// Les phrases sont dans StreamingAssets/interview_phrases.json (modifiables sans toucher au code).
// Si le fichier manque ou est illisible, on utilise les phrases ci-dessous.
//
// ===================== GUIDE POUR MODIFIER CE FICHIER =====================
// AJOUTER OU CHANGER DES PHRASES (sans programmer)
//  Ouvrir Assets/StreamingAssets/interview_phrases.json et modifier les listes. Chaque liste est un
//  tableau de phrases en anglais ; une phrase est choisie au hasard à chaque fois (jamais deux fois de suite
//  la même). Les noms des listes doivent rester exactement ceux de la classe Phrases ci-dessous.
//  Exemple :  "Acknowledgements": ["Thank you.", "Great, thank you.", "I see, thank you."]
//  Une liste vide ou absente du fichier reprend les phrases par défaut écrites dans Charger().
//
// QUI UTILISE QUELLE LISTE
//  Greetings        : avant la 1re question (EntrevueQuestions, via TexteParle)
//  Acknowledgements : avant la question suivante, si l'étudiant a répondu
//  NoAnswer         : avant la question suivante, si aucune réponse n'a été reconnue
//  FollowUps        : avant une question de suivi (déclencheur)
//  Closings         : conclusion après la dernière question (Conclusion)
//  Welcomes         : accueil pendant la scène d'entrée (ScenarioEntrevue, via Accueil)
//  Goodbyes         : au revoir pendant la scène de sortie (ScenarioEntrevue, via AuRevoir)
//  Repeats          : quand l'étudiant clique pour faire répéter la question (Repetition)
//
// AJOUTER UNE NOUVELLE LISTE (par le code)
//  1. Ajouter un champ List<string> dans Phrases (même nom que dans le JSON).
//  2. Lui donner une valeur par défaut dans Charger() et la ligne "liste vide -> défaut".
//  3. Ajouter une méthode publique qui retourne Choisir(Charger().NouvelleListe).
//
// PIÈGE
//  Le fichier est lu une seule fois (au premier appel) puis gardé en mémoire : après une modification
//  du JSON, il faut relancer le mode Play (ou l'application) pour voir les nouvelles phrases.
// ==========================================================================
public static class DialogueEntrevue
{
    // Structure du fichier JSON (JsonUtility exige [Serializable] et des champs publics du même nom)
    [Serializable]
    private class Phrases
    {
        public List<string> Greetings = new List<string>();
        public List<string> Acknowledgements = new List<string>();
        public List<string> NoAnswer = new List<string>();
        public List<string> FollowUps = new List<string>();
        public List<string> Closings = new List<string>();
        public List<string> Welcomes = new List<string>();   // entrée : l'intervieweur debout accueille le candidat
        public List<string> Goodbyes = new List<string>();   // sortie : on raccompagne le candidat
        public List<string> Repeats = new List<string>();    // l'étudiant demande de répéter la question
    }

    private static Phrases phrases;                                                          // phrases chargées (null avant le 1er appel)
    private static readonly Dictionary<List<string>, int> derniers = new Dictionary<List<string>, int>();   // dernier indice tiré par liste

    // Texte lu à voix haute pour une question (le texte affiché à l'écran reste la question seule).
    // On ajoute devant la question une petite phrase choisie selon la situation, par ordre de priorité :
    // 1re question -> Greetings ; question de suivi -> FollowUps ; pas de réponse -> NoAnswer ; sinon -> Acknowledgements.
    // Exemple : "Okay, thank you. Tell me about yourself."
    public static string TexteParle(string question, bool estSuivi, bool premiere, string reponsePrecedente)
    {
        Phrases p = Charger();
        string avant;
        if (premiere)
            avant = Choisir(p.Greetings);
        else if (estSuivi)
            avant = Choisir(p.FollowUps);
        else if (string.IsNullOrWhiteSpace(reponsePrecedente))
            avant = Choisir(p.NoAnswer);
        else
            avant = Choisir(p.Acknowledgements);

        return string.IsNullOrEmpty(avant) ? question : avant + " " + question;
    }

    public static string Conclusion()
    {
        return Choisir(Charger().Closings);
    }

    public static string Accueil()
    {
        return Choisir(Charger().Welcomes);
    }

    public static string AuRevoir()
    {
        return Choisir(Charger().Goodbyes);
    }

    public static string Repetition()
    {
        return Choisir(Charger().Repeats);
    }

    // Une phrase au hasard, jamais deux fois de suite la même
    private static string Choisir(List<string> liste)
    {
        if (liste == null || liste.Count == 0) return "";
        int i = UnityEngine.Random.Range(0, liste.Count);
        if (liste.Count > 1 && derniers.TryGetValue(liste, out int dernier) && dernier == i)
            i = (i + 1) % liste.Count;
        derniers[liste] = i;
        return liste[i];
    }

    // Lit interview_phrases.json une seule fois ; en cas de problème, les phrases par défaut ci-dessous
    // sont utilisées et un avertissement [Entrevue] est écrit dans la console (l'entrevue continue).
    private static Phrases Charger()
    {
        if (phrases != null) return phrases;

        Phrases defaut = new Phrases
        {
            Greetings = new List<string> { "Thank you for coming in today. Let's get started." },
            Acknowledgements = new List<string> { "Thank you.", "Okay, thank you.", "Great, thank you." },
            NoAnswer = new List<string> { "Okay." },
            FollowUps = new List<string> { "Interesting." },
            Closings = new List<string> { "That's all the questions we have for today. Thank you for your time. We'll contact you soon with our decision." },
            Welcomes = new List<string> { "Hello, welcome! Please, have a seat." },
            Goodbyes = new List<string> { "Thank you again. Have a nice day!" },
            Repeats = new List<string> { "Sure, let me repeat the question." }
        };

        try
        {
            string chemin = Path.Combine(Application.streamingAssetsPath, "interview_phrases.json");
            if (File.Exists(chemin))
            {
                Phrases lu = JsonUtility.FromJson<Phrases>(File.ReadAllText(chemin));
                if (lu != null)
                {
                    // Une liste vide ou absente dans le fichier garde les phrases par défaut
                    if (lu.Greetings == null || lu.Greetings.Count == 0) lu.Greetings = defaut.Greetings;
                    if (lu.Acknowledgements == null || lu.Acknowledgements.Count == 0) lu.Acknowledgements = defaut.Acknowledgements;
                    if (lu.NoAnswer == null || lu.NoAnswer.Count == 0) lu.NoAnswer = defaut.NoAnswer;
                    if (lu.FollowUps == null || lu.FollowUps.Count == 0) lu.FollowUps = defaut.FollowUps;
                    if (lu.Closings == null || lu.Closings.Count == 0) lu.Closings = defaut.Closings;
                    if (lu.Welcomes == null || lu.Welcomes.Count == 0) lu.Welcomes = defaut.Welcomes;
                    if (lu.Goodbyes == null || lu.Goodbyes.Count == 0) lu.Goodbyes = defaut.Goodbyes;
                    if (lu.Repeats == null || lu.Repeats.Count == 0) lu.Repeats = defaut.Repeats;
                    return phrases = lu;
                }
            }
            Debug.LogWarning("[Entrevue] interview_phrases.json introuvable : phrases par défaut.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Entrevue] interview_phrases.json illisible (" + e.Message + ") : phrases par défaut.");
        }
        return phrases = defaut;
    }
}
