using System.Text;

namespace PoeHelper.Tests.Zones;

public sealed class ClientLogTailTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "poe-helper-tests", Guid.NewGuid().ToString("N"));
    private readonly List<AreaEntered> _events = [];

    public ClientLogTailTests() => Directory.CreateDirectory(_directory);

    private string LogFile => Path.Combine(_directory, "Client.txt");

    private static string Line(string code, int level) =>
        $"2026/12/06 10:00:00 1 abc [DEBUG Client 1] Generating level {level} area \"{code}\" with seed 7\n";

    [Fact]
    public async Task ReportsLastAreaThenAppendedAndRecreatedLines()
    {
        File.WriteAllText(LogFile, "junk\n" + Line("G1_1", 1) + Line("G1_2", 2) + "2026/12/06 [INFO Client 1] [SCENE] Set Source [Clearfell]\n");
        using var tail = new ClientLogTail(() => LogFile) { Poll = TimeSpan.FromMilliseconds(50) };
        tail.AreaEntered += a => { lock (_events) _events.Add(a); };
        tail.Start();

        Assert.True(await WaitFor(1));
        Assert.Equal(new AreaEntered("G1_2", 2, Initial: true, Seed: 7), _events[0]);

        await AppendInTwoParts(Line("G1_4", 4));
        Assert.True(await WaitFor(2));
        Assert.Equal(new AreaEntered("G1_4", 4, Seed: 7), _events[1]);

        File.WriteAllText(LogFile, Line("G1_5", 5));
        Assert.True(await WaitFor(3));
        Assert.Equal("G1_5", _events[2].Code);

        await Task.Delay(300);
        Assert.Equal(3, _events.Count);
    }

    [Fact]
    public async Task DisposingTwiceStopsWithoutThrowing()
    {
        File.WriteAllText(LogFile, Line("G1_1", 1));
        var tail = new ClientLogTail(() => LogFile) { Poll = TimeSpan.FromMilliseconds(10) };
        tail.AreaEntered += a => { lock (_events) _events.Add(a); };
        tail.Start();
        Assert.True(await WaitFor(1));

        tail.Dispose();
        tail.Dispose();

        await Task.Delay(100);
        File.AppendAllText(LogFile, Line("G1_2", 2));
        await Task.Delay(200);
        Assert.Single(_events);
    }

    [Theory]
    [InlineData("G1_13_1", true)]
    [InlineData("C_G2_4_1", true)]
    [InlineData("G1_town", false)]
    [InlineData("HideoutArenaIncursion", false)]
    [InlineData("MapBluff", false)]
    public void CampaignAreasAreRecognized(string code, bool campaign) =>
        Assert.Equal(campaign, new AreaEntered(code, 10).IsCampaign);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private async Task AppendInTwoParts(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line);
        await using var writer = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        await writer.WriteAsync(bytes.AsMemory(0, 30));
        await writer.FlushAsync();
        await Task.Delay(200);
        await writer.WriteAsync(bytes.AsMemory(30));
        await writer.FlushAsync();
    }

    private async Task<bool> WaitFor(int count)
    {
        for (var i = 0; i < 100; i++)
        {
            lock (_events)
                if (_events.Count >= count)
                    return true;
            await Task.Delay(20);
        }
        return false;
    }
}
