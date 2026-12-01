using Microsoft.Data.Sqlite;
using UnityEngine;

// Creates the database tables when a scene starts (on the DataBaseManager object of both paths).
public class S_DataBaseManager : MonoBehaviour
{
    private void Start()
    {
        // Ajout de la ligne ci-dessous pour trouver la BD
        Debug.Log("Base SQLite : " + Db.FilePath);
        using (SqliteConnection db = Db.Open())
            TenantSchema.Initialize(db);
    }
}
