namespace ShiftPlanner.Models;

public class ShiftRequirement
{
    public int TotalDoctors { get; set; }
    public Dictionary<Certification, int> RequiredCertifications { get; set; }

    public ShiftRequirement(int totalDoctors, Dictionary<Certification, int>? requiredCertifications = null)
    {
        TotalDoctors = totalDoctors;
        RequiredCertifications = requiredCertifications ?? new Dictionary<Certification, int>();
    }

    public bool IsSatisfiedBy(IReadOnlyList<Doctor> assignedDoctors)
    {
        if (assignedDoctors.Count != TotalDoctors)
            return false;

        foreach (var (cert, minCount) in RequiredCertifications)
        {
            if (minCount <= 0) continue;

            int count = 0;
            foreach (var doc in assignedDoctors)
            {
                if (doc.Certifications.Contains(cert))
                    count++;
            }

            if (count < minCount)
                return false;
        }

        return true;
    }
}

public class DayRequirement
{
    public ShiftRequirement DayShift { get; set; }
    public ShiftRequirement NightShift { get; set; }

    public DayRequirement(ShiftRequirement dayShift, ShiftRequirement nightShift)
    {
        DayShift = dayShift;
        NightShift = nightShift;
    }

    public ShiftRequirement this[int shift] => shift == 0 ? DayShift : NightShift;
}
