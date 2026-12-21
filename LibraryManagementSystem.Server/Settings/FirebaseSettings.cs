namespace LibraryManagementSystem.Server.Settings
{
    // Social sign-in (Google) goes through Firebase Authentication. Firebase only proves who the person is;
    // the account, roles and sessions stay in this app's own database. Leave ProjectId empty to switch social sign-in off.
    public class FirebaseSettings
    {
        public const string SectionName = "Firebase";

        // Not a secret: the project id from the Firebase console (Project settings).
        public string ProjectId { get; set; } = string.Empty;

        // A secret: the service account key from Project settings > Service accounts, as the JSON itself or the path of the
        // file. Needed to remove deactivated accounts from Firebase; Google sign-in works without it.
        public string ServiceAccount { get; set; } = string.Empty;
    }
}
