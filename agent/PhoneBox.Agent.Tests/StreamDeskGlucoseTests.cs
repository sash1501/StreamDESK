using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

public class StreamDeskGlucoseTests
{
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    private const string States = """
    [
      {"entity_id":"light.kueche","state":"on","attributes":{}},
      {"entity_id":"sensor.tilda_glucose_value","state":"128","attributes":{"unit_of_measurement":"mg/dL","friendly_name":"Tilda Glukose"},
       "last_changed":"2026-12-06T18:00:00+00:00","last_updated":"2026-12-06T18:00:00+00:00","last_reported":"2026-12-06T18:10:00+00:00"},
      {"entity_id":"sensor.tilda_glucose_trend","state":"rising_slightly","attributes":{}}
    ]
    """;

    [Fact]
    public void Finds_the_Dexcom_sensor_and_its_trend()
    {
        var r = StreamDeskGlucose.Pick(J(States), "")!;
        Assert.Equal("sensor.tilda_glucose_value", r.Entity);
        Assert.Equal(128, r.MgDl);
        Assert.Equal("up1", r.Trend);
        Assert.Equal("sensor.tilda_glucose_trend", r.TrendEntity);
        // last_reported moves with every reading, last_changed does not
        Assert.Equal(DateTimeOffset.Parse("2026-12-06T18:10:00+00:00").ToUnixTimeMilliseconds(), r.At);
    }

    [Fact]
    public void Finds_the_German_named_Dexcom_sensor()
    {
        var r = StreamDeskGlucose.Pick(J("""
        [{"entity_id":"sensor.kieltilda_dauer_der_blutzuckermessung","state":"2026-12-06T21:53:07+00:00","attributes":{}},
         {"entity_id":"sensor.kieltilda_glukosetrend","state":"steady","attributes":{}},
         {"entity_id":"sensor.kieltilda_glukosewert","state":"171","attributes":{"unit_of_measurement":"mg/dL"}}]
        """), "")!;
        Assert.Equal("sensor.kieltilda_glukosewert", r.Entity);
        Assert.Equal(171, r.MgDl);
        Assert.Equal("flat", r.Trend);
    }

    [Fact]
    public void Finds_a_renamed_sensor_by_its_unit()
    {
        var r = StreamDeskGlucose.Pick(J("""
        [{"entity_id":"sensor.wohnzimmer_temperatur","state":"21","attributes":{"unit_of_measurement":"°C"}},
         {"entity_id":"sensor.tilda_cgm_wert","state":"6.0","attributes":{"unit_of_measurement":"mmol/L"}},
         {"entity_id":"sensor.tilda_cgm_trend","state":"falling","attributes":{}}]
        """), "")!;
        Assert.Equal("sensor.tilda_cgm_wert", r.Entity);
        Assert.Equal(108, r.MgDl);
        Assert.Equal("down", r.Trend);
    }

    [Fact]
    public void Named_entity_wins_and_unknown_gives_null()
    {
        Assert.Null(StreamDeskGlucose.Pick(J(States), "sensor.other"));
        Assert.Equal("sensor.tilda_glucose_value", StreamDeskGlucose.Pick(J(States), "sensor.tilda_glucose_value")!.Entity);
        Assert.Null(StreamDeskGlucose.Pick(J("""[{"entity_id":"light.a","state":"on"}]"""), ""));
    }

    [Theory]
    [InlineData("128", "mg/dL", 128.0)]
    [InlineData("7.1", "mmol/L", 128.0)]
    [InlineData("unavailable", "mg/dL", null)]
    [InlineData("0", "mg/dL", null)]
    public void Converts_to_mg_dl(string state, string unit, double? want) => Assert.Equal(want, StreamDeskGlucose.ToMgDl(state, unit));

    [Theory]
    [InlineData("rising_quickly", "up2")]
    [InlineData("rising quickly", "up2")]
    [InlineData("steady", "flat")]
    [InlineData("FortyFiveDown", "down1")]
    [InlineData("falling", "down")]
    [InlineData("DoubleDown", "down2")]
    [InlineData("unable_to_determine", null)]
    [InlineData(null, null)]
    public void Normalizes_trends(string? raw, string? want) => Assert.Equal(want, StreamDeskGlucose.Trend(raw));

    [Fact]
    public void History_keeps_numbers_in_time_order()
    {
        var h = StreamDeskGlucose.History(J("""
        [[{"entity_id":"sensor.x","state":"140","last_changed":"2026-12-06T17:10:00+00:00"},
          {"state":"unavailable","last_changed":"2026-12-06T17:05:00+00:00"},
          {"state":"120","last_changed":"2026-12-06T17:00:00+00:00"}]]
        """), "mg/dL");
        Assert.Equal(2, h.Count);
        Assert.Equal(120, h[0][1]);
        Assert.Equal(140, h[1][1]);
    }
}
