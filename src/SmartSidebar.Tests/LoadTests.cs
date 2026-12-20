namespace SmartSidebar.Tests;

public sealed class LoadTests
{
    static string Engine(int pid, int engine, string type, int gpu = 0) => $"pid_{pid}_luid_0x00000000_0x0000D1B{gpu}_phys_0_eng_{engine}_engtype_{type}";

    [Fact]
    public void Gpu_is_the_busiest_engine_with_all_processes_added_up() => Assert.Equal(45, Load.BusiestEngine(
    [
        (Engine(10, 0, "3D"), 30), (Engine(11, 0, "3D"), 15), (Engine(10, 1, "Copy"), 40), (Engine(12, 5, "VideoDecode"), 20),
    ]));

    [Fact]
    public void Two_gpus_and_two_engines_of_one_kind_are_kept_apart() => Assert.Equal(60, Load.BusiestEngine(
    [
        (Engine(10, 0, "3D"), 50), (Engine(10, 0, "3D", gpu: 1), 60), (Engine(10, 3, "3D"), 55),
    ]));

    [Fact]
    public void Odd_counter_values()
    {
        Assert.Equal(0, Load.BusiestEngine([]));
        Assert.Equal(100, Load.BusiestEngine([(Engine(1, 0, "3D"), 80), (Engine(2, 0, "3D"), 70)])); // rounding can add up to more than all of it
        Assert.Equal(7, Load.BusiestEngine([("", 99), ("pid_1", 99), (Engine(1, 0, "3D"), 7), (Engine(2, 0, ""), -5), (Engine(3, 0, "3D"), double.NaN)]));
    }

    [Theory] // idle, kernel (which includes idle) and user time
    [InlineData(80, 90, 10, 20)]
    [InlineData(100, 100, 0, 0)]
    [InlineData(0, 40, 60, 100)]
    [InlineData(0, 0, 0, 0)] // asked twice in the same instant
    [InlineData(12, 10, 0, 0)] // Windows' own rounding
    public void Cpu(long idle, long kernel, long user, double percent) => Assert.Equal(percent, Load.Busy(idle, kernel, user));
}
