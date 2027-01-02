using System.Reflection;
using System.Security.Claims;
using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Dtos.BookReservations;
using LibraryManagementSystem.Server.Dtos.Borrowings;
using LibraryManagementSystem.Server.Dtos.Paging;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.BookReservations.Interfaces;
using LibraryManagementSystem.Server.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Controllers
{
    // Lending, returns, penalty fees and deciding reservations are the work of librarians and administrators; who holds
    // which account and role is the administrators' alone.
    public class LoanAuthorizationTests
    {
        [Theory]
        [InlineData(typeof(BorrowingsController), nameof(BorrowingsController.Borrow))]
        [InlineData(typeof(BorrowingsController), nameof(BorrowingsController.ApproveReturn))]
        [InlineData(typeof(BorrowingsController), nameof(BorrowingsController.ReturnFound))]
        [InlineData(typeof(BorrowingsController), nameof(BorrowingsController.Charge))]
        [InlineData(typeof(PenaltyFeesController), nameof(PenaltyFeesController.Create))]
        [InlineData(typeof(PenaltyFeesController), nameof(PenaltyFeesController.Update))]
        [InlineData(typeof(PenaltyFeesController), nameof(PenaltyFeesController.Delete))]
        [InlineData(typeof(PenaltyFeesController), nameof(PenaltyFeesController.Resolve))]
        [InlineData(typeof(TableReservationsController), nameof(TableReservationsController.Approve))]
        [InlineData(typeof(TableReservationsController), nameof(TableReservationsController.Reject))]
        [InlineData(typeof(RoomReservationsController), nameof(RoomReservationsController.Approve))]
        [InlineData(typeof(RoomReservationsController), nameof(RoomReservationsController.Reject))]
        public void The_action_is_limited_to_staff(Type controller, string action)
        {
            var roles = controller.GetMethod(action)!.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Roles);

            Assert.Contains(AppRoles.Staff, roles);
        }

        [Theory]
        [InlineData(typeof(UsersController))]
        [InlineData(typeof(RolesController))]
        public void Accounts_and_roles_are_limited_to_administrators(Type controller)
        {
            var roles = controller.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Roles);

            Assert.Contains(AppRoles.Administrator, roles);
        }

        [Theory]
        [InlineData(AppRoles.Student)]
        [InlineData(AppRoles.Visitor)]
        [InlineData(null)]
        public async Task Only_staff_can_record_a_book_as_collected(string? role)
        {
            var reservations = new RecordingReservations();

            var response = await Controller(reservations, role).Collect(Guid.NewGuid(), CancellationToken.None);

            var result = Assert.IsType<ObjectResult>(response.Result);
            Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);
            Assert.Contains("desk", Assert.IsType<ProblemDetails>(result.Value).Detail);
            Assert.Equal(0, reservations.Collections);
        }

        [Theory]
        [InlineData(AppRoles.Librarian)]
        [InlineData(AppRoles.Administrator)]
        public async Task Staff_can_record_a_book_as_collected(string role)
        {
            var reservations = new RecordingReservations();

            var response = await Controller(reservations, role).Collect(Guid.NewGuid(), CancellationToken.None);

            Assert.IsType<NotFoundResult>(response.Result);
            Assert.Equal(1, reservations.Collections);
        }

        private static BookReservationsController Controller(IBookReservationService reservations, string? role)
        {
            var services = new ServiceCollection().AddLogging();
            services.AddMvcCore();
            List<Claim> claims = [new(ClaimTypes.NameIdentifier, "someone")];
            if (role is not null)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            return new BookReservationsController(reservations, null!)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        RequestServices = services.BuildServiceProvider(),
                        User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
                    }
                }
            };
        }

        // Counts the collections that reach it and answers that there is no such reservation.
        private sealed class RecordingReservations : IBookReservationService
        {
            public int Collections { get; private set; }

            public Task<(BookReservationDto Reservation, BorrowingDto Borrowing)?> CollectAsync(
                Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default)
            {
                Collections++;

                return Task.FromResult<(BookReservationDto, BorrowingDto)?>(null);
            }

            public Task<IReadOnlyList<BookReservationDto>> GetAsync(
                string requesterId, bool isStaff, BookReservationStatus? status, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<BookReservationDto> ReserveAsync(
                string requesterId, BookReservationRequest request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<BookReservationDto?> CancelAsync(
                Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<PagedResult<BookReservationDto>> GetPageAsync(
                string requesterId, bool isStaff, BookReservationPageQuery query, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
        }
    }
}
