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

            // В SQL вставки добавьте "SearchDepthDays"
            var insertSql = @"
    INSERT INTO ""TelegramUsers"" 
    (""ChatId"", ""FirstName"", ""LastName"", ""Username"", ""RefCode"", ""InvitedByRefCode"", ""HasPremiumAlerts"", ""SearchDepthDays"")
    VALUES 
    (@ChatId, @FirstName, @LastName, @Username, @RefCode, @InvitedByRefCode, @HasPremiumAlerts, 7)";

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




    public async Task UpdateSearchDepthAsync(long chatId, int days)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.ExecuteAsync(
            "UPDATE \"TelegramUsers\" SET \"SearchDepthDays\" = @Days WHERE \"ChatId\" = @ChatId",
            new { Days = days, ChatId = chatId });
    }


    public async Task<List<DictProfession>> GetProfessionsByCategoryAsync(int categoryId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        // Исправлено: ищем в таблице "Professions"
        var sql = "SELECT * FROM \"Professions\" WHERE \"CategoryId\" = @CategoryId ORDER BY \"Id\"";
        return (await conn.QueryAsync<DictProfession>(sql, new { CategoryId = categoryId })).ToList();
    }

    public async Task<List<int>> GetUserProfessionIdsAsync(long chatId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        var sql = "SELECT \"ProfessionId\" FROM \"UserSearchProfessions\" WHERE \"UserId\" = @ChatId";
        return (await conn.QueryAsync<int>(sql, new { ChatId = chatId })).ToList();
    }

    public async Task ToggleUserProfessionAsync(long chatId, int profId)
    {
        using var conn = new NpgsqlConnection(_connectionString);

        var existsSql = "SELECT EXISTS(SELECT 1 FROM \"UserSearchProfessions\" WHERE \"UserId\" = @ChatId AND \"ProfessionId\" = @ProfId)";
        var exists = await conn.ExecuteScalarAsync<bool>(existsSql, new { ChatId = chatId, ProfId = profId });

        if (exists)
        {
            await conn.ExecuteAsync(
                "DELETE FROM \"UserSearchProfessions\" WHERE \"UserId\" = @ChatId AND \"ProfessionId\" = @ProfId",
                new { ChatId = chatId, ProfId = profId });
        }
        else
        {
            await conn.ExecuteAsync(
                "INSERT INTO \"UserSearchProfessions\" (\"UserId\", \"ProfessionId\") VALUES (@ChatId, @ProfId)",
                new { ChatId = chatId, ProfId = profId });
        }
    }

    public async Task<(List<Vacancy> Vacancies, int Depth)> GetUserVacanciesAsync(long chatId, int limit, int offset)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        // 1. Запрашиваем только int?, чтобы не ломать маппинг Dapper
        var daysNullable = await conn.QuerySingleOrDefaultAsync<int?>(
            "SELECT \"SearchDepthDays\" FROM \"TelegramUsers\" WHERE \"ChatId\" = @ChatId",
            new { ChatId = chatId });

        int depth = daysNullable ?? 7;

        var cityIds = await GetUserCityIdsAsync(chatId);
        var profIds = await GetUserProfessionIdsAsync(chatId);

        // 2. Сбрасываем время на 00:00 и жестко указываем UTC для Npgsql
        var dateCutoff = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(-depth), DateTimeKind.Utc);

        // 3. Обязательно добавляем "AiStatus" = 1, чтобы не выдавать сырой парсинг
        var sql = @"
            SELECT v.*, c.""NameRu"" as CityName
            FROM public.""Vacancies"" v
            LEFT JOIN public.""DictCities"" c ON v.""CityId"" = c.""Id""
            WHERE v.""AiStatus"" = 1 
              AND v.""CreatedAt"" >= @DateCutoff";

        // ЛОГИКА ""ВЕСЬ ИЗРАИЛЬ"" (ID = 1)
        if (cityIds.Any() && !cityIds.Contains(1))
        {
            sql += " AND v.\"CityId\" = ANY(@CityIds)";
        }

        // Фильтр по профессиям
        if (profIds.Any())
        {
            sql += " AND v.\"ProfessionId\" = ANY(@ProfIds)";
        }

        sql += " ORDER BY v.\"CreatedAt\" DESC OFFSET @Offset LIMIT @Limit";

        var jobs = await conn.QueryAsync<Vacancy>(sql, new
        {
            CityIds = cityIds.ToArray(),
            ProfIds = profIds.ToArray(),
            Limit = limit,
            Offset = offset,
            DateCutoff = dateCutoff
        });

        return (jobs.ToList(), depth);
    }

    public async Task ToggleUserCityAsync(long chatId, int cityId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        const int allIsraelCityId = 1;

        // 1. Если юзер нажал "Весь Израиль" -> удаляем все его города и ставим только "Весь Израиль"
        if (cityId == allIsraelCityId)
        {
            await conn.ExecuteAsync("DELETE FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId", new { ChatId = chatId });
            await conn.ExecuteAsync("INSERT INTO \"UserSearchCities\" (\"ChatId\", \"CityId\") VALUES (@ChatId, @CityId)",
                new { ChatId = chatId, CityId = cityId });
            return;
        }

        // 2. Если юзер нажал на обычный город -> сбрасываем галочку "Весь Израиль", если она вдруг стояла
        await conn.ExecuteAsync("DELETE FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId AND \"CityId\" = @AllIsrael",
            new { ChatId = chatId, AllIsrael = allIsraelCityId });

        // 3. Стандартная логика переключения конкретного города
        var exists = await conn.ExecuteScalarAsync<bool>(
            "SELECT EXISTS(SELECT 1 FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId AND \"CityId\" = @CityId)",
            new { ChatId = chatId, CityId = cityId });

        if (exists)
        {
            await conn.ExecuteAsync("DELETE FROM \"UserSearchCities\" WHERE \"ChatId\" = @ChatId AND \"CityId\" = @CityId",
                new { ChatId = chatId, CityId = cityId });
        }
        else
        {
            await conn.ExecuteAsync("INSERT INTO \"UserSearchCities\" (\"ChatId\", \"CityId\") VALUES (@ChatId, @CityId)",
                new { ChatId = chatId, CityId = cityId });
        }
    }

  

    public async Task<(int filtered, int global, int days)> GetStatsAsync(long chatId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var daysNullable = await conn.QuerySingleOrDefaultAsync<int?>(
            "SELECT \"SearchDepthDays\" FROM \"TelegramUsers\" WHERE \"ChatId\" = @ChatId",
            new { ChatId = chatId });

        int days = daysNullable ?? 7;

        var dateCutoff = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(-days), DateTimeKind.Utc);

        var cityIds = await GetUserCityIdsAsync(chatId);
        var profIds = await GetUserProfessionIdsAsync(chatId);

        var sqlFiltered = @"
            SELECT COUNT(*) 
            FROM ""Vacancies"" 
            WHERE ""AiStatus"" = 1 
              AND ""CreatedAt"" >= @DateCutoff";

        if (cityIds.Any() && !cityIds.Contains(1))
        {
            sqlFiltered += " AND \"CityId\" = ANY(@CityIds)";
        }

        if (profIds.Any())
        {
            sqlFiltered += " AND \"ProfessionId\" = ANY(@ProfIds)";
        }

        var sqlGlobal = @"
            SELECT COUNT(*) 
            FROM ""Vacancies"" 
            WHERE ""AiStatus"" = 1 
              AND ""CreatedAt"" >= @DateCutoff";

        int filtered = await conn.ExecuteScalarAsync<int>(sqlFiltered, new
        {
            DateCutoff = dateCutoff,
            CityIds = cityIds.ToArray(),
            ProfIds = profIds.ToArray()
        });

        int global = await conn.ExecuteScalarAsync<int>(sqlGlobal, new
        {
            DateCutoff = dateCutoff
        });

        return (filtered, global, days);
    }

    public async Task<List<(string CategoryName, string ProfessionName, int Count)>> GetGroupedStatisticsAsync()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var sql = @"
        SELECT 
            c.""Name"" AS CategoryName, 
            p.""Name"" AS ProfessionName, 
            COUNT(v.""Id"") AS Count
        FROM ""JobCategories"" c
        JOIN ""Professions"" p ON p.""CategoryId"" = c.""Id""
        JOIN ""Vacancies"" v ON v.""ProfessionId"" = p.""Id""
        WHERE v.""AiStatus"" = 1
        GROUP BY c.""Name"", p.""Id"", p.""Name""
        ORDER BY c.""Name"" ASC, Count DESC";

        var result = await conn.QueryAsync<(string CategoryName, string ProfessionName, int Count)>(sql);
        return result.ToList();
    }

}