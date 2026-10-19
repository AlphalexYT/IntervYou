using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using Microsoft.Data.Sqlite;

public class AccountController : MonoBehaviour
{
    private Label firstNameLabel;
    private Label lastNameLabel;
    private Label emailLabel;

    private TextField currentPasswordFile;
    private TextField newPasswordFile;
    private TextField confirmPasswordFile;
    private Label statusLabel;
    private Button updatePasswordBtn;

    private string connectionString;
    private S_Enseignant activeTeacherProfile;

    public void Initialize(VisualElement root)
    {
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";

        // 1. Liaison des éléments d'affichage de profil
        firstNameLabel = root.Q<Label>("account-firstname-label");
        lastNameLabel = root.Q<Label>("account-lastname-label");
        emailLabel = root.Q<Label>("account-email-label");

        // 2. Liaison du formulaire de changement de mot de passe
        currentPasswordFile = root.Q<TextField>("current-password-field");
        newPasswordFile = root.Q<TextField>("new-password-field");
        confirmPasswordFile = root.Q<TextField>("confirm-password-field");
        statusLabel = root.Q<Label>("password-status-label");
        updatePasswordBtn = root.Q<Button>("update-password-button");

        if (updatePasswordBtn != null)
        {
            updatePasswordBtn.clicked += HandlePasswordUpdate;
        }
    }

    // Appelée par le LoginController pour mémoriser qui est connecté et mettre à jour le profil à l'écran
    public void SetupProfileData(S_Enseignant prof)
    {
        if (prof == null) return;
        activeTeacherProfile = prof;

        if (firstNameLabel != null) firstNameLabel.text = prof.Prenom;
        if (lastNameLabel != null) lastNameLabel.text = prof.Nom;
        if (emailLabel != null) emailLabel.text = prof.Courriel;

        ClearPasswordFields();
    }

    private void HandlePasswordUpdate()
    {
        if (activeTeacherProfile == null || statusLabel == null) return;

        string currentInput = currentPasswordFile.value;
        string newInput = newPasswordFile.value;
        string confirmInput = confirmPasswordFile.value;

        // Validations de base du formulaire
        if (string.IsNullOrWhiteSpace(currentInput) || string.IsNullOrWhiteSpace(newInput) || string.IsNullOrWhiteSpace(confirmInput))
        {
            statusLabel.text = "❌ Please fill in all fields.";
            statusLabel.style.color = new StyleColor(Color.red);
            return;
        }

        if (currentInput != activeTeacherProfile.MotDePasseHash)
        {
            statusLabel.text = "❌ Current password is incorrect.";
            statusLabel.style.color = new StyleColor(Color.red);
            return;
        }

        if (newInput != confirmInput)
        {
            statusLabel.text = "❌ New passwords do not match.";
            statusLabel.style.color = new StyleColor(Color.red);
            return;
        }

        if (newInput.Length < 4) // Sécurité minimale de test
        {
            statusLabel.text = "❌ Password must be at least 4 characters long.";
            statusLabel.style.color = new StyleColor(Color.red);
            return;
        }

        // Requête SQLite d'écriture réelle pour changer le mot de passe
        string sql = "UPDATE Enseignant SET motDePasseHash = @newPass WHERE idEnseignant = @id;";

        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@newPass", newInput);
                    command.Parameters.AddWithValue("@id", activeTeacherProfile.IdEnseignant);

                    int rows = command.ExecuteNonQuery();
                    if (rows > 0)
                    {
                        // Met à jour la mémoire locale du profil enseignant
                        activeTeacherProfile.MotDePasseHash = newInput;

                        statusLabel.text = "🟢 Password successfully updated!";
                        statusLabel.style.color = new StyleColor(new Color(0.18f, 0.49f, 0.31f)); // Vert succès
                        ClearPasswordFields();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ACCOUNT SQL] Échec de mise à jour du mot de passe : {ex.Message}");
            statusLabel.text = "❌ Database error during update.";
            statusLabel.style.color = new StyleColor(Color.red);
        }
    }

    private void ClearPasswordFields()
    {
        if (currentPasswordFile != null) currentPasswordFile.value = string.Empty;
        if (newPasswordFile != null) newPasswordFile.value = string.Empty;
        if (confirmPasswordFile != null) confirmPasswordFile.value = string.Empty;
    }
}
