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
public static class DialogueEntrevue
{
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

    private static Phrases phrases;
    private static readonly Dictionary<List<string>, int> derniers = new Dictionary<List<string>, int>();

    // Texte lu à voix haute pour une question (le texte affiché à l'écran reste la question seule)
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
