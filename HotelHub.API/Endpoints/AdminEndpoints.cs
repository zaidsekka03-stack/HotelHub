using System.Security.Claims;
using HotelHub.API.DTOs;
using HotelHub.API.Models;
using HotelHub.API.Repositories;
using HotelHub.API.Services;
using static HotelHub.API.Endpoints.EndpointHelpers;

namespace HotelHub.API.Endpoints;

// ADMIN control panel. Only the Admin account can enter here.
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequireAuthorization("AdminOnly");

        // GET /api/admin/stats
        group.MapGet("/stats", async (StatsRepository stats) =>
            Results.Ok(await stats.GetAdminStatsAsync()));

        // ---------- Users ----------

        group.MapGet("/users", async (UserRepository users) =>
            Results.Ok((await users.GetAllAsync()).Select(UserDto.From)));

        // POST /api/admin/users -> create ANY account (this is how managers are created)
        group.MapPost("/users", async (CreateUserRequest request, UserRepository users) =>
        {
            string? fullName = request.FullName?.Trim();
            string? email = request.Email?.Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(fullName)) return Error(400, "Full name is required.");
            if (!IsValidEmail(email)) return Error(400, "A valid email is required.");
            if ((request.Password?.Length ?? 0) < 6) return Error(400, "Password must be at least 6 characters.");
            if (!Roles.All.Contains(request.Role)) return Error(400, "Role must be Admin, HotelManager or Customer.");
            if (await users.GetByEmailAsync(email!) is not null) return Error(409, "This email is already registered.");

            string hash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            int id = await users.CreateAsync(request.Role, fullName, email!, hash, request.PhoneNumber?.Trim());
            return Results.Created($"/api/admin/users/{id}", UserDto.From((await users.GetByIdAsync(id))!));
        });

        // PUT /api/admin/users/5/active -> enable / disable an account
        group.MapPut("/users/{id:int}/active", async (int id, SetActiveRequest request, ClaimsPrincipal principal, UserRepository users) =>
        {
            if (id == principal.GetUserId() && !request.IsActive)
                return Error(400, "You can not disable your own account.");

            return await users.SetActiveAsync(id, request.IsActive)
                ? Results.Ok(UserDto.From((await users.GetByIdAsync(id))!))
                : Error(404, "User was not found.");
        });

        // ---------- Hotels ----------

        group.MapGet("/hotels", async (HotelRepository hotels) =>
            Results.Ok(await hotels.GetAllForAdminAsync()));

        // POST /api/admin/hotels -> add a hotel and assign its manager
        group.MapPost("/hotels", async (HotelRequest request, UserRepository users, HotelRepository hotels) =>
        {
            string? validation = Validators.ValidateHotel(request);
            if (validation is not null) return Error(400, validation);

            var (managerId, managerError) = await CheckManagerAsync(request.ManagerId, users);
            if (managerError is not null) return managerError;

            int id = await hotels.CreateAsync(request, managerId);
            return Results.Created($"/api/hotels/{id}", await hotels.GetByIdAsync(id));
        });

        // PUT /api/admin/hotels/1 -> edit hotel (can also change its manager)
        group.MapPut("/hotels/{id:int}", async (int id, HotelRequest request, UserRepository users, HotelRepository hotels) =>
        {
            if (await hotels.GetByIdAsync(id) is null) return Error(404, "Hotel was not found.");

            string? validation = Validators.ValidateHotel(request);
            if (validation is not null) return Error(400, validation);

            var (managerId, managerError) = await CheckManagerAsync(request.ManagerId, users);
            if (managerError is not null) return managerError;

            await hotels.UpdateAsync(id, request, updateManager: true, managerId);
            return Results.Ok(await hotels.GetByIdAsync(id));
        });

        // PUT /api/admin/hotels/1/active -> show / hide a hotel
        group.MapPut("/hotels/{id:int}/active", async (int id, SetActiveRequest request, HotelRepository hotels) =>
            await hotels.SetActiveAsync(id, request.IsActive)
                ? Results.Ok(await hotels.GetByIdAsync(id))
                : Error(404, "Hotel was not found."));

        // ---------- Bookings ----------

        group.MapGet("/bookings", async (BookingRepository bookings) =>
            Results.Ok(await bookings.GetAllAsync()));

        group.MapPut("/bookings/{id:int}/status", async (int id, UpdateStatusRequest request, BookingRepository bookings) =>
        {
            if (await bookings.GetByIdAsync(id) is null) return Error(404, "Booking was not found.");

            var result = await ApplyStatusAsync(request.Status, id, bookings);
            return result.Success ? Results.Ok(await bookings.GetByIdAsync(id)) : result.ToHttpResult();
        });
    }

    // The hotel manager must exist, be active, and have the HotelManager role.
    private static async Task<(int ManagerId, IResult? Error)> CheckManagerAsync(int? managerId, UserRepository users)
    {
        if (managerId is null) return (0, Error(400, "ManagerId is required."));

        var manager = await users.GetByIdAsync(managerId.Value);
        if (manager is null || manager.RoleName != Roles.HotelManager || !manager.IsActive)
            return (0, Error(400, "ManagerId must be an active user with the HotelManager role."));

        return (manager.UserId, null);
    }
}