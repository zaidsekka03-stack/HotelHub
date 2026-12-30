using HotelHub.API.Data;
using HotelHub.API.DTOs;

namespace HotelHub.API.Repositories;

public class StatsRepository
{
    private readonly DbConnectionFactory _factory;

    public StatsRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<AdminStats> GetAdminStatsAsync()
    {
        const string sql = @"
            SELECT (SELECT COUNT(*) FROM Users),
                   (SELECT COUNT(*) FROM Hotels),
                   (SELECT COUNT(*) FROM Rooms),
                   (SELECT COUNT(*) FROM Bookings),
                   (SELECT COALESCE(SUM(Amount), 0) FROM Payments WHERE PaymentStatus = 'Successful');";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new Microsoft.Data.SqlClient.SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new AdminStats(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2),
                              reader.GetInt32(3), Convert.ToDecimal(reader[4]));
    }

    public async Task<ManagerStats> GetManagerStatsAsync(int managerId)
    {
        const string sql = @"
            SELECT (SELECT COUNT(*) FROM Hotels WHERE ManagerId = @Id),
                   (SELECT COUNT(*) FROM Rooms r JOIN Hotels h ON h.HotelId = r.HotelId
                     WHERE h.ManagerId = @Id),
                   (SELECT COUNT(*) FROM Bookings b JOIN Hotels h ON h.HotelId = b.HotelId
                     WHERE h.ManagerId = @Id),
                   (SELECT COUNT(*) FROM Bookings b JOIN Hotels h ON h.HotelId = b.HotelId
                     WHERE h.ManagerId = @Id AND b.BookingStatus = 'Confirmed'),
                   (SELECT COALESCE(SUM(p.Amount), 0) FROM Payments p
                     JOIN Bookings b ON b.BookingId = p.BookingId
                     JOIN Hotels h ON h.HotelId = b.HotelId
                     WHERE h.ManagerId = @Id AND p.PaymentStatus = 'Successful');";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new Microsoft.Data.SqlClient.SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Id", managerId);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new ManagerStats(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2),
                                reader.GetInt32(3), Convert.ToDecimal(reader[4]));
    }
}