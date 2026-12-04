using System.Globalization;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace ImageProjector.Core;

/// <summary>Where a photo was taken, and how to show it on OpenStreetMap.</summary>
public sealed record MapLocation(double Latitude, double Longitude)
{
    public string PageUrl => string.Create(CultureInfo.InvariantCulture,
        $"https://www.openstreetmap.org/?mlat={Latitude:0.######}&mlon={Longitude:0.######}#map=16/{Latitude:0.######}/{Longitude:0.######}");

    /// <summary>Degrees with the hemisphere, such as 55.67612° N, 12.56834° E.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Math.Abs(Latitude):0.#####}° {(Latitude < 0 ? 'S' : 'N')}, {Math.Abs(Longitude):0.#####}° {(Longitude < 0 ? 'W' : 'E')}");

    /// <summary>
    /// Null for an impossible position, and for exactly 0, 0, which is what some
    /// cameras write when they have no fix.
    /// </summary>
    public static MapLocation? Create(double latitude, double longitude) =>
        double.IsNaN(latitude) || double.IsNaN(longitude) ||
        Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180 || (latitude == 0 && longitude == 0)
            ? null
            : new MapLocation(latitude, longitude);

    /// <summary>The GPS position in the picture's EXIF, or null if it has none or can't be read.</summary>
    public static MapLocation? Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            foreach (var gps in ImageMetadataReader.ReadMetadata(stream).OfType<GpsDirectory>())
                if (gps.TryGetGeoLocation(out var position) && Create(position.Latitude, position.Longitude) is { } location)
                    return location;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImageProcessingException
                                       or MetadataException or ArgumentException or NotSupportedException)
        {
        }
        return null;
    }
}
