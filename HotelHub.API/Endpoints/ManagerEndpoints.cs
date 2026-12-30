using System.Security.Claims;
using HotelHub.API.DTOs;
using HotelHub.API.Models;
using HotelHub.API.Repositories;
using HotelHub.API.Services;
using static HotelHub.API.Endpoints.EndpointHelpers;

namespace HotelHub.API.Endpoints;

// HOTEL MANAGER dashboard. A manager only touches HIS hotels (Admin can touch all).
public static class ManagerEndpoints
{
    public static void MapManagerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/manager").RequireAuthorization("ManagerOrAdmin");

        // GET /api/manager/hotels -> my hotels
        group.MapGet("/hotels", async (ClaimsPrincipal user, HotelRepository hotels) =>
            user.GetRole() == Roles.Admin
                ? Results.Ok(await hotels.GetAllForAdminAsync())
                : Results.Ok(await hotels.GetByManagerAsync(user.GetUserId())));

        // GET /api/manager/stats
        group.MapGet("/stats", async (ClaimsPrincipal user, StatsRepository stats) =>
            Results.Ok(await stats.GetManagerStatsAsync(user.GetUserId())));

        // PUT /api/manager/hotels/1 -> edit hotel info (not the manager)
        group.MapPut("/hotels/{id:int}", async (int id, HotelRequest request, ClaimsPrincipal user, HotelRepository hotels) =>
        {
            var (_, error) = await GetManagedHotelAsync(id, user, hotels);
            if (error is not null) return error;

            string? validation = Validators.ValidateHotel(request);
            if (validation is not null) return Error(400, validation);

            await hotels.UpdateAsync(id, request, updateManager: false);
            return Results.Ok(await hotels.GetByIdAsync(id));
        });

        // ---------- Rooms ----------

        // GET /api/manager/hotels/1/rooms -> ALL rooms (also disabled ones)
        group.MapGet("/hotels/{hotelId:int}/rooms", async (int hotelId, ClaimsPrincipal user,
                                                           HotelRepository hotels, RoomRepository rooms) =>
        {
            var (_, error) = await GetManagedHotelAsync(hotelId, user, hotels);
            if (error is not null) return error;
            return Results.Ok(await rooms.GetByHotelIdAsync(hotelId, null, null, onlyAvailable: false));
        });

        // POST /api/manager/hotels/1/rooms -> add a room
        group.MapPost("/hotels/{hotelId:int}/rooms", async (int hotelId, RoomRequest request, ClaimsPrincipal user,
                                                            HotelRepository hotels, RoomRepository rooms) =>
        {
            var (_, error) = await GetManagedHotelAsync(hotelId, user, hotels);
            if (error is not null) return error;

            string? validation = Validators.ValidateRoom(request);
            if (validation is not null) return Error(400, validation);

            if (await rooms.RoomNumberExistsAsync(hotelId, request.RoomNumber.Trim(), null))
                return Error(409, "This room number already exists in the hotel.");

            int id = await rooms.CreateAsync(hotelId, request);
            return Results.Created($"/api/manager/rooms/{id}", await rooms.GetByIdAsync(id));
        });

        // PUT /api/manager/rooms/7 -> edit a room (price, type, enable/disable...)
        group.MapPut("/rooms/{roomId:int}", async (int roomId, RoomRequest request, ClaimsPrincipal user,
                                                   HotelRepository hotels, RoomRepository rooms) =>
        {
            var room = await rooms.GetByIdAsync(roomId);
            if (room is null) return Error(404, "Room was not found.");

            var (_, error) = await GetManagedHotelAsync(room.HotelId, user, hotels);
            if (error is not null) return error;

            string? validation = Validators.ValidateRoom(request);
            if (validation is not null) return Error(400, validation);

            if (await rooms.RoomNumberExistsAsync(room.HotelId, request.RoomNumber.Trim(), roomId))
                return Error(409, "This room number already exists in the hotel.");

            await rooms.UpdateAsync(roomId, request);
            return Results.Ok(await rooms.GetByIdAsync(roomId));
        });

        // ---------- Bookings ----------

        // GET /api/manager/hotels/1/bookings
        group.MapGet("/hotels/{hotelId:int}/bookings", async (int hotelId, ClaimsPrincipal user,
                                                              HotelRepository hotels, BookingRepository bookings) =>
        {
            var (_, error) = await GetManagedHotelAsync(hotelId, user, hotels);
            if (error is not null) return error;
            return Results.Ok(await bookings.GetByHotelAsync(hotelId));
        });

        // PUT /api/manager/bookings/12/status   body: { "status": "Cancelled" | "Completed" }
        group.MapPut("/bookings/{id:int}/status", async (int id, UpdateStatusRequest request, ClaimsPrincipal user,
                                                         HotelRepository hotels, BookingRepository bookings) =>
        {
            var booking = await bookings.GetByIdAsync(id);
            if (booking is null) return Error(404, "Booking was not found.");

            var (_, error) = await GetManagedHotelAsync(booking.HotelId, user, hotels);
            if (error is not null) return error;

            var result = await ApplyStatusAsync(request.Status, id, bookings);
            return result.Success ? Results.Ok(await bookings.GetByIdAsync(id)) : result.ToHttpResult();
        });
    }

    // The hotel must exist, and the manager must be ITS manager (Admin passes always).
    private static async Task<(Hotel? Hotel, IResult? Error)> GetManagedHotelAsync(
        int hotelId, ClaimsPrincipal user, HotelRepository hotels)
    {
        var hotel = await hotels.GetByIdAsync(hotelId);
        if (hotel is null)
            return (null, Error(404, "Hotel was not found."));

        if (user.GetRole() != Roles.Admin && hotel.ManagerId != user.GetUserId())
            return (null, Error(403, "You do not manage this hotel."));

        return (hotel, null);
    }
}