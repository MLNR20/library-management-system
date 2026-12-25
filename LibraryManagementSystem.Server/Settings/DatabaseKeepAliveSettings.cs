namespace LibraryManagementSystem.Server.Settings
{
    // For a hosted database that pauses when nobody uses it (Neon does after five minutes).
    public class DatabaseKeepAliveSettings
    {
        public const string SectionName = "DatabaseKeepAlive";

        // How often the database is asked something, in seconds. 0 is off. It has to be shorter than the database's idle
        // limit to keep it awake, and a database that never pauses uses its host's compute allowance all month.
        public int Seconds { get; set; }
    }
}
