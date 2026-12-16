using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using loci.common;
using loci.formats.tiff;

namespace BioLib;

internal static class CameraAcquisitionTime
{
    internal static DateTimeOffset? ReadZarr(JsonElement? attributes)
    {
        if (attributes is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("bioimager", out JsonElement camera) || camera.ValueKind != JsonValueKind.Object ||
            !camera.TryGetProperty("acquisitionStartUtc", out JsonElement start) || start.ValueKind != JsonValueKind.String)
            return null;

        return Parse(start.GetString());
    }

    internal static DateTimeOffset? ReadTiff(string path, int series, string? imageId)
    {
        try
        {
            var root = ReadOmeDocument(path)?.Root;
            if (root?.Name.LocalName != "OME")
                return null;

            XNamespace ns = root.Name.Namespace;
            var images = root.Elements(ns + "Image");
            var image = imageId == null ? images.ElementAtOrDefault(series)
                : images.FirstOrDefault(image => (string?)image.Attribute("ID") == imageId);
            return Parse((string?)image?.Element(ns + "AcquisitionDate"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or java.io.IOException)
        {
            return null;
        }
    }

    internal static void WriteOmeTiff(string path, IReadOnlyList<DateTimeOffset?> starts)
    {
        var document = ReadOmeDocument(path);
        var root = document?.Root;
        if (root?.Name.LocalName != "OME")
            throw new InvalidDataException("The saved TIFF has no OME metadata for its acquisition dates.");

        XNamespace ns = root.Name.Namespace;
        var images = root.Elements(ns + "Image").ToArray();
        if (images.Length != starts.Count)
            throw new InvalidDataException("The saved TIFF does not have an OME image for each acquisition.");

        for (int series = 0; series < images.Length; series++)
        {
            if (starts[series] is not { } start)
                continue;

            string utc = start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            var image = images[series];
            if (image.Element(ns + "AcquisitionDate") is { } date)
                date.Value = utc;
            else
                image.AddFirst(new XElement(ns + "AcquisitionDate", utc));
        }

        // The TIFF writer reparses OME dates and limits them to milliseconds before closing.
        string description = document!.Declaration?.ToString() + document.ToString(SaveOptions.DisableFormatting);
        var input = new RandomAccessInputStream(path);
        try
        {
            var saver = new TiffSaver(path);
            try { saver.overwriteComment(input, description); }
            finally { saver.close(); }
        }
        finally
        {
            input.close();
        }
    }

    private static XDocument? ReadOmeDocument(string path)
    {
        var input = new RandomAccessInputStream(path);
        try
        {
            string? description = new TiffParser(input).getComment();
            return string.IsNullOrEmpty(description) ? null
                : XDocument.Parse(description.TrimEnd('\0'), LoadOptions.PreserveWhitespace);
        }
        finally
        {
            input.close();
        }
    }

    private static DateTimeOffset? Parse(string? input)
    {
        string? value = input?.Trim();
        if (string.IsNullOrEmpty(value) || !value.Contains('T'))
            return null;

        bool explicitZone = value.EndsWith('Z') || (value.Length > 6 && value[^6] is '+' or '-' && value[^3] == ':');
        return explicitZone && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal,
            out var start) ? start : null;
    }

}
