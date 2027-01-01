using System.Runtime.CompilerServices;

namespace ShiftPlanner.Models;

[InlineArray(2)]
public struct DayShifts
{
    private ShiftAvailability _element;

    public DayShifts(ShiftAvailability dayShift, ShiftAvailability nightShift)
    {
        this[0] = dayShift;
        this[1] = nightShift;
    }

    public DayShifts(bool dayShift, bool nightShift)
        : this(
            dayShift ? ShiftAvailability.Available : ShiftAvailability.Unavailable,
            nightShift ? ShiftAvailability.Available : ShiftAvailability.Unavailable)
    {
    }
}
