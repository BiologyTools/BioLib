using AForge;
using APixelFormat = AForge.PixelFormat;
using ZarrNET.Core.Helpers;
using ZarrNET.Core.OmeZarr.Metadata;
using ZarrNET.Core.Nodes;

namespace BioLib
{
    public static class ZarrConversion
    {
        public static Task<BioImage> OpenAsBioImageAsync(
            string source,
            int multiscaleIndex = 0,
            int datasetIndex = 0,
            string? id = null,
            CancellationToken ct = default) =>
            OpenAsync(source, multiscaleIndex, datasetIndex, id, streamForOmeTiff: false, ct);

        /// <summary>Prepares a Zarr image for OME-TIFF export without buffering its native planes.</summary>
        public static Task<BioImage> OpenForOmeTiffAsync(string source, string? id = null, CancellationToken ct = default) =>
            OpenAsync(source, 0, 0, id, streamForOmeTiff: true, ct);

        private static async Task<BioImage> OpenAsync(string source, int multiscaleIndex, int datasetIndex,
            string? id, bool streamForOmeTiff, CancellationToken ct)
        {
            await using var reader = await ZarrNET.Core.OmeZarrReader.OpenAsync(source, ct).ConfigureAwait(false);
            var multiscale = await reader.AsMultiscaleImageAsync(ct).ConfigureAwait(false);
            var level = await multiscale.OpenResolutionLevelAsync(multiscaleIndex, datasetIndex, ct).ConfigureAwait(false);
            var field = multiscaleIndex == 0 ? CameraFieldSource.ReadZarr(reader.RawAttributes) : null;
            if (field != null && datasetIndex != 0)
            {
                var fullResolution = await multiscale.OpenResolutionLevelAsync(multiscaleIndex, 0, ct).ConfigureAwait(false);
                field = field.WithCalibration(CalibratedPixelSizes(fullResolution));
            }
            var recovery = multiscaleIndex == 0 ? CameraTimeLapseRecovery.ReadZarr(reader.RawAttributes,
                GetAxisSize(level.EffectiveAxes, level.Shape, "t", 1)) : null;
            var captureSettings = multiscaleIndex == 0 ? CameraCaptureSettings.ReadZarr(reader.RawAttributes) : default;
            var camera = multiscaleIndex == 0 ? CameraZarrMetadata.Read(reader.RawAttributes,
                GetAxisSize(level.EffectiveAxes, level.Shape, "c", 1)) : null;
            bool cameraSource = camera != null || field != null || recovery != null || captureSettings != default;
            bool stream = streamForOmeTiff && SupportsTiledExport(level);
            ResolutionLevelNode[] reducedLevels = [];
            if ((cameraSource || stream) && datasetIndex + 1 < level.Multiscale.Datasets.Length)
            {
                var levels = await multiscale.OpenAllResolutionLevelsAsync(multiscaleIndex, ct).ConfigureAwait(false);
                reducedLevels = levels.Skip(datasetIndex + 1).ToArray();
            }

            var calibration = ReadPyramidCalibration(reducedLevels);
            if (field != null)
                field = field with { PyramidCalibration = calibration };

            var image = await ReadLevelAsync(level, id ?? source, field, camera, ct, loadPixels: !stream).ConfigureAwait(false);
            image.TimeLapseRecovery = recovery;
            image.CaptureSettings = captureSettings;
            if (multiscaleIndex == 0)
                image.AcquisitionStartUtc = CameraAcquisitionTime.ReadZarr(reader.RawAttributes);
            if (cameraSource || stream)
            {
                image.ZarrCameraPixelSizes = CalibratedPixelSizes(level);
                if (field == null)
                    image.CameraPyramidCalibration = calibration;
                if (!stream)
                    image.UseInMemoryBuffersAsSource();
            }
            if (reducedLevels.Length != 0)
            {
                var resolution = image.Resolutions[0];
                var pyramid = reducedLevels.Select(reduced => CreateResolution(reduced,
                    GetAxisSize(reduced.EffectiveAxes, reduced.Shape, "x", 0),
                    GetAxisSize(reduced.EffectiveAxes, reduced.Shape, "y", 0), resolution.PixelFormat)).ToArray();
                if (stream)
                    image.Resolutions.AddRange(pyramid);
                else
                    image.SetZarrCameraExportPyramid(source, multiscaleIndex, datasetIndex + 1, pyramid);
            }

            if (stream)
                image.SetZarrTiffSource(source);

            return image;
        }

        internal static bool SupportsTiledExport(ResolutionLevelNode level)
        {
            if (level.DataType.ToLowerInvariant() is not ("uint8" or "uint16"))
                return false;

            var axes = level.EffectiveAxes;
            int x = Array.FindIndex(axes, axis => axis.Name.Equals("x", StringComparison.OrdinalIgnoreCase));
            int y = Array.FindIndex(axes, axis => axis.Name.Equals("y", StringComparison.OrdinalIgnoreCase));
            return y >= 0 && x > y && axes.Select((axis, index) => (Name: axis.Name.ToLowerInvariant(), Length: level.Shape[index]))
                .All(axis => (axis.Name is "x" or "y" or "z" or "c" or "t") || axis.Length == 1);
        }

        public static async Task<BioImage> ToBioImageAsync(
            this MultiscaleNode multiscale,
            int multiscaleIndex = 0,
            int datasetIndex = 0,
            string? id = null,
            CancellationToken ct = default)
        {
            var level = await multiscale.OpenResolutionLevelAsync(multiscaleIndex, datasetIndex, ct).ConfigureAwait(false);
            return await level.ToBioImageAsync(id, ct).ConfigureAwait(false);
        }

        public static Task<BioImage> ToBioImageAsync(
            this ResolutionLevelNode level,
            string? id = null,
            CancellationToken ct = default) => ReadLevelAsync(level, id, null, null, ct);

        private static async Task<BioImage> ReadLevelAsync(ResolutionLevelNode level, string? id,
            CameraFieldSource? field, CameraZarrMetadata? camera, CancellationToken ct, bool loadPixels = true)
        {
            var axes = level.EffectiveAxes;
            var shape = level.Shape;
            string dataType = level.DataType.ToLowerInvariant();

            int sizeZ = GetAxisSize(axes, shape, "z", 1);
            int sizeT = GetAxisSize(axes, shape, "t", 1);
            int channelCount = GetAxisSize(axes, shape, "c", 1);
            int samples = camera?.SamplesPerChannel ?? (channelCount == 3 && (dataType is "uint8" or "uint16") ? 3 : 1);
            bool isRgb = samples == 3;
            int logicalChannels = Math.Max(1, channelCount / samples);
            int bitsPerSample = GetBitsPerSample(dataType);
            APixelFormat pixelFormat = GetPixelFormat(dataType, isRgb);

            string imageId = string.IsNullOrWhiteSpace(id) ? "zarr.ome.zarr" : id;
            var bio = new BioImage(imageId);
            bio.ZarrTimeIncrementSeconds = ReadTimeIncrementSeconds(level);
            bio.frameInterval = bio.ZarrTimeIncrementSeconds ?? 0;
            bio.ID = imageId;
            bio.Filename = imageId;
            bio.file = imageId;
            bio.littleEndian = BitConverter.IsLittleEndian;
            bio.Coordinate = new ZCT(0, 0, 0);

            var samplePlane = loadPixels ? await level.ReadPlaneAsync(t: 0, c: 0, z: 0, ct: ct).ConfigureAwait(false) : null;
            int sizeX = samplePlane?.Width ?? GetAxisSize(axes, shape, "x", 0);
            int sizeY = samplePlane?.Height ?? GetAxisSize(axes, shape, "y", 0);

            bio.Resolutions.Add(CreateResolution(level, sizeX, sizeY, pixelFormat));

            for (int c = 0; c < logicalChannels; c++)
            {
                var channel = new Channel(c, bitsPerSample, samples);
                if (camera?.ChannelNames[c] is { Length: > 0 } name)
                    channel.Name = name;
                bio.Channels.Add(channel);
            }

            if (field != null || camera != null)
                bio.SetZarrCameraField(field?.WithCalibration(CalibratedPixelSizes(level)), camera);

            if (!loadPixels)
            {
                bio.SetZarrTiffDimensions(sizeZ, logicalChannels, sizeT);
                return bio;
            }

            if (isRgb)
            {
                for (int t = 0; t < sizeT; t++)
                {
                    for (int z = 0; z < sizeZ; z++)
                    for (int c = 0; c < logicalChannels; c++)
                    {
                        int firstSample = c * samples;
                        PlaneResult red = (t == 0 && z == 0 && c == 0)
                            ? samplePlane!
                            : await level.ReadPlaneAsync(t: t, c: firstSample, z: z, ct: ct).ConfigureAwait(false);
                        PlaneResult green = await level.ReadPlaneAsync(t: t, c: firstSample + 1, z: z, ct: ct).ConfigureAwait(false);
                        PlaneResult blue = await level.ReadPlaneAsync(t: t, c: firstSample + 2, z: z, ct: ct).ConfigureAwait(false);

                        byte[] bytes = InterleaveRgbPlanes(red, green, blue, dataType);
                        var bitmap = new Bitmap(
                            bio.ID,
                            red.Width,
                            red.Height,
                            pixelFormat,
                            bytes,
                            new ZCT(z, c, t),
                            bio.Buffers.Count,
                            null,
                            bio.littleEndian,
                            true);

                        TrySeedStats(bitmap);
                        bio.Buffers.Add(bitmap);
                    }
                }
            }
            else
            {
                for (int t = 0; t < sizeT; t++)
                {
                    for (int z = 0; z < sizeZ; z++)
                    {
                        for (int c = 0; c < logicalChannels; c++)
                        {
                            int cIndex = channelCount > 1 ? c : 0;
                            PlaneResult plane = (t == 0 && z == 0 && cIndex == 0)
                                ? samplePlane!
                                : await level.ReadPlaneAsync(t: t, c: cIndex, z: z, ct: ct).ConfigureAwait(false);

                            var bitmap = new Bitmap(
                                bio.ID,
                                plane.Width,
                                plane.Height,
                                pixelFormat,
                                plane.Data,
                                new ZCT(z, c, t),
                                bio.Buffers.Count,
                                null,
                                bio.littleEndian,
                                true);

                            TrySeedStats(bitmap);
                            bio.Buffers.Add(bitmap);
                        }
                    }
                }
            }

            bio.UpdateCoords(sizeZ, logicalChannels, sizeT, BioImage.Order.CZT);
            bio.StackOrder = BioImage.Order.ZCT;
            bio.Volume = new VolumeD(
                new Point3D(bio.StageSizeX, bio.StageSizeY, bio.StageSizeZ),
                new Point3D(bio.PhysicalSizeX * bio.SizeX, bio.PhysicalSizeY * bio.SizeY, bio.PhysicalSizeZ * bio.SizeZ));

            BioImage.AutoThreshold(bio, false);
            if (bio.bitsPerPixel > 8)
                bio.StackThreshold(true);
            else
                bio.StackThreshold(false);

            Images.AddImage(bio);
            return bio;
        }

        private static int GetAxisSize(
            AxisMetadata[] axes,
            long[] shape,
            string axisName,
            int fallback)
        {
            for (int i = 0; i < axes.Length; i++)
            {
                if (axes[i].Name.Equals(axisName, StringComparison.OrdinalIgnoreCase))
                    return (int)shape[i];
            }

            return fallback;
        }

        private static int GetBitsPerSample(string dataType)
        {
            return dataType switch
            {
                "uint8" => 8,
                "uint16" => 16,
                "uint32" => 32,
                "int32" => 32,
                "float32" => 32,
                _ => throw new NotSupportedException($"Unsupported Zarr data type '{dataType}'.")
            };
        }

        private static APixelFormat GetPixelFormat(string dataType, bool isRgb)
        {
            return dataType switch
            {
                "uint8" => isRgb ? APixelFormat.Format24bppRgb : APixelFormat.Format8bppIndexed,
                "uint16" => isRgb ? APixelFormat.Format48bppRgb : APixelFormat.Format16bppGrayScale,
                "uint32" => APixelFormat.UInt,
                "int32" => APixelFormat.Int,
                "float32" => APixelFormat.Float,
                _ => throw new NotSupportedException($"Unsupported Zarr data type '{dataType}'.")
            };
        }

        internal static Resolution CreateResolution(ResolutionLevelNode level, int sizeX, int sizeY, APixelFormat pixelFormat)
        {
            var x = ReadSpatialAxis(level, "x");
            var y = ReadSpatialAxis(level, "y");
            var z = ReadSpatialAxis(level, "z");
            return new Resolution(sizeX, sizeY, pixelFormat, x.Scale, y.Scale, z.Scale, x.Origin, y.Origin, z.Origin);
        }

        internal static double? ReadTimeIncrementSeconds(ResolutionLevelNode level)
        {
            int index = Array.FindIndex(level.EffectiveAxes, axis =>
                string.Equals(axis.Name, "t", StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return null;

            double secondsPerUnit = SecondsPerTimeUnit(level.EffectiveAxes[index].Unit);
            double seconds = ScaleAt(level.Dataset.CoordinateTransformations) *
                ScaleAt(level.Multiscale.CoordinateTransformations) * secondsPerUnit;
            return seconds is > 0 and < double.PositiveInfinity ? seconds : null;

            double ScaleAt(CoordinateTransformation[]? transforms)
            {
                var transform = transforms?.FirstOrDefault(candidate => candidate.Type == "scale");
                if (transform == null)
                    return 1;
                return transform.Scale is { } factors && index < factors.Length ? factors[index] : double.NaN;
            }
        }

        internal static double SecondsPerTimeUnit(string? unit) => unit?.Trim() switch
        {
            "s" or "sec" or "second" or "seconds" => 1,
            "ms" or "msec" or "millisecond" or "milliseconds" => 0.001,
            "µs" or "μs" or "us" or "microsecond" or "microseconds" => 0.000001,
            "ns" or "nanosecond" or "nanoseconds" => 0.000000001,
            "min" or "minute" or "minutes" => 60,
            "h" or "hour" or "hours" => 3600,
            "d" or "day" or "days" => 86_400,
            _ => double.NaN
        };

        internal static (double? X, double? Y, double? Z) CalibratedPixelSizes(ResolutionLevelNode level)
        {
            return (MicronSize("x"), MicronSize("y"), MicronSize("z"));

            double? MicronSize(string axis)
            {
                var size = ReadSpatialAxis(level, axis);
                return size.IsCalibrated ? size.Scale : null;
            }
        }

        internal static PyramidPixelCalibration? ReadPyramidCalibration(
            IEnumerable<ResolutionLevelNode> reducedLevels)
        {
            var sizes = new Dictionary<int, PyramidPixelCalibration.Level>();
            int index = 0;
            foreach (var level in reducedLevels)
            {
                index++;
                var (x, y, z) = CalibratedPixelSizes(level);
                var size = new PyramidPixelCalibration.Level(
                    GetAxisSize(level.EffectiveAxes, level.Shape, "x", 0),
                    GetAxisSize(level.EffectiveAxes, level.Shape, "y", 0), x, y, z);
                if (size.HasCalibration)
                    sizes.Add(index, size);
            }
            return sizes.Count > 0 ? new PyramidPixelCalibration(sizes) : null;
        }

        private static (double Scale, double Origin, bool IsCalibrated) ReadSpatialAxis(ResolutionLevelNode level, string name)
        {
            int index = Array.FindIndex(level.EffectiveAxes, axis =>
                string.Equals(axis.Name, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return (1, 0, false);

            var transforms = (level.Dataset.CoordinateTransformations ?? [])
                .Concat(level.Multiscale.CoordinateTransformations ?? []);
            double scale = 1;
            double origin = 0;
            foreach (var transform in transforms)
            {
                if (transform.Type == "scale" && transform.Scale is { } factors && index < factors.Length &&
                    factors[index] > 0 && double.IsFinite(factors[index]))
                {
                    scale *= factors[index];
                    origin *= factors[index];
                }
                else if (transform.Type == "translation" && transform.Translation is { } offsets &&
                    index < offsets.Length && double.IsFinite(offsets[index]))
                {
                    origin += offsets[index];
                }
            }
            double? unit = MicrometersPerSpatialUnit(level.EffectiveAxes[index].Unit);
            scale *= unit ?? 1;
            origin *= unit ?? 1;
            bool validScale = double.IsFinite(scale) && scale > 0;
            return (validScale ? scale : 1, double.IsFinite(origin) ? origin : 0, unit.HasValue && validScale);
        }

        internal static double? MicrometersPerSpatialUnit(string? unit) => unit?.Trim() switch
        {
            "yoctometer" => 1e-18,
            "zeptometer" => 1e-15,
            "attometer" => 1e-12,
            "femtometer" => 1e-9,
            "picometer" or "pm" => 1e-6,
            "angstrom" or "Å" => 1e-4,
            "nanometer" or "nm" => 1e-3,
            "micrometer" or "micron" or "microns" or "µm" or "μm" or "um" => 1,
            "millimeter" or "mm" => 1e3,
            "centimeter" or "cm" => 1e4,
            "decimeter" or "dm" => 1e5,
            "meter" or "m" => 1e6,
            "hectometer" => 1e8,
            "kilometer" or "km" => 1e9,
            "megameter" => 1e12,
            "gigameter" => 1e15,
            "terameter" => 1e18,
            "petameter" => 1e21,
            "exameter" => 1e24,
            "zettameter" => 1e27,
            "yottameter" => 1e30,
            "inch" or "in" => 25_400,
            "foot" or "ft" => 304_800,
            "yard" or "yd" => 914_400,
            "mile" or "mi" => 1_609_344_000,
            "parsec" or "pc" => 3.0856775814913673e22,
            _ => null
        };

        private static byte[] InterleaveRgbPlanes(
            PlaneResult red,
            PlaneResult green,
            PlaneResult blue,
            string dataType)
        {
            int bytesPerSample = dataType == "uint16" ? 2 : 1;
            int pixelCount = Math.Min(red.Data.Length, Math.Min(green.Data.Length, blue.Data.Length)) / bytesPerSample;
            byte[] output = new byte[pixelCount * bytesPerSample * 3];

            if (bytesPerSample == 1)
            {
                for (int i = 0; i < pixelCount; i++)
                {
                    int d = i * 3;
                    output[d + 0] = blue.Data[i];
                    output[d + 1] = green.Data[i];
                    output[d + 2] = red.Data[i];
                }
            }
            else
            {
                for (int i = 0; i < pixelCount; i++)
                {
                    int s = i * 2;
                    int d = i * 6;
                    output[d + 0] = blue.Data[s + 0];
                    output[d + 1] = blue.Data[s + 1];
                    output[d + 2] = green.Data[s + 0];
                    output[d + 3] = green.Data[s + 1];
                    output[d + 4] = red.Data[s + 0];
                    output[d + 5] = red.Data[s + 1];
                }
            }

            return output;
        }

        private static void TrySeedStats(Bitmap bitmap)
        {
            try
            {
                bitmap.Stats = Statistics.FromBytes(bitmap);
            }
            catch
            {
            }
        }
    }
}

