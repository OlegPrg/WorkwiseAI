using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using Telegram.Bot.Types;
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



    public async Task<(TelegramUser User, long? InviterChatIdToNotify)> GetOrCreateUserAsync(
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

                // Юзер уже существует, уведомлять никого не надо
                return (existingUser, null);
            }

            // 2. ЮЗЕР НОВЫЙ. Проверяем реф-код
            long? inviterChatIdToNotify = null;
            string? trafficSource = null;

            if (!string.IsNullOrEmpty(inviterRefCode))
            {


                // ПРОВЕРКА НА ТРАФИК (префиксы tg — реклама, lp — landing page)
                if (inviterRefCode.StartsWith("tg", StringComparison.OrdinalIgnoreCase)
                    || inviterRefCode.StartsWith("lp", StringComparison.OrdinalIgnoreCase))
                {
                    trafficSource = inviterRefCode;
                    inviterRefCode = null; // Это не реф-код, обнуляем для InvitedByRefCode
                    _logger.LogInformation($"📈 Новый юзер {userDisplay} пришел по рекламе: {trafficSource}");
                }
                else
                {

                    long? inviterChatId = await conn.QuerySingleOrDefaultAsync<long?>(
                    "SELECT \"ChatId\" FROM \"TelegramUsers\" WHERE \"RefCode\" = @RefCode",
                    new { RefCode = inviterRefCode });

                    if (inviterChatId.HasValue)
                    {
                        // Начисляем Premium владельцу кода
                        await conn.ExecuteAsync(@"
                UPDATE ""TelegramUsers"" 
                SET ""HasPremiumAlerts"" = true 
                WHERE ""ChatId"" = @InviterChatId",
                            new { InviterChatId = inviterChatId.Value });

                        _logger.LogInformation($"🎁 Владелец кода {inviterRefCode} (ChatId: {inviterChatId}) получил Premium за приглашение {userDisplay}!");

                        // Запоминаем, кого нужно уведомить
                        inviterChatIdToNotify = inviterChatId.Value;
                    }
                    else
                    {
                        _logger.LogWarning($"⚠️ Юзер {userDisplay} пришел по несуществующему коду: {inviterRefCode}");
                        inviterRefCode = null;
                    }
                }
            }

            // 3. Создаем нового юзера
            string newRefCode = GenerateRefCode();

            var insertSql = @"
              INSERT INTO ""TelegramUsers"" 
              (""ChatId"", ""FirstName"", ""LastName"", ""Username"", ""RefCode"", ""InvitedByRefCode"", ""TrafficSource"", ""HasPremiumAlerts"", ""SearchDepthDays"", ""IsAlertsEnabled"")
              VALUES 
              (@ChatId, @FirstName, @LastName, @Username, @RefCode, @InvitedByRefCode, @TrafficSource, @HasPremiumAlerts, 7, false)";

            await conn.ExecuteAsync(insertSql, new
            {
                ChatId = chatId,
                FirstName = firstName,
                LastName = lastName,
                Username = username,
                RefCode = newRefCode,
                InvitedByRefCode = inviterRefCode,
                TrafficSource = trafficSource,
                HasPremiumAlerts = false
            });

            await ToggleUserCityAsync(chatId, 1);
            await ToggleUserProfessionAsync(chatId, 86);

            var newUser = new TelegramUser
            {
                ChatId = chatId,
                FirstName = firstName,
                LastName = lastName,
                Username = username,
                RefCode = newRefCode,
                InvitedByRefCode = inviterRefCode,
                HasPremiumAlerts = false,
                SearchDepthDays = 7,
                IsAlertsEnabled = false
            };
            return (newUser, inviterChatIdToNotify);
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
        return (await conn.QueryAsync<DictCity>("SELECT * FROM \"DictCities\" ORDER BY \"NameRu\" LIMIT 50")).ToList();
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
        var cityNames = await conn.QueryAsync<string>(
            "SELECT c.\"NameRu\" FROM \"UserSearchCities\" usc JOIN \"DictCities\" c ON usc.\"CityId\" = c.\"Id\" WHERE usc.\"ChatId\" = @ChatId",
            new { ChatId = chatId });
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
            sql += " AND (EXISTS (SELECT 1 FROM unnest(@CityNames) AS u_city WHERE v.\"City\" ILIKE '%' || u_city || '%') OR v.\"City\" ILIKE '%01-Другие города%')";
        }

        // Фильтр по профессиям
        if (profIds.Any())
        {
            sql += " AND v.\"ProfessionId\" = ANY(@ProfIds)";
        }

        sql += " ORDER BY v.\"CreatedAt\" DESC OFFSET @Offset LIMIT @Limit";

        var jobs = await conn.QueryAsync<Vacancy>(sql, new
        {
            CityNames = cityNames.ToArray(),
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
        var cityNames = await conn.QueryAsync<string>(
            "SELECT c.\"NameRu\" FROM \"UserSearchCities\" usc JOIN \"DictCities\" c ON usc.\"CityId\" = c.\"Id\" WHERE usc.\"ChatId\" = @ChatId",
            new { ChatId = chatId });
        var profIds = await GetUserProfessionIdsAsync(chatId);

        var sqlFiltered = @"
            SELECT COUNT(*) 
            FROM ""Vacancies"" 
            WHERE ""AiStatus"" = 1 
              AND ""CreatedAt"" >= @DateCutoff";

        if (cityIds.Any() && !cityIds.Contains(1))
        {
            sqlFiltered += " AND (EXISTS (SELECT 1 FROM unnest(@CityNames) AS u_city WHERE \"City\" ILIKE '%' || u_city || '%') OR \"City\" ILIKE '%01-Другие города%')";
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
            CityNames = cityNames.ToArray(),
            ProfIds = profIds.ToArray()
        });

        int global = await conn.ExecuteScalarAsync<int>(sqlGlobal, new
        {
            DateCutoff = dateCutoff
        });

        return (filtered, global, days);
    }

  

    public async Task ToggleAlertsAsync(long chatId, bool isEnabled)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        await conn.ExecuteAsync(
            "UPDATE \"TelegramUsers\" SET \"IsAlertsEnabled\" = @IsEnabled WHERE \"ChatId\" = @ChatId",
            new { IsEnabled = isEnabled, ChatId = chatId });
    }

    // 1. Получаем всех юзеров, у которых есть Premium и включена рассылка
    public async Task<List<TelegramUser>> GetUsersForAlertsAsync()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        return (await conn.QueryAsync<TelegramUser>(
            "SELECT * FROM \"TelegramUsers\" WHERE \"HasPremiumAlerts\" = true AND \"IsAlertsEnabled\" = true"
        )).ToList();
    }

    // 2. Ищем новые вакансии строго по фильтрам юзера (Города и Профессии)
    public async Task<List<Vacancy>> GetUnsentVacanciesForUserAsync(long chatId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        // Учитываем, что в UserSearchProfessions колонка называется UserId, а в UserSearchCities - ChatId (исходя из твоего BotDb)
        var sql = @"
            SELECT v.*, c.""NameRu"" as CityName
            FROM ""Vacancies"" v
            LEFT JOIN ""DictCities"" c ON v.""CityId"" = c.""Id""
            WHERE v.""AiStatus"" = 1 
              AND v.""CreatedAt"" >= NOW() - INTERVAL '1 days'
              AND NOT EXISTS (
                  SELECT 1 FROM ""UserVacancyNotifications"" uvn 
                  WHERE uvn.""ChatId"" = @ChatId AND uvn.""VacancyId"" = v.""Id""
              )
              AND (
                  NOT EXISTS (SELECT 1 FROM ""UserSearchCities"" usc WHERE usc.""ChatId"" = @ChatId) 
                  OR v.""CityId"" IN (SELECT ""CityId"" FROM ""UserSearchCities"" WHERE ""ChatId"" = @ChatId)
              )
              AND (
                  NOT EXISTS (SELECT 1 FROM ""UserSearchProfessions"" usp WHERE usp.""UserId"" = @ChatId) 
                  OR v.""ProfessionId"" IN (SELECT ""ProfessionId"" FROM ""UserSearchProfessions"" WHERE ""UserId"" = @ChatId)
              )
            ORDER BY v.""CreatedAt"" DESC 
            LIMIT 5;";

        return (await conn.QueryAsync<Vacancy>(sql, new { ChatId = chatId })).ToList();
    }

    // 3. Записываем в БД, что вакансия отправлена
  

    // Получаем пачку вакансий из очереди (по 10 штук за раз, чтобы не перегружать память)
    public async Task<List<(int QueueId, int VacancyId, int CityId, int ProfessionId)>> GetPendingAlertsAsync()
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var sql = @"SELECT ""Id"" as QueueId, ""VacancyId"", ""CityId"", ""ProfessionId"" 
                    FROM ""VacancyAlertQueue"" ORDER BY ""CreatedAt"" ASC LIMIT 10";

        return (await conn.QueryAsync<(int, int, int, int)>(sql)).ToList();
    }

    // Удаляем вакансию из очереди после обработки
    public async Task RemoveFromAlertQueueAsync(int queueId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await conn.ExecuteAsync(@"DELETE FROM ""VacancyAlertQueue"" WHERE ""Id"" = @QueueId", new { QueueId = queueId });
    }

    // Получаем саму вакансию для отправки
    public async Task<Vacancy?> GetVacancyByIdAsync(int vacancyId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        var sql = @"SELECT v.*, c.""NameRu"" as CityName FROM ""Vacancies"" v 
                    LEFT JOIN ""DictCities"" c ON v.""CityId"" = c.""Id"" 
                    WHERE v.""Id"" = @Vid";
        return await conn.QuerySingleOrDefaultAsync<Vacancy>(sql, new { Vid = vacancyId });
    }

    // 1. Ищем ChatId юзеров, которым подходит конкретная вакансия

    public async Task<List<long>> GetMatchingUsersForVacancyAsync(string vacancyCityStr, int profId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        var sql = @"
        SELECT u.""ChatId""
        FROM ""TelegramUsers"" u
        WHERE u.""IsAlertsEnabled"" = true
          
          -- НОВАЯ ЛОГИКА: Юзер либо имеет Premium, либо получил меньше 5 уведомлений
          AND (
              u.""HasPremiumAlerts"" = true 
              OR (SELECT COUNT(*) FROM ""UserVacancyNotifications"" uvn WHERE uvn.""ChatId"" = u.""ChatId"") < 5
          )
          
          -- Фильтр по городу (через LIKE по названию)
          AND (
              NOT EXISTS (SELECT 1 FROM ""UserSearchCities"" usc WHERE usc.""ChatId"" = u.""ChatId"") 
              OR EXISTS (
                  SELECT 1 FROM ""UserSearchCities"" usc 
                  JOIN ""DictCities"" dc ON usc.""CityId"" = dc.""Id""
                  WHERE usc.""ChatId"" = u.""ChatId"" 
                  AND (dc.""Id"" = 1 OR @VacancyCityStr ILIKE '%' || dc.""NameRu"" || '%' OR @VacancyCityStr ILIKE '%01-Другие города%')
              )
          )
          
          -- Фильтр по профессии (учитываем, что колонка называется UserId)
          AND (
              NOT EXISTS (SELECT 1 FROM ""UserSearchProfessions"" usp WHERE usp.""UserId"" = u.""ChatId"") 
              OR EXISTS (SELECT 1 FROM ""UserSearchProfessions"" usp WHERE usp.""UserId"" = u.""ChatId"" AND usp.""ProfessionId"" = @ProfId)
          )";

        return (await conn.QueryAsync<long>(sql, new { VacancyCityStr = vacancyCityStr, ProfId = profId })).ToList();
    }


    // 2. Записываем в журнал, что мы уже отправили эту вакансию этому юзеру
    // 2. Записываем в журнал, что мы уже отправили эту вакансию этому юзеру, 
    // и возвращаем true, если это было 5-е (последнее бесплатное) уведомление.
    public async Task<bool> MarkVacancyAsSentAsync(long chatId, int vacancyId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();

        // 1. Записываем факт отправки
        await conn.ExecuteAsync(
            "INSERT INTO \"UserVacancyNotifications\" (\"ChatId\", \"VacancyId\") VALUES (@ChatId, @VacancyId) ON CONFLICT DO NOTHING",
            new { ChatId = chatId, VacancyId = vacancyId });

        // 2. Проверяем: если у юзера НЕТ премиума и количество записей стало ровно 5
        var sql = @"
            SELECT 
                CASE 
                    WHEN u.""HasPremiumAlerts"" = false AND (SELECT COUNT(*) FROM ""UserVacancyNotifications"" WHERE ""ChatId"" = @ChatId) = 5 
                    THEN true 
                    ELSE false 
                END
            FROM ""TelegramUsers"" u
            WHERE u.""ChatId"" = @ChatId";

        return await conn.ExecuteScalarAsync<bool>(sql, new { ChatId = chatId });
    }

    public class DailyStatDto
    {
        public DateTime DateVal { get; set; }
        public int NewUsers { get; set; }
        public int NewVacancies { get; set; }
    }

    public async Task<(int TotalUsers, int TotalVacancies, int ActiveFbAccounts, List<DailyStatDto> DailyStats)> GetAdminStatsAsync()
    {
        try
        {
            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();

            int totalUsers = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM \"TelegramUsers\"");

            int totalVacancies = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM public.\"Vacancies\" WHERE \"AiStatus\" = 1");

            int activeFbAccounts = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM \"FbAccounts\" WHERE \"Status\" = 1");

            var sql = @"
                WITH Dates AS (
                    SELECT (CURRENT_DATE - (i || ' days')::interval)::timestamp AS ""DateVal""
                    FROM generate_series(0, 6) i
                ),
                UserStats AS (
                    SELECT date_trunc('day', ""CreatedAt"")::timestamp AS ""DateVal"", COUNT(*)::int AS ""NewUsers""
                    FROM ""TelegramUsers""
                    WHERE ""CreatedAt"" >= CURRENT_DATE - INTERVAL '7 days'
                    GROUP BY date_trunc('day', ""CreatedAt"")::timestamp
                ),
                VacancyStats AS (
                    SELECT date_trunc('day', ""CreatedAt"")::timestamp AS ""DateVal"", COUNT(*)::int AS ""NewVacancies""
                    FROM public.""Vacancies""
                    WHERE ""CreatedAt"" >= CURRENT_DATE - INTERVAL '7 days' AND ""AiStatus"" = 1
                    GROUP BY date_trunc('day', ""CreatedAt"")::timestamp
                )
                SELECT 
                    d.""DateVal"",
                    COALESCE(u.""NewUsers"", 0) AS ""NewUsers"",
                    COALESCE(v.""NewVacancies"", 0) AS ""NewVacancies""
                FROM Dates d
                LEFT JOIN UserStats u ON d.""DateVal"" = u.""DateVal""
                LEFT JOIN VacancyStats v ON d.""DateVal"" = v.""DateVal""
                ORDER BY d.""DateVal"" DESC;";

            var dailyStats = (await conn.QueryAsync<DailyStatDto>(sql)).ToList();

            return (totalUsers, totalVacancies, activeFbAccounts, dailyStats);
        }
        catch (PostgresException pgEx)
        {
            _logger.LogError(pgEx, $"[DB ERROR] Ошибка PostgreSQL при получении статистики админа. State: {pgEx.SqlState}");
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[DB ERROR] Критическая ошибка БД при получении статистики админа.");
            throw;
        }
    }

    public async Task<List<long>> GetUsersWithoutPremiumAsync()
    {
        using var connection = new NpgsqlConnection(_connectionString); // Или используй свой метод создания подключения, если он вынесен отдельно (например, CreateConnection)
        const string sql = @"SELECT ""ChatId"" FROM ""TelegramUsers"" WHERE ""HasPremiumAlerts"" = false;";
        var result = await connection.QueryAsync<long>(sql);
        return result.ToList();
    }

public async Task<string?> GetBroadcastMessageAsync(int messageId)
{
    using var connection = new NpgsqlConnection(_connectionString);
    const string sql = @"SELECT ""MessageText"" FROM ""BroadcastMessages"" WHERE ""Id"" = @Id;";
    return await connection.QueryFirstOrDefaultAsync<string>(sql, new { Id = messageId });
}

    public async Task<List<StatItem>> GetGroupedStatisticsAsync()
    {
        using var connection = new Npgsql.NpgsqlConnection(_connectionString);
        var sinceDate = DateTime.UtcNow.AddDays(-7); // Ограничение в 7 дней

        var sql = @"
        SELECT 
            c.""Id"" AS ""CategoryId"", 
            c.""Name"" AS ""CategoryName"", 
            p.""Id"" AS ""ProfessionId"", 
            p.""Name"" AS ""ProfessionName"", 
            CAST(COUNT(v.""Id"") AS INT) AS ""Count""
        FROM ""Vacancies"" v
        JOIN ""Professions"" p ON v.""ProfessionId"" = p.""Id""
        JOIN ""JobCategories"" c ON p.""CategoryId"" = c.""Id""
        WHERE v.""CreatedAt"" >= @SinceDate
        GROUP BY c.""Id"", c.""Name"", p.""Id"", p.""Name""
        ORDER BY c.""Name"", ""Count"" DESC;";

        var result = await Dapper.SqlMapper.QueryAsync<StatItem>(connection, sql, new { SinceDate = sinceDate });
        return result.ToList();
    }

    public async Task<(List<Vacancy> vacancies, int total)> GetVacanciesByProfessionAsync(int professionId, int limit, int offset)
    {
        using var connection = new Npgsql.NpgsqlConnection(_connectionString);
        var sinceDate = DateTime.UtcNow.AddDays(-7); // Ограничение в 7 дней

        // Считаем количество свежих вакансий для пагинации
        var countSql = @"
        SELECT COUNT(*) 
        FROM ""Vacancies"" 
        WHERE ""ProfessionId"" = @ProfessionId AND ""CreatedAt"" >= @SinceDate;";

        var total = await Dapper.SqlMapper.ExecuteScalarAsync<int>(connection, countSql, new { ProfessionId = professionId, SinceDate = sinceDate });

        // Достаем сами вакансии
        var sql = @"
        SELECT v.*, c.""NameRu"" as ""CityName""
        FROM ""Vacancies"" v
        LEFT JOIN ""DictCities"" c ON v.""CityId"" = c.""Id""
        WHERE v.""ProfessionId"" = @ProfessionId AND v.""CreatedAt"" >= @SinceDate
        ORDER BY v.""CreatedAt"" DESC
        LIMIT @Limit OFFSET @Offset;";

        var items = await Dapper.SqlMapper.QueryAsync<Vacancy>(connection, sql, new { ProfessionId = professionId, SinceDate = sinceDate, Limit = limit, Offset = offset });

        return (items.ToList(), total);
    }

    public async Task SaveVacancyAsync(long chatId, int vacancyId)
    {
        try
        {
            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();

            var exists = await conn.ExecuteScalarAsync<bool>(
                "SELECT EXISTS(SELECT 1 FROM \"SavedVacancies\" WHERE \"ChatId\" = @ChatId AND \"VacancyId\" = @VacancyId)",
                new { ChatId = chatId, VacancyId = vacancyId });

            if (!exists)
            {
                await conn.ExecuteAsync(
                    "INSERT INTO \"SavedVacancies\" (\"ChatId\", \"VacancyId\", \"SavedAt\") VALUES (@ChatId, @VacancyId, CURRENT_TIMESTAMP)",
                    new { ChatId = chatId, VacancyId = vacancyId });

                _logger.LogInformation($"⭐ Вакансия {vacancyId} сохранена пользователем {chatId}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Ошибка при сохранении вакансии {vacancyId} для {chatId}");
            throw;
        }
    }

    public async Task RemoveSavedVacancyAsync(long chatId, int vacancyId)
    {
        try
        {
            using var conn = new NpgsqlConnection(_connectionString);
            await conn.ExecuteAsync(
                "DELETE FROM \"SavedVacancies\" WHERE \"ChatId\" = @ChatId AND \"VacancyId\" = @VacancyId",
                new { ChatId = chatId, VacancyId = vacancyId });

            _logger.LogInformation($"🗑️ Вакансия {vacancyId} удалена из избранного пользователя {chatId}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Ошибка при удалении избранной вакансии {vacancyId} для {chatId}");
            throw;
        }
    }

    public async Task<bool> IsVacancySavedAsync(long chatId, int vacancyId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        return await conn.ExecuteScalarAsync<bool>(
            "SELECT EXISTS(SELECT 1 FROM \"SavedVacancies\" WHERE \"ChatId\" = @ChatId AND \"VacancyId\" = @VacancyId)",
            new { ChatId = chatId, VacancyId = vacancyId });
    }

    public async Task<List<Vacancy>> GetSavedVacanciesAsync(long chatId, int limit = 20, int offset = 0)
    {
        try
        {
            using var conn = new NpgsqlConnection(_connectionString);

            var sql = @"
                SELECT v.*, c.""NameRu"" as ""CityName""
                FROM ""Vacancies"" v
                INNER JOIN ""SavedVacancies"" s ON v.""Id"" = s.""VacancyId""
                LEFT JOIN ""DictCities"" c ON v.""CityId"" = c.""Id""
                WHERE s.""ChatId"" = @ChatId
                ORDER BY s.""SavedAt"" DESC
                LIMIT @Limit OFFSET @Offset";

            return (await conn.QueryAsync<Vacancy>(sql, new { ChatId = chatId, Limit = limit, Offset = offset })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Ошибка при получении сохраненных вакансий для {chatId}");
            throw;
        }
    }

    public async Task<int> GetSavedVacanciesCountAsync(long chatId)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM \"SavedVacancies\" WHERE \"ChatId\" = @ChatId",
            new { ChatId = chatId });
    }

    public async Task HandleUserBlockingAsync(long chatId)
    {
        try
        {
            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();

            var sql = @"
                UPDATE ""TelegramUsers"" 
                SET ""IsAlertsEnabled"" = false, 
                    ""HasPremiumAlerts"" = false,
                    ""LastActiveAt"" = CURRENT_TIMESTAMP
                WHERE ""ChatId"" = @ChatId";

            await conn.ExecuteAsync(sql, new { ChatId = chatId });
            _logger.LogInformation($"[DB] Пользователь {chatId} деактивирован из-за блокировки бота.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"[DB ERROR] Ошибка при деактивации пользователя {chatId} после блокировки.");
        }
    }
}