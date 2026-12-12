using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResultWrapper.Library;
using Serilog;

namespace WebApi.Controllers;

/// <summary>
/// Receives leads (name, phone, age, problem) and forwards them to a Telegram chat.
/// Nothing is stored on the backend — the controller is a pure pass-through to the
/// Telegram bot, same as <see cref="LeadController"/>. Everything (DTO + bot logic)
/// is intentionally kept inside this single file.
/// </summary>
[ApiController]
[Route("leads/consultation")]
[AllowAnonymous]
public class ConsultationLeadController(IHttpClientFactory httpClientFactory) : ControllerBase
{
    // @afialife_bot — posts incoming leads into the "Lead PrastaMix" group.
    private const string BotToken = "9030990630:AAEUlq4lpWW_NczhcK8OzDZDfdO0iK3S6N8";
    private const string ChatId = "-5313334356";

    private const int MaxAttempts = 3;

    // Starts as ChatId; switches automatically if Telegram reports a supergroup migration.
    private static string _chatId = ChatId;

    [HttpPost]
    public async Task<Wrapper> Create([FromBody] ConsultationLeadDto dto)
    {
        var text = BuildMessage(dto);

        // Not tied to HttpContext.RequestAborted: if the visitor closes the page right
        // after submitting, the lead must still reach Telegram.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await SendToTelegramAsync(text, cts.Token);

        return (true, 200);
    }

    private static string BuildMessage(ConsultationLeadDto dto)
    {
        var sb = new StringBuilder();
        sb.AppendLine("🟢 <b>Yangi lead</b>");
        sb.AppendLine();
        sb.AppendLine($"👤 <b>Ism:</b> {Escape(dto.Name)}");
        sb.AppendLine($"📞 <b>Telefon:</b> {Escape(dto.Phone)}");
        sb.AppendLine($"🎂 <b>Yoshi:</b> {dto.Age}");
        sb.AppendLine();
        sb.AppendLine("📝 <b>Muammosi:</b>");
        sb.AppendLine(Escape(dto.Problem));
        sb.AppendLine();
        sb.AppendLine($"🕒 {DateTime.UtcNow.AddHours(5):dd.MM.yyyy HH:mm}");

        return sb.ToString();
    }

    /// <summary>
    /// Sends the message, retrying on Telegram rate limits (429), Telegram-side
    /// errors (5xx) and network failures/timeouts. 4xx errors (wrong token,
    /// wrong chat id) are not retried — they need a config fix.
    /// </summary>
    private async Task SendToTelegramAsync(string text, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);

        for (var attempt = 1; ; attempt++)
        {
            TimeSpan delay;

            try
            {
                var payload = new
                {
                    chat_id = _chatId,
                    text,
                    parse_mode = "HTML",
                    disable_web_page_preview = true
                };

                using var response = await client.PostAsJsonAsync(
                    $"https://api.telegram.org/bot{BotToken}/sendMessage", payload, cancellationToken);

                if (response.IsSuccessStatusCode)
                    return;

                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var status = (int)response.StatusCode;

                // Group was upgraded to a supergroup: Telegram gives the new chat id.
                // Switch to it right away so leads keep flowing; the constant should
                // still be updated to survive a restart.
                if (status == 400 && TryGetMigratedChatId(body) is { } newChatId && newChatId != _chatId)
                {
                    Log.Warning("Consultation lead: chat {Old} migrated to {New} — update ChatId in {Controller}",
                        _chatId, newChatId, nameof(ConsultationLeadController));
                    _chatId = newChatId;
                    attempt--; // the migration hop doesn't count as a failed attempt
                    continue;
                }

                var retryable = status == 429 || status >= 500;

                Log.Error("Consultation lead: Telegram sendMessage failed ({Status}), attempt {Attempt}: {Body}",
                    status, attempt, body);

                if (!retryable || attempt >= MaxAttempts)
                    // StatusCode is set so the catch below doesn't treat this as a network error.
                    throw new HttpRequestException(
                        $"Telegram sendMessage failed: {response.StatusCode}", null, response.StatusCode);

                delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(attempt);
            }
            catch (Exception ex) when (ex is HttpRequestException { StatusCode: null } or TaskCanceledException
                                       && !cancellationToken.IsCancellationRequested
                                       && attempt < MaxAttempts)
            {
                // Network error or per-request timeout — try again.
                Log.Warning(ex, "Consultation lead: Telegram request error, attempt {Attempt}", attempt);
                delay = TimeSpan.FromSeconds(attempt);
            }

            // Never wait so long that the whole request times out.
            if (delay > TimeSpan.FromSeconds(5))
                delay = TimeSpan.FromSeconds(5);

            await Task.Delay(delay, cancellationToken);
        }
    }

    // Reads parameters.migrate_to_chat_id from a Telegram error response, if present.
    private static string? TryGetMigratedChatId(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("parameters", out var p)
                   && p.TryGetProperty("migrate_to_chat_id", out var id)
                ? id.GetRawText()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Telegram HTML parse_mode requires these characters to be escaped.
    private static string Escape(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    public class ConsultationLeadDto
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [Required]
        [MaxLength(50)]
        public string Phone { get; set; } = null!;

        [Range(1, 120)]
        public int Age { get; set; }

        // Telegram message limit is 4096 chars — keep the problem text well below it.
        [Required]
        [MaxLength(3000)]
        public string Problem { get; set; } = null!;
    }
}
