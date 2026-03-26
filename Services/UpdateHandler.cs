using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using WorkWiseAI.Data;


namespace WorkWiseAI.Services;

public class UpdateHandler
{
    private readonly ITelegramBotClient _botClient;
    private readonly BotDb _db;
    private readonly ILogger<UpdateHandler> _logger;
    private readonly IConfiguration _config;
    private readonly Dictionary<long, string> _userStates = new();

    public UpdateHandler(ITelegramBotClient botClient, BotDb db, ILogger<UpdateHandler> logger, IConfiguration config)
    {
        _botClient = botClient;
        _db = db;
        _logger = logger;
        _config = config;
    }

    public async Task HandleUpdateAsync(Update update)
    {
        try
        {
            Console.WriteLine($"[DEBUG RAW] Update Type: {update.Type} | ID: {update.Id}");
            if (update.Type == UpdateType.Message && update.Message?.Text != null)
            {
                await HandleMessage(update.Message);
            }
            else if (update.Type == UpdateType.CallbackQuery && update.CallbackQuery != null)
            {
                await HandleCallback(update.CallbackQuery);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при обработке Webhook Update");
        }
    }

  

    private async Task HandleCallback(CallbackQuery query)
    {
        var chatId = query.Message!.Chat.Id;
        var data = query.Data!;
        var messageId = query.Message.MessageId;

        switch (data)
        {
            case "settings_hub":
                var (hubUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                await _botClient.EditMessageText(chatId, messageId, "⚙️ <b>Настройки радара вакансий:</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildSettingsHub(hubUser));
                break;

            case "settings_cities":
                var allCities = await _db.GetAllCitiesAsync();
                var userCityIds = await _db.GetUserCityIdsAsync(chatId);
                await _botClient.EditMessageText(chatId, messageId, "📍 <b>Выберите города:</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildCitiesMenu(allCities, userCityIds));
                break;

            case "settings_categories":
                var allCats = await _db.GetAllCategoriesAsync();
                await _botClient.EditMessageText(chatId, messageId, "📂 <b>Выберите раздел:</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildCategoriesMenuForProfessions(allCats));
                break;

            case string s when s.StartsWith("opencat_"):
                int catId = int.Parse(s.Replace("opencat_", ""));
                var profs = await _db.GetProfessionsByCategoryAsync(catId);
                var userProfs = await _db.GetUserProfessionIdsAsync(chatId);
                await _botClient.EditMessageText(chatId, messageId, "🛠 <b>Отметьте профессии:</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildProfessionsMenu(catId, profs, userProfs));
                break;

            case string s when s.StartsWith("prof_"):
                var parts = s.Replace("prof_", "").Split('_');
                await _db.ToggleUserProfessionAsync(chatId, int.Parse(parts[0]));
                var upProfs = await _db.GetProfessionsByCategoryAsync(int.Parse(parts[1]));
                var upUserProfs = await _db.GetUserProfessionIdsAsync(chatId);
                await _botClient.EditMessageReplyMarkup(chatId, messageId, replyMarkup: MenuBuilder.BuildProfessionsMenu(int.Parse(parts[1]), upProfs, upUserProfs));
                break;

            case "settings_depth":
                var (dUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                await _botClient.EditMessageText(chatId, messageId, "📅 <b>За какой период искать?</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildSearchDepthMenu(dUser.SearchDepthDays));
                break;

            case "menu_close":
                await _botClient.DeleteMessage(chatId, messageId);
                await _botClient.SendMessage(chatId, "✅ Настройки сохранены!");
                break;

            case string s when s.StartsWith("city_"):
                await _db.ToggleUserCityAsync(chatId, int.Parse(s.Replace("city_", "")));
                var upCities = await _db.GetAllCitiesAsync();
                var upUserCities = await _db.GetUserCityIdsAsync(chatId);
                await _botClient.EditMessageReplyMarkup(chatId, messageId, replyMarkup: MenuBuilder.BuildCitiesMenu(upCities, upUserCities));
                break;

            case string s when s.StartsWith("set_depth_"):
                int days = int.Parse(s.Replace("set_depth_", ""));
                await _db.UpdateSearchDepthAsync(chatId, days);
                await _botClient.EditMessageReplyMarkup(chatId, messageId, replyMarkup: MenuBuilder.BuildSearchDepthMenu(days));
                await _botClient.AnswerCallbackQuery(query.Id, $"✅ Срок: {days} дн.");
                return;

            case string s when s.StartsWith("more_jobs_"):
                await SendJobsBatch(chatId, int.Parse(s.Replace("more_jobs_", "")));
                break;


            case "stats_view":
                var stats = await _db.GetGroupedStatisticsAsync();
                if (!stats.Any())
                {
                    await _botClient.AnswerCallbackQuery(query.Id, "Вакансий пока нет", showAlert: true);
                    return;
                }
                await _botClient.EditMessageText(chatId, messageId, "<b>📊 Живой каталог: Выберите раздел</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildStatsCategories(stats));
                break;

            case string s when s.StartsWith("statcat_"):
                int sCatId = int.Parse(s.Replace("statcat_", ""));
                var allStats = await _db.GetGroupedStatisticsAsync();
                var catName = allStats.FirstOrDefault(x => x.CategoryId == sCatId)?.CategoryName ?? "Специализации";

                await _botClient.EditMessageText(chatId, messageId, $"📂 <b>{catName}</b>\nНажмите на профессию, чтобы посмотреть вакансии:", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildStatsProfessions(allStats, sCatId));
                break;

            case string s when s.StartsWith("showprof_"):
                var p = s.Replace("showprof_", "").Split('_');
                await SendProfessionJobsBatch(chatId, int.Parse(p[0]), int.Parse(p[1]), query.Id);
                break;

            case "premium_invite":
                var (invUser, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
                var botMe = await _botClient.GetMe();
                string link = $"https://t.me/{botMe.Username}?start={invUser.RefCode}";

                // Отправляем новым сообщением, чтобы не стирать само меню настроек
                await _botClient.SendMessage(chatId, $"🎁 <b>Пригласи друга и получи Premium!</b>\n\nОтправь эту ссылку другу. Как только он запустит бота, у тебя активируется Premium-рассылка свежих вакансий!\n\nТвоя персональная ссылка:\n<code>{link}</code>", parseMode: ParseMode.Html);
                await _botClient.AnswerCallbackQuery(query.Id);
                break;


            case "toggle_alerts":
                await HandleToggleAlerts(chatId, messageId, query.Id);
                break;

            case string s when s.StartsWith("exp_vac_"):
                await HandleToggleVacancyDescription(chatId, messageId, int.Parse(s.Replace("exp_vac_", "")), true, query.Id);
                break;

            case string s when s.StartsWith("col_vac_"):
                await HandleToggleVacancyDescription(chatId, messageId, int.Parse(s.Replace("col_vac_", "")), false, query.Id);
                break;
        }

        await _botClient.AnswerCallbackQuery(query.Id);
    }

    private async Task SendJobsBatch(long chatId, int offset)
    {
        const int pageSize = 5;
        if (offset == 0)
        {
            var stats = await _db.GetStatsAsync(chatId);
            if (stats.filtered == 0)
            {
                await _botClient.SendMessage(chatId, $"🔍 По вашим фильтрам ничего не нашли за {stats.days} дн.\n<i>(Всего в базе: {stats.global} шт.)</i>", parseMode: ParseMode.Html);
                return;
            }
            await _botClient.SendMessage(chatId, $"📊 Найдено: <b>{stats.filtered}</b> / {stats.global} вакансий за {stats.days} дн.", parseMode: ParseMode.Html);
        }

        var (vacancies, _) = await _db.GetUserVacanciesAsync(chatId, pageSize, offset);
        foreach (var v in vacancies)
        {
            string raw = v.PhoneNumber?.Trim().Replace(" ", "").Replace("-", "").Replace("+", "") ?? "";
            string displayPhone = string.IsNullOrWhiteSpace(raw) ? "" : (raw.StartsWith("0") ? "+972" + raw.Substring(1) : "+" + raw);
            string waNumber = raw.StartsWith("0") ? "972" + raw.Substring(1) : raw;

            // Формируем только шапку (без CleanText)
            var msg = $"<b>📌 {v.Title ?? "Вакансия"}</b>\n" +
                      $"💰 ЗП: {v.SalaryPerHour} {v.Currency ?? "ILS"}/час\n" +
                      $"📍 Город: {v.CityName ?? "Не указан"}\n" +
                      $"🕒 График: {v.Schedule ?? "-"}\n" +
                      $"📅 Дата: {(v.CreatedAt.HasValue ? v.CreatedAt.Value.ToString("dd.MM.yyyy") : DateTime.Now.ToString("dd.MM.yyyy"))}\n" +
                      $"📞 {displayPhone}";

            var rowLinks = new List<InlineKeyboardButton>();
            if (!string.IsNullOrWhiteSpace(waNumber)) rowLinks.Add(InlineKeyboardButton.WithUrl("💬 WhatsApp", $"https://wa.me/{waNumber}"));
            if (!string.IsNullOrWhiteSpace(v.PostUrl)) rowLinks.Add(InlineKeyboardButton.WithUrl("🔵 Facebook", v.PostUrl));

            var rowToggle = new List<InlineKeyboardButton>
            {
                InlineKeyboardButton.WithCallbackData("🔽 Показать описание", $"exp_vac_{v.Id}")
            };

            var keyboard = new List<InlineKeyboardButton[]>();
            if (rowLinks.Any()) keyboard.Add(rowLinks.ToArray());
            keyboard.Add(rowToggle.ToArray());

            await _botClient.SendMessage(chatId, msg, parseMode: ParseMode.Html, replyMarkup: new InlineKeyboardMarkup(keyboard));
        }

        if (vacancies.Count == pageSize)
        {
            await _botClient.SendMessage(chatId, "👇 Листать дальше:", replyMarkup: new InlineKeyboardMarkup(InlineKeyboardButton.WithCallbackData("➕ Показать еще 5", $"more_jobs_{offset + pageSize}")));
        }
    }



    private async Task HandleToggleAlerts(long chatId, int messageId, string queryId)
    {
        var (user, _) = await _db.GetOrCreateUserAsync(chatId, "User", null, null, null);
     /*   if (!user.HasPremiumAlerts)
        {
            await _botClient.AnswerCallbackQuery(queryId, "⭐️ Доступно только с Premium!\nПригласите друга для активации.", showAlert: true);
            return;
        }
     */

        bool newState = !user.IsAlertsEnabled;
        await _db.ToggleAlertsAsync(chatId, newState);
        user.IsAlertsEnabled = newState;
        await _botClient.EditMessageReplyMarkup(chatId, messageId, replyMarkup: MenuBuilder.BuildSettingsHub(user));
        await _botClient.AnswerCallbackQuery(queryId, newState ? "✅ Рассылка ВКЛЮЧЕНА" : "🔕 Рассылка ВЫКЛЮЧЕНА");
    }




    private ReplyKeyboardMarkup GetMainMenu() => new(new[]
    {
        new KeyboardButton[] { "🔍 Найти работу", "📂 Каталог" },
        new KeyboardButton[] { "⚙️Фильтры", "🆘 Помощь", "📤Поделиться" }
    })
    { ResizeKeyboard = true };

    private async Task HandleMessage(Message message)
    {
        var chatId = message.Chat.Id;
        var text = message.Text!;
        Console.WriteLine($"{chatId} {text}");

        long adminChatId = _config.GetValue<long>("AdminChatId");

        // --- 1. ПРОВЕРКА: Не отвечает ли Админ юзеру? ---
        if (chatId == adminChatId && message.ReplyToMessage?.Text != null)
        {
            var repliedText = message.ReplyToMessage.Text;
            if (repliedText.Contains("ID: "))
            {
                var idLine = repliedText.Split('\n').FirstOrDefault(l => l.StartsWith("ID: "));
                if (idLine != null && long.TryParse(idLine.Replace("ID: ", "").Trim(), out long targetUserId))
                {
                    await _botClient.SendMessage(targetUserId, $"👨‍💻 <b>Ответ от поддержки:</b>\n\n{text}", parseMode: ParseMode.Html);
                    await _botClient.SendMessage(chatId, "✅ Ответ успешно отправлен пользователю.");
                    return;
                }
            }
        }

        // --- ПРОВЕРКА КОМАНД РАССЫЛКИ ДЛЯ АДМИНА ---
        if (chatId == adminChatId && text.StartsWith("broadcast"))
        {
            if (text.Contains("broadcast_test="))
            {
                if (int.TryParse(text.Split('=')[1], out int msgId))
                {
                    var msgText = await _db.GetBroadcastMessageAsync(msgId);
                    if (msgText != null)
                    {
                        var markup = new InlineKeyboardMarkup(InlineKeyboardButton.WithCallbackData("⚙️ Перейти в настройки", "settings_hub"));
                        await _botClient.SendMessage(chatId, $"🛠 <b>ТЕСТ РАССЫЛКИ #{msgId}:</b>\n\n{msgText}", ParseMode.Html, replyMarkup: markup);
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, $"❌ Сообщение с ID {msgId} не найдено в БД.");
                    }
                }
                else
                {
                    await _botClient.SendMessage(chatId, "⚠️ Ошибка формата. Используйте: /broadcast_test=1");
                }
                return; // Прерываем дальнейшую обработку
            }

            if (text.StartsWith("broadcast_alerts="))
            {
                if (int.TryParse(text.Split('=')[1], out int msgId))
                {
                    var msgText = await _db.GetBroadcastMessageAsync(msgId);
                    if (msgText != null)
                    {
                        await _botClient.SendMessage(chatId, $"⏳ <b>Запуск...</b>\nНачинаю рассылку сообщения #{msgId} пользователям без Premium.");

                        var targetUsers = await _db.GetUsersWithoutPremiumAsync();
                        var markup = new InlineKeyboardMarkup(InlineKeyboardButton.WithCallbackData("⚙️ Перейти в настройки", "settings_hub"));

                        // Запускаем рассылку в фоне, чтобы Webhook мгновенно вернул ответ "200 OK" серверу Telegram
                        _ = Task.Run(async () =>
                        {
                            int sentCount = 0;
                            foreach (var userId in targetUsers)
                            {
                                try
                                {
                                    await _botClient.SendMessage(userId, msgText, ParseMode.Html, replyMarkup: markup);
                                    sentCount++;
                                    await Task.Delay(100); // 10 сообщений в секунду - безопасно для Telegram
                                }
                                catch (Exception ex)
                                {
                                    _logger.LogWarning($"Ошибка рассылки юзеру {userId}: {ex.Message}");
                                }
                            }
                            await _botClient.SendMessage(chatId, $"✅ <b>Рассылка #{msgId} завершена!</b>\nУспешно доставлено: {sentCount} из {targetUsers.Count}.");
                        });
                    }
                    else
                    {
                        await _botClient.SendMessage(chatId, $"❌ Сообщение с ID {msgId} не найдено в БД.");
                    }
                }
                else
                {
                    await _botClient.SendMessage(chatId, "⚠️ Ошибка формата. Используйте: /broadcast_alerts=1");
                }
                return; // Прерываем дальнейшую обработку
            }
        }

        // --- 2. Реферальный код и регистрация ---
        string? inviterCode = text.StartsWith("/start ") && text.Length > 7 ? text.Substring(7).Trim() : null;

        var (user, inviterToNotify) = await _db.GetOrCreateUserAsync(
            chatId,
            message.From?.FirstName ?? "Unknown",
            message.From?.LastName,
            message.From?.Username,
            inviterCode
        );

        if (inviterToNotify.HasValue)
        {
            try
            {
                await _botClient.SendMessage(inviterToNotify.Value,
                    "🎉 <b>Поздравляем!</b>\n\nВаш друг присоединился по ссылке. Вам начислен <b>Premium-доступ</b>! 🎁",
                    parseMode: ParseMode.Html);
            }
            catch (Exception ex) { _logger.LogWarning($"Не удалось уведомить рефовода {inviterToNotify}: {ex.Message}"); }
        }

        // --- 3. Проверка состояний (Обратная связь) ---
        if (_userStates.TryGetValue(chatId, out var state) && state == "waiting_for_admin")
        {
            // Учитываем новые кнопки для выхода из режима ожидания
            if (text == "❌ Отменить" || text.StartsWith("/start") || text == "🔍 Найти работу" || text == "📂 Каталог" || text == "⚙️Фильтры" || text == "🆘 Помощь" || text == "📤Поделиться")
            {
                _userStates.Remove(chatId);
            }
            else
            {
                _userStates.Remove(chatId);
                string userDisplay = string.IsNullOrEmpty(user.Username) ? user.FirstName : $"@{user.Username}";

                if (adminChatId != 0)
                {
                    await _botClient.SendMessage(adminChatId, $"✉️ <b>Новое обращение:</b>\nОт: {userDisplay}\nID: {chatId}\n\n{text}", parseMode: ParseMode.Html);
                    await _botClient.SendMessage(chatId, "✅ <b>Ваше сообщение отправлено!</b>\nАдминистратор ответит вам здесь.", parseMode: ParseMode.Html, replyMarkup: GetMainMenu());
                }
                return;
            }
        }

        // --- 4. Команды меню ---
        if (text.StartsWith("/start"))
        {
            await _botClient.SendMessage(chatId, $"Привет, {user.FirstName}! 👋\n\nЯ — <b>WorkWiseAI</b>. Помогу найти работу в Израиле.", parseMode: ParseMode.Html, replyMarkup: GetMainMenu());
            return;
        }

        switch (text)
        {
            case "🔍 Найти работу":
                await SendJobsBatch(chatId, 0);
                break;

            case "📂 Каталог":
                var stats = await _db.GetGroupedStatisticsAsync();
                if (!stats.Any())
                {
                    await _botClient.SendMessage(chatId, "Вакансий пока нет.", parseMode: ParseMode.Html);
                    return;
                }

                await _botClient.SendMessage(chatId, "<b>🗂 Живой каталог: Выберите раздел</b>", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildStatsCategories(stats));
                break;

            case "⚙️Фильтры":
                await _botClient.SendMessage(chatId, "⚙️ <b>Настройки поиска</b>\nВыберите, что хотите настроить:", parseMode: ParseMode.Html, replyMarkup: MenuBuilder.BuildSettingsHub(user));
                break;

            case "🆘 Помощь":
                _userStates[chatId] = "waiting_for_admin";
                await _botClient.SendMessage(chatId, "✍️ <b>Напишите ваше сообщение:</b>\n\nОно будет передано администратору.", parseMode: ParseMode.Html, replyMarkup: new ReplyKeyboardMarkup(new[] { new KeyboardButton("❌ Отменить") }) { ResizeKeyboard = true });
                break;

            case "📤Поделиться":
                var botMe = await _botClient.GetMe();
                string link = $"https://t.me/{botMe.Username}?start={user.RefCode}";
                await _botClient.SendMessage(chatId, $"🎁 <b>Пригласи друга и получи Premium!</b>\n\nОтправь эту ссылку другу. Как только он запустит бота, у тебя активируется Premium-рассылка свежих вакансий!\n\nТвоя персональная ссылка:\n<code>{link}</code>", parseMode: ParseMode.Html);
                break;

            case "❌ Отменить":
                await _botClient.SendMessage(chatId, "Действие отменено.", replyMarkup: GetMainMenu());
                break;
        }
    }





    private async Task SendProfessionJobsBatch(long chatId, int profId, int offset, string queryId)
    {
        const int pageSize = 5;
        var (vacancies, total) = await _db.GetVacanciesByProfessionAsync(profId, pageSize, offset);

        if (total == 0)
        {
            await _botClient.AnswerCallbackQuery(queryId, "Вакансии по этой профессии больше не найдены.", showAlert: true);
            return;
        }

        if (offset == 0)
        {
            await _botClient.SendMessage(chatId, $"🔍 Найдено вакансий: <b>{total}</b>", parseMode: ParseMode.Html);
            await _botClient.AnswerCallbackQuery(queryId); // Убираем часики загрузки с кнопки
        }

        foreach (var v in vacancies)
        {
            string raw = v.PhoneNumber?.Trim().Replace(" ", "").Replace("-", "").Replace("+", "") ?? "";
            string displayPhone = string.IsNullOrWhiteSpace(raw) ? "" : (raw.StartsWith("0") ? "+972" + raw.Substring(1) : "+" + raw);
            string waNumber = raw.StartsWith("0") ? "972" + raw.Substring(1) : raw;

            // Формируем только шапку (без CleanText)
            var msg = $"<b>📌 {v.Title ?? "Вакансия"}</b>\n" +
                      $"💰 ЗП: {v.SalaryPerHour} {v.Currency ?? "ILS"}/час\n" +
                      $"📍 Город: {v.CityName ?? "Не указан"}\n" +
                      $"🕒 График: {v.Schedule ?? "-"}\n" +
                      $"📅 Дата: {(v.CreatedAt.HasValue ? v.CreatedAt.Value.ToString("dd.MM.yyyy") : DateTime.Now.ToString("dd.MM.yyyy"))}\n" +
                      $"📞 {displayPhone}";

            var rowLinks = new List<InlineKeyboardButton>();
            if (!string.IsNullOrWhiteSpace(waNumber)) rowLinks.Add(InlineKeyboardButton.WithUrl("💬 WhatsApp", $"https://wa.me/{waNumber}"));
            if (!string.IsNullOrWhiteSpace(v.PostUrl)) rowLinks.Add(InlineKeyboardButton.WithUrl("🔵 Facebook", v.PostUrl));

            var rowToggle = new List<InlineKeyboardButton>
            {
                InlineKeyboardButton.WithCallbackData("🔽 Показать описание", $"exp_vac_{v.Id}")
            };

            var keyboard = new List<InlineKeyboardButton[]>();
            if (rowLinks.Any()) keyboard.Add(rowLinks.ToArray());
            keyboard.Add(rowToggle.ToArray());

            await _botClient.SendMessage(chatId, msg, parseMode: ParseMode.Html, replyMarkup: new InlineKeyboardMarkup(keyboard));
        }

        if (offset + vacancies.Count < total)
        {
            await _botClient.SendMessage(chatId, "👇 Листать дальше:", replyMarkup: new InlineKeyboardMarkup(new[] { InlineKeyboardButton.WithCallbackData("➕ Показать еще 5", $"showprof_{profId}_{offset + pageSize}") }));
        }
        else if (offset > 0)
        {
            await _botClient.AnswerCallbackQuery(queryId);
        }
    }




    private async Task HandleToggleVacancyDescription(long chatId, int messageId, int vacancyId, bool isExpanded, string queryId)
    {
        var v = await _db.GetVacancyByIdAsync(vacancyId);
        if (v == null)
        {
            await _botClient.AnswerCallbackQuery(queryId, "❌ Вакансия больше не найдена в базе.", showAlert: true);
            return;
        }

        string rawPhone = v.PhoneNumber?.Trim().Replace(" ", "").Replace("-", "").Replace("+", "") ?? "";
        string displayPhone = string.IsNullOrWhiteSpace(rawPhone) ? "" : (rawPhone.StartsWith("0") ? "+972" + rawPhone.Substring(1) : "+" + rawPhone);
        string waNumber = rawPhone.StartsWith("0") ? "972" + rawPhone.Substring(1) : rawPhone;

        string salaryText = (v.SalaryPerHour.HasValue && v.SalaryPerHour > 0) ? $"{v.SalaryPerHour} {v.Currency ?? "ILS"}/час" : "Не указана";
        string dateStr = v.CreatedAt.HasValue ? v.CreatedAt.Value.ToString("dd.MM.yyyy") : DateTime.Now.ToString("dd.MM.yyyy");

        // Формируем базовый текст (только шапка)
        string messageText = $"<b>📌 {v.Title ?? "Вакансия"}</b>\n" +
                             $"💰 ЗП: {salaryText}\n" +
                             $"📍 Город: {v.CityName ?? "Не указан"}\n" +
                             $"🕒 График: {v.Schedule ?? "-"}\n" +
                             $"📅 Дата: {dateStr}\n" +
                             $"📞 {displayPhone}";

        // Если нажали "Развернуть" — приклеиваем полное описание
        if (isExpanded && !string.IsNullOrWhiteSpace(v.CleanText))
        {
            messageText += $"\n\n{v.CleanText.Replace("<", "&lt;").Replace(">", "&gt;")}";
        }

        // Строим клавиатуру заново
        var rowLinks = new List<InlineKeyboardButton>();
        if (!string.IsNullOrWhiteSpace(waNumber))
            rowLinks.Add(InlineKeyboardButton.WithUrl("💬 WhatsApp", $"https://wa.me/{waNumber}"));
        if (!string.IsNullOrWhiteSpace(v.PostUrl))
            rowLinks.Add(InlineKeyboardButton.WithUrl("🔵 Facebook", v.PostUrl));

        var rowToggle = new List<InlineKeyboardButton>();
        if (isExpanded)
            rowToggle.Add(InlineKeyboardButton.WithCallbackData("🔼 Скрыть описание", $"col_vac_{v.Id}"));
        else
            rowToggle.Add(InlineKeyboardButton.WithCallbackData("🔽 Показать описание", $"exp_vac_{v.Id}"));

        var keyboard = new List<InlineKeyboardButton[]>();
        if (rowLinks.Any()) keyboard.Add(rowLinks.ToArray());
        keyboard.Add(rowToggle.ToArray()); // Кнопка разворота всегда снизу

        try
        {
            await _botClient.EditMessageText(chatId, messageId, messageText, ParseMode.Html, replyMarkup: new InlineKeyboardMarkup(keyboard));
        }
        catch (Exception ex)
        {
            _logger.LogWarning($"Ошибка EditMessageText: {ex.Message}");
        }

        await _botClient.AnswerCallbackQuery(queryId);
    }

}