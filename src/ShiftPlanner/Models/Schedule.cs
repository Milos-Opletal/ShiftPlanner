namespace ShiftPlanner.Models;

public class Schedule
{
    public int DayCount { get; }
    public Weekday StartWeekday { get; }
    public List<Doctor>[][] Assignments { get; } // [day][0 = Day, 1 = Night]
    public double Score { get; set; }

    public Schedule(int dayCount, Weekday startWeekday = Weekday.Monday)
    {
        DayCount = dayCount;
        StartWeekday = startWeekday;
        Assignments = new List<Doctor>[dayCount][];
        for (int d = 0; d < dayCount; d++)
            Assignments[d] = [new List<Doctor>(), new List<Doctor>()];
    }

    public Weekday GetWeekday(int day) => (Weekday)(((int)StartWeekday + day) % 7);

    public List<Doctor> GetAssigned(int day, int shift) => Assignments[day][shift];

    public void SetAssigned(int day, int shift, List<Doctor> doctors) => Assignments[day][shift] = doctors;

    public bool IsDoctorOnShift(int doctorId, int day, int shift)
    {
        foreach (var doc in Assignments[day][shift])
        {
            if (doc.Id == doctorId)
                return true;
        }
        return false;
    }

    public bool IsDoctorWorkingDay(int doctorId, int day) =>
        IsDoctorOnShift(doctorId, day, 0) || IsDoctorOnShift(doctorId, day, 1);

    public int CountDoctorShifts(int doctorId, int startDay, int endDay, ShiftType? shiftFilter = null) =>
        CountDoctorShiftsUpTo(doctorId, startDay, endDay, DayCount - 1, 1, shiftFilter);

    /// <summary>
    /// Counts how many shifts a doctor has in [startDay..endDay], stopping at (upToDay, upToShift).
    /// </summary>
    public int CountDoctorShiftsUpTo(
        int doctorId, int startDay, int endDay, int upToDay, int upToShift, ShiftType? shiftFilter = null)
    {
        int count = 0;
        int from = Math.Max(0, startDay);
        int to = Math.Min(Math.Min(DayCount - 1, endDay), upToDay);

        for (int d = from; d <= to; d++)
        {
            bool includeDay = shiftFilter == null || shiftFilter == ShiftType.Day;
            bool includeNight = (d < upToDay || upToShift == 1) && (shiftFilter == null || shiftFilter == ShiftType.Night);

            if (includeDay && IsDoctorOnShift(doctorId, d, 0)) count++;
            if (includeNight && IsDoctorOnShift(doctorId, d, 1)) count++;
        }
        return count;
    }

    public Schedule Clone()
    {
        var copy = new Schedule(DayCount, StartWeekday) { Score = Score };
        for (int d = 0; d < DayCount; d++)
        {
            copy.Assignments[d][0] = new List<Doctor>(Assignments[d][0]);
            copy.Assignments[d][1] = new List<Doctor>(Assignments[d][1]);
        }
        return copy;
    }

    /// <summary>
    /// Scores the schedule: +1 for each satisfied preference, minus penalty for uneven workload.
    /// </summary>
    public double CalculateScore(IReadOnlyCollection<Doctor> allDoctors)
    {
        double preferenceScore = 0;
        var counts = allDoctors.ToDictionary(d => d.Id, _ => 0);

        for (int d = 0; d < DayCount; d++)
        {
            for (int s = 0; s < 2; s++)
            {
                foreach (var doc in Assignments[d][s])
                {
                    counts[doc.Id]++;
                    if (doc.IsPreferred(d, s))
                        preferenceScore += 1.0;
                }
            }
        }

        double avg = counts.Count > 0 ? counts.Values.Average() : 0;
        double stdDev = counts.Count > 0 ? Math.Sqrt(counts.Values.Average(c => (c - avg) * (c - avg))) : 0;

        Score = preferenceScore - 0.5 * stdDev;
        return Score;
    }
}
