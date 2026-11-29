using LibraryManagementSystem.Server.Settings;

namespace LibraryManagementSystem.Server.Tests.Settings
{
    public sealed class DotEnvFileTests : IDisposable
    {
        // Unique names, so the process-wide environment of other tests is left alone.
        private readonly string prefix = $"LMS_ENV_{Guid.NewGuid():N}_";
        private readonly string path = Path.GetTempFileName();

        public void Dispose()
        {
            File.Delete(path);

            foreach (var name in new[] { "CONNECTION", "QUOTED", "ALREADY_SET", "COMMENTED" })
            {
                Environment.SetEnvironmentVariable(prefix + name, null);
            }
        }

        private string? Read(string name) => Environment.GetEnvironmentVariable(prefix + name);

        [Fact]
        public void A_value_keeps_everything_after_the_first_equals_sign()
        {
            File.WriteAllText(path, $"{prefix}CONNECTION=Host=db;SSL Mode=Require\n");

            DotEnvFile.Load(path);

            Assert.Equal("Host=db;SSL Mode=Require", Read("CONNECTION"));
        }

        [Fact]
        public void Surrounding_quotes_are_removed_and_comments_are_skipped()
        {
            File.WriteAllText(path, $"# {prefix}COMMENTED=no\n\n{prefix}QUOTED=\"in quotes\"\n");

            DotEnvFile.Load(path);

            Assert.Equal("in quotes", Read("QUOTED"));
            Assert.Null(Read("COMMENTED"));
        }

        [Fact]
        public void A_variable_that_is_already_set_wins()
        {
            Environment.SetEnvironmentVariable(prefix + "ALREADY_SET", "from the host");
            File.WriteAllText(path, $"{prefix}ALREADY_SET=from the file\n");

            DotEnvFile.Load(path);

            Assert.Equal("from the host", Read("ALREADY_SET"));
        }

        [Fact]
        public void A_missing_file_is_ignored() => DotEnvFile.Load(path + ".missing");
    }
}
