using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using WorkWiseAI.Data;
using WorkWiseAI.Services;

var builder = Host.CreateApplicationBuilder(args);

// Загрузка конфигурации из appsettings.json или переменных окружения
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var botToken = builder.Configuration["TelegramBotToken"];

if (string.IsNullOrEmpty(connectionString) || string.IsNullOrEmpty(botToken))
{
    throw new Exception("Критическая ошибка: Не найдены настройки подключения или токен бота!");
}

// 1. Регистрируем базу данных
builder.Services.AddSingleton<BotDb>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<BotDb>>();
    return new BotDb(connectionString, logger);
});

// 2. Регистрируем Telegram Bot Client
builder.Services.AddSingleton<ITelegramBotClient>(new TelegramBotClient(botToken));

// 3. Регистрируем фоновую службу бота
builder.Services.AddHostedService<BotPollingService>();

builder.Services.AddHostedService<VacancyAlertService>();

var host = builder.Build();
host.Run();