#if UNITY_EDITOR
// TEMPORARY editor-only tool: runs the questionnaire-workspace scenario in Play Mode through the real UI
// (events dispatched to the real buttons, rows and fields), checks the database after each action and saves
// Game-view screenshots. Only runs when Temp/qf_capture_request.txt exists. Works on a temporary questionnaire
// that it creates and deletes. To be deleted after the validation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
public static class QuestionFlowCaptureTool
{
    private const string RequestPath = "Temp/qf_capture_request.txt";
    private const string ActiveKey = "qf.capture.active";
    private const string OutKey = "qf.capture.out";
    private const string EmailKey = "qf.capture.email";
    private const string TempTitle = "QF workspace test (temporary)";
    private const string ScenarioKey = "qf.capture.scenario";
    private const string StudentFirst = "Lucie";
    private const string StudentLast = "Gagnon-Bérubé";
    private static int evaluationId;

    private static List<Func<double>> steps;
    private static int step;
    private static double nextTime;
    private static int passed;
    private static int failed;
    private static int quizId;
    private static S_Niveau level;

    static QuestionFlowCaptureTool()
    {
        EditorApplication.update += Update;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void Update()
    {
        if (!EditorApplication.isPlaying)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || !File.Exists(RequestPath))
                return;
            string[] lines = File.ReadAllLines(RequestPath);
            File.Delete(RequestPath);
            if (lines.Length < 2)
                return;
            SessionState.SetString(OutKey, lines[0].Trim());
            SessionState.SetString(EmailKey, lines[1].Trim());
            SessionState.SetString(ScenarioKey, lines.Length > 2 ? lines[2].Trim() : "flow");
            if (lines.Length > 2 && lines[2].Trim() == "build")
            {
                Directory.CreateDirectory(lines[0].Trim());
                RunBuildCheck(lines[0].Trim());
                return;
            }
            SessionState.SetBool(ActiveKey, true);
            Directory.CreateDirectory(lines[0].Trim());
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Parcours_Enseignant.unity");
            step = 0; passed = 0; failed = 0; quizId = 0; steps = null;
            EditorApplication.isPlaying = true;
            return;
        }

        if (!SessionState.GetBool(ActiveKey, false) || EditorApplication.timeSinceStartup < nextTime)
            return;

        if (steps == null)
        {
            string scenario = SessionState.GetString(ScenarioKey, "flow");
            steps = scenario == "grading" ? BuildGradingScenario() : scenario == "groups" ? BuildGroupsScenario() : scenario == "import" ? BuildImportScenario() : scenario == "diag" ? BuildDiagScenario() : scenario == "register" ? BuildRegisterScenario() : scenario == "auth" ? BuildAuthScenario() : scenario == "audit" ? BuildAuditScenario() : BuildScenario();
        }

        try
        {
            if (step >= steps.Count)
            {
                Finish();
                return;
            }
            double wait = steps[step]();
            step++;
            nextTime = EditorApplication.timeSinceStartup + wait;
        }
        catch (Exception exception)
        {
            Log("ERROR at step " + step + ": " + exception);
            failed++;
            try { RestoreGameViewSizes(); } catch (Exception restoreError) { Log("Restore error: " + restoreError.Message); }
            try { Cleanup(); } catch (Exception cleanupError) { Log("Cleanup error: " + cleanupError.Message); }
            Finish();
        }
    }

    private static List<Func<double>> BuildScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        void Add(Func<double> action) => s.Add(action);

        Add(() => { Log("Play Mode started. Game view: " + Screen.width + "x" + Screen.height); return 1.5; });
        Add(() =>
        {
            S_Enseignant teacher = new AuthService().GetTeacherProfile(SessionState.GetString(EmailKey, ""));
            Log("Teacher profile: " + (teacher != null ? teacher.IdEnseignant.ToString() : "null"));
            Login.CompleteTeacherSession(teacher);
            return 0.8;
        });
        Add(() =>
        {
            level = new LevelService().GetLevels().First();
            QuestionnaireService quizzes = new QuestionnaireService();
            Check("temporary questionnaire created", quizzes.AddQuestionnaire(TempTitle, "Created by the workspace test; deleted at the end.", level.IdNiveau));
            quizId = quizzes.GetQuestionnairesByLevel(level.IdNiveau).Where(q => q.Titre == TempTitle).Max(q => q.IdQuestionnaire);
            Log("Temporary questionnaire " + quizId + " in level " + level.Nom);
            Login.GetComponent<QuestionnaireController>().LoadQuestionnaires(level);
            return 0.8;
        });
        Add(() =>
        {
            Button open = null;
            foreach (VisualElement card in Root.Query<VisualElement>(className: "questionnaire-card").ToList())
                if (card.Query<Label>().ToList().Any(l => l.text.EndsWith(TempTitle)))
                    open = card.Q<Button>(className: "btn-open");
            Submit(open);
            return 1.0;
        });
        Add(() =>
        {
            Check("opening a questionnaire shows the workspace", Page.resolvedStyle.display == DisplayStyle.Flex);
            Check("breadcrumb: Questionnaires > questionnaire", Crumbs() == "Questionnaires > " + TempTitle);
            Check("empty state shown", Page.Q<Label>(className: "qf-empty-text")?.text == "No main question yet.");
            return Shot("01_questionnaire_empty");
        });

        // Main questions
        Add(() => { Submit(Named<Button>("qf-add-main")); return 0.4; });
        Add(() => { Named<TextField>("qf-field-text").value = "Tell me about your experience."; return 0.6; });
        Add(() => Shot("02_add_main_question_form"));
        Add(() => { Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() =>
        {
            Check("main question saved", Mains().Count == 1 && Mains()[0].Text == "Tell me about your experience.");
            Submit(Named<Button>("qf-add-main"));
            return 0.4;
        });
        Add(() => { Named<TextField>("qf-field-text").value = "Why do you want this job?"; Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() =>
        {
            Check("two main questions, ordre 1..2", Mains().Select(m => m.Order).SequenceEqual(new[] { 1, 2 }));
            return Shot("03_main_questions");
        });

        // Question screen > add trigger
        Add(() => { ClickNamed("qf-row-q-" + Mains()[0].IdQuestion); return 0.5; });
        Add(() =>
        {
            Check("question screen opened (Question 1)", CurrentCrumb() == "Question 1" && Page.Q<Label>("qf-title")?.text == "Tell me about your experience.");
            Submit(Named<Button>("qf-add-trigger"));
            return 0.4;
        });
        Add(() => { Named<TextField>("qf-field-keyword").value = "experience"; Named<IntegerField>("qf-field-points").value = 2; return 0.6; });
        Add(() => Shot("04_add_trigger_form"));
        Add(() => { Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() =>
        {
            FlowTrigger t = Trigger("experience");
            Check("trigger saved (2 pts, no follow-up yet)", t != null && t.Points == 2 && !t.IdDestinationQuestion.HasValue);
            return Shot("05_question_with_trigger");
        });

        // Trigger screen > create follow-up
        Add(() => { ClickNamed("qf-row-t-" + Trigger("experience").IdTrigger); return 0.5; });
        Add(() =>
        {
            Check("trigger screen opened", CurrentCrumb() == "Trigger “experience”" && Page.Q<Button>("qf-create-followup") != null);
            return Shot("06_trigger_without_followup");
        });
        Add(() => { Submit(Named<Button>("qf-create-followup")); return 0.4; });
        Add(() => { Named<TextField>("qf-field-text").value = "Can you describe a professional challenge?"; return 0.6; });
        Add(() => Shot("07_create_followup_form"));
        Add(() => { Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() =>
        {
            FlowTrigger t = Trigger("experience");
            Check("follow-up created and linked to its trigger only", t.IdDestinationQuestion.HasValue &&
                  Load().Questions.Any(q => q.IdQuestion == t.IdDestinationQuestion && q.QuestionType == "Rebond" && q.Text == "Can you describe a professional challenge?"));
            Check("follow-up row shown on the trigger screen", Page.Q<VisualElement>("qf-row-fu") != null);
            return Shot("08_trigger_with_followup");
        });

        // Follow-up screen > trigger > follow-up (depth 2)
        Add(() => { ClickNamed("qf-row-fu"); return 0.5; });
        Add(() =>
        {
            Check("follow-up question screen opened", CurrentCrumb() == "Follow-up question" && Page.Q<Label>("qf-title")?.text == "Can you describe a professional challenge?");
            return Shot("09_followup_question");
        });
        Add(() => { Submit(Named<Button>("qf-add-trigger")); return 0.4; });
        Add(() => { Named<TextField>("qf-field-keyword").value = "team"; Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() => { ClickNamed("qf-row-t-" + Trigger("team").IdTrigger); return 0.5; });
        Add(() => { Submit(Named<Button>("qf-create-followup")); return 0.4; });
        Add(() => { Named<TextField>("qf-field-text").value = "What was your role in the team?"; Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() => { ClickNamed("qf-row-fu"); return 0.5; });
        Add(() =>
        {
            Check("second-level follow-up reached", Crumbs() == "Questionnaires > " + TempTitle +
                  " > Question 1 > Trigger “experience” > Follow-up question > Trigger “team” > Follow-up question");
            return Shot("10_second_level_followup");
        });

        // Unsaved changes: Stay, then Discard
        Add(() => { Submit(Named<Button>("qf-edit")); return 0.4; });
        Add(() => { Named<TextField>("qf-field-text").value = "What exactly was your role in the team?"; Submit(Named<Button>("qf-crumb-3")); return 0.5; });
        Add(() =>
        {
            Check("unsaved-changes dialog when leaving", Page.Q<VisualElement>("qf-dialog") != null);
            return Shot("11_unsaved_changes_dialog");
        });
        Add(() => { Submit(Named<Button>("qf-dialog-stay")); return 0.4; });
        Add(() =>
        {
            Check("Stay keeps the screen and the input", CurrentCrumb() == "Follow-up question" &&
                  Named<TextField>("qf-field-text").value == "What exactly was your role in the team?");
            Submit(Named<Button>("qf-crumb-3"));
            return 0.4;
        });
        Add(() => { Submit(Named<Button>("qf-dialog-discard")); return 0.5; });
        Add(() =>
        {
            Check("Discard goes to the trigger without saving", CurrentCrumb() == "Trigger “experience”" &&
                  Load().Questions.Any(q => q.Text == "What was your role in the team?"));
            return 0.2;
        });

        // Sidebar guard + edit trigger with Save
        Add(() => { Submit(Named<Button>("qf-edit")); return 0.4; });
        Add(() =>
        {
            Named<TextField>("qf-field-keyword").value = "work experience";
            Named<IntegerField>("qf-field-points").value = 3;
            Submit(Root.Q<Button>("levels-button"));
            return 0.5;
        });
        Add(() =>
        {
            Check("sidebar navigation is guarded", Page.Q<VisualElement>("qf-dialog") != null && Page.resolvedStyle.display == DisplayStyle.Flex);
            Submit(Named<Button>("qf-dialog-stay"));
            return 0.4;
        });
        Add(() => Shot("12_edit_trigger_form"));
        Add(() => { Submit(Named<Button>("qf-save")); return 0.5; });
        Add(() =>
        {
            FlowTrigger t = Trigger("work experience");
            Check("trigger edited (keyword + 3 pts), follow-up kept", t != null && t.Points == 3 && t.IdDestinationQuestion.HasValue &&
                  Page.Q<Label>("qf-points-value")?.text == "3");
            return 0.2;
        });

        // Delete the second-level follow-up: its trigger stays
        Add(() => { ClickNamed("qf-row-fu"); return 0.4; });
        Add(() => { ClickNamed("qf-row-t-" + Trigger("team").IdTrigger); return 0.4; });
        Add(() => { ClickNamed("qf-row-fu"); return 0.4; });
        Add(() => { Submit(Named<Button>("qf-delete")); return 0.5; });
        Add(() =>
        {
            Check("delete asks for confirmation in place", Page.Q<VisualElement>("qf-confirm") != null);
            return Shot("13_delete_confirmation");
        });
        Add(() => { Submit(Named<Button>("qf-confirm-delete")); return 0.5; });
        Add(() =>
        {
            FlowTrigger t = Trigger("team");
            Check("follow-up deleted, its trigger kept without follow-up", t != null && !t.IdDestinationQuestion.HasValue &&
                  !Load().Questions.Any(q => q.Text == "What was your role in the team?"));
            Check("back on the trigger screen", CurrentCrumb() == "Trigger “team”");
            return 0.2;
        });

        // Delete the trigger "team"
        Add(() => { Submit(Named<Button>("qf-delete")); return 0.4; });
        Add(() => { Submit(Named<Button>("qf-confirm-delete")); return 0.5; });
        Add(() =>
        {
            Check("trigger deleted, back on its question", Trigger("team") == null && CurrentCrumb() == "Follow-up question");
            return 0.2;
        });

        // Reorder from the questionnaire screen
        Add(() => { Submit(Named<Button>("qf-crumb-1")); return 0.5; });
        Add(() => { Submit(Named<Button>("qf-down-" + Mains()[0].IdQuestion)); return 0.5; });
        Add(() =>
        {
            Check("reorder: 'Why do you want this job?' is now first", Mains()[0].Text == "Why do you want this job?" &&
                  Mains().Select(m => m.Order).SequenceEqual(new[] { 1, 2 }));
            return Shot("14_reordered");
        });

        // Delete a main question with its subtree
        Add(() => { ClickNamed("qf-row-q-" + Mains()[1].IdQuestion); return 0.5; });
        Add(() => { Submit(Named<Button>("qf-delete")); return 0.4; });
        Add(() =>
        {
            string text = Page.Q<VisualElement>("qf-confirm").Q<Label>(className: "qf-confirm-text").text;
            Log("confirmation text: " + text);
            Check("confirmation counts the follow-up below", text.Contains("1 follow-up question"));
            Submit(Named<Button>("qf-confirm-delete"));
            return 0.5;
        });
        Add(() =>
        {
            QuestionFlowData data = Load();
            Check("main question deleted with its subtree", data.Questions.Count == 1 && data.Triggers.Count == 0 && Mains()[0].Order == 1);
            Check("back on the questionnaire screen", CurrentCrumb() == TempTitle);
            Submit(Named<Button>("qf-crumb-0"));
            return 0.6;
        });
        Add(() =>
        {
            Check("'Questionnaires' returns to the questionnaire list", Root.Q<VisualElement>("questionnaire-page").resolvedStyle.display == DisplayStyle.Flex);
            Cleanup();
            return 0.5;
        });
        return s;
    }

    // ---------------- Grading scenario ----------------

    private static List<Func<double>> BuildGradingScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        void Add(Func<double> action) => s.Add(action);
        EvaluationRubricCatalog.TryLoad(out EvaluationRubric rubric, out _);
        List<string> ids = rubric.sections.SelectMany(x => x.criteria).Select(c => c.id).ToList();
        string outDir = SessionState.GetString(OutKey, "");

        Add(() => { Log("Play Mode started (grading). Game view: " + Screen.width + "x" + Screen.height); return 1.5; });
        Add(() =>
        {
            S_Enseignant teacher = new AuthService().GetTeacherProfile(SessionState.GetString(EmailKey, ""));
            Login.CompleteTeacherSession(teacher);
            return 0.8;
        });
        Add(() =>
        {
            level = new LevelService().GetLevels().First();
            QuestionnaireService quizzes = new QuestionnaireService();
            Check("temporary questionnaire created", quizzes.AddQuestionnaire(TempTitle, "Created by the grading test; deleted at the end.", level.IdNiveau));
            quizId = quizzes.GetQuestionnairesByLevel(level.IdNiveau).Where(q => q.Titre == TempTitle).Max(q => q.IdQuestionnaire);
            int questionId = new QuestionFlowEditService().AddMainQuestion(quizId, "Tell me about yourself.").NewQuestionId;
            using (Microsoft.Data.Sqlite.SqliteConnection c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")))
            {
                c.OpenWithForeignKeys();
                using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = @"INSERT INTO EvaluationEtudiant(nomEtudiant,prenomEtudiant,courrielEtudiant,idNiveau,idQuestionnaire,cheminVideo,noteAjustee,estCorrige,dateSoumission,idEnseignant)
                        VALUES(@last,@first,'lucie.test@example.invalid',@level,@quiz,'',0,0,'2026-11-05',@teacher); SELECT last_insert_rowid();";
                    cmd.Parameters.AddWithValue("@last", StudentLast);
                    cmd.Parameters.AddWithValue("@first", StudentFirst);
                    cmd.Parameters.AddWithValue("@level", level.IdNiveau);
                    cmd.Parameters.AddWithValue("@quiz", quizId);
                    cmd.Parameters.AddWithValue("@teacher", TeacherSession.CurrentTeacherId);
                    evaluationId = Convert.ToInt32(cmd.ExecuteScalar());
                }
                using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO TriggersDeclenchesEtudiant(idEvaluation,idQuestion,motCleDetecte,pointsGagnes) VALUES(@e,@q,'experience',2),(@e,@q,'team',1);";
                    cmd.Parameters.AddWithValue("@e", evaluationId);
                    cmd.Parameters.AddWithValue("@q", questionId);
                    cmd.ExecuteNonQuery();
                }
            }
            Log("Temporary submission " + evaluationId + " in questionnaire " + quizId);
            // Open the level's submission list exactly as the Evaluations page does.
            EvaluationController evaluations = Login.GetComponent<EvaluationController>();
            typeof(EvaluationController).GetMethod("OpenLevelSubmissions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(evaluations, new object[] { level });
            return 1.0;
        });
        Add(() =>
        {
            Button row = Root.Query<Button>().ToList().FirstOrDefault(b => b.Query<Label>().ToList().Any(l => l.text.Contains(StudentFirst)));
            Check("submission row listed", row != null);
            Submit(row);
            return 1.2;
        });
        Add(() =>
        {
            Check("grading screen shown", EvalPage.resolvedStyle.display == DisplayStyle.Flex);
            Check("header: student name and context", EvalLabel("lbl-workspace-student-name") == StudentFirst + " " + StudentLast &&
                  EvalLabel("eval-meta").Contains(TempTitle));
            Check("20 criteria rendered", EvalPage.Query<VisualElement>(className: "eg-criterion").ToList().Count == 20);
            Check("total 0 / 100, not graded", EvalLabel("eval-total-score-display") == "0 / 100" && EvalLabel("lbl-scoring-guide-feedback") == "Not graded yet");
            Check("detected keywords shown", EvalPage.Query<Label>(className: "eg-keyword").ToList().Count == 2);
            return Shot("01_grading_empty");
        });
        Add(() =>
        {
            Submit(EvalNamed<Button>("eval-save-button"));
            Check("incomplete grading refused", EvalLabel("eval-save-status") == "Score all 20 criteria before saving (20 left).");
            return 0.4;
        });
        Add(() =>
        {
            for (int i = 0; i < ids.Count; i++)
                Submit(EvalNamed<Button>("eg-score-" + ids[i] + "-" + (i % 2 == 0 ? 5 : 4)));
            Check("total computed live: 90 / 100, scoring guide shown", EvalLabel("eval-total-score-display") == "90 / 100" &&
                  EvalLabel("lbl-scoring-guide-feedback").StartsWith("Outstanding"));
            Check("section subtotal 23 / 25", EvalLabel("eg-section-total-language-use") == "23 / 25");
            Submit(EvalNamed<Button>("eg-add-comment-grammar"));
            return 0.4;
        });
        Add(() =>
        {
            EvalNamed<TextField>("eg-comment-grammar").value = "Watch the past tense: « I go » → « I went ».";
            EvalNamed<TextField>("eval-went-well-field").value = "Clear answers with good examples from your internship.";
            EvalNamed<TextField>("eval-to-improve-field").value = "Use the STAR structure and finish with the result.";
            EvalNamed<Toggle>("eg-observation-star-answer").value = true;
            EvalNamed<Toggle>("eg-observation-english").value = true;
            Check("unsaved changes signalled", EvalLabel("eval-save-status") == "Unsaved changes");
            return 0.6;
        });
        Add(() => Shot("02_grading_filled"));
        Add(() =>
        {
            Submit(EvalNamed<Button>("eval-export-button"));
            Check("export refused before saving", EvalLabel("eval-save-status") == "Save a complete evaluation before exporting.");
            Submit(EvalNamed<Button>("back-to-eval-students-button"));
            return 0.5;
        });
        Add(() =>
        {
            Check("leaving with unsaved changes asks first", EvalPage.Q<VisualElement>("eg-dialog") != null);
            return Shot("03_unsaved_changes_dialog");
        });
        Add(() => { Submit(EvalNamed<Button>("eg-dialog-stay")); return 0.4; });
        Add(() =>
        {
            Submit(EvalNamed<Button>("eval-save-button"));
            Check("saved: status shows the total", EvalLabel("eval-save-status") == "Evaluation saved · 90 / 100");
            Check("database: noteAjustee 90, estCorrige 1", DbScalar("SELECT noteAjustee FROM EvaluationEtudiant WHERE idEvaluation=" + evaluationId) == "90" &&
                  DbScalar("SELECT estCorrige FROM EvaluationEtudiant WHERE idEvaluation=" + evaluationId) == "1");
            return 0.6;
        });
        Add(() => Shot("04_grading_saved"));
        Add(() =>
        {
            EvaluationWorkspaceController workspace = Login.GetComponent<EvaluationWorkspaceController>();
            typeof(EvaluationWorkspaceController).GetField("ChooseExportPath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(workspace, new Func<string, string>(name => Path.Combine(outDir, name + ".pdf")));
            Submit(EvalNamed<Button>("eval-export-button"));
            string path = Path.Combine(outDir, "Gagnon-Bérubé_Lucie_Evaluation.pdf");
            bool exists = File.Exists(path);
            string head = exists ? System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 8) : "";
            Check("PDF written (" + (exists ? new FileInfo(path).Length + " bytes" : "missing") + ")", exists && head == "%PDF-1.4");
            Check("status shows where the PDF was saved", EvalLabel("eval-save-status").StartsWith("PDF saved: "));
            return 0.5;
        });
        Add(() =>
        {
            Login.GetComponent<EvaluationWorkspaceController>().InitializeWorkspaceForSubmission(evaluationId, null);
            return 0.6;
        });
        Add(() =>
        {
            Check("reopened: scores, comment, feedback and observations restored",
                EvalLabel("eval-total-score-display") == "90 / 100" &&
                EvalNamed<TextField>("eg-comment-grammar").value.StartsWith("Watch the past tense") &&
                EvalNamed<TextField>("eval-went-well-field").value.StartsWith("Clear answers") &&
                EvalNamed<Toggle>("eg-observation-english").value &&
                EvalNamed<Button>("eg-score-grammar-5").ClassListContains("eg-score--on"));
            Submit(EvalNamed<Button>("eg-score-fluency-3"));
            Submit(Root.Q<Button>("levels-button"));
            return 0.5;
        });
        Add(() =>
        {
            Check("sidebar navigation guarded on the grading screen", EvalPage.Q<VisualElement>("eg-dialog") != null);
            Submit(EvalNamed<Button>("eg-dialog-discard"));
            return 0.6;
        });
        Add(() =>
        {
            Check("Discard leaves without saving", EvalPage.resolvedStyle.display == DisplayStyle.None &&
                  DbScalar("SELECT noteAjustee FROM EvaluationEtudiant WHERE idEvaluation=" + evaluationId) == "90");
            Cleanup();
            Check("temporary submission removed", DbScalar("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idEvaluation=" + evaluationId) == "0");
            return 0.5;
        });
        return s;
    }

    // ---------------- Import + video scenario ----------------

    private static string importFolder;

    private static List<Func<double>> BuildImportScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        void Add(Func<double> action) => s.Add(action);
        string outDir = SessionState.GetString(OutKey, "");
        string groupName = "QF test group import";
        int groupId = 0;

        Add(() => { Log("Play Mode started (import). Game view: " + Screen.width + "x" + Screen.height); return 1.5; });
        Add(() =>
        {
            S_Enseignant teacher = new AuthService().GetTeacherProfile(SessionState.GetString(EmailKey, ""));
            Login.CompleteTeacherSession(teacher);
            return 0.8;
        });
        Add(() =>
        {
            level = new LevelService().GetLevels().First();
            QuestionnaireService quizzes = new QuestionnaireService();
            Check("temporary questionnaire created", quizzes.AddQuestionnaire(TempTitle, "Created by the import test; removed at the end.", level.IdNiveau));
            quizId = quizzes.GetQuestionnairesByLevel(level.IdNiveau).Where(q => q.Titre == TempTitle).Max(q => q.IdQuestionnaire);

            // A Teams-like folder: one sub-folder per student, plus files that can't be imported.
            importFolder = Path.Combine(outDir, "teams_folder");
            if (Directory.Exists(importFolder)) Directory.Delete(importFolder, true);
            string video = Directory.GetFiles(Path.Combine(Application.persistentDataPath, "Enregistrements"), "*.mp4")
                .OrderBy(f => new FileInfo(f).Length).First(f => new FileInfo(f).Length > 100000);
            void Zip(string relative, string first, string last, int quiz, string quizTitle, bool withJson = true)
            {
                string path = Path.Combine(importFolder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (System.IO.Compression.ZipArchive z = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
                {
                    if (withJson)
                    {
                        string json = "{\"Nom\":\"" + last + "\",\"Prenom\":\"" + first + "\",\"Courriel\":\"" + first.ToLowerInvariant() + ".qftest@example.invalid\",\"IdNiveau\":" +
                                      level.IdNiveau + ",\"NomNiveau\":\"" + level.Nom + "\",\"IdQuestionnaire\":" + quiz + ",\"NameQuestionnaire\":\"" + quizTitle +
                                      "\",\"DateSession\":\"2026-11-05\",\"TriggersDetectes\":[]}";
                        using (StreamWriter w = new StreamWriter(z.CreateEntry("student_info.json").Open())) w.Write(json);
                    }
                    System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, video, "student_recording.mp4");
                }
            }
            Zip("Lopez_Ana/interview.zip", "Ana", "Lopez", quizId, TempTitle);
            Zip("Martin_Ben/interview.zip", "Ben", "Martin", quizId, TempTitle);
            Zip("Rossi_Sofia/interview.zip", "Sofia", "Rossi", 999999, "Team work");
            Zip("notes.zip", "x", "y", quizId, TempTitle, false);
            Log("Test folder ready: " + importFolder);

            ImportSubmissionsController importer = Login.GetComponent<ImportSubmissionsController>();
            typeof(ImportSubmissionsController).GetField("ChooseFolder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(importer, new Func<string>(() => importFolder));
            Login.GetComponent<NavigationController>().ShowImportSubmissionsPage();
            return 0.8;
        });
        Add(() =>
        {
            Check("step 1 shown: choose a folder", ImportPage.Q<Label>("imp-title")?.text == "Choose the Teams assignment folder");
            Shot("01_import_choose");
            return 0.1;
        });
        Add(() => { Submit(ImportNamed<Button>("imp-choose")); return 2.5; });
        Add(() =>
        {
            Check("review step shown", ImportPage.Q<Label>("imp-title")?.text == "Review before importing");
            Check("tiles: 2 to import, 2 new students, 2 can't be imported", TileValue("imp-count-import") == "2" && TileValue("imp-count-new") == "2" && TileValue("imp-count-error") == "2");
            Check("import button says 2 submissions", ImportNamed<Button>("imp-import").text == "Import 2 submissions");
            Submit(ImportNamed<Button>("imp-new-group-" + level.IdNiveau));
            return 0.5;
        });
        Add(() =>
        {
            Check("New group opens an inline form", ImportPage.Q<TextField>("imp-new-group-field-" + level.IdNiveau) != null);
            ImportNamed<TextField>("imp-new-group-field-" + level.IdNiveau).value = "  ";
            Submit(ImportNamed<Button>("imp-new-group-create-" + level.IdNiveau));
            return 0.4;
        });
        Add(() =>
        {
            Check("empty name refused with a message", ImportPage.Q<Label>("imp-new-group-error")?.text == "Enter a group name.");
            ImportNamed<TextField>("imp-new-group-field-" + level.IdNiveau).value = groupName;
            ImportNamed<ScrollView>("imp-scroll").ScrollTo(ImportNamed<TextField>("imp-new-group-field-" + level.IdNiveau));
            return 0.4;
        });
        Add(() => Shot("02a_import_new_group_form"));
        Add(() => { Submit(ImportNamed<Button>("imp-new-group-create-" + level.IdNiveau)); return 0.5; });
        Add(() =>
        {
            groupId = int.Parse(DbScalar("SELECT COALESCE((SELECT idGroupe FROM Groupe WHERE nom='" + groupName + "'), 0)"));
            DropdownField group = ImportNamed<DropdownField>("imp-group-level-" + level.IdNiveau);
            Check("group created from the import screen and selected", groupId > 0 && group.value == groupName);
            return 0.3;
        });
        Add(() => Shot("02_import_review"));
        Add(() =>
        {
            ImportNamed<Toggle>("imp-include-0").value = false;
            return 0.4;
        });
        Add(() =>
        {
            Check("unticking a file updates the count", TileValue("imp-count-import") == "1" && ImportNamed<Button>("imp-import").text == "Import 1 submission");
            ImportNamed<Toggle>("imp-include-0").value = true;
            return 0.4;
        });
        Add(() => { Submit(ImportNamed<Button>("imp-import")); return 3.0; });
        Add(() =>
        {
            Check("import complete", ImportPage.Q<Label>("imp-title")?.text == "Import complete");
            Check("summary: 2 imported, 2 new, 2 placed in the group, 2 not imported", TileValue("imp-done-imported") == "2" && TileValue("imp-done-new") == "2" &&
                  TileValue("imp-done-grouped") == "2" && TileValue("imp-done-errors") == "2");
            Check("every file not imported is explained", ImportPage.Q<VisualElement>("imp-problems").Query<Label>(className: "imp-error-line").ToList().Count == 2);
            Check("database: 2 submissions, both students in the chosen group",
                DbScalar("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idQuestionnaire=" + quizId) == "2" &&
                DbScalar("SELECT COUNT(*) FROM MembreGroupe m JOIN Etudiant e ON e.idEtudiant=m.idEtudiant WHERE m.idGroupe=" + groupId + " AND e.courriel LIKE '%.qftest@example.invalid'") == "2");
            return Shot("03_import_done");
        });
        Add(() => { Submit(ImportNamed<Button>("imp-to-evaluations")); return 0.8; });
        Add(() =>
        {
            Check("Go to Evaluations opens the levels", Root.Q<VisualElement>("eval-levels-page").resolvedStyle.display == DisplayStyle.Flex);
            EvaluationController evaluations = Login.GetComponent<EvaluationController>();
            typeof(EvaluationController).GetMethod("OpenLevelSubmissions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(evaluations, new object[] { level });
            return 0.8;
        });
        Add(() =>
        {
            Button row = Root.Query<Button>(className: "eval-student-data-row").ToList().FirstOrDefault(b => b.Query<Label>().ToList().Any(l => l.text.Contains("Ana Lopez")));
            Check("imported submission listed in To grade", row != null);
            Submit(row);
            return 3.0;
        });
        Add(() =>
        {
            Login.GetComponent<EvaluationWorkspaceController>().SendMessage("HandlePlayVideo", SendMessageOptions.DontRequireReceiver);
            return 2.0;
        });
        Add(() =>
        {
            float grid = EvalPage.Q<VisualElement>("eval-grid").layout.width;
            float side = EvalPage.Q<VisualElement>(className: "eg-side").layout.width;
            float videoHeight = EvalPage.Q<VisualElement>("eval-video-screen").layout.height;
            Log("video column " + side.ToString("0") + " of " + grid.ToString("0") + " px, video height " + videoHeight.ToString("0") + " px, time " + EvalLabel("eval-video-time"));
            Check("video column is about half of the width (" + (side / grid * 100f).ToString("0") + "%)", side / grid > 0.4f);
            Check("group shown in the grading header", EvalLabel("eval-meta").Contains(groupName));
            return Shot("04_grading_video_side_by_side");
        });
        Add(() => { Submit(EvalNamed<Button>("eval-video-theater")); return 1.0; });
        Add(() =>
        {
            float grid = EvalPage.Q<VisualElement>("eval-grid").layout.width;
            float side = EvalPage.Q<VisualElement>(className: "eg-side").layout.width;
            float videoHeight = EvalPage.Q<VisualElement>("eval-video-screen").layout.height;
            Log("large video: column " + side.ToString("0") + " of " + grid.ToString("0") + " px, video height " + videoHeight.ToString("0") + " px");
            Check("Large video uses the full width", side / grid > 0.95f && EvalNamed<Button>("eval-video-theater").text == "Side by side");
            return Shot("05_grading_large_video");
        });
        Add(() =>
        {
            Submit(EvalNamed<Button>("eval-video-theater"));
            Cleanup();
            return 0.5;
        });
        return s;
    }

    private static List<Func<double>> BuildDiagScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        s.Add(() => 1.5);
        s.Add(() => { Login.CompleteTeacherSession(new AuthService().GetTeacherProfile(SessionState.GetString(EmailKey, ""))); return 0.8; });
        s.Add(() => { Login.GetComponent<NavigationController>().ShowImportSubmissionsPage(); return 0.8; });
        s.Add(() =>
        {
            VisualElement card = ImportPage.Q<VisualElement>("imp-card");
            Log("card classes: " + string.Join(" ", card.GetClasses()) + " | bg " + card.resolvedStyle.backgroundColor + " | radius " + card.resolvedStyle.borderTopLeftRadius);
            for (VisualElement e = card; e != null; e = e.parent)
            {
                string sheets = "";
                for (int i = 0; i < e.styleSheets.count; i++) sheets += e.styleSheets[i].name + " ";
                Log("  " + e.GetType().Name + " name=" + e.name + " sheets=[" + sheets + "]");
            }
            return 0.3;
        });
        return s;
    }

    // ---------------- Sign-in / sign-up form layout ----------------

    private static List<Func<double>> BuildAuthScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        void CheckFields(VisualElement scope, string what)
        {
            List<string> bad = new List<string>();
            foreach (TextField field in scope.Query<TextField>().ToList())
            {
                VisualElement input = field.Q(className: "unity-base-text-field__input");
                float h = input.layout.height;
                Rect box = input.worldBound;
                Rect card = field.parent.worldBound;
                Log(what + " " + field.name + ": input height " + h.ToString("0") + " px");
                if (h < 43.5f) bad.Add(field.name + " (" + h.ToString("0") + " px)");
            }
            Check(what + ": every field is 44 px high, nothing squeezed" + (bad.Count > 0 ? " -> " + string.Join(", ", bad) : ""), bad.Count == 0);
        }
        s.Add(() => { Log("Play Mode started (auth). Game view: " + Screen.width + "x" + Screen.height); return 2.0; });
        s.Add(() =>
        {
            VisualElement login = Root.Q<VisualElement>("login-box");
            Check("sign-in screen shown", login != null && login.resolvedStyle.display == DisplayStyle.Flex && login.worldBound.height > 0);
            CheckFields(login, "sign-in");
            Root.Q<TextField>("email-field").value = "teacher@school.example";
            return 0.5;
        });
        s.Add(() => Shot("01_sign_in"));
        s.Add(() => { Login.GetComponent<NavigationController>().ShowRegisterScreenOnly(); return 0.8; });
        s.Add(() =>
        {
            VisualElement box = Root.Q<VisualElement>("register-box");
            CheckFields(box, "sign-up");
            Check("sign-up: names and passwords side by side",
                Mathf.Abs(Root.Q<TextField>("reg-firstname-field").worldBound.y - Root.Q<TextField>("reg-lastname-field").worldBound.y) < 1f &&
                Mathf.Abs(Root.Q<TextField>("reg-password-field").worldBound.y - Root.Q<TextField>("reg-confirm-field").worldBound.y) < 1f);
            Root.Q<TextField>("reg-firstname-field").value = "Marie";
            Root.Q<TextField>("reg-lastname-field").value = "Tremblay";
            Root.Q<TextField>("reg-email-field").value = "marie.tremblay@school.example";
            return 0.5;
        });
        s.Add(() =>
        {
            VisualElement row = Root.Q<VisualElement>("register-box").Q(className: "register-row");
            Log("register-row flexDirection=" + row.resolvedStyle.flexDirection + " classes=" + string.Join(" ", row.GetClasses()));
            for (VisualElement e = row; e != null; e = e.parent)
            {
                string sheets = "";
                for (int i = 0; i < e.styleSheets.count; i++) sheets += e.styleSheets[i].name + " ";
                Log("  " + e.GetType().Name + " name=" + e.name + " classes=" + string.Join(" ", e.GetClasses()) + " sheets=[" + sheets + "]");
            }
            return 0.2;
        });
        s.Add(() => Shot("02_sign_up"));
        return s;
    }

    // ---------------- Screen audit: every teacher screen at several resolutions ----------------

    private static readonly int[][] AuditSizes =
    {
        new[] { 1280, 720 }, new[] { 1366, 768 }, new[] { 1536, 864 },
        new[] { 1920, 1080 }, new[] { 2560, 1440 }, new[] { 3840, 2160 }
    };
    private static int auditOriginalSizeIndex = -1;
    private static readonly List<int> auditAddedSizes = new List<int>();

    private static object GameViewSizeGroup()
    {
        System.Reflection.Assembly asm = typeof(Editor).Assembly;
        Type sizesType = asm.GetType("UnityEditor.GameViewSizes");
        object instance = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null);
        return sizesType.GetProperty("currentGroup").GetValue(instance);
    }

    private static EditorWindow GameView()
    {
        Type gvType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
        return EditorWindow.GetWindow(gvType);
    }

    private static int GameViewSelectedIndex()
    {
        EditorWindow gv = GameView();
        return (int)gv.GetType().GetProperty("selectedSizeIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).GetValue(gv);
    }

    private static void SelectGameViewSize(int index)
    {
        EditorWindow gv = GameView();
        gv.GetType().GetMethod("SizeSelectionCallback", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .Invoke(gv, new object[] { index, null });
    }

    private static int AddGameViewSize(int width, int height)
    {
        System.Reflection.Assembly asm = typeof(Editor).Assembly;
        object group = GameViewSizeGroup();
        Type sizeType = asm.GetType("UnityEditor.GameViewSize");
        Type kind = asm.GetType("UnityEditor.GameViewSizeType");
        object size = Activator.CreateInstance(sizeType, Enum.Parse(kind, "FixedResolution"), width, height, "QF audit " + width + "x" + height);
        group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
        int index = (int)group.GetType().GetMethod("GetTotalCount").Invoke(group, null) - 1;
        auditAddedSizes.Add(index);
        return index;
    }

    private static void RestoreGameViewSizes()
    {
        try
        {
            if (auditOriginalSizeIndex >= 0)
                SelectGameViewSize(auditOriginalSizeIndex);
            object group = GameViewSizeGroup();
            auditAddedSizes.Sort();
            for (int i = auditAddedSizes.Count - 1; i >= 0; i--)
                group.GetType().GetMethod("RemoveCustomSize").Invoke(group, new object[] { auditAddedSizes[i] });
            auditAddedSizes.Clear();
        }
        catch (Exception e) { Log("Game view size restore: " + e.Message); }
    }

    // Lists layout problems on the visible screen: content cut by the panel edges (outside any scroll view),
    // single-line texts wider than their box, and squeezed input fields.
    private static void AuditLayout(string label)
    {
        VisualElement root = Root;
        Rect panel = root.worldBound;
        List<string> issues = new List<string>();
        foreach (VisualElement e in root.Query<VisualElement>().ToList())
        {
            if (!IsShown(e) || e.worldBound.width <= 0 || e.worldBound.height <= 0)
                continue;
            if (e.GetFirstAncestorOfType<ScrollView>() == null && !(e is ScrollView))
            {
                Rect b = e.worldBound;
                if (b.xMax > panel.xMax + 2 || b.yMax > panel.yMax + 2 || b.xMin < panel.xMin - 2)
                    issues.Add("outside screen: " + Describe(e) + " " + b.xMin.ToString("0") + ".." + b.xMax.ToString("0") + " x " + b.yMin.ToString("0") + ".." + b.yMax.ToString("0"));
            }
            if (e is TextElement t && !(e is TextField) && !string.IsNullOrEmpty(t.text) && t.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
            {
                Vector2 need = t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                float have = t.contentRect.width;
                if (have > 0 && need.x > have + 3)
                    issues.Add("text cut: " + Describe(e) + " '" + Short(t.text) + "' needs " + need.x.ToString("0") + " px, has " + have.ToString("0"));
            }
            if (e is TextField f)
            {
                VisualElement input = f.Q(className: "unity-base-text-field__input");
                if (input != null && !f.multiline && input.layout.height < 28)
                    issues.Add("squeezed field: " + Describe(e) + " " + input.layout.height.ToString("0") + " px");
            }
        }
        Log("AUDIT " + label + " (" + Screen.width + "x" + Screen.height + ", panel " + panel.width.ToString("0") + "x" + panel.height.ToString("0") + "): " + issues.Count + " issue(s)");
        foreach (string issue in issues.Distinct().Take(25))
            Log("    " + issue);
    }

    private static bool IsShown(VisualElement e)
    {
        for (VisualElement x = e; x != null; x = x.parent)
            if (x.resolvedStyle.display == DisplayStyle.None || x.resolvedStyle.visibility == Visibility.Hidden || x.resolvedStyle.opacity <= 0.01f)
                return false;
        return true;
    }

    private static string Describe(VisualElement e)
    {
        string name = string.IsNullOrEmpty(e.name) ? "" : "#" + e.name;
        string cls = string.Join(".", e.GetClasses().Take(2));
        return e.GetType().Name + name + (cls.Length > 0 ? "." + cls : "");
    }

    private static string Short(string s) => s.Length > 40 ? s.Substring(0, 40) + "…" : s;

    private static List<Func<double>> BuildAuditScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        void Add(Func<double> a) => s.Add(a);
        NavigationController Nav() => Login.GetComponent<NavigationController>();
        S_Enseignant teacher = null;
        string currentSize = "";

        Add(() =>
        {
            Log("Play Mode started (audit). dpi=" + Screen.dpi);
            {
                VisualElement r = Root;
                Log("DIAG root type=" + r.GetType().Name + " name=" + r.name + " classes=[" + string.Join(" ", r.GetClasses()) + "] layout=" + r.layout);
                for (VisualElement e = r.Q<VisualElement>("dashboard-view"); e != null; e = e.parent)
                {
                    string sheets = "";
                    for (int i = 0; i < e.styleSheets.count; i++) sheets += e.styleSheets[i].name + " ";
                    Log("DIAG   " + e.GetType().Name + " name=" + e.name + " classes=[" + string.Join(" ", e.GetClasses()) + "] sheets=[" + sheets + "]");
                }
                VisualElement header = r.Q<VisualElement>("page-header");
                Log("DIAG page-header flexWrap=" + header?.resolvedStyle.flexWrap + " sidebar-item borderTop=" + r.Q<Button>("levels-button")?.resolvedStyle.borderTopWidth);
            }
            auditOriginalSizeIndex = GameViewSelectedIndex();
            teacher = new AuthService().GetTeacherProfile(SessionState.GetString(EmailKey, ""));
            Login.CompleteTeacherSession(teacher);
            level = new LevelService().GetLevels().First();
            QuestionnaireService quizzes = new QuestionnaireService();
            Check("temporary questionnaire created", quizzes.AddQuestionnaire(TempTitle, "Created by the screen audit; removed at the end.", level.IdNiveau));
            quizId = quizzes.GetQuestionnairesByLevel(level.IdNiveau).Where(q => q.Titre == TempTitle).Max(q => q.IdQuestionnaire);
            QuestionFlowEditService flow = new QuestionFlowEditService();
            int q1 = flow.AddMainQuestion(quizId, "Tell me about yourself and why you chose this program.").NewQuestionId;
            flow.AddMainQuestion(quizId, "Describe a time you worked in a team to solve a problem.");
            flow.AddMainQuestion(quizId, "Where do you see yourself in five years?");
            using (Microsoft.Data.Sqlite.SqliteConnection c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")))
            {
                c.OpenWithForeignKeys();
                string[][] students = { new[] { "Ana", "Lopez", "0", "0" }, new[] { "Benjamin", "Gagnon-Bérubé", "1", "84" }, new[] { "Chloé", "Roy", "0", "0" } };
                foreach (string[] st in students)
                {
                    int sid;
                    using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                    {
                        cmd.CommandText = "INSERT INTO Etudiant(prenom,nom,courriel,idEnseignant,idNiveau_Actuel) VALUES(@f,@l,@e,@t,@lv); SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@f", st[0]);
                        cmd.Parameters.AddWithValue("@l", st[1]);
                        cmd.Parameters.AddWithValue("@e", st[0].ToLowerInvariant() + ".audit.qftest@example.invalid");
                        cmd.Parameters.AddWithValue("@t", TeacherSession.CurrentTeacherId);
                        cmd.Parameters.AddWithValue("@lv", level.IdNiveau);
                        sid = Convert.ToInt32(cmd.ExecuteScalar());
                    }
                    using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                    {
                        cmd.CommandText = @"INSERT INTO EvaluationEtudiant(nomEtudiant,prenomEtudiant,courrielEtudiant,idNiveau,idQuestionnaire,cheminVideo,noteAjustee,estCorrige,dateSoumission,idEnseignant,idEtudiant)
                            VALUES(@l,@f,@e,@lv,@q,'',@note,@done,'2026-11-05',@t,@s); SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@l", st[1]);
                        cmd.Parameters.AddWithValue("@f", st[0]);
                        cmd.Parameters.AddWithValue("@e", st[0].ToLowerInvariant() + ".audit.qftest@example.invalid");
                        cmd.Parameters.AddWithValue("@lv", level.IdNiveau);
                        cmd.Parameters.AddWithValue("@q", quizId);
                        cmd.Parameters.AddWithValue("@note", double.Parse(st[3]));
                        cmd.Parameters.AddWithValue("@done", int.Parse(st[2]));
                        cmd.Parameters.AddWithValue("@t", TeacherSession.CurrentTeacherId);
                        cmd.Parameters.AddWithValue("@s", sid);
                        int eid = Convert.ToInt32(cmd.ExecuteScalar());
                        if (st[0] == "Ana")
                            using (Microsoft.Data.Sqlite.SqliteCommand k = c.CreateCommand())
                            {
                                k.CommandText = "INSERT INTO TriggersDeclenchesEtudiant(idEvaluation,idQuestion,motCleDetecte,pointsGagnes) VALUES(@e,@q,'teamwork',2),(@e,@q,'leadership',1);";
                                k.Parameters.AddWithValue("@e", eid);
                                k.Parameters.AddWithValue("@q", q1);
                                k.ExecuteNonQuery();
                            }
                    }
                }
            }
            new StudentGroupService().CreateGroup(level.IdNiveau, "QF test group – Monday");
            return 1.0;
        });

        foreach (int[] size in AuditSizes)
        {
            int w = size[0], h = size[1];
            string tag = w + "x" + h;
            Add(() => { currentSize = tag; SelectGameViewSize(AddGameViewSize(w, h)); return 2.0; });
            Add(() => { Nav().ShowLoginView(); Root.Q<TextField>("email-field").value = "teacher@school.example"; return 1.2; });
            Add(() => { AuditLayout(tag + " sign-in"); return Shot(tag + "_01_sign_in"); });
            Add(() => { Submit(Root.Q<Button>("forgot-password-link")); return 0.8; });
            Add(() => { AuditLayout(tag + " reset"); return Shot(tag + "_02_reset_password"); });
            Add(() => { Submit(Root.Q<Button>("reset-back-link")); Nav().ShowRegisterScreenOnly(); return 0.8; });
            Add(() => { AuditLayout(tag + " sign-up"); return Shot(tag + "_03_sign_up"); });
            Add(() => { Login.CompleteTeacherSession(teacher); return 1.2; });
            Add(() => { AuditLayout(tag + " dashboard"); return Shot(tag + "_04_dashboard"); });
            Add(() => { Nav().ShowLevelsPage(); return 1.0; });
            Add(() => { AuditLayout(tag + " levels"); return Shot(tag + "_05_levels"); });
            Add(() => { Login.GetComponent<QuestionnaireController>().LoadQuestionnaires(level); return 1.0; });
            Add(() => { AuditLayout(tag + " questionnaires"); return Shot(tag + "_06_questionnaires"); });
            Add(() =>
            {
                Button open = null;
                foreach (VisualElement card in Root.Query<VisualElement>(className: "questionnaire-card").ToList())
                    if (card.Query<Label>().ToList().Any(l => l.text.EndsWith(TempTitle)))
                        open = card.Q<Button>(className: "btn-open");
                Submit(open);
                return 1.2;
            });
            Add(() => { AuditLayout(tag + " questionnaire workspace"); return Shot(tag + "_07_questionnaire_workspace"); });
            Add(() => { Nav().ShowGlossaryPage(); return 1.0; });
            Add(() => { AuditLayout(tag + " glossary"); return Shot(tag + "_08_glossary"); });
            Add(() => { Nav().ShowImportSubmissionsPage(); return 1.0; });
            Add(() => { AuditLayout(tag + " import"); return Shot(tag + "_09_import"); });
            Add(() => { Nav().ShowExportExamPage(); return 1.0; });
            Add(() => { AuditLayout(tag + " export"); return Shot(tag + "_10_export"); });
            Add(() => { Nav().ShowEvaluationsPage(); return 1.0; });
            Add(() => { AuditLayout(tag + " evaluations"); return Shot(tag + "_11_evaluations"); });
            Add(() =>
            {
                typeof(EvaluationController).GetMethod("OpenLevelSubmissions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(Login.GetComponent<EvaluationController>(), new object[] { level });
                return 1.2;
            });
            Add(() => { AuditLayout(tag + " submissions"); return Shot(tag + "_12_submissions"); });
            Add(() =>
            {
                Button row = Root.Query<Button>().ToList().FirstOrDefault(b => IsShown(b) && b.Query<Label>().ToList().Any(l => l.text.Contains("Ana")));
                Submit(row);
                return 1.5;
            });
            Add(() => { AuditLayout(tag + " grading"); return Shot(tag + "_13_grading"); });
            Add(() =>
            {
                // Leave the grading screen without the unsaved-changes prompt (nothing was changed).
                Nav().ShowAccountPage();
                return 1.0;
            });
            Add(() => { AuditLayout(tag + " account"); return Shot(tag + "_14_account"); });
            Add(() => { RecoveryKeyDialog.Show(Root, "ABCD-EFGH-JKLM-NPQR", "Sample dialog shown by the screen audit (not a real key).", null); return 0.8; });
            Add(() => { AuditLayout(tag + " recovery dialog"); return Shot(tag + "_15_recovery_dialog"); });
            Add(() => { Root.Q<VisualElement>(RecoveryKeyDialog.OverlayName)?.RemoveFromHierarchy(); return 0.3; });
        }

        Add(() =>
        {
            RestoreGameViewSizes();
            Nav().ShowLoginView();
            Cleanup();
            return 0.5;
        });
        return s;
    }

    // ---------------- Player build check (no Play Mode) ----------------

    private static void RunBuildCheck(string outDir)
    {
        string logPath = Path.Combine(outDir, "build_log.txt");
        void W(string line) => File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine);
        Application.LogCallback capture = (condition, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                W("LOG " + type + ": " + condition + (string.IsNullOrEmpty(stack) ? "" : " | " + stack.Split('\n')[0]));
        };
        Application.logMessageReceived += capture;
        try
        {
            string[] scenes = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray();
            W("Scenes: " + string.Join(", ", scenes));
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(outDir, "Player", "InterviewGame.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };
            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
            W("RESULT " + report.summary.result + " errors=" + report.summary.totalErrors + " warnings=" + report.summary.totalWarnings + " size=" + report.summary.totalSize);
            foreach (UnityEditor.Build.Reporting.BuildStep stepInfo in report.steps)
                foreach (UnityEditor.Build.Reporting.BuildStepMessage message in stepInfo.messages)
                    if (message.type == LogType.Error || message.type == LogType.Exception)
                        W("STEP " + stepInfo.name + " " + message.type + ": " + message.content);
        }
        catch (Exception exception)
        {
            W("EXCEPTION " + exception);
        }
        finally
        {
            Application.logMessageReceived -= capture;
            W("BUILD CHECK DONE");
        }
    }

    // ---------------- Teacher sign-up with access code ----------------

    private static List<Func<double>> BuildRegisterScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        string testCode = "QF-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        string testPassword = "Qf-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        string email = "teacher.qftest@example.invalid";
        bool hadConfig = File.Exists(TeacherAccessCode.FilePath);
        string savedConfig = hadConfig ? File.ReadAllText(TeacherAccessCode.FilePath) : null;
        VisualElement Reg() => Root.Q<VisualElement>("register-view");
        string Error() => Reg().Q<Label>("reg-error-label").text;
        void Fill(string code)
        {
            Reg().Q<TextField>("reg-firstname-field").value = "Test";
            Reg().Q<TextField>("reg-lastname-field").value = "Teacher";
            Reg().Q<TextField>("reg-email-field").value = email;
            Reg().Q<TextField>("reg-password-field").value = testPassword;
            Reg().Q<TextField>("reg-confirm-field").value = testPassword;
            Reg().Q<TextField>("reg-access-code-field").value = code;
        }
        void Cleanup2()
        {
            if (hadConfig) File.WriteAllText(TeacherAccessCode.FilePath, savedConfig);
            else
            {
                if (File.Exists(TeacherAccessCode.FilePath)) File.Delete(TeacherAccessCode.FilePath);
                if (File.Exists(TeacherAccessCode.FilePath + ".meta")) File.Delete(TeacherAccessCode.FilePath + ".meta");
            }
            string id = DbScalar("SELECT COALESCE((SELECT idEnseignant FROM Enseignant WHERE courriel='" + email + "'), 0)");
            if (id != "0")
            {
                using (Microsoft.Data.Sqlite.SqliteConnection c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")))
                {
                    c.OpenWithForeignKeys();
                    foreach (string sql in new[] {
                        "DELETE FROM Questionnaire WHERE idNiveau IN (SELECT idNiveau FROM Niveau WHERE idEnseignant=" + id + ");",
                        "DELETE FROM Niveau WHERE idEnseignant=" + id + ";",
                        "DELETE FROM Enseignant WHERE idEnseignant=" + id + ";" })
                        using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand()) { cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
                }
            }
            TeacherSession.Close();
            Check("test account and test code removed", DbScalar("SELECT COUNT(*) FROM Enseignant WHERE courriel='" + email + "'") == "0" && File.Exists(TeacherAccessCode.FilePath) == hadConfig);
        }

        s.Add(() => { Log("Play Mode started (register). Game view: " + Screen.width + "x" + Screen.height); return 1.5; });
        s.Add(() =>
        {
            if (File.Exists(TeacherAccessCode.FilePath)) File.Delete(TeacherAccessCode.FilePath);
            Login.GetComponent<NavigationController>().ShowRegisterScreenOnly();
            Fill(testCode);
            Submit(Reg().Q<Button>("register-action-button"));
            return 0.6;
        });
        s.Add(() =>
        {
            Check("no code configured: sign-up refused", Error().StartsWith("Teacher sign-up is not set up on this computer"));
            Check("no account created", DbScalar("SELECT COUNT(*) FROM Enseignant WHERE courriel='" + email + "'") == "0");
            File.WriteAllText(TeacherAccessCode.FilePath, TeacherAccessCode.CreateConfigJson(testCode, out _));
            Fill("STUDENT-GUESS-1");
            Submit(Reg().Q<Button>("register-action-button"));
            return 0.6;
        });
        s.Add(() =>
        {
            Check("wrong code refused", Error() == "This teacher access code is not valid." && Reg().Q<TextField>("reg-access-code-field").value == "");
            Check("still no account", DbScalar("SELECT COUNT(*) FROM Enseignant WHERE courriel='" + email + "'") == "0");
            return Shot("01_register_wrong_code");
        });
        s.Add(() =>
        {
            Fill("");
            Submit(Reg().Q<Button>("register-action-button"));
            return 0.5;
        });
        s.Add(() =>
        {
            Check("missing code asked for", Error() == "Enter the teacher access code provided by your school.");
            Fill("  " + testCode.ToLowerInvariant() + " ");
            return 0.5;
        });
        s.Add(() => Shot("02_register_form_with_code"));
        s.Add(() => { Submit(Reg().Q<Button>("register-action-button")); return 1.5; });
        s.Add(() =>
        {
            Check("right code: teacher account created and signed in",
                DbScalar("SELECT COUNT(*) FROM Enseignant WHERE courriel='" + email + "'") == "1" && TeacherSession.CurrentTeacherId > 0 &&
                Root.Q<VisualElement>("dashboard-view").resolvedStyle.display == DisplayStyle.Flex);
            return Shot("03_registered_dashboard");
        });
        s.Add(() => { typeof(TeacherAccessCode).GetMethod("ResetAttempts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null); Cleanup2(); return 0.5; });
        return s;
    }

    private static VisualElement ImportPage => Root.Q<VisualElement>("import-submissions-page");

    private static T ImportNamed<T>(string name) where T : VisualElement
    {
        T element = ImportPage.Q<T>(name);
        if (element == null)
            throw new InvalidOperationException("'" + name + "' not found at step " + step);
        return element;
    }

    private static string TileValue(string name) => ImportNamed<VisualElement>(name).Q<Label>(className: "imp-tile-value").text;

    // ---------------- Groups + safe deletion scenario ----------------

    private static readonly Dictionary<string, int> studentIds = new Dictionary<string, int>();

    private static List<Func<double>> BuildGroupsScenario()
    {
        List<Func<double>> s = new List<Func<double>>();
        void Add(Func<double> action) => s.Add(action);
        string g1 = "QF test group 1 – Monday";
        string g2 = "QF test group 2 – Wednesday";

        Add(() => { Log("Play Mode started (groups). Game view: " + Screen.width + "x" + Screen.height); return 1.5; });
        Add(() =>
        {
            S_Enseignant teacher = new AuthService().GetTeacherProfile(SessionState.GetString(EmailKey, ""));
            Login.CompleteTeacherSession(teacher);
            return 0.8;
        });
        Add(() =>
        {
            level = new LevelService().GetLevels().First();
            QuestionnaireService quizzes = new QuestionnaireService();
            Check("temporary questionnaire created", quizzes.AddQuestionnaire(TempTitle, "Created by the groups test; removed at the end.", level.IdNiveau));
            quizId = quizzes.GetQuestionnairesByLevel(level.IdNiveau).Where(q => q.Titre == TempTitle).Max(q => q.IdQuestionnaire);
            studentIds.Clear();
            using (Microsoft.Data.Sqlite.SqliteConnection c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")))
            {
                c.OpenWithForeignKeys();
                foreach (string[] st in new[] { new[] { "Ana", "Lopez" }, new[] { "Ben", "Martin" }, new[] { "Chloé", "Roy" } })
                {
                    using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                    {
                        cmd.CommandText = "INSERT INTO Etudiant(prenom,nom,courriel,idEnseignant,idNiveau_Actuel) VALUES(@f,@l,@e,@t,@lv); SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@f", st[0]);
                        cmd.Parameters.AddWithValue("@l", st[1]);
                        cmd.Parameters.AddWithValue("@e", st[0].ToLowerInvariant() + ".qftest@example.invalid");
                        cmd.Parameters.AddWithValue("@t", TeacherSession.CurrentTeacherId);
                        cmd.Parameters.AddWithValue("@lv", level.IdNiveau);
                        studentIds[st[0]] = Convert.ToInt32(cmd.ExecuteScalar());
                    }
                }
                foreach (string[] sub in new[] { new[] { "Ana", "Lopez", "0", "0" }, new[] { "Ben", "Martin", "1", "84" } })
                {
                    using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                    {
                        cmd.CommandText = @"INSERT INTO EvaluationEtudiant(nomEtudiant,prenomEtudiant,courrielEtudiant,idNiveau,idQuestionnaire,cheminVideo,noteAjustee,estCorrige,dateSoumission,idEnseignant,idEtudiant)
                            VALUES(@l,@f,@e,@lv,@q,'',@note,@done,'2026-11-05',@t,@s);";
                        cmd.Parameters.AddWithValue("@l", sub[1]);
                        cmd.Parameters.AddWithValue("@f", sub[0]);
                        cmd.Parameters.AddWithValue("@e", sub[0].ToLowerInvariant() + ".qftest@example.invalid");
                        cmd.Parameters.AddWithValue("@lv", level.IdNiveau);
                        cmd.Parameters.AddWithValue("@q", quizId);
                        cmd.Parameters.AddWithValue("@note", double.Parse(sub[3]));
                        cmd.Parameters.AddWithValue("@done", int.Parse(sub[2]));
                        cmd.Parameters.AddWithValue("@t", TeacherSession.CurrentTeacherId);
                        cmd.Parameters.AddWithValue("@s", studentIds[sub[0]]);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            EvaluationController evaluations = Login.GetComponent<EvaluationController>();
            typeof(EvaluationController).GetMethod("OpenLevelSubmissions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(evaluations, new object[] { level });
            return 1.0;
        });
        Add(() =>
        {
            Check("students page shown with the group bar", StudentsPage.resolvedStyle.display == DisplayStyle.Flex && StudentsNamed<Button>("eval-manage-groups-button") != null);
            Check("tabs: To grade / Graded / Students", StudentsNamed<Button>("eval-tab-pending").text.StartsWith("To grade (") &&
                  StudentsNamed<Button>("eval-tab-roster").text.StartsWith("Students ("));
            Submit(StudentsNamed<Button>("eval-manage-groups-button"));
            return 0.4;
        });
        Add(() =>
        {
            StudentsNamed<TextField>("eval-group-new-field").value = g1;
            Submit(StudentsNamed<Button>("eval-group-add"));
            return 0.4;
        });
        Add(() =>
        {
            StudentsNamed<TextField>("eval-group-new-field").value = g2;
            Submit(StudentsNamed<Button>("eval-group-add"));
            return 0.4;
        });
        Add(() =>
        {
            StudentsNamed<TextField>("eval-group-new-field").value = g1.ToUpperInvariant();
            Submit(StudentsNamed<Button>("eval-group-add"));
            Check("duplicate group name refused with a message", StudentsPage.Q<Label>("eval-group-error")?.text.Contains("already exists") == true);
            Check("two groups listed as chips", StudentsPage.Query<Button>(className: "egr-chip").ToList().Count(b => b.text.StartsWith("QF test group")) == 2);
            float tableHeight = StudentsPage.Q<VisualElement>("eval-students-table").layout.height;
            Check("dialog open: the student list keeps its height (" + tableHeight.ToString("0") + " px)", tableHeight >= 290f);
            return Shot("01_manage_groups");
        });
        Add(() => { Submit(StudentsNamed<Button>("eval-groups-done")); return 0.4; });
        Add(() =>
        {
            Check("Done closes the dialog", StudentsPage.Q<VisualElement>("eval-groups-panel").resolvedStyle.display == DisplayStyle.None);
            Submit(StudentsNamed<Button>("eval-tab-roster"));
            return 0.6;
        });
        Add(() =>
        {
            int g1Index = GroupChoiceIndex(StudentsNamed<DropdownField>("eval-group-of-" + studentIds["Ana"]), g1);
            StudentsNamed<DropdownField>("eval-group-of-" + studentIds["Ana"]).index = g1Index;
            return 0.6;
        });
        Add(() =>
        {
            Check("Ana assigned to group 1 from her dropdown", GroupOfStudent(studentIds["Ana"]) == g1);
            StudentsNamed<Toggle>("eval-select-" + studentIds["Ben"]).value = true;
            StudentsNamed<Toggle>("eval-select-" + studentIds["Chloé"]).value = true;
            return 0.4;
        });
        Add(() =>
        {
            Check("bulk bar shows 2 selected", StudentsPage.Q<VisualElement>("eval-bulk-bar").resolvedStyle.display == DisplayStyle.Flex &&
                  StudentsPage.Q<VisualElement>("eval-bulk-bar").Q<Label>().text.StartsWith("2 selected") &&
                  StudentsPage.Q<VisualElement>("eval-bulk-bar").layout.height >= 40f);
            return Shot("02_students_bulk_move");
        });
        Add(() =>
        {
            DropdownField target = StudentsNamed<DropdownField>("eval-bulk-group");
            target.index = GroupChoiceIndex(target, g2);
            Submit(StudentsNamed<Button>("eval-bulk-apply"));
            return 0.6;
        });
        Add(() =>
        {
            Check("Ben and Chloé moved to group 2", GroupOfStudent(studentIds["Ben"]) == g2 && GroupOfStudent(studentIds["Chloé"]) == g2);
            Check("confirmation message shown", StudentsPage.Q<Label>("eval-groups-message").text.StartsWith("2 students moved"));
            return Shot("03_students_with_groups");
        });
        Add(() =>
        {
            Button chip = StudentsPage.Query<Button>(className: "egr-chip").ToList().First(b => b.text.StartsWith(g2));
            Submit(chip);
            Submit(StudentsNamed<Button>("eval-tab-graded"));
            return 0.6;
        });
        Add(() =>
        {
            Check("group 2 filter: Graded (1), To grade (0)", StudentsNamed<Button>("eval-tab-graded").text.StartsWith("Graded (1)") &&
                  StudentsNamed<Button>("eval-tab-pending").text.StartsWith("To grade (0)"));
            Check("Graded row shows the group pill", StudentsPage.Query<Label>(className: "egr-group-pill").ToList().Any(l => l.text == g2));
            return Shot("04_filter_group2_graded");
        });
        Add(() =>
        {
            Submit(StudentsPage.Query<Button>(className: "egr-chip").ToList().First(b => b.text.StartsWith(g1)));
            Submit(StudentsNamed<Button>("eval-tab-pending"));
            return 0.6;
        });
        Add(() =>
        {
            Button row = StudentsPage.Query<Button>(className: "eval-student-data-row").ToList().FirstOrDefault(b => b.Query<Label>().ToList().Any(l => l.text.Contains("Ana")));
            Check("group 1 filter lists Ana in To grade", row != null);
            Submit(row);
            return 1.2;
        });
        Add(() =>
        {
            Check("grading header shows the group", EvalLabel("eval-meta").Contains(g1));
            return Shot("05_grading_header_with_group");
        });
        Add(() => { Submit(EvalNamed<Button>("back-to-eval-students-button")); return 0.8; });
        Add(() =>
        {
            Submit(StudentsNamed<Button>("eval-manage-groups-button"));
            int groupId = int.Parse(DbScalar("SELECT idGroupe FROM Groupe WHERE nom='" + g2 + "'"));
            Submit(StudentsNamed<Button>("eval-group-delete-" + groupId));
            return 0.5;
        });
        Add(() =>
        {
            Check("delete-group confirmation explains results are kept", StudentsPage.Query<Label>(className: "egr-confirm-text").ToList().Any(l => l.text.Contains("Their results are kept")));
            return Shot("06_delete_group_confirm");
        });
        Add(() =>
        {
            int groupId = int.Parse(DbScalar("SELECT idGroupe FROM Groupe WHERE nom='" + g2 + "'"));
            string before = DbScalar("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idQuestionnaire=" + quizId);
            Submit(StudentsNamed<Button>("eval-group-confirm-delete-" + groupId));
            Check("group deleted, Ben and Chloé have no group, submissions kept",
                GroupOfStudent(studentIds["Ben"]) == "" && DbScalar("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idQuestionnaire=" + quizId) == before && before == "2");
            return 0.5;
        });
        Add(() =>
        {
            QuestionnaireController questionnaires = Login.GetComponent<QuestionnaireController>();
            questionnaires.LoadQuestionnaires(level);
            S_Questionnaire quiz = new QuestionnaireService().GetQuestionnairesByLevel(level.IdNiveau).First(q => q.IdQuestionnaire == quizId);
            typeof(QuestionnaireController).GetMethod("ConfirmDeleteQuestionnaire", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(questionnaires, new object[] { quiz });
            return 0.6;
        });
        Add(() =>
        {
            Label title = Root.panel.visualTree.Query<Label>().ToList().FirstOrDefault(l => l.text.StartsWith("Can't delete:"));
            Check("deleting a questionnaire with submissions is refused with an explanation", title != null && title.text.Contains("2 student submissions use it"));
            Check("questionnaire and submissions still in the database", DbScalar("SELECT COUNT(*) FROM Questionnaire WHERE idQuestionnaire=" + quizId) == "1" &&
                  DbScalar("SELECT COUNT(*) FROM EvaluationEtudiant WHERE idQuestionnaire=" + quizId) == "2");
            return Shot("07_questionnaire_delete_refused");
        });
        Add(() =>
        {
            ModalWindowFactory.CloseActive();
            Cleanup();
            return 0.5;
        });
        return s;
    }

    private static VisualElement StudentsPage => Root.Q<VisualElement>("eval-students-page");

    private static T StudentsNamed<T>(string name) where T : VisualElement
    {
        T element = StudentsPage.Q<T>(name);
        if (element == null)
            throw new InvalidOperationException("'" + name + "' not found at step " + step);
        return element;
    }

    private static int GroupChoiceIndex(DropdownField dropdown, string groupName) => dropdown.choices.IndexOf(groupName);

    private static string GroupOfStudent(int studentId) =>
        DbScalar("SELECT COALESCE((SELECT g.nom FROM MembreGroupe m JOIN Groupe g ON g.idGroupe = m.idGroupe WHERE m.idEtudiant=" + studentId + "), '')");

    private static VisualElement EvalPage => Root.Q<VisualElement>("eval-workspace-page");

    private static T EvalNamed<T>(string name) where T : VisualElement
    {
        T element = EvalPage.Q<T>(name);
        if (element == null)
            throw new InvalidOperationException("'" + name + "' not found at step " + step);
        return element;
    }

    private static string EvalLabel(string name) => EvalNamed<Label>(name).text;

    private static string DbScalar(string sql)
    {
        using (Microsoft.Data.Sqlite.SqliteConnection c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")))
        {
            c.Open();
            using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
            {
                cmd.CommandText = sql;
                return Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }

    // ---------------- Helpers ----------------

    private static LoginController Login => UnityEngine.Object.FindAnyObjectByType<LoginController>();
    private static VisualElement Root => Login.GetComponent<UIDocument>().rootVisualElement;
    private static VisualElement Page => Root.Q<VisualElement>("question-flow-page");

    private static T Named<T>(string name) where T : VisualElement
    {
        T element = Page.Q<T>(name);
        if (element == null)
            throw new InvalidOperationException("'" + name + "' not found at step " + step);
        return element;
    }

    private static string Crumbs()
    {
        List<string> parts = new List<string>();
        foreach (VisualElement child in Page.Q<VisualElement>("qf-crumbs").Children())
        {
            if (child.ClassListContains("qf-crumb-sep"))
                continue;
            parts.Add(child is Button b ? b.text : ((Label)child).text);
        }
        return string.Join(" > ", parts);
    }

    private static string CurrentCrumb() => Page.Q<Label>("qf-crumb-current")?.text;

    private static QuestionFlowData Load() => new QuestionFlowService().LoadQuestionnaireFlow(quizId);

    private static List<FlowQuestion> Mains() =>
        Load().Questions.Where(q => q.QuestionType == "Principale").OrderBy(q => q.Order).ToList();

    private static FlowTrigger Trigger(string keyword) => Load().Triggers.FirstOrDefault(t => t.Keyword == keyword);

    private static void Submit(Button button)
    {
        if (button == null)
            throw new InvalidOperationException("Button not found at step " + step);
        using (NavigationSubmitEvent evt = NavigationSubmitEvent.GetPooled())
        {
            evt.target = button;
            button.SendEvent(evt);
        }
    }

    private static void ClickNamed(string name)
    {
        VisualElement row = Named<VisualElement>(name);
        using (ClickEvent evt = ClickEvent.GetPooled())
        {
            evt.target = row;
            row.SendEvent(evt);
        }
    }

    private static void Check(string name, bool ok)
    {
        if (ok) passed++; else failed++;
        Log((ok ? "PASS  " : "FAIL  ") + name);
    }

    private static double Shot(string name)
    {
        ScreenCapture.CaptureScreenshot(Path.Combine(SessionState.GetString(OutKey, ""), name + ".png"));
        Log("screenshot " + name);
        return 0.8;
    }

    // Removes ONLY the fixtures this tool created (temporary questionnaire, its test submissions, test students
    // with @example.invalid e-mails, test groups). Done in SQL because the app now refuses, on purpose,
    // to delete a questionnaire that has submissions.
    private static void Cleanup()
    {
        if (quizId <= 0)
            return;
        using (Microsoft.Data.Sqlite.SqliteConnection c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(Application.persistentDataPath, "InterviewSimulator.db")))
        {
            c.OpenWithForeignKeys();
            // Videos copied by the test import (only files referenced by the temporary questionnaire's submissions).
            string managed = Path.Combine(Application.persistentDataPath, "ImportedStudentVideos");
            using (Microsoft.Data.Sqlite.SqliteCommand videos = c.CreateCommand())
            {
                videos.CommandText = "SELECT cheminVideo FROM EvaluationEtudiant WHERE idQuestionnaire=@quiz AND cheminVideo <> '';";
                videos.Parameters.AddWithValue("@quiz", quizId);
                using (Microsoft.Data.Sqlite.SqliteDataReader r = videos.ExecuteReader())
                    while (r.Read())
                    {
                        string path = r.GetString(0);
                        if (path.StartsWith(managed, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                            File.Delete(path);
                    }
            }
            using (Microsoft.Data.Sqlite.SqliteTransaction tx = c.BeginTransaction())
            {
                bool hasGroups;
                using (Microsoft.Data.Sqlite.SqliteCommand probe = c.CreateCommand())
                {
                    probe.Transaction = tx;
                    probe.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='MembreGroupe';";
                    hasGroups = Convert.ToInt32(probe.ExecuteScalar()) == 1;
                }
                List<string> sql = new List<string>
                {
                    "DELETE FROM TriggersDeclenchesEtudiant WHERE idEvaluation IN (SELECT idEvaluation FROM EvaluationEtudiant WHERE idQuestionnaire=@quiz);",
                    "DELETE FROM EvaluationEtudiant WHERE idQuestionnaire=@quiz;"
                };
                if (hasGroups)
                {
                    sql.Add("DELETE FROM MembreGroupe WHERE idGroupe IN (SELECT idGroupe FROM Groupe WHERE nom LIKE 'QF test group%') OR idEtudiant IN (SELECT idEtudiant FROM Etudiant WHERE courriel LIKE '%.qftest@example.invalid');");
                    sql.Add("DELETE FROM Groupe WHERE nom LIKE 'QF test group%';");
                }
                sql.Add("DELETE FROM Etudiant WHERE courriel LIKE '%.qftest@example.invalid';");
                sql.Add("DELETE FROM MotDeclencheur WHERE idDeclencheur IN (SELECT idDeclencheur FROM Declencheur WHERE idQuestionSource IN (SELECT idQuestion FROM Question WHERE idQuestionnaire=@quiz));");
                sql.Add("DELETE FROM Declencheur WHERE idQuestionSource IN (SELECT idQuestion FROM Question WHERE idQuestionnaire=@quiz) OR idQuestionDestination IN (SELECT idQuestion FROM Question WHERE idQuestionnaire=@quiz);");
                sql.Add("DELETE FROM Question WHERE idQuestionnaire=@quiz;");
                sql.Add("DELETE FROM Questionnaire WHERE idQuestionnaire=@quiz AND titre=@title;");
                foreach (string statement in sql)
                {
                    using (Microsoft.Data.Sqlite.SqliteCommand cmd = c.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = statement;
                        cmd.Parameters.AddWithValue("@quiz", quizId);
                        cmd.Parameters.AddWithValue("@title", TempTitle);
                        cmd.ExecuteNonQuery();
                    }
                }
                tx.Commit();
            }
        }
        Check("temporary test data removed", DbScalar("SELECT COUNT(*) FROM Questionnaire WHERE idQuestionnaire=" + quizId) == "0");
        quizId = 0;
    }

    private static void Finish()
    {
        Log("Done. PASS=" + passed + " FAIL=" + failed);
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.isPlaying = false;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorSceneManager.playModeStartScene = null;
            SessionState.SetBool(ActiveKey, false);
        }
    }

    private static void Log(string message)
    {
        string outDir = SessionState.GetString(OutKey, "");
        Debug.Log("[QF CAPTURE] " + message);
        if (!string.IsNullOrEmpty(outDir))
            File.AppendAllText(Path.Combine(outDir, "capture_log.txt"), DateTime.Now.ToString("HH:mm:ss") + " " + message + Environment.NewLine);
    }
}
#endif
