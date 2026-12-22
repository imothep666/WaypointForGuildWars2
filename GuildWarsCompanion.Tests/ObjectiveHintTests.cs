using System.Net;
using System.Net.Sockets;
using System.Text;

using GuildWarsCompanion.Blish;
using GuildWarsCompanion.Bridge;
using GuildWarsCompanion.Bridge.Protocol;

using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>What the card in the game says about a hint, and what its SKIP does.</summary>
public class ObjectiveCardTests
{
    /// <summary>A font ten wide in every letter.</summary>
    private static double Wide(string text) => text.Length * 10;

    [Fact]
    public void A_hint_is_broken_between_words() =>
        Assert.Equal(["Behind the", "fall, then", "up."], CardText.Hint("Behind the fall, then up.", 100, 8, Wide));

    [Fact]
    public void A_list_has_a_dot_before_each_entry() =>
        Assert.Equal(["· Defend", "the bridge", "· Cull"], CardText.Hint("Defend the bridge\nCull", 100, 8, Wide));

    [Fact]
    public void A_hint_too_long_for_the_card_says_that_it_goes_on()
    {
        var lines = CardText.Hint("aaaaaaaaaa bbbbbbbbbb cccccccccc", 100, 2, Wide);

        Assert.Equal(["aaaaaaaaaa", "bbbbbbbbb…"], lines);
        Assert.All(lines, line => Assert.True(Wide(line) <= 100));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void No_hint_is_no_lines(string? hint) => Assert.Empty(CardText.Hint(hint, 100, 8, Wide));

    [Fact]
    public void A_skip_waits_then_complains_then_can_be_pressed_again()
    {
        var start = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        var skip = new SkipButton();
        Assert.Equal(SkipState.Ready, skip.At(start));

        Assert.True(skip.Press(start));
        Assert.Equal(SkipState.Asked, skip.At(start.AddSeconds(5)));
        Assert.False(skip.Press(start.AddSeconds(5)));

        Assert.Equal(SkipState.Unanswered, skip.At(start.AddSeconds(7)));
        Assert.Equal(SkipState.Ready, skip.At(start.AddSeconds(12)));

        Assert.True(skip.Press(start.AddSeconds(12)));
        skip.Answered();
        Assert.Equal(SkipState.Ready, skip.At(start.AddSeconds(13)));
    }
}

/// <summary>The bridge's end of the module link, with this test as the module.</summary>
public sealed class ModuleLinkTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "gw2-link-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleLink _link;
    private readonly string _card;

    public ModuleLinkTests()
    {
        _card = Path.Combine(_folder, "card.txt");
        _link = new ModuleLink(_card);

        // A port nobody has: asked of the system, then handed over.
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var port = ((IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();

        _link.Start(port);
        Assert.Null(_link.Problem);
    }

    public void Dispose()
    {
        _link.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private static readonly GuidedTrail Scale = new GuidedTrail(1317, (10.5, 20, -30.25), [], name: "Scale #7")
        .Detailed("Behind the fall.", "7 of 21 found", true);

    private sealed class Module : IDisposable
    {
        private readonly TcpClient _client = new();
        private StreamReader _reader = null!;
        private StreamWriter _writer = null!;

        public static async Task<Module> ConnectAsync(string card)
        {
            Assert.True(ModuleWire.TryReadCard(await File.ReadAllTextAsync(card), out var port, out var token));

            var module = new Module();
            await module._client.ConnectAsync(IPAddress.Loopback, port);

            var utf8 = new UTF8Encoding(false);
            module._reader = new StreamReader(module._client.GetStream(), utf8);
            module._writer = new StreamWriter(module._client.GetStream(), utf8) { NewLine = "\n", AutoFlush = true };

            await module.SayAsync(ModuleWire.Hello(token));
            Assert.Equal(ModuleWire.Ok, await module.ReadAsync());

            return module;
        }

        public Task SayAsync(string line) => _writer.WriteLineAsync(line);

        private async Task<string?> ReadAsync() => await _reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));

        /// <summary>The next trail, read as the module reads it.</summary>
        public async Task<GuidedTrail?> TrailAsync()
        {
            Assert.Equal(ModuleWire.Trail, await ReadAsync());

            var body = new StringBuilder();
            while (await ReadAsync() is { } line && line != ModuleWire.End) body.Append(line).Append('\n');

            return GuideWire.Parse(body.ToString(), out _);
        }

        public void Dispose() => _client.Dispose();
    }

    [Fact]
    public async Task A_module_from_before_hints_gets_the_trail_without_them()
    {
        using var old = await Module.ConnectAsync(_card);
        await _link.ShowTrailAsync(GuideWire.Write(Scale));

        var trail = (await old.TrailAsync())!;

        Assert.False(trail.HasDetails);
        Assert.Equal("Scale #7", trail.Name);
    }

    [Fact]
    public async Task A_module_that_reads_them_gets_them_even_when_it_connects_late()
    {
        await _link.ShowTrailAsync(GuideWire.Write(Scale));

        using var module = await Module.ConnectAsync(_card);
        Assert.False((await module.TrailAsync())!.HasDetails);

        await module.SayAsync(ModuleWire.Details);
        var trail = (await module.TrailAsync())!;
        Assert.Equal(("Behind the fall.", "7 of 21 found", true), (trail.Hint, trail.Progress, trail.CanSkip));

        // And from then on at once.
        await _link.ShowTrailAsync(GuideWire.Write(Scale.Detailed("Up.", null, false)));
        Assert.Equal("Up.", (await module.TrailAsync())!.Hint);
    }

    [Fact]
    public async Task A_skip_is_kept_for_the_phone_until_it_sends_the_next()
    {
        using var module = await Module.ConnectAsync(_card);
        await module.SayAsync(ModuleWire.Details);

        var heard = new TaskCompletionSource<TrailArrival>(TaskCreationOptions.RunContinuationsAsynchronously);
        _link.SkipAsked += at => heard.TrySetResult(at);

        await _link.ShowTrailAsync(GuideWire.Write(Scale));

        // One for something else first: only the one that names the trail counts.
        await module.SayAsync(ModuleWire.Skip(new GuidedTrail(1317, (99, 0, 99), [])));
        await module.SayAsync(ModuleWire.Skip(Scale));

        Assert.Equal(new TrailArrival(1317, 10.5, -30.25), await heard.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(new TrailArrival(1317, 10.5, -30.25), _link.Skipped);
        Assert.Null(_link.Arrival);

        await _link.ShowTrailAsync(GuideWire.Write(null));
        Assert.Null(_link.Skipped);
    }

    [Fact]
    public async Task A_trail_with_nothing_to_skip_to_is_not_skipped()
    {
        using var module = await Module.ConnectAsync(_card);
        await _link.ShowTrailAsync(GuideWire.Write(Scale.Detailed("Up.", null, false)));

        await module.SayAsync(ModuleWire.Skip(Scale));

        // The arrival after it is the proof that the skip has been read.
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _link.Reached += _ => reached.TrySetResult();
        await module.SayAsync(ModuleWire.Arrived(Scale));
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(_link.Skipped);
        Assert.NotNull(_link.Arrival);
    }
}
