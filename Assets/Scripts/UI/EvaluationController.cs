using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class EvaluationController : MonoBehaviour
{
    private NavigationController navigationController;
    private LevelService levelService;
    private EvaluationService evaluationService; // Ton nouveau service d'évaluation

    // Éléments de l'Écran 1 (Niveaux)
    private VisualElement evalLevelsGrid;

    // Éléments de l'Écran 2 (Étudiants)
    private VisualElement evalStudentsGrid;
    private Button backToLevelsBtn;

    public void Initialize(VisualElement root, NavigationController nav)
    {
        navigationController = nav;
        levelService = new LevelService();
        evaluationService = new EvaluationService();

        // 1. Liaison de l'Écran 1 (Choix du niveau)
        evalLevelsGrid = root.Q<VisualElement>("eval-levels-grid");

        // 2. Liaison de l'Écran 2 (Liste des étudiants)
        evalStudentsGrid = root.Q<VisualElement>("eval-students-grid");
        backToLevelsBtn = root.Q<Button>("back-to-eval-levels-button");

        // Attachement du bouton de retour arrière de l'Écran 2
        if (backToLevelsBtn != null)
        {
            backToLevelsBtn.clicked += () => navigationController.ShowEvaluationsPage();
        }
    }

    // Appelée par le NavigationController lors de l'accès à l'onglet Evaluations (Écran 1)
    public void LoadEvaluationLevels()
    {
        if (evalLevelsGrid == null) return;
        evalLevelsGrid.Clear();

        // Récupérer tous les niveaux de ta base de données SQLite
        List<S_Niveau> levels = levelService.GetLevels();

        foreach (var level in levels)
        {
            // Récupère le vrai nombre d'étudiants importés pour ce niveau précis depuis SQLite
            List<EvaluationRecord> studentSubmissions = evaluationService.GetEvaluationsByLevel(level.IdNiveau);

            // Génération de la carte propre via la Factory
            VisualElement card = EvalLevelCardFactory.Create(
                level,
                studentSubmissions.Count,
                onOpen: () => OpenLevelSubmissions(level, studentSubmissions)
            );

            evalLevelsGrid.Add(card);
        }
    }

    // Passage à l'Écran 2 : Liste des étudiants du niveau sélectionné
    private void OpenLevelSubmissions(S_Niveau level, List<EvaluationRecord> submissions)
    {
        // 1. Demande au routeur de masquer l'Écran 1 et d'afficher l'Écran 2
        navigationController.ShowEvaluationStudentsList(level.Nom);

        if (evalStudentsGrid == null) return;
        evalStudentsGrid.Clear();

        // 2. Générer la liste des étudiants à l'écran
        foreach (var student in submissions)
        {
            Button studentRow = new Button();
            studentRow.text = $"{(student.EstCorrige ? "🟢 Graded" : "⚪ Pending")} - {student.NomComplet}";
            studentRow.style.height = 40;
            studentRow.style.marginTop = 6;
            studentRow.style.backgroundColor = Color.white;
            studentRow.style.unityTextAlign = TextAnchor.MiddleLeft;
            studentRow.style.paddingLeft = 14;

            // Étape future : Clic sur l'étudiant pour ouvrir l'Écran 3 (Correction Workspace)
            studentRow.clicked += () => OpenStudentWorkspace(student);

            evalStudentsGrid.Add(studentRow);
        }
    }

    private void OpenStudentWorkspace(EvaluationRecord student)
    {
        // 3. Passage à l'Écran 3 (L'espace de travail scindé final)
        navigationController.ShowEvaluationWorkspace(student.NomComplet);

        // TODO : Charger la vidéo et les scores de l'étudiant sélectionné ici !
    }
}
