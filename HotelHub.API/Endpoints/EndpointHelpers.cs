using System.Net.Mail;
using System.Security.Claims;
using HotelHub.API.Models;
using HotelHub.API.Repositories;

namespace HotelHub.API.Endpoints;

public static class EndpointHelpers
{
    // Read the logged-in user's id / role from the token.
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static string GetRole(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Role) ?? "";

    // JSON error with a status code: { "error": "..." }
    public static IResult Error(int statusCode, string message) =>
        Results.Json(new { error = message }, statusCode: statusCode);

    public static IResult ToHttpResult(this OperationResult result, object? body = null) =>
        result.Success
            ? Results.Ok(body ?? new { id = result.Id })
            : Error(result.StatusCode, result.Error ?? "Error");

    public static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) &&
        MailAddress.TryCreate(email, out var address) && address.Address == email;

    // Manager/Admin changes a booking status (only Cancelled and Completed are allowed).
    public static Task<OperationResult> ApplyStatusAsync(string? status, int bookingId, BookingRepository bookings) =>
        status switch
        {
            BookingStatuses.Cancelled => bookings.CancelAsync(bookingId, byCustomer: false),
            BookingStatuses.Completed => bookings.CompleteAsync(bookingId),
            _ => Task.FromResult(OperationResult.Fail(400, "Status must be Cancelled or Completed."))
        };
}