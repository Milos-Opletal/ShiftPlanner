using System.Text;
using System.Text.Json;
using ShiftPlanner.Models;

namespace ShiftPlanner.IO;

public record EmailSendSummary(int SentCount, int SkippedWithoutEmail, List<string> Errors);

/// <summary>
/// Sends each doctor their personal shift list via Brevo HTTP API.
/// </summary>
public static class EmailSender
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static readonly Dictionary<Weekday, string> CzechWeekdays = new()
    {
        [Weekday.Monday] = "Pondělí",
        [Weekday.Tuesday] = "Úterý",
        [Weekday.Wednesday] = "Středa",
        [Weekday.Thursday] = "Čtvrtek",
        [Weekday.Friday] = "Pátek",
        [Weekday.Saturday] = "Sobota",
        [Weekday.Sunday] = "Neděle"
    };

    public static async Task<EmailSendSummary> SendSchedulesAsync(
        Schedule schedule,
        IReadOnlyCollection<Doctor> doctors,
        AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.EmailApiKey))
            throw new InvalidOperationException("Není vyplněn Brevo API klíč (viz záložka Nastavení & Spuštění).");
        if (string.IsNullOrWhiteSpace(settings.SenderEmail))
            throw new InvalidOperationException("Není vyplněn e-mail odesílatele (viz záložka Nastavení & Spuštění).");

        int sent = 0;
        int skipped = 0;
        var errors = new List<string>();

        foreach (var doc in doctors.OrderBy(d => d.Id))
        {
            if (string.IsNullOrWhiteSpace(doc.Email))
            {
                skipped++;
                continue;
            }

            string subject = "Rozpis služeb";
            string body = BuildDoctorEmailBody(schedule, doc);

            try
            {
                await SendBrevoEmailAsync(settings, doc.Email.Trim(), subject, body);
                sent++;
            }
            catch (Exception ex)
            {
                errors.Add($"{doc.Name} ({doc.Email}): {ex.Message}");
            }
        }

        return new EmailSendSummary(sent, skipped, errors);
    }

    public static string BuildDoctorEmailBody(Schedule schedule, Doctor doctor)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Dobrý den, {doctor.Name},");
        sb.AppendLine();
        sb.AppendLine("zasíláme Váš rozpis služeb:");
        sb.AppendLine();

        int total = 0;
        for (int d = 0; d < schedule.DayCount; d++)
        {
            for (int s = 0; s < 2; s++)
            {
                if (!schedule.IsDoctorOnShift(doctor.Id, d, s)) continue;

                total++;
                string shiftName = s == 0 ? "Denní služba" : "Noční služba";
                var colleagues = schedule.GetAssigned(d, s)
                    .Where(other => other.Id != doctor.Id)
                    .Select(other => other.Name)
                    .ToList();

                string withWhom = colleagues.Count > 0 ? $" (společně s: {string.Join(", ", colleagues)})" : "";
                sb.AppendLine($"  - {d + 1}. den ({CzechWeekdays[schedule.GetWeekday(d)]}) – {shiftName}{withWhom}");
            }
        }

        if (total == 0)
            sb.AppendLine("  V tomto období nemáte naplánovanou žádnou službu.");

        sb.AppendLine();
        sb.AppendLine($"Celkem služeb: {total}");
        return sb.ToString();
    }

    private static async Task SendBrevoEmailAsync(AppSettings settings, string toEmail, string subject, string body)
    {
        var payload = new
        {
            sender = new { email = settings.SenderEmail.Trim() },
            to = new[] { new { email = toEmail } },
            subject,
            textContent = body
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", settings.EmailApiKey.Trim());

        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            string details = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}: {details}");
        }
    }
}
