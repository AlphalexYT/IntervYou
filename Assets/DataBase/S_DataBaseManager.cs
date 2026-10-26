using Microsoft.Data.Sqlite;
using System;
using System.IO;
using UnityEngine;

public class S_DataBaseManager : MonoBehaviour
{
    private void Start()
    {
        try
        {
            string dbPath = Path.Combine(Application.persistentDataPath, "InterviewSimulator.db");
            Debug.Log("========================================\nDATABASE ABSOLUTE PATH:\n" + dbPath + "\n========================================");
            using (SqliteConnection connection = new SqliteConnection("Data Source=" + dbPath))
            {
                connection.OpenWithForeignKeys();
                TenantSchema.Initialize(connection);
            }
            Debug.Log("Database initialized with tenant isolation and SQLite foreign keys enabled.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[Database] Initialization failed:\n" + exception);
        }
    }
}