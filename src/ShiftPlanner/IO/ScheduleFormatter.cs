using System.Text;
using ShiftPlanner.Models;

namespace ShiftPlanner.IO;

/// <summary>
/// Formats schedules into human-readable tables for doctors and CSV files for spreadsheets.
/// </summary>
public static class ScheduleFormatter
{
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

    public static string FormatTable(Schedule schedule, IReadOnlyCollection<Doctor> allDoctors)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Rozpis služeb ({schedule.DayCount} dnů, skóre kvality: {schedule.Score:F2}):");
        sb.AppendLine(new string('-', 76));
        sb.AppendLine($"{"Den",-14} | {"Denní služba",-28} | {"Noční služba",-28}");
        sb.AppendLine(new string('-', 76));

        for (int d = 0; d < schedule.DayCount; d++)
        {
            string dayLabel = $"{d + 1,2}. {CzechWeekdays[schedule.GetWeekday(d)]}";
            string dayTeam = string.Join(", ", schedule.GetAssigned(d, 0).Select(doc => doc.Name));
            string nightTeam = string.Join(", ", schedule.GetAssigned(d, 1).Select(doc => doc.Name));
            sb.AppendLine($"{dayLabel,-14} | {dayTeam,-28} | {nightTeam,-28}");
        }

        sb.AppendLine(new string('-', 76));
        sb.AppendLine("Souhrn služeb podle lékařů:");

        foreach (var doc in allDoctors.OrderBy(d => d.Id))
        {
            int dayShifts = schedule.CountDoctorShifts(doc.Id, 0, schedule.DayCount - 1, ShiftType.Day);
            int nightShifts = schedule.CountDoctorShifts(doc.Id, 0, schedule.DayCount - 1, ShiftType.Night);
            sb.AppendLine($"  - {doc.Name,-14}: celkem {dayShifts + nightShifts,2} (denní: {dayShifts,2}, noční: {nightShifts,2})");
        }

        return sb.ToString();
    }

    public static void ExportCsv(Schedule schedule, string filePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Den;DenVTydnu;DenniSluzba;NocniSluzba");

        for (int d = 0; d < schedule.DayCount; d++)
        {
            string dayTeam = string.Join(", ", schedule.GetAssigned(d, 0).Select(doc => doc.Name));
            string nightTeam = string.Join(", ", schedule.GetAssigned(d, 1).Select(doc => doc.Name));
            sb.AppendLine($"{d + 1};{CzechWeekdays[schedule.GetWeekday(d)]};{dayTeam};{nightTeam}");
        }

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
    }
}
