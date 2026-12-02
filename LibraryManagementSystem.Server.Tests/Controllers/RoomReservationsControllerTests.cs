using System.Security.Claims;
using LibraryManagementSystem.Server.Controllers;
using LibraryManagementSystem.Server.Dtos.Reservations;
using LibraryManagementSystem.Server.Models;
using LibraryManagementSystem.Server.Services.Reservations.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace LibraryManagementSystem.Server.Tests.Controllers
{
    // Which status the API answers with when filing a room request fails.
    public class RoomReservationsControllerTests
    {
        private static async Task<ProblemDetails> FileAsync(Exception failure)
        {
            var services = new ServiceCollection().AddLogging();
            services.AddMvcCore();
            var controller = new RoomReservationsController(new FailingService(failure))
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        RequestServices = services.BuildServiceProvider(),
                        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "student-1")], "test"))
                    }
                }
            };
            var start = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

            var response = await controller.Create(
                new RoomReservationRequest(Guid.NewGuid(), start, start.AddHours(1), null), null, CancellationToken.None);

            var result = Assert.IsType<ObjectResult>(response.Result);
            var problem = Assert.IsType<ProblemDetails>(result.Value);
            Assert.Equal(result.StatusCode, problem.Status);

            return problem;
        }

        [Theory]
        [InlineData(ReservationError.Invalid, StatusCodes.Status400BadRequest)]
        [InlineData(ReservationError.NotAllowed, StatusCodes.Status403Forbidden)]
        [InlineData(ReservationError.Conflict, StatusCodes.Status409Conflict)]
        public async Task A_broken_rule_answers_with_its_own_status_and_message(ReservationError error, int status)
        {
            var problem = await FileAsync(new ReservationException("Why it was refused.", error));

            Assert.Equal(status, problem.Status);
            Assert.Equal("Why it was refused.", problem.Detail);
        }

        [Fact]
        public async Task A_missing_room_answers_404()
        {
            var problem = await FileAsync(new KeyNotFoundException("Reading room was not found."));

            Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
        }

        private sealed class FailingService(Exception failure) : IRoomReservationService
        {
            public Task<RoomReservationDto> RequestAsync(
                string requesterId, RoomReservationRequest request, string? idempotencyKey = null,
                CancellationToken cancellationToken = default) => Task.FromException<RoomReservationDto>(failure);

            public Task<IReadOnlyList<RoomReservationDto>> GetAsync(
                string requesterId, bool isStaff, ReservationStatus? status, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<IReadOnlyList<RoomBusySlotDto>> GetBusySlotsAsync(
                DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public Task<RoomReservationDto?> ApproveAsync(Guid id, string deciderName, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RoomReservationDto?> RejectAsync(
                Guid id, string deciderName, string? reason, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<RoomReservationDto?> CancelAsync(
                Guid id, string requesterId, bool isStaff, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
        }
    }
}
