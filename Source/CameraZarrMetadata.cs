using System;
using System.Linq;
using System.Text.Json;
using AForge;

namespace BioLib;

internal sealed class CameraZarrMetadata
{
    private readonly JsonElement elapsed;
    private readonly JsonElement exposure;
    private readonly JsonElement channelElapsed;
    private readonly JsonElement channelExposure;
    private readonly JsonElement focus;
    private readonly JsonElement stageX;
    private readonly JsonElement stageY;
    private readonly JsonElement channelFocus;
    private readonly JsonElement channelStageX;
    private readonly JsonElement channelStageY;

    private CameraZarrMetadata(JsonElement camera, int samples, string[] channelNames)
    {
        SamplesPerChannel = samples;
        ChannelNames = channelNames;
        elapsed = GetArray(camera, "planeElapsedSeconds");
        exposure = GetArray(camera, "planeExposureSeconds");
        channelElapsed = GetArray(camera, "planeElapsedSecondsByChannel");
        channelExposure = GetArray(camera, "planeExposureSecondsByChannel");
        focus = GetArray(camera, "planeFocusMicrometers");
        stageX = GetArray(camera, "planeStageXMicrometers");
        stageY = GetArray(camera, "planeStageYMicrometers");
        channelFocus = GetArray(camera, "planeFocusMicrometersByChannel");
        channelStageX = GetArray(camera, "planeStageXMicrometersByChannel");
        channelStageY = GetArray(camera, "planeStageYMicrometersByChannel");
    }

    public int SamplesPerChannel { get; }
    public string[] ChannelNames { get; }

    public static CameraZarrMetadata Read(JsonElement? attributes, int storedChannels)
    {
        if (attributes is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("bioimager", out JsonElement camera) ||
            camera.ValueKind != JsonValueKind.Object ||
            !camera.TryGetProperty("samplesPerChannel", out JsonElement samples) ||
            samples.ValueKind != JsonValueKind.Number ||
            !samples.TryGetInt32(out int samplesPerChannel) ||
            samplesPerChannel is not (1 or 3) ||
            !camera.TryGetProperty("cameraChannelNames", out JsonElement names) ||
            names.ValueKind != JsonValueKind.Array ||
            storedChannels % samplesPerChannel != 0 ||
            names.GetArrayLength() != storedChannels / samplesPerChannel)
        {
            return null;
        }

        string[] labels = names.EnumerateArray()
            .Select(name => name.ValueKind == JsonValueKind.String ? name.GetString() : null)
            .ToArray();
        return new CameraZarrMetadata(camera, samplesPerChannel, labels);
    }

    public Plane GetPlane(ZCT coordinate)
    {
        var measurements = GetPlaneMeasurements(coordinate);
        if (measurements == default)
            return null;

        return new Plane
        {
            Coordinate = coordinate,
            Delta = measurements.ElapsedSeconds.GetValueOrDefault(),
            Exposure = measurements.ExposureSeconds.GetValueOrDefault(),
            Location = new Point3D(measurements.X.GetValueOrDefault(), measurements.Y.GetValueOrDefault(), measurements.Z.GetValueOrDefault())
        };
    }

    internal readonly record struct PlaneMeasurements(double? ElapsedSeconds, double? ExposureSeconds, double? X, double? Y, double? Z);

    internal PlaneMeasurements GetPlaneMeasurements(ZCT coordinate)
    {
        double? elapsedSeconds = ReadValue(channelElapsed, coordinate.T, coordinate.Z, coordinate.C)
            ?? ReadValue(elapsed, coordinate.T, coordinate.Z);
        double? exposureSeconds = ReadValue(channelExposure, coordinate.T, coordinate.Z, coordinate.C)
            ?? ReadValue(exposure, coordinate.T, coordinate.Z);
        double? focusMicrometers = ReadValue(channelFocus, coordinate.T, coordinate.Z, coordinate.C)
            ?? ReadValue(focus, coordinate.T, coordinate.Z);
        double? x = ReadValue(channelStageX, coordinate.T, coordinate.Z, coordinate.C)
            ?? ReadValue(stageX, coordinate.T, coordinate.Z);
        double? y = ReadValue(channelStageY, coordinate.T, coordinate.Z, coordinate.C)
            ?? ReadValue(stageY, coordinate.T, coordinate.Z);
        return new PlaneMeasurements(elapsedSeconds, exposureSeconds, x, y, focusMicrometers);
    }

    private static JsonElement GetArray(JsonElement parent, string name)
    {
        return parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? value.Clone()
            : default;
    }

    private static double? ReadValue(JsonElement array, int time, int z, int? channel = null)
    {
        if (array.ValueKind != JsonValueKind.Array || (uint)time >= (uint)array.GetArrayLength())
            return null;

        JsonElement row = array[time];
        if (row.ValueKind != JsonValueKind.Array || (uint)z >= (uint)row.GetArrayLength())
            return null;

        JsonElement value = row[z];
        if (channel is int c)
        {
            if (value.ValueKind != JsonValueKind.Array || (uint)c >= (uint)value.GetArrayLength())
                return null;
            value = value[c];
        }
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) && double.IsFinite(number)
            ? number
            : null;
    }
}
