using System.Globalization;
using loci.formats.meta;
using ome.xml.model;

namespace BioLib;

internal sealed class PyramidPixelCalibration(IReadOnlyDictionary<int, PyramidPixelCalibration.Level> levels)
{
    private const string AnnotationNamespace = "urn:bioimager:pyramid-calibration:1";

    internal readonly record struct Level(int Width, int Height, double? X, double? Y, double? Z)
    {
        internal bool HasCalibration => X.HasValue || Y.HasValue || Z.HasValue;
    }

    internal Level? ForLevel(int index, int width, int height) =>
        levels.TryGetValue(index, out var level) && level.Width == width && level.Height == height ? level : null;

    internal static PyramidPixelCalibration? ReadOme(IMetadata metadata, int series)
    {
        if (metadata.getRoot() is not OME root || root.getStructuredAnnotations() == null)
            return null;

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

            if (ReadEntries(entries) is { } calibration)
                return calibration;
        }

        return null;
    }

    internal static PyramidPixelCalibration? ReadEntries(Dictionary<string, string> entries)
    {
        const string prefix = "pyramid:";
        const string suffix = ":width";
        var sizes = new Dictionary<int, Level>();
        foreach (var (key, value) in entries)
        {
            if (key.Length <= prefix.Length + suffix.Length || !key.StartsWith(prefix, StringComparison.Ordinal) ||
                !key.EndsWith(suffix, StringComparison.Ordinal) || !int.TryParse(
                    key.AsSpan(prefix.Length, key.Length - prefix.Length - suffix.Length),
                    NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index <= 0)
                continue;

            string levelKey = LevelPrefix(index);
            if (!TryReadDimension(value, out int width) ||
                !TryReadDimension(entries.GetValueOrDefault(levelKey + "height"), out int height))
                continue;

            var level = new Level(width, height,
                ReadSize(levelKey + "physicalSizeXMicrometers"), ReadSize(levelKey + "physicalSizeYMicrometers"),
                ReadSize(levelKey + "physicalSizeZMicrometers"));
            if (level.HasCalibration)
                sizes[index] = level;
        }
        return sizes.Count > 0 ? new PyramidPixelCalibration(sizes) : null;

        static bool TryReadDimension(string? value, out int number) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;

        double? ReadSize(string key) =>
            double.TryParse(entries.GetValueOrDefault(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double size) &&
            size is > 0 and < double.PositiveInfinity ? size : null;
    }

    internal bool WriteOme(IMetadata metadata, int series, int annotationIndex, int imageReference,
        IReadOnlyList<Resolution> resolutions)
    {
        var entries = new java.util.ArrayList();
        AddEntries(entries, resolutions);
        if (entries.isEmpty())
            return false;

        string id = $"Annotation:PyramidCalibration:{series}";
        metadata.setMapAnnotationID(id, annotationIndex);
        metadata.setMapAnnotationNamespace(AnnotationNamespace, annotationIndex);
        metadata.setMapAnnotationValue(entries, annotationIndex);
        metadata.setImageAnnotationRef(id, series, imageReference);
        return true;
    }

    internal void AddEntries(java.util.ArrayList entries, IReadOnlyList<Resolution> resolutions)
    {
        for (int index = 1; index < resolutions.Count; index++)
        {
            var resolution = resolutions[index];
            if (ForLevel(index, resolution.SizeX, resolution.SizeY) is not { } level || !level.HasCalibration)
                continue;

            string prefix = LevelPrefix(index);
            entries.add(new MapPair(prefix + "width", level.Width.ToString(CultureInfo.InvariantCulture)));
            entries.add(new MapPair(prefix + "height", level.Height.ToString(CultureInfo.InvariantCulture)));
            AddSize(prefix + "physicalSizeXMicrometers", level.X);
            AddSize(prefix + "physicalSizeYMicrometers", level.Y);
            AddSize(prefix + "physicalSizeZMicrometers", level.Z);
        }

        void AddSize(string key, double? size)
        {
            if (size is > 0 and < double.PositiveInfinity)
                entries.add(new MapPair(key, size.Value.ToString("R", CultureInfo.InvariantCulture)));
        }
    }

    private static string LevelPrefix(int level) => FormattableString.Invariant($"pyramid:{level}:");
}
