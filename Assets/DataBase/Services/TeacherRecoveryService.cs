using System;
using System.Text;
using Microsoft.Data.Sqlite;

// Forgotten teacher password (the app is offline, so no e-mail is sent). Two ways to prove who you are:
//  A. the answer to the security question chosen at sign-up (or in My Account);
//  B. the school's teacher access code (TeacherAccessCode), if the answer is forgotten.
// Only hashes are stored. After 5 failures, resets are blocked for 60 seconds.
// Every method returns null when it worked, otherwise the message to show.
public class TeacherRecoveryService
{
    public static string[] Questions => EtudiantAuthService.QuestionsSecurite; // same questions as the students

    private static int failures;
    private static DateTime lockedUntil = DateTime.MinValue;

    public static string ValidateQuestion(string question, string answer)
    {
        if (Array.IndexOf(Questions, question) < 0)
            return "Choose a security question.";
        if (Normalize(answer).Length < 2)
            return "Write an answer to your security question (at least 2 characters).";
        return null;
    }

    // Saves or replaces the question of a teacher (inside the caller's transaction when there is one).
    public static void SaveQuestion(SqliteConnection db, int teacherId, string question, string answer)
    {
        db.Exec(@"INSERT OR REPLACE INTO QuestionSecuriteEnseignant(idEnseignant, question, reponseHash, dateModification)
                  VALUES(@id, @question, @hash, date('now'))",
            "@id", teacherId, "@question", question, "@hash", PasswordSecurity.Hash(Normalize(answer)));
    }

    // My Account: changing the question asks for the current password.
    public string SetQuestion(int teacherId, string currentPassword, string question, string answer)
    {
        string error = ValidateQuestion(question, answer);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
        {
            string hash = db.Text("SELECT motDePasseHash FROM Enseignant WHERE idEnseignant=@id", "@id", teacherId);
            if (!PasswordSecurity.Verify(currentPassword, hash))
                return "Your current password is not correct.";
            SaveQuestion(db, teacherId, question, answer);
        }
        return null;
    }

    public string QuestionOf(int teacherId)
    {
        using (SqliteConnection db = Db.Open())
            return db.Text("SELECT question FROM QuestionSecuriteEnseignant WHERE idEnseignant=@id", "@id", teacherId);
    }

    // Question to show on the "Forgot password" card (null: no account or no question for this e-mail).
    public string QuestionForEmail(string email)
    {
        using (SqliteConnection db = Db.Open())
            return db.Text(@"SELECT q.question FROM QuestionSecuriteEnseignant q JOIN Enseignant e ON e.idEnseignant = q.idEnseignant
                             WHERE lower(e.courriel) = lower(@email)", "@email", email.Trim());
    }

    public string ResetWithSecurityAnswer(string email, string answer, string newPassword, string confirm)
    {
        return Reset(email, newPassword, confirm, "The e-mail or the answer is not correct.", (db, teacherId) =>
            PasswordSecurity.Verify(Normalize(answer),
                db.Text("SELECT reponseHash FROM QuestionSecuriteEnseignant WHERE idEnseignant=@id", "@id", teacherId)));
    }

    public string ResetWithAccessCode(string email, string accessCode, string newPassword, string confirm)
    {
        return Reset(email, newPassword, confirm, "The e-mail or the school access code is not correct.", (db, teacherId) =>
            TeacherAccessCode.Verify(accessCode) == TeacherAccessCode.Result.Valid);
    }

    private string Reset(string email, string newPassword, string confirm, string wrongProofMessage,
        Func<SqliteConnection, int, bool> proof)
    {
        if (DateTime.Now < lockedUntil)
            return "Too many failed attempts. Try again in a minute.";
        if (string.IsNullOrWhiteSpace(email))
            return "Enter your e-mail address.";
        if (newPassword.Length < 8)
            return "The new password must have at least 8 characters.";
        if (newPassword != confirm)
            return "The two passwords are different.";

        using (SqliteConnection db = Db.Open())
        {
            int teacherId = (int)db.Number("SELECT idEnseignant FROM Enseignant WHERE lower(courriel)=lower(@email)", "@email", email.Trim());
            if (teacherId == 0 || !proof(db, teacherId))
            {
                failures++;
                if (failures >= 5)
                {
                    failures = 0;
                    lockedUntil = DateTime.Now.AddSeconds(60);
                }
                return wrongProofMessage;
            }

            db.Exec("UPDATE Enseignant SET motDePasseHash=@hash WHERE idEnseignant=@id",
                "@hash", PasswordSecurity.Hash(newPassword), "@id", teacherId);
        }
        failures = 0;
        return null;
    }

    // Capitals, accents, punctuation and extra spaces are ignored: "Montréal !" = "montreal" (same rule as the students).
    private static string Normalize(string answer)
    {
        string decomposed = (answer ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder kept = new StringBuilder();
        foreach (char c in decomposed)
            if (char.IsLetterOrDigit(c))
                kept.Append(c);
            else if (char.IsWhiteSpace(c) || char.IsPunctuation(c))
                kept.Append(' ');
        return string.Join(" ", kept.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
    }
}
