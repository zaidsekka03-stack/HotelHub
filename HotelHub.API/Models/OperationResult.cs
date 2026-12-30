namespace HotelHub.API.Models;

// Result of an operation: success, or a failure with an HTTP status + message.
public record OperationResult(bool Success, int StatusCode, string? Error = null, int? Id = null)
{
    public static OperationResult Ok(int? id = null) => new(true, 200, null, id);
    public static OperationResult Fail(int statusCode, string error) => new(false, statusCode, error, null);
}