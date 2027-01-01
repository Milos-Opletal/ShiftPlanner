namespace ShiftPlanner.Models;

public class Doctor
{
    public readonly int Id;
    public string Name;
    public string Email;
    public List<DayShifts> Availability; // [day][0 = Day, 1 = Night]
    public HashSet<Certification> Certifications;

    public Doctor(int id, string name, string email = "")
    {
        Id = id;
        Name = name;
        Email = email;
        Availability = new List<DayShifts>();
        Certifications = new HashSet<Certification>();
    }

    public bool IsAvailable(int day, int shift) =>
        day >= 0 && day < Availability.Count && Availability[day][shift] != ShiftAvailability.Unavailable;

    public bool IsPreferred(int day, int shift) =>
        day >= 0 && day < Availability.Count && Availability[day][shift] == ShiftAvailability.Preferred;

    public override bool Equals(object? obj) => obj is Doctor other && Id == other.Id;
    public override int GetHashCode() => Id.GetHashCode();
    public override string ToString() => Name;
}
