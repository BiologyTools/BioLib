using System.Globalization;
using System.Text.Json;
using loci.formats.meta;
using ome.xml.model;

namespace BioLib;

internal readonly record struct CameraCaptureSettings(double? ExposureMilliseconds, double? IntervalSeconds)
{
    private const string ExposureNamespace = "urn:bioimager:capture-exposure:1";
    private const string TimingNamespace = "urn:bioimager:capture-timing:1";
    private const string ExposureKey = "requestedExposureMilliseconds";
    private const string IntervalKey = "requestedIntervalSeconds";

    internal static CameraCaptureSettings ReadOme(IMetadata metadata, int series)
    {
        if (metadata.getRoot() is not OME root || root.getStructuredAnnotations() == null)
            return default;

        var linked = new HashSet<string>();
        for (int i = 0; i < metadata.getImageAnnotationRefCount(series); i++)
            linked.Add(metadata.getImageAnnotationRef(series, i));

        double? exposure = null, interval = null;
        for (int index = 0; index < metadata.getMapAnnotationCount(); index++)
        {
            string? key = metadata.getMapAnnotationNamespace(index) switch
            {
                ExposureNamespace => ExposureKey,
                TimingNamespace => IntervalKey,
                _ => null
            };
            if (key == null || !linked.Contains(metadata.getMapAnnotationID(index)) ||
                metadata.getMapAnnotationValue(index) is not { } values)
                continue;

            var entries = values.iterator();
            while (entries.hasNext())
            {
                if (entries.next() is not MapPair pair || pair.getName() != key ||
                    !double.TryParse(pair.getValue(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                    value is not (> 0 and < double.PositiveInfinity))
                    continue;

                if (key == ExposureKey)
                    exposure ??= value;
                else
                    interval ??= value;
                break;
            }
        }

        return new CameraCaptureSettings(exposure, interval);
    }

    internal static CameraCaptureSettings ReadZarr(JsonElement? attributes)
    {
        if (attributes is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("bioimager", out JsonElement camera) || camera.ValueKind != JsonValueKind.Object)
            return default;

        return new CameraCaptureSettings(ReadValue(ExposureKey), ReadValue(IntervalKey));

        double? ReadValue(string key) => camera.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out double number) && number is > 0 and < double.PositiveInfinity ? number : null;
    }

    internal void WriteOme(IMetadata metadata, int series, ref int index, ref int reference)
    {
        if (ExposureMilliseconds is double exposure)
            WriteMeasurement("CaptureExposure", ExposureNamespace, ExposureKey, exposure, ref index, ref reference);
        if (IntervalSeconds is double interval)
            WriteMeasurement("CaptureTiming", TimingNamespace, IntervalKey, interval, ref index, ref reference);

        void WriteMeasurement(string name, string annotationNamespace, string key, double value,
            ref int annotationIndex, ref int imageReference)
        {
            string id = $"Annotation:{name}:{series}";
            var values = new java.util.ArrayList();
            values.add(new MapPair(key, value.ToString("R", CultureInfo.InvariantCulture)));
            metadata.setMapAnnotationID(id, annotationIndex);
            metadata.setMapAnnotationNamespace(annotationNamespace, annotationIndex);
            metadata.setMapAnnotationValue(values, annotationIndex++);
            metadata.setImageAnnotationRef(id, series, imageReference++);
        }
    }
}
