using LibraryManagementSystem.Server.Dtos.Auth;
using LibraryManagementSystem.Server.Dtos.Roles;
using LibraryManagementSystem.Server.Dtos.Paging;

namespace LibraryManagementSystem.Server.Services.Roles.Interfaces
{
    public interface IUserRoleService
    {
        // Every user with their roles, ordered by user name.
        Task<IReadOnlyList<UserRolesDto>> GetUsersAsync(CancellationToken cancellationToken = default);

        // Returns null when the user does not exist.
        Task<UserRolesDto?> GetUserRolesAsync(string userId, CancellationToken cancellationToken = default);

        // Returns null when the role does not exist.
        Task<IReadOnlyList<UserDto>?> GetUsersInRoleAsync(string roleId, CancellationToken cancellationToken = default);

        // Returns null when the user does not exist; throws KeyNotFoundException when the role does not.
        // Assigning a role the user already holds is a no-op.
        Task<UserRolesDto?> AssignAsync(string userId, AssignRoleRequest request, CancellationToken cancellationToken = default);

        // Replaces all of the user's roles in one transaction. Returns null when the user does not exist;
        // throws KeyNotFoundException when any named role does not, and InvalidOperationException when it would
        // remove the Administrator role from the last administrator.
        Task<UserRolesDto?> SetRolesAsync(string userId, SetUserRolesRequest request, CancellationToken cancellationToken = default);

        // Returns null when the user does not exist. Removing a role the user does not hold is a no-op.
        // Throws InvalidOperationException when it would remove the Administrator role from the last administrator.
        Task<UserRolesDto?> RemoveAsync(string userId, string roleName, CancellationToken cancellationToken = default);

        // Throws InvalidOperationException when deactivating the user would leave no active administrator.
        Task EnsureCanDeactivateAsync(string userId, CancellationToken cancellationToken = default);

        // One page of the table, searched, filtered and sorted.
        Task<PagedResult<UserRolesDto>> GetUserPageAsync(UserPageQuery query, CancellationToken cancellationToken = default);
    }
}
