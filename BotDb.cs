using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using WorkWiseAI.Models;

namespace WorkWiseAI.Data;

public class BotDb
{
    private readonly string _connectionString;
    private readonly ILogger<BotDb> _logger;

    // Внедряем логгер через конструктор
    public BotDb(string connectionString, ILogger<BotDb> logger)
    {
        _connectionString = connectionString;
        _logger = logger;
    }

    private string GenerateRefCode()
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var random = new Random();
        return new string(Enumerable.Repeat(chars, 8).Select(s => s[random.Next(s.Length)]).ToArray());
    }



    public async Task<TelegramUser> GetOrCreateUserAsync(
    long chatId, string firstName, string? lastName, string? username, string? inviterRefCode)
    {
        try
        {
            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();

            string userDisplay = username != null ? $"@{username} ({chatId})" : $"{firstName} ({chatId})";

            // 1. Ищем существующего юзера
            var existingUser = await conn.QuerySingleOrDefaultAsync<TelegramUser>(
                "SELECT * FROM \"TelegramUsers\" WHERE \"ChatId\" = @ChatId",
                new { ChatId = chatId });

            if (existingUser != null)
            {
                var updateSql = @"
                UPDATE ""TelegramUsers"" 
                SET ""FirstName"" = @FirstName, 
                    ""LastName"" = @LastName, 
                    ""Username"" = @Username, 
                    ""LastActiveAt"" = CURRENT_TIMESTAMP 
                WHERE ""ChatId"" = @ChatId";

                await conn.ExecuteAsync(updateSql, new { FirstName = firstName, LastName = lastName, Username = username, ChatId = chatId });
                _logger.LogInformation($"🔄 Обновлен профиль пользователя: {userDisplay}");
                return existingUser;
            }

            // 2. ЮЗЕР НОВЫЙ. Обрабатываем рефералку
            if (!string.IsNullOrEmpty(inviterRefCode))
            {
                // Проверяем, существует ли такой реферер
                var inviterExists = await conn.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS(SELECT 1 FROM \"TelegramUsers\" WHERE \"RefCode\" = @RefCode)",
                    new { RefCode = inviterRefCode });

                if (inviterExists)
                {
                    // Даем премиум тому, кто пригласил
                    await conn.ExecuteAsync(@"
                    UPDATE ""TelegramUsers"" 
                    SET ""HasPremiumAlerts"" = true 
                    WHERE ""RefCode"" = @RefCode",
                        new { RefCode = inviterRefCode });

                    _logger.LogInformation($"🎁 Владелец кода {inviterRefCode} получил Premium за приглашение {userDisplay}!");
                }
                else
                {
                    _logger.LogWarning($"⚠️ Юзер {userDisplay} пришел по несуществующему коду: {inviterRefCode}");
                    inviterRefCode = null; // Если кода нет в базе, не сохраняем мусор
                }
            }

            // 3. Создаем нового юзера
            var newUser = new TelegramUser
            {
                ChatId = chatId,
                FirstName = firstName,
                LastName = lastName,
                Username = username,
                RefCode = GenerateRefCode(),
                InvitedByRefCode = inviterRefCode, // Сохраняем STRING код
                HasPremiumAlerts = false
            };

            var insertSql = @"
            INSERT INTO ""TelegramUsers"" 
            (""ChatId"", ""FirstName"", ""LastName"", ""Username"", ""RefCode"", ""InvitedByRefCode"", ""HasPremiumAlerts"")
            VALUES 
            (@ChatId, @FirstName, @LastName, @Username, @RefCode, @InvitedByRefCode, @HasPremiumAlerts)";

            await conn.ExecuteAsync(insertSql, newUser);

            _logger.LogInformation($"✅ Зарегистрирован новый юзер: {userDisplay}");
            return newUser;
        }
        catch (PostgresException pgEx)
        {
            _logger.LogError(pgEx, $"[DB ERROR] Ошибка PostgreSQL для {chatId} (@{username}). State: {pgEx.SqlState}");
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"[DB ERROR] Критическая ошибка БД для {chatId} (@{username})");
            throw;
        }
    }


    public async Task<List<DictCity>> GetAllCitiesAsync()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        return (await conn.QueryAsync<DictCity>("SELECT * FROM \"DictCities\" ORDER BY \"Id\" LIMIT 15")).ToList();
    }

    public async Task<List<int>> GetUserCityIdsAsync(long chatId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        return (await conn.QueryAsync<int>("SELECT \"CityId\" FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId", new { ChatId = chatId })).ToList();
    }

    public async Task ToggleUserCityAsync(long chatId, int cityId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        var exists = await conn.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId AND \"CityId\" = @CityId)", new { ChatId = chatId, CityId = cityId });

        if (exists)
            await conn.ExecuteAsync("DELETE FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId AND \"CityId\" = @CityId", new { ChatId = chatId, CityId = cityId });
        else
            await conn.ExecuteAsync("INSERT INTO \"UserSearchCities\" (\"ChatId\", \"CityId\") VALUES (@ChatId, @CityId)", new { ChatId = chatId, CityId = cityId });
    }

    // 1. Получить все категории
    public async Task<List<JobCategory>> GetAllCategoriesAsync()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        return (await conn.QueryAsync<JobCategory>(
            "SELECT * FROM \"JobCategories\" ORDER BY \"Id\"")).ToList();
    }

    // 2. Получить ID выбранных категорий конкретного юзера
    public async Task<List<int>> GetUserCategoryIdsAsync(long chatId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        return (await conn.QueryAsync<int>(
            "SELECT \"CategoryId\" FROM \"UserSearchCategories\" WHERE \"ChatId\" = @ChatId",
            new { ChatId = chatId })).ToList();
    }

    // 3. Переключатель: добавить категорию, если её нет, или удалить, если уже выбрана
    public async Task ToggleUserCategoryAsync(long chatId, int categoryId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var exists = await conn.ExecuteScalarAsync<bool>(
            "SELECT EXISTS(SELECT 1 FROM \"UserSearchCategories\" WHERE \"ChatId\" = @ChatId AND \"CategoryId\" = @CategoryId)",
            new { ChatId = chatId, CategoryId = categoryId });

        if (exists)
        {
            await conn.ExecuteAsync(
                "DELETE FROM \"UserSearchCategories\" WHERE \"ChatId\" = @ChatId AND \"CategoryId\" = @CategoryId",
                new { ChatId = chatId, CategoryId = categoryId });
        }
        else
        {
            await conn.ExecuteAsync(
                "INSERT INTO \"UserSearchCategories\" (\"ChatId\", \"CategoryId\") VALUES (@ChatId, @CategoryId)",
                new { ChatId = chatId, CategoryId = categoryId });
        }
    }


}