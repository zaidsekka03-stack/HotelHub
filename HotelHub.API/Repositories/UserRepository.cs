using HotelHub.API.Data;
using HotelHub.API.Models;
using Microsoft.Data.SqlClient;

namespace HotelHub.API.Repositories;

public class UserRepository
{
    private readonly DbConnectionFactory _factory;

    public UserRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    private const string SelectUser = @"
        SELECT u.UserId, u.RoleId, r.RoleName, u.FullName, u.Email,
               u.PasswordHash, u.PhoneNumber, u.IsActive, u.CreatedAt
        FROM Users u
        JOIN Roles r ON r.RoleId = u.RoleId";

    public Task<User?> GetByEmailAsync(string email) => GetOneAsync("WHERE u.Email = @Value", email);

    public Task<User?> GetByIdAsync(int id) => GetOneAsync("WHERE u.UserId = @Value", id);

    private async Task<User?> GetOneAsync(string where, object value)
    {
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand($"{SelectUser} {where}", connection);
        command.Parameters.AddWithValue("@Value", value);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapUser(reader) : null;
    }

    public async Task<List<User>> GetAllAsync()
    {
        var users = new List<User>();
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand($"{SelectUser} ORDER BY u.UserId", connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) users.Add(MapUser(reader));
        return users;
    }

    public async Task<int> CreateAsync(string roleName, string fullName, string email,
                                       string passwordHash, string? phone)
    {
        const string sql = @"
            INSERT INTO Users (RoleId, FullName, Email, PasswordHash, PhoneNumber)
            OUTPUT INSERTED.UserId
            SELECT RoleId, @FullName, @Email, @PasswordHash, @Phone
            FROM Roles WHERE RoleName = @RoleName;";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@RoleName", roleName);
        command.Parameters.AddWithValue("@FullName", fullName);
        command.Parameters.AddWithValue("@Email", email);
        command.Parameters.AddWithValue("@PasswordHash", passwordHash);
        command.Parameters.AddTyped("@Phone", System.Data.SqlDbType.NVarChar, phone);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    public async Task UpdateProfileAsync(int userId, string fullName, string? phone)
    {
        const string sql = "UPDATE Users SET FullName = @FullName, PhoneNumber = @Phone WHERE UserId = @Id";
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@FullName", fullName);
        command.Parameters.AddTyped("@Phone", System.Data.SqlDbType.NVarChar, phone);
        command.Parameters.AddWithValue("@Id", userId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task UpdatePasswordAsync(int userId, string passwordHash)
    {
        const string sql = "UPDATE Users SET PasswordHash = @Hash WHERE UserId = @Id";
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Hash", passwordHash);
        command.Parameters.AddWithValue("@Id", userId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<bool> SetActiveAsync(int userId, bool isActive)
    {
        const string sql = "UPDATE Users SET IsActive = @Active WHERE UserId = @Id";
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Active", isActive);
        command.Parameters.AddWithValue("@Id", userId);
        return await command.ExecuteNonQueryAsync() > 0;
    }

    private static User MapUser(SqlDataReader reader) => new()
    {
        UserId = reader.GetInt32(0),
        RoleId = reader.GetInt32(1),
        RoleName = reader.GetString(2),
        FullName = reader.GetString(3),
        Email = reader.GetString(4),
        PasswordHash = reader.GetString(5),
        PhoneNumber = reader.GetNullableString(6),
        IsActive = reader.GetBoolean(7),
        CreatedAt = reader.GetDateTime(8)
    };
}