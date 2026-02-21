using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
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
    private readonly Dictionary<long, string> _userStates = new();
    private readonly IConfiguration _config;

    public BotPollingService(ITelegramBotClient botClient, BotDb db, ILogger<BotPollingService> logger, IConfiguration config)
    {
        _botClient = botClient;
        _db = db;
        _logger = logger;
        _config = config;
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
            if (update.Type == UpdateType.Message && update.Message?.Text != null)
            {
                var message = update.Message;
                var chatId = message.Chat.Id;
                var text = message.Text;


                long adminChatId = _config.GetValue<long>("AdminChatId");

                // --- 1. ПРОВЕРКА: Не отвечает ли Админ юзеру? ---
                if (chatId == adminChatId && message.ReplyToMessage?.Text != null)
                {
                    var repliedText = message.ReplyToMessage.Text;
                    // Ищем строку с ID юзера, которую бот сам прикрепил при пересылке
                    if (repliedText.Contains("ID: "))
                    {
                        var idLine = repliedText.Split('\n').FirstOrDefault(l => l.StartsWith("ID: "));
                        if (idLine != null && long.TryParse(idLine.Replace("ID: ", "").Trim(), out long targetUserId))
                        {
                            await botClient.SendMessage(
                                chatId: targetUserId,
                                text: $"👨‍💻 <b>Ответ от поддержки:</b>\n\n{text}",
                                parseMode: ParseMode.Html,
                                cancellationToken: cancellationToken);

                            await botClient.SendMessage(chatId, "✅ Ответ успешно отправлен пользователю.", cancellationToken: cancellationToken);
                            return; // Завершаем обработку, это было служебное сообщение
                        }
                    }
                }



                // 1. Извлекаем реферальный код ДО обращения к БД
                string? inviterCode = null;
                if (text.StartsWith("/start ") && text.Length > 7)
                {
                    inviterCode = text.Substring(7).Trim();
                }

                // 2. Получаем юзера И проверяем, нужно ли кого-то уведомить
                var (user, inviterToNotify) = await _db.GetOrCreateUserAsync(
                    chatId,
                    message.From?.FirstName ?? "Unknown",
                    message.From?.LastName,
                    message.From?.Username,
                    inviterCode
                );

                // 3. Если есть кого уведомить — отправляем сообщение рефоводу
                if (inviterToNotify.HasValue)
                {
                    try
                    {
                        await botClient.SendMessage(
                            chatId: inviterToNotify.Value,
                            text: "🎉 <b>Поздравляем!</b>\n\nВаш друг только что присоединился к боту по вашей ссылке.\nВам автоматически начислен <b>Premium-доступ</b> к свежим вакансиям! 🎁",
                            parseMode: ParseMode.Html,
                            cancellationToken: cancellationToken
                        );
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, $"Не удалось отправить уведомление о Premium пользователю {inviterToNotify.Value}. Возможно, он заблокировал бота.");
                    }
                }

                string userDisplay = string.IsNullOrEmpty(user.Username) ? user.FirstName : $"@{user.Username}";
                _logger.LogInformation($"[Текст от {userDisplay}]: {text}");

                // --- НОВЫЙ БЛОК: ПРОВЕРКА ЖДЕМ ЛИ МЫ ТЕКСТ ОТ ЮЗЕРА ДЛЯ АДМИНА? ---
                if (_userStates.TryGetValue(chatId, out var state) && state == "waiting_for_admin")
                {
                    // Если юзер передумал и нажал другую кнопку главного меню или отмену
                    if (text == "❌ Отменить" || text.StartsWith("/start") || text == "🔍 Найти работу" || text == "⚙️ Настройки фильтра")
                    {
                        _userStates.Remove(chatId);
                        // Идем дальше, чтобы обработать эти команды в основном switch
                    }
                    else
                    {
                        _userStates.Remove(chatId); // Очищаем состояние

                        if (adminChatId != 0)
                        {
                            // Пересылаем текст тебе, прикрепив ID для обратной связи
                            await botClient.SendMessage(
                                chatId: adminChatId,
                                text: $"✉️ <b>Новое обращение:</b>\nОт: {userDisplay}\nID: {chatId}\n\n{text}",
                                parseMode: ParseMode.Html,
                                cancellationToken: cancellationToken);

                            // Возвращаем главное меню юзеру
                            var replyMenu = new ReplyKeyboardMarkup(new[]
                            {
                                new KeyboardButton[] { "🔍 Найти работу",  "⚙️ Настройки фильтра" },
                                new KeyboardButton[] { "🎁 Пригласить друга", "📩 Написать админу" }
                            })
                            { ResizeKeyboard = true };

                            await botClient.SendMessage(chatId,
                                "✅ <b>Ваше сообщение отправлено!</b>\nАдминистратор ответит вам здесь, прямо в боте.",
                                parseMode: ParseMode.Html,
                                replyMarkup: replyMenu,
                                cancellationToken: cancellationToken);
                        }
                        else
                        {
                            await botClient.SendMessage(chatId, "⚠️ Внутренняя ошибка: ID администратора не настроен.", cancellationToken: cancellationToken);
                        }
                        return; // Прерываем дальнейшую обработку, так как текст улетел админу
                    }
                }


                if (text.StartsWith("/start"))
                {
                    var replyMenu = new ReplyKeyboardMarkup(new[]
                    {
                    new KeyboardButton[] { "🔍 Найти работу",  "⚙️ Настройки фильтра" },
                    new KeyboardButton[] { "🎁 Пригласить друга", "📩 Написать админу" }
                })
                    {
                        ResizeKeyboard = true
                    };

                    await botClient.SendMessage(
                        chatId: chatId,
                        text: $"Привет, {user.FirstName}! 👋\n\nЯ — <b>WorkWiseAI</b>. Помогу найти работу в Израиле.",
                        parseMode: ParseMode.Html,
                        replyMarkup: replyMenu,
                        cancellationToken: cancellationToken);

                    return;
                }

                switch (text)
                {
                    case "🔍 Найти работу":
                        await SendJobsBatch(chatId, 0, cancellationToken);
                        break;

                    case "⚙️ Настройки фильтра":
                        var (userForTextMenu, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                        await botClient.SendMessage(chatId,
                            "⚙️ <b>Настройки поиска</b>\nВыберите, что хотите настроить:",
                            parseMode: ParseMode.Html,
                            replyMarkup: MenuBuilder.BuildSettingsHub(userForTextMenu),
                            cancellationToken: cancellationToken);
                        break;

                    case "🎁 Пригласить друга":
                        var botMe = await botClient.GetMe(cancellationToken);
                        string link = $"https://t.me/{botMe.Username}?start={user.RefCode}";

                        await botClient.SendMessage(chatId,
                            $"🎁 <b>Пригласи друга и получи Premium!</b>\n\nДелись ссылкой с друзьями. Когда они запустят бота, ты автоматически получишь премиум-доступ к самым свежим вакансиям.\n\nТвоя персональная ссылка:\n<code>{link}</code>",
                            parseMode: ParseMode.Html, cancellationToken: cancellationToken);
                        break;

                    // --- ИЗМЕНЕННЫЙ БЛОК: Кнопка Написать админу ---
                    case "📩 Написать админу":
                        _userStates[chatId] = "waiting_for_admin"; // Запоминаем, что ждем текст от этого юзера

                        var cancelMenu = new ReplyKeyboardMarkup(new[] { new KeyboardButton("❌ Отменить") }) { ResizeKeyboard = true };

                        await botClient.SendMessage(chatId,
                            "✍️ <b>Напишите ваше сообщение в ответ:</b>\n\nОно будет передано администратору, и ответ придет прямо сюда.",
                            parseMode: ParseMode.Html,
                            replyMarkup: cancelMenu,
                            cancellationToken: cancellationToken);
                        break;

                    // --- НОВЫЙ БЛОК: Кнопка Отмены ---
                    case "❌ Отменить":
                        var mainMenu = new ReplyKeyboardMarkup(new[]
                        {
                            new KeyboardButton[] { "🔍 Найти работу",  "⚙️ Настройки фильтра" },
                            new KeyboardButton[] { "🎁 Пригласить друга", "📩 Написать админу" }
                        })
                        { ResizeKeyboard = true };

                        await botClient.SendMessage(chatId, "Действие отменено. Вы вернулись в главное меню.", replyMarkup: mainMenu, cancellationToken: cancellationToken);
                        break;
                }
            }
            else if (update.Type == UpdateType.CallbackQuery)
            {
                var callbackQuery = update.CallbackQuery;
                if (callbackQuery?.Message == null || callbackQuery.Data == null) return;

                var chatId = callbackQuery.Message.Chat.Id;
                var data = callbackQuery.Data;

                _logger.LogInformation($"[Callback от {chatId}]: {data}");

                switch (data)
                {
                    case "settings_hub":
                        var (hubUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "⚙️ **Настройки радара вакансий:**\nВыберите, что хотите настроить:",
                            parseMode: ParseMode.Markdown,
                            replyMarkup: MenuBuilder.BuildSettingsHub(hubUser),
                            cancellationToken: cancellationToken);
                        break;

                    case "settings_cities":
                        var allCities = await _db.GetAllCitiesAsync();
                        var userCityIds = await _db.GetUserCityIdsAsync(chatId);
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "📍 **Выберите города:**",
                            parseMode: ParseMode.Markdown, replyMarkup: MenuBuilder.BuildCitiesMenu(allCities, userCityIds), cancellationToken: cancellationToken);
                        break;

                    case "settings_categories":
                        var allCats = await _db.GetAllCategoriesAsync();
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "📂 Выберите раздел, чтобы уточнить вашу специальность:",
                            parseMode: ParseMode.Markdown,
                            replyMarkup: MenuBuilder.BuildCategoriesMenuForProfessions(allCats),
                            cancellationToken: cancellationToken);
                        break;

                    case string s when s.StartsWith("opencat_"):
                        int catId = int.Parse(s.Replace("opencat_", ""));
                        var profs = await _db.GetProfessionsByCategoryAsync(catId);
                        var userProfs = await _db.GetUserProfessionIdsAsync(chatId);

                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "🛠 **Отметьте нужные профессии:**",
                            parseMode: ParseMode.Markdown,
                            replyMarkup: MenuBuilder.BuildProfessionsMenu(catId, profs, userProfs),
                            cancellationToken: cancellationToken);
                        break;

                    case string s when s.StartsWith("prof_"):
                        var parts = s.Replace("prof_", "").Split('_');
                        int profId = int.Parse(parts[0]);
                        int currentCatId = int.Parse(parts[1]);

                        await _db.ToggleUserProfessionAsync(chatId, profId);

                        var updatedProfs = await _db.GetProfessionsByCategoryAsync(currentCatId);
                        var updatedUserProfs = await _db.GetUserProfessionIdsAsync(chatId);

                        await botClient.EditMessageReplyMarkup(chatId, callbackQuery.Message.MessageId,
                            replyMarkup: MenuBuilder.BuildProfessionsMenu(currentCatId, updatedProfs, updatedUserProfs),
                            cancellationToken: cancellationToken);
                        break;

                    case "settings_depth":
                        // ОБРАТИ ВНИМАНИЕ: тут мы используем кортеж и игнорируем второе значение через `_`
                        var (currentUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                        await botClient.EditMessageText(chatId, callbackQuery.Message.MessageId,
                            "📅 **За какой период искать вакансии?**",
                            parseMode: ParseMode.Markdown, replyMarkup: MenuBuilder.BuildSearchDepthMenu(currentUser.SearchDepthDays), cancellationToken: cancellationToken);
                        break;

                    case "menu_close":
                        await botClient.DeleteMessage(chatId, callbackQuery.Message.MessageId, cancellationToken);
                        await botClient.SendMessage(chatId, "✅ Настройки сохранены!", cancellationToken: cancellationToken);
                        break;

                    case string s when s.StartsWith("city_"):
                        int cityId = int.Parse(s.Replace("city_", ""));
                        await _db.ToggleUserCityAsync(chatId, cityId);
                        var updatedCities = await _db.GetAllCitiesAsync();
                        var updatedUserCities = await _db.GetUserCityIdsAsync(chatId);
                        await botClient.EditMessageReplyMarkup(chatId, callbackQuery.Message.MessageId,
                            replyMarkup: MenuBuilder.BuildCitiesMenu(updatedCities, updatedUserCities), cancellationToken: cancellationToken);
                        break;

                    case string s when s.StartsWith("set_depth_"):
                        int days = int.Parse(s.Replace("set_depth_", ""));
                        await _db.UpdateSearchDepthAsync(chatId, days);
                        await botClient.EditMessageReplyMarkup(chatId, callbackQuery.Message.MessageId,
                            replyMarkup: MenuBuilder.BuildSearchDepthMenu(days), cancellationToken: cancellationToken);

                        await botClient.AnswerCallbackQuery(callbackQuery.Id, $"✅ Срок изменен на {days} дн.", cancellationToken: cancellationToken);
                        return;

                    case string s when s.StartsWith("more_jobs_"):
                        int nextOffset = int.Parse(s.Replace("more_jobs_", ""));
                        await SendJobsBatch(chatId, nextOffset, cancellationToken);
                        break;

                    case string s when s.StartsWith("call_"):
                        var callParts = s.Replace("call_", "").Split('_');
                        if (callParts.Length == 2)
                        {
                            int vacancyId2 = int.Parse(callParts[0]);
                            string phone = callParts[1];

                            _logger.LogInformation($"[СТАТИСТИКА] Юзер {chatId} запросил номер для вакансии ID: {vacancyId2}");

                            await botClient.AnswerCallbackQuery(callbackQuery.Id, cancellationToken: cancellationToken);

                            string callablePhone = phone.StartsWith("0") ? "+972" + phone.Substring(1) : phone;

                            await botClient.SendMessage(
                                chatId: chatId,
                                text: $"📞 Контактный номер работодателя:\n\n{callablePhone}\n\n*(Нажмите на номер, чтобы позвонить)*",
                                parseMode: ParseMode.Markdown,
                                cancellationToken: cancellationToken
                            );
                        }
                        break;

                    case "stats_view":
                        var stats = await _db.GetGroupedStatisticsAsync();

                        if (!stats.Any())
                        {
                            await botClient.AnswerCallbackQuery(callbackQuery.Id, "Вакансий пока нет", showAlert: true);
                            break;
                        }

                        var sb = new System.Text.StringBuilder();
                        sb.AppendLine("<b>📊 Вакансии по разделам:</b>\n");

                        string currentCategory = "";

                        foreach (var item in stats)
                        {
                            if (currentCategory != item.CategoryName)
                            {
                                currentCategory = item.CategoryName;
                                sb.AppendLine($"\n📂 <b>{currentCategory.ToUpper()}</b>");
                            }

                            sb.AppendLine($"  ├ {item.ProfessionName}: <b>{item.Count}</b>");
                        }
                        var (statsUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);

                        await botClient.EditMessageText(
                            chatId: chatId,
                            messageId: callbackQuery.Message!.MessageId,
                            text: sb.ToString(),
                            parseMode: ParseMode.Html,
                            replyMarkup: MenuBuilder.BuildSettingsHub(statsUser),
                            cancellationToken: cancellationToken);
                        break;

                    case "toggle_alerts":
                        var (alertUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);

                        // ПРОВЕРКА НА PREMIUM
                        if (!alertUser.HasPremiumAlerts)
                        {
                            // Выводим всплывающее окно (alert)
                            await botClient.AnswerCallbackQuery(
                                callbackQuery.Id,
                                "⭐️ Эта функция доступна только с Premium!\n\nНажмите «🎁 Пригласить друга» в главном меню, чтобы получить доступ.",
                                showAlert: true,
                                cancellationToken: cancellationToken);
                            return; // Прерываем выполнение
                        }

                        // Если Premium есть — меняем статус на противоположный
                        bool newState = !alertUser.IsAlertsEnabled;
                        await _db.ToggleAlertsAsync(chatId, newState);
                        alertUser.IsAlertsEnabled = newState; // обновляем локально для меню

                        // Обновляем кнопку в меню
                        await botClient.EditMessageReplyMarkup(chatId, callbackQuery.Message.MessageId,
                            replyMarkup: MenuBuilder.BuildSettingsHub(alertUser), cancellationToken: cancellationToken);

                        // Уведомляем юзера
                        await botClient.AnswerCallbackQuery(callbackQuery.Id,
                            newState ? "✅ Рассылка свежих вакансий ВКЛЮЧЕНА" : "🔕 Рассылка ВЫКЛЮЧЕНА",
                            cancellationToken: cancellationToken);
                        break;
                }

                await botClient.AnswerCallbackQuery(callbackQuery.Id, cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при обработке Update");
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






    private async Task SendJobsBatch(long chatId, int offset, CancellationToken ct)
    {
        try
        {
            const int pageSize = 5;

            // Если это первый клик "Найти работу"
            if (offset == 0)
            {
                var stats = await _db.GetStatsAsync(chatId);

                if (stats.filtered == 0)
                {
                    await _botClient.SendMessage(chatId,
                        $"🔍 По твоим фильтрам ничего не нашли за {stats.days} дн.\n" +
                        $"<i>(Всего в базе за этот срок: {stats.global} шт.)</i>",
                        parseMode: ParseMode.Html, cancellationToken: ct);
                    return;
                }

                await _botClient.SendMessage(chatId,
                    $"📊 Найдено: <b>{stats.filtered}</b> / {stats.global} вакансий\n" +
                    $"📅 За последние {stats.days} дн.",
                    parseMode: ParseMode.Html, cancellationToken: ct);
            }

            // Получаем пачку вакансий
            var (vacancies, depth) = await _db.GetUserVacanciesAsync(chatId, pageSize, offset);

            foreach (var v in vacancies)
            {
                // Форматируем телефон для кликабельности (+972)
                string raw = v.PhoneNumber?.Trim().Replace(" ", "").Replace("-", "").Replace("+", "") ?? "";
                string displayPhone = string.IsNullOrWhiteSpace(raw) ? "" :
                    (raw.StartsWith("0") ? "+972" + raw.Substring(1) : "+" + raw);

                string waNumber = raw.StartsWith("0") ? "972" + raw.Substring(1) : raw;

                // Зарплата с твоей переменной v.Currency
                string salaryText = (v.SalaryPerHour.HasValue && v.SalaryPerHour > 0)
                    ? $"{v.SalaryPerHour} {v.Currency}/час" : "Не указана";

                // Собираем текст по твоему формату (номер после даты)
                var messageText = $"<b>📌 {v.Title ?? "Вакансия"}</b>\n" +
                                  $"💰 ЗП: {salaryText}\n" +
                                  $"📍 Город: {v.CityName ?? "Не указан"}\n" +
                                  $"🕒 График: {v.Schedule ?? "-"}\n" +
                                   $"🕒 График: {v.Schedule ?? "-"}\n" +
                                  $"📅 Дата: {v.CreatedAt:dd.MM.yyyy}\n" +
                              //      $"Иврит: {v.HebrewLevel}\n" +
                                  $"📞 {displayPhone}\n\n" +
                                  $"{v.CleanText?.Replace("<", "&lt;").Replace(">", "&gt;")}";

                // Кнопки: WhatsApp и Facebook
                var row = new List<InlineKeyboardButton>();
                if (!string.IsNullOrWhiteSpace(waNumber))
                    row.Add(InlineKeyboardButton.WithUrl("💬 WhatsApp", $"https://wa.me/{waNumber}"));

                if (!string.IsNullOrWhiteSpace(v.PostUrl))
                    row.Add(InlineKeyboardButton.WithUrl("🔵 Facebook", v.PostUrl));

                await _botClient.SendMessage(
                    chatId: chatId,
                    text: messageText,
                    parseMode: ParseMode.Html,
                    replyMarkup: new InlineKeyboardMarkup(row.ToArray()),
                    cancellationToken: ct);
            }

            // Кнопка пагинации
            if (vacancies.Count == pageSize)
            {
                var moreBtn = new InlineKeyboardMarkup(
                    InlineKeyboardButton.WithCallbackData("➕ Показать еще 5", $"more_jobs_{offset + pageSize}")
                );
                await _botClient.SendMessage(chatId, "👇 Листать дальше:", replyMarkup: moreBtn, cancellationToken: ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SendJobsBatch] Ошибка");
        }
    }




}