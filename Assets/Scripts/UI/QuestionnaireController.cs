using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// "Questionnaires" page of a level: list, create, edit, delete, and open the interview flow editor.
public class QuestionnaireController : MonoBehaviour
{
    private VisualElement grid;
    private NavigationController navigation;
    private QuestionFlowController flowEditor;
    private readonly QuestionnaireService service = new QuestionnaireService();
    private S_Niveau currentLevel;

    public void Initialize(VisualElement root, NavigationController navigation)
    {
        this.navigation = navigation;
        grid = root.Q<VisualElement>("questionnaires-grid");

        Button back = root.Q<Button>("back-to-dashboard-button");
        if (back != null)
            back.clicked += navigation.ShowLevelsPage;

        flowEditor = new QuestionFlowController(root, navigation, onBack: () => LoadQuestionnaires(currentLevel));
    }

    public void LoadQuestionnaires(S_Niveau level)
    {
        currentLevel = level;
        navigation.ShowQuestionnaires(level.Nom);
        navigation.ConfigureHeaderButton("+ Add Questionnaire", OpenCreateForm);

        grid.Clear();
        List<S_Questionnaire> questionnaires = service.GetQuestionnairesByLevel(level.IdNiveau);
        for (int i = 0; i < questionnaires.Count; i++)
        {
            S_Questionnaire q = questionnaires[i];
            grid.Add(Cards.Questionnaire(q, i + 1, service.GetQuestionCountByQuestionnaire(q.IdQuestionnaire),
                onOpen: () => flowEditor.Open(currentLevel, q),
                onEdit: () => OpenEditForm(q),
                onDelete: () => ConfirmDelete(q)));
        }

        if (questionnaires.Count == 0)
            grid.Add(UI.EmptyState("No questionnaires yet",
                "Create a questionnaire to organize the interview questions for this level.",
                "+ Create your first questionnaire", OpenCreateForm));
    }

    private void OpenCreateForm()
    {
        Modal.Open("New questionnaire", new List<string> { "Title", "Description" }, null,
            values =>
            {
                string error = ReadForm(values, out string title, out string description);
                if (error != null)
                    return error;
                if (!service.AddQuestionnaire(title, description, currentLevel.IdNiveau))
                    return "The questionnaire could not be created. Please try again.";
                LoadQuestionnaires(currentLevel);
                return null;
            });
    }

    private void OpenEditForm(S_Questionnaire questionnaire)
    {
        var current = new Dictionary<string, string>
        {
            { "Title", questionnaire.Titre },
            { "Description", questionnaire.Description }
        };
        Modal.Open("Edit questionnaire", new List<string> { "Title", "Description" }, current,
            values =>
            {
                string error = ReadForm(values, out string title, out string description);
                if (error != null)
                    return error;
                if (!service.UpdateQuestionnaire(questionnaire.IdQuestionnaire, title, description))
                    return "The changes could not be saved. Please try again.";
                LoadQuestionnaires(currentLevel);
                return null;
            });
    }

    private static string ReadForm(Dictionary<string, string> values, out string title, out string description)
    {
        values.TryGetValue("Title", out title);
        values.TryGetValue("Description", out description);
        title = title?.Trim();
        description = description ?? string.Empty;
        return string.IsNullOrWhiteSpace(title) ? "Enter a questionnaire title before saving." : null;
    }

    // A questionnaire used by student submissions can't be deleted (the service checks it too).
    private void ConfirmDelete(S_Questionnaire questionnaire)
    {
        int submissions = service.CountStudentSubmissions(questionnaire.IdQuestionnaire);
        if (submissions > 0)
        {
            Modal.Message("Can't delete: " + UI.Count(submissions, "student submission") + " use it");
            return;
        }

        Modal.Open("Delete '" + questionnaire.Titre + "'?", new List<string>(), null,
            values =>
            {
                string error = service.TryDeleteQuestionnaire(questionnaire.IdQuestionnaire);
                if (error == null)
                    LoadQuestionnaires(currentLevel);
                return error;
            },
            "Delete");
    }
}
