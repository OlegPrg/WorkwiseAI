using Telegram.Bot.Types.ReplyMarkups;
using WorkWiseAI.Models;

namespace WorkWiseAI.Services;

public static class MenuBuilder
{
    // 1. Главный хаб настроек (выбор между Городами и Категориями)
    // Передаем юзера, чтобы знать статус его уведомлений
    public static InlineKeyboardMarkup BuildSettingsHub(TelegramUser user)
    {
        string alertBtnText = user.IsAlertsEnabled ? "⚡️ Свежие вакансии: ВКЛ" : "⚡️ Свежие вакансии: ВЫКЛ";

        return new InlineKeyboardMarkup(new[]
        {
            // 1 ряд: Основные фильтры
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📍 Города", "settings_cities"),
                InlineKeyboardButton.WithCallbackData("💼 Профессии", "settings_categories")
            },
            
            // 2 ряд: Настройка глубины поиска
            new[] { InlineKeyboardButton.WithCallbackData("📅 Срок поиска", "settings_depth") },

            // 3 ряд: Настройка уведомлений
            new[] { InlineKeyboardButton.WithCallbackData(alertBtnText, "toggle_alerts") },
            
            // 4 ряд: Статистика 
            new[] { InlineKeyboardButton.WithCallbackData("📊 Статистика вакансий", "stats_view") },

            // 5 ряд: Выход
            new[] { InlineKeyboardButton.WithCallbackData("✅ Закрыть настройки", "menu_close") }
        });
    }
    // 2. Меню выбора городов (в два столбца)
    public static InlineKeyboardMarkup BuildCitiesMenu(List<DictCity> allCities, List<int> selectedIds)
    {
        var keyboard = new List<InlineKeyboardButton[]>();

        for (int i = 0; i < allCities.Count; i += 2)
        {
            var row = new List<InlineKeyboardButton>();
            for (int j = 0; j < 2 && (i + j) < allCities.Count; j++)
            {
                var city = allCities[i + j];
                // Если ID города есть в списке выбранных юзером — рисуем галочку
                string text = selectedIds.Contains(city.Id) ? $"✅ {city.NameRu}" : city.NameRu ?? city.NameEn;
                row.Add(InlineKeyboardButton.WithCallbackData(text, $"city_{city.Id}"));
            }
            keyboard.Add(row.ToArray());
        }

        keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData("🔙 Назад", "settings_hub") });
        return new InlineKeyboardMarkup(keyboard);
    }

    // 3. МЕТОД, КОТОРОГО НЕ ХВАТАЛО: Меню выбора сфер работы
    public static InlineKeyboardMarkup BuildCategoriesMenu(List<JobCategory> allCategories, List<int> selectedIds)
    {
        var keyboard = new List<InlineKeyboardButton[]>();

        foreach (var cat in allCategories)
        {
            // Если категория выбрана — рисуем галочку
            string text = selectedIds.Contains(cat.Id) ? $"✅ {cat.Name}" : cat.Name;
            keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData(text, $"cat_{cat.Id}") });
        }

        keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData("🔙 Назад", "settings_hub") });
        return new InlineKeyboardMarkup(keyboard);
    }

    public static InlineKeyboardMarkup BuildSearchDepthMenu(int currentDepth)
    {
        var periods = new Dictionary<int, string>
    {
        { 1, "24 часа" },
        { 3, "3 дня" },
        { 7, "7 дней" }
       
    };

        var keyboard = new List<InlineKeyboardButton[]>();
        foreach (var period in periods)
        {
            string text = period.Key == currentDepth ? $"✅ {period.Value}" : period.Value;
            keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData(text, $"set_depth_{period.Key}") });
        }

        keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData("🔙 Назад", "settings_hub") });
        return new InlineKeyboardMarkup(keyboard);
    }

    // 1. Первый уровень: Папки категорий (без галочек)
    public static InlineKeyboardMarkup BuildCategoriesMenuForProfessions(List<JobCategory> categories)
    {
        var keyboard = new List<InlineKeyboardButton[]>();
        foreach (var cat in categories)
        {
            // Отправляем opencat_{Id}, чтобы бот понял, какую папку открыть
            keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData($"📂 {cat.Name}", $"opencat_{cat.Id}") });
        }
        keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData("🔙 Назад в настройки", "settings_hub") });
        return new InlineKeyboardMarkup(keyboard);
    }

    // 2. Второй уровень: Профессии с галочками (внутри выбранной категории)
    public static InlineKeyboardMarkup BuildProfessionsMenu(int categoryId, List<DictProfession> professions, List<int> userProfIds)
    {
        var keyboard = new List<InlineKeyboardButton[]>();
        foreach (var prof in professions)
        {
            string text = userProfIds.Contains(prof.Id) ? $"✅ {prof.Name}" : prof.Name;
            // Передаем и ID профессии (для переключения), и ID категории (чтобы не уйти с экрана)
            keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData(text, $"prof_{prof.Id}_{categoryId}") });
        }
        // Кнопка возврата на уровень выше (к списку папок)
        keyboard.Add(new[] { InlineKeyboardButton.WithCallbackData("🔙 Назад к разделам", "settings_categories") });
        return new InlineKeyboardMarkup(keyboard);
    }
}