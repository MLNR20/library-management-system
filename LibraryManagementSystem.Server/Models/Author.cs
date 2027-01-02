using System.ComponentModel.DataAnnotations;

namespace LibraryManagementSystem.Server.Models
{
    public class Author
    {
        public Guid Id { get; set; }

        [Required]
        [StringLength(200)]
        public string Name { get; set; } = string.Empty;

        // Deleted while books still used it: kept so those books still show it, but no longer listed or added to books.
        public bool IsArchived { get; set; }

        public ICollection<Book> Books { get; set; } = [];
    }
}
