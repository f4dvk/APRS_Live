using System.Globalization;

namespace AprsLive.Core.Tnc;

/// <summary>
/// The APRS-IS receive zone: a circle centred on our station (Station tab)
/// with the radius set in the APRS-IS tab. Sent to the server as an
/// <c>r/lat/lon/km</c> filter, and checked again on our side for what reaches
/// the station list by Internet: stations saved from a run with a wider zone,
/// or traffic that came in before the server applied a new filter, must not
/// stay on the map.
/// </summary>
public readonly record struct AprsIsRange(double Latitude, double Longitude, int RadiusKm)
{
    // The server measures from the centre as written in the filter (4 decimals,
    // ~10 m) with its own Earth model: a little slack so that a station it
    // sends right at the edge is not dropped here.
    private const double SlackFraction = 0.005;
    private const double SlackKm = 0.2;

    /// <summary>The APRS-IS filter clause, e.g. <c>r/49.6597/3.3139/100</c>.</summary>
    public string ToFilter() =>
        string.Create(CultureInfo.InvariantCulture, $"r/{Latitude:0.####}/{Longitude:0.####}/{RadiusKm}");

    /// <summary>The position lies inside the zone (edge tolerance included).</summary>
    public bool Contains(double latitude, double longitude) =>
        GeoMath.DistanceM(Latitude, Longitude, latitude, longitude)
            <= (RadiusKm * (1 + SlackFraction) + SlackKm) * 1000;
}
