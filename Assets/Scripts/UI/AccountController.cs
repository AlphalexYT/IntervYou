using System;
using System.IO;
using Microsoft.Data.Sqlite;
using UnityEngine;
using UnityEngine.UIElements;
public class AccountController : MonoBehaviour
{
    private Label firstNameLabel,lastNameLabel,emailLabel,roleLabel,statusLabel; private TextField currentPasswordField,newPasswordField,confirmPasswordField;
    private Button updatePasswordBtn; private string connectionString; private S_Enseignant activeTeacherProfile; private VisualElement rootVisualElement; private bool isUpdatingPassword;
    public void Initialize(VisualElement root)
    {
        if(root==null||rootVisualElement==root)return;rootVisualElement=root;connectionString="Data Source="+Path.Combine(Application.persistentDataPath,"InterviewSimulator.db");
        firstNameLabel=root.Q<Label>("account-firstname-label");lastNameLabel=root.Q<Label>("account-lastname-label");emailLabel=root.Q<Label>("account-email-label");roleLabel=root.Q<Label>("account-role-label");
        currentPasswordField=root.Q<TextField>("current-password-field");newPasswordField=root.Q<TextField>("new-password-field");confirmPasswordField=root.Q<TextField>("confirm-password-field");statusLabel=root.Q<Label>("password-status-label");updatePasswordBtn=root.Q<Button>("update-password-button");
        if(updatePasswordBtn!=null){updatePasswordBtn.clicked-=HandlePasswordUpdate;updatePasswordBtn.clicked+=HandlePasswordUpdate;}
    }
    public void SetupProfileData(S_Enseignant t){if(t==null)return;activeTeacherProfile=t;if(firstNameLabel!=null)firstNameLabel.text=t.Prenom;if(lastNameLabel!=null)lastNameLabel.text=t.Nom;if(emailLabel!=null)emailLabel.text=t.Courriel;if(roleLabel!=null)roleLabel.text="Teacher";ClearFields();SetStatus(string.Empty,false);}
    private void HandlePasswordUpdate()
    {
        if(isUpdatingPassword||activeTeacherProfile==null||!TeacherSession.IsAuthenticated||activeTeacherProfile.IdEnseignant!=TeacherSession.CurrentTeacherId||currentPasswordField==null||newPasswordField==null||confirmPasswordField==null)return;
        isUpdatingPassword=true;updatePasswordBtn?.SetEnabled(false);
        try
        {
            string current=currentPasswordField.value,next=newPasswordField.value,confirm=confirmPasswordField.value;
            if(string.IsNullOrWhiteSpace(current)||string.IsNullOrWhiteSpace(next)||string.IsNullOrWhiteSpace(confirm)){SetStatus("Please fill in all fields.",false);return;}
            if(!PasswordSecurity.Verify(current,activeTeacherProfile.MotDePasseHash)){SetStatus("The current password is incorrect.",false);return;}if(next!=confirm){SetStatus("The new passwords do not match.",false);return;}if(next.Length<8){SetStatus("Password must be at least 8 characters long.",false);return;}
            string hash=PasswordSecurity.Hash(next);
            using(SqliteConnection c=new SqliteConnection(connectionString)){c.OpenWithForeignKeys();using(SqliteCommand q=c.CreateCommand()){q.CommandText="UPDATE Enseignant SET motDePasseHash=@hash WHERE idEnseignant=@id AND idEnseignant=@teacher;";q.Parameters.AddWithValue("@hash",hash);q.Parameters.AddWithValue("@id",activeTeacherProfile.IdEnseignant);q.Parameters.AddWithValue("@teacher",TeacherSession.CurrentTeacherId);if(q.ExecuteNonQuery()==1){activeTeacherProfile.MotDePasseHash=hash;SetStatus("Password updated successfully.",true);ClearFields();}else SetStatus("No account was updated.",false);}}
        }
        catch(Exception ex){Debug.LogError("[ACCOUNT] Password update failed: "+ex.Message);SetStatus("An error occurred while updating the account.",false);}
        finally{isUpdatingPassword=false;updatePasswordBtn?.SetEnabled(true);}
    }
    private void SetStatus(string m,bool ok){if(statusLabel==null)return;statusLabel.text=m;statusLabel.EnableInClassList("status-success",ok&&!string.IsNullOrEmpty(m));statusLabel.EnableInClassList("status-error",!ok&&!string.IsNullOrEmpty(m));}
    private void ClearFields(){if(currentPasswordField!=null)currentPasswordField.value=string.Empty;if(newPasswordField!=null)newPasswordField.value=string.Empty;if(confirmPasswordField!=null)confirmPasswordField.value=string.Empty;}
}