using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using WorkWiseAI.Data;   // Проверь, что неймспейс совпадает с твоим BotDb
using WorkWiseAI.Models;

namespace WorkWiseAI.Services;

public class BotPollingService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly BotDb _db;
    private readonly ILogger<BotPollingService> _logger;

    public BotPollingService(ITelegramBotClient botClient, BotDb db, ILogger<BotPollingService> logger)
    {
        _botClient = botClient;
        _db = db;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("🚀 Bot Polling Service запущен!");

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = Array.Empty<UpdateType>() // Разрешаем получать все типы событий
        };

        // Глобальный цикл, чтобы бот не умирал при обрыве связи
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _botClient.ReceiveAsync(
                    updateHandler: HandleUpdateAsync,
                    errorHandler: HandlePollingErrorAsync,
                    receiverOptions: receiverOptions,
                    cancellationToken: stoppingToken
                );
            }
            catch (OperationCanceledException)
            {
                break; // Нормальное завершение (Ctrl+C)
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "🚨 Фатальная ошибка поллера. Ждем 5 сек и перезапускаем...");
                await Task.Delay(5000, stoppingToken);
            }
        }
    }

    private async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        try
        {
            // Формируем детальное описание пользователя для логов (Username, если есть, иначе FirstName + ChatId)
            var userDisplay = update.Message?.From?.Username != null
                ? $"@{update.Message.From.Username} ({update.Message.Chat.Id})"
                : update.CallbackQuery?.From?.Username != null
                    ? $"@{update.CallbackQuery.From.Username} ({update.CallbackQuery.Message?.Chat.Id})"
                    : $"{update.Message?.From?.FirstName ?? update.CallbackQuery?.From?.FirstName ?? "Гость"} ({update.Message?.Chat.Id ?? update.CallbackQuery?.Message?.Chat.Id})";

            // 1. ОБРАБОТКА ОБЫЧНЫХ СООБЩЕНИЙ (Текст)
            if (update.Type == UpdateType.Message && update.Message?.Text != null)
            {
                var message = update.Message;
                var chatId = message.Chat.Id;
                var text = message.Text.Trim();

                _logger.LogInformation($"[Текст от {userDisplay}]: {text}");

                if (text.StartsWith("/start"))
                {
                    // Ищем реф-код (напр. "/start ref_123")
                    string? refCode = text.Split(' ').Length > 1 && text.Split(' ')[1].StartsWith("ref_")
                        ? text.Split(' ')[1].Substring(4)
                        : null;

                    var user = await _db.GetOrCreateUserAsync(
                        chatId,
                        message.From?.FirstName ?? "Гость",
                        message.From?.LastName,
                        message.From?.Username,
                        refCode);

                    var mainMenu = new ReplyKeyboardMarkup(new[]
                    {
                    new KeyboardButton[] { "🔍 Найти работу", "⚙️ Настройки фильтра" },
                    new KeyboardButton[] { "🎁 Пригласить друга (Premium)" }
                })
                    { ResizeKeyboard = true };

                    await botClient.SendMessage(chatId,
                        $"Привет, {user.FirstName}! 👋\nДобро пожаловать в WorkWise AI.",
                        replyMarkup: mainMenu,
                        cancellationToken: cancellationToken);
                }
                else if (text == "⚙️ Настройки фильтра")
                {
                    await botClient.SendMessage(chatId,
                        "⚙️ **Настройки радара вакансий:**\nВыберите, что хотите настроить:",
                        parseMode: ParseMode.Markdown,
                        replyMarkup: MenuBuilder.BuildSettingsHub(),
                        cancellationToken: cancellationToken);
                }
            }
            // 2. ОБРАБОТКА НАЖАТИЙ INLINE-КНОПОК
            else if (update.Type == UpdateType.CallbackQuery && update.CallbackQuery != null)
            {
                var callbackQuery = update.CallbackQuery;
                var chatId = callbackQuery.Message!.Chat.Id;
                var data = callbackQuery.Data;

                _logger.LogInformation($"[Кнопка от {userDisplay}]: {data}");

                if (data != null)
                {
                    // --- НАВИГАЦИЯ ПО ХАБУ ---
                    if (data == "settings_hub")
                    {
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "⚙️ **Настройки радара вакансий:**\nВыберите, что хотите настроить:",
                            parseMode: ParseMode.Markdown, replyMarkup: MenuBuilder.BuildSettingsHub(), cancellationToken: cancellationToken);
                    }
                    else if (data == "settings_cities")
                    {
                        var allCities = await _db.GetAllCitiesAsync();
                        var userCityIds = await _db.GetUserCityIdsAsync(chatId);
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "📍 **Выберите города:**",
                            parseMode: ParseMode.Markdown, replyMarkup: MenuBuilder.BuildCitiesMenu(allCities, userCityIds), cancellationToken: cancellationToken);
                    }
                    else if (data == "settings_categories")
                    {
                        var allCats = await _db.GetAllCategoriesAsync();
                        var userCatIds = await _db.GetUserCategoryIdsAsync(chatId);
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "🛠 **Выберите сферы работы:**",
                            parseMode: ParseMode.Markdown, replyMarkup: MenuBuilder.BuildCategoriesMenu(allCats, userCatIds), cancellationToken: cancellationToken);
                    }
                    else if (data == "menu_close")
                    {
                        await botClient.DeleteMessage(chatId, callbackQuery.Message.MessageId, cancellationToken);
                        await botClient.SendMessage(chatId, "✅ Настройки сохранены!", cancellationToken: cancellationToken);
                    }
                    // --- ПЕРЕКЛЮЧЕНИЕ ГОРОДА ---
                    else if (data.StartsWith("city_"))
                    {
                        int cityId = int.Parse(data.Replace("city_", ""));
                        await _db.ToggleUserCityAsync(chatId, cityId);

                        var allCities = await _db.GetAllCitiesAsync();
                        var userCityIds = await _db.GetUserCityIdsAsync(chatId);
                        await botClient.EditMessageReplyMarkup(chatId, callbackQuery.Message.MessageId,
                            replyMarkup: MenuBuilder.BuildCitiesMenu(allCities, userCityIds), cancellationToken: cancellationToken);
                    }
                    // --- ПЕРЕКЛЮЧЕНИЕ КАТЕГОРИИ ---
                    else if (data.StartsWith("cat_"))
                    {
                        int catId = int.Parse(data.Replace("cat_", ""));
                        await _db.ToggleUserCategoryAsync(chatId, catId);

                        var allCats = await _db.GetAllCategoriesAsync();
                        var userCatIds = await _db.GetUserCategoryIdsAsync(chatId);
                        await botClient.EditMessageReplyMarkup(chatId, callbackQuery.Message.MessageId,
                            replyMarkup: MenuBuilder.BuildCategoriesMenu(allCats, userCatIds), cancellationToken: cancellationToken);
                    }
                }

                // Обязательно отвечаем Telegram, чтобы кнопка не "висела" в загрузке
                await botClient.AnswerCallbackQuery(callbackQuery.Id, cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"❌ Ошибка обработки апдейта {update.Id}");
        }
    }

    private Task HandlePollingErrorAsync(ITelegramBotClient botClient, Exception exception, CancellationToken cancellationToken)
    {
        var errorMessage = exception switch
        {
            ApiRequestException apiRequestException
                => $"Telegram API Error: [{apiRequestException.ErrorCode}] {apiRequestException.Message}",
            _ => exception.ToString()
        };

        _logger.LogError(errorMessage);
        return Task.CompletedTask;
    }
}