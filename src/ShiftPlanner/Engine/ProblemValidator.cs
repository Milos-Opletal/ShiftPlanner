using ShiftPlanner.Models;
using ShiftPlanner.Rules;

namespace ShiftPlanner.Engine;

public class ValidationResult
{
    public bool IsValid => Errors.Count == 0;
    public List<string> Errors { get; } = new();
}

/// <summary>
/// Pre-flight check that detects impossible configurations before starting parallel search.
/// </summary>
public static class ProblemValidator
{
    public static ValidationResult Validate(Generator generator)
    {
        var result = new ValidationResult();

        if (generator.DayCount <= 0)
            result.Errors.Add("Počet dnů musí být větší než 0.");
        if (generator.Doctors.Count == 0)
            result.Errors.Add("Nejsou zadáni žádní lékaři.");
        if (generator.DayRequirements.Count != generator.DayCount)
            result.Errors.Add($"Počet denních požadavků ({generator.DayRequirements.Count}) neodpovídá počtu dnů ({generator.DayCount}).");

        foreach (var doc in generator.Doctors)
        {
            if (doc.Availability.Count < generator.DayCount)
                result.Errors.Add($"Lékař {doc.Name} má dostupnost jen pro {doc.Availability.Count} dnů z {generator.DayCount}.");
        }

        if (!result.IsValid) return result;

        var doctors = generator.Doctors.ToList();
        bool maxOnePerDay = generator.Rules.OfType<MaxOneShiftPerDayRule>().Any(r => r.DoctorId == null);

        for (int d = 0; d < generator.DayCount; d++)
        {
            var req = generator.DayRequirements[d];
            var weekday = (Weekday)(((int)generator.StartWeekday + d) % 7);

            for (int s = 0; s < 2; s++)
            {
                var shiftReq = req[s];
                string shiftName = s == 0 ? "denní" : "noční";
                var available = doctors.Where(doc => doc.IsAvailable(d, s)).ToList();

                if (available.Count < shiftReq.TotalDoctors)
                    result.Errors.Add($"Den {d + 1} ({weekday}, {shiftName}): potřeba {shiftReq.TotalDoctors} lékařů, dostupných jen {available.Count}.");

                foreach (var (cert, minCount) in shiftReq.RequiredCertifications)
                {
                    if (minCount <= 0) continue;
                    int have = available.Count(doc => doc.Certifications.Contains(cert));
                    if (have < minCount)
                        result.Errors.Add($"Den {d + 1} ({weekday}, {shiftName}): potřeba {minCount}× '{cert.Name}', dostupných jen {have}.");
                }
            }

            if (maxOnePerDay)
            {
                int needed = req.DayShift.TotalDoctors + req.NightShift.TotalDoctors;
                int uniqueAvailable = doctors.Count(doc => doc.IsAvailable(d, 0) || doc.IsAvailable(d, 1));
                if (uniqueAvailable < needed)
                    result.Errors.Add($"Den {d + 1} ({weekday}): při max 1 službě denně je potřeba {needed} různých lékařů ({req.DayShift.TotalDoctors} denní + {req.NightShift.TotalDoctors} noční), dostupných jen {uniqueAvailable}.");
            }
        }

        var maxRules = generator.Rules.OfType<MaxShiftsRule>().ToList();
        foreach (var minRule in generator.Rules.OfType<MinShiftsRule>())
        {
            var doc = doctors.FirstOrDefault(d => d.Id == minRule.DoctorId);
            if (doc == null) continue;

            int possible = CountMaxPossibleShifts(doc, minRule, generator.DayCount, maxOnePerDay);
            if (possible < minRule.MinShifts)
                result.Errors.Add($"Lékař {doc.Name}: vyžadováno min. {minRule.MinShifts} služeb, ale dostupnost dovoluje jen {possible}.");

            bool conflictsWithMax = maxRules.Any(max =>
                max.DoctorId == minRule.DoctorId &&
                max.StartDay <= minRule.StartDay &&
                max.EndDay >= minRule.EndDay &&
                max.ShiftFilter == minRule.ShiftFilter &&
                max.MaxShifts < minRule.MinShifts);

            if (conflictsWithMax)
                result.Errors.Add($"Lékař {doc.Name}: rozpor mezi pravidly MinShifts a MaxShifts.");
        }

        return result;
    }

    private static int CountMaxPossibleShifts(Doctor doc, MinShiftsRule rule, int dayCount, bool maxOnePerDay)
    {
        int possible = 0;
        int toDay = Math.Min(rule.EndDay, dayCount - 1);
        for (int d = Math.Max(0, rule.StartDay); d <= toDay; d++)
        {
            bool canDay = doc.IsAvailable(d, 0) && (rule.ShiftFilter == null || rule.ShiftFilter == ShiftType.Day);
            bool canNight = doc.IsAvailable(d, 1) && (rule.ShiftFilter == null || rule.ShiftFilter == ShiftType.Night);

            if (maxOnePerDay)
                possible += (canDay || canNight) ? 1 : 0;
            else
                possible += (canDay ? 1 : 0) + (canNight ? 1 : 0);
        }
        return possible;
    }
}
