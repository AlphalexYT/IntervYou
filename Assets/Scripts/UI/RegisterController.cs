using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using Microsoft.Data.Sqlite;

public class RegisterController : MonoBehaviour
{
    private TextField firstNameField;
    private TextField lastNameField;
    private TextField emailField;
    private TextField passwordField;
    private TextField confirmField;
    private Label errorLabel;
    private Button registerBtn;

    private NavigationController navigationController;
    private string connectionString;

    public void Initialize(VisualElement root, NavigationController nav)
    {
        navigationController = nav;
        string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
        connectionString = $"Data Source={dbPath}";

        // Liaisons UXML
        firstNameField = root.Q<TextField>("reg-firstname-field");
        lastNameField = root.Q<TextField>("reg-lastname-field");
        emailField = root.Q<TextField>("reg-email-field");
        passwordField = root.Q<TextField>("reg-password-field");
        confirmField = root.Q<TextField>("reg-confirm-field");
        errorLabel = root.Q<Label>("reg-error-label");
        registerBtn = root.Q<Button>("register-action-button");

        if (registerBtn != null) registerBtn.clicked += HandleRegister;
    }

    private void HandleRegister()
    {
        if (errorLabel == null) return;

        string firstName = firstNameField.value;
        string lastName = lastNameField.value;
        string email = emailField.value?.Trim();
        string password = passwordField.value;
        string confirm = confirmField.value;

        // 1. Validations de base
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName) ||
            string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ShowError("❌ Please fill in all fields.");
            return;
        }

        if (password != confirm)
        {
            ShowError("❌ Passwords do not match.");
            return;
        }

        if (!email.Contains("@") || !email.Contains("."))
        {
            ShowError("❌ Please enter a valid email address.");
            return;
        }

        // 2. Écriture SQLite réelle dans la table Enseignant
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();

                // Sécurité : Vérifier si le courriel existe déjà
                string checkSql = "SELECT COUNT(*) FROM Enseignant WHERE courriel = @email;";
                using (var checkCmd = connection.CreateCommand())
                {
                    checkCmd.CommandText = checkSql;
                    checkCmd.Parameters.AddWithValue("@email", email);
                    int exists = Convert.ToInt32(checkCmd.ExecuteScalar());
                    if (exists > 0)
                    {
                        ShowError("❌ This email address is already registered.");
                        return;
                    }
                }

                // Insertion du nouveau prof
                string insertSql = @"
                    INSERT INTO Enseignant (nom, prenom, courriel, motDePasseHash) 
                    VALUES (@nom, @prenom, @email, @pass);";

                using (var insertCmd = connection.CreateCommand())
                {
                    insertCmd.CommandText = insertSql;
                    insertCmd.Parameters.AddWithValue("@nom", lastName);
                    insertCmd.Parameters.AddWithValue("@prenom", firstName);
                    insertCmd.Parameters.AddWithValue("@email", email);
                    insertCmd.Parameters.AddWithValue("@pass", password); // Stockage direct ou hash selon votre auth existante

                    insertCmd.ExecuteNonQuery();
                }
            }

            // 3. Succès ! Nettoyage et redirection
            Debug.Log($"[REGISTER] 🟢 Enseignant inséré avec succès en BD : {firstName} {lastName}");
            ClearFields();

            // Renvoie l'utilisateur au Login
            navigationController.ShowLoginScreenOnly();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[REGISTER SQL] Échec de l'insertion : {ex.Message}");
            ShowError("❌ Database error during account creation.");
        }
    }

    private void ShowError(string msg)
    {
        errorLabel.text = msg;
    }

    private void ClearFields()
    {
        if (firstNameField != null) firstNameField.value = string.Empty;
        if (lastNameField != null) lastNameField.value = string.Empty;
        if (emailField != null) emailField.value = string.Empty;
        if (passwordField != null) passwordField.value = string.Empty;
        if (confirmField != null) confirmField.value = string.Empty;
        if (errorLabel != null) errorLabel.text = string.Empty;
    }
}
