using System;
using System.Collections.Generic;
using UnityEngine;

// Content of student_info.json, the file the STUDENT path puts in the submission .zip (ExportController)
// and the teacher path reads at import (ImportService). Both sides use these classes: don't rename the fields.

[Serializable]
public class S_StudentMetadata
{
    public string Nom;
    public string Prenom;
    public string Courriel;
    public int IdNiveau;                 // level id in the teacher's database (comes from the exam .zip)
    public string NomNiveau;
    public string NameNiveau;
    public string LevelName;
    public int IdQuestionnaire;          // questionnaire id in the teacher's database
    public string NameQuestionnaire;
    public string DateSession;
    public List<S_TriggerLog> TriggersDetectes;
    public int IdGroupe;                 // group chosen by the student (0 = none)
    public string NomGroupe;
    public int DureeSecondes;
    public List<S_QuestionPosee> QuestionsPosees;
    public List<S_TentativeEtudiant> Tentatives;
    public int FormatVersion = 2;        // version of this file (written by the student export)
}

[Serializable] public class S_TriggerLog { public int IdQuestion; public string MotCle; public int Points; }
[Serializable] public class S_QuestionPosee { public int IdQuestion; public string Texte; public bool EstSuivi; public string Reponse; public int NbRepetitions; public float SecondeDebut; }
[Serializable] public class S_TentativeEtudiant { public string DateTentative; public int DureeSecondes; public int NbMotsCles; public int PointsMotsCles; public bool EstRemise; }

// Interview details saved with a submission (EvaluationEtudiant.detailsEntrevue) and shown on the grading screen.
[Serializable]
public class S_DetailsEntrevue
{
    public int DureeSecondes;
    public int NbTentatives;             // attempts at this assignment, the submitted one included
    public List<S_QuestionPosee> Questions = new List<S_QuestionPosee>();

    public static string VersJson(S_StudentMetadata m)
    {
        var details = new S_DetailsEntrevue
        {
            DureeSecondes = m.DureeSecondes,
            NbTentatives = m.Tentatives != null ? m.Tentatives.Count : 0,
            Questions = m.QuestionsPosees ?? new List<S_QuestionPosee>()
        };
        return JsonUtility.ToJson(details);
    }

    public static S_DetailsEntrevue DepuisJson(string json)
    {
        return string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<S_DetailsEntrevue>(json);
    }
}
