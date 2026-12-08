using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

public class StreamDeskMinecraftTests
{
    [Fact]
    public void Status_ping_answer_gives_players_names_version_and_motd()
    {
        var s = StreamDeskMinecraft.ParseStatus("""
            {"description":{"text":"§6CraftAttack §r26","extra":[{"text":" - Kiel"}]},"players":{"max":12,"online":2,
             "sample":[{"name":"Tilda","id":"a"},{"name":"ella","id":"b"}]},"version":{"name":"Paper 26.3","protocol":777}}
            """, 5);
        Assert.True(s.Online);
        Assert.Equal("CraftAttack 26 - Kiel", s.Motd);
        Assert.Equal("Paper 26.3", s.Version);
        Assert.Equal((2, 12), (s.Players, s.Max));
        Assert.Equal(["ella", "Tilda"], s.Names);
        Assert.Equal(5, s.LatencyMs);
    }

    [Fact]
    public void A_plain_motd_and_a_hidden_player_list_are_understood()
    {
        var s = StreamDeskMinecraft.ParseStatus("""
            {"description":"Hallo","players":{"max":20,"online":3,"sample":[{"name":"Anonymous Player","id":"00000000-0000-0000-0000-000000000000"}]},"version":{"name":"1.21"}}
            """, 1);
        Assert.Equal("Hallo", s.Motd);
        Assert.Equal(3, s.Players);
        Assert.Empty(s.Names);
    }

    [Fact]
    public void Squaremap_players_give_the_dimension()
    {
        var m = StreamDeskMinecraft.ParseMap("""
            {"max":12,"players":[
              {"name":"Ella","world":"minecraft_overworld","x":108.4,"y":88,"z":-76.6,"health":18},
              {"name":"Tilda","world":"minecraft_the_nether","x":15,"z":-10},
              {"name":"Flokeln","world":"minecraft_the_end","x":0,"z":0}]}
            """);
        Assert.Equal(("overworld", 108, -77, (double?)18), (m["ella"].Dim, m["ella"].X, m["ella"].Z, m["ella"].Health));
        Assert.Equal("nether", m["Tilda"].Dim);
        Assert.Equal("end", m["Flokeln"].Dim);
    }

    [Fact]
    public void Rcon_answers_from_paper_are_read()
    {
        Assert.Equal(19.8, StreamDeskMinecraft.ParseTps(StreamDeskMinecraft.Plain("§6TPS from last 1m, 5m, 15m: §a*19.8, §a20.0, §a20.0")));
        Assert.Equal(12.5, StreamDeskMinecraft.ParseMspt(StreamDeskMinecraft.Plain(
            "§6Server tick times §e(§7avg§e/§7min§e/§7max§e)§6 from last 5s§7,§6 10s§7,§6 1m§e:\n§6◴ §a5.2§7/§a3.1§7/§a8.9§7, §a6.0§7/§a3.0§7/§a9.0§7, §a12.5§7/§a2.0§7/§a40.1")));
        Assert.Equal(6000, StreamDeskMinecraft.ParseDaytime("The time is 30000"));
        Assert.Equal(767, StreamDeskMinecraft.ParseDaytime("Timeline minecraft:day is at 767 tick(s)"));
        Assert.Null(StreamDeskMinecraft.ParseDaytime("Can't find element 'minecraft:daytime' of type 'minecraft:timeline'"));
        Assert.Equal(["Ella", "Tilda"], StreamDeskMinecraft.ParseList("There are 2 of a max of 12 players online: Tilda, [AFK] Ella"));
        Assert.Empty(StreamDeskMinecraft.ParseList("There are 0 of a max of 12 players online: ")!);
        Assert.Null(StreamDeskMinecraft.ParseTps("Unknown command"));
    }

    [Fact]
    public void Players_online_at_the_start_are_no_joins_later_ones_are()
    {
        var m = new StreamDeskMinecraft(new ConfigStore(Path.Combine(Path.GetTempPath(), $"mc-{Guid.NewGuid():N}.json")), NullLogger<StreamDeskMinecraft>.Instance);
        m.Track(["Tilda"], 1000);
        Assert.Empty(m.Events);
        m.Track(["Tilda", "Ella"], 2000);
        m.Track(["ella"], 3000); // case does not make a new player
        Assert.Equal([("Ella", "join", 2000L), ("Tilda", "leave", 3000L)], m.Events.Select(e => (e.Name, e.Kind, e.At)));
        Assert.Equal([1L, 2L], m.Events.Select(e => e.Id));
    }

    [Fact]
    public void The_count_is_kept_when_it_changes_and_every_ten_minutes()
    {
        var m = new StreamDeskMinecraft(new ConfigStore(Path.Combine(Path.GetTempPath(), $"mc-{Guid.NewGuid():N}.json")), NullLogger<StreamDeskMinecraft>.Instance);
        m.Sample(0, 0);
        m.Sample(20_000, 0);
        m.Sample(40_000, 1);
        m.Sample(640_000, 1);
        Assert.Equal([0L, 40_000L, 640_000L], m.History.Select(p => p[0]));
        m.Sample(25 * 3600_000L, 2); // a day later: the old points fall out, one stays as the line's start
        Assert.Equal(2, m.History.Count);
    }

    [Fact]
    public async Task Test_asks_for_the_address_first()
    {
        Assert.Equal("Enter the address", await StreamDeskMinecraft.TestAsync(new MinecraftConfig { Host = " " }));
    }

    [Fact]
    public void Only_the_data_path_is_open_to_the_phone()
    {
        Assert.True(StreamDeskMinecraft.PhonePath("/api/minecraft"));
        Assert.False(StreamDeskMinecraft.PhonePath("/api/minecraft/test"));
    }
}
