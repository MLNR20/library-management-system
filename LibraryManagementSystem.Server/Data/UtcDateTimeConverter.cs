using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LibraryManagementSystem.Server.Data
{
    // SQL Server's datetime2 keeps no time zone, so a time comes back as "unspecified" and goes out in JSON without a "Z",
    // which a browser reads as its own local time. Every time stored here is UTC: this marks it as such when it is read.
    public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
