namespace LibraryManagementSystem.Server.Models
{
    // What every table of the newer models shares: one Guid key, given by Entity Framework when the row is added.
    // Older models declare their own Id and do not inherit from this.
    public abstract class BaseEntity
    {
        public Guid Id { get; set; }
    }
}
