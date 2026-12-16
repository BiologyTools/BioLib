using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using loci.formats.meta;
using ome.xml.model;

namespace BioLib;

internal sealed record CameraFieldSource(string Dataset, int Row, int Column, int PixelX, int PixelY,
    double? OriginXMicrometers = null, double? OriginYMicrometers = null)
{
    private const string AnnotationNamespace = "urn:bioimager:source-field:1";
    private static readonly Regex LegacyDescription = new(
        @"\AField row ([0-9]+), column ([0-9]+) from (.+)\. Source pixel origin \(([0-9]+), ([0-9]+)\)\.\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal PyramidPixelCalibration? PyramidCalibration { get; init; }

    internal (double? X, double? Y, double? Z) PixelSizeMicrometers { get; private init; }

    internal CameraFieldSource WithCalibration((double? X, double? Y, double? Z) pixels) => this with
    {
        PixelSizeMicrometers = pixels,
        OriginXMicrometers = OriginXMicrometers ?? ValidOffset(PixelX * pixels.X),
        OriginYMicrometers = OriginYMicrometers ?? ValidOffset(PixelY * pixels.Y)
    };

    internal static CameraFieldSource? ReadOme(IMetadata metadata, int series)
    {
        if (metadata.getRoot() is OME root && root.getStructuredAnnotations() != null && metadata.getMapAnnotationCount() > 0)
        {
            var linked = new HashSet<string>();
            for (int i = 0; i < metadata.getImageAnnotationRefCount(series); i++)
                linked.Add(metadata.getImageAnnotationRef(series, i));
            for (int i = 0; i < metadata.getMapAnnotationCount(); i++)
            {
                if (metadata.getMapAnnotationNamespace(i) != AnnotationNamespace ||
                    !linked.Contains(metadata.getMapAnnotationID(i)) || metadata.getMapAnnotationValue(i) is not { } values)
                    continue;

                var entries = new Dictionary<string, string>(StringComparer.Ordinal);
                var iterator = values.iterator();
                while (iterator.hasNext())
                    if (iterator.next() is MapPair pair && pair.getName() is { } key)
                        entries.TryAdd(key, pair.getValue());
                if (Create(entries.GetValueOrDefault("dataset"), Index(entries.GetValueOrDefault("row")),
                    Index(entries.GetValueOrDefault("column")), Index(entries.GetValueOrDefault("pixelX")),
                    Index(entries.GetValueOrDefault("pixelY")), Offset(entries.GetValueOrDefault("originXMicrometers")),
                    Offset(entries.GetValueOrDefault("originYMicrometers"))) is { } source)
                    return source with { PyramidCalibration = PyramidPixelCalibration.ReadEntries(entries) };
            }
        }
        return ReadLegacy(metadata.getImageDescription(series));
    }

    internal static CameraFieldSource? ReadZarr(JsonElement? attributes)
    {
        if (attributes is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("bioimager", out var camera) || camera.ValueKind != JsonValueKind.Object)
            return null;
        if (camera.TryGetProperty("sourceField", out var fields) && fields.ValueKind == JsonValueKind.Object &&
            Create(Text(fields, "dataset"), Number("row"), Number("column"), Number("pixelX"), Number("pixelY"),
                Length("originXMicrometers"), Length("originYMicrometers")) is { } source)
            return source;
        return ReadLegacy(Text(camera, "fieldProvenance"));

        int? Number(string key) => fields.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out int number) ? number : null;
        double? Length(string key) => fields.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out double length) ? length : null;
        static string? Text(JsonElement parent, string key) => parent.TryGetProperty(key, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    internal void WriteOme(IMetadata metadata, int series, int index, IReadOnlyList<Resolution> resolutions)
    {
        string id = $"Annotation:SourceField:{series}";
        var values = new java.util.ArrayList();
        values.add(new MapPair("dataset", Dataset));
        values.add(new MapPair("row", Row.ToString(CultureInfo.InvariantCulture)));
        values.add(new MapPair("column", Column.ToString(CultureInfo.InvariantCulture)));
        values.add(new MapPair("pixelX", PixelX.ToString(CultureInfo.InvariantCulture)));
        values.add(new MapPair("pixelY", PixelY.ToString(CultureInfo.InvariantCulture)));
        if (OriginXMicrometers is double x)
            values.add(new MapPair("originXMicrometers", x.ToString("R", CultureInfo.InvariantCulture)));
        if (OriginYMicrometers is double y)
            values.add(new MapPair("originYMicrometers", y.ToString("R", CultureInfo.InvariantCulture)));
        PyramidCalibration?.AddEntries(values, resolutions);

        metadata.setMapAnnotationID(id, index);
        metadata.setMapAnnotationNamespace(AnnotationNamespace, index);
        metadata.setMapAnnotationValue(values, index);
        metadata.setImageAnnotationRef(id, series, 0);
        metadata.setImageDescription(FormattableString.Invariant(
            $"Field row {Row + 1}, column {Column + 1} from {Dataset}. Source pixel origin ({PixelX}, {PixelY})."), series);

    }

    private static CameraFieldSource? ReadLegacy(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        var match = LegacyDescription.Match(text);
        return match.Success ? Create(match.Groups[3].Value, Index(match.Groups[1].Value) - 1, Index(match.Groups[2].Value) - 1,
            Index(match.Groups[4].Value), Index(match.Groups[5].Value)) : null;
    }

    private static int? Index(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int index) ? index : null;

    private static double? Offset(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double offset) ? ValidOffset(offset) : null;

    private static double? ValidOffset(double? value) => value is >= 0 and < double.PositiveInfinity ? value : null;

    private static CameraFieldSource? Create(string? dataset, int? row, int? column, int? x, int? y,
        double? originX = null, double? originY = null)
    {
        if (string.IsNullOrWhiteSpace(dataset) || dataset.IndexOfAny(['/', '\\']) >= 0 || dataset.Any(char.IsControl) ||
            row is not (>= 0 and < int.MaxValue) || column is not (>= 0 and < int.MaxValue) || x is not >= 0 || y is not >= 0)
            return null;
        return new CameraFieldSource(dataset, row.Value, column.Value, x.Value, y.Value, ValidOffset(originX), ValidOffset(originY));
    }
}