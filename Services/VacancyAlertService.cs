using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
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

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pendingItems = await _db.GetPendingAlertsAsync();

                if (pendingItems.Any())
                {
                    foreach (var item in pendingItems)
                    {
                        var v = await _db.GetVacancyByIdAsync(item.VacancyId);
                        if (v != null)
                        {
                            var targetUserIds = await _db.GetMatchingUsersForVacancyAsync(v.City ?? "", item.ProfessionId);
                            if (targetUserIds.Any())
                            {
                                await DistributeToUsersAsync(v, targetUserIds, stoppingToken);
                            }
                        }

                        await _db.RemoveFromAlertQueueAsync(item.QueueId);
                    }
                }
                else
                {
                    await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                }
            }
            catch (TaskCanceledException)
            {
                // Приложение штатно останавливается. Выходим из цикла.
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при чтении очереди вакансий.");

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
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

        // Только шапка
        string messageText = $"⚡️ <b>Свежая вакансия по вашему радару!</b>\n\n" +
                             $"<b>📌 {v.Title ?? "Вакансия"}</b>\n" +
                             $"💰 ЗП: {salaryText}\n" +
                             $"📍 Город: {v.CityName ?? "Не указан"}\n" +
                             $"🕒 График: {v.Schedule ?? "-"}\n" +
                             $"📅 Дата: {dateStr}\n" +
                             $"📞 {displayPhone}";

        var rowLinks = new List<InlineKeyboardButton>();
        if (!string.IsNullOrWhiteSpace(waNumber))
            rowLinks.Add(InlineKeyboardButton.WithUrl("💬 WhatsApp", $"https://wa.me/{waNumber}"));

        if (!string.IsNullOrWhiteSpace(v.PostUrl))
            rowLinks.Add(InlineKeyboardButton.WithUrl("🔵 Facebook", v.PostUrl));

        var rowToggle = new List<InlineKeyboardButton>
        {
            InlineKeyboardButton.WithCallbackData("🔽 Показать описание", $"exp_vac_{v.Id}")
        };

        var keyboard = new List<InlineKeyboardButton[]>();
        if (rowLinks.Any()) keyboard.Add(rowLinks.ToArray());
        keyboard.Add(rowToggle.ToArray());

        var markup = new InlineKeyboardMarkup(keyboard);
        int sentCount = 0;

        foreach (var chatId in targetUserIds)
        {
            try
            {
                await _botClient.SendMessage(chatId, messageText, ParseMode.Html, replyMarkup: markup, cancellationToken: stoppingToken);

                bool limitReached = await _db.MarkVacancyAsSentAsync(chatId, v.Id);
                sentCount++;

                if (limitReached)
                {
                    var (user, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                    var botMe = await _botClient.GetMe();
                    string link = $"https://t.me/{botMe.Username}?start={user.RefCode}";

                    string limitMsg = "🛑 <b>Лимит бесплатных уведомлений исчерпан! (5/5)</b>\n\n" +
                                      "Чтобы продолжить получать уведомления о новых вакансиях <b>мгновенно и безлимитно</b>, пригласите друга по вашей ссылке:\n\n" +
                                      $"<code>{link}</code>\n\n" +
                                      "Как только друг запустит бота, ваш <b>Premium</b> активируется навсегда! 🎁";

                    try
                    {
                        await _botClient.SendMessage(chatId, limitMsg, ParseMode.Html, cancellationToken: stoppingToken);
                    }
                    catch (ApiRequestException limitEx) when (limitEx.ErrorCode == 403)
                    {
                        _logger.LogWarning($"[РАССЫЛКА] Юзер {chatId} заблокировал бота. Отключаем уведомления.");
                        await _db.HandleUserBlockingAsync(chatId);
                    }
                }

                await Task.Delay(100, stoppingToken);
            }
            catch (ApiRequestException apiEx) when (apiEx.ErrorCode == 403)
            {
                _logger.LogWarning($"[РАССЫЛКА] Юзер {chatId} заблокировал бота. Отключаем уведомления.");
                await _db.HandleUserBlockingAsync(chatId);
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