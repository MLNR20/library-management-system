namespace LibraryManagementSystem.Server.Settings
{
    // Reads NAME=value lines from a local .env file into environment variables, where ASP.NET Core's configuration picks
    // them up (ConnectionStrings__DefaultConnection). A variable that is already set wins, and a missing file is fine: a
    // deployed server gets its settings from the host.
    public static class DotEnvFile
    {
        public static void Load(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            foreach (var line in File.ReadLines(path))
            {
                var entry = line.Trim();

                // Split at the first "=": a connection string holds more of them.
                var equals = entry.IndexOf('=');
                if (equals <= 0 || entry.StartsWith('#'))
                {
                    continue;
                }

                var name = entry[..equals].TrimEnd();
                var value = entry[(equals + 1)..].Trim();
                if (value.Length >= 2 && value[0] is '"' or '\'' && value[^1] == value[0])
                {
                    value = value[1..^1];
                }

                if (Environment.GetEnvironmentVariable(name) is null)
                {
                    Environment.SetEnvironmentVariable(name, value);
                }
            }
        }
    }
}
