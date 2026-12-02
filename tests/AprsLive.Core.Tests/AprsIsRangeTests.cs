using System.Net;
using System.Net.Sockets;
using System.Text;
using AprsLive.Core.Aprs;
using AprsLive.Core.Ax25;
using AprsLive.Core.Links;
using AprsLive.Core.Stations;
using AprsLive.Core.Tnc;

namespace AprsLive.Core.Tests;

public class AprsIsRangeTests
{
    // Centre: our station; Paris is ~125 km away.
    private static readonly AprsIsRange OneKm = new(49.6597, 3.3139, 1);

    [Fact]
    public void Filter_clause_is_invariant_culture_with_four_decimals() =>
        Assert.Equal("r/49.6597/3.3139/1", new AprsIsRange(49.659710692, 3.313894615, 1).ToFilter());

    [Theory]
    [InlineData(49.6597, 3.3139, true)]     // the centre
    [InlineData(49.6660, 3.3139, true)]     // ~0.7 km north
    [InlineData(49.6687, 3.3139, true)]     // ~1.0 km: on the edge, tolerated
    [InlineData(49.6800, 3.3139, false)]    // ~2.3 km
    [InlineData(48.8570, 2.3520, false)]    // Paris
    public void Contains_only_positions_within_the_radius(double lat, double lon, bool inside) =>
        Assert.Equal(inside, OneKm.Contains(lat, lon));

    private static AprsPacket Position(string source, string info, params string[] path)
    {
        var frame = Ax25Builder.BuildUi(source, "APLIVE", path, info);
        Assert.True(Ax25Frame.TryParse(frame, out var f));
        return AprsParser.Parse(f!);
    }

    [Fact]
    public void Shrinking_the_zone_forgets_only_far_stations_known_by_internet()
    {
        var registry = new StationRegistry();
        registry.Apply(Position("F1FAR", "!4851.42N/00221.12E-Paris", "TCPIP*", "qAC", "T2FRANCE"), PacketOrigin.Internet);
        registry.Apply(Position("F1NEAR", "!4939.60N/00318.80E-Near", "TCPIP*", "qAC", "T2FRANCE"), PacketOrigin.Internet);
        registry.Apply(Position("F1RF", "!4851.42N/00221.12E-Heard on air", "WIDE1-1"), PacketOrigin.Rf, channel: 1);
        registry.Apply(Position("F1OBJ", ";FAROBJ   *111111z4851.42N/00221.12E-Ours"), PacketOrigin.Local);
        int changes = 0;
        registry.StationsChanged += () => changes++;

        int removed = registry.RemoveInternetOnly(OneKm.Contains);

        Assert.Equal(1, removed);
        Assert.Equal(1, changes);
        Assert.Null(registry.Find("F1FAR"));
        Assert.NotNull(registry.Find("F1NEAR"));
        Assert.NotNull(registry.Find("F1RF"));     // heard on radio: kept however far
        Assert.NotNull(registry.Find("FAROBJ"));   // ours: kept
    }

    [Fact]
    public void A_station_heard_on_air_then_by_internet_is_kept()
    {
        var registry = new StationRegistry();
        registry.Apply(Position("F1MOB", "!4851.42N/00221.12E>First", "WIDE1-1"), PacketOrigin.Rf, channel: 2);
        registry.Apply(Position("F1MOB", "!4851.50N/00221.12E>Later", "TCPIP*", "qAC", "T2FRANCE"), PacketOrigin.Internet);

        Assert.Equal(0, registry.RemoveInternetOnly(OneKm.Contains));
        Assert.NotNull(registry.Find("F1MOB"));
    }

    [Fact]
    public async Task A_new_filter_is_sent_on_the_open_session()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var received = new List<string>();
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            listener.Stop();
            var stream = client.GetStream();
            var reader = new StreamReader(stream, Encoding.Latin1);
            var writer = new StreamWriter(stream, Encoding.Latin1) { NewLine = "\r\n", AutoFlush = true };
            received.Add((await reader.ReadLineAsync())!);
            await writer.WriteLineAsync("# logresp N0CALL unverified, server TEST");
            received.Add((await reader.ReadLineAsync())!);
        });

        await using var aprsIs = new AprsIsClient("N0CALL", "-1", "127.0.0.1", port, "r/49.6597/3.3139/100");
        await aprsIs.ConnectAsync();
        Assert.Equal(FrameLinkState.Connected, aprsIs.State);

        Assert.True(await aprsIs.SetFilterAsync("r/49.6597/3.3139/1"));
        await server.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.EndsWith(" filter r/49.6597/3.3139/100", received[0]);
        Assert.Equal("#filter r/49.6597/3.3139/1", received[1]);
    }

    [Fact]
    public async Task A_filter_set_while_disconnected_waits_for_the_next_login()
    {
        await using var aprsIs = new AprsIsClient("N0CALL", "-1", "127.0.0.1", 1, "r/1/1/1");
        Assert.False(await aprsIs.SetFilterAsync("r/2/2/2"));
    }
}
