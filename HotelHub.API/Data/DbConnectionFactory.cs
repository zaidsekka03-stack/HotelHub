using Microsoft.Data.SqlClient;

namespace HotelHub.API.Data;

// This class creates connections to the HotelHub database.
public class DbConnectionFactory
{
    // Stores the database connection string.
    private readonly string _connectionString;

    // Read the connection string from appsettings.json.
    public DbConnectionFactory(IConfiguration configuration)
    {
        _connectionString =
            configuration.GetConnectionString("HotelHubDB")
            ?? throw new InvalidOperationException(
                "HotelHubDB connection string was not found.");
    }

    // Create a new SQL Server connection.
    public SqlConnection CreateConnection()
    {
        return new SqlConnection(_connectionString);
    }
}