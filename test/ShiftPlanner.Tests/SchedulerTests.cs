using ShiftPlanner.Engine;
using ShiftPlanner.IO;
using ShiftPlanner.Models;
using Xunit;

namespace ShiftPlanner.Tests;

public class SchedulerTests
{
    private static Generator LoadScenario(string name) =>
        ConfigSerializer.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "scenarios", $"{name}.json"));

    [Fact]
    public void VO1_FindsExactFourDistinctSolutions()
    {
        using var gen = LoadScenario("VO1");
        var val = gen.Start();
        gen.WaitForCompletion();

        Assert.True(val.IsValid);
        var status = gen.GetStatus();
        Assert.Equal(EngineState.Completed, status.State);
        Assert.Equal(4, status.TotalSolutionsFound);

        var solutions = gen.GetStoredSolutions();
        Assert.Equal(4, solutions.Count);
        foreach (var sched in solutions)
        {
            for (int d = 0; d < sched.DayCount; d++)
            {
                Assert.Single(sched.GetAssigned(d, 0));
                Assert.Single(sched.GetAssigned(d, 1));
                Assert.NotEqual(sched.GetAssigned(d, 0)[0].Id, sched.GetAssigned(d, 1)[0].Id);
            }
        }
    }

    [Fact]
    public void VT2_MultiThreadMatchesSingleThreadWithZeroDuplicates()
    {
        long singleThreadCount;
        using (var gen1 = LoadScenario("VT2"))
        {
            gen1.Config.WorkerCount = 1;
            gen1.Config.MaxStoredSolutions = 5;
            gen1.Start();
            gen1.WaitForCompletion();
            singleThreadCount = gen1.GetStatus().TotalSolutionsFound;
        }

        long multiThreadCount;
        using (var genMulti = LoadScenario("VT2"))
        {
            genMulti.Config.WorkerCount = 8;
            genMulti.Config.MaxStoredSolutions = 5;
            genMulti.Start();
            genMulti.WaitForCompletion();
            multiThreadCount = genMulti.GetStatus().TotalSolutionsFound;
        }

        Assert.Equal(4_066_278, singleThreadCount);
        Assert.Equal(singleThreadCount, multiThreadCount);
    }

    [Fact]
    public void VU3_LimitModeStopsAtExactTenSolutions()
    {
        using var gen = LoadScenario("VU3");
        gen.Start();
        gen.WaitForCompletion();

        var status = gen.GetStatus();
        Assert.Equal(EngineState.Completed, status.State);
        Assert.Equal(10, status.TotalSolutionsFound);
        Assert.Equal(10, gen.GetStoredSolutions().Count);
    }

    [Fact]
    public void O4V_FourWeekScenarioFindsValidSchedule()
    {
        using var gen = LoadScenario("O4V");
        gen.Start();
        gen.WaitForCompletion();

        var status = gen.GetStatus();
        Assert.Equal(EngineState.Completed, status.State);
        Assert.Equal(1, status.TotalSolutionsFound);

        var best = gen.GetBestSolution();
        Assert.NotNull(best);
        Assert.Equal(28, best!.DayCount);
    }

    [Fact]
    public void R5X_PreFlightValidatorDetectsImpossibleFriday()
    {
        using var gen = LoadScenario("R5X");
        var val = gen.Start();

        Assert.False(val.IsValid);
        Assert.NotEmpty(val.Errors);
        Assert.Equal(EngineState.Idle, gen.GetStatus().State);
    }

    [Fact]
    public void PauseResumeAndTimeout_WorkCleanly()
    {
        using var gen = LoadScenario("VU3");
        gen.Config.Mode = RunMode.Timeout;
        gen.Config.TimeoutSeconds = 0.5;
        gen.Config.WorkerCount = 4;

        gen.Start();
        Thread.Sleep(100);
        gen.Pause();
        Assert.Equal(EngineState.Paused, gen.GetStatus().State);

        Thread.Sleep(100);
        gen.Resume();
        gen.WaitForCompletion();

        var finalStatus = gen.GetStatus();
        Assert.Equal(EngineState.Completed, finalStatus.State);
        Assert.True(finalStatus.TotalSolutionsFound > 0);
        Assert.NotNull(finalStatus.LogFilePath);
        Assert.True(File.Exists(finalStatus.LogFilePath!));
    }

    [Fact]
    public void StopAndRestart_CleanlyResetAndComplete()
    {
        using var gen = LoadScenario("VU3");
        gen.Config.Mode = RunMode.Unlimited;
        gen.Config.WorkerCount = 4;

        gen.Start();
        Thread.Sleep(100);
        gen.Stop();
        Assert.Equal(EngineState.Stopped, gen.GetStatus().State);

        gen.Config.Mode = RunMode.Limit;
        gen.Config.SolutionLimit = 5;
        gen.Restart();
        gen.WaitForCompletion();

        Assert.Equal(EngineState.Completed, gen.GetStatus().State);
        Assert.Equal(5, gen.GetStatus().TotalSolutionsFound);
    }

    [Fact]
    public void JsonSerializer_RoundTripPreservesRulesAndPreferences()
    {
        string path = Path.Combine(Path.GetTempPath(), $"shiftplanner_test_{Guid.NewGuid():N}.json");
        try
        {
            using var original = LoadScenario("O4V");
            ConfigSerializer.SaveToFile(original, path);

            using var loaded = ConfigSerializer.LoadFromFile(path);
            Assert.Equal(original.ProblemName, loaded.ProblemName);
            Assert.Equal(original.DayCount, loaded.DayCount);
            Assert.Equal(original.Doctors.Count, loaded.Doctors.Count);
            Assert.Equal(original.Rules.Count, loaded.Rules.Count);

            var ivan = loaded.Doctors.Single(d => d.Name == "Ivan");
            Assert.True(ivan.IsPreferred(0, 1));
            Assert.False(ivan.IsPreferred(0, 0));

            loaded.Start();
            loaded.WaitForCompletion();
            Assert.Equal(1, loaded.GetStatus().TotalSolutionsFound);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ScheduleFormatter_GeneratesTableAndCsv()
    {
        string csvPath = Path.Combine(Path.GetTempPath(), $"shiftplanner_export_{Guid.NewGuid():N}.csv");
        try
        {
            using var gen = LoadScenario("VO1");
            gen.Start();
            gen.WaitForCompletion();
            var best = gen.GetBestSolution()!;

            string table = ScheduleFormatter.FormatTable(best, gen.Doctors);
            Assert.Contains("Denní služba", table);
            Assert.Contains("Noční služba", table);
            Assert.DoesNotContain("7:00-19:00", table);

            ScheduleFormatter.ExportCsv(best, csvPath);
            string csv = File.ReadAllText(csvPath);
            Assert.Contains("Den;DenVTydnu;DenniSluzba;NocniSluzba", csv);
        }
        finally
        {
            if (File.Exists(csvPath)) File.Delete(csvPath);
        }
    }

    [Fact]
    public void EmailSender_BuildsPersonalDoctorEmailAndRoundTripsEmailInJson()
    {
        string path = Path.Combine(Path.GetTempPath(), $"shiftplanner_email_{Guid.NewGuid():N}.json");
        try
        {
            using var gen = LoadScenario("VO1");
            var adam = gen.Doctors.Single(d => d.Name == "Adam");
            adam.Email = "adam@nemocnice.cz";

            ConfigSerializer.SaveToFile(gen, path);
            using var loaded = ConfigSerializer.LoadFromFile(path);
            var loadedAdam = loaded.Doctors.Single(d => d.Name == "Adam");
            Assert.Equal("adam@nemocnice.cz", loadedAdam.Email);

            loaded.Start();
            loaded.WaitForCompletion();
            var sched = loaded.GetBestSolution()!;

            string body = EmailSender.BuildDoctorEmailBody(sched, loadedAdam);
            Assert.Contains("Dobrý den, Adam,", body);
            Assert.Contains("zasíláme Váš rozpis služeb:", body);
            Assert.Contains("Celkem služeb: 2", body);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
