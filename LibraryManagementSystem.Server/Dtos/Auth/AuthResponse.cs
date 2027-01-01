using System.Text.Json.Serialization;
using LibraryManagementSystem.Server.Services.Auth;

namespace LibraryManagementSystem.Server.Dtos.Auth
{
    public record UserDto(string Id, string UserName, string FirstName, string LastName, string Email, bool IsActive);

    public record CurrentUserResponse(UserDto User, IList<string> Roles);

    // The two tokens are sent as HttpOnly cookies (see SessionCookies) and are deliberately left out of the body, so that
    // no script on the page ever holds them. ExpiresAtUtc tells the client when to call POST /api/v1/auth/refresh.
    public record AuthResponse(
        [property: JsonIgnore] string AccessToken,
        DateTime ExpiresAtUtc,
        [property: JsonIgnore] string RefreshToken,
        UserDto User,
        IList<string> Roles);
}
