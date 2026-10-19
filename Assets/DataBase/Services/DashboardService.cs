using Microsoft.Data.Sqlite;
using System;
using System.IO;
using UnityEngine;

public class DashboardService
{
    private string connectionString;

    public DashboardService()
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";
    }

    // 🌟 VÉRIFICATION ET CRÉATION AUTOMATIQUE DES TABLES MANQUANTES
    private void CreateTablesIfMissing()
    {
        string sql = @"
            CREATE TABLE IF NOT EXISTS EvaluationEtudiant (
                idEvaluation INTEGER PRIMARY KEY AUTOINCREMENT,
                nomEtudiant TEXT NOT NULL,
                prenomEtudiant TEXT NOT NULL,
                courrielEtudiant TEXT,
                idNiveau INTEGER NOT NULL,
                idQuestionnaire INTEGER NOT NULL,
                cheminVideo TEXT NOT NULL,
                noteAjustee REAL DEFAULT 0,
                commentaireEnseignant TEXT,
                estCorrige INTEGER DEFAULT 0, 
                dateSoumission TEXT
            );

            CREATE TABLE IF NOT EXISTS TriggersDeclenchesEtudiant (
                idTrack INTEGER PRIMARY KEY AUTOINCREMENT,
                idEvaluation INTEGER NOT NULL,
                idQuestion INTEGER NOT NULL,
                motCleDetecte TEXT NOT NULL,
                pointsGagnes INTEGER NOT NULL,
                FOREIGN KEY(idEvaluation) REFERENCES EvaluationEtudiant(idEvaluation)
            );";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.ExecuteNonQuery();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DashboardService] Échec de la création automatique des tables : {ex.Message}");
        }
    }

    // Récupère les 3 totaux de manière sécurisée
    public (int levels, int questions, int evaluations) GetDashboardStats()
    {
        // 🔥 ÉTAPE DE SÉCURITÉ : On s'assure que les tables existent d'abord !
        CreateTablesIfMissing();

        int levelsCount = 0;
        int questionsCount = 0;
        int evaluationsCount = 0;

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                // 1. Compter les Niveaux
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM Niveau;";
                    levelsCount = Convert.ToInt32(cmd.ExecuteScalar());
                }

                // 2. Compter les Questions
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM Question;";
                    questionsCount = Convert.ToInt32(cmd.ExecuteScalar());
                }

                // 3. Compter les Évaluations non corrigées
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM EvaluationEtudiant WHERE estCorrige = 0;";
                    evaluationsCount = Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DashboardService] Erreur lors du calcul des KPI : {ex.Message}");
        }

        return (levelsCount, questionsCount, evaluationsCount);
    }
}
