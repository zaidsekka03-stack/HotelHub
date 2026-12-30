using System.Data;
using HotelHub.API.Data;
using HotelHub.API.DTOs;
using HotelHub.API.Models;
using Microsoft.Data.SqlClient;

namespace HotelHub.API.Repositories;

public class HotelRepository
{
    private readonly DbConnectionFactory _factory;

    public HotelRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // Same SELECT for every query: the column ORDER must match MapHotel().
    private const string SelectHotel = @"
        SELECT h.HotelId, h.ManagerId, h.HotelName, h.Description, h.Country, h.City,
               h.Address, h.StarRating, h.IsActive, h.CreatedAt, h.ImageUrl, h.Phone,
               h.Amenities,
               (SELECT MIN(r.PricePerNight) FROM Rooms r
                 WHERE r.HotelId = h.HotelId AND r.IsAvailable = 1) AS MinPrice,
               (SELECT u.FullName FROM Users u WHERE u.UserId = h.ManagerId) AS ManagerName
        FROM Hotels h";

    private async Task<List<Hotel>> QueryAsync(string tail, Action<SqlParameterCollection> addParams)
    {
        var hotels = new List<Hotel>();
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand($"{SelectHotel} {tail}", connection);
        addParams(command.Parameters);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) hotels.Add(MapHotel(reader));
        return hotels;
    }

    // Public search: only active hotels, optional filters.
    public Task<List<Hotel>> SearchAsync(string? search, string? city, byte? minStars) =>
        QueryAsync(@"
            WHERE h.IsActive = 1
              AND (@City IS NULL OR h.City = @City)
              AND (@MinStars IS NULL OR h.StarRating >= @MinStars)
              AND (@Search IS NULL OR h.HotelName LIKE '%' + @Search + '%'
                                   OR h.City LIKE '%' + @Search + '%'
                                   OR h.Country LIKE '%' + @Search + '%')
            ORDER BY h.StarRating DESC, h.HotelName",
            p =>
            {
                p.AddTyped("@City", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(city) ? null : city.Trim());
                p.AddTyped("@Search", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(search) ? null : search.Trim());
                p.AddTyped("@MinStars", SqlDbType.TinyInt, minStars);
            });

    public Task<List<Hotel>> GetAllForAdminAsync() =>
        QueryAsync("ORDER BY h.HotelId", _ => { });

    public Task<List<Hotel>> GetByManagerAsync(int managerId) =>
        QueryAsync("WHERE h.ManagerId = @Id ORDER BY h.HotelId",
                   p => p.AddWithValue("@Id", managerId));

    public async Task<Hotel?> GetByIdAsync(int hotelId)
    {
        var list = await QueryAsync("WHERE h.HotelId = @Id", p => p.AddWithValue("@Id", hotelId));
        return list.FirstOrDefault();
    }

    public async Task<List<string>> GetCitiesAsync()
    {
        var cities = new List<string>();
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT DISTINCT City FROM Hotels WHERE IsActive = 1 ORDER BY City", connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) cities.Add(reader.GetString(0));
        return cities;
    }

    public async Task<int> CreateAsync(HotelRequest r, int managerId)
    {
        const string sql = @"
            INSERT INTO Hotels (ManagerId, HotelName, Description, Country, City, Address,
                                StarRating, ImageUrl, Phone, Amenities)
            OUTPUT INSERTED.HotelId
            VALUES (@ManagerId, @HotelName, @Description, @Country, @City, @Address,
                    @StarRating, @ImageUrl, @Phone, @Amenities);";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@ManagerId", managerId);
        AddHotelParameters(command.Parameters, r);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    public async Task<bool> UpdateAsync(int hotelId, HotelRequest r, bool updateManager, int? managerId = null)
    {
        string managerPart = updateManager ? ", ManagerId = @ManagerId" : "";
        string sql = $@"
            UPDATE Hotels
            SET HotelName = @HotelName, Description = @Description, Country = @Country,
                City = @City, Address = @Address, StarRating = @StarRating,
                ImageUrl = @ImageUrl, Phone = @Phone, Amenities = @Amenities {managerPart}
            WHERE HotelId = @HotelId;";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@HotelId", hotelId);
        if (updateManager) command.Parameters.AddWithValue("@ManagerId", managerId!.Value);
        AddHotelParameters(command.Parameters, r);
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> SetActiveAsync(int hotelId, bool isActive)
    {
        const string sql = "UPDATE Hotels SET IsActive = @Active WHERE HotelId = @Id";
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Active", isActive);
        command.Parameters.AddWithValue("@Id", hotelId);
        return await command.ExecuteNonQueryAsync() > 0;
    }

    private static void AddHotelParameters(SqlParameterCollection p, HotelRequest r)
    {
        p.AddWithValue("@HotelName", r.HotelName.Trim());
        p.AddTyped("@Description", SqlDbType.NVarChar, r.Description);
        p.AddWithValue("@Country", r.Country.Trim());
        p.AddWithValue("@City", r.City.Trim());
        p.AddWithValue("@Address", r.Address.Trim());
        p.AddTyped("@StarRating", SqlDbType.TinyInt, r.StarRating);
        p.AddTyped("@ImageUrl", SqlDbType.NVarChar, r.ImageUrl);
        p.AddTyped("@Phone", SqlDbType.NVarChar, r.Phone);
        p.AddTyped("@Amenities", SqlDbType.NVarChar, r.Amenities);
    }

    private static Hotel MapHotel(SqlDataReader r) => new()
    {
        HotelId = r.GetInt32(0),
        ManagerId = r.GetInt32(1),
        HotelName = r.GetString(2),
        Description = r.GetNullableString(3),
        Country = r.GetString(4),
        City = r.GetString(5),
        Address = r.GetString(6),
        StarRating = r.GetByte(7),
        IsActive = r.GetBoolean(8),
        CreatedAt = r.GetDateTime(9),
        ImageUrl = r.GetNullableString(10),
        Phone = r.GetNullableString(11),
        Amenities = r.GetNullableString(12),
        MinPrice = r.IsDBNull(13) ? null : r.GetDecimal(13),
        ManagerName = r.GetNullableString(14)
    };
}