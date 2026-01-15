using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using System.Text.RegularExpressions;

namespace BotBackend;

public record WebBookingRequest(string Text);
public record MasterResponse(int Id, string Name, string Specialization, string Status);

public class Program
{
    private static readonly string BotToken = "1111111111";
    private static readonly HashSet<long> AdminIds = new() { 1111111111 };
    private static readonly long AdminChatId = 1111111111;

    public static async Task Main(string[] args)
    {
        using (var db = new AppDbContext())
        {
            await db.Database.EnsureCreatedAsync();
        }

        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                policy.AllowAnyOrigin()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .SetIsOriginAllowed(origin => true);
            });
        });

        var app = builder.Build();
        app.UseCors();
        
        app.MapGet("/api/masters", async () =>
        {
            await using var db = new AppDbContext();
            var mastersData = await db.Masters
                .Where(m => m.IsAvailable)
                .ToListAsync();

            var response = mastersData.Select(m => new MasterResponse(
                m.Id,
                m.Name,
                m.Specialization,
                m.Status
            )).ToList();

            return Results.Ok(response);
        });
        
        app.MapPost("/api/web-booking", async (WebBookingRequest request) =>
        {
            try
            {
                await SaveBookingAsync(null, request.Text, CancellationToken.None);
                return Results.Ok(new { message = "Заявка получена!" });
            }
            catch (BookingException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (Exception)
            {
                return Results.BadRequest(new { error = "Произошла системная ошибка." });
            }
        });

        _ = app.RunAsync("http://0.0.0.0:5000");
        var botClient = new TelegramBotClient(BotToken);
        var me = await botClient.GetMe();
        Console.WriteLine($"🚀 Бот @{me.Username} запущен!");

        var receiverOptions = new ReceiverOptions { AllowedUpdates = Array.Empty<UpdateType>() };
        botClient.StartReceiving(HandleUpdateAsync, HandlePollingErrorAsync, receiverOptions);

        await Task.Delay(-1);
    }

    public static async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken ct)
    {
        long chatId = 0;

        if (update.CallbackQuery is { } callbackQuery)
        {
            await botClient.AnswerCallbackQuery(callbackQuery.Id, cancellationToken: ct);
            chatId = callbackQuery.Message?.Chat.Id ?? 0;
            long userId = callbackQuery.From.Id;
            string data = callbackQuery.Data ?? "";

            if (data.StartsWith("service_"))
            {
                string service = data.Replace("service_", "").Replace("_", " ");
                await botClient.SendMessage(chatId,
                    $"Отлично! Запись на **{service}**.\n\n" +
                    "Напиши заявку в формате:\n" +
                    "Имя, телефон, желаемое время, мастер (опционально)\n\n" +
                    "Например: Анна, +79123456789, завтра в 15:00",
                    parseMode: ParseMode.Markdown,
                    cancellationToken: ct);
                return;
            }

            if (!AdminIds.Contains(userId))
            {
                await botClient.SendMessage(chatId, "У вас нет доступа к этой функции 😏", cancellationToken: ct);
                return;
            }

            switch (data)
            {
                case "admin_stats":
                    await botClient.SendMessage(chatId, await GetStatsTextAsync(), cancellationToken: ct);
                    break;
                case "admin_view":
                    await botClient.SendMessage(chatId, await GetRecentBookingsTextAsync(), cancellationToken: ct);
                    break;
                case "admin_close":
                    try
                    {
                        await botClient.DeleteMessage(chatId, callbackQuery.Message!.MessageId, cancellationToken: ct);
                    }
                    catch { }
                    break;
            }

            return;
        }

        if (update.Message is not { } message || string.IsNullOrEmpty(message.Text))
            return;

        chatId = message.Chat.Id;
        var text = message.Text.Trim();
        var user = message.From;

        if (AdminIds.Contains(user?.Id ?? 0) && (text.Equals("/admin", StringComparison.OrdinalIgnoreCase) ||
                                                 text.Equals("/panel", StringComparison.OrdinalIgnoreCase)))
        {
            var adminKeyboard = new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("📊 Статистика", "admin_stats") },
                new[] { InlineKeyboardButton.WithCallbackData("🔍 Заявки", "admin_view") },
                new[] { InlineKeyboardButton.WithCallbackData("❌ Закрыть", "admin_close") }
            });
            await botClient.SendMessage(chatId, "🔐 Админ-панель салона YOU X", replyMarkup: adminKeyboard,
                cancellationToken: ct);
            return;
        }

        if (text.Equals("/start", StringComparison.OrdinalIgnoreCase))
        {
            var serviceKeyboard = new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("💅 Маникюр классический", "service_маникюр классический") },
                new[] { InlineKeyboardButton.WithCallbackData("💅 Маникюр + гель-лак", "service_маникюр гель-лак") },
                new[] { InlineKeyboardButton.WithCallbackData("🦶 Педикюр", "service_педикюр") },
                new[] { InlineKeyboardButton.WithCallbackData("✂️ Стрижка короткая", "service_стрижка короткая") },
                new[] { InlineKeyboardButton.WithCallbackData("🎨 Окрашивание", "service_окрашивание") },
            });

            await botClient.SendMessage(chatId,
                "👋 Добро пожаловать в YOU X!\nВыбери услугу или напиши заявку текстом.", replyMarkup: serviceKeyboard,
                cancellationToken: ct);
            return;
        }

        try
        {
            await SaveBookingAsync(user, text, ct);
            
            string bookingInfo = $"📩 <b>Новая заявка!</b>\n👤 {user?.FirstName} (@{user?.Username})\n📝 {text}";
            await botClient.SendMessage(AdminChatId, bookingInfo, ParseMode.Html, cancellationToken: ct);

            await botClient.SendMessage(chatId, "✅ Заявка принята! Мы скоро свяжемся с вами.", cancellationToken: ct);
        }
        catch (BookingException ex)
        {
            await botClient.SendMessage(chatId, $"⚠️ {ex.Message}", cancellationToken: ct);
        }
        catch (Exception ex)
        {
            await botClient.SendMessage(chatId, "❌ Ошибка. Попробуйте позже.", cancellationToken: ct);
        }
    }

    private static void ParseBookingText(string text, Booking booking)
    {
        var lowerText = text.ToLowerInvariant();

        var phoneMatch = Regex.Match(text,
            @"[\+]?[7-8][\s\-]?\(?[0-9]{3}\)?[\s\-]?[0-9]{3}[\s\-]?[0-9]{2}[\s\-]?[0-9]{2}");
        if (phoneMatch.Success) booking.Phone = phoneMatch.Value;
        
        if (lowerText.Contains("маникюр")) booking.Service = "маникюр";
        else if (lowerText.Contains("стрижка")) booking.Service = "стрижка";
        else if (lowerText.Contains("окрашивание")) booking.Service = "окрашивание";
        
        using (var db = new AppDbContext())
        {
            var dbMasters = db.Masters.ToList();
            foreach (var m in dbMasters)
            {
                if (lowerText.Contains(m.Name.ToLower()))
                {
                    booking.Master = m.Name;
                    break;
                }
            }
        }

        booking.TimeSlot = ParseTime(lowerText);
    }

    public static DateTime? ParseTime(string timeStr)
    {
        string clean = Regex.Replace(timeStr, @"(\d{7,})", "");
        DateTime baseDate = DateTime.Today;
        if (clean.Contains("послезавтра")) baseDate = baseDate.AddDays(2);
        else if (clean.Contains("завтра")) baseDate = baseDate.AddDays(1);

        var timeMatch = Regex.Match(clean, @"(\d{1,2}):(\d{2})");
        if (!timeMatch.Success) timeMatch = Regex.Match(clean, @"\b(\d{1,2})\b");

        if (timeMatch.Success)
        {
            int h = int.Parse(timeMatch.Groups[1].Value);
            if (h < 12 && Regex.IsMatch(clean, @"(дня|вечера|после обеда)")) h += 12;
            return baseDate.AddHours(h);
        }

        return null;
    }

    private static async Task SaveBookingAsync(User? user, string text, CancellationToken ct)
    {
        await using var db = new AppDbContext();
        
        var booking = new Booking
        {
            UserId = user?.Id ?? 0,
            Username = user != null ? user.Username : "Website_User",
            Firstname = user?.FirstName ?? "Клиент с сайта",
            Text = text,
            Status = "new",
            CreateTime = DateTime.Now
        };

        var lowerText = text.ToLowerInvariant();
        
        var siteTimeMatch = Regex.Match(text, @"(\d{4}-\d{2}-\d{2})[T\s](\d{2}:\d{2})");
        if (siteTimeMatch.Success)
        {
            string fullDtString = $"{siteTimeMatch.Groups[1].Value}T{siteTimeMatch.Groups[2].Value}";
            if (DateTime.TryParse(fullDtString, out DateTime dt))
            {
                booking.TimeSlot = dt;
            }
            
            var phoneMatch = Regex.Match(text,
                @"[\+]?[7-8][\s\-]?\(?[0-9]{3}\)?[\s\-]?[0-9]{3}[\s\-]?[0-9]{2}[\s\-]?[0-9]{2}");
            if (phoneMatch.Success) booking.Phone = phoneMatch.Value;
            
            var dbMasters = await db.Masters.ToListAsync(ct);
            foreach (var m in dbMasters)
            {
                if (lowerText.Contains(m.Name.ToLower()))
                {
                    booking.Master = m.Name;
                    break;
                }
            }
            
            if (lowerText.Contains("маникюр")) booking.Service = "маникюр";
            else if (lowerText.Contains("стрижка")) booking.Service = "стрижка";
            else if (lowerText.Contains("окрашивание")) booking.Service = "окрашивание";
        }
        else
        {
            ParseBookingText(text, booking);
        }
        
        string humanTime = "не указано";

        if (booking.TimeSlot.HasValue)
        {
            var selectedTime = booking.TimeSlot.Value;
            humanTime = selectedTime.ToString("dd MMMM в HH:mm", new System.Globalization.CultureInfo("ru-RU"));

            var now = DateTime.Now;
            
            if (selectedTime < now.AddMinutes(-5))
                throw new BookingException($"Ошибка: {selectedTime:dd.MM HH:mm} уже в прошлом! Сейчас {now:dd.MM HH:mm}");
            
            if (selectedTime.Hour < 9 || selectedTime.Hour >= 21)
                throw new BookingException("Салон работает с 09:00 до 21:00.");
            
            if (!string.IsNullOrEmpty(booking.Master))
            {
                bool isBusy = await db.Bookings.AnyAsync(b =>
                    b.Master == booking.Master &&
                    b.TimeSlot == selectedTime &&
                    b.Status != "cancelled", ct);

                if (isBusy) throw new BookingException($"Мастер {booking.Master} на это время уже занят!");
            }
        }
        
        if (!string.IsNullOrEmpty(booking.Master))
        {
            var masterFromDb = await db.Masters.FirstOrDefaultAsync(m => m.Name.ToLower() == booking.Master.ToLower(), ct);
            if (masterFromDb != null && !masterFromDb.IsAvailable)
                booking.Master += " (⚠️ НЕДОСТУПЕН!)";
        }
        
        db.Bookings.Add(booking);
        await db.SaveChangesAsync(ct);
        
        var botClient = new TelegramBotClient(BotToken);
        string source = user != null ? "🤖 ТЕЛЕГРАМ" : "🌐 САЙТ";
        
        string notifyText = $"<b>{source} — НОВАЯ ЗАЯВКА</b>\n" +
                            $"────────────────────\n" +
                            $"👤 <b>Имя:</b> {booking.Firstname}\n" +
                            $"📞 <b>Тел:</b> {booking.Phone ?? "не указан"}\n" +
                            $"💅 <b>Услуга:</b> {booking.Service ?? "уточнить"}\n" +
                            $"✂️ <b>Мастер:</b> {booking.Master ?? "любой"}\n" +
                            $"⏰ <b>Время:</b> {humanTime}\n" +
                            $"────────────────────\n" +
                            $"📝 <i>{text}</i>";

        await botClient.SendMessage(AdminChatId, notifyText, ParseMode.Html, cancellationToken: ct);
    }

    private static async Task<string> GetRecentBookingsTextAsync()
    {
        await using var db = new AppDbContext();
        var recent = await db.Bookings.OrderByDescending(b => b.CreateTime).Take(10).ToListAsync();
        return recent.Any() ? "📋 Заявки:\n" + string.Join("\n", recent.Select(b => $"{b.Firstname}: {b.Service}")) : "Пусто";
    }

    private static async Task<string> GetStatsTextAsync()
    {
        await using var db = new AppDbContext();
        var count = await db.Bookings.CountAsync();
        return $"📊 Всего заявок: {count}";
    }

    private static Task HandlePollingErrorAsync(ITelegramBotClient botClient, Exception ex, CancellationToken ct)
    {
        Console.WriteLine($"Ошибка: {ex.Message}");
        return Task.CompletedTask;
    }
}

public class BookingException : Exception 
{ 
    public BookingException(string m) : base(m) { } 
}