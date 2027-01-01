using ShiftPlanner.Models;

namespace ShiftPlanner.Rules;

/// <summary>
/// Base class for all scheduling rules.
/// CheckPartial runs during backtracking right after assigning (day, shift) to prune invalid branches early.
/// </summary>
public abstract class Rule
{
    public abstract bool CheckPartial(Schedule schedule, int day, int shift);
    public virtual bool CheckComplete(Schedule schedule) => true;
}

/// <summary>
/// Doctor cannot work both day and night on the same day. (DoctorId == null means all doctors.)
/// </summary>
public class MaxOneShiftPerDayRule(int? doctorId = null) : Rule
{
    public int? DoctorId { get; } = doctorId;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (shift != 1) return true;

        foreach (var doc in schedule.GetAssigned(day, 1))
        {
            if (DoctorId.HasValue && doc.Id != DoctorId.Value) continue;
            if (schedule.IsDoctorOnShift(doc.Id, day, 0)) return false;
        }
        return true;
    }
}

/// <summary>
/// Doctor cannot work a day shift right after a night shift on the previous day.
/// </summary>
public class NoDayAfterNightRule(int? doctorId = null) : Rule
{
    public int? DoctorId { get; } = doctorId;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (shift != 0 || day == 0) return true;

        foreach (var doc in schedule.GetAssigned(day, 0))
        {
            if (DoctorId.HasValue && doc.Id != DoctorId.Value) continue;
            if (schedule.IsDoctorOnShift(doc.Id, day - 1, 1)) return false;
        }
        return true;
    }
}

/// <summary>
/// Doctor cannot work two night shifts on consecutive days.
/// </summary>
public class NoConsecutiveNightsRule(int? doctorId = null) : Rule
{
    public int? DoctorId { get; } = doctorId;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (shift != 1 || day == 0) return true;

        foreach (var doc in schedule.GetAssigned(day, 1))
        {
            if (DoctorId.HasValue && doc.Id != DoctorId.Value) continue;
            if (schedule.IsDoctorOnShift(doc.Id, day - 1, 1)) return false;
        }
        return true;
    }
}

/// <summary>
/// Doctor cannot work more than MaxDays consecutive calendar days.
/// </summary>
public class MaxConsecutiveWorkDaysRule(int maxDays, int? doctorId = null) : Rule
{
    public int MaxDays { get; } = maxDays;
    public int? DoctorId { get; } = doctorId;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        foreach (var doc in schedule.GetAssigned(day, shift))
        {
            if (DoctorId.HasValue && doc.Id != DoctorId.Value) continue;

            int streak = 1;
            for (int d = day - 1; d >= 0 && schedule.IsDoctorWorkingDay(doc.Id, d); d--)
            {
                streak++;
                if (streak > MaxDays) return false;
            }
        }
        return true;
    }
}

/// <summary>
/// Specific doctor may work at most MaxShifts shifts within [StartDay..EndDay].
/// </summary>
public class MaxShiftsRule(int doctorId, int maxShifts, int startDay, int endDay, ShiftType? shiftFilter = null) : Rule
{
    public int DoctorId { get; } = doctorId;
    public int MaxShifts { get; } = maxShifts;
    public int StartDay { get; } = startDay;
    public int EndDay { get; } = endDay;
    public ShiftType? ShiftFilter { get; } = shiftFilter;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (day < StartDay || day > EndDay) return true;
        if (ShiftFilter.HasValue && (int)ShiftFilter.Value != shift) return true;
        if (!schedule.IsDoctorOnShift(DoctorId, day, shift)) return true;

        return schedule.CountDoctorShiftsUpTo(DoctorId, StartDay, EndDay, day, shift, ShiftFilter) <= MaxShifts;
    }

    public override bool CheckComplete(Schedule schedule) =>
        schedule.CountDoctorShifts(DoctorId, StartDay, EndDay, ShiftFilter) <= MaxShifts;
}

/// <summary>
/// Specific doctor must work at least MinShifts shifts within [StartDay..EndDay].
/// </summary>
public class MinShiftsRule(int doctorId, int minShifts, int startDay, int endDay, ShiftType? shiftFilter = null) : Rule
{
    public int DoctorId { get; } = doctorId;
    public int MinShifts { get; } = minShifts;
    public int StartDay { get; } = startDay;
    public int EndDay { get; } = endDay;
    public ShiftType? ShiftFilter { get; } = shiftFilter;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (day < StartDay) return true;

        int end = Math.Min(EndDay, schedule.DayCount - 1);
        int count = schedule.CountDoctorShiftsUpTo(DoctorId, StartDay, end, day, shift, ShiftFilter);
        int remainingDays = Math.Max(0, end - day);
        int remainingShifts = remainingDays * (ShiftFilter.HasValue ? 1 : 2) + (day <= end && shift == 0 ? 1 : 0);

        return count + remainingShifts >= MinShifts;
    }

    public override bool CheckComplete(Schedule schedule) =>
        schedule.CountDoctorShifts(DoctorId, StartDay, EndDay, ShiftFilter) >= MinShifts;
}

/// <summary>
/// Whenever DoctorId is on a shift, at least one doctor from AllowedPartnerIds must be on the same shift.
/// </summary>
public class MustWorkWithAnyRule(int doctorId, IEnumerable<int> allowedPartnerIds) : Rule
{
    public int DoctorId { get; } = doctorId;
    public HashSet<int> AllowedPartnerIds { get; } = new(allowedPartnerIds);

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (!schedule.IsDoctorOnShift(DoctorId, day, shift)) return true;

        foreach (var doc in schedule.GetAssigned(day, shift))
        {
            if (AllowedPartnerIds.Contains(doc.Id)) return true;
        }
        return false;
    }
}

/// <summary>
/// DoctorIdA and DoctorIdB cannot be assigned to the same shift (optionally only on ActiveDays).
/// </summary>
public class CannotWorkTogetherRule(int doctorIdA, int doctorIdB, IEnumerable<int>? activeDays = null) : Rule
{
    public int DoctorIdA { get; } = doctorIdA;
    public int DoctorIdB { get; } = doctorIdB;
    public HashSet<int>? ActiveDays { get; } = activeDays != null ? new(activeDays) : null;

    public override bool CheckPartial(Schedule schedule, int day, int shift)
    {
        if (ActiveDays != null && !ActiveDays.Contains(day)) return true;

        return !(schedule.IsDoctorOnShift(DoctorIdA, day, shift) &&
                 schedule.IsDoctorOnShift(DoctorIdB, day, shift));
    }
}
