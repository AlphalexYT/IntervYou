using Microsoft.Data.Sqlite;
using UnityEngine;

// Creates the database tables when a scene starts (on the DataBaseManager object of both paths).
public class S_DataBaseManager : MonoBehaviour
{
    private void Start()
    {
        using (SqliteConnection db = Db.Open())
            TenantSchema.Initialize(db);
    }
}
