namespace ShiftPlanner.Models;

public class Certification
{
    public readonly int Id;
    public string Name;

    public Certification(int id, string name)
    {
        Id = id;
        Name = name;
    }

    public override bool Equals(object? obj) => obj is Certification other && Id == other.Id;
    public override int GetHashCode() => Id.GetHashCode();
    public override string ToString() => Name;
}
