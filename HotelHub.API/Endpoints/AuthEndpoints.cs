using System.Security.Claims;
using HotelHub.API.DTOs;
using HotelHub.API.Models;
using HotelHub.API.Repositories;
using HotelHub.API.Services;
using static HotelHub.API.Endpoints.EndpointHelpers;

namespace HotelHub.API.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        // POST /api/auth/register -> anyone can create a CUSTOMER account
        group.MapPost("/register", async (RegisterRequest request, UserRepository users, TokenService tokens) =>
        {
            string? fullName = request.FullName?.Trim();
            string? email = request.Email?.Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(fullName)) return Error(400, "Full name is required.");
            if (!IsValidEmail(email)) return Error(400, "A valid email is required.");
            if ((request.Password?.Length ?? 0) < 6) return Error(400, "Password must be at least 6 characters.");
            if (await users.GetByEmailAsync(email!) is not null) return Error(409, "This email is already registered.");

            string hash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            int id = await users.CreateAsync(Roles.Customer, fullName, email!, hash, request.PhoneNumber?.Trim());

            var user = (await users.GetByIdAsync(id))!;
            return Results.Created("/api/auth/me", ToAuthResponse(user, tokens.CreateToken(user)));
        })
        .AllowAnonymous();

        // POST /api/auth/login -> everyone (customer, manager, admin)
        group.MapPost("/login", async (LoginRequest request, UserRepository users, TokenService tokens) =>
        {
            string? email = request.Email?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(request.Password))
                return Error(400, "Email and password are required.");

            var user = await users.GetByEmailAsync(email);

            // Same message for wrong email / wrong password (do not help attackers).
            if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                return Error(401, "Invalid email or password.");

            if (!user.IsActive)
                return Error(403, "This account is disabled. Please contact the administrator.");

            return Results.Ok(ToAuthResponse(user, tokens.CreateToken(user)));
        })
        .AllowAnonymous();

        // GET /api/auth/me -> my profile
        group.MapGet("/me", async (ClaimsPrincipal principal, UserRepository users) =>
        {
            var user = await users.GetByIdAsync(principal.GetUserId());
            return user is null ? Error(404, "User was not found.") : Results.Ok(UserDto.From(user));
        })
        .RequireAuthorization();

        // PUT /api/auth/me -> update my name / phone
        group.MapPut("/me", async (UpdateProfileRequest request, ClaimsPrincipal principal, UserRepository users) =>
        {
            if (string.IsNullOrWhiteSpace(request.FullName)) return Error(400, "Full name is required.");

            int id = principal.GetUserId();
            await users.UpdateProfileAsync(id, request.FullName.Trim(), request.PhoneNumber?.Trim());
            return Results.Ok(UserDto.From((await users.GetByIdAsync(id))!));
        })
        .RequireAuthorization();

        // POST /api/auth/change-password
        group.MapPost("/change-password", async (ChangePasswordRequest request, ClaimsPrincipal principal, UserRepository users) =>
        {
            var user = await users.GetByIdAsync(principal.GetUserId());
            if (user is null) return Error(404, "User was not found.");

            if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
                return Error(400, "Current password is wrong.");
            if ((request.NewPassword?.Length ?? 0) < 6)
                return Error(400, "New password must be at least 6 characters.");

            await users.UpdatePasswordAsync(user.UserId, BCrypt.Net.BCrypt.HashPassword(request.NewPassword));
            return Results.Ok(new { message = "Password changed." });
        })
        .RequireAuthorization();
    }

    private static AuthResponse ToAuthResponse(User user, string token) =>
        new(token, user.UserId, user.FullName, user.Email, user.RoleName);
}