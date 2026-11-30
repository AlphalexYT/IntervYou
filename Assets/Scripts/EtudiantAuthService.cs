using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

// Student accounts on this computer: sign-up, sign-in, password change, forgotten password, current level.
// Passwords and security answers are hashed like the teachers' (PasswordSecurity).
// Methods that change something return null when it worked, otherwise the message to show.
public sealed class EtudiantAuthService
{
    public const int MinimumPasswordLength = 8;
    public static string[] QuestionsSecurite => PasswordSecurity.SecurityQuestions;

    // Wrong answers to the security question (in memory): 5 mistakes -> locked 5 minutes.
    private static readonly Dictionary<string, int> wrongAnswers = new Dictionary<string, int>();
    private static readonly Dictionary<string, DateTime> lockedUntil = new Dictionary<string, DateTime>();

    // ---------------- Checks ----------------

    public static string VerifierMotDePasse(string motDePasse)
    {
        if (string.IsNullOrEmpty(motDePasse) || motDePasse.Length < MinimumPasswordLength)
            return "The password must have at least " + MinimumPasswordLength + " characters.";
        if (motDePasse.Trim() != motDePasse)
            return "The password cannot start or end with a space.";
        return null;
    }

    public static string VerifierQuestionSecurite(string question, string reponse)
    {
        if (Array.IndexOf(QuestionsSecurite, question) < 0)
            return "Choose a security question.";
        if (PasswordSecurity.NormalizeAnswer(reponse).Length < 2)
            return "Write an answer to your security question (at least 2 characters).";
        return null;
    }

    // name@domain.ext : letters, digits and . _ - + before the @ (no dot at the start, end or twice in a row)
    private static readonly Regex Email = new Regex(@"^[a-z0-9_+-]+(\.[a-z0-9_+-]+)*@[a-z0-9-]+(\.[a-z0-9-]+)+$");

    public static bool CourrielValide(string courriel) => courriel != null && Email.IsMatch(courriel.Trim().ToLowerInvariant());

    // ---------------- Account ----------------

    // Creates the account and signs the student in.
    public string Inscrire(string prenom, string nom, string courriel, string motDePasse, string question, string reponse)
    {
        string email = (courriel ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(prenom) || string.IsNullOrWhiteSpace(nom) || email == "" || string.IsNullOrEmpty(motDePasse))
            return "Please complete all fields.";
        if (!CourrielValide(email))
            return "Use a valid email address.";
        string error = VerifierMotDePasse(motDePasse) ?? VerifierQuestionSecurite(question, reponse);
        if (error != null)
            return error;

        using (SqliteConnection db = Db.Open())
        {
            if (db.Number("SELECT COUNT(*) FROM Etudiant WHERE lower(courriel)=@email", "@email", email) > 0)
                return "This email address is already registered.";
            db.Exec(@"INSERT INTO Etudiant(prenom, nom, courriel, motDePasseHash, questionSecurite, reponseSecuriteHash)
                      VALUES(@first, @last, @email, @hash, @question, @answer)",
                "@first", prenom.Trim(), "@last", nom.Trim(), "@email", email, "@hash", PasswordSecurity.Hash(motDePasse),
                "@question", question, "@answer", PasswordSecurity.Hash(PasswordSecurity.NormalizeAnswer(reponse)));
            OuvrirSession(db.LastId(), prenom.Trim(), nom.Trim(), email);
        }
        return null;
    }

    // Signs the student in (true) or not (false).
    public bool Connecter(string courriel, string motDePasse)
    {
        string email = (courriel ?? "").Trim().ToLowerInvariant();
        using (SqliteConnection db = Db.Open())
        {
            var found = db.Rows("SELECT idEtudiant, prenom, nom, motDePasseHash FROM Etudiant WHERE lower(courriel)=@email",
                r => new { Id = r.Int(0), First = r.Str(1), Last = r.Str(2), Hash = r.Str(3) }, "@email", email);
            if (found.Count == 0 || !PasswordSecurity.Verify(motDePasse, found[0].Hash))
                return false;
            OuvrirSession(found[0].Id, found[0].First, found[0].Last, email);
            return true;
        }
    }

    private static void OuvrirSession(int id, string prenom, string nom, string courriel)
    {
        SessionEtudiant.Ouvrir(id, prenom, nom);
        SessionEtudiant.Courriel = courriel;
    }

    public string ChangerMotDePasse(int idEtudiant, string ancien, string nouveau)
    {
        string error = VerifierMotDePasse(nouveau);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
        {
            if (!PasswordSecurity.Verify(ancien, db.Text("SELECT motDePasseHash FROM Etudiant WHERE idEtudiant=@id", "@id", idEtudiant)))
                return "Current password is incorrect.";
            db.Exec("UPDATE Etudiant SET motDePasseHash=@hash WHERE idEtudiant=@id", "@hash", PasswordSecurity.Hash(nouveau), "@id", idEtudiant);
        }
        return null;
    }

    // ---------------- Forgotten password ----------------

    // The security question of this account (by e-mail or by id), or null.
    public string QuestionDe(string courriel)
    {
        using (SqliteConnection db = Db.Open())
            return db.Text("SELECT questionSecurite FROM Etudiant WHERE lower(courriel)=lower(@email)", "@email", (courriel ?? "").Trim());
    }

    public string QuestionDe(int idEtudiant)
    {
        using (SqliteConnection db = Db.Open())
            return db.Text("SELECT questionSecurite FROM Etudiant WHERE idEtudiant=@id", "@id", idEtudiant);
    }

    // Checks the answer, then sets the new password.
    public string ReinitialiserMotDePasse(string courriel, string reponse, string nouveau)
    {
        string email = (courriel ?? "").Trim().ToLowerInvariant();
        if (lockedUntil.TryGetValue(email, out DateTime until) && DateTime.Now < until)
            return "Too many wrong answers. Try again in a few minutes.";
        string error = VerifierMotDePasse(nouveau);
        if (error != null)
            return error;

        using (SqliteConnection db = Db.Open())
        {
            var found = db.Rows("SELECT idEtudiant, reponseSecuriteHash FROM Etudiant WHERE lower(courriel)=@email",
                r => new { Id = r.Int(0), Answer = r.Str(1) }, "@email", email);
            if (found.Count == 0)
                return "No account was found with this email address.";
            if (found[0].Answer == "")
                return "This account has no security question. Ask your teacher for help.";

            if (!PasswordSecurity.Verify(PasswordSecurity.NormalizeAnswer(reponse), found[0].Answer))
            {
                int count = (wrongAnswers.TryGetValue(email, out int previous) ? previous : 0) + 1;
                wrongAnswers[email] = count;
                if (count < 5)
                    return "The answer is not correct. " + (5 - count) + " attempt(s) left.";
                wrongAnswers[email] = 0;
                lockedUntil[email] = DateTime.Now.AddMinutes(5);
                return "Too many wrong answers. Try again in a few minutes.";
            }

            db.Exec("UPDATE Etudiant SET motDePasseHash=@hash WHERE idEtudiant=@id", "@hash", PasswordSecurity.Hash(nouveau), "@id", found[0].Id);
        }
        wrongAnswers.Remove(email);
        lockedUntil.Remove(email);
        return null;
    }

    // My Account: sets or changes the security question (asks for the current password).
    public string DefinirQuestionSecurite(int idEtudiant, string motDePasseActuel, string question, string reponse)
    {
        string error = VerifierQuestionSecurite(question, reponse);
        if (error != null)
            return error;
        using (SqliteConnection db = Db.Open())
        {
            if (!PasswordSecurity.Verify(motDePasseActuel, db.Text("SELECT motDePasseHash FROM Etudiant WHERE idEtudiant=@id", "@id", idEtudiant)))
                return "Current password is incorrect.";
            db.Exec("UPDATE Etudiant SET questionSecurite=@question, reponseSecuriteHash=@answer WHERE idEtudiant=@id",
                "@question", question, "@answer", PasswordSecurity.Hash(PasswordSecurity.NormalizeAnswer(reponse)), "@id", idEtudiant);
        }
        return null;
    }

    // ---------------- Level ----------------

    // Level shown on the dashboard: the one named in the last imported assignment.
    public static string NomNiveauActuel(int idEtudiant)
    {
        using (SqliteConnection db = Db.Open())
        {
            string level = db.Text(@"SELECT COALESCE(NULLIF(trim(e.nomNiveauActuel), ''), n.nom) FROM Etudiant e
                                      LEFT JOIN Niveau n ON n.idNiveau = e.idNiveau_Actuel WHERE e.idEtudiant=@id", "@id", idEtudiant);
            return string.IsNullOrWhiteSpace(level) ? "Unassigned Level" : level;
        }
    }

    // Called after importing an assignment: keeps the level name of the teacher's file.
    public static void DefinirNiveauDepuisDevoir(int idEtudiant, string nomNiveau, int idNiveau)
    {
        using (SqliteConnection db = Db.Open())
            db.Exec(@"UPDATE Etudiant SET nomNiveauActuel=@name,
                          idNiveau_Actuel=COALESCE((SELECT idNiveau FROM Niveau WHERE idNiveau=@level), idNiveau_Actuel)
                      WHERE idEtudiant=@id",
                "@name", (nomNiveau ?? "").Trim(), "@level", idNiveau, "@id", idEtudiant);
    }
}
