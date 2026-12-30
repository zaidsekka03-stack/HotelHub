using System.Data;
using Microsoft.Data.SqlClient;

namespace HotelHub.API.Data;

public static class SqlExtensions
{
    // Read a nullable text column safely.
    public static string? GetNullableString(this SqlDataReader reader, int index)
        => reader.IsDBNull(index) ? null : reader.GetString(index);

    // Add a parameter that may be NULL (C# null -> SQL NULL).
    public static void AddTyped(this SqlParameterCollection parameters,
                                string name, SqlDbType type, object? value)
        => parameters.Add(name, type).Value = value ?? DBNull.Value;
}