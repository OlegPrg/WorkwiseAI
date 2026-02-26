using Microsoft.AspNetCore.Mvc;
using Telegram.Bot;
using Telegram.Bot.Types;
using WorkWiseAI.Data;
using WorkWiseAI.Services;




var builder = WebApplication.CreateBuilder(args);

// В Program.cs
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddFilter("Microsoft", LogLevel.Warning); // Скрывает инфо-логи Microsoft
builder.Logging.AddFilter("System", LogLevel.Warning);    // Скрывает инфо-логи System

// Данные берем из конфига
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var botToken = builder.Configuration["TelegramBotToken"];
var webhookUrl = builder.Configuration["WebhookUrl"];

if (string.IsNullOrEmpty(connectionString) || string.IsNullOrEmpty(botToken))
    throw new Exception("Критическая ошибка: Настройки не найдены!");

// Регистрируем BotDb и BotClient
builder.Services.AddSingleton<BotDb>(sp =>
    new BotDb(connectionString, sp.GetRequiredService<ILogger<BotDb>>()));

builder.Services.AddSingleton<ITelegramBotClient>(new TelegramBotClient(botToken));

// Наш новый обработчик логики (вместо BotPollingService)
builder.Services.AddSingleton<UpdateHandler>();

// Фоновая служба рассылок остается
builder.Services.AddHostedService<VacancyAlertService>();
builder.Services.AddHostedService<AdminStatsService>();



var app = builder.Build();

// Эндпоинт для принятия Webhook от Telegram
app.MapPost("/bot", async ([FromBody] Update update, [FromServices] UpdateHandler handler) =>
{
    await handler.HandleUpdateAsync(update);
    return Results.Ok();
});

// Автоматическая установка Webhook при старте приложения
// Автоматическая установка Webhook с циклом повторений
app.Lifetime.ApplicationStarted.Register(async () =>
{
    // Сюда можно вытащить URL из конфига, если он там есть
    var webhookUrl = "https://olegit.tech/bot";
    bool success = false;
    int retryCount = 0;

    while (!success)
    {
        retryCount++;
        try
        {
            using var scope = app.Services.CreateScope();
            var botClient = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();

            // Пытаемся установить вебхук
            await botClient.SetWebhook(webhookUrl);

            Console.WriteLine($"🚀 Webhook успешно установлен на: {webhookUrl} (Попытка {retryCount})");
            success = true; // Выходим из цикла
        }
        catch (Exception ex)
        {
            Console.WriteLine($"⚠️ Попытка {retryCount}: Telegram пока недоступен. Повтор через 5 секунд... ({ex.Message})");

            // Ждем 5 секунд перед следующей попыткой, чтобы не спамить впустую
            await Task.Delay(5000);
        }
    }
});

app.Run();