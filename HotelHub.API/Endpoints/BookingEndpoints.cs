using System.Security.Claims;
using HotelHub.API.DTOs;
using HotelHub.API.Repositories;
using HotelHub.API.Services;
using static HotelHub.API.Endpoints.EndpointHelpers;

namespace HotelHub.API.Endpoints;

// CUSTOMER endpoints: book, pay, see my bookings, cancel.
public static class BookingEndpoints
{
    public static void MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/bookings").RequireAuthorization("CustomerOnly");

        // POST /api/bookings -> create a booking (status = PendingPayment)
        group.MapPost("/", async (CreateBookingRequest request, ClaimsPrincipal user, BookingRepository bookings) =>
        {
            string? error = Validate(request);
            if (error is not null) return Error(400, error);

            var result = await bookings.CreateAsync(user.GetUserId(), request);
            if (!result.Success) return result.ToHttpResult();

            var booking = await bookings.GetByIdAsync(result.Id!.Value);
            return Results.Created($"/api/bookings/{result.Id}", booking);
        });

        // GET /api/bookings/my
        group.MapGet("/my", async (ClaimsPrincipal user, BookingRepository bookings) =>
            Results.Ok(await bookings.GetByUserAsync(user.GetUserId())));

        // GET /api/bookings/12
        group.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, BookingRepository bookings) =>
        {
            var booking = await bookings.GetByIdAsync(id);
            return booking is null || booking.UserId != user.GetUserId()
                ? Error(404, "Booking was not found.")
                : Results.Ok(booking);
        });

        // POST /api/bookings/12/pay
        group.MapPost("/{id:int}/pay", async (int id, PayRequest card, ClaimsPrincipal user,
                                              PaymentService payments, BookingRepository bookings) =>
        {
            var result = await payments.PayAsync(user.GetUserId(), id, card);
            return result.Success
                ? Results.Ok(await bookings.GetByIdAsync(id))
                : result.ToHttpResult();
        });

        // POST /api/bookings/12/cancel
        group.MapPost("/{id:int}/cancel", async (int id, ClaimsPrincipal user, BookingRepository bookings) =>
        {
            var booking = await bookings.GetByIdAsync(id);
            if (booking is null || booking.UserId != user.GetUserId())
                return Error(404, "Booking was not found.");

            var result = await bookings.CancelAsync(id, byCustomer: true);
            return result.Success ? Results.Ok(await bookings.GetByIdAsync(id)) : result.ToHttpResult();
        });
    }

    private static string? Validate(CreateBookingRequest r)
    {
        if (r.Rooms is null || r.Rooms.Count == 0) return "Choose at least one room.";
        if (r.Rooms.Count > 10) return "You can book 10 rooms at most in one booking.";
        if (r.Rooms.Select(x => x.RoomId).Distinct().Count() != r.Rooms.Count) return "Each room can be added only once.";
        if (r.Rooms.Any(x => x.NumberOfGuests < 1)) return "Each room needs at least one guest.";
        if (r.CheckInDate.Date < DateTime.Today) return "Check-in date can not be in the past.";
        if (r.CheckOutDate.Date <= r.CheckInDate.Date) return "Check-out must be after check-in.";
        if ((r.CheckOutDate.Date - r.CheckInDate.Date).Days > 30) return "You can book 30 nights at most.";
        return null;
    }
}