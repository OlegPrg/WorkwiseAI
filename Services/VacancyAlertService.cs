using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using WorkWiseAI.Data;
using WorkWiseAI.Models;

namespace WorkWiseAI.Services;

public class VacancyAlertService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly BotDb _db;
    private readonly ILogger<VacancyAlertService> _logger;

    public VacancyAlertService(ITelegramBotClient botClient, BotDb db, ILogger<VacancyAlertService> logger)
    {
        _botClient = botClient;
        _db = db;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("⏳ Сервис обработки очереди Premium-рассылок запущен!");
     //  return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 1. Берем вакансии из очереди
                var pendingItems = await _db.GetPendingAlertsAsync();

                if (pendingItems.Any())
                {
                    foreach (var item in pendingItems)
                    {
                        // 2. Ищем, кому подходит
                        var targetUserIds = await _db.GetMatchingUsersForVacancyAsync(item.CityId, item.ProfessionId);

                        // 3. Если есть кому слать - получаем саму вакансию
                        if (targetUserIds.Any())
                        {
                            var v = await _db.GetVacancyByIdAsync(item.VacancyId);
                            if (v != null)
                            {
                                await DistributeToUsersAsync(v, targetUserIds, stoppingToken);
                            }
                        }

                        // 4. Удаляем из очереди в любом случае (даже если никому не подошла)
                        await _db.RemoveFromAlertQueueAsync(item.QueueId);
                    }
                }
                else
                {
                    // Если очередь пуста, спим 15 секунд и проверяем снова
                    await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при чтении очереди вакансий.");
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); // При ошибке спим чуть дольше
            }
        }
    }

    private async Task DistributeToUsersAsync(Vacancy v, List<long> targetUserIds, CancellationToken stoppingToken)
    {
        string rawPhone = v.PhoneNumber?.Trim().Replace(" ", "").Replace("-", "").Replace("+", "") ?? "";
        string displayPhone = string.IsNullOrWhiteSpace(rawPhone) ? "" :
            (rawPhone.StartsWith("0") ? "+972" + rawPhone.Substring(1) : "+" + rawPhone);
        string waNumber = rawPhone.StartsWith("0") ? "972" + rawPhone.Substring(1) : rawPhone;

        string salaryText = (v.SalaryPerHour.HasValue && v.SalaryPerHour > 0)
            ? $"{v.SalaryPerHour} ILS/час" : "Не указана";
        string dateStr = v.CreatedAt.HasValue ? v.CreatedAt.Value.ToString("dd.MM.yyyy") : DateTime.Now.ToString("dd.MM.yyyy");

        string messageText = $"⚡️ <b>Свежая вакансия по вашему радару!</b>\n\n" +
                             $"<b>📌 {v.Title ?? "Вакансия"}</b>\n" +
                             $"💰 ЗП: {salaryText}\n" +
                             $"📍 Город: {v.CityName ?? "Не указан"}\n" +
                             $"🕒 График: {v.Schedule ?? "-"}\n" +
                             $"📅 Дата: {dateStr}\n" +
                             $"📞 {displayPhone}\n\n" +
                             $"{v.CleanText?.Replace("<", "&lt;").Replace(">", "&gt;")}";

        var row = new List<InlineKeyboardButton>();
        if (!string.IsNullOrWhiteSpace(waNumber))
            row.Add(InlineKeyboardButton.WithUrl("💬 WhatsApp", $"https://wa.me/{waNumber}"));

        if (!string.IsNullOrWhiteSpace(v.PostUrl))
            row.Add(InlineKeyboardButton.WithUrl("🔵 Facebook", v.PostUrl));

        var markup = new InlineKeyboardMarkup(row.ToArray());
        int sentCount = 0;

        foreach (var chatId in targetUserIds)
        {
            try
            {
                await _botClient.SendMessage(chatId, messageText, ParseMode.Html, replyMarkup: markup, cancellationToken: stoppingToken);
                await _db.MarkVacancyAsSentAsync(chatId, v.Id);
                sentCount++;
                await Task.Delay(100, stoppingToken); // Анти-спам задержка
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"Не удалось отправить вакансию {v.Id} юзеру {chatId}. Причина: {ex.Message}");
            }
        }

        if (sentCount > 0)
            _logger.LogInformation($"[РАССЫЛКА] Вакансия {v.Id} отправлена {sentCount} юзерам.");
    }
}