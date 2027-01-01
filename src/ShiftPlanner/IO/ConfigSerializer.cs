using System.Text.Json;
using System.Text.Json.Serialization;
using ShiftPlanner.Engine;
using ShiftPlanner.Models;
using ShiftPlanner.Rules;

namespace ShiftPlanner.IO;

/// <summary>
/// Saves and loads a hospital scheduling problem as a simple human-readable JSON file.
/// </summary>
public static class ConfigSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void SaveToFile(Generator g, string filePath)
    {
        var allCerts = g.Doctors.SelectMany(d => d.Certifications)
            .Concat(g.DayRequirements.SelectMany(dr =>
                dr.DayShift.RequiredCertifications.Keys.Concat(dr.NightShift.RequiredCertifications.Keys)))
            .Distinct()
            .OrderBy(c => c.Id)
            .Select(c => new CertJson(c.Id, c.Name))
            .ToList();

        var data = new ProblemJson
        {
            ProblemName = g.ProblemName,
            DayCount = g.DayCount,
            StartWeekday = g.StartWeekday,
            Config = g.Config,
            Certifications = allCerts,
            Doctors = g.Doctors.OrderBy(d => d.Id).Select(d => new DoctorJson
            {
                Id = d.Id,
                Name = d.Name,
                Email = d.Email,
                CertificationIds = d.Certifications.Select(c => c.Id).OrderBy(id => id).ToList(),
                Availability = d.Availability.Select(s => new[] { s[0], s[1] }).ToList()
            }).ToList(),
            DayRequirements = g.DayRequirements.Select(dr => new DayReqJson(
                ToShiftJson(dr.DayShift),
                ToShiftJson(dr.NightShift)
            )).ToList(),
            Rules = g.Rules.Select(ToRuleJson).ToList()
        };

        File.WriteAllText(filePath, JsonSerializer.Serialize(data, Options));
    }

    public static Generator LoadFromFile(string filePath)
    {
        var data = JsonSerializer.Deserialize<ProblemJson>(File.ReadAllText(filePath), Options)
                   ?? throw new InvalidDataException("Konfigurační soubor je neplatný.");

        var certs = data.Certifications.ToDictionary(c => c.Id, c => new Certification(c.Id, c.Name));
        var doctors = new HashSet<Doctor>();

        foreach (var d in data.Doctors)
        {
            var doc = new Doctor(d.Id, d.Name, d.Email ?? "");
            foreach (int certId in d.CertificationIds)
                if (certs.TryGetValue(certId, out var cert)) doc.Certifications.Add(cert);

            foreach (var shift in d.Availability)
                doc.Availability.Add(new DayShifts(shift[0], shift[1]));

            doctors.Add(doc);
        }

        return new Generator
        {
            ProblemName = data.ProblemName,
            DayCount = data.DayCount,
            StartWeekday = data.StartWeekday,
            Config = data.Config ?? new GeneratorConfig(),
            Doctors = doctors,
            DayRequirements = data.DayRequirements.Select(dr =>
                new DayRequirement(FromShiftJson(dr.DayShift, certs), FromShiftJson(dr.NightShift, certs))).ToList(),
            Rules = data.Rules.Select(FromRuleJson).ToList()
        };
    }

    private static ShiftReqJson ToShiftJson(ShiftRequirement req) => new(
        req.TotalDoctors,
        req.RequiredCertifications
            .Where(kv => kv.Value > 0)
            .ToDictionary(kv => kv.Key.Id, kv => kv.Value));

    private static ShiftRequirement FromShiftJson(ShiftReqJson json, Dictionary<int, Certification> certs)
    {
        var map = new Dictionary<Certification, int>();
        foreach (var (id, count) in json.RequiredCertifications)
            if (certs.TryGetValue(id, out var cert)) map[cert] = count;
        return new ShiftRequirement(json.TotalDoctors, map);
    }

    private static RuleJson ToRuleJson(Rule rule) => rule switch
    {
        MaxOneShiftPerDayRule r => new() { Type = "MaxOneShiftPerDay", DoctorId = r.DoctorId },
        NoDayAfterNightRule r => new() { Type = "NoDayAfterNight", DoctorId = r.DoctorId },
        NoConsecutiveNightsRule r => new() { Type = "NoConsecutiveNights", DoctorId = r.DoctorId },
        MaxConsecutiveWorkDaysRule r => new() { Type = "MaxConsecutiveWorkDays", DoctorId = r.DoctorId, Value = r.MaxDays },
        MaxShiftsRule r => new() { Type = "MaxShifts", DoctorId = r.DoctorId, Value = r.MaxShifts, StartDay = r.StartDay, EndDay = r.EndDay, ShiftFilter = r.ShiftFilter },
        MinShiftsRule r => new() { Type = "MinShifts", DoctorId = r.DoctorId, Value = r.MinShifts, StartDay = r.StartDay, EndDay = r.EndDay, ShiftFilter = r.ShiftFilter },
        MustWorkWithAnyRule r => new() { Type = "MustWorkWithAny", DoctorId = r.DoctorId, PartnerIds = [.. r.AllowedPartnerIds] },
        CannotWorkTogetherRule r => new() { Type = "CannotWorkTogether", DoctorId = r.DoctorIdA, DoctorIdB = r.DoctorIdB, ActiveDays = r.ActiveDays?.ToList() },
        _ => throw new NotSupportedException($"Pravidlo {rule.GetType().Name} nelze uložit do JSON.")
    };

    private static Rule FromRuleJson(RuleJson r) => r.Type switch
    {
        "MaxOneShiftPerDay" => new MaxOneShiftPerDayRule(r.DoctorId),
        "NoDayAfterNight" => new NoDayAfterNightRule(r.DoctorId),
        "NoConsecutiveNights" => new NoConsecutiveNightsRule(r.DoctorId),
        "MaxConsecutiveWorkDays" => new MaxConsecutiveWorkDaysRule(r.Value, r.DoctorId),
        "MaxShifts" => new MaxShiftsRule(r.DoctorId!.Value, r.Value, r.StartDay, r.EndDay, r.ShiftFilter),
        "MinShifts" => new MinShiftsRule(r.DoctorId!.Value, r.Value, r.StartDay, r.EndDay, r.ShiftFilter),
        "MustWorkWithAny" => new MustWorkWithAnyRule(r.DoctorId!.Value, r.PartnerIds ?? []),
        "CannotWorkTogether" => new CannotWorkTogetherRule(r.DoctorId!.Value, r.DoctorIdB!.Value, r.ActiveDays),
        _ => throw new InvalidDataException($"Neznámé pravidlo v JSON: '{r.Type}'")
    };

    private record CertJson(int Id, string Name);
    private record ShiftReqJson(int TotalDoctors, Dictionary<int, int> RequiredCertifications);
    private record DayReqJson(ShiftReqJson DayShift, ShiftReqJson NightShift);

    private class ProblemJson
    {
        public string ProblemName { get; set; } = "Hospital Schedule";
        public int DayCount { get; set; }
        public Weekday StartWeekday { get; set; }
        public GeneratorConfig? Config { get; set; }
        public List<CertJson> Certifications { get; set; } = [];
        public List<DoctorJson> Doctors { get; set; } = [];
        public List<DayReqJson> DayRequirements { get; set; } = [];
        public List<RuleJson> Rules { get; set; } = [];
    }

    private class DoctorJson
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string? Email { get; set; }
        public List<int> CertificationIds { get; set; } = [];
        public List<ShiftAvailability[]> Availability { get; set; } = [];
    }

    private class RuleJson
    {
        public string Type { get; set; } = "";
        public int? DoctorId { get; set; }
        public int? DoctorIdB { get; set; }
        public int Value { get; set; }
        public int StartDay { get; set; }
        public int EndDay { get; set; }
        public ShiftType? ShiftFilter { get; set; }
        public List<int>? PartnerIds { get; set; }
        public List<int>? ActiveDays { get; set; }
    }
}
