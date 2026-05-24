using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;
using WorkWiseAI.Data;
using System.Text;

namespace WorkWiseAI.Services;

public class AdminStatsService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly BotDb _db;
    private readonly ILogger<AdminStatsService> _logger;
    private readonly IConfiguration _config;

    public AdminStatsService(ITelegramBotClient botClient, BotDb db, ILogger<AdminStatsService> logger, IConfiguration config)
    {
        _botClient = botClient;
        _db = db;
        _logger = logger;
        _config = config;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("📈 Сервис почасовой статистики для админа запущен!");

        try
        {
            // Даем боту 5 минут на старт перед первой отправкой
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

        }
        catch (TaskCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                long adminChatId = _config.GetValue<long>("AdminChatId");

                if (adminChatId != 0)
                {
                    var (totalUsers, totalVacancies, activeFbAccounts, dailyStats) = await _db.GetAdminStatsAsync();

                    var sb = new StringBuilder();
                    sb.AppendLine("📊 <b>Ежечасная статистика WorkWiseAI</b>\n");
                    sb.AppendLine($"👥 Пользователей: <b>{totalUsers}</b>");
                    sb.AppendLine($"💼 Вакансий (AI): <b>{totalVacancies}</b>");
                    sb.AppendLine($"🔑 Активных FB-аккаунтов: <b>{activeFbAccounts}</b>\n");
                    sb.AppendLine("📅 <b>Динамика (7 дней):</b>");

                    foreach (var day in dailyStats)
                    {
                        string dayLabel = day.DateVal.Date == DateTime.UtcNow.Date ? "Сегодня" : day.DateVal.ToString("dd.MM");
                        sb.AppendLine($"🔹 {dayLabel}: +{day.NewUsers} юзеров | +{day.NewVacancies} вакансий");
                    }

                    await _botClient.SendMessage(adminChatId, sb.ToString(), parseMode: ParseMode.Html, cancellationToken: stoppingToken);
                    _logger.LogInformation($"[СТАТИСТИКА] Отчет успешно отправлен админу (ChatId: {adminChatId})");
                }
                else
                {
                    _logger.LogWarning("⚠️ AdminChatId не задан в конфигурации (appsettings.json). Статистика не отправлена.");
                }
            }
            catch (TaskCanceledException)
            {
                // Приложение останавливается, выходим из цикла
                break;
            }
            catch (Exception ex)
            {
                // Ловим любую ошибку (БД отвалилась, Телеграм недоступен и т.д.), чтобы служба не упала
                _logger.LogError(ex, "Критическая ошибка при формировании или отправке статистики админу.");
            }

            try
            {
                // Гарантированно засыпаем на 1 час, независимо от того, была ошибка выше или нет
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }
}