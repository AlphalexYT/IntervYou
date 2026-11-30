using Microsoft.Data.Sqlite;

// Teacher sign-in.
public class AuthService
{
    public bool Authenticate(string email, string password)
    {
        using (SqliteConnection db = Db.Open())
        {
            string hash = db.Text("SELECT motDePasseHash FROM Enseignant WHERE lower(courriel)=lower(@email)", "@email", email.Trim());
            return PasswordSecurity.Verify(password, hash);
        }
    }

    public S_Enseignant GetTeacherProfile(string email) => FindTeacher("lower(courriel)=lower(@key)", email.Trim());

    public S_Enseignant GetTeacher(int teacherId) => FindTeacher("idEnseignant=@key", teacherId);

    private static S_Enseignant FindTeacher(string condition, object key)
    {
        using (SqliteConnection db = Db.Open())
        {
            var teachers = db.Rows("SELECT idEnseignant, prenom, nom, courriel, dateCreation FROM Enseignant WHERE " + condition,
                r => new S_Enseignant { IdEnseignant = r.Int(0), Prenom = r.Str(1), Nom = r.Str(2), Courriel = r.Str(3), DateCreation = r.Str(4) },
                "@key", key);
            return teachers.Count > 0 ? teachers[0] : null;
        }
    }
}
