using System.Globalization;
using System.Text.Json;
using loci.formats.meta;
using ome.xml.model;

namespace BioLib;

internal readonly record struct CameraTimeLapseRecovery(int Planned, int Recovered)
{
    private const string AnnotationNamespace = "urn:bioimager:time-lapse-recovery:1";
    private const string PlannedKey = "plannedTimePoints";
    private const string RecoveredKey = "recoveredTimePoints";

    internal static CameraTimeLapseRecovery? ReadOme(IMetadata metadata, int series, int timepoints)
    {
        if (metadata.getRoot() is not OME root || root.getStructuredAnnotations() == null)
            return null;

        var linked = new HashSet<string>();
        for (int i = 0; i < metadata.getImageAnnotationRefCount(series); i++)
            linked.Add(metadata.getImageAnnotationRef(series, i));

        for (int index = 0; index < metadata.getMapAnnotationCount(); index++)
        {
            if (metadata.getMapAnnotationNamespace(index) != AnnotationNamespace ||
                !linked.Contains(metadata.getMapAnnotationID(index)) || metadata.getMapAnnotationValue(index) is not { } values)
                continue;

            int? planned = null, recovered = null;
            var entries = values.iterator();
            while (entries.hasNext())
            {
                if (entries.next() is not MapPair pair ||
                    !int.TryParse(pair.getValue(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
                    continue;
                if (pair.getName() == PlannedKey)
                    planned ??= count;
                else if (pair.getName() == RecoveredKey)
                    recovered ??= count;
            }
            return Validate(planned, recovered, timepoints);
        }

        return null;
    }

    internal static CameraTimeLapseRecovery? ReadZarr(JsonElement? attributes, int timepoints)
    {
        if (attributes is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("bioimager", out var camera) || camera.ValueKind != JsonValueKind.Object ||
            !camera.TryGetProperty("timeLapseRecovery", out var counts) || counts.ValueKind != JsonValueKind.Object)
            return null;

        return Validate(ReadCount(PlannedKey), ReadCount(RecoveredKey), timepoints);

        int? ReadCount(string key) => counts.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out int count) ? count : null;
    }

    internal void WriteOme(IMetadata metadata, int series, int index, int reference)
    {
        string id = $"Annotation:TimeLapseRecovery:{series}";
        var values = new java.util.ArrayList();
        values.add(new MapPair(PlannedKey, Planned.ToString(CultureInfo.InvariantCulture)));
        values.add(new MapPair(RecoveredKey, Recovered.ToString(CultureInfo.InvariantCulture)));
        metadata.setMapAnnotationID(id, index);
        metadata.setMapAnnotationNamespace(AnnotationNamespace, index);
        metadata.setMapAnnotationValue(values, index);
        metadata.setImageAnnotationRef(id, series, reference);
    }

    private static CameraTimeLapseRecovery? Validate(int? planned, int? recovered, int timepoints) =>
        planned is int target && target >= 2 && recovered is int saved && saved > 0 && saved == timepoints && saved <= target
            ? new CameraTimeLapseRecovery(target, saved) : null;
}
