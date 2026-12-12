using LibraryManagementSystem.Server.Settings;
using Npgsql;

namespace LibraryManagementSystem.Server.Tests.Settings
{
    public sealed class PostgresConnectionStringTests
    {
        private static NpgsqlConnectionStringBuilder Parse(string url) => new(PostgresConnectionString.Normalize(url));

        [Fact]
        public void A_hosted_database_url_becomes_a_connection_string()
        {
            var result = Parse("postgresql://owner:secret@db.example.com/library?sslmode=require&channel_binding=require");

            Assert.Equal("db.example.com", result.Host);
            Assert.Equal("library", result.Database);
            Assert.Equal("owner", result.Username);
            Assert.Equal("secret", result.Password);
            Assert.Equal(SslMode.Require, result.SslMode);
            Assert.Equal(ChannelBinding.Require, result.ChannelBinding);
        }

        [Fact]
        public void The_short_scheme_a_port_and_encoded_characters_are_read()
        {
            var result = Parse("  postgres://owner:p%40ss%3Bword@localhost:6543/library?sslmode=verify-full&application_name=x  ");

            Assert.Equal(6543, result.Port);
            Assert.Equal("p@ss;word", result.Password);
            Assert.Equal(SslMode.VerifyFull, result.SslMode);
        }

        [Theory]
        [InlineData("Host=localhost;Database=library;Username=owner;Password=secret")]
        [InlineData("")]
        public void Any_other_value_is_left_as_it_is(string value)
        {
            Assert.Equal(value, PostgresConnectionString.Normalize(value));
        }

        [Fact]
        public void A_broken_url_is_refused_without_repeating_it()
        {
            var error = Assert.Throws<FormatException>(() => PostgresConnectionString.Normalize("postgresql://owner:secret@"));

            Assert.DoesNotContain("secret", error.Message);
        }
    }
}
