using System.Text;
using System.Text.Json;

namespace WinGate.Web.Services;

/// <summary>
/// Sends alert notifications to Feishu (Lark) via webhook.
/// Configure the webhook URL in appsettings.json under "Feishu:WebhookUrl".
/// </summary>
public class FeishuNotificationService
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<FeishuNotificationService> _logger;

    public FeishuNotificationService(
        HttpClient http,
        IConfiguration config,
        ILogger<FeishuNotificationService> logger)
    {
        _http = http;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Send a rich-text card notification to the configured Feishu webhook.
    /// </summary>
    public async Task SendAlertAsync(string title, string content, AlertLevel level = AlertLevel.Warning)
    {
        var webhookUrl = _config["Feishu:WebhookUrl"];
        if (string.IsNullOrEmpty(webhookUrl))
        {
            _logger.LogDebug("Feishu webhook not configured — skipping notification: {Title}", title);
            return;
        }

        var color = level switch
        {
            AlertLevel.Info => "blue",
            AlertLevel.Warning => "yellow",
            AlertLevel.Critical => "red",
            _ => "grey"
        };

        var payload = new
        {
            msg_type = "interactive",
            card = new
            {
                header = new
                {
                    title = new { tag = "plain_text", content = $"🚨 WinGate — {title}" },
                    template = color
                },
                elements = new object[]
                {
                    new
                    {
                        tag = "markdown",
                        content = $"**时间：** {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n\n{content}"
                    },
                    new
                    {
                        tag = "hr"
                    },
                    new
                    {
                        tag = "note",
                        elements = new[]
                        {
                            new { tag = "plain_text", content = $"WinGate Alert • {level}" }
                        }
                    }
                }
            }
        };

        try
        {
            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
            });

            var response = await _http.PostAsync(webhookUrl,
                new StringContent(json, Encoding.UTF8, "application/json"));

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Feishu webhook returned {StatusCode}: {Body}",
                    (int)response.StatusCode, await response.Content.ReadAsStringAsync());
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send Feishu notification");
        }
    }
}

public enum AlertLevel
{
    Info,
    Warning,
    Critical
}
