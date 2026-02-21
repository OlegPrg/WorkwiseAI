using Microsoft.AspNetCore.Mvc;
using Telegram.Bot;
using Telegram.Bot.Types;
using WorkWiseAI.Data;
using WorkWiseAI.Services;

var builder = WebApplication.CreateBuilder(args);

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

var app = builder.Build();

// Эндпоинт для принятия Webhook от Telegram
app.MapPost("/bot", async ([FromBody] Update update, [FromServices] UpdateHandler handler) =>
{
    await handler.HandleUpdateAsync(update);
    return Results.Ok();
});

// Автоматическая установка Webhook при старте приложения
app.Lifetime.ApplicationStarted.Register(async () =>
{
    try
    {
        using var scope = app.Services.CreateScope();
        var botClient = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();
        await botClient.SetWebhook(webhookUrl);
        Console.WriteLine($"🚀 Webhook установлен на: {webhookUrl}");
    }
    catch (Exception ex)
    {
        // Теперь если Telegram не ответит, бот не упадет, а просто напишет ошибку в лог
        Console.WriteLine($"⚠️ Не удалось установить Webhook: {ex.Message}");
    }
});

app.Run();