using Npgsql;

namespace LibraryManagementSystem.Server.Settings
{
    // Hosted databases such as Neon show their address as postgresql://user:password@host/database?sslmode=require,
    // which Npgsql cannot read. This turns that form into the Host=...;Database=... one and leaves any other value alone.
    public static class PostgresConnectionString
    {
        public static string Normalize(string value)
        {
            var text = value.Trim();
            if (!text.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
                && !text.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }

            // The messages never repeat the address: it holds the password, and startup errors are logged.
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            {
                throw new FormatException("The database address is not a valid postgresql:// URL.");
            }

            var user = uri.UserInfo.Split(':', 2);
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
                Username = Uri.UnescapeDataString(user[0]),
            };

            if (user.Length == 2)
            {
                builder.Password = Uri.UnescapeDataString(user[1]);
            }

            if (uri.Port > 0)
            {
                builder.Port = uri.Port;
            }

            // Only the two settings that change how the connection is secured are read; others are ignored.
            foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=', 2);
                if (parts.Length != 2)
                {
                    continue;
                }

                var setting = Uri.UnescapeDataString(parts[1]).Replace("-", string.Empty);
                switch (parts[0].ToLowerInvariant())
                {
                    case "sslmode":
                        builder.SslMode = Enum.Parse<SslMode>(setting, ignoreCase: true);
                        break;
                    case "channel_binding":
                        builder.ChannelBinding = Enum.Parse<ChannelBinding>(setting, ignoreCase: true);
                        break;
                }
            }

            return builder.ConnectionString;
        }
    }
}
