using Telegram.Bot.Types.ReplyMarkups;
using WorkWiseAI.Models;

namespace WorkWiseAI.Services;

public static class MenuBuilder
{
    // 1. Главный хаб настроек (выбор между Городами и Категориями)
    public static InlineKeyboardMarkup BuildSettingsHub()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("📍 Настроить Города", "settings_cities") },
            new[] { InlineKeyboardButton.WithCallbackData("🛠 Настроить Сферы работы", "settings_categories") },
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
}