extern alias FijiNet;

using AForge;
using AForge.Imaging;
using AForge.Imaging.Filters;
using BioLib;
using BitMiracle.LibTiff.Classic;
using BruTile;
using BruTile.Extensions;
using Cairo;
using CSScripting;
using Gdk;
using Gtk;
using loci.common.services;
using loci.formats;
using loci.formats.@in;
using loci.formats.meta;
using loci.formats.services;
using NetVips;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using ome;
using ome.units.quantity;
using ome.util;
using ome.xml.model.primitives;
using omero.model;
using OpenSlideGTK;
using Pango;
using SkiaSharp;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ZarrNET;
using ZarrNET.Core;              // OmeZarrReader, MultiscaleNode
using ZarrNET.Core.Helpers;
using ZarrNET.Core.Nodes;
using ZarrNET.Core.OmeZarr;
using ZarrNET.Core.OmeZarr.Coordinates;
using ZarrNET.Core.OmeZarr.Metadata;
using ZarrNET.Core.OmeZarr.Nodes;
using Bitmap = AForge.Bitmap;
using Channel = AForge.Channel;
using Color = AForge.Color;
using Context = Cairo.Context;
using Path = System.IO.Path;
using PixelFormat = AForge.PixelFormat;
using Point = AForge.Point;
using PointD = AForge.PointD;
using Rectangle = AForge.Rectangle;
using ZCT = AForge.ZCT;

namespace BioLib
{
    /* A class declaration. */
    public static class Images
    {
        public static List<BioImage> images = new List<BioImage>();

        /// 
        /// @param ids The id of the image you want to get.
        public static BioImage GetImage(string ids)
        {
            ids = ids.Replace("\\", "/");
            for (int i = 0; i < images.Count; i++)
            {
                if (images[i].ID.Contains(System.IO.Path.GetFileName(ids)) || images[i].Filename == System.IO.Path.GetFileName(ids))
                    return images[i];
            }
            return null;
        }
        /// It adds an image to the list of images
        /// 
        /// @param BioImage A class that contains the image data and other information.
        public static void AddImage(BioImage im)
        {
            if (images.Contains(im))
                return;
            foreach (var item in Images.images)
            {
                // A derived name such as sample-2.svs must not be mistaken for
                // sample.svs. Only the exact same displayed name is already
                // registered; numeric siblings are separate command results.
                if (string.Equals(im.Filename, item.Filename, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            im.Filename = im.Filename.Split(' ')[0];
            images.Add(im);
        }

        private static (string BaseName, int Number) SplitNumericImageName(string value)
        {
            string stem = RemoveExtensions(Path.GetFileName(value));
            int separator = stem.LastIndexOf('-');
            if (separator > 0 &&
                separator < stem.Length - 1 &&
                int.TryParse(stem.Substring(separator + 1), out int number) &&
                number >= 2)
            {
                return (stem.Substring(0, separator), number);
            }

            return (stem, 1);
        }
        /// It takes a string as an argument, and returns the number of times that string appears in the
        /// list of images
        /// 
        /// @param s The name of the image
        /// 
        /// @return The number of images that contain the name of the image.
        public static int GetImageCountByName(string s)
        {
            int i = 0;
            var requested = SplitNumericImageName(s);
            for (int im = 0; im < images.Count; im++)
            {
                string candidateName = string.IsNullOrWhiteSpace(images[im].Filename)
                    ? images[im].ID
                    : images[im].Filename;
                var candidate = SplitNumericImageName(candidateName);
                if (string.Equals(candidate.BaseName, requested.BaseName, StringComparison.OrdinalIgnoreCase))
                    i++;
            }
            return i;
        }
        /// <summary>
        /// Removes extensions from filename including multiple extensions like .ome.tif.
        /// </summary>
        /// <param name="file"></param>
        /// <returns></returns>
        public static string RemoveExtensions(string file)
        {
            return System.IO.Path.GetFileNameWithoutExtension(System.IO.Path.GetFileNameWithoutExtension(file));
        }
        /// <summary>
        /// Return extensions of a file including multiple extensions like .ome.tif.
        /// </summary>
        /// <param name="file"></param>
        /// <returns></returns>
        public static string GetExtensions(string file)
        {
            string[] ex = file.Split(".");
            if (ex.Length == 1)
                return "." + ex[0];
            else
            if (ex.Length > 2)
                return "." + ex[ex.Length - 2] + "." + ex[ex.Length - 1];
            else
                return "." + ex.Last();
        }

        /// <summary>
        /// Get a unique image name from a string.
        /// </summary>
        /// <param name="s"></param>
        /// <returns></returns>
        public static string GetImageName(string s)
        {
            string fileName = Path.GetFileName(s);
            var requested = SplitNumericImageName(fileName);
            string ext = GetExtensions(s);
            int highestNumber = 0;

            foreach (BioImage image in images)
            {
                string candidateName = string.IsNullOrWhiteSpace(image.Filename)
                    ? image.ID
                    : image.Filename;
                var candidate = SplitNumericImageName(candidateName);
                string candidateExtension = GetExtensions(candidateName);
                if (string.Equals(candidate.BaseName, requested.BaseName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(candidateExtension, ext, StringComparison.OrdinalIgnoreCase))
                {
                    highestNumber = Math.Max(highestNumber, candidate.Number);
                }
            }

            if (highestNumber == 0)
            {
                // A derived image may not yet be in the global registry (for
                // example while a command is still being assembled). Continue
                // an explicit numeric chain instead of reusing sample-2.svs.
                if (requested.Number >= 2)
                    return requested.BaseName + "-" + (requested.Number + 1) + ext;
                return fileName;
            }

            int nextNumber = Math.Max(highestNumber, requested.Number) + 1;
            return requested.BaseName + "-" + nextNumber + ext;
        }
        /// This function removes an image from the table
        /// 
        /// @param BioImage This is the image that you want to remove.
        public static void RemoveImage(BioImage im)
        {
            RemoveImage(im.Filename);
        }
        /// It removes an image from the table
        /// 
        /// @param id The id of the image to remove.
        /// 
        /// @return The image is being returned.
        public static void RemoveImage(string id)
        {
            BioImage im = GetImage(id);
            if (im == null)
                return;
            images.Remove(im);
            im.Dispose();
        }
        /// It updates an image from the table
        /// 
        /// @param id The id of the image to update.
        /// @param im The BioImage to update with.
        /// @return The image is being returned.
        public static void UpdateImage(BioImage im)
        {
            for (int i = 0; i < images.Count; i++)
            {
                if (images[i].ID == im.ID)
                {
                    images[i] = im;
                    return;
                }
            }
        }
    }

    /* A struct that is used to store the resolution of an image. */
    public struct Resolution
    {
        int x;
        int y;
        PixelFormat format;
        double px, py, pz, sx, sy, sz;
        public int SizeX
        {
            get { return x; }
            set { x = value; }
        }
        public int SizeY
        {
            get { return y; }
            set { y = value; }
        }
        public double PhysicalSizeX
        {
            get { return px; }
            set { px = value; }
        }
        public double PhysicalSizeY
        {
            get { return py; }
            set { py = value; }
        }
        public double PhysicalSizeZ
        {
            get { return pz; }
            set { pz = value; }
        }
        public double StageSizeX
        {
            get { return sx; }
            set { sx = value; }
        }
        public double StageSizeY
        {
            get { return sy; }
            set { sy = value; }
        }
        public double StageSizeZ
        {
            get { return sz; }
            set { sz = value; }
        }
        public double VolumeWidth
        {
            get
            {
                return PhysicalSizeX * SizeX;
            }
        }
        public double VolumeHeight
        {
            get
            {
                return PhysicalSizeY * SizeY;
            }
        }
        public PixelFormat PixelFormat
        {
            get { return format; }
            set { format = value; }
        }
        public int RGBChannelsCount
        {
            get
            {
                if (PixelFormat == PixelFormat.Format8bppIndexed || PixelFormat == PixelFormat.Format16bppGrayScale)
                    return 1;
                else if (PixelFormat == PixelFormat.Format24bppRgb || PixelFormat == PixelFormat.Format48bppRgb)
                    return 3;
                else
                    return 4;
            }
        }
        public long SizeInBytes
        {
            get
            {
                if (format == PixelFormat.Format8bppIndexed)
                    return (long)y * (long)x;
                else if (format == PixelFormat.Format16bppGrayScale)
                    return (long)y * (long)x * 2;
                else if (format == PixelFormat.Format24bppRgb)
                    return (long)y * (long)x * 3;
                else if (format == PixelFormat.Format32bppRgb || format == PixelFormat.Format32bppArgb)
                    return (long)y * (long)x * 4;
                else if (format == PixelFormat.Format48bppRgb || format == PixelFormat.Format48bppRgb)
                    return (long)y * (long)x * 6;
                throw new NotSupportedException(format + " is not supported.");
            }
        }
        public Resolution(int w, int h, int omePx, int bitsPerPixel, double physX, double physY, double physZ, double stageX, double stageY, double stageZ)
        {
            x = w;
            y = h;
            sx = stageX;
            sy = stageY;
            sz = stageZ;
            format = BioImage.GetPixelFormat(omePx, bitsPerPixel);
            px = physX;
            py = physY;
            pz = physZ;
        }
        public Resolution(int w, int h, PixelFormat f, double physX, double physY, double physZ, double stageX, double stageY, double stageZ)
        {
            x = w;
            y = h;
            format = f;
            sx = stageX;
            sy = stageY;
            sz = stageZ;
            px = physX;
            py = physY;
            pz = physZ;
        }
        public Resolution Copy()
        {
            return new Resolution(x, y, format, px, py, pz, sx, sy, sz);
        }
        public override string ToString()
        {
            return "new Resolution(" + SizeX + "," + SizeY + "," + format + "," + PhysicalSizeX + "," + PhysicalSizeY + "," + PhysicalSizeZ + "," + StageSizeX + "," + StageSizeY + "," + StageSizeZ + ");";
        }
    }
    public class Cell
    {
        public List<ROI> ROIs = new List<ROI>();

        public int Depth
        {
            get { return ROIs.Count; }
        }
        public VolumeD Volume
        {
            get; set;
        }
        public Cell(ROI first)
        {
            ROIs.Add(first);
        }
        public Cell FromROIs(ROI first, ROI[] rois)
        {
            if (first == null)
                throw new ArgumentNullException(nameof(first), "First ROI cannot be null.");

            if (rois == null || rois.Length == 0)
                throw new ArgumentNullException(nameof(rois), "ROIs array cannot be null or empty.");

            // Create the cell using the first ROI
            var cell = new Cell(first);

            // Maintain a set of unused ROIs
            var unusedROIs = new List<ROI>(rois);

            for (int i = 0; i < rois.Length; i++)
            {
                ROI r = rois[i];
                if (r.BoundingBox.IntersectsWith(first.GetCenter()))
                {

                }
            }

            return cell;
        }
    }

    /* It's a class that holds a string, an IFilter, and a Type */
    public class Filt
    {
        /* Defining an enum. */
        public enum Type
        {
            Base = 0,
            Base2 = 1,
            InPlace = 2,
            InPlace2 = 3,
            InPlacePartial = 4,
            Resize = 5,
            Rotate = 6,
            Transformation = 7,
            Copy = 8
        }
        public string name;
        public IFilter filt;
        public Type type;
        public Filt(string s, IFilter f, Type t)
        {
            name = s;
            filt = f;
            type = t;
        }
    }
    public static class Filters
    {
        public static int[,] indexs;
        /// It takes a string as an argument and returns a filter object
        /// 
        /// @param name The name of the filter.
        /// 
        /// @return The value of the key "name" in the dictionary "filters"
        public static Filt GetFilter(string name)
        {
            foreach (Filt item in filters)
            {
                if (item.name == name)
                    return item;
            }
            return null;
        }
        /// It returns a filter from the filters dictionary, using the indexs array to find the index of
        /// the filter in the dictionary
        /// 
        /// @param type The type of filter you want to get.
        /// @param index The index of the filter in the list of filters.
        /// 
        /// @return The value of the filter at the index of the type and index.
        public static Filt GetFilter(int type, int index)
        {
            return filters[indexs[type, index]];
        }
        public static List<Filt> filters = new List<Filt>();
        /// It takes an image, applies a filter to it, and returns the filtered image
        /// 
        /// @param id The id of the image to apply the filter to.
        /// @param name The name of the filter.
        /// @param inPlace If true, the image will be modified in place. If false, a new image will be
        /// created.
        /// 
        /// @return The image that was filtered.
        public static BioImage Base(string id, string name, bool inPlace)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseFilter fi = (BaseFilter)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    Bitmap bm = fi.Apply(img.Buffers[i]);
                    img.Buffers[i] = bm;
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// It takes two images, applies a filter to the first image, and then applies the second image
        /// to the first image
        /// 
        /// @param id the image id
        /// @param id2 The image to be filtered
        /// @param name The name of the filter.
        /// @param inPlace If true, the image will be modified in place. If false, a new image will be
        /// created.
        /// 
        /// @return The image that was filtered.
        public static BioImage Base2(string id, string id2, string name, bool inPlace)
        {
            BioImage c2 = Images.GetImage(id);
            BioImage img = Images.GetImage(id2);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseFilter2 fi = (BaseFilter2)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    fi.OverlayImage = c2.Buffers[i];
                    img.Buffers[i] = fi.Apply(img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
                return img;
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// It takes an image, applies a filter to it, and returns the image
        /// 
        /// @param id The id of the image to apply the filter to.
        /// @param name The name of the filter
        /// @param inPlace If true, the image will be modified in place. If false, a copy of the image
        /// will be created and modified.
        /// 
        /// @return The image that was passed in.
        public static BioImage InPlace(string id, string name, bool inPlace)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseInPlaceFilter fi = (BaseInPlaceFilter)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    img.Buffers[i] = fi.Apply((Bitmap)img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
                return img;
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// This function takes an image, applies a filter to it, and returns the filtered image
        /// 
        /// @param id the image id
        /// @param id2 the image to be filtered
        /// @param name The name of the filter
        /// @param inPlace true or false
        /// 
        /// @return The image that was passed in.
        public static BioImage InPlace2(string id, string id2, string name, bool inPlace)
        {
            BioImage c2 = Images.GetImage(id);
            BioImage img = Images.GetImage(id2);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseInPlaceFilter2 fi = (BaseInPlaceFilter2)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    fi.OverlayImage = c2.Buffers[i];
                    img.Buffers[i] = fi.Apply(img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
                return img;
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// It takes an image, applies a filter to it, and returns the filtered image
        /// 
        /// @param id the id of the image to be filtered
        /// @param name The name of the filter
        /// @param inPlace If true, the image is modified in place. If false, a copy of the image is
        /// created and modified.
        /// 
        /// @return The image that was passed in.
        public static BioImage InPlacePartial(string id, string name, bool inPlace)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseInPlacePartialFilter fi = (BaseInPlacePartialFilter)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    img.Buffers[i] = fi.Apply(img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
                return img;
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// This function takes an image, resizes it, and returns the resized image
        /// 
        /// @param id the id of the image to be resized
        /// @param name The name of the filter to use.
        /// @param inPlace If true, the image will be modified in place. If false, a new image will be
        /// created.
        /// @param w width
        /// @param h height
        /// 
        /// @return The image that was resized.
        public static BioImage Resize(string id, string name, bool inPlace, int w, int h)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseResizeFilter fi = (BaseResizeFilter)f.filt;
                fi.NewHeight = h;
                fi.NewWidth = w;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    img.Buffers[i] = fi.Apply(img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// It takes an image, rotates it, and returns the rotated image
        /// 
        /// @param id the id of the image to be rotated
        /// @param name The name of the filter
        /// @param inPlace whether to apply the filter to the original image or to a copy of it
        /// @param angle the angle to rotate the image
        /// @param a alpha
        /// @param r red
        /// @param g the image to be rotated
        /// @param b blue
        /// 
        /// @return The image that was rotated.
        public static BioImage Rotate(string id, string name, bool inPlace, float angle, int a, int r, int g, int b)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(Images.GetImage(id));
            try
            {
                Filt f = GetFilter(name);
                BaseRotateFilter fi = (BaseRotateFilter)f.filt;
                fi.Angle = angle;
                fi.FillColor = Color.FromArgb(a, r, g, b);
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    img.Buffers[i] = fi.Apply(img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;

        }
        /// This function takes an image, applies a transformation filter to it, and returns the
        /// transformed image
        /// 
        /// @param id the id of the image to be transformed
        /// @param name The name of the filter.
        /// @param inPlace If true, the image will be modified in place. If false, a new image will be
        /// created.
        /// @param angle the angle of rotation
        /// 
        /// @return The image that was transformed.
        public static BioImage Transformation(string id, string name, bool inPlace, float angle)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseTransformationFilter fi = (BaseTransformationFilter)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    img.Buffers[i] = fi.Apply(img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// It takes an image, applies a filter to it, and returns the filtered image
        /// 
        /// @param id the id of the image to be filtered
        /// @param name The name of the filter to apply
        /// @param inPlace If true, the image will be modified in place. If false, a copy of the image
        /// will be created and the copy will be modified.
        /// 
        /// @return The image that was copied.
        public static BioImage Copy(string id, string name, bool inPlace)
        {
            BioImage img = Images.GetImage(id);
            if (!inPlace)
                img = BioImage.Copy(img);
            try
            {
                Filt f = GetFilter(name);
                BaseUsingCopyPartialFilter fi = (BaseUsingCopyPartialFilter)f.filt;
                for (int i = 0; i < img.Buffers.Count; i++)
                {
                    img.Buffers[i] = fi.Apply((Bitmap)img.Buffers[i]);
                }
                if (!inPlace)
                {
                    Images.AddImage(img);
                }
            }
            catch (Exception e)
            {
                MessageDialog dialog = new MessageDialog(null, DialogFlags.Modal, MessageType.Info, ButtonsType.Ok, e.Message);
                dialog.Show();
            }
            return img;
        }
        /// It takes an image, crops it, and returns the cropped image
        /// 
        /// @param id the id of the image to crop
        /// @param x x coordinate of the top left corner of the rectangle
        /// @param y y-coordinate of the top-left corner of the rectangle
        /// @param w width
        /// @param h height
        /// 
        /// @return The cropped image.
        public static BioImage Crop(string id, double x, double y, double w, double h)
        {
            BioImage c = Images.GetImage(id);
            RectangleF r = c.ToImageSpace(new RectangleD(x, y, w, h));
            Rectangle rec = new Rectangle((int)r.X, (int)r.Y, (int)Math.Abs(r.Width), (int)Math.Abs(r.Height));
            BioImage img = BioImage.Copy(c, false);
            for (int i = 0; i < img.Buffers.Count; i++)
            {
                img.Buffers[i].Crop(rec);
            }
            BioImage.AutoThreshold(img, true);
            if (img.bitsPerPixel > 8)
                img.StackThreshold(true);
            else
                img.StackThreshold(false);
            return img;
        }
        /// This function takes a string and a rectangle and returns a BioImage
        /// 
        /// @param id the id of the image to crop
        /// @param RectangleD 
        /// 
        /// @return A BioImage object.
        public static BioImage Crop(string id, RectangleD r)
        {
            return Crop(id, r.X, r.Y, r.W, r.H);
        }

        /// It creates a dictionary of filters and their names
        public static void Init()
        {
            //Base Filters
            indexs = new int[9, 32];
            indexs[0, 0] = filters.Count;
            Filt f = new Filt("AdaptiveSmoothing", new AdaptiveSmoothing(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 1] = filters.Count;
            f = new Filt("BayerFilter", new BayerFilter(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 2] = filters.Count;
            f = new Filt("BayerFilterOptimized", new BayerFilterOptimized(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 3] = filters.Count;
            f = new Filt("BayerDithering", new BayerDithering(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 4] = filters.Count;
            f = new Filt("ConnectedComponentsLabeling", new ConnectedComponentsLabeling(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 5] = filters.Count;
            f = new Filt("ExtractChannel", new ExtractChannel(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 6] = filters.Count;
            f = new Filt("ExtractNormalizedRGBChannel", new ExtractNormalizedRGBChannel(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 7] = filters.Count;
            f = new Filt("Grayscale", new Grayscale(0.2125, 0.7154, 0.0721), Filt.Type.Base);
            filters.Add(f);
            //f = new Filt("TexturedFilter", new TexturedFilter());
            //filters.Add(f);
            indexs[0, 8] = filters.Count;
            f = new Filt("WaterWave", new WaterWave(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 9] = filters.Count;
            f = new Filt("YCbCrExtractChannel", new YCbCrExtractChannel(), Filt.Type.Base);
            filters.Add(f);
            indexs[0, 10] = filters.Count;
            //BaseFilter2

            f = new Filt("ThresholdedDifference", new ThresholdedDifference(), Filt.Type.Base2);
            filters.Add(f);
            indexs[1, 0] = filters.Count;
            f = new Filt("ThresholdedEuclideanDifference", new ThresholdedEuclideanDifference(), Filt.Type.Base2);
            filters.Add(f);
            indexs[1, 1] = filters.Count;

            //BaseInPlaceFilter
            indexs[2, 0] = filters.Count;
            f = new Filt("BackwardQuadrilateralTransformation", new BackwardQuadrilateralTransformation(), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 1] = filters.Count;
            f = new Filt("BlobsFiltering", new BlobsFiltering(), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 2] = filters.Count;
            f = new Filt("BottomHat", new BottomHat(), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 3] = filters.Count;
            f = new Filt("BradleyLocalThresholding", new BradleyLocalThresholding(), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 4] = filters.Count;
            f = new Filt("CanvasCrop", new CanvasCrop(new Rectangle(0, 0, 0, 0)), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 5] = filters.Count;
            f = new Filt("CanvasFill", new CanvasFill(new Rectangle(0, 0, 0, 0)), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 6] = filters.Count;
            f = new Filt("CanvasMove", new CanvasMove(new IntPoint()), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 7] = filters.Count;
            f = new Filt("FillHoles", new FillHoles(), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 8] = filters.Count;
            f = new Filt("FlatFieldCorrection", new FlatFieldCorrection(), Filt.Type.InPlace);
            filters.Add(f);
            indexs[2, 9] = filters.Count;
            f = new Filt("TopHat", new TopHat(), Filt.Type.InPlace);
            filters.Add(f);

            //BaseInPlaceFilter2
            indexs[3, 0] = filters.Count;
            f = new Filt("Add", new Add(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 1] = filters.Count;
            f = new Filt("Difference", new Difference(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 2] = filters.Count;
            f = new Filt("Intersect", new Intersect(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 3] = filters.Count;
            f = new Filt("Merge", new Merge(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 4] = filters.Count;
            f = new Filt("Morph", new Morph(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 5] = filters.Count;
            f = new Filt("MoveTowards", new MoveTowards(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 6] = filters.Count;
            f = new Filt("StereoAnaglyph", new StereoAnaglyph(), Filt.Type.InPlace2);
            filters.Add(f);
            indexs[3, 7] = filters.Count;
            f = new Filt("Subtract", new Subtract(), Filt.Type.InPlace2);
            filters.Add(f);
            //f = new Filt("Add", new TexturedMerge(), Filt.Type.InPlace2);
            //filters.Add(f);

            //BaseInPlacePartialFilter
            indexs[4, 0] = filters.Count;
            f = new Filt("AdditiveNoise", new AdditiveNoise(), Filt.Type.InPlacePartial);
            filters.Add(f);
            //f = new Filt("ApplyMask", new ApplyMask(), Filt.Type.InPlacePartial2);
            //filters.Add(f);
            indexs[4, 1] = filters.Count;
            f = new Filt("BrightnessCorrection", new BrightnessCorrection(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 2] = filters.Count;
            f = new Filt("ChannelFiltering", new ChannelFiltering(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 3] = filters.Count;
            f = new Filt("ColorFiltering", new ColorFiltering(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 4] = filters.Count;
            f = new Filt("ColorRemapping", new ColorRemapping(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 5] = filters.Count;
            f = new Filt("ContrastCorrection", new ContrastCorrection(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 6] = filters.Count;
            f = new Filt("ContrastStretch", new ContrastStretch(), Filt.Type.InPlacePartial);
            filters.Add(f);

            //f = new Filt("ErrorDiffusionDithering", new ErrorDiffusionDithering(), Filt.Type.InPlacePartial);
            //filters.Add(f);
            indexs[4, 7] = filters.Count;
            f = new Filt("EuclideanColorFiltering", new EuclideanColorFiltering(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 8] = filters.Count;
            f = new Filt("GammaCorrection", new GammaCorrection(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 9] = filters.Count;
            f = new Filt("HistogramEqualization", new HistogramEqualization(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 10] = filters.Count;
            f = new Filt("HorizontalRunLengthSmoothing", new HorizontalRunLengthSmoothing(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 11] = filters.Count;
            f = new Filt("HSLFiltering", new HSLFiltering(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 12] = filters.Count;
            f = new Filt("HueModifier", new HueModifier(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 13] = filters.Count;
            f = new Filt("Invert", new Invert(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 14] = filters.Count;
            f = new Filt("LevelsLinear", new LevelsLinear(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 15] = filters.Count;
            f = new Filt("LevelsLinear16bpp", new LevelsLinear16bpp(), Filt.Type.InPlacePartial);
            filters.Add(f);
            //indexs[4, 16] = 46;
            //f = new Filt("MaskedFilter", new MaskedFilter(), Filt.Type.InPlacePartial);
            //filters.Add(f);
            //f = new Filt("Mirror", new Mirror(), Filt.Type.InPlacePartial);
            //filters.Add(f);
            indexs[4, 16] = filters.Count;
            f = new Filt("OrderedDithering", new OrderedDithering(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 17] = filters.Count;
            f = new Filt("OtsuThreshold", new OtsuThreshold(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 19] = filters.Count;
            f = new Filt("Pixellate", new Pixellate(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 20] = filters.Count;
            f = new Filt("PointedColorFloodFill", new PointedColorFloodFill(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 21] = filters.Count;
            f = new Filt("PointedMeanFloodFill", new PointedMeanFloodFill(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 22] = filters.Count;
            f = new Filt("ReplaceChannel", new Invert(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 23] = filters.Count;
            f = new Filt("RotateChannels", new LevelsLinear(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 24] = filters.Count;
            f = new Filt("SaltAndPepperNoise", new LevelsLinear16bpp(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 25] = filters.Count;
            f = new Filt("SaturationCorrection", new SaturationCorrection(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 26] = filters.Count;
            f = new Filt("Sepia", new Sepia(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 26] = filters.Count;
            f = new Filt("SimplePosterization", new SimplePosterization(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 27] = filters.Count;
            f = new Filt("SISThreshold", new SISThreshold(), Filt.Type.InPlacePartial);
            filters.Add(f);
            //f = new Filt("Texturer", new Texturer(), Filt.Type.InPlacePartial);
            //filters.Add(f);
            //f = new Filt("Threshold", new Threshold(), Filt.Type.InPlacePartial);
            //filters.Add(f);
            indexs[4, 28] = filters.Count;
            f = new Filt("ThresholdWithCarry", new ThresholdWithCarry(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 29] = filters.Count;
            f = new Filt("VerticalRunLengthSmoothing", new VerticalRunLengthSmoothing(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 30] = filters.Count;
            f = new Filt("YCbCrFiltering", new YCbCrFiltering(), Filt.Type.InPlacePartial);
            filters.Add(f);
            indexs[4, 31] = filters.Count;
            f = new Filt("YCbCrLinear", new YCbCrLinear(), Filt.Type.InPlacePartial);
            filters.Add(f);
            //f = new Filt("YCbCrReplaceChannel", new YCbCrReplaceChannel(), Filt.Type.InPlacePartial);
            //filters.Add(f);

            //BaseResizeFilter
            indexs[5, 0] = filters.Count;
            f = new Filt("ResizeBicubic", new ResizeBicubic(0, 0), Filt.Type.Resize);
            filters.Add(f);
            indexs[5, 1] = filters.Count;
            f = new Filt("ResizeBilinear", new ResizeBilinear(0, 0), Filt.Type.Resize);
            filters.Add(f);
            indexs[5, 2] = filters.Count;
            f = new Filt("ResizeNearestNeighbor", new ResizeNearestNeighbor(0, 0), Filt.Type.Resize);
            filters.Add(f);

            //BaseRotateFilter
            indexs[6, 0] = filters.Count;
            f = new Filt("RotateBicubic", new RotateBicubic(0), Filt.Type.Rotate);
            filters.Add(f);
            indexs[6, 1] = filters.Count;
            f = new Filt("RotateBilinear", new RotateBilinear(0), Filt.Type.Rotate);
            filters.Add(f);
            indexs[6, 2] = filters.Count;
            f = new Filt("RotateNearestNeighbor", new RotateNearestNeighbor(0), Filt.Type.Rotate);
            filters.Add(f);

            //Transformation
            indexs[7, 0] = filters.Count;
            f = new Filt("Crop", new Crop(new Rectangle(0, 0, 0, 0)), Filt.Type.Transformation);
            filters.Add(f);
            indexs[7, 1] = filters.Count;
            f = new Filt("QuadrilateralTransformation", new QuadrilateralTransformation(), Filt.Type.Transformation);
            filters.Add(f);
            //f = new Filt("QuadrilateralTransformationBilinear", new QuadrilateralTransformationBilinear(), Filt.Type.Transformation);
            //filters.Add(f);
            //f = new Filt("QuadrilateralTransformationNearestNeighbor", new QuadrilateralTransformationNearestNeighbor(), Filt.Type.Transformation);
            //filters.Add(f);
            indexs[7, 2] = filters.Count;
            f = new Filt("Shrink", new Shrink(), Filt.Type.Transformation);
            filters.Add(f);
            indexs[7, 3] = filters.Count;
            f = new Filt("SimpleQuadrilateralTransformation", new SimpleQuadrilateralTransformation(), Filt.Type.Transformation);
            filters.Add(f);
            indexs[7, 4] = filters.Count;
            f = new Filt("TransformFromPolar", new TransformFromPolar(), Filt.Type.Transformation);
            filters.Add(f);
            indexs[7, 5] = filters.Count;
            f = new Filt("TransformToPolar", new TransformToPolar(), Filt.Type.Transformation);
            filters.Add(f);

            //BaseUsingCopyPartialFilter
            indexs[8, 0] = filters.Count;
            f = new Filt("BinaryDilatation3x3", new BinaryDilatation3x3(), Filt.Type.Copy);
            filters.Add(f);
            indexs[8, 1] = filters.Count;
            f = new Filt("BilateralSmoothing ", new BilateralSmoothing(), Filt.Type.Copy);
            filters.Add(f);
            indexs[8, 2] = filters.Count;
            f = new Filt("BinaryErosion3x3 ", new BinaryErosion3x3(), Filt.Type.Copy);
            filters.Add(f);

        }
    }
    public class ImageInfo
    {
        bool HasPhysicalXY = false;
        bool HasPhysicalXYZ = false;
        private double physicalSizeX = -1;
        private double physicalSizeY = -1;
        private double physicalSizeZ = -1;
        public double PhysicalSizeX
        {
            get { return physicalSizeX; }
            set
            {
                physicalSizeX = value;
                HasPhysicalXY = true;
            }
        }
        public double PhysicalSizeY
        {
            get { return physicalSizeY; }
            set
            {
                physicalSizeY = value;
                HasPhysicalXY = true;
            }
        }
        public double PhysicalSizeZ
        {
            get { return physicalSizeZ; }
            set
            {
                physicalSizeZ = value;
                HasPhysicalXYZ = true;
            }
        }

        bool HasStageXY = false;
        bool HasStageXYZ = false;
        public double stageSizeX = -1;
        public double stageSizeY = -1;
        public double stageSizeZ = -1;
        public double StageSizeX
        {
            get { return stageSizeX; }
            set
            {
                stageSizeX = value;
                HasStageXY = true;
            }
        }
        public double StageSizeY
        {
            get { return stageSizeY; }
            set
            {
                stageSizeY = value;
                HasStageXY = true;
            }
        }
        public double StageSizeZ
        {
            get { return stageSizeZ; }
            set
            {
                stageSizeZ = value;
                HasStageXYZ = true;
            }
        }

        private int series = 0;
        public int Series
        {
            get { return series; }
            set { series = value; }
        }

        /// Copy() is a function that copies the values of the ImageInfo class to a new ImageInfo class
        /// 
        /// @return A copy of the ImageInfo object.
        public ImageInfo Copy()
        {
            ImageInfo inf = new ImageInfo();
            inf.PhysicalSizeX = PhysicalSizeX;
            inf.PhysicalSizeY = PhysicalSizeY;
            inf.PhysicalSizeZ = PhysicalSizeZ;
            inf.StageSizeX = StageSizeX;
            inf.StageSizeY = StageSizeY;
            inf.StageSizeZ = StageSizeZ;
            inf.HasPhysicalXY = HasPhysicalXY;
            inf.HasPhysicalXYZ = HasPhysicalXYZ;
            inf.StageSizeX = StageSizeX;
            inf.StageSizeY = StageSizeY;
            inf.StageSizeZ = StageSizeZ;
            inf.HasStageXY = HasStageXY;
            inf.HasStageXYZ = HasStageXYZ;
            return inf;
        }

    }

    public class NumPy
    {
        public enum NpyDataType
        {
            // Integer types
            UInt8 = 1,      // |u1
            Int8 = 2,       // |i1
            UInt16 = 3,     // |u2
            Int16 = 4,      // |i2
            UInt32 = 5,     // |u4
            Int32 = 6,      // |i4
            UInt64 = 7,     // |u8
            Int64 = 8,      // |i8

            // Floating point types
            Float16 = 9,    // |f2
            Float32 = 10,   // |f4
            Float64 = 11,   // |f8

            // Complex number types (optional depending on your use case)
            Complex64 = 12, // |c8
            Complex128 = 13 // |c16
        }
        public static string GetNpyTypeString(NpyDataType type)
        {
            switch (type)
            {
                case NpyDataType.UInt8:
                    return "|u1";
                case NpyDataType.Int8:
                    return "|i1";
                case NpyDataType.UInt16:
                    return "|u2";
                case NpyDataType.Int16:
                    return "|i2";
                case NpyDataType.UInt32:
                    return "|u4";
                case NpyDataType.Int32:
                    return "|i4";
                case NpyDataType.UInt64:
                    return "|u8";
                case NpyDataType.Int64:
                    return "|i8";
                case NpyDataType.Float16:
                    return "|f2";
                case NpyDataType.Float32:
                    return "|f4";
                case NpyDataType.Float64:
                    return "|f8";
                case NpyDataType.Complex64:
                    return "|c8";
                case NpyDataType.Complex128:
                    return "|c16";
                default:
                    throw new ArgumentException("Unsupported NpyDataType", nameof(type));
            }
        }
        public static NpyDataType GetNpyTypeEnum(string type)
        {
            switch (type)
            {
                case "|u1":
                    return NpyDataType.UInt8;
                case "|i1":
                    return NpyDataType.Int8;
                case "|u2":
                    return NpyDataType.UInt16;
                case "|i2":
                    return NpyDataType.Int16;
                case "|u4":
                    return NpyDataType.UInt32;
                case "|i4":
                    return NpyDataType.Int32;
                case "|u8":
                    return NpyDataType.UInt64;
                case "|i8":
                    return NpyDataType.Int64;
                case "|f2":
                    return NpyDataType.Float16;
                case "|f4":
                    return NpyDataType.Float32;
                case "|f8":
                    return NpyDataType.Float64;
                case "|c8":
                    return NpyDataType.Complex64;
                case "|c16":
                    return NpyDataType.Complex128;
                case "<f4":
                    return NpyDataType.Float32;
                case "<i4":
                    return NpyDataType.Int32;
                default:
                    throw new ArgumentException("Unsupported numpy type string", nameof(type));
            }
        }
        public class NpyHeader
        {
            // Data type descriptor (|u1 in numpy means unsigned 1-byte integer)
            public string descr { get; set; }

            // Fortran order flag
            public bool fortran_order { get; set; }

            // Shape of the array (a tuple or array of integers)
            public int[] shape { get; set; }
        }
        public static void SaveNumPy(BioImage b, string file)
        {
            float[] fs = new float[b.SizeT * b.SizeZ * b.SizeC * b.SizeX * b.SizeY];
            // Fill the flattened array
            int index = 0;
            for (int t = 0; t < b.SizeT; t++)
            {
                for (int z = 0; z < b.SizeZ; z++)
                {
                    for (int c = 0; c < b.SizeC; c++)
                    {
                        for (int y = 0; y < b.SizeY; y++)
                        {
                            for (int x = 0; x < b.SizeX; x++)
                            {
                                fs[index++] = b.Buffers[b.Coords[z, c, t]].GetValue(x, y);
                            }
                        }
                    }
                }
            }
            SaveFloatArrayAsNpy(file, fs, new int[] { b.SizeT, b.SizeC, b.SizeZ, b.SizeX, b.SizeY });
        }
        private static void SaveFloatArrayAsNpy(string filePath, float[] array, int[] shape)
        {
            using (var writer = new BinaryWriter(File.Open(filePath, FileMode.Create)))
            {
                // Write the NPY file header
                WriteNpyHeader(writer, shape);

                // Write the data
                foreach (var value in array)
                {
                    writer.Write(value);
                }
            }
        }
        private static void WriteNpyHeader(BinaryWriter writer, int[] shape)
        {
            // Magic string for NPY format
            byte[] magicString = { 0x93, (byte)'N', (byte)'U', (byte)'M', (byte)'P', (byte)'Y' };
            writer.Write(magicString);

            // NPY version
            writer.Write((byte)1); // Major version
            writer.Write((byte)0); // Minor version

            // Header dictionary
            string shapeString = string.Join(", ", shape) + (shape.Length == 1 ? "," : ""); // Trailing comma for single-dim arrays
            string header = string.Format(
                "{{'descr': '<f4', 'fortran_order': False, 'shape': ({0}), }}",
                shapeString
            ).PadRight(64); // Ensure header is 64-byte aligned for simplicity

            byte[] headerBytes = System.Text.Encoding.ASCII.GetBytes(header);

            // Length of the header
            ushort headerLength = (ushort)((headerBytes.Length + 63) & ~63); // Align to 64 bytes
            writer.Write(headerLength);

            // Write the header
            writer.Write(headerBytes);

            // Pad with spaces to align the header to 64 bytes
            for (int i = headerBytes.Length; i < headerLength; i++)
            {
                writer.Write((byte)' ');
            }
        }

        /// <summary>
        /// Converts a flat array into a multi-dimensional array based on the given shape.
        /// </summary>
        /// <typeparam name="T">Type of the elements in the array.</typeparam>
        /// <typeparam name="TArray">Type of the target multi-dimensional array.</typeparam>
        /// <param name="flatArray">The flat array containing the data.</param>
        /// <param name="shape">The shape of the target multi-dimensional array.</param>
        /// <returns>The multi-dimensional array.</returns>
        public static TArray ConvertToMultidimensional<T, TArray>(Array flatArray, int[] shape)
        {
            if (flatArray.Length != shape.Aggregate(1, (a, b) => a * b))
                throw new ArgumentException("The shape does not match the length of the flat array.");

            var result = (Array)Array.CreateInstance(typeof(T), shape);

            int[] indices = new int[shape.Length];
            for (int i = 0; i < flatArray.Length; i++)
            {
                // Compute the multi-dimensional indices
                int offset = i;
                for (int j = shape.Length - 1; j >= 0; j--)
                {
                    indices[j] = offset % shape[j];
                    offset /= shape[j];
                }

                // Set the value in the multi-dimensional array
                result.SetValue(flatArray.GetValue(i), indices);
            }

            return (TArray)(object)result;
        }
        static T ReadValue<T>(BinaryReader reader) where T : struct
        {
            if (typeof(T) == typeof(float))
                return (T)(object)reader.ReadSingle();
            if (typeof(T) == typeof(double))
                return (T)(object)reader.ReadDouble();
            if (typeof(T) == typeof(int))
                return (T)(object)reader.ReadInt32();
            if (typeof(T) == typeof(short))
                return (T)(object)reader.ReadInt16();
            if (typeof(T) == typeof(byte))
                return (T)(object)reader.ReadByte();

            throw new NotSupportedException($"Type {typeof(T)} is not supported.");
        }
        public static (int[], NpyDataType, Array) ReadNpyFile(string filePath)
        {
            using (var reader = new BinaryReader(File.Open(filePath, FileMode.Open)))
            {
                // Verify .npy magic string
                byte[] magic = reader.ReadBytes(6);
                string magicString = Encoding.ASCII.GetString(magic);
                if (magicString != "?NUMPY")
                {
                    throw new InvalidOperationException("Invalid .npy file.");
                }

                // Skip the version information (2 bytes)
                reader.BaseStream.Seek(2, SeekOrigin.Current);

                // Read the header length (2 bytes)
                byte[] headerLengthBytes = reader.ReadBytes(2);
                int headerLength = BitConverter.ToInt16(headerLengthBytes, 0);

                // Read the header bytes
                byte[] headerBytes = reader.ReadBytes(headerLength);
                string headerString = Encoding.ASCII.GetString(headerBytes).Replace("True", "true").Replace("False", "false").Replace("(", "[").Replace(")", "]");

                // Configure Json.NET to handle camel case
                var settings = new JsonSerializerSettings
                {
                    ContractResolver = new CamelCasePropertyNamesContractResolver()
                };

                // Deserialize the JSON string into an object of type NpyHeader
                NpyHeader header = JsonConvert.DeserializeObject<NpyHeader>(headerString, settings);
                var shape = header.shape;
                var dtype = header.descr;
                NpyDataType type = GetNpyTypeEnum(dtype);

                // Calculate the total number of elements in the array
                int totalElements = shape.Aggregate(1, (acc, dim) => acc * dim); // Multiply all dimensions

                // Calculate the data size based on the number of elements and element size
                int elementSize = GetElementSize(type);
                int dataSize = totalElements * elementSize;

                // Read the data bytes
                byte[] dataBytes = reader.ReadBytes(dataSize);

                // Convert the byte array to the proper data type array
                Array data = null;
                switch (type)
                {
                    case NpyDataType.UInt8:
                        data = new byte[dataBytes.Length];
                        Buffer.BlockCopy(dataBytes, 0, data, 0, dataBytes.Length);
                        break;

                    case NpyDataType.Int8:
                        data = new sbyte[dataBytes.Length];
                        Buffer.BlockCopy(dataBytes, 0, data, 0, dataBytes.Length);
                        break;

                    case NpyDataType.UInt16:
                        data = new ushort[totalElements]; // Using totalElements for multidimensional support
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToUInt16(dataBytes, i * 2), i);
                        }
                        break;

                    case NpyDataType.Int16:
                        data = new short[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToInt16(dataBytes, i * 2), i);
                        }
                        break;

                    case NpyDataType.UInt32:
                        data = new uint[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToUInt32(dataBytes, i * 4), i);
                        }
                        break;

                    case NpyDataType.Int32:
                        data = new int[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToInt32(dataBytes, i * 4), i);
                        }
                        break;

                    case NpyDataType.UInt64:
                        data = new ulong[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToUInt64(dataBytes, i * 8), i);
                        }
                        break;

                    case NpyDataType.Int64:
                        data = new long[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToInt64(dataBytes, i * 8), i);
                        }
                        break;

                    case NpyDataType.Float16:
                        // Convert each 2-byte segment to Float16 (not directly supported by BitConverter)
                        // You'll need a custom method to handle Float16 conversion
                        break;

                    case NpyDataType.Float32:
                        data = new float[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToSingle(dataBytes, i * 4), i);
                        }
                        break;

                    case NpyDataType.Float64:
                        data = new double[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            data.SetValue(BitConverter.ToDouble(dataBytes, i * 8), i);
                        }
                        break;

                    case NpyDataType.Complex64:
                        data = new (float, float)[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            var real = BitConverter.ToSingle(dataBytes, i * 8);
                            var imaginary = BitConverter.ToSingle(dataBytes, i * 8 + 4);
                            data.SetValue((real, imaginary), i);
                        }
                        break;

                    case NpyDataType.Complex128:
                        data = new (double, double)[totalElements];
                        for (int i = 0; i < data.Length; i++)
                        {
                            var real = BitConverter.ToDouble(dataBytes, i * 16);
                            var imaginary = BitConverter.ToDouble(dataBytes, i * 16 + 8);
                            data.SetValue((real, imaginary), i);
                        }
                        break;

                    default:
                        throw new ArgumentException("Unsupported NpyDataType", nameof(type));
                }

                return (shape, type, data);
            }
        }

        /// <summary>
        /// Helper function to get the size of the elements based on dtype
        /// </summary>
        /// <param name="dtype"></param>
        /// <returns></returns>
        public static int GetElementSize(NpyDataType type)
        {
            switch (type)
            {
                case NpyDataType.UInt8:
                case NpyDataType.Int8:
                    return 1; // 1 byte for UInt8 and Int8

                case NpyDataType.UInt16:
                case NpyDataType.Int16:
                    return 2; // 2 bytes for UInt16 and Int16

                case NpyDataType.UInt32:
                case NpyDataType.Int32:
                    return 4; // 4 bytes for UInt32 and Int32

                case NpyDataType.UInt64:
                case NpyDataType.Int64:
                    return 8; // 8 bytes for UInt64 and Int64

                case NpyDataType.Float16:
                    return 2; // 2 bytes for Float16

                case NpyDataType.Float32:
                    return 4; // 4 bytes for Float32

                case NpyDataType.Float64:
                    return 8; // 8 bytes for Float64

                case NpyDataType.Complex64:
                    return 8; // 8 bytes for Complex64 (2 * Float32)

                case NpyDataType.Complex128:
                    return 16; // 16 bytes for Complex128 (2 * Float64)

                default:
                    throw new ArgumentException("Unsupported NpyDataType", nameof(type));
            }
        }

        public static T ConvertJaggedArray<T>(Array jaggedArray)
        {
            // Ensure the provided array is of the correct jagged array type
            if (jaggedArray is int[][] jagged)
            {
                int rows = jagged.Length;
                int cols = jagged[0].Length;

                // Create an instance of the desired 2D array using reflection
                T result = (T)Activator.CreateInstance(typeof(T), new object[] { rows, cols });

                // Copy values from jagged array to the newly created 2D array
                for (int i = 0; i < rows; i++)
                {
                    for (int j = 0; j < cols; j++)
                    {
                        // Use reflection to set the value in the result array
                        var element = result.GetType().GetElementType();
                        result.GetType().GetMethod("SetValue").Invoke(result, new object[] { jagged[i][j], i, j });
                    }
                }

                return result;
            }

            throw new InvalidCastException("The input array is not of the expected type.");
        }

        public static T CreateJaggedArray<T>(int[] shape, T[] data, int dimension) where T : struct
        {
            // Base case: if we reached the last dimension, return the data array for that dimension
            if (dimension == shape.Length - 1)
            {
                // Create a 2D array for the last dimension
                T[,] array = (T[,])Activator.CreateInstance(typeof(T[,]), shape[dimension], data.Length / shape[dimension]);
                Array.Copy(data, array, data.Length); // Copy data into the array
                return (T)(object)array; // Cast to T (we will handle this later)
            }

            // Recursive case: create jagged array for higher dimensions
            int subDimensionSize = shape[dimension + 1];
            int firstDimLength = shape[dimension];

            // Create a jagged array for the current dimension
            Array jaggedArray = Array.CreateInstance(typeof(Array), shape[dimension]);

            int index = 0;
            for (int i = 0; i < firstDimLength; i++)
            {
                // Recursively create the sub-arrays
                var subArray = CreateJaggedArray(shape, data.Skip(index).Take(subDimensionSize).ToArray(), dimension + 1);
                jaggedArray.SetValue(subArray, i); // Set the sub-array at index
                index += subDimensionSize;
            }

            // Return the jagged array
            return (T)System.Convert.ChangeType(jaggedArray, typeof(T)); // Use Convert.ChangeType to cast System.Array to T
        }

        static string GetHeader(Array array)
        {
            // Get the shape of the array
            string shape = "(" + string.Join(",", array.GetDimensions().Select(dim => dim.ToString())) + ")";

            // Get the data type (assuming float32)
            string dtype = "|<f4"; // For little-endian float32 (numpy standard)

            // Construct the header
            string header = "{'descr': '" + dtype + "', 'fortran_order': False, 'shape': " + shape + "}";

            // Pad header length to be even
            int headerLength = header.Length + 1;
            if (headerLength % 2 != 0)
            {
                header += " ";
            }

            return header;
        }

        static void WriteArrayData(BinaryWriter writer, Array array)
        {
            // Flatten the array to 1D
            var flattenedArray = array.Cast<float>().ToArray();

            // Write the data
            foreach (var value in flattenedArray)
            {
                writer.Write(value);
            }
        }

        // Helper method to convert byte[] to the corresponding typed array (e.g., float[], int[], etc.)
        public static Array ConvertBytesToTypedArray(byte[] data, NpyDataType dataType)
        {
            switch (dataType)
            {
                case NpyDataType.UInt8:
                    return ConvertByteArrayToUInt8(data);
                case NpyDataType.Int8:
                    return ConvertByteArrayToInt8(data);
                case NpyDataType.UInt16:
                    return ConvertByteArrayToUInt16(data);
                case NpyDataType.Int16:
                    return ConvertByteArrayToInt16(data);
                case NpyDataType.UInt32:
                    return ConvertByteArrayToUInt32(data);
                case NpyDataType.Int32:
                    return ConvertByteArrayToInt32(data);
                case NpyDataType.UInt64:
                    return ConvertByteArrayToUInt64(data);
                case NpyDataType.Int64:
                    return ConvertByteArrayToInt64(data);
                case NpyDataType.Float16:
                    return ConvertByteArrayToFloat16(data);
                case NpyDataType.Float32:
                    return ConvertByteArrayToFloat32(data);
                case NpyDataType.Float64:
                    return ConvertByteArrayToFloat64(data);
                case NpyDataType.Complex64:
                    return ConvertByteArrayToComplex64(data);
                case NpyDataType.Complex128:
                    return ConvertByteArrayToComplex128(data);
                default:
                    throw new ArgumentException("Unsupported data type", nameof(dataType));
            }
        }

        // Conversion methods for each type

        private static byte[] ConvertByteArrayToUInt8(byte[] data)
        {
            return data;
        }

        private static sbyte[] ConvertByteArrayToInt8(byte[] data)
        {
            int length = data.Length;
            sbyte[] result = new sbyte[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = (sbyte)data[i];
            }
            return result;
        }

        private static ushort[] ConvertByteArrayToUInt16(byte[] data)
        {
            int length = data.Length / sizeof(ushort);
            ushort[] result = new ushort[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToUInt16(data, i * sizeof(ushort));
            }
            return result;
        }

        private static short[] ConvertByteArrayToInt16(byte[] data)
        {
            int length = data.Length / sizeof(short);
            short[] result = new short[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToInt16(data, i * sizeof(short));
            }
            return result;
        }

        private static uint[] ConvertByteArrayToUInt32(byte[] data)
        {
            int length = data.Length / sizeof(uint);
            uint[] result = new uint[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToUInt32(data, i * sizeof(uint));
            }
            return result;
        }

        private static int[] ConvertByteArrayToInt32(byte[] data)
        {
            int length = data.Length / sizeof(int);
            int[] result = new int[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToInt32(data, i * sizeof(int));
            }
            return result;
        }

        private static ulong[] ConvertByteArrayToUInt64(byte[] data)
        {
            int length = data.Length / sizeof(ulong);
            ulong[] result = new ulong[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToUInt64(data, i * sizeof(ulong));
            }
            return result;
        }

        private static long[] ConvertByteArrayToInt64(byte[] data)
        {
            int length = data.Length / sizeof(long);
            long[] result = new long[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToInt64(data, i * sizeof(long));
            }
            return result;
        }

        private static float[] ConvertByteArrayToFloat16(byte[] data)
        {
            // For Float16, .NET does not natively support conversion, so you might need a custom implementation
            // or use an external library to handle Float16 to Float32 conversion.
            // Here's a placeholder for that implementation:
            throw new NotImplementedException("Float16 is not natively supported in .NET. You need to convert it to Float32.");
        }

        private static float[] ConvertByteArrayToFloat32(byte[] data)
        {
            int length = data.Length / sizeof(float);
            float[] result = new float[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToSingle(data, i * sizeof(float));
            }
            return result;
        }

        private static double[] ConvertByteArrayToFloat64(byte[] data)
        {
            int length = data.Length / sizeof(double);
            double[] result = new double[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = BitConverter.ToDouble(data, i * sizeof(double));
            }
            return result;
        }

        private static (float, float)[] ConvertByteArrayToComplex64(byte[] data)
        {
            int length = data.Length / sizeof(float) / 2;
            (float, float)[] result = new (float, float)[length];
            for (int i = 0; i < length; i++)
            {
                float real = BitConverter.ToSingle(data, i * sizeof(float) * 2);
                float imaginary = BitConverter.ToSingle(data, i * sizeof(float) * 2 + sizeof(float));
                result[i] = (real, imaginary);
            }
            return result;
        }

        private static (double, double)[] ConvertByteArrayToComplex128(byte[] data)
        {
            int length = data.Length / sizeof(double) / 2;
            (double, double)[] result = new (double, double)[length];
            for (int i = 0; i < length; i++)
            {
                double real = BitConverter.ToDouble(data, i * sizeof(double) * 2);
                double imaginary = BitConverter.ToDouble(data, i * sizeof(double) * 2 + sizeof(double));
                result[i] = (real, imaginary);
            }
            return result;
        }
    }
    public static class ArrayExtensions
    {
        // Extension method to get the dimensions of an array
        public static int[] GetDimensions(this Array array)
        {
            int rank = array.Rank;
            int[] dimensions = new int[rank];
            for (int i = 0; i < rank; i++)
            {
                dimensions[i] = array.GetLength(i);
            }
            return dimensions;
        }
    }

    public class BioImage : IDisposable
    {

        public class WellPlate
        {
            public class Well
            {
                public string ID { get; set; }
                public int Index { get; set; }
                public int Column { get; set; }
                public int Row { get; set; }
                public System.Drawing.Color Color { get; set; }
                public List<Sample> Samples = new List<Sample>();
                public class Sample
                {
                    public string ID { get; set; }
                    public int Index { get; set; }
                    public PointD Position { get; set; }
                    public Timestamp Time { get; set; }
                }
            }
            public List<Well> Wells = new List<Well>();

            public PointD Origin;
            public string ID;
            public string Name;
            /// <summary>Parameterless constructor used by the Zarr HCS plate path.</summary>
            public WellPlate() { }
            public WellPlate(BioImage b)
            {
                ID = b.meta.getPlateID(b.series);
                Name = b.meta.getPlateName(b.series);
                double x, y;
                if (b.meta.getPlateWellOriginX(b.series) != null)
                    x = b.meta.getPlateWellOriginX(b.series).value().doubleValue();
                else
                    x = 0;
                if (b.meta.getPlateWellOriginY(b.series) != null)
                    y = b.meta.getPlateWellOriginY(b.series).value().doubleValue();
                else
                    y = 0;
                Origin = new PointD(x, y);
                int ws = b.meta.getWellCount(b.series);
                for (int i = 0; i < ws; i++)
                {
                    Well w = new Well();
                    w.ID = b.meta.getWellID(b.series, i);
                    w.Column = b.meta.getWellColumn(b.series, i).getNumberValue().intValue();
                    w.Row = b.meta.getWellRow(b.series, i).getNumberValue().intValue();
                    int wsc = b.meta.getWellSampleCount(b.series, i);
                    for (int s = 0; s < wsc; s++)
                    {
                        Well.Sample sa = new Well.Sample();
                        sa.Time = b.meta.getWellSampleTimepoint(b.series, i, s);
                        sa.Index = b.meta.getWellSampleIndex(b.series, i, s).getNumberValue().intValue();
                        double sx, sy;
                        if (b.meta.getWellSamplePositionX(b.series, i, s) != null)
                            sx = b.meta.getWellSamplePositionX(b.series, i, s).value().doubleValue();
                        else sx = 0;
                        if (b.meta.getWellSamplePositionY(b.series, i, s) != null)
                            sy = b.meta.getWellSamplePositionY(b.series, i, s).value().doubleValue();
                        else sy = 0;
                        sa.Position = new PointD(sx, sy);
                        sa.ID = b.meta.getWellSampleID(b.series, i, s);
                        w.Samples.Add(sa);
                    }
                    ome.xml.model.primitives.Color c = b.meta.getWellColor(b.series, i);
                    if (c != null)
                        w.Color = System.Drawing.Color.FromArgb(c.getAlpha(), c.getRed(), c.getGreen(), c.getBlue());
                    Wells.Add(w);
                }

            }
        }
        public WellPlate Plate = null;
        public int[,,] Coords;
        public static GLContext Context;
        private ZCT coordinate;
        public ZCT Coordinate
        {
            get
            {
                return coordinate;
            }
            set
            {
                coordinate = value;
            }
        }
        public enum ImageType
        {
            stack,
            pyramidal,
            well,
        }
        private string id;
        public ImageType Type
        {
            get
            {
                if (Plate != null || ZarrWellLevels.Count > 0)
                    return ImageType.well;
                // A file-backed Zarr holds just a preview buffer. Even a single native
                // resolution needs the tiled reader for its full extent and other planes.
                if (Resolutions.Count > 1 || (levels?.Count > 0 && IsZarrSource))
                    return ImageType.pyramidal;
                return ImageType.stack;
            }
        }
        public List<Channel> Channels = new List<Channel>();
        public List<Resolution> Resolutions = new List<Resolution>();
        public List<AForge.Bitmap> Buffers = new List<AForge.Bitmap>();
        public List<NetVips.Image> vipPages = new List<NetVips.Image>();
        public int PyramidNativeLevelCount { get; set; } = 0;

        int level = 0;
        int wellIndex = 0;
        public int Level
        {
            get
            {
                int v = 0;
                if (SlideBase != null)
                    v = OpenSlideGTK.TileUtil.GetLevel(SlideBase.Schema.Resolutions, Resolution);
                else if (OpenSlideBase != null)
                    v = OpenSlideGTK.TileUtil.GetLevel(OpenSlideBase.Schema.Resolutions, Resolution);
                else
                    v = LevelFromResolution(Resolution);
                if (v < Resolutions.Count)
                    return v;
                else
                    return 0;
            }
            set
            {
                if (value < 0)
                    return;
                level = value;
            }
        }
        public VolumeD Volume;
        public List<ROI> Annotations = new List<ROI>();
        public string filename = "";
        public string script = "";
        public string Filename
        {
            get
            {
                if (filename != null && filename != "")
                    return filename;
                if (file != null && (file.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                                     file.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                     file.StartsWith("s3://", StringComparison.OrdinalIgnoreCase) ||
                                     file.IndexOf(".zarr", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return file;
                }
                if (filename == null || filename == "")
                    return Type.ToString() + ".ome.tif";
                return filename;
            }
            set
            {
                filename = value;
            }
        }
        public string SourceFile
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(file))
                    return file;
                return Filename;
            }
        }
        public bool IsZarrSource
        {
            get
            {
                if (useInMemoryBuffersAsSource)
                    return false;
                string source = SourceFile;
                return !string.IsNullOrWhiteSpace(source) &&
                    (source.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                     source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     source.StartsWith("s3://", StringComparison.OrdinalIgnoreCase) ||
                     source.IndexOf(".zarr", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }
        public int[] rgbChannels = new int[3] { 0, 1, 2 };
        public int RGBChannelCount
        {
            get
            {
                return Resolutions[0].RGBChannelsCount;
            }
        }
        public int bitsPerPixel
        {
            get
            {
                if (Channels != null && Channels.Count > 0)
                    return Channels[0].BitsPerPixel;

                if (Resolutions != null && Resolutions.Count > Level)
                {
                    PixelFormat p = Resolutions[Level].PixelFormat;
                    switch (p)
                    {
                        case PixelFormat.Format8bppIndexed:
                        case PixelFormat.Format24bppRgb:   // 8 bits per channel
                        case PixelFormat.Format32bppArgb:  // 8 bits per channel
                            return 8;

                        case PixelFormat.Format16bppGrayScale:
                        case PixelFormat.Format48bppRgb:   // 16 bits per channel
                        case PixelFormat.Format64bppArgb:  // 16 bits per channel
                            return 16;

                        default:
                            return 8; // conservative default
                    }
                }
                return 8;
            }
        }
        public int imagesPerSeries = 0;
        public int seriesCount = 1;
        public double frameInterval = 0;
        public bool littleEndian = false;
        public bool isGroup = false;
        public long loadTimeMS = 0;
        public long loadTimeTicks = 0;
        public bool selected = false;
        
        public Statistics Statistics
        {
            get
            {
                return statistics;
            }
            set
            {
                statistics = value;
            }
        }
        private int sizeZ, sizeC, sizeT;
        private Statistics statistics;
        private double resolution = 1.0;
        public double Resolution
        {
            get { return resolution; }
            set
            {
                if (value <= 0)
                    return;
                resolution = value;
            }
        }
       
        public static float Progress = 0;
        ImageInfo imageInfo = new ImageInfo();
        /// It copies the BioImage b and returns a new BioImage object.
        /// 
        /// @param BioImage The BioImage object to copy
        /// @param rois If true, the ROIs will be copied. If false, the ROIs will be ignored.
        public static BioImage Copy(BioImage b, bool rois)
        {
            BioImage bi = new BioImage(b.ID);
            if (rois)
                foreach (ROI an in b.Annotations)
                {
                    bi.Annotations.Add(an);
                }
            foreach (Bitmap bf in b.Buffers)
            {
                bi.Buffers.Add(bf.Copy());
            }
            foreach (Channel c in b.Channels)
            {
                bi.Channels.Add(c);
            }
            bi.Volume = b.Volume;
            bi.Coords = b.Coords;
            bi.sizeZ = b.sizeZ;
            bi.sizeC = b.sizeC;
            bi.sizeT = b.sizeT;
            bi.series = b.series;
            bi.seriesCount = b.seriesCount;
            bi.frameInterval = b.frameInterval;
            bi.cameraZarrMetadata = b.cameraZarrMetadata;
            bi.littleEndian = b.littleEndian;
            bi.isGroup = b.isGroup;
            bi.imageInfo = b.imageInfo;
            bi.file = b.file;
            bi.filename = b.filename;
            foreach (var item in b.Resolutions)
            {
                bi.Resolutions.Add(item);
            }
            bi.statistics = b.statistics;
            bi.MacroResolution = b.MacroResolution;
            bi.LabelResolution = b.LabelResolution;
            bi.Resolution = b.Resolution;
            bi.imagesPerSeries = b.imagesPerSeries;
            bi.imRead = b.imRead;
            bi.tifRead = b.tifRead;
            if (b.OpenSlideBase != null)
            {
                bi.openslideBase = b.openslideBase;
                bi.openSlideImage = b.openSlideImage;
            }
            else
            {
                bi.slideBase = b.slideBase;
            }
            bi.PyramidalOrigin = b.PyramidalOrigin;
            bi.PyramidalSize = b.PyramidalSize;
            bi.Plate = b.Plate;
            Recorder.Record($"BioImage.Copy({b}, {rois.ToString().ToLowerInvariant()});");
            return bi;
        }
        /// Copy a BioImage object.
        /// 
        /// @param BioImage The image to copy
        /// 
        /// @return A copy of the BioImage object.
        public static BioImage Copy(BioImage b)
        {
            return Copy(b, true);
        }
        /// Copy the image and optionally the ROIs
        /// 
        /// @param rois Boolean value indicating whether to copy the ROIs or not.
        /// 
        /// @return A copy of the BioImage object.
        public BioImage Copy(bool rois)
        {
            return BioImage.Copy(this, rois);
        }
        /// > This function copies the current BioImage object and returns a new BioImage object
        /// 
        /// @return A copy of the BioImage object.
        public BioImage Copy()
        {
            return BioImage.Copy(this, true);
        }
        /// CopyInfo() copies the information from one BioImage to another
        /// 
        /// @param BioImage the image to copy
        /// @param copyAnnotations true
        /// @param copyChannels true
        /// 
        /// @return A new BioImage object.
        public static BioImage CopyInfo(BioImage b, bool copyAnnotations, bool copyChannels)
        {
            BioImage bi = new BioImage(b.ID);
            if (copyAnnotations)
                foreach (ROI an in b.Annotations)
                {
                    bi.Annotations.Add(an);
                }
            if (copyChannels)
                foreach (Channel c in b.Channels)
                {
                    bi.Channels.Add(c.Copy());
                }
            foreach (var item in b.Resolutions)
            {
                bi.Resolutions.Add(item);
            }
            bi.Coords = b.Coords;
            bi.Volume = b.Volume;
            bi.sizeZ = b.sizeZ;
            bi.sizeC = b.sizeC;
            bi.sizeT = b.sizeT;
            bi.series = b.series;
            bi.seriesCount = b.seriesCount;
            bi.frameInterval = b.frameInterval;
            bi.littleEndian = b.littleEndian;
            bi.isGroup = b.isGroup;
            bi.imageInfo = b.imageInfo;
            bi.Coordinate = b.Coordinate;
            bi.file = b.file;
            bi.Filename = b.Filename;
            bi.ID = Images.GetImageName(b.file);
            bi.statistics = b.statistics;
            bi.MacroResolution = b.MacroResolution;
            bi.LabelResolution = b.LabelResolution;
            bi.Resolution = b.Resolution;
            bi.imagesPerSeries = b.imagesPerSeries;
            bi.imRead = b.imRead;
            bi.tifRead = b.tifRead;
            bi.PyramidalOrigin = b.PyramidalOrigin;
            bi.PyramidalSize = b.PyramidalSize;
            if (b.OpenSlideBase != null)
            {
                bi.openslideBase = b.openslideBase;
                bi.openSlideImage = b.openSlideImage;
            }
            else
            {
                bi.slideBase = b.slideBase;
            }
            bi.Plate = b.Plate;
            return bi;
        }
        /// <summary>
        /// Get the downsampling factor of a given level.
        /// </summary>
        /// <param name="level">The desired level.</param>
        /// <return>
        /// The downsampling factor for this level.
        /// </return> 
        /// <exception cref="OpenSlideException"/>
        public double GetLevelDownsample(int level)
        {
            var full = Resolutions[0];
            var current = Resolutions[level];
            // A narrow pyramid can reduce its height after the width reaches one pixel.
            if (current.SizeX == full.SizeX && current.SizeY > 0 && current.SizeY < full.SizeY)
                return (double)full.SizeY / current.SizeY;
            return (double)full.SizeX / current.SizeX;
        }
        public double[] GetLevelDownsamples()
        {
            double[] ds = new double[Resolutions.Count];
            for (int i = 0; i < Resolutions.Count; i++)
            {
                ds[i] = Resolutions[0].PhysicalSizeX * GetLevelDownsample(i);
            }
            return ds;
        }
        /// <summary>
        /// Returns the level of a given resolution.
        /// </summary>
        /// <param name="Resolution"></param>
        /// <returns></returns>
        public int LevelFromResolution(double Resolution)
        {
            int l = 0;
            double[] ds = GetLevelDownsamples();
            if (MacroResolution.HasValue)
            {
                for (int i = 0; i < MacroResolution.Value; i++)
                {
                    if (ds[i] < Resolution)
                        l = i;
                }
            }
            else
            {
                for (int i = 0; i < Resolutions.Count; i++)
                {
                    if (ds[i] < Resolution)
                        l = i;
                }
            }
            return l;
        }
        /// <summary>
        /// Get Unit Per Pixel for pyramidal images.
        /// </summary>
        /// <param name="level"></param>
        /// <returns></returns>
        public double GetUnitPerPixel(int level)
        {
            return Resolutions[0].PhysicalSizeX * GetLevelDownsample(level);
        }

        private static void AppendSyntheticPyramidResolutions(BioImage image)
        {
            if (image == null)
                return;

            int nativeLevelCount = image.PyramidNativeLevelCount > 0
                ? Math.Min(image.PyramidNativeLevelCount, image.Resolutions.Count)
                : image.Resolutions.Count;

            if (nativeLevelCount <= 0 || nativeLevelCount > image.Resolutions.Count)
                return;

            const int syntheticMinDimension = 1024;
            var lastNative = image.Resolutions[nativeLevelCount - 1];
            if (lastNative.SizeX <= syntheticMinDimension && lastNative.SizeY <= syntheticMinDimension)
                return;

            var prev = lastNative;
            double downsample = image.GetLevelDownsample(nativeLevelCount - 1);
            double baseWidth = image.Resolutions[0].SizeX;
            double baseHeight = image.Resolutions[0].SizeY;

            while (true)
            {
                downsample *= 2.0;
                int width = Math.Max(1, (int)Math.Ceiling(baseWidth / downsample));
                int height = Math.Max(1, (int)Math.Ceiling(baseHeight / downsample));
                prev = new Resolution(
                    width,
                    height,
                    prev.PixelFormat,
                    prev.PhysicalSizeX * 2,
                    prev.PhysicalSizeY * 2,
                    prev.PhysicalSizeZ,
                    prev.StageSizeX,
                    prev.StageSizeY,
                    prev.StageSizeZ);
                image.Resolutions.Add(prev);
                if (width <= syntheticMinDimension && height <= syntheticMinDimension)
                    break;
            }
        }

        private static Bitmap ResizeBitmap(Bitmap source, int width, int height)
        {
            if (source == null)
                return null;

            if (source.Width == width && source.Height == height)
                return source;

            try
            {
                BaseResizeFilter resize = new ResizeBilinear(width, height);
                return resize.Apply(source);
            }
            catch
            {
                try
                {
                    BaseResizeFilter resize = new ResizeNearestNeighbor(width, height);
                    return resize.Apply(source);
                }
                catch
                {
                    return source;
                }
            }
        }

        private async Task<Bitmap> GetSyntheticPyramidTileAsync(
            int index,
            int level,
            int tilex,
            int tiley,
            int tileSizeX,
            int tileSizeY,
            AForge.ZCT? coordinateOverride,
            bool returnRaw)
        {
            int nativeLevelCount = PyramidNativeLevelCount > 0
                ? Math.Min(PyramidNativeLevelCount, Resolutions.Count)
                : Resolutions.Count;

            if (nativeLevelCount <= 0 || level < nativeLevelCount || level >= Resolutions.Count)
                return null;

            int sourceLevel = nativeLevelCount - 1;
            int sourceLevelWidth = Math.Max(1, Resolutions[sourceLevel].SizeX);
            int sourceLevelHeight = Math.Max(1, Resolutions[sourceLevel].SizeY);
            int targetLevelWidth = Math.Max(1, Resolutions[level].SizeX);
            int targetLevelHeight = Math.Max(1, Resolutions[level].SizeY);

            double scaleX = (double)sourceLevelWidth / targetLevelWidth;
            double scaleY = (double)sourceLevelHeight / targetLevelHeight;

            int targetX = Math.Max(0, tilex);
            int targetY = Math.Max(0, tiley);
            int overlapW = Math.Max(0, Math.Min(tileSizeX, targetLevelWidth - targetX));
            int overlapH = Math.Max(0, Math.Min(tileSizeY, targetLevelHeight - targetY));
            if (overlapW <= 0 || overlapH <= 0)
            {
                var blankFmt = Resolutions[Math.Clamp(level, 0, Resolutions.Count - 1)].PixelFormat;
                int blankBpp = GetBytesPerPixel(blankFmt);
                return new Bitmap(ID, tileSizeX, tileSizeY, blankFmt, new byte[tileSizeX * tileSizeY * blankBpp], new ZCT(), index, null, true, true);
            }

            int targetX2 = Math.Min(targetLevelWidth, targetX + tileSizeX);
            int targetY2 = Math.Min(targetLevelHeight, targetY + tileSizeY);
            int sourceX = Math.Max(0, (int)Math.Round(targetX * scaleX));
            int sourceY = Math.Max(0, (int)Math.Round(targetY * scaleY));
            int sourceX2 = Math.Max(sourceX + 1, (int)Math.Round(targetX2 * scaleX));
            int sourceY2 = Math.Max(sourceY + 1, (int)Math.Round(targetY2 * scaleY));
            int sourceW = Math.Max(1, sourceX2 - sourceX);
            int sourceH = Math.Max(1, sourceY2 - sourceY);

            if (sourceX >= sourceLevelWidth || sourceY >= sourceLevelHeight)
            {
                var blankFmt = Resolutions[Math.Clamp(level, 0, Resolutions.Count - 1)].PixelFormat;
                int blankBpp = GetBytesPerPixel(blankFmt);
                return new Bitmap(ID, tileSizeX, tileSizeY, blankFmt, new byte[tileSizeX * tileSizeY * blankBpp], new ZCT(), index, null, true, true);
            }

            sourceW = Math.Min(sourceW, Math.Max(1, sourceLevelWidth - sourceX));
            sourceH = Math.Min(sourceH, Math.Max(1, sourceLevelHeight - sourceY));

            Bitmap sourceTile;
            if (openSlideImage != null || OpenSlideBase != null)
            {
                var slide = openSlideImage ?? OpenSlideBase.SlideImage;
                double sourceDownsample = GetLevelDownsample(sourceLevel);
                long level0X = (long)Math.Round(sourceX * sourceDownsample);
                long level0Y = (long)Math.Round(sourceY * sourceDownsample);
                byte[] sourceBytes = slide.ReadRegion(sourceLevel, level0X, level0Y, sourceW, sourceH);
                if (sourceBytes == null || sourceBytes.Length == 0)
                    return null;

                sourceTile = new Bitmap(
                    ID,
                    sourceW,
                    sourceH,
                    AForge.PixelFormat.Format32bppArgb,
                    sourceBytes,
                    new ZCT(),
                    index,
                    null,
                    true,
                    true);
            }
            else
            {
                sourceTile = await GetTile(
                    index,
                    sourceLevel,
                    sourceX,
                    sourceY,
                    sourceW,
                    sourceH,
                    coordinateOverride,
                    returnRaw).ConfigureAwait(false);
            }

            if (sourceTile == null)
                return null;

            if (overlapW == tileSizeX && overlapH == tileSizeY && sourceTile.Width == tileSizeX && sourceTile.Height == tileSizeY)
                return sourceTile;

            try
            {
                Bitmap resized = ResizeBitmap(sourceTile, overlapW, overlapH);
                var pixelFormat = resized?.PixelFormat ?? sourceTile.PixelFormat;
                var tileCoord = sourceTile.Coordinate;
                var tilePlane = sourceTile.Plane;
                bool littleEndian = sourceTile.LittleEndian;
                int bytesPerPixel = GetBytesPerPixel(pixelFormat);
                byte[] output = new byte[tileSizeX * tileSizeY * bytesPerPixel];
                if (resized != null && resized.Bytes != null)
                {
                    int srcStride = resized.Stride > 0 ? resized.Stride : overlapW * bytesPerPixel;
                    int dstStride = tileSizeX * bytesPerPixel;
                    int copyRowBytes = Math.Min(overlapW * bytesPerPixel, Math.Min(srcStride, dstStride));
                    for (int row = 0; row < overlapH; row++)
                    {
                        int srcOffset = row * srcStride;
                        int dstOffset = row * dstStride;
                        if (srcOffset >= resized.Bytes.Length)
                            break;

                        int available = resized.Bytes.Length - srcOffset;
                        Buffer.BlockCopy(resized.Bytes, srcOffset, output, dstOffset, Math.Min(copyRowBytes, available));
                    }
                }

                if (!ReferenceEquals(resized, sourceTile) && resized != null)
                    resized.Dispose();
                if (sourceTile != null)
                    sourceTile.Dispose();
                return new Bitmap(ID, tileSizeX, tileSizeY, pixelFormat, output, tileCoord, index, tilePlane, littleEndian, true);
            }
            catch
            {
                if (sourceTile != null)
                    sourceTile.Dispose();
                var blankFmt = Resolutions[Math.Clamp(level, 0, Resolutions.Count - 1)].PixelFormat;
                int blankBpp = GetBytesPerPixel(blankFmt);
                return new Bitmap(ID, tileSizeX, tileSizeY, blankFmt, new byte[tileSizeX * tileSizeY * blankBpp], new ZCT(), index, null, true, true);
            }
        }

        public string ID
        {
            get { return id; }
            set { id = value; }
        }
        public int ImageCount
        {
            get
            {
                return Buffers.Count;
            }
        }
        public double PhysicalSizeX
        {
            get
            {
                if (isPyramidal)
                    return Resolutions[Level].PhysicalSizeX;
                else
                if (Plate != null)
                    return Resolutions[serie].PhysicalSizeX;
                else if (Resolutions.Count > 0)
                    return Resolutions[0].PhysicalSizeX;
                else
                    return 0;
            }
        }
        public double PhysicalSizeY
        {
            get
            {
                if (isPyramidal)
                    return Resolutions[Level].PhysicalSizeY;
                else
                 if (Plate != null)
                    return Resolutions[serie].PhysicalSizeY;
                else if (Resolutions.Count > 0)
                    return Resolutions[0].PhysicalSizeY;
                else
                    return 0;
            }
        }
        public double PhysicalSizeZ
        {
            get
            {
                if (isPyramidal)
                    return Resolutions[Level].PhysicalSizeZ;
                else
                if (Plate != null)
                    return Resolutions[serie].PhysicalSizeZ;
                else if (Resolutions.Count > 0)
                    return Resolutions[0].PhysicalSizeZ;
                else
                    return 0;
            }
        }
        public double StageSizeX
        {
            get
            {
                if (isPyramidal)
                    return Resolutions[Level].StageSizeX;
                else
                if (Plate != null)
                    return Resolutions[serie].StageSizeX;
                else
                    return Resolutions[0].StageSizeX;
            }
            
        }
        public double StageSizeY
        {
            get
            {
                if (isPyramidal)
                    return Resolutions[Level].StageSizeY;
                else
                 if (Plate != null)
                    return Resolutions[serie].StageSizeY;
                else
                    return Resolutions[0].StageSizeY;
            }
            
        }
        public double StageSizeZ
        {
            get
            {
                if (isPyramidal)
                    return Resolutions[Level].StageSizeZ;
                else
                if (Plate != null)
                    return Resolutions[serie].StageSizeZ;
                else
                    return Resolutions[0].StageSizeZ;
            }
        }
        AForge.Size s = new AForge.Size(1920, 1080);
        public AForge.Size PyramidalSize { get { return s; } set { s = value; } }
        PointD pyramidalOrigin = new PointD(0, 0);
        public bool UseOSMNegativeY { get; set; } = true;

        public PointD PyramidalOrigin
        {
            get
            {
                return pyramidalOrigin;
            }
            set
            {
                pyramidalOrigin.X = value.X;
                pyramidalOrigin.Y = value.Y;
            }
        }
        public int series
        {
            get
            {
                return imageInfo.Series;
            }
            set
            {
                imageInfo.Series = value;
            }
        }

        static volatile bool initialized = false;
        OpenSlideBase openslideBase;
        public OpenSlideBase OpenSlideBase { get { return openslideBase; } }
        SlideBase slideBase;
        public SlideBase SlideBase { get { return slideBase; } set { slideBase = value; } }

        /// <summary>
        /// Clears the pyramidal tile cache so the next render fetches fresh tiles
        /// for the current ZCT coordinate instead of returning stale ones.
        /// </summary>
        public void InvalidateTileCache()
        {
            slideBase?.cache?.Clear();
            openslideBase?.cache?.Clear();
        }
        public Channel RChannel
        {
            get
            {
                if(Channels.Count >= 3)
                    return Channels[rgbChannels[0]];
                else
                    return Channels[0];
            }
        }
        public Channel GChannel
        {
            get
            {
                if (Channels.Count >= 3)
                    return Channels[rgbChannels[1]];
                else
                    return Channels[0];
            }
        }
        public Channel BChannel
        {
            get
            {
                if (Channels.Count >= 3)
                    return Channels[rgbChannels[2]];
                else
                    return Channels[0];
            }
        }
        private List<ROI> annotationsR = new List<ROI>();
        public List<ROI> AnnotationsR
        {
            get
            {
                return GetAnnotations(Coordinate.Z, RChannel.Index, Coordinate.T);
            }
        }
        private List<ROI> annotationsG = new List<ROI>();
        public List<ROI> AnnotationsG
        {
            get
            {
                return GetAnnotations(Coordinate.Z, GChannel.Index, Coordinate.T);
            }
        }
        private List<ROI> annotationsB = new List<ROI>();
        public List<ROI> AnnotationsB
        {
            get
            {
                return GetAnnotations(Coordinate.Z, BChannel.Index, Coordinate.T);
            }
        }
        public class ImageJDesc
        {
            public string ImageJ;
            public int images = 0;
            public int channels = 0;
            public int slices = 0;
            public int frames = 0;
            public bool hyperstack;
            public string mode;
            public string unit;
            public string? zUnit;
            public string timeUnit = "sec";
            public double finterval = 0;
            public double spacing = 0;
            public bool loop;
            public double min = 0;
            public double max = 0;
            public int count;
            public bool bit8color = false;

            /// The function "FromImage" takes a BioImage object and sets the properties of an
            /// ImageJDesc object based on the properties of the BioImage object.
            /// 
            /// @param BioImage The BioImage parameter represents an object that contains information
            /// about a biological image, such as the number of images, channels, slices, and frames, as
            /// well as other properties like frame interval, physical size, and channel ranges.
            /// 
            /// @return The method is returning an instance of the ImageJDesc class.
            public ImageJDesc FromImage(BioImage b)
            {
                ImageJ = "";
                images = b.ImageCount;
                channels = b.SizeC;
                slices = b.SizeZ;
                frames = b.SizeT;
                hyperstack = true;
                mode = "grayscale";
                unit = "micron";
                finterval = b.frameInterval;
                spacing = b.PhysicalSizeZ;
                loop = false;
                /*
                double dmax = double.MinValue;
                double dmin = double.MaxValue;
                foreach (Channel c in b.Channels)
                {
                    if(dmax < c.Max)
                        dmax = c.Max;
                    if(dmin > c.Min)
                        dmin = c.Min;
                }
                min = dmin;
                max = dmax;
                */
                min = b.Channels[0].RangeR.Min;
                max = b.Channels[0].RangeR.Max;
                return this;
            }
            /// It returns a string that contains the values of all the variables in the imagej image
            /// 
            /// @return A string representation of the imagej image data.
            public string GetString()
            {
                string s = "";
                s += "ImageJ=" + ImageJ + "\n";
                s += "images=" + images + "\n";
                s += "channels=" + channels.ToString() + "\n";
                s += "slices=" + slices.ToString() + "\n";
                s += "frames=" + frames.ToString() + "\n";
                s += "hyperstack=" + hyperstack.ToString() + "\n";
                s += "mode=" + mode.ToString() + "\n";
                s += "unit=" + unit.ToString() + "\n";
                s += "finterval=" + finterval.ToString() + "\n";
                s += "spacing=" + spacing.ToString() + "\n";
                s += "loop=" + loop.ToString() + "\n";
                s += "min=" + min.ToString() + "\n";
                s += "max=" + max.ToString() + "\n";
                return s;
            }
            /// It sets the string to the value of the parameter.
            /// 
            /// @param desc The description of the string.
            public void SetString(string desc)
            {
                string[] lines = desc.Split(new string[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                int maxlen = 20;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i < maxlen)
                    {
                        string[] sp = lines[i].Split('=');
                        if (sp[0] == "ImageJ")
                            ImageJ = sp[1];
                        if (sp[0] == "images")
                            images = int.Parse(sp[1], CultureInfo.InvariantCulture);
                        if (sp[0] == "channels")
                            channels = int.Parse(sp[1], CultureInfo.InvariantCulture);
                        if (sp[0] == "slices")
                            slices = int.Parse(sp[1], CultureInfo.InvariantCulture);
                        if (sp[0] == "frames")
                            frames = int.Parse(sp[1], CultureInfo.InvariantCulture);
                        if (sp[0] == "hyperstack")
                            hyperstack = bool.Parse(sp[1]);
                        if (sp[0] == "mode")
                            mode = sp[1];
                        if (sp[0] == "unit")
                            unit = sp[1];
                        if (sp[0] == "zunit")
                            zUnit = sp[1];
                        if (sp[0] == "tunit")
                            timeUnit = sp[1];
                        if (sp[0] == "finterval")
                            double.TryParse(sp[1], NumberStyles.Float, CultureInfo.InvariantCulture, out finterval);
                        if (sp[0] == "spacing")
                            double.TryParse(sp[1], NumberStyles.Float, CultureInfo.InvariantCulture, out spacing);
                        if (sp[0] == "loop")
                            loop = bool.Parse(sp[1]);
                        if (sp[0] == "min")
                            min = double.Parse(sp[1], CultureInfo.InvariantCulture);
                        if (sp[0] == "max")
                            max = double.Parse(sp[1], CultureInfo.InvariantCulture);
                        if (sp[0] == "8bitcolor")
                            bit8color = bool.Parse(sp[1]);
                    }
                    else
                        return;
                }

            }
        }
        public int SizeX
        {
            get
            {
                // Pyramid buffers, when present, are only a display preview/tile and
                // are not the dimensions of the image. Resolution level 0 is the
                // authoritative full-resolution geometry.
                if (isPyramidal && Resolutions.Count > 0 && Resolutions[0].SizeX > 0)
                    return Resolutions[0].SizeX;
                if (Buffers.Count > 0)
                    return Buffers[0].SizeX;
                if (Resolutions.Count > 0)
                    return Resolutions[0].SizeX;
                return 0;
            }
        }
        public int SizeY
        {
            get
            {
                if (isPyramidal && Resolutions.Count > 0 && Resolutions[0].SizeY > 0)
                    return Resolutions[0].SizeY;
                if (Buffers.Count > 0)
                    return Buffers[0].SizeY;
                if (Resolutions.Count > 0)
                    return Resolutions[0].SizeY;
                return 0;
            }
        }
        public int SizeZ
        {
            get { return sizeZ; }
        }
        public int SizeC
        {
            get
            {
                return sizeC;
            }
        }
        public int SizeT
        {
            get { return sizeT; }
        }
        public static bool Planes = false;
        public enum Order
        {
            ZCT,
            CZT,
            TCZ
        }
        public double Magnification
        {
            get; set;
        }
        public Order StackOrder
        {
            get; set;
        }
        public object Tag { get; set; }
        public IntRange RRange
        {
            get
            {
                return RChannel.RangeR;
            }
        }
        public IntRange GRange
        {
            get
            {
                return GChannel.RangeG;
            }
        }
        public IntRange BRange
        {
            get
            {
                return BChannel.RangeB;
            }
        }
        public Bitmap SelectedBuffer
        {
            get
            {
                return Buffers[GetFrameIndex(Coordinate.Z, Coordinate.C, Coordinate.T)];
            }
        }
        public Stopwatch watch = new Stopwatch();
        public bool isRGB
        {
            get
            {
                if (RGBChannelCount == 3 || RGBChannelCount == 4)
                    return true;
                else
                    return false;
            }
        }
        public bool isTime
        {
            get
            {
                if (SizeT > 1)
                    return true;
                else
                    return false;
            }
        }
        public bool isSeries
        {
            get
            {
                if (seriesCount > 1)
                    return true;
                else
                    return false;
            }
        }
        public bool isPyramidal
        {
            get
            {
                return Type == ImageType.pyramidal || Resolutions.Count > 1;
            }
        }
        public string file;
        private bool useInMemoryBuffersAsSource;
        private string? temporaryZarrDirectory;

        internal void UseInMemoryBuffersAsSource()
        {
            // A processed ImageJ result may retain the input path through its
            // ImagePlus title. Its authoritative pixels are nevertheless the
            // newly created Buffers, even when the friendly filename ends in
            // .zarr. Keep the display name while preventing tile reads from the
            // stale input store during a subsequent command.
            file = string.Empty;
            useInMemoryBuffersAsSource = true;
        }

        internal static string CreateTemporaryZarrPath(string suffix)
        {
            string? startupPath = Path.GetDirectoryName(Environment.ProcessPath);
            if (string.IsNullOrWhiteSpace(startupPath))
                startupPath = AppContext.BaseDirectory;

            string tempRoot = Path.Combine(startupPath, "Temp");
            Directory.CreateDirectory(tempRoot);
            return Path.Combine(tempRoot, Guid.NewGuid().ToString("N") + suffix);
        }

        internal void OwnTemporaryZarr(string path)
        {
            temporaryZarrDirectory = path;
        }

        internal static void DeleteTemporaryZarr(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            string? startupPath = Path.GetDirectoryName(Environment.ProcessPath);
            if (string.IsNullOrWhiteSpace(startupPath))
                startupPath = AppContext.BaseDirectory;

            string tempRoot = Path.GetFullPath(Path.Combine(startupPath, "Temp"));
            string fullPath = Path.GetFullPath(path);
            string rootPrefix = tempRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                if (Directory.Exists(fullPath))
                    Directory.Delete(fullPath, true);
                else if (File.Exists(fullPath))
                    File.Delete(fullPath);

                if (Directory.Exists(tempRoot) && !Directory.EnumerateFileSystemEntries(tempRoot).Any())
                    Directory.Delete(tempRoot);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Could not delete temporary Zarr '{fullPath}': {ex.Message}");
            }
        }
        static string stat;
        public static string Status
        {
            get
            {
                return stat;
            }
            set
            {
                stat = value;
                Console.WriteLine(stat);
            }
        }
        public static string progFile;
        public static bool Initialized
        {
            get
            {
                return initialized;
            }
        }
        /// Converts a 16-bit image to an 8-bit image
        public void To8Bit()
        {
            if (Buffers[0].RGBChannelsCount == 4)
                To24Bit();
            PixelFormat px = Buffers[0].PixelFormat;
            if (px == PixelFormat.Format8bppIndexed)
                return;
            if (px == PixelFormat.Format48bppRgb)
            {
                To24Bit();
                List<AForge.Bitmap> bfs = new List<AForge.Bitmap>();
                int index = 0;
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Bitmap[] bs = Bitmap.RGB24To8(Buffers[i]);
                    Bitmap br = new Bitmap(ID, bs[2], new ZCT(Buffers[i].Coordinate.Z, 0, Buffers[i].Coordinate.T), index, Buffers[i].Plane);
                    Bitmap bg = new Bitmap(ID, bs[1], new ZCT(Buffers[i].Coordinate.Z, 1, Buffers[i].Coordinate.T), index + 1, Buffers[i].Plane);
                    Bitmap bb = new Bitmap(ID, bs[0], new ZCT(Buffers[i].Coordinate.Z, 2, Buffers[i].Coordinate.T), index + 2, Buffers[i].Plane);
                    for (int b = 0; b < 3; b++)
                    {
                        bs[b].Dispose();
                    }
                    bs = null;
                    br.Stats = Statistics.FromBytes(br);
                    bg.Stats = Statistics.FromBytes(bg);
                    bb.Stats = Statistics.FromBytes(bb);
                    bfs.Add(br);
                    bfs.Add(bg);
                    bfs.Add(bb);
                    index += 3;
                }
                Buffers = bfs;
                UpdateCoords(SizeZ, 3, SizeT);
            }
            else
            if (px == PixelFormat.Format24bppRgb)
            {
                List<Bitmap> bfs = new List<Bitmap>();
                int index = 0;
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Bitmap[] bs = Bitmap.RGB24To8(Buffers[i]);
                    Bitmap br = new Bitmap(ID, bs[2], new ZCT(Buffers[i].Coordinate.Z, 0, Buffers[i].Coordinate.T), index, Buffers[i].Plane);
                    Bitmap bg = new Bitmap(ID, bs[1], new ZCT(Buffers[i].Coordinate.Z, 1, Buffers[i].Coordinate.T), index + 1, Buffers[i].Plane);
                    Bitmap bb = new Bitmap(ID, bs[0], new ZCT(Buffers[i].Coordinate.Z, 2, Buffers[i].Coordinate.T), index + 2, Buffers[i].Plane);
                    for (int b = 0; b < 3; b++)
                    {
                        bs[b].Dispose();
                        bs[b] = null;
                    }
                    bs = null;
                    br.Stats = Statistics.FromBytes(br);
                    bg.Stats = Statistics.FromBytes(bg);
                    bb.Stats = Statistics.FromBytes(bb);
                    bfs.Add(br);
                    bfs.Add(bg);
                    bfs.Add(bb);
                    index += 3;
                }
                Buffers = bfs;
                UpdateCoords(SizeZ, 3, SizeT);
                Channels.Clear();
                Channels.Add(new Channel(0, 8, 1));
                Channels.Add(new Channel(0, 8, 1));
                Channels.Add(new Channel(0, 8, 1));
            }
            else
            if (px == PixelFormat.Format16bppGrayScale)
            {
                foreach (var item in Buffers)
                {
                    item.To8Bit();
                }
            }
            else
            if (px == PixelFormat.Float)
            {
                foreach (var item in Buffers)
                {
                    if (Statistics.StackMax <= 1)
                        item.To8Bit(true);
                    else
                        item.To8Bit(false);
                }
            }
            AutoThreshold(this, true);
            StackThreshold(false);
        }
        /// Converts the image to 16 bit.
        public void To16Bit()
        {
            if (Buffers[0].RGBChannelsCount == 4)
                To24Bit();
            if (Buffers[0].PixelFormat == PixelFormat.Format16bppGrayScale)
                return;
            if (Buffers[0].PixelFormat == PixelFormat.Format48bppRgb)
            {
                List<Bitmap> bfs = new List<Bitmap>();
                int index = 0;
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Array.Reverse(Buffers[i].Bytes);
                    Bitmap[] bs = Bitmap.RGB48To16(ID, SizeX, SizeY, Buffers[i].Stride, Buffers[i].Bytes, Buffers[i].Coordinate, index, Buffers[i].Plane);
                    bfs.AddRange(bs);
                    index += 3;
                }
                Buffers = bfs;
                UpdateCoords(SizeZ, SizeC * 3, SizeT);
                if (Channels[0].SamplesPerPixel == 3)
                {
                    Channel c = Channels[0].Copy();
                    c.SamplesPerPixel = 1;
                    c.range = new IntRange[1];
                    Channels.Clear();
                    Channels.Add(c);
                    Channels.Add(c.Copy());
                    Channels.Add(c.Copy());
                    Channels[1].Index = 1;
                    Channels[2].Index = 2;
                }
            }
            else if (Buffers[0].PixelFormat == PixelFormat.Format8bppIndexed)
            {
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i] = AForge.Imaging.Image.Convert8bppTo16bpp(Buffers[i]);
                }
                for (int c = 0; c < Channels.Count; c++)
                {
                    for (int i = 0; i < Channels[c].range.Length; i++)
                    {
                        Channels[c].range[i].Min = (int)(((float)Channels[c].range[i].Min / (float)byte.MaxValue) * ushort.MaxValue);
                        Channels[c].range[i].Max = (int)(((float)Channels[c].range[i].Max / (float)byte.MaxValue) * ushort.MaxValue);
                    }
                    Channels[c].BitsPerPixel = 16;
                }
            }
            else if (Buffers[0].PixelFormat == PixelFormat.Format24bppRgb)
            {
                To48Bit();
                To16Bit();
            }
            else if (Buffers[0].PixelFormat == PixelFormat.Float)
            {
                for (int i = 0; i < Buffers.Count; i++)
                {
                    if (Statistics.StackMax <= 1)
                        Buffers[i].To16Bit(true);
                    else
                        Buffers[i].To16Bit(false);
                }
            }

            foreach (var item in Buffers)
            {
                item.Stats = Statistics.FromBytes(item);
            }
            AutoThreshold(this, true);
            StackThreshold(true);
        }
        /// Converts the image to 24 bit.
        public void To24Bit()
        {
            if (Buffers[0].PixelFormat == PixelFormat.Format24bppRgb)
                return;
            if (Buffers[0].PixelFormat == PixelFormat.Format32bppArgb || Buffers[0].PixelFormat == PixelFormat.Format32bppRgb)
            {
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i] = Bitmap.To24Bit(Buffers[i]);
                }
                if (Channels.Count == 4)
                {
                    Channels.RemoveAt(0);
                }
                else
                {
                    Channels[0].SamplesPerPixel = 3;
                }
            }
            else
            if (Buffers[0].PixelFormat == PixelFormat.Format48bppRgb)
            {
                //We run 8bit so we get 24 bit rgb.
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i] = AForge.Imaging.Image.Convert16bppTo8bpp(Buffers[i]);
                    Buffers[i].SwitchRedBlue();
                }
            }
            else
            if (Buffers[0].PixelFormat == PixelFormat.Format16bppGrayScale)
            {
                //We run 8bit so we get 24 bit rgb.
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i] = AForge.Imaging.Image.Convert16bppTo8bpp(Buffers[i]);
                }
                To24Bit();
            }
            else if(Buffers[0].PixelFormat == PixelFormat.Format8bppIndexed)
            {
                List<Bitmap> bms = new List<Bitmap>();
                int originalZ = SizeZ;
                int originalC = SizeC;
                int originalT = SizeT;
                bool combineChannels = originalC == 3 && Buffers.Count >= originalZ * originalC * originalT;
                if (combineChannels)
                {
                    for (int t = 0; t < originalT; t++)
                    {
                        for (int z = 0; z < originalZ; z++)
                        {
                            Bitmap red = Buffers[GetFrameIndex(z, 0, t)];
                            Bitmap green = Buffers[GetFrameIndex(z, 1, t)];
                            Bitmap blue = Buffers[GetFrameIndex(z, 2, t)];
                            bms.Add(Bitmap.RGB8To24(new Bitmap[] { red, green, blue }));
                        }
                    }
                }
                else
                {
                    // A single grayscale plane is a valid source for a 24-bit
                    // image. Replicate it into R, G and B instead of assuming
                    // that two additional channel buffers exist.
                    foreach (Bitmap buffer in Buffers)
                        bms.Add(Bitmap.RGB8To24(new Bitmap[] { buffer, buffer, buffer }));
                }
                Buffers.Clear();
                Buffers.AddRange(bms);
                UpdateCoords(originalZ, combineChannels ? 1 : originalC, originalT, StackOrder);
                if (combineChannels && Channels.Count > 0)
                {
                    Channel channel = Channels[0].Copy();
                    channel.SamplesPerPixel = 3;
                    channel.range = new IntRange[3]
                    {
                        new IntRange(0, byte.MaxValue),
                        new IntRange(0, byte.MaxValue),
                        new IntRange(0, byte.MaxValue)
                    };
                    Channels.Clear();
                    Channels.Add(channel);
                }
                else
                {
                    foreach (Channel channel in Channels)
                        channel.SamplesPerPixel = 3;
                }
            }
            foreach (var item in Buffers)
            {
                item.Stats = Statistics.FromBytes(item);
            }
            AutoThreshold(this, true);
            StackThreshold(false);
        }
        /// Converts the image to 32 bit.
        public void To32Bit()
        {
            if (Buffers[0].PixelFormat == PixelFormat.Format32bppArgb)
                return;
            if (Buffers[0].PixelFormat != PixelFormat.Format24bppRgb)
            {
                To24Bit();
            }
            for (int i = 0; i < Buffers.Count; i++)
            {
                UnmanagedImage b = Bitmap.To32Bit(Buffers[i]);
                Buffers[i].Image = b;
            }
            AutoThreshold(this, true);
        }
        /// It converts a 16 bit image to a 48 bit image
        /// 
        /// @return A list of Bitmaps.
        public void To48Bit()
        {
            if (Buffers[0].RGBChannelsCount == 4)
                To24Bit();
            if (Buffers[0].PixelFormat == PixelFormat.Format48bppRgb)
                return;
            if (Buffers[0].PixelFormat == PixelFormat.Format8bppIndexed || Buffers[0].PixelFormat == PixelFormat.Format16bppGrayScale)
            {
                if (Buffers[0].PixelFormat == PixelFormat.Format8bppIndexed)
                {
                    for (int i = 0; i < Buffers.Count; i++)
                    {
                        Buffers[i].Image = AForge.Imaging.Image.Convert8bppTo16bpp(Buffers[i]);
                    }
                }
                List<Bitmap> bfs = new List<Bitmap>();
                if (Buffers.Count % 3 != 0 && Buffers.Count % 2 != 0)
                    for (int i = 0; i < Buffers.Count; i++)
                    {
                        Bitmap bs = new Bitmap(ID, SizeX, SizeY, Buffers[i].PixelFormat, Buffers[i].Bytes, new ZCT(Buffers[i].Coordinate.Z, 0, Buffers[i].Coordinate.T), i, Buffers[i].Plane);
                        Bitmap bbs = Bitmap.RGB16To48(bs);
                        bs.Dispose();
                        bs = null;
                        bfs.Add(bbs);
                    }
                else
                    for (int i = 0; i < Buffers.Count; i += Channels.Count)
                    {
                        Bitmap[] bs = new Bitmap[3];
                        bs[0] = new Bitmap(ID, SizeX, SizeY, Buffers[i].PixelFormat, Buffers[i].Bytes, new ZCT(Buffers[i].Coordinate.Z, 0, Buffers[i].Coordinate.T), i, Buffers[i].Plane);
                        bs[1] = new Bitmap(ID, SizeX, SizeY, Buffers[i + 1].PixelFormat, Buffers[i + 1].Bytes, new ZCT(Buffers[i + 1].Coordinate.Z, 0, Buffers[i + 1].Coordinate.T), i + 1, Buffers[i + 1].Plane);
                        if (Channels.Count > 2)
                            bs[2] = new Bitmap(ID, SizeX, SizeY, Buffers[i + 2].PixelFormat, Buffers[i + 2].Bytes, new ZCT(Buffers[i].Coordinate.Z, 0, Buffers[i + 2].Coordinate.T), i + 2, Buffers[i].Plane);
                        Bitmap bbs = Bitmap.RGB16To48(bs);
                        for (int b = 0; b < 3; b++)
                        {
                            if (bs[b] != null)
                                bs[b].Dispose();
                            bs[b] = null;
                        }
                        bfs.Add(bbs);
                    }
                Buffers = bfs;
                UpdateCoords(SizeZ, 1, SizeT);
                Channel c = Channels[0].Copy();
                c.SamplesPerPixel = 3;
                rgbChannels[0] = 0;
                rgbChannels[1] = 0;
                rgbChannels[2] = 0;
                Channels.Clear();
                Channels.Add(c);
            }
            else
            if (Buffers[0].PixelFormat == PixelFormat.Format24bppRgb || Buffers[0].PixelFormat == PixelFormat.Format32bppArgb)
            {
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i] = AForge.Imaging.Image.Convert8bppTo16bpp(Buffers[i]);
                    Buffers[i].SwitchRedBlue();
                }
            }
            else
            {
                int index = 0;
                List<Bitmap> buffers = new List<Bitmap>();
                for (int i = 0; i < Buffers.Count; i += 3)
                {
                    Bitmap[] bf = new Bitmap[3];
                    bf[0] = Buffers[i];
                    bf[1] = Buffers[i + 1];
                    bf[2] = Buffers[i + 2];
                    Bitmap inf = Bitmap.RGB16To48(bf);
                    buffers.Add(inf);
                    for (int b = 0; b < 3; b++)
                    {
                        bf[b].Dispose();
                    }
                    index++;
                }
                Buffers = buffers;
                UpdateCoords(SizeZ, 1, SizeT);
            }
            AutoThreshold(this, true);
            StackThreshold(true);
        }
        public void ToShort()
        {
            foreach (var b in Buffers)
            {
                b.ToShort();
            }
            AutoThreshold(this, true);
            StackThreshold(false);
            Recorder.Record($"{this}.ToShort();");
        }
        public void ToFloat()
        {
            foreach (var b in Buffers)
            {
                b.ToFloat();
                b.Stats = Statistics.FromBytes(b);
            }
            AutoThreshold(this, true);
            StackThreshold(false);
            Recorder.Record($"{this}.ToFloat();");
        }
        public int? MacroResolution { get; set; }
        public int? LabelResolution { get; set; }
        /*
        void SetLabelMacroResolutions(Resolution[] ress, List<Tuple<int, int>> prs, int serie)
        {
            AForge.Size s = new AForge.Size(int.MaxValue, int.MaxValue);
            bool noMacro = true;
            PixelFormat pf = ress[0].PixelFormat;
            for (int r = 0; r < prs[serie].Item2 - prs[serie].Item1; r++)
            {
                var res = ress[r];
                if (res.SizeX < s.Width && res.SizeY < s.Height)
                {
                    //If the pixel format changes it means this is the macro resolution.
                    if (pf != res.PixelFormat)
                    {
                        noMacro = false;
                        break;
                    }
                    pf = res.PixelFormat;
                    s = new AForge.Size(res.SizeX, res.SizeY);
                }
                else
                {
                    //If this level is bigger than the previous this is the macro resolution.
                    noMacro = false;
                    int mac = ress.Count() - 1;
                    int lab = ress.Count() - 2;
                    Resolutions.Add(ress[ress.Count() - 1]);
                    Resolutions.Add(ress[ress.Count() - 2]);
                    LabelResolution = mac;
                    MacroResolution = lab;
                    return;
                }
            }
            /*
            if(!LabelResolution.HasValue)
            {
                Resolutions.Add(ress[ress.Count() - 1]);
                Resolutions.Add(ress[ress.Count() - 2]);
                LabelResolution = Resolutions.Count - 1;
                MacroResolution = Resolutions.Count - 2;
            }
            */
        public void RotateFlip(AForge.RotateFlipType rot)
        {
            for (int i = 0; i < Buffers.Count; i++)
            {
                Buffers[i].RotateFlip(rot);
            }
            Volume = new VolumeD(new Point3D(StageSizeX, StageSizeY, StageSizeZ), new Point3D(PhysicalSizeX * SizeX, PhysicalSizeY * SizeY, PhysicalSizeZ * SizeZ));
        }
        /// Bake(int rmin, int rmax, int gmin, int gmax, int bmin, int bmax)
        /// 
        /// @param rmin The minimum value of the red channel.
        /// @param rmax The maximum value of the red channel.
        /// @param gmin The minimum value of the green channel.
        /// @param gmax The maximum value of the green channel.
        /// @param bmin The minimum value of the blue channel.
        /// @param bmax The maximum value of the blue channel.
        public void Bake(int rmin, int rmax, int gmin, int gmax, int bmin, int bmax)
        {
            Bake(new IntRange(rmin, rmax), new IntRange(gmin, gmax), new IntRange(bmin, bmax));
        }
        /// It takes a range of values for each channel, and creates a new image with the filtered
        /// values
        /// 
        /// @param IntRange 
        /// @param IntRange 
        /// @param IntRange 
        public void Bake(IntRange rf, IntRange gf, IntRange bf)
        {
            BioImage bm = new BioImage(Images.GetImageName(ID));
            bm = CopyInfo(this, true, true);
            for (int i = 0; i < Buffers.Count; i++)
            {
                ZCT co = Buffers[i].Coordinate;
                UnmanagedImage b = GetFiltered(i, rf, gf, bf);
                Bitmap inf = new Bitmap(bm.ID, b, co, i);
                bm.SetFrameIndex(co.Z, co.C, co.T, i);
                bm.Buffers.Add(inf);
            }
            foreach (Channel item in bm.Channels)
            {
                for (int i = 0; i < item.range.Length; i++)
                {
                    item.range[i].Min = 0;
                    if (bm.bitsPerPixel > 8)
                        item.range[i].Max = ushort.MaxValue;
                    else
                        item.range[i].Max = 255;
                }
            }
            AutoThreshold(bm, true);
            Images.AddImage(bm);
        }
        /// It takes a list of images and assigns them to a 3D array of coordinates
        public void UpdateCoords()
        {
            Coords = new int[SizeZ, SizeC, SizeT];
            int i = 0;
            for (int z = 0; z < SizeZ; z++)
            {
                for (int c = 0; c < SizeC; c++)
                {
                    for (int t = 0; t < SizeT; t++)
                    {
                        Coords[z, c, t] = i;
                        i++;
                    }
                }
            }
        }
        /// It takes the number of Z, C, and T planes in the image and then assigns each image buffer a
        /// coordinate in the ZCT space
        /// 
        /// @param sz size of the Z dimension
        /// @param sc number of channels
        /// @param st number of time points
        public void UpdateCoords(int sz, int sc, int st)
        {
            sizeZ = sz;
            sizeC = sc;
            sizeT = st;
            Coords = new int[sz, sc, st];
            int i = 0;
            for (int z = 0; z < sz; z++)
            {
                for (int c = 0; c < sc; c++)
                {
                    for (int t = 0; t < st; t++)
                    {
                        Coords[z, c, t] = i;
                            i++;
                    }
                }
            }

        }
        /// It takes a list of images and assigns them to a 3D array of coordinates
        /// 
        /// @param sz size of the Z dimension
        /// @param sc number of channels
        /// @param st number of time points
        /// @param order XYCZT or XYZCT
        public void UpdateCoords(int sz, int sc, int st, Order order)
        {
            int z = 0;
            int c = 0;
            int t = 0;
            sizeZ = sz;
            sizeC = sc;
            sizeT = st;
            Coords = new int[sz, sc, st];
            int fr = sz * sc * st;
            if (order == Order.CZT)
            {
                for (int im = 0; im < fr; im++)
                {
                    ZCT co = new ZCT(z, c, t);
                    SetFrameIndex(co.Z, co.C, co.T, im);
                    if (c < SizeC - 1)
                        c++;
                    else
                    {
                        c = 0;
                        if (z < SizeZ - 1)
                            z++;
                        else
                        {
                            z = 0;
                            if (t < SizeT - 1)
                                t++;
                            else
                                t = 0;
                        }
                    }
                }
            }
            else if (order == Order.ZCT)
            {
                for (int im = 0; im < fr; im++)
                {
                    ZCT co = new ZCT(z, c, t);
                    SetFrameIndex(co.Z, co.C, co.T, im);
                    if (z < SizeZ - 1)
                        z++;
                    else
                    {
                        z = 0;
                        if (c < SizeC - 1)
                            c++;
                        else
                        {
                            c = 0;
                            if (t < SizeT - 1)
                                t++;
                            else
                                t = 0;
                        }
                    }
                }
            }
            else
            {
                //Order.TZC 
                for (int im = 0; im < fr; im++)
                {
                    ZCT co = new ZCT(z, c, t);
                    SetFrameIndex(co.Z, co.C, co.T, im);
                    if (t < SizeT - 1)
                        t++;
                    else
                    {
                        t = 0;
                        if (z < SizeZ - 1)
                            z++;
                        else
                        {
                            z = 0;
                            if (c < SizeC - 1)
                                c++;
                            else
                                c = 0;
                        }
                    }
                }
            }
        }
        /// Convert a physical size to an image size
        /// 
        /// @param d the distance in microns
        /// 
        /// @return The value of d divided by the physicalSizeX.
        public double ToImageSizeX(double d)
        {
            return d / PhysicalSizeX;
        }
        /// Convert a physical size in Y direction to an image size in Y direction
        /// 
        /// @param d the distance in microns
        /// 
        /// @return The return value is the value of the parameter d divided by the value of the
        /// physicalSizeY field.
        public double ToImageSizeY(double d)
        {
            return d / PhysicalSizeY;
        }
        /// > Convert a stage coordinate to an image coordinate
        /// 
        /// @param x the x coordinate of the point in the image
        /// 
        /// @return The return value is a double.
        public double ToImageSpaceX(double x)
        {
            if (isPyramidal)
                return x;
            return (float)((x - StageSizeX) / PhysicalSizeX);
        }
        /// > Convert a Y coordinate from stage space to image space
        /// 
        /// @param y the y coordinate of the point in the image
        /// 
        /// @return The return value is the y-coordinate of the image.
        public double ToImageSpaceY(double y)
        {
            if (isPyramidal)
                return y;
            return (float)((y - StageSizeY) / PhysicalSizeY);
        }
        /// Convert a point in the stage coordinate system to a point in the image coordinate system
        /// 
        /// @param PointD 
        /// 
        /// @return A PointF object.
        public PointD ToImageSpace(PointD p)
        {
            PointD pp = new PointD();
            pp.X = (float)((p.X - StageSizeX) / PhysicalSizeX);
            pp.Y = (float)((p.Y - StageSizeY) / PhysicalSizeY);
            return pp;
        }
        /// Convert a list of points from stage space to image space
        /// 
        /// @param p List of points in stage space
        /// 
        /// @return A PointD array.
        public PointD[] ToImageSpace(List<PointD> p)
        {
            PointD[] ps = new PointD[p.Count];
            for (int i = 0; i < p.Count; i++)
            {
                PointD pp = new PointD();
                pp.X = ((p[i].X - StageSizeX) / PhysicalSizeX);
                pp.Y = ((p[i].Y - StageSizeY) / PhysicalSizeY);
                ps[i] = pp;
            }
            return ps;
        }
        /// > The function takes a list of points in the stage coordinate system and returns a list of
        /// points in the image coordinate system
        /// 
        /// @param p the points to be converted
        /// 
        /// @return A PointF[]
        public PointF[] ToImageSpace(PointF[] p)
        {
            PointF[] ps = new PointF[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                PointF pp = new PointF();
                pp.X = (float)((p[i].X - StageSizeX) / PhysicalSizeX);
                pp.Y = (float)((p[i].Y - StageSizeY) / PhysicalSizeY);
                ps[i] = pp;
            }
            return ps;
        }
        /// > Convert a rectangle in physical space to a rectangle in image space
        /// 
        /// @param RectangleD 
        /// 
        /// @return A RectangleF object.
        public RectangleF ToImageSpace(RectangleD p)
        {
            RectangleF r = new RectangleF();
            Point pp = new Point();
            r.X = (int)((p.X - StageSizeX) / PhysicalSizeX);
            r.Y = (int)((p.Y - StageSizeY) / PhysicalSizeY);
            r.Width = (int)(p.W / PhysicalSizeX);
            r.Height = (int)(p.H / PhysicalSizeY);
            return r;
        }
        /// > This function converts a point in the image space to a point in the stage space
        /// 
        /// @param PointD A class that contains an X and Y coordinate.
        /// 
        /// @return A PointD object.
        public PointD ToStageSpace(PointD p)
        {
            if (isPyramidal)
                return ToStageSpace(p, Level);

            return new PointD(p.X * PhysicalSizeX + Volume.Location.X, p.Y * PhysicalSizeY + Volume.Location.Y);
        }
        /// Convert a point in the image space to a point in the stage space
        /// 
        /// @param PointD A point in the image space
        /// @param resolution the resolution of the image (0, 1, 2, 3, 4)
        /// 
        /// @return A PointD object.
        public PointD ToStageSpace(PointD p, int resolution)
        {
            var level = Resolutions[resolution];
            double stageX = IsZarrSource ? level.StageSizeX : Volume.Location.X;
            double stageY = IsZarrSource ? level.StageSizeY : Volume.Location.Y;
            return new PointD(p.X * level.PhysicalSizeX + stageX, p.Y * level.PhysicalSizeY + stageY);
        }
        /// > The function takes a point in the volume space and converts it to a point in the stage
        /// space
        /// 
        /// @param PointD A custom class that holds an X and Y coordinate.
        /// @param physicalSizeX The width of the stage in mm
        /// @param physicalSizeY The height of the stage in mm
        /// @param volumeX The X coordinate of the top left corner of the volume in stage space.
        /// @param volumeY The Y position of the top left corner of the volume in stage space.
        /// 
        /// @return A PointD object.
        public static PointD ToStageSpace(PointD p, double physicalSizeX, double physicalSizeY, double volumeX, double volumeY)
        {
            PointD pp = new PointD();
            pp.X = ((p.X * physicalSizeX) + volumeX);
            pp.Y = ((p.Y * physicalSizeY) + volumeY);
            return pp;
        }
        /// > Convert a rectangle from the coordinate space of the image to the coordinate space of the
        /// stage
        /// 
        /// @param RectangleD A rectangle with double precision coordinates.
        /// 
        /// @return A RectangleD object.
        public RectangleD ToStageSpace(RectangleD p)
        {
            RectangleD r = new RectangleD();
            r.X = ((p.X * PhysicalSizeX) + Volume.Location.X);
            r.Y = ((p.Y * PhysicalSizeY) + Volume.Location.Y);
            r.W = (p.W * PhysicalSizeX);
            r.H = (p.H * PhysicalSizeY);
            return r;
        }
        /// > This function takes a rectangle in the coordinate space of the image and converts it to
        /// the coordinate space of the stage
        /// 
        /// @param RectangleD A rectangle with double precision.
        /// @param physicalSizeX The width of the physical screen in pixels
        /// @param physicalSizeY The height of the stage in pixels
        /// @param volumeX The X position of the volume in stage space.
        /// @param volumeY The Y position of the top of the volume in stage space.
        /// 
        /// @return A RectangleD object.
        public static RectangleD ToStageSpace(RectangleD p, double physicalSizeX, double physicalSizeY, double volumeX, double volumeY)
        {
            RectangleD r = new RectangleD();
            r.X = ((p.X * physicalSizeX) + volumeX);
            r.Y = ((p.Y * physicalSizeY) + volumeY);
            r.W = (p.W * physicalSizeX);
            r.H = (p.H * physicalSizeY);
            return r;
        }
        /// > This function takes a list of points in the coordinate system of the image and returns a
        /// list of points in the coordinate system of the stage
        /// 
        /// @param p The array of points to convert
        /// 
        /// @return A PointD[] array.
        public PointD[] ToStageSpace(PointD[] p)
        {
            PointD[] ps = new PointD[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                PointD pp = new PointD();
                pp.X = ((p[i].X * PhysicalSizeX) + Volume.Location.X);
                pp.Y = ((p[i].Y * PhysicalSizeY) + Volume.Location.Y);
                ps[i] = pp;
            }
            return ps;
        }
        /// It takes a list of points, and converts them from a coordinate system where the origin is in
        /// the center of the image, to a coordinate system where the origin is in the top left corner
        /// of the image
        /// 
        /// @param p the array of points to convert
        /// @param physicalSizeX The width of the image in microns
        /// @param physicalSizeY The height of the image in microns
        /// @param volumeX The X position of the volume in stage space.
        /// @param volumeY The Y position of the top left corner of the volume in stage space.
        /// 
        /// @return A PointD array.
        public static PointD[] ToStageSpace(PointD[] p, double physicalSizeX, double physicalSizeY, double volumeX, double volumeY)
        {
            PointD[] ps = new PointD[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                PointD pp = new PointD();
                pp.X = ((p[i].X * physicalSizeX) + volumeX);
                pp.Y = ((p[i].Y * physicalSizeY) + volumeY);
                ps[i] = pp;
            }
            return ps;
        }
        /* Creating a new BioImage object. */
        public BioImage(string file)
        {
            if (file == null || file=="")
                file = System.IO.Path.GetRandomFileName() + ".ome.tif";
            id = file;
            this.file = file;
            filename = Images.GetImageName(id);
            Coordinate = new ZCT();
            rgbChannels[0] = 0;
            rgbChannels[1] = 0;
            rgbChannels[2] = 0;
        }
        /// It takes a BioImage object, and returns a new BioImage object that is a subset of the
        /// original
        /// 
        /// @param BioImage the image to be processed
        /// @param ser series number
        /// @param zs starting z-plane
        /// @param ze end of z-stack
        /// @param cs channel start
        /// @param ce channel end
        /// @param ts time start
        /// @param te time end
        /// 
        /// @return A new BioImage object.
        public static BioImage Substack(BioImage orig, int ser, int zs, int ze, int cs, int ce, int ts, int te)
        {
            BioImage b = CopyInfo(orig, false, false);
            //b.ID = Images.GetImageName(orig.ID);
            int i = 0;
            b.Coords = new int[ze - zs, ce - cs, te - ts];
            b.sizeZ = ze - zs;
            b.sizeC = ce - cs;
            b.sizeT = te - ts;
            for (int ti = 0; ti < b.SizeT; ti++)
            {
                for (int zi = 0; zi < b.SizeZ; zi++)
                {
                    for (int ci = 0; ci < b.SizeC; ci++)
                    {
                        int ind = orig.GetFrameIndex(zs + zi, cs + ci, ts + ti);
                        Bitmap bf = new Bitmap(Images.GetImageName(orig.id), orig.SizeX, orig.SizeY, orig.Buffers[0].PixelFormat, orig.Buffers[ind].Bytes, new ZCT(zi, ci, ti), i);
                        bf.Stats = Statistics.FromBytes(bf);
                        b.Buffers.Add(bf);
                        b.SetFrameIndex(zi, ci, ti, i);
                        i++;
                    }
                }
            }
            for (int ci = cs; ci < ce; ci++)
            {
                b.Channels.Add(orig.Channels[ci]);
            }
            b.Resolutions.Add(new Resolution(b.Buffers[0].SizeX, b.Buffers[0].SizeY, b.Buffers[0].PixelFormat, b.PhysicalSizeX, b.PhysicalSizeY, b.PhysicalSizeZ, b.StageSizeX, b.StageSizeY, b.StageSizeZ));
            AutoThreshold(b, false);
            if (b.bitsPerPixel > 8)
                b.StackThreshold(true);
            else
                b.StackThreshold(false);
            Images.AddImage(b);
            return b;
        }
        /// This function takes two images and merges them together
        /// 
        /// @param BioImage The image to be merged
        /// @param BioImage The image to be merged
        /// 
        /// @return A new BioImage object.
        public static BioImage MergeChannels(BioImage b2, BioImage b)
        {
            BioImage res = new BioImage(b2.ID);
            res.ID = Images.GetImageName(b2.ID);
            res.series = b2.series;
            res.sizeZ = b2.SizeZ;
            int cOrig = b2.SizeC;
            res.sizeC = b2.SizeC + b.SizeC;
            res.sizeT = b2.SizeT;
            res.imageInfo = b2.imageInfo;
            res.littleEndian = b2.littleEndian;
            res.seriesCount = b2.seriesCount;
            res.imagesPerSeries = res.ImageCount / res.seriesCount;
            res.Coords = new int[res.SizeZ, res.SizeC, res.SizeT];
            res.Resolutions.Add(b2.Resolutions[0]);
            res.Volume = new VolumeD(new Point3D(res.StageSizeX, res.StageSizeY, res.StageSizeZ), new Point3D(b2.SizeX, b2.SizeY, b2.SizeZ));
            int i = 0;
            for (int ci = 0; ci < res.SizeC; ci++)
            {
                for (int ti = 0; ti < res.SizeT; ti++)
                {
                    for (int zi = 0; zi < res.SizeZ; zi++)
                    {
                        if (i < b.ImageCount)
                        {
                            ZCT co = new ZCT(zi, ci, ti);
                            int ind = b.GetFrameIndex(zi, 0, ti);
                            //This plane is not part of b1 so we add the planes from b2 channels.
                            Bitmap copy = new Bitmap(b.id, b.SizeX, b.SizeY, b.Buffers[0].PixelFormat, b.Buffers[ind].Bytes, co, ind);
                            res.SetFrameIndex(zi, ci, ti, ind);
                            res.Buffers.Add(copy);
                            //Lets copy the ROI's from the original image.
                            List<ROI> anns = b.GetAnnotations(zi, ci, ti);
                            if (anns.Count > 0)
                                res.Annotations.AddRange(anns);
                        }
                        else
                        {
                            ZCT co = new ZCT(zi, ci, ti);
                            int ind = b2.GetFrameIndex(zi, 0, ti);
                            //This plane is not part of b1 so we add the planes from b2 channels.
                            Bitmap copy = new Bitmap(b2.id, b2.SizeX, b2.SizeY, b2.Buffers[0].PixelFormat, b2.Buffers[ind].Bytes, co, ind);
                            res.SetFrameIndex(zi, ci, ti, b.ImageCount + ind);
                            res.Buffers.Add(copy);
                            //Lets copy the ROI's from the original image.
                            List<ROI> anns = b2.GetAnnotations(zi, ci, ti);
                            if (anns.Count > 0)
                                res.Annotations.AddRange(anns);
                        }
                        i++;
                    }
                }
            }
            for (int ci = 0; ci < b.SizeC; ci++)
            {
                res.Channels.Add(b.Channels[ci].Copy());
            }
            for (int ci = 0; ci < b2.SizeC; ci++)
            {
                res.Channels.Add(b2.Channels[ci].Copy());
            }
            res.rgbChannels[0] = 0;
            if (res.Channels.Count > 1)
                res.rgbChannels[1] = 1;
            if (res.Channels.Count > 2)
                res.rgbChannels[2] = 2;
            Images.AddImage(res);
            res.imagesPerSeries = res.Buffers.Count;
            //We wait for threshold image statistics calculation
            do
            {
                Thread.Sleep(100);
            } while (res.Buffers[res.Buffers.Count - 1].Stats == null);
            AutoThreshold(res, false);
            if (res.bitsPerPixel > 8)
                res.StackThreshold(true);
            else
                res.StackThreshold(false);
            return res;
        }
        /// MergeChannels(b, b2) takes two images, b and b2, and merges the channels of b2 into b
        /// 
        /// @param bname The name of the first image
        /// @param b2name The name of the image to merge with the first image.
        /// 
        /// @return A BioImage object.
        public static BioImage MergeChannels(string bname, string b2name)
        {
            BioImage b = Images.GetImage(bname);
            BioImage b2 = Images.GetImage(b2name);
            return MergeChannels(b, b2);
        }
        /// It takes a 3D image and merges the Z-stack into a single 2D image
        /// 
        /// @param BioImage The image to be merged
        /// 
        /// @return A new BioImage object.
        public static BioImage MergeZ(BioImage b)
        {
            BioImage bi = BioImage.CopyInfo(b, true, true);
            int ind = 0;
            for (int c = 0; c < b.SizeC; c++)
            {
                for (int t = 0; t < b.sizeT; t++)
                {
                    Merge m = new Merge(b.Buffers[b.GetFrameIndex(0, c, t)]);
                    Bitmap bm = new Bitmap(b.SizeX, b.SizeY, b.Buffers[0].PixelFormat);
                    for (int i = 1; i < b.sizeZ; i++)
                    {
                        m.OverlayImage = bm;
                        bm = m.Apply(b.Buffers[b.GetFrameIndex(i, c, t)]);
                    }
                    Bitmap bf = new Bitmap(b.file, bm, new ZCT(0, c, t), ind);
                    bi.Buffers.Add(bf);
                    bf.Stats = Statistics.FromBytes(bf);
                    ind++;
                }
            }
            Images.AddImage(bi);
            bi.UpdateCoords(1, b.SizeC, b.SizeT);
            bi.Coordinate = new ZCT(0, 0, 0);
            bi.Resolutions.Add(new Resolution(b.Buffers[0].SizeX, b.Buffers[0].SizeY, b.Buffers[0].PixelFormat, b.PhysicalSizeX, b.PhysicalSizeY, b.PhysicalSizeZ, b.StageSizeX, b.StageSizeY, b.StageSizeZ));

            AutoThreshold(bi, false);
            if (bi.bitsPerPixel > 8)
                bi.StackThreshold(true);
            else
                bi.StackThreshold(false);
            return bi;
        }
        /// It takes a 3D image and merges the time dimension into a single image
        /// 
        /// @param BioImage The image to be processed
        /// 
        /// @return A new BioImage object.
        public static BioImage MergeT(BioImage b)
        {
            BioImage bi = BioImage.CopyInfo(b, true, true);
            int ind = 0;
            for (int c = 0; c < b.SizeC; c++)
            {
                for (int z = 0; z < b.sizeZ; z++)
                {
                    Merge m = new Merge(b.Buffers[b.GetFrameIndex(z, c, 0)]);
                    Bitmap bm = new Bitmap(b.SizeX, b.SizeY, b.Buffers[0].PixelFormat);
                    for (int i = 1; i < b.sizeT; i++)
                    {
                        m.OverlayImage = bm;
                        bm = m.Apply(b.Buffers[b.GetFrameIndex(z, c, i)]);
                    }
                    Bitmap bf = new Bitmap(b.file, bm, new ZCT(z, c, 0), ind);
                    bi.Buffers.Add(bf);
                    bf.Stats = Statistics.FromBytes(bf);
                    ind++;
                }
            }
            Images.AddImage(bi);
            bi.UpdateCoords(1, b.SizeC, b.SizeT);
            bi.Coordinate = new ZCT(0, 0, 0);
            bi.Resolutions.Add(new Resolution(b.Buffers[0].SizeX, b.Buffers[0].SizeY, b.Buffers[0].PixelFormat, b.PhysicalSizeX, b.PhysicalSizeY, b.PhysicalSizeZ, b.StageSizeX, b.StageSizeY, b.StageSizeZ));
            AutoThreshold(bi, false);
            if (bi.bitsPerPixel > 8)
                bi.StackThreshold(true);
            else
                bi.StackThreshold(false);
            return bi;
        }
        /// It takes a single image and splits it into three images, one for each channel
        /// 
        /// @return A list of BioImages
        public BioImage[] SplitChannels()
        {
            BioImage[] bms;
            if (isRGB)
            {
                bms = new BioImage[3];
                BioImage ri = new BioImage(System.IO.Path.GetFileNameWithoutExtension(ID) + "-1" + System.IO.Path.GetExtension(ID));
                BioImage gi = new BioImage(System.IO.Path.GetFileNameWithoutExtension(ID) + "-2" + System.IO.Path.GetExtension(ID));
                BioImage bi = new BioImage(System.IO.Path.GetFileNameWithoutExtension(ID) + "-3" + System.IO.Path.GetExtension(ID));
                ri.sizeC = 1;
                gi.sizeC = 1;
                bi.sizeC = 1;
                ri.sizeZ = SizeZ;
                gi.sizeZ = SizeZ;
                bi.sizeZ = SizeZ;
                ri.sizeT = SizeT;
                gi.sizeT = SizeT;
                bi.sizeT = SizeT;

                ri.Coords = new int[SizeZ, 1, SizeT];
                gi.Coords = new int[SizeZ, 1, SizeT];
                bi.Coords = new int[SizeZ, 1, SizeT];
                int ind = 0;
                for (int i = 0; i < ImageCount; i++)
                {
                    if (Buffers[i].PixelFormat == PixelFormat.Format48bppRgb)
                    {
                        //For 48bit images we need to use our own function as AForge won't give us a proper image.
                        Bitmap[] bfs = Bitmap.RGB48To16(ID, SizeX, SizeY, Buffers[i].Stride, Buffers[i].Bytes, Buffers[i].Coordinate, ind, Buffers[i].Plane);
                        ind += 3;
                        ri.Buffers.Add(bfs[0]);
                        gi.Buffers.Add(bfs[1]);
                        bi.Buffers.Add(bfs[2]);
                        bfs[0].Stats = Statistics.FromBytes(bfs[0]);
                        bfs[1].Stats = Statistics.FromBytes(bfs[1]);
                        bfs[2].Stats = Statistics.FromBytes(bfs[2]);
                        ri.SetFrameIndex(Buffers[i].Coordinate.Z, Buffers[i].Coordinate.C, Buffers[i].Coordinate.T, i);
                        gi.SetFrameIndex(Buffers[i].Coordinate.Z, Buffers[i].Coordinate.C, Buffers[i].Coordinate.T, i);
                        bi.SetFrameIndex(Buffers[i].Coordinate.Z, Buffers[i].Coordinate.C, Buffers[i].Coordinate.T, i);
                    }
                    else
                    {

                        Bitmap rImage = extractR.Apply(Buffers[i]);
                        Bitmap rbf = new Bitmap(ri.ID, rImage, Buffers[i].Coordinate, ind++);
                        rbf.Stats = Statistics.FromBytes(rbf);
                        ri.Buffers.Add(rbf);
                        ri.SetFrameIndex(Buffers[i].Coordinate.Z, Buffers[i].Coordinate.C, Buffers[i].Coordinate.T, i);

                        Bitmap gImage = extractG.Apply(Buffers[i]);
                        Bitmap gbf = new Bitmap(gi.ID, gImage, Buffers[i].Coordinate, ind++);
                        gbf.Stats = Statistics.FromBytes(gbf);
                        gi.Buffers.Add(gbf);
                        gi.SetFrameIndex(Buffers[i].Coordinate.Z, Buffers[i].Coordinate.C, Buffers[i].Coordinate.T, i);

                        Bitmap bImage = extractB.Apply(Buffers[i]);
                        //Clipboard.SetImage(bImage);
                        Bitmap bbf = new Bitmap(bi.ID, bImage, Buffers[i].Coordinate, ind++);
                        bbf.Stats = Statistics.FromBytes(bbf);
                        bi.Buffers.Add(bbf);
                        bi.SetFrameIndex(Buffers[i].Coordinate.Z, Buffers[i].Coordinate.C, Buffers[i].Coordinate.T, i);

                    }
                }
                //We wait for threshold image statistics calculation
                do
                {
                    Thread.Sleep(100);
                } while (bi.Buffers[bi.Buffers.Count - 1].Stats == null);
                ri.Resolutions.Add(new Resolution(Buffers[0].SizeX, Buffers[0].SizeY, Buffers[0].PixelFormat, PhysicalSizeX, PhysicalSizeY, PhysicalSizeZ, StageSizeX, StageSizeY, StageSizeZ));
                gi.Resolutions.Add(new Resolution(Buffers[0].SizeX, Buffers[0].SizeY, Buffers[0].PixelFormat, PhysicalSizeX, PhysicalSizeY, PhysicalSizeZ, StageSizeX, StageSizeY, StageSizeZ));
                bi.Resolutions.Add(new Resolution(Buffers[0].SizeX, Buffers[0].SizeY, Buffers[0].PixelFormat, PhysicalSizeX, PhysicalSizeY, PhysicalSizeZ, StageSizeX, StageSizeY, StageSizeZ));
                ri.Channels.Add(Channels[0].Copy());
                gi.Channels.Add(Channels[0].Copy());
                bi.Channels.Add(Channels[0].Copy());
                AutoThreshold(ri, false);
                AutoThreshold(gi, false);
                AutoThreshold(bi, false);
                Images.AddImage(ri);
                Images.AddImage(gi);
                Images.AddImage(bi);
                bms[0] = ri;
                bms[1] = gi;
                bms[2] = bi;
            }
            else
            {
                bms = new BioImage[SizeC];
                for (int c = 0; c < SizeC; c++)
                {
                    BioImage b = BioImage.Substack(this, 0, 0, SizeZ, c, c + 1, 0, SizeT);
                    bms[c] = b;
                }
            }
            return bms;
        }
        /// > SplitChannels splits a BioImage into its constituent channels
        /// 
        /// @param BioImage The image to split
        /// 
        /// @return An array of BioImages
        public static BioImage[] SplitChannels(BioImage bb)
        {
            return bb.SplitChannels();
        }
        /// This function takes an image and splits it into its individual channels
        /// 
        /// @param name The name of the image to split.
        /// 
        /// @return An array of BioImage objects.
        public static BioImage[] SplitChannels(string name)
        {
            return SplitChannels(Images.GetImage(name));
        }

        /* Creating a new instance of the LevelsLinear class. */
        public static LevelsLinear filter8 = new LevelsLinear();
        public static LevelsLinear16bpp filter16 = new LevelsLinear16bpp();
        private static ExtractChannel extractR = new ExtractChannel(AForge.Imaging.RGB.R);
        private static ExtractChannel extractG = new ExtractChannel(AForge.Imaging.RGB.G);
        private static ExtractChannel extractB = new ExtractChannel(AForge.Imaging.RGB.B);

        /// > Get the image at the specified coordinates
        /// 
        /// @param z the z-stack index
        /// @param c channel
        /// @param t time
        /// 
        /// @return A Bitmap object.
        public Bitmap GetImageByCoord(int z, int c, int t)
        {
            return Buffers[GetFrameIndex(z, c, t)];
        }
        /// "Given a z, c, t coordinate, return the bitmap at that coordinate."
        /// 
        /// The function is called by the following code:
        /// 
        /// @param z the z-stack index
        /// @param c channel
        /// @param t time
        /// 
        /// @return A bitmap.
        public Bitmap GetBitmap(int z, int c, int t)
        {
            return Buffers[GetFrameIndex(z, c, t)];
        }
        /// > GetIndex(x,y) = (y * stridex + x) * 2
        /// 
        /// The stridex is the width of the image in bytes. 
        /// 
        /// The stridey is the height of the image in bytes. 
        /// 
        /// @param ix x coordinate of the pixel
        /// @param iy The y coordinate of the pixel
        /// 
        /// @return The index of the pixel in the array.
        public int GetIndex(int ix, int iy)
        {
            if (ix > SizeX || iy > SizeY || ix < 0 || iy < 0)
                return 0;
            int stridex = SizeX;
            int x = ix;
            int y = iy;
            if (bitsPerPixel > 8)
            {
                return (y * stridex + x) * 2;
            }
            else
            {
                return (y * stridex + x);
            }
        }
        /// > The function returns the index of the pixel in the buffer
        /// 
        /// @param ix x coordinate of the pixel
        /// @param iy The y coordinate of the pixel
        /// @param index 0 = Red, 1 = Green, 2 = Blue
        /// 
        /// @return The index of the pixel in the buffer.
        public int GetIndexRGB(int ix, int iy, int index)
        {
            int stridex = SizeX;
            //For 16bit (2*8bit) images we multiply buffer index by 2
            int x = ix;
            int y = iy;
            if (bitsPerPixel > 8)
            {
                return (y * stridex + x) * 2 * index;
            }
            else
            {
                return (y * stridex + x) * index;
            }
        }
        /// If the coordinate is within the bounds of the image, then return the value of the pixel at
        /// that coordinate
        /// 
        /// @param ZCTXY a struct that contains the X, Y, Z, C, and T coordinates of the pixel.
        /// 
        /// @return The value of the pixel at the given coordinate.
        public ushort GetValue(ZCTXY coord)
        {
            return GetValueRGB(coord, 0);
        }
        /// It takes a coordinate and an index and returns the value of the pixel at that coordinate
        /// 
        /// @param ZCTXY a struct that contains the Z, C, T, X, and Y coordinates of the pixel.
        /// @param index 0, 1, 2
        /// 
        /// @return A ushort value.
        public ushort GetValueRGB(ZCTXY coord, int index)
        {
            int ind = 0;
            if (coord.C >= SizeC)
            {
                coord.C = 0;
            }
            ind = GetFrameIndex(coord.Z, coord.C, coord.T);
            return (ushort)Buffers[ind].GetValue(coord.X, coord.Y, index);
        }
        /// > Get the value of the pixel at the given coordinates
        /// 
        /// @param ZCT Z is the Z-plane, C is the channel, T is the timepoint
        /// @param x x coordinate of the pixel
        /// @param y The y coordinate of the pixel
        /// 
        /// @return The value of the pixel at the given coordinates.
        public ushort GetValue(ZCT coord, int x, int y)
        {
            return GetValueRGB(new ZCTXY(coord.Z, coord.C, coord.T, x, y), 0);
        }
        /// > This function returns the value of the pixel at the specified ZCTXY coordinates
        /// 
        /// @param z The Z-plane of the image.
        /// @param c channel
        /// @param t time
        /// @param x x coordinate of the pixel
        /// @param y the y coordinate of the pixel
        /// 
        /// @return The value of the pixel at the given coordinates.
        public ushort GetValue(int z, int c, int t, int x, int y)
        {
            return GetValueRGB(new ZCTXY(z, c, t, x, y), 0);
        }
        /// > Get the value of a pixel at a given coordinate, x, y, and RGB index
        /// 
        /// @param ZCT The ZCT coordinate of the image.
        /// @param x x coordinate of the pixel
        /// @param y the y coordinate of the pixel
        /// @param RGBindex 0 = Red, 1 = Green, 2 = Blue
        /// 
        /// @return The value of the pixel at the given coordinates.
        public float GetValueRGB(ZCT coord, int x, int y, int RGBindex)
        {
            int i = GetFrameIndex(coord.Z, coord.C, coord.T);
            if (x >= SizeX && y >= SizeY)
                return 0;
            return Buffers[i].GetValue(x, y, RGBindex);
        }
        /// This function returns the value of the pixel at the specified coordinates in the specified
        /// channel, frame, and RGB index
        /// 
        /// @param z The Z-plane index
        /// @param c channel
        /// @param t time index
        /// @param x x coordinate of the pixel
        /// @param y The y coordinate of the pixel
        /// @param RGBindex 0 = Red, 1 = Green, 2 = Blue
        /// 
        /// @return The value of the pixel at the given coordinates.
        public float GetValueRGB(int z, int c, int t, int x, int y, int RGBindex)
        {
            return GetValueRGB(new ZCT(z, c, t), x, y, RGBindex);
        }
        /// It takes a coordinate and a value, and sets the value at that coordinate
        /// 
        /// @param ZCTXY a struct that contains the Z, C, T, X, and Y coordinates of the pixel
        /// @param value the value to be set
        public void SetValue(ZCTXY coord, ushort value)
        {
            int i = GetFrameIndex(coord.Z, coord.C, coord.T);
            Buffers[i].SetValue(coord.X, coord.Y, value);
        }
        /// It sets the value of a pixel in a buffer
        /// 
        /// @param x The x coordinate of the pixel to set.
        /// @param y The y coordinate of the pixel to set.
        /// @param ind The index of the buffer to set the value in.
        /// @param value The value to set the pixel to.
        public void SetValue(int x, int y, int ind, ushort value)
        {
            Buffers[ind].SetValue(x, y, value);
        }
        /// This function sets the value of a pixel at a given x,y coordinate in a given image plane
        /// 
        /// @param x x coordinate of the pixel
        /// @param y The y coordinate of the pixel to set.
        /// @param ZCT a struct that contains the Z, C, and T coordinates of the pixel
        /// @param value the value to set
        public void SetValue(int x, int y, ZCT coord, ushort value)
        {
            SetValue(x, y, GetFrameIndex(coord.Z, coord.C, coord.T), value);
        }
        /// It takes a coordinate, an RGB index, and a value, and sets the value of the pixel at that
        /// coordinate to the value
        /// 
        /// @param ZCTXY a struct that contains the Z, C, T, X, and Y coordinates of the pixel
        /// @param RGBindex 0 = Red, 1 = Green, 2 = Blue
        /// @param value the value to be set
        public void SetValueRGB(ZCTXY coord, int RGBindex, ushort value)
        {
            int ind = GetFrameIndex(coord.Z, coord.C, coord.T);
            Buffers[ind].SetValue(coord.X, coord.Y, RGBindex, value);
        }
        /// > This function returns a Bitmap object from the image data stored in the OME-TIFF file
        /// 
        /// @param ZCT Z = Z-stack, C = channel, T = timepoint
        /// 
        /// @return A Bitmap object.
        public Bitmap GetBitmap(ZCT coord)
        {
            return (Bitmap)GetImageByCoord(coord.Z, coord.C, coord.T);
        }
        /// > Get the image at the specified ZCT coordinate, and return a filtered version of it
        /// 
        /// @param ZCT a 3-tuple of integers (z, c, t)
        /// @param IntRange 
        /// @param IntRange 
        /// @param IntRange 
        /// 
        /// @return An UnmanagedImage object.
        public Bitmap GetFiltered(ZCT coord, IntRange r, IntRange g, IntRange b)
        {
            int index = GetFrameIndex(coord.Z, coord.C, coord.T);
            return GetFiltered(index, r, g, b);
        }
        public static IntRange MapIntRangeToByteRange(IntRange ushortRange)
        {
            // Ensure the range is valid
            if (ushortRange.Min < 0 || ushortRange.Max > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(ushortRange), "Range must be within 0 to ushort.MaxValue.");

            // Map each value in the range
            int mappedMin = (int)((ushortRange.Min / (float)ushort.MaxValue) * byte.MaxValue);
            int mappedMax = (int)((ushortRange.Max / (float)ushort.MaxValue) * byte.MaxValue);

            return new IntRange(mappedMin, mappedMax);
        }
        /// It takes an image, and returns a filtered version of that image
        /// 
        /// @param ind the index of the buffer to be filtered
        /// @param IntRange 
        /// @param IntRange 
        /// @param IntRange 
        /// 
        /// @return A filtered image.
        public Bitmap GetFiltered(int ind, IntRange r, IntRange g, IntRange b)
        {
            if (Buffers.Count > 0)
            {
                if (Buffers[ind].PixelFormat == PixelFormat.Float)
                {
                    if (Statistics.StackMax <= 1)
                    {
                        Bitmap bm = Buffers[ind].GetImageRGBA(true);
                        return bm;
                    }
                    else
                    {
                        BioImage.filter8.InRed = MapIntRangeToByteRange(r);
                        BioImage.filter8.InGreen = MapIntRangeToByteRange(g);
                        BioImage.filter8.InBlue = MapIntRangeToByteRange(b);
                        Bitmap bm = BioImage.filter8.Apply(Buffers[ind].GetImageRGBA(false));
                        return bm;
                    }
                }
                else
                    if (Buffers[ind].BitsPerPixel > 8)
                    {
                        BioImage.filter16.InRed = r;
                        BioImage.filter16.InGreen = g;
                        BioImage.filter16.InBlue = b;
                        Bitmap bm = BioImage.filter16.Apply(Buffers[ind]);
                        return bm;
                    }
                    else
                    {
                        // set ranges
                        BioImage.filter8.InRed = r;
                        BioImage.filter8.InGreen = g;
                        BioImage.filter8.InBlue = b;
                        return BioImage.filter8.Apply(Buffers[ind]);
                    }
            }
            else
                return null;
        }
        /// It takes an image, and returns a channel of that image
        /// 
        /// @param ind the index of the buffer
        /// @param s 0, 1, 2
        public UnmanagedImage GetChannelImage(int ind, short s)
        {
            Bitmap bf = Buffers[ind];
            if (bf.isRGB)
            {
                if (s == 0)
                    return extractR.Apply(Buffers[ind].Image);
                else
                if (s == 1)
                    return extractG.Apply(Buffers[ind].Image);
                else
                    return extractB.Apply(Buffers[ind].Image);
            }
            else
                throw new InvalidOperationException();
        }
        /// > GetEmission() returns an UnmanagedImage object that is a composite of the emission
        /// channels
        /// 
        /// @param ZCT Z, C, T coordinates
        /// @param IntRange 
        /// @param IntRange 
        /// @param IntRange 
        /// 
        /// @return A Bitmap or an UnmanagedImage.
        public Bitmap GetEmission(ZCT coord, IntRange rf, IntRange gf, IntRange bf)
        {
            if (RGBChannelCount == 1)
            {
                Bitmap[] bs = new Bitmap[Channels.Count];
                List<Channel> chs = new List<Channel>();
                for (int c = 0; c < Channels.Count; c++)
                {
                    int index = GetFrameIndex(coord.Z, c, coord.T);
                    bs[c] = Buffers[index];
                    chs.Add(Channels[c]);
                }
                Bitmap bm = (Bitmap)Bitmap.GetEmissionBitmap(bs, chs.ToArray());
                return bm;
            }
            else
            {
                int index = GetFrameIndex(coord.Z, coord.C, coord.T);
                return Buffers[index];
            }
        }
        /// > Get the RGB bitmap for the specified ZCT coordinate
        /// 
        /// @param ZCT Z, C, T coordinates
        /// @param IntRange 
        /// @param IntRange 
        /// @param IntRange 
        /// 
        /// @return A Bitmap object.
        public Bitmap GetRGBBitmap(ZCT coord, IntRange rf, IntRange gf, IntRange bf)
        {
            int index = GetFrameIndex(coord.Z, 0, coord.T);
            if (Buffers[0].RGBChannelsCount == 1)
            {
                if (Channels.Count >= 3)
                {
                    Bitmap[] bs = new Bitmap[3];
                    bs[2] = Buffers[index + RChannel.Index];
                    bs[1] = Buffers[index + GChannel.Index];
                    bs[0] = Buffers[index + BChannel.Index];
                    return Bitmap.GetRGBBitmap(bs, rf, gf, bf);
                }
                else
                {
                    Bitmap[] bs = new Bitmap[3];
                    bs[2] = Buffers[index + RChannel.Index];
                    bs[1] = Buffers[index + RChannel.Index + 1];
                    bs[0] = Buffers[index + RChannel.Index + 2];
                    return Bitmap.GetRGBBitmap(bs, rf, gf, bf);
                }
            }
            else
            {
                if (Buffers[0].PixelFormat == PixelFormat.Float || Buffers[0].PixelFormat == PixelFormat.Short)
                {
                    return Buffers[index].GetImageRGBA(littleEndian);
                }
                else
                    return Buffers[index];
            }
        }
        /// It takes a byte array of RGB or RGBA data and converts it to a Bitmap
        /// 
        /// @param w width of the image
        /// @param h height of the image
        /// @param PixelFormat The pixel format of the image.
        /// @param bts the byte array of the image
        /// 
        /// @return A Bitmap object.
        public static unsafe Bitmap GetBitmapRGB(int w, int h, PixelFormat px, byte[] bts)
        {
            static int GetSourceRowStride(byte[] data, int height, int expectedRowBytes)
            {
                if (height > 0 && data != null && data.Length % height == 0)
                {
                    int stride = data.Length / height;
                    if (stride >= expectedRowBytes)
                        return stride;
                }
                return expectedRowBytes;
            }

            if (px == PixelFormat.Format32bppArgb)
            {
                //opening a 8 bit per pixel jpg image
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                //creating the bitmapdata and lock bits
                AForge.Rectangle rec = new AForge.Rectangle(0, 0, w, h);
                BitmapData bmd = bmp.LockBits(rec, ImageLockMode.ReadWrite, bmp.PixelFormat);
                //iterating through all the pixels in y direction
                for (int y = 0; y < h; y++)
                {
                    //getting the pixels of current row
                    byte* row = (byte*)bmd.Scan0 + (y * bmd.Stride);
                    int rowRGB = y * w * 4;
                    //iterating through all the pixels in x direction
                    for (int x = 0; x < w; x++)
                    {
                        int indexRGB = x * 4;
                        int indexRGBA = x * 4;
                        row[indexRGBA + 3] = bts[rowRGB + indexRGB + 3];//byte A
                        row[indexRGBA + 2] = bts[rowRGB + indexRGB + 2];//byte R
                        row[indexRGBA + 1] = bts[rowRGB + indexRGB + 1];//byte G
                        row[indexRGBA] = bts[rowRGB + indexRGB];//byte B
                    }
                }
                //unlocking bits and disposing image
                bmp.UnlockBits(bmd);
                return bmp;
            }
            else if (px == PixelFormat.Format24bppRgb)
            {
                //opening a 8 bit per pixel jpg image
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                //creating the bitmapdata and lock bits
                AForge.Rectangle rec = new AForge.Rectangle(0, 0, w, h);
                BitmapData bmd = bmp.LockBits(rec, ImageLockMode.ReadWrite, bmp.PixelFormat);
                //iterating through all the pixels in y direction
                for (int y = 0; y < h; y++)
                {
                    //getting the pixels of current row
                    byte* row = (byte*)bmd.Scan0 + (y * bmd.Stride);
                    int rowRGB = y * w * 3;
                    //iterating through all the pixels in x direction
                    for (int x = 0; x < w; x++)
                    {
                        int indexRGB = x * 3;
                        int indexRGBA = x * 4;
                        row[indexRGBA + 3] = byte.MaxValue;//byte A
                        row[indexRGBA + 2] = bts[rowRGB + indexRGB + 2];//byte R
                        row[indexRGBA + 1] = bts[rowRGB + indexRGB + 1];//byte G
                        row[indexRGBA] = bts[rowRGB + indexRGB];//byte B
                    }
                }
                //unlocking bits and disposing image
                bmp.UnlockBits(bmd);
                return bmp;
            }
            else
            if (px == PixelFormat.Format48bppRgb)
            {
                //opening a 8 bit per pixel jpg image
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                //creating the bitmapdata and lock bits
                AForge.Rectangle rec = new AForge.Rectangle(0, 0, w, h);
                BitmapData bmd = bmp.LockBits(rec, ImageLockMode.ReadWrite, bmp.PixelFormat);
                unsafe
                {
                    int rowStride = GetSourceRowStride(bts, h, w * 6);
                    //iterating through all the pixels in y direction
                    for (int y = 0; y < h; y++)
                    {
                        //getting the pixels of current row
                        byte* row = (byte*)bmd.Scan0 + (y * bmd.Stride);
                        int rowRGB = y * rowStride;
                        //iterating through all the pixels in x direction
                        for (int x = 0; x < w; x++)
                        {
                            int indexRGB = x * 6;
                            int indexRGBA = x * 4;
                            int b = (int)((float)BitConverter.ToUInt16(bts, rowRGB + indexRGB) * byte.MaxValue / ushort.MaxValue);
                            int g = (int)((float)BitConverter.ToUInt16(bts, rowRGB + indexRGB + 2) * byte.MaxValue / ushort.MaxValue);
                            int r = (int)((float)BitConverter.ToUInt16(bts, rowRGB + indexRGB + 4) * byte.MaxValue / ushort.MaxValue);
                            row[indexRGBA + 3] = 255;//byte A
                            row[indexRGBA + 2] = (byte)(b);//byte R
                            row[indexRGBA + 1] = (byte)(g);//byte G
                            row[indexRGBA] = (byte)(r);//byte B
                        }
                    }
                }
                bmp.UnlockBits(bmd);
                return bmp;
            }
            else
            if (px == PixelFormat.Format8bppIndexed)
            {
                //opening a 8 bit per pixel jpg image
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                //creating the bitmapdata and lock bits
                AForge.Rectangle rec = new AForge.Rectangle(0, 0, w, h);
                BitmapData bmd = bmp.LockBits(rec, ImageLockMode.ReadWrite, bmp.PixelFormat);
                unsafe
                {
                    //iterating through all the pixels in y direction
                    for (int y = 0; y < h; y++)
                    {
                        //getting the pixels of current row
                        byte* row = (byte*)bmd.Scan0 + (y * bmd.Stride);
                        int rowRGB = y * w;
                        //iterating through all the pixels in x direction
                        for (int x = 0; x < w; x++)
                        {
                            int indexRGB = x;
                            int indexRGBA = x * 4;
                            byte b = bts[rowRGB + indexRGB];
                            row[indexRGBA + 3] = 255;//byte A
                            row[indexRGBA + 2] = (byte)(b);//byte R
                            row[indexRGBA + 1] = (byte)(b);//byte G
                            row[indexRGBA] = (byte)(b);//byte B
                        }
                    }
                }
                bmp.UnlockBits(bmd);
                return bmp;
            }
            else
            if (px == PixelFormat.Format16bppGrayScale)
            {
                //opening a 8 bit per pixel jpg image
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                //creating the bitmapdata and lock bits
                AForge.Rectangle rec = new AForge.Rectangle(0, 0, w, h);
                BitmapData bmd = bmp.LockBits(rec, ImageLockMode.ReadWrite, bmp.PixelFormat);
                unsafe
                {
                    //iterating through all the pixels in y direction
                    for (int y = 0; y < h; y++)
                    {
                        //getting the pixels of current row
                        byte* row = (byte*)bmd.Scan0 + (y * bmd.Stride);
                        int rowRGB = y * w * 2;
                        //iterating through all the pixels in x direction
                        for (int x = 0; x < w; x++)
                        {
                            int indexRGB = x * 2;
                            int indexRGBA = x * 4;
                            ushort b = (ushort)((float)BitConverter.ToUInt16(bts, rowRGB + indexRGB) / 255);
                            row[indexRGBA + 3] = 255;//byte A
                            row[indexRGBA + 2] = (byte)(b);//byte R
                            row[indexRGBA + 1] = (byte)(b);//byte G
                            row[indexRGBA] = (byte)(b);//byte B
                        }
                    }
                }
                bmp.UnlockBits(bmd);
                return bmp;
            }

            throw new NotSupportedException("Pixelformat " + px + " is not supported.");
        }
        public static Stopwatch swatch = new Stopwatch();
        /// > GetAnnotations() returns a list of ROI objects that are associated with the ZCT coordinate
        /// passed in as a parameter
        /// 
        /// @param ZCT a 3D coordinate (Z, C, T)
        /// 
        /// @return A list of ROI objects.
        public List<ROI> GetAnnotations(ZCT coord)
        {
            List<ROI> annotations = new List<ROI>();
            foreach (ROI an in Annotations)
            {
                if (an == null)
                    continue;
                if (an.coord == coord)
                    annotations.Add(an);
            }
            return annotations;
        }
        /// This function returns a list of ROI objects that are associated with the specified Z, C, and
        /// T coordinates
        /// 
        /// @param Z The Z-stack index
        /// @param C Channel
        /// @param T Time
        /// 
        /// @return A list of ROI objects.
        public List<ROI> GetAnnotations(int Z, int C, int T)
        {
            List<ROI> annotations = new List<ROI>();
            foreach (ROI an in Annotations)
            {
                if (an.coord.Z == Z && an.coord.Z == Z && an.coord.C == C && an.coord.T == T)
                    annotations.Add(an);
            }
            return annotations;
        }
        public bool Loading = false;
        /// <summary>
        /// Initializes ImageJ/Fiji with the given path.
        /// </summary>
        /// <param name="imageJPath"></param>
        public static void Initialize(string imageJPath)
        {
            //We initialize OME on a seperate thread so the user doesn't have to wait for initialization to
            //view images. 
            EnsureBioFormatsInitialized();
            if (imageJPath.Contains("Fiji"))
            {
                Fiji.Initialize(imageJPath);
            }
            else
                ImageJ.Initialize(imageJPath);

        }

        static bool inf = false, inw = false;
        private static readonly object initializationLock = new object();

        private static void EnsureBioFormatsInitialized()
        {
            if (initialized)
                return;

            lock (initializationLock)
            {
                if (initialized)
                    return;

                Console.WriteLine("Initializing Bio-Formats.");
                if (!inf)
                    InitFactory();
                if (!inw)
                    InitWriter();

                if (!initialized)
                    throw new InvalidOperationException("Bio-Formats initialization did not complete.");
                Console.WriteLine("Bio-Formats initialized.");
            }
        }
        /// > Initialize the OME-XML library
        private static void InitFactory()
        {
            factory = new ServiceFactory();
            service = (OMEXMLService)factory.getInstance(typeof(OMEXMLService));
            inf = true;
            if (inw)
                initialized = true;
        }
        /// > Initialize the OME-XML library
        private static void InitWriter()
        {
            writer = new ImageWriter();
            inw = true;
            if (inf)
                initialized = true;
        }

        private static void ConfigureBioFormatsResolutions(ImageReader imageReader, string file)
        {
            string extension = Path.GetExtension(file).ToLowerInvariant();
            bool macSvs = OperatingSystem.IsMacOS() && extension == ".svs";
            if (macSvs ||
                (extension is (".tif" or ".tiff" or ".tf2" or ".tf8" or ".btf") && imageReader.getReader(file) is OMETiffReader))
            {
                // Preserve native pyramid levels under their parent image.
                imageReader.setFlattenedResolutions(false);
            }
        }

        private static double? ReadOmeLength(ome.units.quantity.Length length, bool isOmeTiff)
        {
            double? micrometers = length?.value(ome.units.UNITS.MICROMETER)?.doubleValue();
            // Keep the native coordinate fallback for other Bio-Formats readers.
            if (micrometers == null && !isOmeTiff)
                micrometers = length?.value()?.doubleValue();
            return micrometers is double value && double.IsFinite(value) ? value : null;
        }

        private static List<Resolution> GetResolutions(BioImage b)
        {
            ImageReader re = b.imRead;
            var meta = b.meta;
            bool isOmeTiff = re.getReader() is OMETiffReader;
            List<Resolution> rss = new List<Resolution>();
            try
            {
                int serie = re.getSeries();
                int seriesCount = re.getSeriesCount();

                Resolution ReadLevel(int seriesIndex, int resolutionIndex)
                {
                    re.setSeries(seriesIndex);
                    re.setResolution(resolutionIndex);

                    int resolutionCount = re.getResolutionCount();
                    Status = "Reading resolution " + (resolutionIndex + 1).ToString() + "/" + resolutionCount;

                    Resolution res = new Resolution();
                    int rgbc = re.getRGBChannelCount();
                    int bps = re.getBitsPerPixel();
                    PixelFormat px;
                    try
                    {
                        px = GetPixelFormat(rgbc, meta.getPixelsType(seriesIndex));
                    }
                    catch (Exception ex)
                    {
                        px = GetPixelFormat(rgbc, bps);
                        Console.WriteLine(ex.Message);
                    }
                    res.PixelFormat = px;
                    res.SizeX = re.getSizeX();
                    res.SizeY = re.getSizeY();
                    res.PhysicalSizeX = (96 / 2.54) / 1000;
                    res.PhysicalSizeY = (96 / 2.54) / 1000;
                    res.PhysicalSizeZ = 0;
                    // Keep the conservative macOS path for other Bio-Formats readers.
                    if (isOmeTiff || !RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                    {
                        // OME metadata is indexed by image/series, not by the
                        // resolution level inside a series. Using resolutionIndex
                        // here reads physical sizes and stage positions from an
                        // unrelated scene in multi-series formats such as ZVI.
                        int metadataIndex = seriesIndex;
                        try
                        {
                            res.PhysicalSizeX = ReadOmeLength(meta.getPixelsPhysicalSizeX(metadataIndex), isOmeTiff) ?? res.PhysicalSizeX;
                            res.PhysicalSizeY = ReadOmeLength(meta.getPixelsPhysicalSizeY(metadataIndex), isOmeTiff) ?? res.PhysicalSizeY;
                            res.PhysicalSizeZ = ReadOmeLength(meta.getPixelsPhysicalSizeZ(metadataIndex), isOmeTiff) ?? res.PhysicalSizeZ;
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine(e.Message);
                        }
                        if (isOmeTiff || !b.isPyramidal)
                        {
                            try
                            {
                                res.StageSizeX = ReadOmeLength(meta.getStageLabelX(metadataIndex), isOmeTiff) ?? 0;
                                res.StageSizeY = ReadOmeLength(meta.getStageLabelY(metadataIndex), isOmeTiff) ?? 0;
                                res.StageSizeZ = ReadOmeLength(meta.getStageLabelZ(metadataIndex), isOmeTiff) ?? 0;
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine(ex.Message);
                                res.StageSizeX = 0;
                                res.StageSizeY = 0;
                            }
                        }
                    }
                    return res;
                }

                re.setSeries(serie);
                int currentResolutionCount = re.getResolutionCount();

                // Most pyramidal files store all levels inside one series.
                if (currentResolutionCount > 1)
                {
                    List<Resolution> seriesResolutions = new List<Resolution>();
                    for (int r = 0; r < currentResolutionCount; r++)
                    {
                        seriesResolutions.Add(ReadLevel(serie, r));
                    }

                    int pyramidEnd = 0;
                    while (pyramidEnd + 1 < seriesResolutions.Count)
                    {
                        var cur = seriesResolutions[pyramidEnd];
                        var next = seriesResolutions[pyramidEnd + 1];
                        if (cur.SizeX >= next.SizeX && cur.SizeY >= next.SizeY &&
                            (cur.SizeX > next.SizeX || cur.SizeY > next.SizeY) &&
                            cur.PixelFormat == next.PixelFormat)
                        {
                            pyramidEnd++;
                        }
                        else
                        {
                            break;
                        }
                    }

                    // OME Pixels describes the base image. Older pyramids use dimension ratios
                    // when individual levels have no recorded physical spacing.
                    Resolution baseResolution = seriesResolutions[0];
                    for (int r = 0; r <= pyramidEnd; r++)
                    {
                        Resolution levelResolution = seriesResolutions[r];
                        double downsampleX = baseResolution.SizeX > 0 && levelResolution.SizeX > 0
                            ? (double)baseResolution.SizeX / levelResolution.SizeX
                            : 1.0;
                        double downsampleY = baseResolution.SizeY > 0 && levelResolution.SizeY > 0
                            ? (double)baseResolution.SizeY / levelResolution.SizeY
                            : 1.0;
                        var calibration = b.CameraPyramidCalibration ?? b.mosaicFieldSource?.PyramidCalibration;
                        var physicalSize = calibration?.ForLevel(r, levelResolution.SizeX, levelResolution.SizeY);
                        levelResolution.PhysicalSizeX = physicalSize?.X ?? baseResolution.PhysicalSizeX * downsampleX;
                        levelResolution.PhysicalSizeY = physicalSize?.Y ?? baseResolution.PhysicalSizeY * downsampleY;
                        levelResolution.PhysicalSizeZ = physicalSize?.Z ?? baseResolution.PhysicalSizeZ;
                        levelResolution.StageSizeX = baseResolution.StageSizeX;
                        levelResolution.StageSizeY = baseResolution.StageSizeY;
                        levelResolution.StageSizeZ = baseResolution.StageSizeZ;
                        rss.Add(levelResolution);
                    }
                    Console.WriteLine("Series: " + serie + " Resolutions:" + currentResolutionCount + " Pyramidal:" + (pyramidEnd + 1));
                    return rss;
                }

                // Some files expose one pyramid level per series. Walk forward from the
                // selected series and collect the contiguous levels that belong together.
                List<Resolution> seriesLevels = new List<Resolution>();
                for (int s = serie; s < seriesCount; s++)
                {
                    re.setSeries(s);
                    int resCount = re.getResolutionCount();
                    if (resCount <= 0)
                        continue;

                    Resolution level = ReadLevel(s, 0);
                    if (seriesLevels.Count == 0)
                    {
                        seriesLevels.Add(level);
                        continue;
                    }

                    var prev = seriesLevels[seriesLevels.Count - 1];
                    if (AreSeriesPyramidLevels(prev, level))
                    {
                        seriesLevels.Add(level);
                    }
                    else
                    {
                        break;
                    }
                }

                rss.AddRange(seriesLevels);
                Console.WriteLine("Series: " + serie + " Resolutions:1 SeriesLevels:" + seriesLevels.Count);
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }
            return rss;
        }

        private static bool AreSeriesPyramidLevels(Resolution finer, Resolution coarser)
        {
            if (finer.SizeX <= coarser.SizeX ||
                finer.SizeY <= coarser.SizeY ||
                finer.PixelFormat != coarser.PixelFormat)
                return false;

            // A smaller series is not necessarily a pyramid level. Formats such as
            // ZVI commonly expose independent scenes as consecutive series. Real
            // pyramid levels describe the same stage rectangle at a larger pixel
            // size, so require both their origin and physical coverage to agree.
            if (finer.PhysicalSizeX <= 0 || finer.PhysicalSizeY <= 0 ||
                coarser.PhysicalSizeX <= 0 || coarser.PhysicalSizeY <= 0 ||
                coarser.PhysicalSizeX <= finer.PhysicalSizeX ||
                coarser.PhysicalSizeY <= finer.PhysicalSizeY)
                return false;

            double finerWidth = finer.SizeX * finer.PhysicalSizeX;
            double finerHeight = finer.SizeY * finer.PhysicalSizeY;
            double coarserWidth = coarser.SizeX * coarser.PhysicalSizeX;
            double coarserHeight = coarser.SizeY * coarser.PhysicalSizeY;

            static bool NearlyEqual(double a, double b, double relativeTolerance)
            {
                double scale = Math.Max(Math.Abs(a), Math.Abs(b));
                return scale > 0 && Math.Abs(a - b) <= scale * relativeTolerance;
            }

            double originToleranceX = Math.Max(finer.PhysicalSizeX, coarser.PhysicalSizeX);
            double originToleranceY = Math.Max(finer.PhysicalSizeY, coarser.PhysicalSizeY);
            return Math.Abs(finer.StageSizeX - coarser.StageSizeX) <= originToleranceX &&
                   Math.Abs(finer.StageSizeY - coarser.StageSizeY) <= originToleranceY &&
                   NearlyEqual(finerWidth, coarserWidth, 0.02) &&
                   NearlyEqual(finerHeight, coarserHeight, 0.02);
        }
        private static int GetPyramidCount(Resolution[] rss)
        {
            //We need to determine if this image is pyramidal or not.
            //We do this by seeing if the resolutions are downsampled or not.
            //We also need to determine number of pyramids in this image and which belong to the series we are opening.
            List<Tuple<int, int>> prs = new List<Tuple<int, int>>();
            int? sr = null;
            for (int r = 0; r < rss.Length - 1; r++)
            {
                if (rss[r].SizeX > rss[r + 1].SizeX && rss[r].PixelFormat == rss[r + 1].PixelFormat)
                {
                    if (sr == null)
                    {
                        sr = r;
                        prs.Add(new Tuple<int, int>(r, 0));
                    }
                }
                else
                {
                    if (rss[prs[prs.Count - 1].Item1].PixelFormat == rss[r].PixelFormat)
                        prs[prs.Count - 1] = new Tuple<int, int>(prs[prs.Count - 1].Item1, r);
                    sr = null;
                }
            }
            return prs.Count;
        }
        /// This function takes a string array of file names and a string ID and saves the files to the
        /// database
        /// 
        /// @param file The file path to the file you want to save.
        /// @param ID The ID of the series you want to save.
        public static void SaveFile(string file, string ID)
        {
            string[] sts = new string[1];
            sts[0] = ID;
            SaveSeries(sts, file);
            Recorder.Record($"BioImage.SaveFile(\"{file}\", \"{ID}\");");
        }
        /// It takes a list of image IDs, and saves them as a single multi-page TIFF file.
        /// 
        /// @param An array of IDs of the images to save
        /// @param The path to the file to save to.
        public static void SaveSeries(string[] IDs, string file)
        {
            string desc = "";
            int stride = 0;
            ImageJDesc j = new ImageJDesc();
            BioImage bi = Images.GetImage(IDs[0]);
            j.FromImage(bi);
            desc = j.GetString();
            for (int fi = 0; fi < IDs.Length; fi++)
            {
                string id = IDs[fi];
                BioImage b = Images.GetImage(id);
                string fn = Path.GetFileNameWithoutExtension(id);
                string dir = Path.GetDirectoryName(file);
                stride = b.Buffers[0].Stride;

                //Save ROIs to CSV file.
                if (b.Annotations.Count > 0)
                {
                    string f = dir + "//" + fn + ".csv";
                    ExportROIsCSV(f, b.Annotations);
                }

                //Embed ROI's to image description.
                for (int i = 0; i < b.Annotations.Count; i++)
                {
                    desc += "-ROI:" + b.series + ":" + ROIToString(b.Annotations[i]) + NewLine;
                }
                foreach (Channel c in b.Channels)
                {
                    string cj = JsonConvert.SerializeObject(c.info, Formatting.None);
                    desc += "-Channel:" + fi + ":" + cj + NewLine;
                }
                string json = JsonConvert.SerializeObject(b.imageInfo, Formatting.None);
                desc += "-ImageInfo:" + fi + ":" + json + NewLine;
            }

            Tiff image = Tiff.Open(file, "w");
            for (int fi = 0; fi < IDs.Length; fi++)
            {
                int im = 0;
                string id = IDs[fi];
                BioImage b = Images.GetImage(id);
                int sizec = 1;
                if (!b.isRGB)
                {
                    sizec = b.SizeC;
                }
                byte[] buffer;
                for (int c = 0; c < sizec; c++)
                {
                    for (int z = 0; z < b.SizeZ; z++)
                    {
                        for (int t = 0; t < b.SizeT; t++)
                        {
                            image.SetDirectory((short)(im + (b.Buffers.Count * fi)));
                            image.SetField(TiffTag.IMAGEWIDTH, b.SizeX);
                            image.SetField(TiffTag.IMAGEDESCRIPTION, desc);
                            image.SetField(TiffTag.IMAGELENGTH, b.SizeY);
                            image.SetField(TiffTag.BITSPERSAMPLE, b.bitsPerPixel);
                            image.SetField(TiffTag.SAMPLESPERPIXEL, b.RGBChannelCount);
                            image.SetField(TiffTag.ROWSPERSTRIP, b.SizeY);
                            image.SetField(TiffTag.ORIENTATION, BitMiracle.LibTiff.Classic.Orientation.TOPLEFT);
                            image.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
                            image.SetField(TiffTag.PHOTOMETRIC, Photometric.MINISBLACK);
                            image.SetField(TiffTag.ROWSPERSTRIP, image.DefaultStripSize(0));
                            if (b.PhysicalSizeX != -1 && b.PhysicalSizeY != -1)
                            {
                                image.SetField(TiffTag.XRESOLUTION, (b.PhysicalSizeX * b.SizeX) / ((b.PhysicalSizeX * b.SizeX) * b.PhysicalSizeX));
                                image.SetField(TiffTag.YRESOLUTION, (b.PhysicalSizeY * b.SizeY) / ((b.PhysicalSizeY * b.SizeY) * b.PhysicalSizeY));
                                image.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.NONE);
                            }
                            else
                            {
                                image.SetField(TiffTag.XRESOLUTION, 100.0);
                                image.SetField(TiffTag.YRESOLUTION, 100.0);
                                image.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
                            }
                            // specify that it's a page within the multipage file
                            image.SetField(TiffTag.SUBFILETYPE, FileType.PAGE);
                            // specify the page number
                            buffer = b.Buffers[im].GetSaveBytes(true);
                            image.SetField(TiffTag.PAGENUMBER, im + (b.Buffers.Count * fi), b.Buffers.Count * IDs.Length);
                            for (int i = 0, offset = 0; i < b.SizeY; i++)
                            {
                                image.WriteScanline(buffer, offset, i, 0);
                                offset += stride;
                            }
                            image.WriteDirectory();
                            im++;
                        }
                    }
                }
            }
            image.Dispose();
            Recorder.Record($"BioImage.SaveSeries(new string[] {{ {string.Join(", ", IDs.Select(id => $"\"{id}\""))} }}, \"{file}\");");
        }
        /// It opens a tiff file, reads the number of pages, reads the number of channels, and then
        /// reads each page into a BioImage object.
        /// 
        /// @param file the path to the file
        /// @param tab open image in new tab.
        /// @return An array of BioImage objects.
        public static BioImage[] OpenSeries(string file, bool tab)
        {
            Tiff image = Tiff.Open(file, "r") ?? throw new IOException("Failed to open TIFF image.");
            int pages = image.NumberOfDirectories();
            string? description = ReadTiffDescription(image);
            int sp = image.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt();
            ImageJDesc imDesc = new ImageJDesc();
            int count = 1;
            if (description?.StartsWith("ImageJ", StringComparison.Ordinal) == true)
            {
                imDesc.SetString(description);
                if (imDesc.channels != 0)
                    count = imDesc.channels;
            }
            int scount = (pages * sp) / count;
            BioImage[] bs = new BioImage[pages];
            image.Close();
            for (int i = 0; i < pages; i++)
            {
                bs[i] = OpenFileAsync(file, i, tab, add).Result;
            }
            Recorder.Record($"BioImage.OpenSeries(\"{file}\", {tab.ToString().ToLower()});");
            return bs;
        }
        /// This function opens a file and returns a BioImage object
        /// 
        /// @param file The path to the file to open.
        /// 
        /// @return A BioImage object.
        public static async Task<BioImage> OpenFile(string file, ZCT coord = new ZCT())
        {
            if (file.StartsWith("https://") || file.StartsWith("s3://"))
                return await OpenURL(file, coord, 0, 0, 800, 600).ConfigureAwait(false);
            return await OpenFileAsync(file, 0, true, true).ConfigureAwait(false);
        }
        public static async Task<BioImage> OpenFile(string file, bool tab)
        {
            if (file.StartsWith("https://") || file.StartsWith("s3://"))
                return await OpenURL(file, new ZCT(), 0, 0, 800, 600).ConfigureAwait(false);
            return await OpenFileAsync(file, 0, tab, true).ConfigureAwait(false);
        }
        /// It opens a TIFF file and returns a BioImage object
        /// 
        /// @param file the file path
        /// @param series the series number of the image to open
        /// 
        /// @return A BioImage object.
        public static async Task<BioImage> OpenFileAsync(string file, int series, bool tab, bool addToImages)
        {
            return await OpenFile(file, series, tab, addToImages, false, 0, 0, 800, 600);
        }
        private static bool IsTiffPath(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Equals(".tif", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase);
        }

        private static string? ReadTiffDescription(Tiff? image) =>
            image?.GetField(TiffTag.IMAGEDESCRIPTION) is { Length: > 0 } description ? description[0].ToString() : null;

        static bool IsTiffTiled(string imagePath)
        {
            if (!IsTiffPath(imagePath))
                return false;

            using var tiff = Tiff.Open(imagePath, "r") ?? throw new IOException("Failed to open TIFF image.");
            return tiff.IsTiled();
        }
        /// The function `InitDirectoryResolution` initializes the resolution properties of a `BioImage`
        /// object based on the resolution information stored in a TIFF image.
        /// 
        /// @param BioImage BioImage is a class representing a bioimage, which contains information
        /// about the image resolution, size, and pixel format.
        /// @param Tiff The "Tiff" parameter is an object of the Tiff class. It represents a TIFF image
        /// file and provides methods and properties to access and manipulate the image data.
        /// @param ImageJDesc ImageJDesc is a class that contains information about the image dimensions
        /// and resolution in ImageJ format. It has the following properties:
        static void InitDirectoryResolution(BioImage b, Tiff image, ImageJDesc jdesc = null)
        {
            Resolution res = new Resolution();
            double densityX = image.GetField(TiffTag.XRESOLUTION)?[0].ToDouble() ?? 0;
            double densityY = image.GetField(TiffTag.YRESOLUTION)?[0].ToDouble() ?? 0;
            bool imageJMicrons = jdesc?.ImageJ != null &&
                jdesc.unit?.Trim() is "micron" or "micrometer" or "µm" or "μm" or "um";
            // TIFF defaults to inches. ImageJ can declare microns for otherwise unitless resolution tags.
            bool hasDensity = IsValidDensity(densityX) || IsValidDensity(densityY);
            ResUnit defaultUnit = imageJMicrons || !hasDensity ? ResUnit.NONE : ResUnit.INCH;
            ResUnit unit = image.GetField(TiffTag.RESOLUTIONUNIT) is { Length: > 0 } resolutionUnit
                ? (ResUnit)resolutionUnit[0].ToInt() : defaultUnit;
            double micronsPerUnit = unit switch
            {
                ResUnit.CENTIMETER => 10_000,
                ResUnit.INCH => 25_400,
                ResUnit.NONE when imageJMicrons => 1,
                _ => 0
            };

            res.PhysicalSizeZ = jdesc == null ? 2.54 / 96 : 0;
            if (jdesc?.ImageJ != null)
            {
                string? zUnit = string.IsNullOrWhiteSpace(jdesc.zUnit) ? jdesc.unit : jdesc.zUnit;
                double lengthScale = string.IsNullOrWhiteSpace(zUnit) ? micronsPerUnit :
                    ZarrConversion.MicrometersPerSpatialUnit(zUnit) ?? 0;
                double spacing = Math.Abs(jdesc.spacing) * lengthScale;
                if (spacing is > 0 and < double.PositiveInfinity)
                    res.PhysicalSizeZ = spacing;
            }
            if (micronsPerUnit > 0)
            {
                res.PhysicalSizeX = IsValidDensity(densityX) ? micronsPerUnit / densityX : 0;
                res.PhysicalSizeY = IsValidDensity(densityY) ? micronsPerUnit / densityY : 0;
            }
            else if (unit == ResUnit.NONE && jdesc?.ImageJ == null)
            {
                res.PhysicalSizeX = 2.54 / 96;
                res.PhysicalSizeY = 2.54 / 96;
                res.PhysicalSizeZ = 2.54 / 96;
            }
            res.SizeX = image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
            res.SizeY = image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
            int bitsPerPixel = image.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt();
            int RGBChannelCount = image.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt();
            res.PixelFormat = GetPixelFormat(RGBChannelCount, bitsPerPixel);
            b.Resolutions.Add(res);

            static bool IsValidDensity(double value) => value > 0 && double.IsFinite(value);
        }
        public OmeZarrReader zarrReader;
        private CameraZarrMetadata cameraZarrMetadata;
        private CameraFieldSource? mosaicFieldSource;
        internal CameraTimeLapseRecovery? TimeLapseRecovery { get; set; }
        internal CameraCaptureSettings CaptureSettings { get; set; }
        internal DateTimeOffset? AcquisitionStartUtc { get; set; }
        internal double? ZarrTimeIncrementSeconds { get; set; }
        internal (double? X, double? Y, double? Z)? ZarrCameraPixelSizes { get; set; }
        internal PyramidPixelCalibration? CameraPyramidCalibration { get; set; }
        private (string Source, int MultiscaleIndex, int FirstReducedLevel, Resolution[] Levels)? zarrCameraExportPyramid;
        private string? zarrTiffSource;
        private const int OmeTiffTileSize = 256;

        internal void SetZarrTiffDimensions(int slices, int channels, int timepoints)
        {
            sizeZ = slices;
            sizeC = channels;
            sizeT = timepoints;
            var root = Resolutions[0];
            Volume = new VolumeD(new Point3D(root.StageSizeX, root.StageSizeY, root.StageSizeZ),
                new Point3D(root.SizeX * root.PhysicalSizeX, root.SizeY * root.PhysicalSizeY, sizeZ * root.PhysicalSizeZ));
        }

        internal void SetZarrTiffSource(string source)
        {
            zarrTiffSource = source;
            file = source;
            PyramidNativeLevelCount = Resolutions.Count;
            if (isPyramidal)
                SlideBase = new SlideBase(this, new SlideImage { BioImage = this }, enableCache: false);
        }

        internal void SetZarrCameraExportPyramid(string source, int multiscaleIndex, int firstReducedLevel, Resolution[] levels) =>
            zarrCameraExportPyramid = (source, multiscaleIndex, firstReducedLevel, levels);

        internal void SetZarrCameraField(CameraFieldSource? field, CameraZarrMetadata? camera)
        {
            mosaicFieldSource = field;
            cameraZarrMetadata = camera;
        }
        public MultiscaleNode multiscale;
        public MultiscaleNode imagef;
        public ResolutionLevelNode levelf;
        public List<ResolutionLevelNode> levels;
        public PlateMetadata zarrPlate;
        /// <summary>
        /// For HCS Plate Zarr stores: one entry per well-field, each containing
        /// the resolution levels for that field.  Indexed by
        /// <see cref="WellPlate.Well.Sample.Index"/>.
        /// </summary>
        public List<List<ResolutionLevelNode>> ZarrWellLevels = new();

        /// <summary>
        /// Gets or sets the currently active well-field index for HCS OME-Zarr plates.
        /// This is the zero-based index into <see cref="ZarrWellLevels"/> that identifies
        /// which well-field is displayed and fetched by <see cref="GetTile"/> and
        /// <see cref="GetWellFieldBitmap"/>.
        ///
        /// For zarr plate images with a non-empty <see cref="ZarrWellLevels"/>, this
        /// property maps directly to the private <c>level</c> field — the same mechanism
        /// PlateTool and other callers already use via <see cref="Level"/> to switch wells.
        /// For non-plate images the getter returns 0 and the setter is a no-op.
        /// </summary>
        public int WellIndex
        {
            get
            {
                if (ZarrWellLevels.Count > 0)
                    return Math.Clamp(wellIndex, 0, ZarrWellLevels.Count - 1);
                return 0;
            }
            set
            {
                if (ZarrWellLevels.Count == 0)
                    return;
                wellIndex = Math.Clamp(value, 0, ZarrWellLevels.Count - 1);
            }
        }

        public int ZarrDisplayMax { get; set; }
        public ushort ZarrDisplayMin { get; set; }
        internal readonly object ZarrDisplayRangeSync = new object();

        public List<PlaneResult> planes = new List<PlaneResult>();
        /// The OpenFile function opens a BioImage file, reads its metadata, and loads the image
        /// data into a BioImage object.
        /// 
        /// @param file The file path of the bioimage to be opened.
        /// @param series The series parameter is an integer that specifies the series number of the
        /// image to open.
        /// @param tab The "tab" parameter is a boolean value that determines whether the BioImage
        /// should be opened in a new tab or not. If set to true, the BioImage will be opened in a new
        /// tab. If set to false, the BioImage will be opened in the current tab.
        /// @param addToImages A boolean value indicating whether the BioImage should be added to the
        /// Images collection.
        /// @param tile The "tile" parameter is a boolean value that determines whether the image should
        /// be opened as a tiled image or not. If set to true, the image will be opened as a tiled
        /// image. If set to false, the image will be opened as a regular image.
        /// @param tileX The `tileX` parameter is an integer that represents the starting X coordinate
        /// of the tile. It is used when opening a tiled image to specify the position of the tile
        /// within the image.
        /// @param tileY The `tileY` parameter is used to specify the starting Y coordinate of the tile
        /// when opening a tiled image. It determines the position of the tile within the image.
        /// @param tileSizeX The tileSizeX parameter is the width of each tile in pixels. It is used
        /// when opening a tiled TIFF image to specify the size of the tiles.
        /// @param tileSizeY The tileSizeY parameter is the height of each tile in pixels when the image
        /// is tiled.
        /// 
        /// @return The method is returning a BioImage object.
        public static async Task<BioImage> OpenFile(string file, int series, bool tab, bool addToImages, bool tile, int tileX, int tileY, int tileSizeX = 800, int tileSizeY = 600)
        {
            string fs = file.Replace("\\", "/");
            Console.WriteLine("Opening BioImage: " + file);
            if(file.StartsWith("https://") || file.StartsWith("s3://") || file.Contains(".zarr"))
                return await BioImage.OpenURL(file,new ZCT(0,0,0),tileX,tileY,tileSizeX,tileSizeY);
            if (file.EndsWith(".npy"))
                return BioImage.FromNumpy(file);
            bool ome = isOME(file);
            if (ome) return OpenOME(file, series, tab, addToImages, tile, tileX, tileY, tileSizeX, tileSizeY);
            bool tiled = IsTiffTiled(file);
            Console.WriteLine("IsTiled=" + tiled.ToString());
            tile = tiled;

            Stopwatch st = new Stopwatch();
            st.Start();
            Status = "Opening Image";
            progFile = file;
            BioImage b = new BioImage(file);
            if (tiled)
            {
                try
                {
                    //To open this we need libvips
                    vips = VipsSupport(b.file);
                }   
                catch (Exception e)
                {
                    Console.WriteLine(e.Message);
                }
            }
            b.series = series;
            b.file = file;
            string fn = Path.GetFileNameWithoutExtension(file);
            string dir = Path.GetDirectoryName(file);
            if (File.Exists(fn + ".csv"))
            {
                string f = dir + "//" + fn + ".csv";
                b.Annotations = BioImage.ImportROIsCSV(f);
            }
            if (IsTiffPath(file))
            {
                using var image = Tiff.Open(file, "r") ?? throw new IOException("Failed to open TIFF image.");
                b.tifRead = image;
                int SizeX = image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
                int SizeY = image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
                b.littleEndian = image.IsBigEndian();
                int RGBChannelCount = image.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt();
                string? description = ReadTiffDescription(image);
                ImageJDesc imDesc = null;
                b.sizeC = 1;
                b.sizeT = 1;
                b.sizeZ = 1;
                bool imagej = false;
                if (description != null && !tile)
                {
                    imDesc = new ImageJDesc();
                    if (description.StartsWith("ImageJ", StringComparison.Ordinal))
                    {
                        imDesc.SetString(description);
                        if (imDesc.channels != 0)
                            b.sizeC = imDesc.channels;
                        else
                            b.sizeC = 1;
                        if (imDesc.slices != 0)
                            b.sizeZ = imDesc.slices;
                        else
                            b.sizeZ = 1;
                        if (imDesc.frames != 0)
                            b.sizeT = imDesc.frames;
                        else
                            b.sizeT = 1;
                        double seconds = imDesc.finterval * ZarrConversion.SecondsPerTimeUnit(imDesc.timeUnit);
                        if (seconds is > 0 and < double.PositiveInfinity)
                            b.frameInterval = seconds;

                        imagej = true;
                    }
                }
                int stride = 0;
                PixelFormat PixelFormat;
                if (RGBChannelCount == 1)
                {
                    if (b.bitsPerPixel > 8)
                    {
                        PixelFormat = PixelFormat.Format16bppGrayScale;
                        stride = SizeX * 2;
                    }
                    else
                    {
                        PixelFormat = PixelFormat.Format8bppIndexed;
                        stride = SizeX;
                    }
                }
                else
                if (RGBChannelCount == 3)
                {
                    b.sizeC = 1;
                    if (b.bitsPerPixel > 8)
                    {
                        PixelFormat = PixelFormat.Format48bppRgb;
                        stride = SizeX * 2 * 3;
                    }
                    else
                    {
                        PixelFormat = PixelFormat.Format24bppRgb;
                        stride = SizeX * 3;
                    }
                }
                else
                {
                    PixelFormat = PixelFormat.Format32bppArgb;
                    stride = SizeX * 4;
                }

                string[] sts = description?.Split('\n') ?? [];
                int index = 0;
                for (int i = 0; i < sts.Length; i++)
                {
                    if (sts[i].StartsWith("-Channel"))
                    {
                        string val = sts[i].Substring(9);
                        val = val.Substring(0, val.IndexOf(':'));
                        int serie = int.Parse(val);
                        if (serie == series && sts[i].Length > 7)
                        {
                            string cht = sts[i].Substring(sts[i].IndexOf('{'), sts[i].Length - sts[i].IndexOf('{'));
                            Channel.ChannelInfo info = JsonConvert.DeserializeObject<Channel.ChannelInfo>(cht);
                            Channel ch = new Channel(index, b.bitsPerPixel, info.SamplesPerPixel);
                            ch.info = info;
                            b.Channels.Add(ch);
                            if (index == 0)
                            {
                                b.rgbChannels[0] = 0;
                            }
                            else
                            if (index == 1)
                            {
                                b.rgbChannels[1] = 1;
                            }
                            else
                            if (index == 2)
                            {
                                b.rgbChannels[2] = 2;
                            }
                            index++;
                        }
                    }
                    else
                    if (sts[i].StartsWith("-ROI"))
                    {
                        string val = sts[i].Substring(5);
                        val = val.Substring(0, val.IndexOf(':'));
                        int serie = int.Parse(val);
                        if (serie == series && sts[i].Length > 7)
                        {
                            string s = sts[i].Substring(sts[i].IndexOf("ROI:") + 4, sts[i].Length - (sts[i].IndexOf("ROI:") + 4));
                            string ro = s.Substring(s.IndexOf(":") + 1, s.Length - (s.IndexOf(':') + 1));
                            ROI roi = StringToROI(ro);
                            b.Annotations.Add(roi);
                        }
                    }
                    else
                    if (sts[i].StartsWith("-ImageInfo"))
                    {
                        string val = sts[i].Substring(11);
                        val = val.Substring(0, val.IndexOf(':'));
                        int serie = int.Parse(val);
                        if (serie == series && sts[i].Length > 10)
                        {
                            string cht = sts[i].Substring(sts[i].IndexOf('{'), sts[i].Length - sts[i].IndexOf('{'));
                            b.imageInfo = JsonConvert.DeserializeObject<ImageInfo>(cht);
                        }
                    }
                }
                b.Coords = new int[b.SizeZ, b.SizeC, b.SizeT];
                if (tiled && tileSizeX == 0 && tileSizeY == 0)
                {
                    tileSizeX = 1920;
                    tileSizeY = 1080;
                }

                // TIFFs without BioLib channel metadata use the imported channel count.
                if (b.Channels.Count == 0)
                    for (int channel = 0; channel < b.SizeC; channel++)
                        b.Channels.Add(new Channel(channel, b.bitsPerPixel, RGBChannelCount));

                //Lets check to see the channels are correctly defined in this file
                for (int ch = 0; ch < b.Channels.Count; ch++)
                {
                    if (b.Channels[ch].SamplesPerPixel != RGBChannelCount)
                    {
                        b.Channels[ch].SamplesPerPixel = RGBChannelCount;
                    }
                }

                b.Buffers = new List<Bitmap>();
                int pages = image.NumberOfDirectories() / b.seriesCount;
                if (!imagej)
                    b.sizeZ = pages;
                int str = image.ScanlineSize();
                bool inter = true;
                InitDirectoryResolution(b, image, imDesc);
                if (imagej)
                    b.imageInfo.PhysicalSizeZ = b.Resolutions[0].PhysicalSizeZ;
                if (tiled)
                {
                    Console.WriteLine("Opening tiles.");
                    if (vips)
                        OpenVips(b);
                    for (int t = 0; t < b.SizeT; t++)
                    {
                        for (int c = 0; c < b.SizeC; c++)
                        {
                            for (int z = 0; z < b.SizeZ; z++)
                            {
                                Bitmap bmp = b.GetTile(b.GetFrameIndex(z, c, t), b.level, tileX, tileY, tileSizeX, tileSizeY).Result;
                                b.Buffers.Add(bmp);
                                try { bmp.Stats = Statistics.FromBytes(bmp); } catch { }
                            }
                        }
                    }
                    Console.WriteLine("Calculating statisitics.");
                }
                else
                {
                    // LibTiff decodes scanlines to the host's byte order.
                    b.littleEndian = BitConverter.IsLittleEndian;
                    for (int p = series * pages; p < (series + 1) * pages; p++)
                    {
                        image.SetDirectory((short)p);

                        int rowStride = Math.Max(stride, str);
                        byte[] bytes = new byte[rowStride * SizeY];
                        for (int im = 0, offset = 0; im < SizeY; im++)
                        {
                            image.ReadScanline(bytes, offset, im, 0);
                            offset += rowStride;
                        }
                        Bitmap inf = new Bitmap(file, SizeX, SizeY, b.Resolutions[series].PixelFormat, bytes, new ZCT(0, 0, 0), p, null, b.littleEndian, inter);
                        b.Buffers.Add(inf);
                        try { inf.Stats = Statistics.FromBytes(inf); } catch { }
                    }
                }
                // ImageJ writes channels fastest. BioLib's older TIFFs include their own image metadata and mapping.
                if (imagej && !sts.Any(line => line.StartsWith("-ImageInfo", StringComparison.Ordinal)))
                    b.UpdateCoords(b.SizeZ, b.SizeC, b.SizeT, Order.CZT);
                else
                    b.UpdateCoords();
            }
            else
            {
                Gdk.Pixbuf pf = new Gdk.Pixbuf(file);
                b.littleEndian = BitConverter.IsLittleEndian;
                PixelFormat px = GetPixelFormat(pf.NChannels, pf.BitsPerSample);
                b.Resolutions.Add(new Resolution(pf.Width, pf.Height, px, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 0, 0, 0));
                b.Buffers.Add(new Bitmap(pf.Width, pf.Height, pf.Width * pf.NChannels, px, pf.Pixels));
                b.Buffers.Last().ID = Bitmap.CreateID(file, 0);
                b.Buffers.Last().Stats = Statistics.FromBytes(b.Buffers.Last());
                b.Channels.Add(new Channel(0, b.bitsPerPixel, b.RGBChannelCount));
                b.Coords = new int[1, 1, 1];
                b.sizeC = 1;
                b.sizeT = 1;
                b.sizeZ = 1;
            }
            /*
            if (b.StageSizeX == -1)
            {
                b.imageInfo.Series = 0;
                b.stageSizeX = 0;
                b.stageSizeY = 0;
                b.stageSizeZ = 0;
            }
            */
            b.Volume = new VolumeD(new Point3D(b.StageSizeX, b.StageSizeY, b.StageSizeZ), new Point3D(b.PhysicalSizeX * b.SizeX, b.PhysicalSizeY * b.SizeY, b.PhysicalSizeZ * b.SizeZ));

            //If file is ome and we have OME support then check for annotation in metadata.
            if (ome)
            {
                b.Annotations.AddRange(OpenOMEROIs(file, series));
            }
            AutoThreshold(b, false);
            if (b.bitsPerPixel > 8)
                b.StackThreshold(true);
            else
                b.StackThreshold(false);
            if (addToImages)
                Images.AddImage(b);
            //pr.Close();
            //pr.Dispose();
            st.Stop();
            b.loadTimeMS = st.ElapsedMilliseconds;
            Console.WriteLine("BioImage loaded " + b.ToString());
            Recorder.Record($"BioImage.OpenFile(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {series}, {tab.ToString().ToLowerInvariant()}, {addToImages.ToString().ToLowerInvariant()}, {tile.ToString().ToLowerInvariant()}, {tileX}, {tileY}, {tileSizeX}, {tileSizeY});");
            return b;
        }

        // -----------------------------------------------------------------
        // Zarr helpers — plate-aware node resolution
        // -----------------------------------------------------------------

        /// <summary>
        /// Returns a <see cref="MultiscaleNode"/> for the first available image
        /// in a Zarr store, regardless of whether the store is a plain
        /// MultiscaleImage, a Bioformats2RawCollection, or an HCS Plate.
        ///
        /// For Plate stores the first well's first field is opened using the
        /// paths declared in the plate and well metadata.
        /// </summary>
        private static async Task<(MultiscaleNode image, PlateMetadata plate)> ResolveMultiscaleAsync(
            OmeZarrReader reader, string baseUrl)
        {
            if (reader.RootNodeType != OmeAttributesParser.OmeNodeType.Plate)
            {
                var ms = await reader.AsMultiscaleImageAsync().ConfigureAwait(false);
                return (ms, null);
            }

            var plate = reader.AsPlate();
            if (plate.Wells == null || plate.Wells.Count == 0)
                throw new InvalidOperationException("OME-Zarr Plate contains no wells.");

            var firstWell = plate.Wells[0];
            var well = await plate.OpenWellAsync(firstWell.Path).ConfigureAwait(false);
            if (well.Fields == null || well.Fields.Count == 0)
                throw new InvalidOperationException($"OME-Zarr well '{firstWell.Path}' contains no fields.");

            string fieldUrl = baseUrl.TrimEnd('/') + "/" + firstWell.Path.Trim('/')
                            + "/" + well.Fields[0].Path.Trim('/');
            var fieldReader = await OmeZarrReader.OpenAsync(fieldUrl).ConfigureAwait(false);
            var fieldMs = await fieldReader.AsMultiscaleImageAsync().ConfigureAwait(false);
            return (fieldMs, plate.PlateMetadata);
        }

        /// <summary>
        /// Walks a <see cref="PlateMetadata"/> and populates <paramref name="b"/>.Plate
        /// with well/sample metadata so the PlateTool UI can display it.
        ///
        /// Fields are discovered by probing integer sub-paths (0, 1, 2 …) under
        /// each well until one fails to open, which matches the NGFF HCS convention.
        /// </summary>
        private static async Task BuildZarrWellPlate(BioImage b, PlateMetadata plate, string baseUrl)
        {
            var wp       = new WellPlate();
            wp.Name      = plate.Name ?? "";

            var rowNames = plate.Rows    != null ? plate.Rows.Select(r    => r.Name).ToList() : new List<string>();
            var colNames = plate.Columns != null ? plate.Columns.Select(c => c.Name).ToList() : new List<string>();

            // --------------------------------------------------------------------
            // Phase 1 — read every well's metadata in parallel.
            //
            // The OME-Zarr well spec stores the complete field list in each well's
            // zarr.json under the "well.images" key (WellMetadata.Images).
            // We can read this with a single HTTP fetch per well via the plate's
            // already-open reader, without opening a new OmeZarrReader per field.
            //
            // "plate.field_count" gives us the max fields per well so we can skip
            // the old probe loop (0..511) entirely.
            // --------------------------------------------------------------------

            // Pre-open the plate reader so we can navigate to well sub-groups.
            var plateReader = await OmeZarrReader.OpenAsync(baseUrl).ConfigureAwait(false);
            var plateNode   = plateReader.AsPlate();

            // Collect (wellMeta, WellMetadata) pairs in parallel — one HTTP fetch each.
            var wellResults = new (WellReference WellRef, WellMetadata? WellMeta)[plate.Wells.Length];
            await System.Threading.Tasks.Parallel.ForEachAsync(
                Enumerable.Range(0, plate.Wells.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 16 },
                async (i, ct) =>
                {
                    try
                    {
                        var wellNode = await plateNode.OpenWellAsync(plate.Wells[i].Path, ct).ConfigureAwait(false);
                        wellResults[i] = (plate.Wells[i], wellNode.WellMetadata);
                    }
                    catch
                    {
                        wellResults[i] = (plate.Wells[i], null);
                    }
                }).ConfigureAwait(false);

            // --------------------------------------------------------------------
            // Phase 2 — build the WellPlate structure and ZarrWellLevels list.
            //
            // We process wells in deterministic order so sampleIndex matches the
            // order the UI expects (same as before).  Only the active field's
            // resolution levels are opened; all other entries stay null and are
            // lazy-loaded on first tile request.
            // --------------------------------------------------------------------

            int targetSampleIndex = b.Level;
            int sampleIndex       = 0;

            foreach (var (wellRef, wellMeta) in wellResults)
            {
                string[] parts   = wellRef.Path.Trim('/').Split('/');
                string   rowName = parts.Length > 0 ? parts[0] : "";
                string   colName = parts.Length > 1 ? parts[1] : "";

                int row = rowNames.IndexOf(rowName);
                int col = colNames.IndexOf(colName);
                if (row < 0) row = 0;
                if (col < 0) col = 0;

                var well = new WellPlate.Well
                {
                    ID     = wellRef.Path ?? "",
                    Row    = row,
                    Column = col,
                };

                // Field list comes from the well metadata; fall back to a single
                // field "0" when the well metadata was unavailable.
                var fields = wellMeta?.Images ?? new[] { new FieldReference { Path = "0" } };

                foreach (var fieldRef in fields)
                {
                    well.Samples.Add(new WellPlate.Well.Sample
                    {
                        ID       = fieldRef.Path,
                        Index    = sampleIndex,
                        Position = new PointD(col, row),
                    });

                    if (sampleIndex == targetSampleIndex)
                    {
                        // Open the active field's full resolution pyramid.
                        try
                        {
                            string fieldUrl = baseUrl.TrimEnd('/') + "/"
                                            + wellRef.Path.Trim('/') + "/"
                                            + fieldRef.Path.Trim('/');
                            var fieldReader = await OmeZarrReader.OpenAsync(fieldUrl).ConfigureAwait(false);
                            var fieldMs     = await fieldReader.AsMultiscaleImageAsync().ConfigureAwait(false);
                            var fLevels     = (await fieldMs.OpenAllResolutionLevelsAsync().ConfigureAwait(false)).ToList();
                            b.ZarrWellLevels.Add(fLevels);
                        }
                        catch
                        {
                            b.ZarrWellLevels.Add(null);
                        }
                    }
                    else
                    {
                        // Inactive field — lazy-loaded in GetTile when first needed.
                        b.ZarrWellLevels.Add(null);
                    }

                    sampleIndex++;
                }

                wp.Wells.Add(well);
            }

            b.Plate = wp;
        }
        /// <summary>
        /// Opens an OME-Zarr store and converts it into a BioImage.
        /// This is the direct entry point for callers that want a BioLib image
        /// instead of working with ZarrNET nodes.
        /// </summary>
        public static async Task<BioImage> OpenZarrAsync(
            string source,
            int multiscaleIndex = 0,
            int datasetIndex = 0,
            string? id = null,
            CancellationToken ct = default)
        {
            return await ZarrConversion.OpenAsBioImageAsync(source, multiscaleIndex, datasetIndex, id, ct).ConfigureAwait(false);
        }
        public static async Task<BioImage> OpenURL(
        string url,
        ZCT coord,
        int originX,
        int originY,
        int tileWidth,
        int tileHeight)
            {
                Progress = 0;
                Status = "Opening remote Zarr";
                // -----------------------------------------------------------------
                // Input cleanup
                // -----------------------------------------------------------------

                if (url.EndsWith("/"))
                    url = url.TrimEnd('/');

                if (!url.StartsWith("https://") && !url.StartsWith("s3://") && !url.Contains(".zarr"))
                    throw new Exception("URL must start with https://, s3://, or contain .zarr ending.");

                // Store the full URL as the filename so GetTile can re-open the reader
                // if needed. Using only Path.GetFileName loses the host/path and makes
                // OmeZarrReader.OpenAsync fail with a local-path lookup.
                var b = new BioImage(url);
                Progress = 10;
                Status = "Opening Zarr reader";

                // -----------------------------------------------------------------
                // Open reader
                // -----------------------------------------------------------------

                b.zarrReader ??= await OmeZarrReader.OpenAsync(url).ConfigureAwait(false);
                Progress = 25;
                Status = "Resolving multiscale metadata";

                if (b.imagef == null)
                {
                    var (ms, plateNode) = await ResolveMultiscaleAsync(b.zarrReader, url).ConfigureAwait(false);
                    b.imagef     = ms;
                    b.multiscale = ms;   // keep multiscale in sync — GetTile checks this field
                    b.zarrPlate  = plateNode;
                    Progress = 45;
                    Status = "Loading resolution levels";

                    if (plateNode != null)
                    {
                        Status = "Building well plate";
                        await BuildZarrWellPlate(b, plateNode, url).ConfigureAwait(false);
                        Status = "Loading resolution levels";
                    }
                }

                Status = "Loading resolution levels";
                b.levels = (await b.imagef
                    .OpenAllResolutionLevelsAsync().ConfigureAwait(false))
                    .ToList();
                Progress = 65;
                Status = "Reading tile region";

                if (b.levels.Count == 0)
                    throw new Exception("OME-Zarr contains no resolution levels.");

                // -----------------------------------------------------------------
                // Determine datatype and logical channel layout from the highest
                // resolution level.
                //
                // BioImager records whether the C axis contains monochrome channels
                // or sets of RGB samples. Keep the legacy inference for other stores.
                // -----------------------------------------------------------------

                var firstLevel = b.levels[0];
                string dtype = firstLevel.DataType;
                int channelCount = GetAxisSize(firstLevel, "c", 1);
                if (b.zarrReader.RootNodeType == OmeAttributesParser.OmeNodeType.MultiscaleImage)
                {
                    b.ZarrTimeIncrementSeconds = ZarrConversion.ReadTimeIncrementSeconds(firstLevel);
                    b.frameInterval = b.ZarrTimeIncrementSeconds ?? 0;
                    b.AcquisitionStartUtc = CameraAcquisitionTime.ReadZarr(b.zarrReader.RawAttributes);
                    b.cameraZarrMetadata = CameraZarrMetadata.Read(b.zarrReader.RawAttributes, channelCount);
                    b.CaptureSettings = CameraCaptureSettings.ReadZarr(b.zarrReader.RawAttributes);
                    b.TimeLapseRecovery = CameraTimeLapseRecovery.ReadZarr(b.zarrReader.RawAttributes, GetAxisSize(firstLevel, "t", 1));
                    b.mosaicFieldSource = CameraFieldSource.ReadZarr(b.zarrReader.RawAttributes);
                    if (b.cameraZarrMetadata != null || b.CaptureSettings != default || b.TimeLapseRecovery != null || b.mosaicFieldSource != null)
                    {
                        b.ZarrCameraPixelSizes = ZarrConversion.CalibratedPixelSizes(firstLevel);
                        var calibration = ZarrConversion.ReadPyramidCalibration(b.levels.Skip(1));
                        if (b.mosaicFieldSource is { } field)
                            b.mosaicFieldSource = field.WithCalibration(b.ZarrCameraPixelSizes.Value) with { PyramidCalibration = calibration };
                        else
                            b.CameraPyramidCalibration = calibration;
                    }
                }
                int samplesPerChannel = b.cameraZarrMetadata?.SamplesPerChannel ?? (channelCount == 3 ? 3 : 1);
                bool isRgbZarr = samplesPerChannel == 3;
                int bitsPerChannel = dtype switch
                {
                    "uint8" => 8,
                    "uint16" => 16,
                    _ => throw new UnknownFormatException($"Unsupported datatype {dtype}")
                };

                PixelFormat pixelFormat = dtype switch
                {
                    "uint8"  => isRgbZarr ? PixelFormat.Format24bppRgb   : PixelFormat.Format8bppIndexed,
                    "uint16" => isRgbZarr ? PixelFormat.Format48bppRgb   : PixelFormat.Format16bppGrayScale,
                    _ => throw new UnknownFormatException($"Unsupported datatype {dtype}")
                };

                // -----------------------------------------------------------------
                // Load pyramid metadata from all resolution levels
                // -----------------------------------------------------------------

                for (int i = 0; i < b.levels.Count; i++)
                {
                    Status = $"Loading pyramid metadata ({i + 1}/{b.levels.Count})";
                    var level = b.levels[i];
                    int width = GetAxisSize(level, "x");
                    int height = GetAxisSize(level, "y");
                    b.Resolutions.Add(ZarrConversion.CreateResolution(level, width, height, pixelFormat));
                }

                // Remote Zarr images must use the tiled slide viewer whenever they
                // expose a native pyramid. Large single-resolution stores get the
                // same synthetic metadata pyramid used by other whole-slide inputs,
                // so opening them never allocates or displays them as a normal stack.
                b.PyramidNativeLevelCount = b.Resolutions.Count;
                AppendSyntheticPyramidResolutions(b);

                // -----------------------------------------------------------------
                // Dimension sizes from the full-resolution array shape
                // -----------------------------------------------------------------

                b.sizeZ = GetAxisSize(firstLevel, "z", 1);
                b.sizeC = channelCount / samplesPerChannel;
                b.sizeT = GetAxisSize(firstLevel, "t", 1);

                // -----------------------------------------------------------------
                // Build a clamped 5D PixelRegion for the tile request.
                //
                // The array axes are declared in the multiscale metadata (typically
                // [t, c, z, y, x]).  We iterate them by name so the code is correct
                // regardless of axis order or count.
                //
                // Every axis gets clamped to [0, shape) and guaranteed end > start
                // so the PixelRegion constructor can never throw.
                // -----------------------------------------------------------------

                var axes = firstLevel.EffectiveAxes;
                var shape = firstLevel.Shape;

                int clampedZ = Math.Clamp(coord.Z, 0, Math.Max(0, b.sizeZ - 1));
                int clampedC = Math.Clamp(coord.C, 0, Math.Max(0, b.sizeC - 1));
                int clampedT = Math.Clamp(coord.T, 0, Math.Max(0, b.sizeT - 1));

                var start = new long[axes.Length];
                var end = new long[axes.Length];

                for (int i = 0; i < axes.Length; i++)
                {
                    var axisName = axes[i].Name.ToLowerInvariant();

                    switch (axisName)
                    {
                        case "t":
                            start[i] = clampedT;
                            end[i] = clampedT + 1;
                            break;

                        case "c":
                            start[i] = clampedC;
                            end[i] = clampedC + 1;
                            break;

                        case "z":
                            start[i] = clampedZ;
                            end[i] = clampedZ + 1;
                            break;

                        case "y":
                            start[i] = Math.Clamp(originY, 0, Math.Max(0, shape[i] - 1));
                            end[i] = Math.Min(shape[i], Math.Max(start[i] + 1, (long)originY + tileHeight));
                            break;

                        case "x":
                            start[i] = Math.Clamp(originX, 0, Math.Max(0, shape[i] - 1));
                            end[i] = Math.Min(shape[i], Math.Max(start[i] + 1, (long)originX + tileWidth));
                            break;

                        default:
                            start[i] = 0;
                            end[i] = shape[i];
                            break;
                    }
                }

                var region = new PixelRegion(start, end);

                // -----------------------------------------------------------------
                // Read the tile
                // -----------------------------------------------------------------

                Status = "Reading tile pixels";

                // Recover actual tile dimensions from the clamped region.
                int actualTileW = GetRegionAxisSize(axes, start, end, "x");
                int actualTileH = GetRegionAxisSize(axes, start, end, "y");
                int xAxisIndex = Array.FindIndex(axes, a => a.Name.Equals("x", StringComparison.OrdinalIgnoreCase));
                int yAxisIndex = Array.FindIndex(axes, a => a.Name.Equals("y", StringComparison.OrdinalIgnoreCase));

                var tileCoordinate = new ZCT(clampedZ, clampedC, clampedT);
                byte[] tileBytes;
                if (isRgbZarr)
                {
                    tileBytes = await ReadZarrRgbTileAsync(firstLevel,
                        (int)start[xAxisIndex], (int)start[yAxisIndex], actualTileW, actualTileH,
                        tileCoordinate, bitsPerChannel / 8).ConfigureAwait(false);
                }
                else
                {
                    RegionResult tileResult = await firstLevel
                        .ReadPixelRegionAsync(region)
                        .ConfigureAwait(false);
                    tileBytes = tileResult.Data;
                }

                Progress = 85;

                using var bm = CreateAForgeBitmap(
                    actualTileW,
                    actualTileH,
                    pixelFormat,
                    tileBytes,
                    tileCoordinate,
                    BitConverter.IsLittleEndian,
                    true);

                Bitmap preview = bm.GetImageRGBA();
                preview.Coordinate = tileCoordinate;
                preview.Plane = b.cameraZarrMetadata?.GetPlane(tileCoordinate);
                b.Buffers.Add(preview);

                // -----------------------------------------------------------------
                // Slide image support for pyramidal datasets
                // -----------------------------------------------------------------

                //if (b.Resolutions.Count > 1)
                //{
                var si = new SlideImage { BioImage = b };
                b.SlideBase = new SlideBase(b, si);
                b.openslideBase = null;
                
                //}
                
                bool hasBaseResolution = b.Resolutions.Count > 0;
                Resolution baseResolution = hasBaseResolution ? b.Resolutions[0] : default;
                int fullWidth = hasBaseResolution && baseResolution.SizeX > 0 ? baseResolution.SizeX : b.SizeX;
                int fullHeight = hasBaseResolution && baseResolution.SizeY > 0 ? baseResolution.SizeY : b.SizeY;
                double basePhysicalX = hasBaseResolution && baseResolution.PhysicalSizeX > 0 ? baseResolution.PhysicalSizeX : b.PhysicalSizeX;
                double basePhysicalY = hasBaseResolution && baseResolution.PhysicalSizeY > 0 ? baseResolution.PhysicalSizeY : b.PhysicalSizeY;
                double basePhysicalZ = hasBaseResolution && baseResolution.PhysicalSizeZ > 0 ? baseResolution.PhysicalSizeZ : b.PhysicalSizeZ;
                double baseStageX = hasBaseResolution ? baseResolution.StageSizeX : b.StageSizeX;
                double baseStageY = hasBaseResolution ? baseResolution.StageSizeY : b.StageSizeY;
                double baseStageZ = hasBaseResolution ? baseResolution.StageSizeZ : b.StageSizeZ;

                b.Volume = new VolumeD(
                    new Point3D(baseStageX, baseStageY, baseStageZ),
                    new Point3D(
                        fullWidth * basePhysicalX,
                        fullHeight * basePhysicalY,
                        b.SizeZ * basePhysicalZ));
                
                // -----------------------------------------------------------------
                // Channels
                // -----------------------------------------------------------------

                int metadataChannelCount = b.cameraZarrMetadata?.ChannelNames.Length ?? 1;
                for (int c = 0; c < metadataChannelCount; c++)
                {
                    var channel = new Channel(c, bitsPerChannel, samplesPerChannel);
                    string name = b.cameraZarrMetadata?.ChannelNames[c];
                    if (!string.IsNullOrWhiteSpace(name))
                        channel.Name = name;
                    b.Channels.Add(channel);
                }

                // -----------------------------------------------------------------
                // Coordinate bookkeeping
                // -----------------------------------------------------------------

                b.StackOrder = Order.ZCT;
                b.UpdateCoords(b.sizeZ, b.sizeC, b.sizeT, Order.ZCT);
                b.Coordinate = tileCoordinate;

                AutoThreshold(b, false);

                if (b.bitsPerPixel > 8)
                    b.StackThreshold(true);
                else
                    b.StackThreshold(false);

                // -----------------------------------------------------------------
                // Pick the best pyramid level for the requested tile size.
                // Walk from lowest-res upward; stop at the first level whose
                // dimensions are at least as large as the tile.
                // -----------------------------------------------------------------

                b.Level = 0;
                for (int i = b.Resolutions.Count - 1; i >= 0; i--)
                {
                    Resolution res = b.Resolutions[i];
                    if (res.SizeX >= tileWidth && res.SizeY >= tileHeight)
                    {
                        b.Level = i;
                        break;
                    }
                }

                Progress = 100;
                Status = "Remote Zarr open complete";
                Recorder.Record($"BioImage.OpenURL(\"{url}\", {coord}, {originX}, {originY}, {tileWidth}, {tileHeight});");
                return b;
            }

        // -------------------------------------------------------------------------
        // Helpers
        // -------------------------------------------------------------------------

        /// <summary>
        /// Gets the extent (end - start) for a named axis from pre-built region arrays.
        /// </summary>
        private static int GetRegionAxisSize(
            AxisMetadata[] axes,
            long[] start, long[] end,
            string axisName)
        {
            for (int i = 0; i < axes.Length; i++)
            {
                if (axes[i].Name.Equals(axisName, StringComparison.OrdinalIgnoreCase))
                    return (int)(end[i] - start[i]);
            }

            return 0;
        }
        // -------------------------------------------------------------------------
        // Helper — extracts a named axis size from a resolution level's shape
        // -------------------------------------------------------------------------

        private static int GetAxisSize(ResolutionLevelNode level, string axisName, int fallback = 0)
        {
            var axes = level.EffectiveAxes;
            var shape = level.Shape;

            for (int i = 0; i < axes.Length; i++)
            {
                if (AxisMatches(axes[i].Name, axisName))
                    return (int)shape[i];
            }

            return fallback;
        }

        private static bool AxisMatches(string actualName, string expectedName)
        {
            if (actualName.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
                return true;

            // OME-Zarr readers sometimes expose the channel axis as "channel"
            // instead of the short form "c".
            return expectedName.Equals("c", StringComparison.OrdinalIgnoreCase) &&
                   actualName.Equals("channel", StringComparison.OrdinalIgnoreCase);
        }
        private static async Task<byte[]> ReadZarrRgbTileAsync(ResolutionLevelNode level,
            int x, int y, int width, int height, ZCT coordinate, int sampleBytes, bool requireComplete = false,
            CancellationToken cancellationToken = default)
        {
            int firstSample = coordinate.C * 3;
            var red = await level.ReadTileAsync(x, y, width, height,
                z: coordinate.Z, c: firstSample, t: coordinate.T, ct: cancellationToken).ConfigureAwait(false);
            var green = await level.ReadTileAsync(x, y, width, height,
                z: coordinate.Z, c: firstSample + 1, t: coordinate.T, ct: cancellationToken).ConfigureAwait(false);
            var blue = await level.ReadTileAsync(x, y, width, height,
                z: coordinate.Z, c: firstSample + 2, t: coordinate.T, ct: cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            int pixelCount = width * height;
            byte[] pixels = new byte[pixelCount * 3 * sampleBytes];
            int copyCount = Math.Min(pixelCount,
                Math.Min(red?.Data?.Length ?? 0, Math.Min(green?.Data?.Length ?? 0, blue?.Data?.Length ?? 0)) / sampleBytes);
            int expectedSampleBytes = pixelCount * sampleBytes;
            if (requireComplete && (red?.Data?.Length != expectedSampleBytes ||
                green?.Data?.Length != expectedSampleBytes || blue?.Data?.Length != expectedSampleBytes))
                throw new InvalidDataException("A packed RGB Zarr tile did not contain every sample.");
            for (int pixel = 0; pixel < copyCount; pixel++)
            {
                int source = pixel * sampleBytes;
                int destination = source * 3;
                blue.Data.AsSpan(source, sampleBytes).CopyTo(pixels.AsSpan(destination, sampleBytes));
                green.Data.AsSpan(source, sampleBytes).CopyTo(pixels.AsSpan(destination + sampleBytes, sampleBytes));
                red.Data.AsSpan(source, sampleBytes).CopyTo(pixels.AsSpan(destination + 2 * sampleBytes, sampleBytes));
            }
            return pixels;
        }

        static AForge.Bitmap CreateAForgeBitmap(
        int width,
        int height,
        PixelFormat px,
        byte[] data,
        ZCT coord,
        bool littleEndian,
        bool interleaved)
        {
            return new AForge.Bitmap(
                "",
                width,
                height,
                px,
                data,
                new AForge.ZCT(coord.Z, coord.C, coord.T),
                0,
                null,
                littleEndian: littleEndian,
                interleaved: interleaved);
        }
        
        /// > The function checks if the image is a Tiff image and if it is, it checks if the image is a
        /// series of images
        /// 
        /// @param file the path to the file
        /// 
        /// @return a boolean value.
        public static bool isTiffSeries(string file)
        {
            Tiff image = Tiff.Open(file, "r");
            string desc = "";
            FieldValue[] f = image.GetField(TiffTag.IMAGEDESCRIPTION);
            image.Close();
            string[] sts = desc.Split('\n');
            int index = 0;
            for (int i = 0; i < sts.Length; i++)
            {
                if (sts[i].StartsWith("-ImageInfo"))
                {
                    string val = sts[i].Substring(11);
                    val = val.Substring(0, val.IndexOf(':'));
                    int serie = int.Parse(val);
                    if (sts[i].Length > 10)
                    {
                        string cht = sts[i].Substring(sts[i].IndexOf('{'), sts[i].Length - sts[i].IndexOf('{'));
                        ImageInfo info = JsonConvert.DeserializeObject<ImageInfo>(cht);
                        if (info.Series > 1)
                            return true;
                        else
                            return false;
                    }
                }
            }
            return false;
        }
        /// If the file is a TIFF, check the ImageDescription tag for the string "OME-XML". If it's
        /// there, return true. If it's not a TIFF, return true. If it's a PNG, JPG, JPEG, or BMP,
        /// return false
        /// 
        /// @param file the path to the image file
        /// 
        /// @return A boolean value.
        public static bool isOME(string file)
        {
            if (file.EndsWith(".ome.tif", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(".ome.tiff", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (IsTiffPath(file))
            {
                using var image = Tiff.Open(file, "r");
                return ReadTiffDescription(image)?.Contains("OME-XML", StringComparison.Ordinal) == true;
            }
            if ((file.EndsWith("png") || file.EndsWith("PNG") || file.EndsWith("jpg") || file.EndsWith("JPG") ||
                file.EndsWith("jpeg") || file.EndsWith("JPEG") || file.EndsWith("bmp") || file.EndsWith("BMP")))
            {
                return false;
            }
            else return true;
        }
        /// > If the file is an OME file and has more than one series, return true
        /// 
        /// @param file the file to be checked
        /// 
        /// @return A boolean value.
        public static bool isOMESeries(string file)
        {
            if (!isOME(file))
                return false;
            return GetSeriesCount(file) > 1;
        }
        public static void SaveOME(string file, string ID)
        {
            BioImage[] sts = new BioImage[1];
            sts[0] = Images.GetImage(ID);
            SaveOMESeries(sts, file, BioImage.Planes);
            Recorder.Record($"BioImage.SaveOME(\"{file}\", \"{ID}\");");
        }

        public static void SaveOME(BioImage image, string file)
        {
            BioImage[] sts = new BioImage[1];
            sts[0] = image;
            SaveOMESeries(sts, file, BioImage.Planes);
            Recorder.Record($"BioImage.SaveOME({image}, \"{file}\");");
        }
        /// <summary>
        /// Sorts an array of ROIs by their Type property (alphabetically by default).
        /// </summary>
        public static ROI[] SortByType(ROI[] annotations)
        {
            if (annotations == null || annotations.Length == 0)
                return Array.Empty<ROI>();

            return annotations
                .OrderBy<ROI, string>(r => r.type.ToString(), StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        /// This function takes a list of image files and saves them as a single OME-TIFF file
        /// 
        /// @param files an array of file paths to the images to be saved
        /// @param f the file name to save to
        /// @param planes if true, the planes will be saved as well.
        public static void SaveOMESeries(BioImage[] files, string f, bool planes) =>
            SaveOMESeries(files, f, planes, CancellationToken.None);

        /// <summary>Writes an OME image and discards staged output if cancellation wins before publication.</summary>
        public static void SaveOMESeries(BioImage[] files, string f, bool planes, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureBioFormatsInitialized();
            cancellationToken.ThrowIfCancellationRequested();
            var cameraResolutions = files.Select(image => image.GetCameraExportResolutions()).ToArray();
            double totalPixelBytes = 0;
            for (int series = 0; series < files.Length; series++)
            {
                var image = files[series];
                var levels = cameraResolutions[series];
                if (levels.Length == 0)
                {
                    totalPixelBytes += image.Buffers.Sum(buffer => (double)buffer.Bytes.LongLength);
                    continue;
                }

                double bytesPerPixelAcrossPlanes = (double)image.SizeT * image.SizeZ * image.SizeC *
                    GetBytesPerPixel(levels[0].PixelFormat);
                foreach (var level in levels)
                    totalPixelBytes += bytesPerPixelAcrossPlanes * level.SizeX * level.SizeY;
            }

            double writtenPixelBytes = 0;
            void ReportWrittenPixels(long bytes)
            {
                if (totalPixelBytes <= 0)
                    return;

                writtenPixelBytes += bytes;
                // Keep the last percent for finalizing and publishing the file.
                Volatile.Write(ref Progress, (float)(99 * Math.Min(1, writtenPixelBytes / totalPixelBytes)));
            }

            bool includesCameraExport = cameraResolutions.Any(levels => levels.Length > 0);
            bool includesPyramid = cameraResolutions.Any(levels => levels.Length > 1);
            var acquisitionStarts = files.Select(image => image.AcquisitionStartUtc).ToArray();
            bool writeAcquisitionTimes = acquisitionStarts.Any(start => start.HasValue) &&
                (includesCameraExport || new loci.formats.@out.OMETiffWriter().isThisType(f));
            bool tiffOutput = includesCameraExport || new loci.formats.@out.TiffWriter().isThisType(f);
            bool stageOutput = tiffOutput || writeAcquisitionTimes || cancellationToken.CanBeCanceled;
            if (!stageOutput && File.Exists(f))
                File.Delete(f);
            // The generic writer defaults missing physical lengths to one micron.
            double SafePositive(double v) => v > 0 && double.IsFinite(v) ? v : 1;

            // Create a single metadata store for all series
            loci.formats.meta.IMetadata omexml = service.createOMEXMLMetadata();
            Volatile.Write(ref Progress, 0);
            Status = "Saving OME Image Metadata.";

            // Create one Instrument + one LightSource (must exist and have IDs)
            string instrumentID = "Instrument:0";
            string lightSourceID = "LightSource:0";
            omexml.setInstrumentID(instrumentID, 0);
            omexml.setLightEmittingDiodeID(lightSourceID, 0, 0); // Fixed: use 0 instead of undefined 'serie'
            omexml.setLightEmittingDiodeModel("ModelName", 0, 0); // Fixed: use 0 instead of undefined 'serie'

            // Build metadata for each series
            int mapAnnotationIndex = 0;
            int nextRoiIndex = 0;
            var usedRoiIds = new HashSet<string>(StringComparer.Ordinal);
            var usedShapeIds = new HashSet<string>(StringComparer.Ordinal);

            static string UniqueAnnotationId(string? requested, string fallback, HashSet<string> used)
            {
                if (!string.IsNullOrWhiteSpace(requested) && used.Add(requested))
                    return requested;

                string id = fallback;
                for (int suffix = 1; !used.Add(id); suffix++)
                    id = $"{fallback}:{suffix}";
                return id;
            }
            for (int serie = 0; serie < files.Length; serie++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BioImage b = files[serie];

                // Required Image / Pixels IDs
                omexml.setImageID($"Image:{serie}", serie);
                omexml.setPixelsID($"Pixels:{serie}", serie);

                var sourceField = b.mosaicFieldSource;
                int annotationReference = 0;
                bool cameraExport = cameraResolutions[serie].Length != 0;
                var cameraResolution = cameraExport ? cameraResolutions[serie][0] : default;
                PixelFormat saveFormat = cameraExport ? cameraResolution.PixelFormat :
                    b.Buffers.Count > 0 ? b.Buffers[0].PixelFormat :
                    (b.Resolutions.Count > 0 ? b.Resolutions[Math.Clamp(b.Level, 0, b.Resolutions.Count - 1)].PixelFormat : PixelFormat.Format8bppIndexed);
                if (cameraExport && saveFormat is not (PixelFormat.Format8bppIndexed or PixelFormat.Format16bppGrayScale
                    or PixelFormat.Format24bppRgb or PixelFormat.Format48bppRgb))
                    throw new NotSupportedException($"Cannot save camera pixel format {saveFormat} as OME-TIFF.");
                bool packedRgb =
                    saveFormat == PixelFormat.Format24bppRgb ||
                    saveFormat == PixelFormat.Format48bppRgb ||
                    saveFormat == PixelFormat.Format32bppArgb ||
                    saveFormat == PixelFormat.Format32bppPArgb ||
                    saveFormat == PixelFormat.Format32bppRgb ||
                    saveFormat == PixelFormat.Format64bppArgb ||
                    saveFormat == PixelFormat.Format64bppPArgb;
                int samples = cameraExport && packedRgb ? 3 : 1;
                int bytesPerPixel = GetBytesPerPixel(saveFormat);
                bool sixteenBit = bytesPerPixel == 2 || bytesPerPixel == 6 || bytesPerPixel == 8;

                // Pixel layout and type must match the actual plane bytes we hand to Bio-Formats.
                omexml.setPixelsDimensionOrder(ome.xml.model.enums.DimensionOrder.XYCZT, serie);
                omexml.setPixelsInterleaved(java.lang.Boolean.valueOf(packedRgb), serie);
                omexml.setPixelsType(
                    sixteenBit ? ome.xml.model.enums.PixelType.UINT16 : ome.xml.model.enums.PixelType.UINT8,
                    serie);

                // Sizes (must be PositiveInteger)
                omexml.setPixelsSizeX(new ome.xml.model.primitives.PositiveInteger(java.lang.Integer.valueOf(cameraExport ? cameraResolution.SizeX : b.SizeX)), serie);
                omexml.setPixelsSizeY(new ome.xml.model.primitives.PositiveInteger(java.lang.Integer.valueOf(cameraExport ? cameraResolution.SizeY : b.SizeY)), serie);
                omexml.setPixelsSizeZ(new ome.xml.model.primitives.PositiveInteger(java.lang.Integer.valueOf(b.SizeZ)), serie);
                omexml.setPixelsSizeT(new ome.xml.model.primitives.PositiveInteger(java.lang.Integer.valueOf(b.SizeT)), serie);
                omexml.setPixelsSizeC(new ome.xml.model.primitives.PositiveInteger(java.lang.Integer.valueOf(checked(b.SizeC * samples))), serie);
                double nominalSeconds = b.ZarrTimeIncrementSeconds ?? b.frameInterval;
                if (b.meta?.getPixelsTimeIncrement(b.series) is { } increment)
                    omexml.setPixelsTimeIncrement(increment, serie);
                else if (nominalSeconds is > 0 and < double.PositiveInfinity)
                    omexml.setPixelsTimeIncrement(new ome.units.quantity.Time(java.lang.Double.valueOf(nominalSeconds), ome.units.UNITS.SECOND), serie);
                // Endianness
                omexml.setPixelsBigEndian(java.lang.Boolean.valueOf(!BitConverter.IsLittleEndian), serie);

                if (!cameraExport)
                {
                    omexml.setPixelsPhysicalSizeX(MicronLength(SafePositive(b.PhysicalSizeX)), serie);
                    omexml.setPixelsPhysicalSizeY(MicronLength(SafePositive(b.PhysicalSizeY)), serie);
                    omexml.setPixelsPhysicalSizeZ(MicronLength(SafePositive(b.PhysicalSizeZ)), serie);
                    omexml.setStageLabelName($"StageLabel:{serie}", serie);
                    omexml.setStageLabelX(MicronLength(b.Volume.Location.X), serie);
                    omexml.setStageLabelY(MicronLength(b.Volume.Location.Y), serie);
                    omexml.setStageLabelZ(MicronLength(b.Volume.Location.Z), serie);
                }
                else
                {
                    if (sourceField != null)
                    {
                        sourceField.WriteOme(omexml, serie, mapAnnotationIndex++, cameraResolutions[serie]);
                        annotationReference++;
                    }
                    if (b.CameraPyramidCalibration?.WriteOme(omexml, serie, mapAnnotationIndex, annotationReference,
                        cameraResolutions[serie]) == true)
                    {
                        mapAnnotationIndex++;
                        annotationReference++;
                    }
                    var pixelSizes = sourceField?.PixelSizeMicrometers ?? b.GetCameraPixelSizes(cameraResolution);
                    b.WriteCameraMeasurements(omexml, serie, pixelSizes, planes, cancellationToken);
                }

                if (b.TimeLapseRecovery is { } recovery && recovery.Recovered == b.SizeT)
                    recovery.WriteOme(omexml, serie, mapAnnotationIndex++, annotationReference++);
                b.CaptureSettings.WriteOme(omexml, serie, ref mapAnnotationIndex, ref annotationReference);

                if (cameraExport && b.AcquisitionStartUtc == null && b.meta?.getImageAcquisitionDate(b.series) is { } date)
                    omexml.setImageAcquisitionDate(date, serie);

                // Ensure Image references the Instrument - MOVED INSIDE LOOP
                omexml.setImageInstrumentRef(instrumentID, serie);

                // Build channel list (split RGB-packed channel into three if needed)
                List<Channel> chs = new List<Channel>();
                if (!cameraExport && b.Channels.Count == 1 && b.Channels[0].range.Length == 3)
                {
                    for (int cind = 0; cind < 3; cind++)
                    {
                        Channel ch = b.Channels[0].Copy();
                        ch.SamplesPerPixel = 1;
                        ch.range = new IntRange[] { b.Channels[0].range[cind] };
                        chs.Add(ch);
                    }
                }
                else
                {
                    chs.AddRange(b.Channels);
                }

                // Channels metadata — channel index is c, image index is serie
                for (int c = 0; c < chs.Count; c++)
                {
                    Channel ch = chs[c];

                    string channelId = $"Channel:{c}:{serie}";
                    omexml.setChannelID(channelId, serie, c); // Fixed: swapped parameters - should be (id, imageIndex, channelIndex)

                    // Samples per pixel must reflect the serialized channel layout, not stale copied metadata.
                    omexml.setChannelSamplesPerPixel(new ome.xml.model.primitives.PositiveInteger(java.lang.Integer.valueOf(samples)), serie, c);

                    omexml.setChannelName(ch.Name ?? channelId, serie, c);

                    // Channel color (nullable)
                    if (ch.Color != null)
                        omexml.setChannelColor(new ome.xml.model.primitives.Color(ch.Color.Value.R, ch.Color.Value.G, ch.Color.Value.B, ch.Color.Value.A), serie, c);
                    else
                        omexml.setChannelColor(null, serie, c);

                    // Emission/excitation must be null if zero or absent (can't be 0.0)
                    if (ch.Emission != 0.0)
                        omexml.setChannelEmissionWavelength(new ome.units.quantity.Length(java.lang.Double.valueOf(ch.Emission), ome.units.UNITS.NANOMETER), serie, c);
                    else
                        omexml.setChannelEmissionWavelength(null, serie, c);

                    if (ch.Excitation != 0.0)
                        omexml.setChannelExcitationWavelength(new ome.units.quantity.Length(java.lang.Double.valueOf(ch.Excitation), ome.units.UNITS.NANOMETER), serie, c);
                    else
                        omexml.setChannelExcitationWavelength(null, serie, c);

                    // Fluor
                    omexml.setChannelFluor(ch.Fluor, serie, c);

                    // Light source settings
                    string lightSourceSettingsID = $"LightSourceSettings:{c}:{serie}";
                    omexml.setChannelLightSourceSettingsID(lightSourceSettingsID, serie, c);
                }
                var annotationGroups = new Dictionary<string, (int Index, int NextShape)>(StringComparer.Ordinal);
                int imageRoiRef = 0;
                foreach (ROI an in SortByType(b.Annotations.ToArray()))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (an == null || an.type is not (ROI.Type.Point or ROI.Type.Polygon or ROI.Type.Polyline or
                        ROI.Type.Freeform or ROI.Type.Rectangle or ROI.Type.Line or ROI.Type.Ellipse or ROI.Type.Label or ROI.Type.Mask) ||
                        (an.type == ROI.Type.Line && an.GetPointCount() != 2) ||
                        (an.type == ROI.Type.Mask && an.roiMask == null))
                        continue;

                    byte[] maskBytes = [];
                    int cropWidth = 0, cropHeight = 0, startX = 0, startY = 0;
                    if (an.type == ROI.Type.Mask)
                    {
                        Resolution root = b.Resolutions[0];
                        maskBytes = an.roiMask.GetBytesCropped(root.SizeX, root.SizeY, out cropWidth, out cropHeight, out startX, out startY);
                        if (maskBytes == null || maskBytes.Length == 0 || (long)cropWidth * cropHeight != maskBytes.Length)
                            continue;
                        maskBytes = PackOmeMask(maskBytes);
                    }

                    int roiIndex, shapeIndex;
                    bool hasGroup = !string.IsNullOrEmpty(an.roiID);
                    if (hasGroup && annotationGroups.TryGetValue(an.roiID, out var group))
                    {
                        roiIndex = group.Index;
                        shapeIndex = group.NextShape;
                    }
                    else
                    {
                        roiIndex = nextRoiIndex++;
                        shapeIndex = 0;
                        string roiId = UniqueAnnotationId(an.roiID, $"ROI:{roiIndex}", usedRoiIds);
                        omexml.setROIID(roiId, roiIndex);
                        omexml.setImageROIRef(roiId, serie, imageRoiRef++);
                        omexml.setROIName(string.IsNullOrEmpty(an.roiName) ? roiId : an.roiName, roiIndex);
                    }
                    if (hasGroup)
                        annotationGroups[an.roiID] = (roiIndex, shapeIndex + 1);

                    string shapeId = UniqueAnnotationId(an.id, $"Shape:{roiIndex}:{shapeIndex}", usedShapeIds);
                    if (an.type == ROI.Type.Point)
                    {
                        PointD anchor = an.GetPointCount() == 1 ? an.GetPoint(0) : new PointD(an.X, an.Y);
                        PointD pixel = b.GetAnnotationGrid().ToPixel(anchor);
                        omexml.setPointID(shapeId, roiIndex, shapeIndex);
                        omexml.setPointX(java.lang.Double.valueOf(pixel.X), roiIndex, shapeIndex);
                        omexml.setPointY(java.lang.Double.valueOf(pixel.Y), roiIndex, shapeIndex);
                        omexml.setPointTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setPointTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setPointTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setPointText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setPointText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setPointFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setPointStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setPointStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setPointFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Polygon || an.type == ROI.Type.Freeform)
                    {
                        omexml.setPolygonID(shapeId, roiIndex, shapeIndex);
                        omexml.setPolygonPoints(b.FormatAnnotationPixelPoints(an), roiIndex, shapeIndex);
                        omexml.setPolygonTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setPolygonTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setPolygonTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setPolygonText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setPolygonText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setPolygonFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setPolygonStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setPolygonStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setPolygonFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Polyline)
                    {
                        omexml.setPolylineID(shapeId, roiIndex, shapeIndex);
                        omexml.setPolylinePoints(b.FormatAnnotationPixelPoints(an), roiIndex, shapeIndex);
                        omexml.setPolylineTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setPolylineTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setPolylineTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setPolylineText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setPolylineText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setPolylineFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setPolylineStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setPolylineStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setPolylineFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Rectangle)
                    {
                        RectangleD pixels = b.GetAnnotationGrid().ToPixel(an.BoundingBox);
                        omexml.setRectangleID(shapeId, roiIndex, shapeIndex);
                        omexml.setRectangleWidth(java.lang.Double.valueOf(pixels.W), roiIndex, shapeIndex);
                        omexml.setRectangleHeight(java.lang.Double.valueOf(pixels.H), roiIndex, shapeIndex);
                        omexml.setRectangleX(java.lang.Double.valueOf(pixels.X), roiIndex, shapeIndex);
                        omexml.setRectangleY(java.lang.Double.valueOf(pixels.Y), roiIndex, shapeIndex);
                        omexml.setRectangleTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setRectangleTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setRectangleTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setRectangleText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setRectangleText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setRectangleFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setRectangleStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setRectangleStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setRectangleFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Line)
                    {
                        omexml.setLineID(shapeId, roiIndex, shapeIndex);
                        PointD start = b.GetAnnotationGrid().ToPixel(an.GetPoint(0));
                        PointD end = b.GetAnnotationGrid().ToPixel(an.GetPoint(1));
                        omexml.setLineX1(java.lang.Double.valueOf(start.X), roiIndex, shapeIndex);
                        omexml.setLineY1(java.lang.Double.valueOf(start.Y), roiIndex, shapeIndex);
                        omexml.setLineX2(java.lang.Double.valueOf(end.X), roiIndex, shapeIndex);
                        omexml.setLineY2(java.lang.Double.valueOf(end.Y), roiIndex, shapeIndex);
                        omexml.setLineTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setLineTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setLineTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setLineText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setLineText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setLineFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setLineStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setLineStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setLineFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Ellipse)
                    {
                        RectangleD pixels = b.GetAnnotationGrid().ToPixel(an.BoundingBox);
                        double radiusX = pixels.W / 2;
                        double radiusY = pixels.H / 2;
                        omexml.setEllipseID(shapeId, roiIndex, shapeIndex);
                        omexml.setEllipseRadiusX(java.lang.Double.valueOf(radiusX), roiIndex, shapeIndex);
                        omexml.setEllipseRadiusY(java.lang.Double.valueOf(radiusY), roiIndex, shapeIndex);
                        omexml.setEllipseX(java.lang.Double.valueOf(pixels.X + radiusX), roiIndex, shapeIndex);
                        omexml.setEllipseY(java.lang.Double.valueOf(pixels.Y + radiusY), roiIndex, shapeIndex);
                        omexml.setEllipseTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setEllipseTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setEllipseTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setEllipseText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setEllipseText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setEllipseFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setEllipseStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setEllipseStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setEllipseFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Label)
                    {
                        PointD anchor = an.GetPointCount() == 1 ? an.Point : new PointD(an.X, an.Y);
                        PointD pixel = b.GetAnnotationGrid().ToPixel(anchor);
                        omexml.setLabelID(shapeId, roiIndex, shapeIndex);
                        omexml.setLabelX(java.lang.Double.valueOf(pixel.X), roiIndex, shapeIndex);
                        omexml.setLabelY(java.lang.Double.valueOf(pixel.Y), roiIndex, shapeIndex);
                        omexml.setLabelTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setLabelTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setLabelTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setLabelText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setLabelText(shapeIndex.ToString(), roiIndex, shapeIndex);
                        // OME Shape.FontSize is a non-negative integer.
                        double fontSize = Math.Round(an.fontSize, MidpointRounding.AwayFromZero);
                        if (fontSize is >= 0 and <= int.MaxValue)
                        {
                            var length = new ome.units.quantity.Length(java.lang.Double.valueOf(fontSize), ome.units.UNITS.PIXEL);
                            omexml.setLabelFontSize(length, roiIndex, shapeIndex);
                        }
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setLabelStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setLabelStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setLabelFillColor(colf, roiIndex, shapeIndex);
                    }
                    else
                    if (an.type == ROI.Type.Mask)
                    {
                        var grid = b.GetPhysicalAnnotationGrid();
                        double physX = an.roiMask.PhysicalSizeX is > 0 and < double.PositiveInfinity ? an.roiMask.PhysicalSizeX : grid.X;
                        double physY = an.roiMask.PhysicalSizeY is > 0 and < double.PositiveInfinity ? an.roiMask.PhysicalSizeY : grid.Y;
                        var pixel = grid.ToPixel(new PointD((an.roiMask.X + startX) * physX, (an.roiMask.Y + startY) * physY));
                        double scaleX = physX / grid.X;
                        double scaleY = physY / grid.Y;

                        omexml.setMaskID(shapeId, roiIndex, shapeIndex);
                        omexml.setMaskX(java.lang.Double.valueOf(pixel.X), roiIndex, shapeIndex);
                        omexml.setMaskY(java.lang.Double.valueOf(pixel.Y), roiIndex, shapeIndex);
                        if (scaleX != 1 || scaleY != 1)
                        {
                            var transform = new ome.xml.model.AffineTransform();
                            transform.setA00(java.lang.Double.valueOf(scaleX));
                            transform.setA01(java.lang.Double.valueOf(0));
                            transform.setA02(java.lang.Double.valueOf(pixel.X * (1 - scaleX)));
                            transform.setA10(java.lang.Double.valueOf(0));
                            transform.setA11(java.lang.Double.valueOf(scaleY));
                            transform.setA12(java.lang.Double.valueOf(pixel.Y * (1 - scaleY)));
                            omexml.setMaskTransform(transform, roiIndex, shapeIndex);
                        }
                        omexml.setMaskTheZ(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.Z)), roiIndex, shapeIndex);
                        omexml.setMaskTheC(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.C)), roiIndex, shapeIndex);
                        omexml.setMaskTheT(new NonNegativeInteger(java.lang.Integer.valueOf(an.coord.T)), roiIndex, shapeIndex);
                        omexml.setMaskWidth(java.lang.Double.valueOf(cropWidth), roiIndex, shapeIndex);
                        omexml.setMaskHeight(java.lang.Double.valueOf(cropHeight), roiIndex, shapeIndex);
                        if (an.Text != "")
                            omexml.setMaskText(an.Text, roiIndex, shapeIndex);
                        else
                            omexml.setMaskText(shapeIndex.ToString(), roiIndex, shapeIndex);

                        ome.units.quantity.Length fl = new ome.units.quantity.Length(java.lang.Double.valueOf(an.fontSize), ome.units.UNITS.PIXEL);
                        omexml.setMaskFontSize(fl, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color col = new ome.xml.model.primitives.Color(an.strokeColor.R, an.strokeColor.G, an.strokeColor.B, an.strokeColor.A);
                        omexml.setMaskStrokeColor(col, roiIndex, shapeIndex);
                        ome.units.quantity.Length sw = new ome.units.quantity.Length(java.lang.Double.valueOf(an.strokeWidth), ome.units.UNITS.PIXEL);
                        omexml.setMaskStrokeWidth(sw, roiIndex, shapeIndex);
                        ome.xml.model.primitives.Color colf = new ome.xml.model.primitives.Color(an.fillColor.R, an.fillColor.G, an.fillColor.B, an.fillColor.A);
                        omexml.setMaskFillColor(colf, roiIndex, shapeIndex);
                        omexml.setMaskBinData(maskBytes, roiIndex, shapeIndex);
                        omexml.setMaskBinDataBigEndian(java.lang.Boolean.valueOf(true), roiIndex, shapeIndex);
                        long encodedLength = ((maskBytes.LongLength + 2) / 3) * 4;
                        omexml.setMaskBinDataLength(new NonNegativeLong(java.lang.Long.valueOf(encodedLength)), roiIndex, shapeIndex);
                        omexml.setMaskBinDataCompression(ome.xml.model.enums.Compression.NONE, roiIndex, shapeIndex);
                    }
                }

            } // end metadata build loop

            cancellationToken.ThrowIfCancellationRequested();
            string destination = Path.GetFullPath(f);
            string? stage = stageOutput
                ? Path.Combine(Path.GetDirectoryName(destination)!, ".biolib-ome-" + Guid.NewGuid().ToString("N"))
                : null;
            IFormatWriter writer = null;
            try
            {
                if (stage != null)
                    Directory.CreateDirectory(stage);
                string output = stage == null ? f : Path.Combine(stage, Path.GetFileName(destination));
                writer = includesPyramid ? new loci.formats.@out.PyramidOMETiffWriter()
                    : includesCameraExport ? new loci.formats.@out.OMETiffWriter() : new ImageWriter();
                writer.setMetadataRetrieve(omexml);
                if (includesCameraExport)
                    writer.setWriteSequentially(true);
                if (writer is loci.formats.@out.TiffWriter tiffWriter && RequiresBigTiffForTiledExport(files, cameraResolutions))
                    tiffWriter.setBigTiff(true);
                writer.setId(output);
                if (includesPyramid)
                {
                    for (int series = 0; series < files.Length; series++)
                    {
                        if (cameraResolutions[series].Length <= 1)
                            continue;
                        writer.setSeries(series);
                        var reduced = new java.util.ArrayList();
                        for (int level = 1; level < cameraResolutions[series].Length; level++)
                        {
                            var resolution = cameraResolutions[series][level];
                            reduced.add(new loci.formats.Resolution(level, resolution.SizeX, resolution.SizeY));
                        }

                        writer.setResolutions(reduced);
                    }
                }

                // Write every series / plane
                Status = "Writing OME-TIFF pixels";
                for (int serie = 0; serie < files.Length; serie++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    BioImage b = files[serie];
                    writer.setSeries(serie);
                    if (includesPyramid)
                        writer.setResolution(0);

                    if (cameraResolutions[serie].Length != 0)
                    {
                        b.WriteCameraPixelsAsync(writer, cameraResolutions[serie], ReportWrittenPixels, cancellationToken)
                            .GetAwaiter().GetResult();
                        continue;
                    }
                    if (includesCameraExport)
                        writer.setInterleaved(false);

                    for (int bu = 0; bu < b.Buffers.Count; bu++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var buffer = b.Buffers[bu];
                        byte[] bts = buffer.GetSaveBytes(BitConverter.IsLittleEndian);
                        cancellationToken.ThrowIfCancellationRequested();
                        writer.saveBytes(bu, bts);
                        ReportWrittenPixels(buffer.Bytes.LongLength);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                Status = "Finalizing OME-TIFF";
                writer.close();
                writer = null;
                cancellationToken.ThrowIfCancellationRequested();
                if (writeAcquisitionTimes)
                    CameraAcquisitionTime.WriteOmeTiff(output, acquisitionStarts);
                if (tiffOutput)
                    BigTiffCompatibility.NormalizeDirectoryTags(output, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (stage != null)
                    File.Move(output, destination, overwrite: true);

                Volatile.Write(ref Progress, 100);
                Status = "OME-TIFF saved";
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Dump OME-XML for debugging
                try
                {
                    string xmlDump = ((loci.formats.ome.OMEXMLMetadata)omexml).dumpXML();
                    Console.WriteLine("OME-XML dump:\n" + xmlDump);
                }
                catch
                {
                    // ignore dump failure
                }

                Console.WriteLine("SaveOMESeries exception: " + ex.ToString());
                throw;
            }
            finally
            {
                if (writer != null)
                {
                    try { writer.close(); } catch { }
                }
                if (stage != null)
                {
                    try { Directory.Delete(stage, recursive: true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }

            Recorder.Record($"BioImage.SaveOMESeries(new string[] {{ {string.Join(", ", files.Select(file => $"\"{file}\""))} }}, \"{f}\", BioImage.Planes);");
        }
        private readonly record struct AnnotationGrid(double X, double Y, double OriginX, double OriginY)
        {
            public PointD ToPixel(PointD world) => new((world.X - OriginX) / X, (world.Y - OriginY) / Y);

            public PointD ToWorld(PointD pixel) => new(OriginX + pixel.X * X, OriginY + pixel.Y * Y);

            public RectangleD ToPixel(RectangleD bounds) =>
                new((bounds.X - OriginX) / X, (bounds.Y - OriginY) / Y, bounds.W / X, bounds.H / Y);

            public RectangleD ToWorld(RectangleD bounds) =>
                new(OriginX + bounds.X * X, OriginY + bounds.Y * Y, bounds.W * X, bounds.H * Y);
        }

        private AnnotationGrid GetPhysicalAnnotationGrid()
        {
            var root = Resolutions[0];
            double spacingX = root.PhysicalSizeX is > 0 and < double.PositiveInfinity ? root.PhysicalSizeX : 1;
            double spacingY = root.PhysicalSizeY is > 0 and < double.PositiveInfinity ? root.PhysicalSizeY : 1;
            return new(spacingX, spacingY, Volume.Location.X, Volume.Location.Y);
        }

        private AnnotationGrid GetAnnotationGrid()
        {
            var physical = GetPhysicalAnnotationGrid();
            if (!isPyramidal)
                return physical;
            var root = Resolutions[0];

            ITileSchema? schema = OpenSlideBase?.Schema ?? SlideBase?.Schema;
            if (schema?.Resolutions.TryGetValue(0, out var level) == true &&
                level.UnitsPerPixel is > 0 and < double.PositiveInfinity)
                return new(level.UnitsPerPixel, level.UnitsPerPixel, schema.Extent.MinX, -schema.Extent.MaxY);

            // Match the SlideBase grid before the OME reader constructs the slide.
            double baseSpacing = root.PhysicalSizeX is > 0 and < double.PositiveInfinity ? physical.X : physical.Y;
            double unit = SlideSourceBase.UseRealResolution ? baseSpacing : 1;
            return new(unit, unit, root.StageSizeX, root.StageSizeY);
        }

        private string FormatAnnotationPixelPoints(ROI annotation)
        {
            var grid = GetAnnotationGrid();
            return string.Join(" ", annotation.Points.Select(point => grid.ToPixel(point))
                .Select(pixel => FormattableString.Invariant($"{pixel.X},{pixel.Y}")));
        }

        private PointD[] FromAnnotationPixelPoints(PointD[] pixels)
        {
            var grid = GetAnnotationGrid();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = grid.ToWorld(pixels[i]);
            return pixels;
        }

        private static ome.units.quantity.Length? MicronLength(double? value) =>
            value is double length && double.IsFinite(length)
                ? new ome.units.quantity.Length(java.lang.Double.valueOf(length), ome.units.UNITS.MICROMETER) : null;

        private (double? X, double? Y, double? Z) GetCameraPixelSizes(Resolution resolution) =>
            ZarrCameraPixelSizes ?? (meta == null
                ? (resolution.PhysicalSizeX, resolution.PhysicalSizeY, resolution.PhysicalSizeZ)
                : (ReadOmeLength(meta.getPixelsPhysicalSizeX(series), true),
                    ReadOmeLength(meta.getPixelsPhysicalSizeY(series), true),
                    ReadOmeLength(meta.getPixelsPhysicalSizeZ(series), true)));

        private void WriteCameraMeasurements(IMetadata target, int targetSeries,
            (double? X, double? Y, double? Z) pixelSizes, bool planes, CancellationToken cancellationToken)
        {
            var (pixelX, pixelY, pixelZ) = pixelSizes;
            if (pixelX > 0) target.setPixelsPhysicalSizeX(MicronLength(pixelX), targetSeries);
            if (pixelY > 0) target.setPixelsPhysicalSizeY(MicronLength(pixelY), targetSeries);
            if (pixelZ > 0) target.setPixelsPhysicalSizeZ(MicronLength(pixelZ), targetSeries);

            double? stageX, stageY, stageZ;
            if (meta != null)
            {
                var stage = (meta.getRoot() as ome.xml.model.OME)?.getImage(series)?.getStageLabel();
                stageX = ReadOmeLength(stage?.getX(), true);
                stageY = ReadOmeLength(stage?.getY(), true);
                stageZ = ReadOmeLength(stage?.getZ(), true);
            }
            else
            {
                var stage = cameraZarrMetadata?.GetPlaneMeasurements(new ZCT(0, 0, 0));
                (stageX, stageY, stageZ) = (stage?.X, stage?.Y, stage?.Z);
            }
            if (stageX.HasValue || stageY.HasValue || stageZ.HasValue)
            {
                target.setStageLabelName($"StageLabel:{targetSeries}", targetSeries);
                target.setStageLabelX(MicronLength(stageX), targetSeries);
                target.setStageLabelY(MicronLength(stageY), targetSeries);
                target.setStageLabelZ(MicronLength(stageZ), targetSeries);
            }

            if (!planes)
                return;

            int outputPlane = 0;
            if (meta != null)
            {
                for (int index = 0; index < meta.getPlaneCount(series); index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var z = meta.getPlaneTheZ(series, index);
                    var c = meta.getPlaneTheC(series, index);
                    var t = meta.getPlaneTheT(series, index);
                    if (z == null || c == null || t == null)
                        continue;
                    WritePlane(z, c, t,
                        meta.getPlaneDeltaT(series, index)?.value(ome.units.UNITS.SECOND)?.doubleValue(),
                        meta.getPlaneExposureTime(series, index)?.value(ome.units.UNITS.SECOND)?.doubleValue(),
                        ReadOmeLength(meta.getPlanePositionX(series, index), true),
                        ReadOmeLength(meta.getPlanePositionY(series, index), true),
                        ReadOmeLength(meta.getPlanePositionZ(series, index), true));
                }
            }
            else if (cameraZarrMetadata != null)
            {
                for (int t = 0; t < SizeT; t++)
                for (int z = 0; z < SizeZ; z++)
                for (int c = 0; c < SizeC; c++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var position = cameraZarrMetadata.GetPlaneMeasurements(new ZCT(z, c, t));
                    if (position != default)
                        WritePlane(new NonNegativeInteger(java.lang.Integer.valueOf(z)), new NonNegativeInteger(java.lang.Integer.valueOf(c)),
                            new NonNegativeInteger(java.lang.Integer.valueOf(t)),
                            position.ElapsedSeconds, position.ExposureSeconds, position.X, position.Y, position.Z);
                }
            }

            void WritePlane(NonNegativeInteger z, NonNegativeInteger c, NonNegativeInteger t,
                double? elapsed, double? exposure, double? x, double? y, double? stageZForPlane)
            {
                target.setPlaneTheZ(z, targetSeries, outputPlane);
                target.setPlaneTheC(c, targetSeries, outputPlane);
                target.setPlaneTheT(t, targetSeries, outputPlane);
                if (elapsed is >= 0 and < double.PositiveInfinity)
                    target.setPlaneDeltaT(new ome.units.quantity.Time(java.lang.Double.valueOf(elapsed.Value), ome.units.UNITS.SECOND), targetSeries, outputPlane);
                if (exposure is > 0 and < double.PositiveInfinity)
                    target.setPlaneExposureTime(new ome.units.quantity.Time(java.lang.Double.valueOf(exposure.Value), ome.units.UNITS.SECOND), targetSeries, outputPlane);
                if (x.HasValue) target.setPlanePositionX(MicronLength(x), targetSeries, outputPlane);
                if (y.HasValue) target.setPlanePositionY(MicronLength(y), targetSeries, outputPlane);
                if (stageZForPlane.HasValue) target.setPlanePositionZ(MicronLength(stageZForPlane), targetSeries, outputPlane);
                outputPlane++;
            }
        }

        private bool UsesTiffReaderForCameraExport =>
            !useInMemoryBuffersAsSource && !IsZarrSource &&
            (isPyramidal || Buffers.Count != (long)SizeZ * SizeC * SizeT);

        private bool WritesTiledOmeTiff(Resolution[] resolutions) =>
            zarrTiffSource != null || (UsesTiffReaderForCameraExport &&
                resolutions.Any(level => (long)level.SizeX * level.SizeY > OmeTiffTileSize * OmeTiffTileSize));

        private static bool RequiresBigTiffForTiledExport(BioImage[] images, Resolution[][] exportResolutions)
        {
            // Bio-Formats estimates the base raster. Include the native overviews and padding of edge tiles.
            double bytes = 0;
            bool tiledExport = false;
            for (int series = 0; series < images.Length; series++)
            {
                var image = images[series];
                var resolutions = exportResolutions[series];
                if (resolutions.Length == 0)
                {
                    bytes += image.Buffers.Sum(buffer => (double)buffer.Bytes.LongLength);
                    continue;
                }

                bool tiledSeries = image.WritesTiledOmeTiff(resolutions);
                tiledExport |= tiledSeries;
                double planes = (double)image.SizeZ * image.SizeC * image.SizeT;
                foreach (var level in resolutions)
                {
                    if (!tiledSeries)
                    {
                        bytes += planes * level.SizeX * level.SizeY * GetBytesPerPixel(level.PixelFormat);
                        continue;
                    }

                    double tiles = Math.Ceiling(level.SizeX / (double)OmeTiffTileSize) *
                        Math.Ceiling(level.SizeY / (double)OmeTiffTileSize);
                    double tileBytes = OmeTiffTileSize * OmeTiffTileSize * GetBytesPerPixel(level.PixelFormat);
                    bytes += planes * (tiles * (tileBytes + 8) + 4096);
                }
            }

            return tiledExport && bytes >= 1L << 32;
        }

        private Resolution[] GetCameraExportResolutions()
        {
            if (zarrTiffSource != null)
                return Resolutions.ToArray();
            if (mosaicFieldSource == null && TimeLapseRecovery?.Recovered != SizeT && CaptureSettings == default &&
                ZarrCameraPixelSizes == null && CameraPyramidCalibration == null)
                return [];
            if (zarrCameraExportPyramid is { } pyramid)
                return [Resolutions[0], .. pyramid.Levels];
            int count = useInMemoryBuffersAsSource ? 1 : Math.Clamp(PyramidNativeLevelCount, 1, Resolutions.Count);
            return Resolutions.Take(count).ToArray();
        }

        private static IEnumerable<(int X, int Y, int Width, int Height)> GetTiffTileRegions(
            Resolution resolution, int tileWidth, int tileHeight)
        {
            for (int tileY = 0; tileY <= (resolution.SizeY - 1) / tileHeight; tileY++)
            for (int tileX = 0; tileX <= (resolution.SizeX - 1) / tileWidth; tileX++)
            {
                int x = tileX * tileWidth;
                int y = tileY * tileHeight;
                yield return (x, y, Math.Min(tileWidth, resolution.SizeX - x), Math.Min(tileHeight, resolution.SizeY - y));
            }
        }

        private void WriteTiffSourcePixels(IFormatWriter writer, Resolution[] resolutions,
            Action<long> reportWrittenPixels, CancellationToken cancellationToken)
        {
            bool tiled = WritesTiledOmeTiff(resolutions);
            var format = resolutions[0].PixelFormat;
            bool rgb = format is PixelFormat.Format24bppRgb or PixelFormat.Format48bppRgb;
            int bytesPerPixel = GetBytesPerPixel(format);
            int sampleBytes = rgb ? bytesPerPixel / 3 : bytesPerPixel;
            var reader = new ImageReader();
            try
            {
                string sourcePath = SourceFile.Replace('\\', '/');
                ConfigureBioFormatsResolutions(reader, sourcePath);
                reader.setId(sourcePath);
                reader.setSeries(series);
                writer.setInterleaved(rgb);

                int tileWidth = 0;
                int tileHeight = 0;
                if (tiled)
                {
                    tileWidth = writer.setTileSizeX(OmeTiffTileSize);
                    tileHeight = writer.setTileSizeY(OmeTiffTileSize);
                    if (tileWidth <= 0 || tileHeight <= 0)
                        throw new InvalidDataException("The OME-TIFF writer did not accept a tiled layout.");
                }

                for (int level = 0; level < resolutions.Length; level++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    reader.setResolution(level);
                    writer.setResolution(level);
                    var resolution = resolutions[level];
                    if (reader.getSizeX() != resolution.SizeX || reader.getSizeY() != resolution.SizeY ||
                        reader.getSizeZ() != SizeZ || reader.getSizeT() != SizeT || reader.getEffectiveSizeC() != SizeC)
                        throw new InvalidDataException($"TIFF level {level} dimensions changed after export preparation.");
                    bool sourceIsPlanar = rgb && !reader.isInterleaved();
                    bool swapByteOrder = sampleBytes == 2 && reader.isLittleEndian() != BitConverter.IsLittleEndian;

                    int outputPlane = 0;
                    for (int t = 0; t < SizeT; t++)
                    for (int z = 0; z < SizeZ; z++)
                    for (int c = 0; c < SizeC; c++)
                    {
                        int sourcePlane = reader.getIndex(z, c, t);
                        foreach (var (x, y, width, height) in GetTiffTileRegions(resolution,
                            tiled ? tileWidth : resolution.SizeX, tiled ? tileHeight : resolution.SizeY))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            byte[] bytes = reader.openBytes(sourcePlane, x, y, width, height);
                            int expectedBytes = checked(width * height * bytesPerPixel);
                            if (bytes.Length != expectedBytes)
                                throw new InvalidDataException($"TIFF level {level} plane {outputPlane + 1} region ({x}, {y}) is incomplete.");

                            if (sourceIsPlanar)
                                bytes = Bitmap.ConvertToInterleaved(bytes, format, width, height);
                            if (swapByteOrder)
                                SwapBytePairsInPlace(bytes);

                            cancellationToken.ThrowIfCancellationRequested();
                            writer.saveBytes(outputPlane, bytes, x, y, width, height);
                            reportWrittenPixels(expectedBytes);
                        }

                        outputPlane++;
                    }
                }
            }
            finally
            {
                reader.close();
                if (tiled)
                {
                    writer.setTileSizeX(0);
                    writer.setTileSizeY(0);
                }
            }
        }

        private async Task WriteZarrTiffPixelsAsync(IFormatWriter writer, Resolution[] resolutions, string source,
            Action<long> reportWrittenPixels, CancellationToken cancellationToken)
        {
            await using var reader = await OmeZarrReader.OpenAsync(source, cancellationToken).ConfigureAwait(false);
            var multiscale = await reader.AsMultiscaleImageAsync(cancellationToken).ConfigureAwait(false);
            var sources = (await multiscale.OpenAllResolutionLevelsAsync(ct: cancellationToken).ConfigureAwait(false)).ToArray();
            if (sources.Length != resolutions.Length)
                throw new InvalidDataException("The Zarr pyramid changed after export preparation.");

            var format = resolutions[0].PixelFormat;
            bool rgb = format is PixelFormat.Format24bppRgb or PixelFormat.Format48bppRgb;
            int bytesPerPixel = GetBytesPerPixel(format);
            int sampleBytes = rgb ? bytesPerPixel / 3 : bytesPerPixel;
            writer.setInterleaved(rgb);
            int tileWidth = writer.setTileSizeX(OmeTiffTileSize);
            int tileHeight = writer.setTileSizeY(OmeTiffTileSize);
            try
            {
                if (tileWidth <= 0 || tileHeight <= 0)
                    throw new InvalidDataException("The OME-TIFF writer did not accept a tiled layout.");

                for (int level = 0; level < resolutions.Length; level++)
                {
                    writer.setResolution(level);
                    var node = sources[level];
                    var resolution = resolutions[level];
                    if (!ZarrConversion.SupportsTiledExport(node) || GetAxisSize(node, "x") != resolution.SizeX || GetAxisSize(node, "y") != resolution.SizeY ||
                        GetAxisSize(node, "z", 1) != SizeZ || GetAxisSize(node, "t", 1) != SizeT ||
                        GetAxisSize(node, "c", 1) != checked(SizeC * (rgb ? 3 : 1)) ||
                        !string.Equals(node.DataType, sampleBytes == 1 ? "uint8" : "uint16", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Zarr level {level} dimensions or pixel type changed after export preparation.");

                    int plane = 0;
                    for (int t = 0; t < SizeT; t++)
                    for (int z = 0; z < SizeZ; z++)
                    for (int c = 0; c < SizeC; c++)
                    {
                        var coordinate = new ZCT(z, c, t);
                        foreach (var (x, y, width, height) in GetTiffTileRegions(resolution, tileWidth, tileHeight))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var bytes = rgb
                                ? await ReadZarrRgbTileAsync(node, x, y, width, height, coordinate, sampleBytes,
                                    requireComplete: true, cancellationToken).ConfigureAwait(false)
                                : (await node.ReadTileAsync(x, y, width, height, t: t, c: c, z: z,
                                    ct: cancellationToken).ConfigureAwait(false))?.Data;
                            int expectedBytes = checked(width * height * bytesPerPixel);
                            if (bytes?.Length != expectedBytes)
                                throw new InvalidDataException($"Zarr level {level} plane {plane + 1} tile ({x}, {y}) is incomplete.");

                            if (rgb)
                                for (int pixel = 0; pixel < bytes.Length; pixel += bytesPerPixel)
                                    for (int sample = 0; sample < sampleBytes; sample++)
                                        (bytes[pixel + sample], bytes[pixel + 2 * sampleBytes + sample]) =
                                            (bytes[pixel + 2 * sampleBytes + sample], bytes[pixel + sample]);
                            if (sampleBytes == 2 && !BitConverter.IsLittleEndian)
                                SwapBytePairsInPlace(bytes);

                            cancellationToken.ThrowIfCancellationRequested();
                            writer.saveBytes(plane, bytes, x, y, width, height);
                            reportWrittenPixels(expectedBytes);
                        }

                        plane++;
                    }
                }
            }
            finally
            {
                writer.setTileSizeX(0);
                writer.setTileSizeY(0);
            }
        }

        private async Task WriteCameraPixelsAsync(IFormatWriter writer, Resolution[] resolutions,
            Action<long> reportWrittenPixels, CancellationToken cancellationToken)
        {
            if (zarrTiffSource is { } zarrSource)
            {
                await WriteZarrTiffPixelsAsync(writer, resolutions, zarrSource, reportWrittenPixels, cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            if (UsesTiffReaderForCameraExport)
            {
                WriteTiffSourcePixels(writer, resolutions, reportWrittenPixels, cancellationToken);
                return;
            }

            var format = resolutions[0].PixelFormat;
            int bytesPerPixel = GetBytesPerPixel(format);
            bool rgb = format is PixelFormat.Format24bppRgb or PixelFormat.Format48bppRgb;
            int sampleBytes = rgb ? bytesPerPixel / 3 : bytesPerPixel;
            bool nativeZarr = IsZarrSource;
            var pyramid = zarrCameraExportPyramid;
            await using var zarr = pyramid is { } source ? await OmeZarrReader.OpenAsync(source.Source, cancellationToken).ConfigureAwait(false) : null;
            var multiscale = zarr == null ? null : await zarr.AsMultiscaleImageAsync(cancellationToken).ConfigureAwait(false);
            writer.setInterleaved(rgb);
            for (int level = 0; level < resolutions.Length; level++)
            {
                writer.setResolution(level);
                var resolution = resolutions[level];
                int width = resolution.SizeX;
                int height = resolution.SizeY;
                int expectedBytes = checked(width * height * bytesPerPixel);
                var reduced = level > 0 && pyramid is { } stored
                    ? await multiscale!.OpenResolutionLevelAsync(stored.MultiscaleIndex, stored.FirstReducedLevel + level - 1, cancellationToken)
                        .ConfigureAwait(false)
                    : null;

                int outputPlane = 0;
                for (int t = 0; t < SizeT; t++)
                for (int z = 0; z < SizeZ; z++)
                for (int c = 0; c < SizeC; c++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var coordinate = new ZCT(z, c, t);
                    int frame = GetFrameIndex(z, c, t);
                    byte[] bytes;
                    bool littleEndian = true;
                    if (reduced != null)
                    {
                        bytes = rgb
                            ? await ReadZarrRgbTileAsync(reduced, 0, 0, width, height, coordinate, sampleBytes,
                                cancellationToken: cancellationToken).ConfigureAwait(false)
                            : (await reduced.ReadTileAsync(0, 0, width, height, z: z, c: c, t: t,
                                ct: cancellationToken).ConfigureAwait(false)).Data;
                    }
                    else if (nativeZarr)
                    {
                        bytes = await GetTileBytesRaw(frame, level, 0, 0, width, height, coordinate, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        var buffer = Buffers[frame];
                        bytes = (byte[])buffer.Bytes.Clone();
                        littleEndian = buffer.LittleEndian;
                    }

                    if (bytes.Length != expectedBytes)
                        throw new InvalidDataException($"Camera plane {outputPlane + 1} at level {level} has {bytes.Length} bytes, expected {expectedBytes}.");
                    // Flat 16-bit TIFF buffers already store samples in RGB order.
                    if (rgb && (nativeZarr || useInMemoryBuffersAsSource || sampleBytes == 1))
                        for (int index = 0; index < bytes.Length; index += bytesPerPixel)
                            for (int sample = 0; sample < sampleBytes; sample++)
                                (bytes[index + sample], bytes[index + 2 * sampleBytes + sample]) =
                                    (bytes[index + 2 * sampleBytes + sample], bytes[index + sample]);
                    if (sampleBytes == 2 && littleEndian != BitConverter.IsLittleEndian)
                        SwapBytePairsInPlace(bytes);

                    cancellationToken.ThrowIfCancellationRequested();
                    writer.saveBytes(outputPlane++, bytes);
                    reportWrittenPixels(expectedBytes);
                }
            }
        }

        public static Random rng = new Random();
        public static void SaveZarr(BioImage b, string outputFile)
        {
            Zarr.SaveZarr(b, outputFile);
            Zarr.SaveROIs(b, outputFile);
            Recorder.Record($"BioImage.SaveZarr({b}, \"{outputFile}\");");
        }

        /// <summary>
        /// Saves already-processed pyramid levels as an OME-Zarr multiscale
        /// dataset.
        /// </summary>
        public static async Task SaveOMEZarr(BioImage[] bms, string outputDir)
        {
            await Zarr.SavePyramidalZarr(bms, outputDir).ConfigureAwait(false);
            Recorder.Record($"BioImage.SaveOMEZarr(new BioImage[] {{ {string.Join(", ", bms.Select(bm => bm.ToString()))} }}, \"{outputDir}\");");
        }

        /// <summary>
        /// The function "GetBands" returns the number of color bands for a given pixel format in the
        /// AForge library.
        /// </summary>
        /// <param name="PixelFormat">The PixelFormat parameter is an enumeration that represents the
        /// format of a pixel in an image. It specifies the number of bits per pixel and the color space
        /// used by the pixel. The PixelFormat enumeration is defined in the AForge.Imaging
        /// namespace.</param>
        /// <returns>
        /// The method is returning the number of color bands for a given pixel format.
        /// </returns>
        public static int GetBands(PixelFormat format)
        {
            switch (format)
            {
                case AForge.PixelFormat.Format8bppIndexed: return 1;
                case AForge.PixelFormat.Format16bppGrayScale: return 1;
                case AForge.PixelFormat.Format24bppRgb: return 3;
                case AForge.PixelFormat.Format32bppArgb:
                case AForge.PixelFormat.Format32bppPArgb:
                case AForge.PixelFormat.Format32bppRgb:
                    return 4;
                case AForge.PixelFormat.Format48bppRgb:
                    return 3;
                default:
                    throw new NotSupportedException($"Unsupported pixel format: {format}");
            }
        }
        /// <summary>
        /// The function `SaveOMEPyramidal` saves a collection of BioImages as a pyramidal OME-TIFF
        /// file.
        /// </summary>
        /// <param name="bms">An array of BioImage objects representing the images to be saved.</param>
        /// <param name="file">The `file` parameter is a string that represents the file path where the
        /// OME Pyramidal TIFF file will be saved.</param>
        /// <param name="compression">The `compression` parameter is of type
        /// `Enums.ForeignTiffCompression` and it specifies the compression method to be used when
        /// saving the TIFF file.</param>
        public static void SaveOMEPyramidal(BioImage[] bms, string file, Enums.ForeignTiffCompression compression, int compressionLevel)
        {
            if (File.Exists(file))
                File.Delete(file);
            Status = "Saving OME Pyramidal";
            //We need to go through the images and find the ones belonging to each resolution.
            //As well we need to determine the dimensions of the tiles.
            Dictionary<double, List<BioImage>> bis = new Dictionary<double, List<BioImage>>();
            Dictionary<double, Point3D> min = new Dictionary<double, Point3D>();
            Dictionary<double, Point3D> max = new Dictionary<double, Point3D>();
            for (int i = 0; i < bms.Length; i++)
            {
                Resolution res = bms[i].Resolutions[bms[i].Level];
                if (bis.ContainsKey(res.PhysicalSizeX))
                {
                    bis[res.PhysicalSizeX].Add(bms[i]);
                    if (bms[i].StageSizeX < min[res.PhysicalSizeX].X || bms[i].StageSizeY < min[res.PhysicalSizeX].Y)
                    {
                        min[res.PhysicalSizeX] = bms[i].Volume.Location;
                    }
                    if (bms[i].StageSizeX > max[res.PhysicalSizeX].X || bms[i].StageSizeY > max[res.PhysicalSizeX].Y)
                    {
                        max[res.PhysicalSizeX] = bms[i].Volume.Location;
                    }
                }
                else
                {
                    bis.Add(res.PhysicalSizeX, new List<BioImage>());
                    min.Add(res.PhysicalSizeX, new Point3D(double.MaxValue, double.MaxValue, double.MaxValue));
                    max.Add(res.PhysicalSizeX, new Point3D(double.MinValue, double.MinValue, double.MinValue));
                    if (bms[i].StageSizeX < min[res.PhysicalSizeX].X || bms[i].StageSizeY < min[res.PhysicalSizeX].Y)
                    {
                        min[res.PhysicalSizeX] = bms[i].Volume.Location;
                    }
                    if (bms[i].StageSizeX > max[res.PhysicalSizeX].X || bms[i].StageSizeY > max[res.PhysicalSizeX].Y)
                    {
                        max[res.PhysicalSizeX] = bms[i].Volume.Location;
                    }
                    bis[res.PhysicalSizeX].Add(bms[i]);
                }
            }
            int s = 0;
            //We determine the sizes of each resolution.
            Dictionary<double, AForge.Size> ss = new Dictionary<double, AForge.Size>();
            int minx = int.MaxValue;
            int miny = int.MaxValue;
            double last = 0;
            foreach (double px in bis.Keys)
            {
                int xs = (1 + (int)Math.Ceiling((max[px].X - min[px].X) / bis[px][0].Resolutions[0].VolumeWidth)) * bis[px][0].SizeX;
                int ys = (1 + (int)Math.Ceiling((max[px].Y - min[px].Y) / bis[px][0].Resolutions[0].VolumeHeight)) * bis[px][0].SizeY;
                if (minx > xs)
                    minx = xs;
                if (miny > ys)
                    miny = ys;
                ss.Add(px, new AForge.Size(xs, ys));
                last = px;
            }
            s = 0;
            string met = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>" +
                "<OME xmlns=\"http://www.openmicroscopy.org/Schemas/OME/2016-06\" " +
                "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" " +
                "xsi:schemaLocation=\"http://www.openmicroscopy.org/Schemas/OME/2016-06 http://www.openmicroscopy.org/Schemas/OME/2016-06/ome.xsd\">";
            NetVips.Image img = null;
            int ib = 0;

            foreach (double px in bis.Keys)
            {
                int c = bis[px][s].SizeC;
                if (bis[px][s].Buffers[0].isRGB)
                    c = 3;
                string endian = (bis[px][s].Buffers[0].LittleEndian).ToString().ToLower();
                met +=
                "<Image ID=\"Image:\"" + ib + "\">" +
                "<Pixels BigEndian=\"" + endian + "\" DimensionOrder= \"XYCZT\" ID= \"Pixels:0\" Interleaved=\"true\" " +
                "PhysicalSizeX=\"" + bis[px][s].PhysicalSizeX + "\" PhysicalSizeXUnit=\"µm\" PhysicalSizeY=\"" + bis[px][s].PhysicalSizeY + "\" PhysicalSizeYUnit=\"µm\" SignificantBits=\"" + bis[px][s].bitsPerPixel + "\" " +
                "SizeC = \"" + c + "\" SizeT = \"" + bis[px][s].SizeT + "\" SizeX =\"" + ss[px].Width +
                "\" SizeY= \"" + ss[px].Height + "\" SizeZ=\"" + bis[px][s].SizeZ;
                if (bis[px][s].bitsPerPixel > 8) met += "\" Type= \"uint16\">";
                else met += "\" Type= \"uint8\">";
                int i = 0;
                foreach (Channel ch in bis[px][s].Channels)
                {
                    met += "<Channel ID=\"Channel:" + ib + ":" + i + "\" SamplesPerPixel=\"1\"></Channel>";
                    i++;
                }
                met += "</Pixels></Image>";
                ib++;
            }
            met += "</OME>";
            foreach (double px in bis.Keys)
            {
                PixelFormat pf = bis[px][0].Buffers[0].PixelFormat;
                int bands = GetBands(pf);
                long firstBytes = bis[px][0].Buffers[0].Length;
                long expected8 = (long)bis[px][0].Buffers[0].Width * bis[px][0].Buffers[0].Height * bands;
                long expected16 = expected8 * 2;
                bool levelIs16Bit = firstBytes >= expected16;
                NetVips.Image canvas = NetVips.Image.Black(ss[px].Width, ss[px].Height, bands: bands);
                img = levelIs16Bit ? canvas.Cast(Enums.BandFormat.Ushort) : canvas;
                int i = 0;
                foreach (BioImage b in bis[px])
                {
                    Progress = ((float)i / (float)bis[px].Count) * 100;
                    AForge.Size si = ss[px];
                    double xs = (-(min[px].X - bis[px][i].Volume.Location.X) / bis[px][i].Resolutions[0].VolumeWidth) * bis[px][i].SizeX;
                    double ys = (-(min[px].Y - bis[px][i].Volume.Location.Y) / bis[px][i].Resolutions[0].VolumeHeight) * bis[px][i].SizeY;
                    NetVips.Image tile;
                    long tileBytes = bis[px][i].Buffers[0].Length;
                    long tileExpected8 = (long)bis[px][i].Buffers[0].Width * bis[px][i].Buffers[0].Height * bands;
                    long tileExpected16 = tileExpected8 * 2;
                    bool tileIs16Bit = tileBytes >= tileExpected16;
                    tile = NetVips.Image.NewFromMemory(
                        bis[px][i].Buffers[0].Data,
                        (ulong)tileBytes,
                        bis[px][i].Buffers[0].Width,
                        bis[px][i].Buffers[0].Height,
                        bands,
                        tileIs16Bit ? Enums.BandFormat.Ushort : Enums.BandFormat.Uchar);
                    img = img.Insert(tile, (int)xs, (int)ys);
                    i++;
                };
                using var mutated = img.Mutate(mutable =>
                {
                    // Set the ImageDescription tag
                    mutable.Set(GValue.GStrType, "image-description", met);
                    mutable.Set(GValue.GIntType, "page-height", ss[last].Height);
                });
                if (levelIs16Bit)
                    mutated.Tiffsave(file, compression, 1, Enums.ForeignTiffPredictor.None, true, ss[px].Width, ss[px].Height, true, false, 16,
                    Enums.ForeignTiffResunit.Cm, 1000 * bis[px][0].PhysicalSizeX, 1000 * bis[px][0].PhysicalSizeY, true, null, Enums.RegionShrink.Nearest,
                    compressionLevel, true, Enums.ForeignDzDepth.One, true, false, null, null, ss[px].Height);
                else
                    mutated.Tiffsave(file, compression, 1, Enums.ForeignTiffPredictor.None, true, ss[px].Width, ss[px].Height, true, false, 8,
                    Enums.ForeignTiffResunit.Cm, 1000 * bis[px][0].PhysicalSizeX, 1000 * bis[px][0].PhysicalSizeY, true, null, Enums.RegionShrink.Nearest,
                    compressionLevel, true, Enums.ForeignDzDepth.One, true, false, null, null, ss[px].Height);
                s++;
            }

            Recorder.Record($"BioImage.SaveOMEPyramidal(new BioImage[] {{ {string.Join(", ", bms.Select(bm => bm.ToString()))} }}, \"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", Enums.ForeignTiffCompression.{compression}, {compressionLevel});");
        }

        /// The function "OpenOME" opens a bioimage file in the OME format and returns the first image
        /// in the series.
        /// 
        /// @param file The "file" parameter is a string that represents the file path or name of the
        /// OME file that you want to open.
        /// @param tab The "tab" parameter is a boolean value that determines whether the image is opened in a new tab.
        /// 
        /// @return The method is returning a BioImage object.
        public static BioImage OpenOME(string file, bool tab)
        {
            return OpenOMESeries(file, tab, true)[0];
        }
        /// > OpenOME(string file, int serie)
        /// 
        /// The first parameter is a string, the second is an integer
        /// 
        /// @param file the path to the file
        /// @param serie the image series to open
        /// 
        /// @return A BioImage object.
        public static BioImage OpenOME(string file, int serie)
        {
            return OpenOME(file, serie, true, false, false, 0, 0, 0, 0);
        }
        /// <summary>
        /// Converts a numpy array to BioImage.
        /// </summary>
        /// <param name="file"></param>
        /// <returns></returns>
        public static BioImage FromNumpy(string file)
        {
            BioImage bm = new BioImage(file);
            var (shape, dataType, data) = NumPy.ReadNpyFile(file);

            // Handle different shapes and cast the data into appropriate multi-dimensional arrays
            if (shape.Length == 5)
            {
                if (dataType == NumPy.NpyDataType.Float32)
                {
                    float[,,,,] fs = NumPy.ConvertToMultidimensional<float, float[,,,,]>(data, shape);
                    for (int z = 0; z < shape[2]; z++)
                    {
                        for (int c = 0; c < shape[1]; c++)
                        {
                            for (int t = 0; t < shape[0]; t++)
                            {
                                Bitmap b = new Bitmap(shape[3], shape[4], PixelFormat.Float);
                                for (int y = 0; y < shape[4]; y++)
                                {
                                    for (int x = 0; x < shape[3]; x++)
                                    {
                                        b.SetValue(x, y, fs[t, c, z, x, y]);
                                    }
                                }
                                bm.Buffers.Add(b);
                            }
                        }
                    }
                }
                else if (dataType == NumPy.NpyDataType.UInt8)
                {
                    uint[,,,,] fs = NumPy.ConvertToMultidimensional<uint, uint[,,,,]>(data, shape);
                    for (int z = 0; z < shape[2]; z++)
                    {
                        for (int c = 0; c < shape[1]; c++)
                        {
                            for (int t = 0; t < shape[0]; t++)
                            {
                                Bitmap b = new Bitmap(shape[3], shape[4], PixelFormat.Format8bppIndexed);
                                for (int y = 0; y < shape[4]; y++)
                                {
                                    for (int x = 0; x < shape[3]; x++)
                                    {
                                        b.SetValue(x, y, fs[t, c, z, x, y]);
                                    }
                                }
                                bm.Buffers.Add(b);
                            }
                        }
                    }
                }
                bm.sizeZ = shape[2];
                bm.sizeC = shape[1];
                bm.sizeT = shape[0];
            }
            else if (shape.Length == 4)
            {
                if (dataType == NumPy.NpyDataType.Float32)
                {
                    float[,,,] fs = NumPy.ConvertToMultidimensional<float, float[,,,]>(data, shape);
                    for (int z = 0; z < shape[1]; z++)
                    {
                        for (int c = 0; c < shape[0]; c++)
                        {
                            Bitmap b = new Bitmap(shape[2], shape[3], PixelFormat.Float);
                            for (int y = 0; y < shape[3]; y++)
                            {
                                for (int x = 0; x < shape[2]; x++)
                                {
                                    b.SetValue(x, y, fs[c, z, x, y]);
                                }
                            }
                            bm.Buffers.Add(b);
                        }
                    }
                }
                else if (dataType == NumPy.NpyDataType.UInt8)
                {
                    uint[,,,] fs = NumPy.ConvertToMultidimensional<uint, uint[,,,]>(data, shape);
                    for (int z = 0; z < shape[1]; z++)
                    {
                        for (int c = 0; c < shape[0]; c++)
                        {
                            Bitmap b = new Bitmap(shape[2], shape[3], PixelFormat.Format8bppIndexed);
                            for (int y = 0; y < shape[3]; y++)
                            {
                                for (int x = 0; x < shape[2]; x++)
                                {
                                    b.SetValue(x, y, fs[c, z, x, y]);
                                }
                            }
                            bm.Buffers.Add(b);
                        }
                    }
                }
                bm.sizeZ = shape[1];
                bm.sizeC = shape[0];
            }
            else if (shape.Length == 3)
            {
                if (dataType == NumPy.NpyDataType.Float32)
                {
                    float[,,] fs = NumPy.ConvertToMultidimensional<float, float[,,]>(data, shape);
                    for (int z = 0; z < shape[0]; z++)
                    {
                        Bitmap b = new Bitmap(shape[1], shape[2], PixelFormat.Float);
                        for (int y = 0; y < shape[1]; y++)
                        {
                            for (int x = 0; x < shape[2]; x++)
                            {
                                b.SetValue(x, y, fs[z, x, y]);
                            }
                        }
                        bm.Buffers.Add(b);
                    }
                }
                else if (dataType == NumPy.NpyDataType.UInt8)
                {
                    uint[,,] fs = NumPy.ConvertToMultidimensional<uint, uint[,,]>(data, shape);
                    for (int z = 0; z < shape[0]; z++)
                    {
                        Bitmap b = new Bitmap(shape[1], shape[2], PixelFormat.Format8bppIndexed);
                        for (int y = 0; y < shape[1]; y++)
                        {
                            for (int x = 0; x < shape[2]; x++)
                            {
                                b.SetValue(x, y, fs[z, x, y]);
                            }
                        }
                        bm.Buffers.Add(b);
                    }
                }
                bm.sizeZ = shape[0];
                bm.sizeC = 1;
            }
            else if (shape.Length == 2)
            {
                if (dataType == NumPy.NpyDataType.Float32)
                {
                    float[,] fs = NumPy.ConvertToMultidimensional<float, float[,]>(data, shape);
                    Bitmap b = new Bitmap(shape[0], shape[1], PixelFormat.Float);
                    for (int y = 0; y < shape[1]; y++)
                    {
                        for (int x = 0; x < shape[0]; x++)
                        {
                            b.SetValue(x, y, fs[x, y]);
                        }
                    }
                    bm.Buffers.Add(b);
                }
                else if (dataType == NumPy.NpyDataType.UInt8)
                {
                    uint[,] fs = NumPy.ConvertToMultidimensional<uint, uint[,]>(data, shape);
                    Bitmap b = new Bitmap(shape[0], shape[1], PixelFormat.Format8bppIndexed);
                    for (int y = 0; y < shape[1]; y++)
                    {
                        for (int x = 0; x < shape[0]; x++)
                        {
                            b.SetValue(x, y, fs[x, y]);
                        }
                    }
                    bm.Buffers.Add(b);
                }
                bm.sizeC = 1;
                bm.sizeZ = 1;
            }
            else
            {
                throw new InvalidOperationException("Unsupported array shape.");
            }

            for (int i = 0; i < bm.SizeC; i++)
            {
                if (bm.Buffers[0].PixelFormat == PixelFormat.Float || bm.Buffers[0].PixelFormat == PixelFormat.UInt || bm.Buffers[0].PixelFormat == PixelFormat.Int)
                    bm.Channels.Add(new Channel(i, 32, 1));
                else
                if (bm.Buffers[0].PixelFormat == PixelFormat.Format8bppIndexed)
                    bm.Channels.Add(new Channel(i, 8, 1));
            }
            bm.sizeT = 1;
            bm.Coords = new int[bm.SizeZ, bm.SizeC, bm.SizeT];
            bm.UpdateCoords();
            if (dataType == NumPy.NpyDataType.Float32)
                bm.Resolutions.Add(new Resolution(bm.SizeX, bm.SizeY, PixelFormat.Float, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 0, 0, 0));
            else
            if (dataType == NumPy.NpyDataType.UInt32)
                bm.Resolutions.Add(new Resolution(bm.SizeX, bm.SizeY, PixelFormat.UInt, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 0, 0, 0));
            else
            if (dataType == NumPy.NpyDataType.Int32)
                bm.Resolutions.Add(new Resolution(bm.SizeX, bm.SizeY, PixelFormat.Int, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 0, 0, 0));
            else
            if (dataType == NumPy.NpyDataType.UInt8)
                bm.Resolutions.Add(new Resolution(bm.SizeX, bm.SizeY, PixelFormat.Format8bppIndexed, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 96 * (1 / 2.54) / 1000, 0, 0, 0));
            foreach (var item in bm.Buffers)
            {
                item.Stats = Statistics.FromBytes(item);
            }
            
            bm.Volume = new VolumeD(new Point3D(bm.StageSizeX, bm.StageSizeY, bm.StageSizeZ), new Point3D(bm.PhysicalSizeX * bm.SizeX, bm.PhysicalSizeY * bm.SizeY, bm.PhysicalSizeZ * bm.SizeZ));
            AutoThreshold(bm, false);
            if (bm.bitsPerPixel > 8)
                bm.StackThreshold(true);
            else
                bm.StackThreshold(false);
            bm.StackOrder = Order.ZCT;
            bm.ID = Path.GetFileName(file);
            bm.Filename = bm.ID;
            bm.file = file;
            Images.AddImage(bm);
            Recorder.Record($"BioImage.OpenXML(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\");");
            return bm;
        }
        /// It takes a list of files, and creates a new BioImage object with the first file in the list.
        /// Then it loops through the rest of the files, adding the buffers from each file to the new
        /// BioImage object. Finally, it updates the coordinates of the new BioImage object, and adds it
        /// to the Images list
        /// 
        /// @param files an array of file paths
        /// @param sizeZ number of slices in the stack
        /// @param sizeC number of channels
        /// @param sizeT number of time points
        /// 
        /// @return A BioImage object.
        public static BioImage FilesToStack(string[] files, int sizeZ, int sizeC, int sizeT)
        {
            BioImage b = new BioImage(files[0]);
            for (int i = 0; i < files.Length; i++)
            {
                BioImage bb = OpenFile(files[i], false).Result;
                b.Buffers.AddRange(bb.Buffers);
            }
            b.UpdateCoords(sizeZ, sizeC, sizeT);
            Images.AddImage(b);
            Recorder.Record($"BioImage.FilesToStack(new string[] {{ {string.Join(", ", files.Select(file => $"\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\""))} }}, {sizeZ}, {sizeC}, {sizeT});");
            return b;
        }
        /// It takes a folder of images and creates a stack from them
        /// 
        /// @param path the path to the folder containing the images
        /// 
        /// @return A BioImage object.
        public static BioImage FolderToStack(string path, bool tab)
        {
            string[] files = Directory.GetFiles(path);
            BioImage b = new BioImage(files[0]);
            int z = 0;
            int c = 0;
            int t = 0;
            BioImage bb = null;
            for (int i = 0; i < files.Length; i++)
            {
                string[] st = files[i].Split('_');
                if (st.Length > 3)
                {
                    z = int.Parse(st[1].Replace("Z", ""));
                    c = int.Parse(st[2].Replace("C", ""));
                    t = int.Parse(st[3].Replace("T", ""));
                }
                bb = OpenFile(files[i], tab).Result;
                b.Buffers.AddRange(bb.Buffers);
            }
            if (z == 0)
            {
                /*TO DO
                ImagesToStack im = new ImagesToStack();
                if (im.ShowDialog() != DialogResult.OK)
                    return null;
                b.UpdateCoords(im.SizeZ, im.SizeC, im.SizeT);
                */
            }
            else
                b.UpdateCoords(z + 1, c + 1, t + 1);
            Images.AddImage(b);
            Recorder.Record($"BioImage.FolderToStack(\"{path.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {tab.ToString().ToLowerInvariant()});");
            return b;
        }
        static bool vips = true;
        /// The function "OpenVips" takes a BioImage object and an integer representing the number of
        /// pages, and adds each page of the image file to the BioImage's vipPages list using the
        /// NetVips library.
        /// 
        /// @param BioImage The BioImage parameter is an object that represents a bio image. It likely
        /// contains information about the image file, such as the file path and other metadata.
        /// @param pagecount The parameter "pagecount" represents the number of pages in the TIFF file
        /// that needs to be loaded into the "vipPages" list of the "BioImage" object.
        public static void OpenVips(BioImage b)
        {
            try
            {
                List<NetVips.Image> ims = new List<NetVips.Image>();
                for (int i = 0; i < b.seriesCount; i++)
                {
                    b.vipPages.Add(NetVips.Image.Tiffload(b.file, i));
                }
                b.vipPages = SortImagesBySizeDescending(b.vipPages.ToArray()).ToList();
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }

        }
        private static NetVips.Image[] SortImagesBySizeDescending(NetVips.Image[] images)
        {
            if (images == null || images.Length == 0)
            {
                throw new ArgumentException("The input array of images cannot be null or empty.");
            }
            // Sort images by area (width * height) in descending order
            return images
                .OrderByDescending(img => img.Width * img.Height)
                .ToArray();
        }

        /// The function ExtractRegionFromTiledTiff takes a BioImage object, coordinates, width, height,
        /// and resolution as input, and returns a Bitmap object representing the extracted region from
        /// the tiled TIFF image.
        /// 
        /// @param BioImage The BioImage object represents an image file that contains multiple pages or
        /// resolutions. It contains information about the image file, such as the file path, the number
        /// of pages, and the format of each page.
        /// @param x The x-coordinate of the top-left corner of the region to extract from the tiled
        /// TIFF image.
        /// @param y The parameter "y" represents the starting y-coordinate of the region to be
        /// extracted from the tiled TIFF image.
        /// @param width The width parameter represents the width of the region to be extracted from the
        /// tiled TIFF image.
        /// @param height The height parameter represents the height of the region to be extracted from
        /// the tiled TIFF image.
        /// @param res The parameter "res" represents the resolution level of the tiled TIFF image. It
        /// is used to specify the level of detail or zoom level at which the image is being extracted.
        /// 
        /// @return The method is returning a Bitmap object.
        public static Bitmap ExtractRegionFromTiledTiff(BioImage b, int x, int y, int width, int height, int level)
        {
            try
            {
                // Validate inputs
                if (b == null) throw new ArgumentNullException(nameof(b));
                if (b.vipPages == null || b.vipPages.Count <= level) throw new ArgumentException("Invalid image level.");

                // Extract the region from the specified level
                NetVips.Image subImage = b.vipPages[level].ExtractArea(x, y, width, height);

                // Convert the NetVips.Image to Bitmap
                Bitmap bitmap = ConvertVipsImageToBitmap(subImage, b.bitsPerPixel);

                // Clean up
                subImage.Dispose();

                return bitmap;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}\n{ex.StackTrace}");
                return null;
            }
        }

        /// <summary>
        /// Converts a NetVips.Image to a Bitmap object based on the bit depth.
        /// </summary>
        private static Bitmap ConvertVipsImageToBitmap(NetVips.Image subImage, int bitsPerPixel)
        {
            // Convert to byte array with raw pixel data
            byte[] pixelData = subImage.WriteToMemory();
            int width = (int)subImage.Width;
            int height = (int)subImage.Height;

            Bitmap bitmap;
            if (bitsPerPixel == 8)
            {
                // 8-bit images -> 24bpp RGB
                bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                BitmapData bmpData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);

                // Ensure correct stride alignment
                int stride = bmpData.Stride;
                byte[] rowBuffer = new byte[stride];
                int bytesPerPixel = 3;

                for (int y = 0; y < height; y++)
                {
                    Array.Copy(pixelData, y * width * bytesPerPixel, rowBuffer, 0, width * bytesPerPixel);
                    Marshal.Copy(rowBuffer, 0, bmpData.Scan0 + y * stride, stride);
                }

                bitmap.UnlockBits(bmpData);
            }
            else if (bitsPerPixel == 16)
            {
                // 16-bit images -> 48bpp RGB
                bitmap = new Bitmap(width, height, PixelFormat.Format48bppRgb);
                BitmapData bmpData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format48bppRgb);

                int stride = bmpData.Stride;
                byte[] rowBuffer = new byte[stride];
                int bytesPerPixel = 6;

                for (int y = 0; y < height; y++)
                {
                    Array.Copy(pixelData, y * width * bytesPerPixel, rowBuffer, 0, width * bytesPerPixel);
                    Marshal.Copy(rowBuffer, 0, bmpData.Scan0 + y * stride, stride);
                }

                bitmap.UnlockBits(bmpData);
            }
            else
            {
                throw new NotSupportedException($"Unsupported bit depth: {bitsPerPixel}");
            }

            return bitmap;
        }

        /// The function "OpenOME" opens a bioimage file, with options to specify the series, whether to
        /// display it in a tab, whether to add it to existing images, whether to tile the image, and
        /// the tile size.
        /// 
        /// @param file The file parameter is a string that represents the file path or name of the OME
        /// (Open Microscopy Environment) file that you want to open.
        /// @param serie The "serie" parameter is an integer that represents the series number of the
        /// image to be opened.
        /// @param tab The "tab" parameter is a boolean value that determines whether the image should
        /// be opened in a new tab or not. If set to true, the image will be opened in a new tab. If set
        /// to false, the image will be opened in the current tab.
        /// @param addToImages The "addToImages" parameter is a boolean value that determines whether
        /// the opened image should be added to a collection of images. If set to true, the image will
        /// be added to the collection. If set to false, the image will not be added.
        /// @param tile The "tile" parameter is a boolean value that determines whether or not to tile
        /// the images. If set to true, the images will be tiled according to the specified tilex,
        /// tiley, tileSizeX, and tileSizeY parameters. If set to false, the images will not be tiled.
        /// @param tilex The parameter "tilex" is an integer that represents the starting x-coordinate
        /// of the tile.
        /// @param tiley The parameter "tiley" is used to specify the number of tiles in the y-direction
        /// when tiling the image.
        /// @param tileSizeX The tileSizeX parameter specifies the width of each tile in pixels when
        /// tiling the images.
        /// @param tileSizeY The tileSizeY parameter is the height of each tile in pixels when tiling
        /// the images. <summary>
        /// The function "OpenOME" opens a bioimage file, with options to specify the series, whether to
        private static byte[] PackOmeMask(byte[] pixels)
        {
            var packed = new byte[(pixels.LongLength + 7) / 8];
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i] != 0)
                    packed[i >> 3] |= (byte)(0x80 >> (i & 7));
            }
            return packed;
        }

        private static bool TryUnpackOmeMask(ref byte[] data, double width, double height, out int columns, out int rows)
        {
            columns = rows = 0;
            if (data == null || width is < 1 or > int.MaxValue || height is < 1 or > int.MaxValue ||
                width != Math.Truncate(width) || height != Math.Truncate(height))
                return false;

            long pixelCount = (long)width * (long)height;
            if (pixelCount > Array.MaxLength || (pixelCount + 7) / 8 != data.LongLength)
                return false;

            var pixels = new byte[pixelCount];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = (data[i >> 3] & (0x80 >> (i & 7))) != 0 ? (byte)255 : (byte)0;
            // Earlier BioLib versions stored a byte per pixel, including one-pixel masks.
            if (pixelCount == 1 && data[0] != 0)
                pixels[0] = 255;
            data = pixels;
            columns = (int)width;
            rows = (int)height;
            return true;
        }

        private static Color ReadOmeMaskColor(ome.xml.model.primitives.Color color) => new()
        {
            A = (byte)color.getAlpha(),
            R = (byte)color.getRed(),
            G = (byte)color.getGreen(),
            B = (byte)color.getBlue()
        };

        private static AnnotationGrid GetOmeMaskTransform(ome.xml.model.AffineTransform? transform)
        {
            double scaleX = transform?.getA00()?.doubleValue() ?? 1;
            double scaleY = transform?.getA11()?.doubleValue() ?? 1;
            if (scaleX is not (> 0 and < double.PositiveInfinity) ||
                scaleY is not (> 0 and < double.PositiveInfinity) ||
                (transform?.getA01()?.doubleValue() ?? 0) != 0 ||
                (transform?.getA10()?.doubleValue() ?? 0) != 0)
                return new(1, 1, 0, 0);

            return new(scaleX, scaleY, transform?.getA02()?.doubleValue() ?? 0, transform?.getA12()?.doubleValue() ?? 0);
        }

        private static (int Width, int Height) GetMaskDimensionsForOmeMask(BioImage image, byte[] maskBytes, double maskPhysicalWidth, double maskPhysicalHeight)
        {
            if (maskBytes == null || maskBytes.Length == 0)
                return (0, 0);

            int width = 0;
            int height = 0;

            if (image != null)
            {
                if (image.PhysicalSizeX > 0 && maskPhysicalWidth > 0)
                    width = (int)Math.Round(maskPhysicalWidth / image.PhysicalSizeX);
                if (image.PhysicalSizeY > 0 && maskPhysicalHeight > 0)
                    height = (int)Math.Round(maskPhysicalHeight / image.PhysicalSizeY);
            }

            if (width > 0 && height > 0 && (long)width * height == maskBytes.Length)
                return (width, height);

            if (image != null && image.SizeX > 0 && image.SizeY > 0 && (long)image.SizeX * image.SizeY == maskBytes.Length)
                return (image.SizeX, image.SizeY);

            double aspect = 1.0;
            if (maskPhysicalWidth > 0 && maskPhysicalHeight > 0)
                aspect = maskPhysicalWidth / maskPhysicalHeight;
            else if (image != null && image.SizeX > 0 && image.SizeY > 0)
                aspect = (double)image.SizeX / image.SizeY;

            int bestWidth = maskBytes.Length;
            int bestHeight = 1;
            double bestScore = double.MaxValue;
            int maxFactor = (int)Math.Sqrt(maskBytes.Length);

            for (int factor = 1; factor <= maxFactor; factor++)
            {
                if (maskBytes.Length % factor != 0)
                    continue;

                int candidateHeight = factor;
                int candidateWidth = maskBytes.Length / factor;
                double ratio = (double)candidateWidth / candidateHeight;
                double score = Math.Abs(ratio - aspect);

                if (score < bestScore)
                {
                    bestScore = score;
                    bestWidth = candidateWidth;
                    bestHeight = candidateHeight;
                }

                candidateHeight = candidateWidth;
                candidateWidth = factor;
                ratio = (double)candidateWidth / candidateHeight;
                score = Math.Abs(ratio - aspect);

                if (score < bestScore)
                {
                    bestScore = score;
                    bestWidth = candidateWidth;
                    bestHeight = candidateHeight;
                }
            }

            return (bestWidth, bestHeight);
        }

        private static byte[] ExpandMaskBytes(byte[] croppedMask, int croppedWidth, int croppedHeight, int fullWidth, int fullHeight, int offsetX, int offsetY)
        {
            if (croppedMask == null || croppedMask.Length == 0 || croppedWidth <= 0 || croppedHeight <= 0 || fullWidth <= 0 || fullHeight <= 0)
                return Array.Empty<byte>();

            byte[] fullMask = new byte[fullWidth * fullHeight];
            for (int y = 0; y < croppedHeight; y++)
            {
                int dy = offsetY + y;
                if (dy < 0 || dy >= fullHeight)
                    continue;

                int srcRow = y * croppedWidth;
                int dstRow = dy * fullWidth;
                for (int x = 0; x < croppedWidth; x++)
                {
                    int dx = offsetX + x;
                    if (dx < 0 || dx >= fullWidth)
                        continue;

                    int src = srcRow + x;
                    if (src >= croppedMask.Length)
                        break;
                    fullMask[dstRow + dx] = croppedMask[src];
                }
            }

            return fullMask;
        }
        public static BioImage OpenOME(string file, int serie, bool tab, bool addToImages, bool tile, int tilex, int tiley, int tileSizeX, int tileSizeY, bool useOpenSlide = true)
        {
            if (file == null || file == "")
                throw new InvalidDataException("File is empty or null");
            EnsureBioFormatsInitialized();
            Console.WriteLine("OpenOME " + file);
            string readerPath = file.Replace("\\", "/");
            var reader = new ImageReader();
            if (tileSizeX == 0)
                tileSizeX = 1920;
            if (tileSizeY == 0)
                tileSizeY = 1080;
            progFile = file;
            BioImage b = new BioImage(file);
            b.Loading = true;
            b.meta = service.createOMEXMLMetadata();
            reader.setMetadataStore(b.meta);
            reader.setOriginalMetadataPopulated(true);
            reader.setMetadataFiltered(false);
            try
            {
                Status = "Opening file " + b.Filename;
                ConfigureBioFormatsResolutions(reader, readerPath);
                reader.setId(readerPath);
            }
            catch (Exception e)
            {
                reader.close();
                Console.WriteLine(e.Message);
                return null;
            }

            //status = "Reading OME Metadata.";
            reader.setSeries(serie);
            bool isOmeTiff = reader.getReader() is OMETiffReader;
            if (isOmeTiff)
            {
                b.CameraPyramidCalibration = PyramidPixelCalibration.ReadOme(b.meta, serie);
                b.mosaicFieldSource = CameraFieldSource.ReadOme(b.meta, serie)?.WithCalibration((
                    ReadOmeLength(b.meta.getPixelsPhysicalSizeX(serie), true),
                    ReadOmeLength(b.meta.getPixelsPhysicalSizeY(serie), true),
                    ReadOmeLength(b.meta.getPixelsPhysicalSizeZ(serie), true)));
            }
            int RGBChannelCount = reader.getRGBChannelCount();
            //OME reader.getBitsPerPixel(); sometimes returns incorrect bits per pixel, like when opening ImageJ images.
            //So we check the pixel type from xml metadata and if it fails we use the readers value.
            PixelFormat PixelFormat;
            try
            {
                PixelFormat = GetPixelFormat(RGBChannelCount, b.meta.getPixelsType(serie));
            }
            catch (Exception)
            {
                PixelFormat = GetPixelFormat(RGBChannelCount, reader.getBitsPerPixel());
            }

            b.id = file;
            b.file = file;
            int SizeX, SizeY;
            SizeX = reader.getSizeX();
            SizeY = reader.getSizeY();
            int SizeZ = reader.getSizeZ();
            b.sizeC = reader.getSizeC();
            b.sizeZ = reader.getSizeZ();
            b.sizeT = reader.getSizeT();
            double? nominalInterval = b.meta.getPixelsTimeIncrement(serie)?.value(ome.units.UNITS.SECOND)?.doubleValue();
            if (nominalInterval is > 0 and < double.PositiveInfinity)
                b.frameInterval = nominalInterval.Value;
            if (isOmeTiff)
            {
                b.TimeLapseRecovery = CameraTimeLapseRecovery.ReadOme(b.meta, serie, b.sizeT);
                b.CaptureSettings = CameraCaptureSettings.ReadOme(b.meta, serie);
                if (b.meta.getImageAcquisitionDate(serie) != null)
                    b.AcquisitionStartUtc = CameraAcquisitionTime.ReadTiff(file, serie, b.meta.getImageID(serie));
            }
            b.littleEndian = reader.isLittleEndian();
            b.seriesCount = reader.getSeriesCount();
            b.imagesPerSeries = reader.getImageCount();
            b.imRead = reader;
            List<Resolution> ress = new List<Resolution>();
            b.series = serie;
            string order = reader.getDimensionOrder();
            if (vips && tile && reader.hasFlattenedResolutions())
                OpenVips(b);
            //Lets get the channels and initialize them
            int i = 0;
            int sumSamples = 0;
            while (true)
            {
                Status = "Reading channels.";
                bool def = false;
                try
                {
                    int s = b.meta.getChannelSamplesPerPixel(serie, i).getNumberValue().intValue();
                    var px = b.meta.getPixelsType(serie);
                    PixelFormat pf = GetPixelFormat(s, px);
                    Channel ch = null;
                    if(pf == PixelFormat.Format8bppIndexed)
                    {
                        ch = new Channel(i, 8, s);
                    }
                    else if (pf == PixelFormat.Format16bppGrayScale)
                    {
                        ch = new Channel(i, 16, s);
                    }
                    else if (pf == PixelFormat.Format24bppRgb)
                    {
                        ch = new Channel(i, 8, s);
                    }
                    if (pf == PixelFormat.Format32bppArgb)
                    {
                        ch = new Channel(i, 8, s);
                    }
                    else if (pf == PixelFormat.Format48bppRgb)
                    {
                        ch = new Channel(i, 16, s);
                    }
                    else if (pf == PixelFormat.Float)
                    {
                        ch = new Channel(i, 32, s);
                    }
                    ch.SamplesPerPixel = s;
                    sumSamples += s;
                    def = true;
                    b.Channels.Add(ch);
                    if (i == 0)
                    {
                        b.rgbChannels[0] = 0;
                    }
                    else
                    if (i == 1)
                    {
                        b.rgbChannels[1] = 1;
                    }
                    else
                    if (i == 2)
                    {
                        b.rgbChannels[2] = 2;
                    }
                    //If this channel is not defined we have loaded all the channels in the file.
                    if (!def)
                        break;
                    if (b.meta.getChannelName(serie, i) != null)
                        ch.Name = b.meta.getChannelName(serie, i);
                    if (b.meta.getChannelAcquisitionMode(serie, i) != null)
                        ch.AcquisitionMode = b.meta.getChannelAcquisitionMode(serie, i).ToString();
                    if (b.meta.getChannelID(serie, i) != null)
                        ch.info.ID = b.meta.getChannelID(serie, i);
                    if (b.meta.getChannelFluor(serie, i) != null)
                        ch.Fluor = b.meta.getChannelFluor(serie, i);
                    if (b.meta.getChannelColor(serie, i) != null)
                    {
                        ome.xml.model.primitives.Color cc = b.meta.getChannelColor(serie, i);
                        ch.Color = Color.FromArgb(cc.getRed(), cc.getGreen(), cc.getBlue());
                    }
                    if (b.meta.getChannelIlluminationType(serie, i) != null)
                        ch.IlluminationType = b.meta.getChannelIlluminationType(serie, i).ToString();
                    if (b.meta.getChannelContrastMethod(serie, i) != null)
                        ch.ContrastMethod = b.meta.getChannelContrastMethod(serie, i).ToString();
                    if (b.meta.getChannelEmissionWavelength(serie, i) != null)
                        ch.Emission = b.meta.getChannelEmissionWavelength(serie, i).value().intValue();
                    if (b.meta.getChannelExcitationWavelength(serie, i) != null)
                        ch.Excitation = b.meta.getChannelExcitationWavelength(serie, i).value().intValue();
                    if (b.meta.getLightEmittingDiodePower(serie, i) != null)
                        ch.LightSourceIntensity = b.meta.getLightEmittingDiodePower(serie, i).value().doubleValue();
                    if (b.meta.getLightEmittingDiodeID(serie, i) != null)
                        ch.DiodeName = b.meta.getLightEmittingDiodeID(serie, i);
                    if (b.meta.getChannelLightSourceSettingsAttenuation(serie, i) != null)
                        ch.LightSourceAttenuation = b.meta.getChannelLightSourceSettingsAttenuation(serie, i).toString();
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message);
                    if (!def)
                        break;
                }
                i++;
            }
            try
            {
                if (b.meta.getObjectiveNominalMagnification(serie, 0) != null)
                {
                    b.Magnification = b.meta.getObjectiveNominalMagnification(serie, 0).intValue();
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }

            //If the file doens't have channels we initialize them.
            if (b.Channels.Count == 0)
            {
                b.Channels.Add(new Channel(0, b.bitsPerPixel, RGBChannelCount));
            }
            try
            {
                Status = "Reading wells.";
                int wells = b.meta.getWellCount(0);
                if (wells > 0)
                {
                    b.Plate = new WellPlate(b);
                    tile = false;
                }
            }
            catch (Exception e)
            {
                //This file is not a well plate.
                Console.WriteLine(e.Message);
            }
            if (reader.getResolutionCount() > 0)
                ress.AddRange(GetResolutions(b));
            Console.WriteLine("Done reading resolutions.");
            Console.WriteLine("Determining pyramidal levels.");
            if (ress.Count > 1 && b.Type != ImageType.well && ress[0].SizeX > ress[1].SizeX)
                tile = true;
            if (b.Type == ImageType.pyramidal)
            {
                Console.WriteLine("Determining Label and Macro resolutions.");
                int pyramidEnd = 0;
                while (pyramidEnd + 1 < ress.Count)
                {
                    var cur = ress[pyramidEnd];
                    var next = ress[pyramidEnd + 1];
                    if (cur.SizeX > next.SizeX &&
                        cur.SizeY > next.SizeY &&
                        cur.PixelFormat == next.PixelFormat)
                    {
                        pyramidEnd++;
                    }
                    else
                    {
                        break;
                    }
                }

                for (int r = 0; r <= pyramidEnd; r++)
                {
                    b.Resolutions.Add(ress[r]);
                }
            }
            if (b.Resolutions.Count == 0)
                b.Resolutions.AddRange(ress);
            b.PyramidNativeLevelCount = b.Resolutions.Count;
            AppendSyntheticPyramidResolutions(b);

            // Metadata coordinates are expressed relative to the full-resolution
            // image. BioImage.Resolution defaults to 1.0, which can select a coarse
            // pyramid level before the viewer has initialized and consequently
            // scale Volume and every imported ROI with the wrong pixel size.
            // Anchor metadata conversion and the initial tile read to level 0;
            // ImageView will choose the display resolution after construction.
            if (b.Resolutions.Count > 0)
            {
                double baseUnitsPerPixel = b.GetUnitPerPixel(0);
                if (baseUnitsPerPixel > 0)
                    b.Resolution = baseUnitsPerPixel;
            }
            b.Volume = new VolumeD(new Point3D(b.StageSizeX, b.StageSizeY, b.StageSizeZ), new Point3D(b.PhysicalSizeX * SizeX, b.PhysicalSizeY * SizeY, b.PhysicalSizeZ * SizeZ));
            int rc = b.meta.getROICount();
            HashSet<string> referencedRoiIds = GetReferencedRoiIds(b.meta, serie);
            bool includeUnreferencedRois = b.seriesCount <= 1;
            for (int im = 0; im < rc; im++)
            {
                string roiID = b.meta.getROIID(im);
                if (!ShouldIncludeRoi(roiID, referencedRoiIds, includeUnreferencedRois))
                    continue;
                string roiName = b.meta.getROIName(im);
                ZCT co = new ZCT(0, 0, 0);
                int scount = 1;
                try
                {
                    scount = b.meta.getShapeCount(im);
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message.ToString());
                }
                for (int sc = 0; sc < scount; sc++)
                {
                    Status = "Reading ROI " + (sc + 1).ToString() + "/" + scount;
                    co = new ZCT(0, 0, 0);
                    string typ;
                    try
                    {
                        typ = b.meta.getShapeType(im, sc);
                    }
                    catch
                    {
                        typ = null;
                    }
                    if (string.IsNullOrWhiteSpace(typ))
                    {
                        try
                        {
                            byte[] maskProbe = b.meta.getMaskBinData(im, sc);
                            if (maskProbe != null && maskProbe.Length > 0)
                                typ = "Mask";
                        }
                        catch
                        {
                            // ignore and fall through
                        }
                    }
                    if (string.IsNullOrWhiteSpace(typ))
                        continue;
                    ROI an = new ROI();
                    an.roiID = roiID;
                    an.roiName = roiName;
                    an.shapeIndex = sc;
                    if (typ == "Point")
                    {
                        an.type = ROI.Type.Point;
                        an.id = b.meta.getPointID(im, sc);
                        var pixel = new PointD(b.meta.getPointX(im, sc).doubleValue(), b.meta.getPointY(im, sc).doubleValue());
                        an.Points = [isOmeTiff ? b.GetAnnotationGrid().ToWorld(pixel) : b.ToStageSpace(pixel)];
                        an.coord = new ZCT();
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getPointTheZ(im, sc);
                        if (nz != null)
                            an.coord.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getPointTheC(im, sc);
                        if (nc != null)
                            an.coord.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getPointTheT(im, sc);
                        if (nt != null)
                            an.coord.T = nt.getNumberValue().intValue();
                        an.Text = b.meta.getPointText(im, sc);
                        ome.units.quantity.Length fl = b.meta.getPointFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getPointFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getPointStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getPointStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getPointStrokeColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (typ == "Line")
                    {
                        an.type = ROI.Type.Line;
                        an.id = b.meta.getLineID(im, sc);
                        double px1 = b.meta.getLineX1(im, sc).doubleValue();
                        double py1 = b.meta.getLineY1(im, sc).doubleValue();
                        double px2 = b.meta.getLineX2(im, sc).doubleValue();
                        double py2 = b.meta.getLineY2(im, sc).doubleValue();
                        List<PointD> pds = new List<PointD>();
                        var first = new PointD(px1, py1);
                        var second = new PointD(px2, py2);
                        pds.Add(isOmeTiff ? b.GetAnnotationGrid().ToWorld(first) : b.ToStageSpace(first));
                        pds.Add(isOmeTiff ? b.GetAnnotationGrid().ToWorld(second) : b.ToStageSpace(second));
                        an.Points = pds;
                        an.UpdateBoundingBox();
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getLineTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getLineTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getLineTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = b.meta.getLineText(im, sc);
                        ome.units.quantity.Length fl = b.meta.getLineFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getLineFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getLineStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getLineStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getLineFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (typ == "Rectangle")
                    {
                        an.type = ROI.Type.Rectangle;
                        an.id = b.meta.getRectangleID(im, sc);
                        double px = b.meta.getRectangleX(im, sc).doubleValue();
                        double py = b.meta.getRectangleY(im, sc).doubleValue();
                        double pw = b.meta.getRectangleWidth(im, sc).doubleValue();
                        double ph = b.meta.getRectangleHeight(im, sc).doubleValue();
                        var pixels = new RectangleD(px, py, pw, ph);
                        an.BoundingBox = isOmeTiff ? b.GetAnnotationGrid().ToWorld(pixels) : b.ToStageSpace(pixels);
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getRectangleTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getRectangleTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getRectangleTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);

                        an.Text = b.meta.getRectangleText(im, sc);
                        ome.units.quantity.Length fl = b.meta.getRectangleFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getRectangleFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getRectangleStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getRectangleStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getRectangleFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                        ome.xml.model.enums.FillRule fr = b.meta.getRectangleFillRule(im, sc);

                    }
                    else
                    if (typ == "Ellipse")
                    {
                        an.type = ROI.Type.Ellipse;
                        an.id = b.meta.getEllipseID(im, sc);
                        double px = b.meta.getEllipseX(im, sc).doubleValue();
                        double py = b.meta.getEllipseY(im, sc).doubleValue();
                        double radiusX = b.meta.getEllipseRadiusX(im, sc).doubleValue();
                        double radiusY = b.meta.getEllipseRadiusY(im, sc).doubleValue();
                        var pixels = new RectangleD(px - radiusX, py - radiusY, radiusX * 2, radiusY * 2);
                        an.BoundingBox = isOmeTiff ? b.GetAnnotationGrid().ToWorld(pixels) : b.ToStageSpace(pixels);
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getEllipseTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getEllipseTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getEllipseTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = b.meta.getEllipseText(im, sc);
                        ome.units.quantity.Length fl = b.meta.getEllipseFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getEllipseFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getEllipseStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getEllipseStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getEllipseFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (typ == "Polygon")
                    {
                        an.type = ROI.Type.Polygon;
                        an.id = b.meta.getPolygonID(im, sc);
                        an.closed = true;
                        string pxs = b.meta.getPolygonPoints(im, sc);
                        PointD[] pts = an.stringToPoints(pxs);
                        pts = isOmeTiff ? b.FromAnnotationPixelPoints(pts) : b.ToStageSpace(pts);
                        if (pts.Length > 100)
                        {
                            an.type = ROI.Type.Freeform;
                        }
                        an.AddPoints(pts);
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getPolygonTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getPolygonTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getPolygonTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = b.meta.getPolygonText(im, sc);
                        ome.units.quantity.Length fl = b.meta.getPolygonFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getPolygonFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getPolygonStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getPolygonStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getPolygonFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (typ == "Polyline")
                    {
                        an.type = ROI.Type.Polyline;
                        an.id = b.meta.getPolylineID(im, sc);
                        string pxs = b.meta.getPolylinePoints(im, sc);
                        PointD[] pts = an.stringToPoints(pxs);
                        an.AddPoints(isOmeTiff ? b.FromAnnotationPixelPoints(pts) : pts.Select(point => b.ToStageSpace(point)).ToArray());
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getPolylineTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getPolylineTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getPolylineTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = b.meta.getPolylineText(im, sc);
                        ome.units.quantity.Length fl = b.meta.getPolylineFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getPolylineFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getPolylineStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getPolylineStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getPolylineFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (typ == "Label")
                    {
                        an.type = ROI.Type.Label;
                        an.id = b.meta.getLabelID(im, sc);
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getLabelTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getLabelTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getLabelTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);

                        ome.units.quantity.Length fl = b.meta.getLabelFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = (float)fl.value().floatValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getLabelFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getLabelStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = b.meta.getLabelStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getLabelFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                        var pixel = new PointD(b.meta.getLabelX(im, sc).doubleValue(), b.meta.getLabelY(im, sc).doubleValue());
                        an.Points = [isOmeTiff ? b.GetAnnotationGrid().ToWorld(pixel) : b.ToStageSpace(pixel)];
                        an.Text = b.meta.getLabelText(im, sc);
                    }
                    else
                    if (typ == "Mask")
                    {
                        byte[] bts = b.meta.getMaskBinData(im, sc);

                        double h = b.meta.getMaskHeight(im, sc).doubleValue();
                        double w = b.meta.getMaskWidth(im, sc).doubleValue();
                        double x = b.meta.getMaskX(im, sc).doubleValue();
                        double y = b.meta.getMaskY(im, sc).doubleValue();
                        if (bts == null || bts.Length == 0)
                            continue;
                        int maskWidth = 0, maskHeight = 0;
                        double physX, physY;
                        PointD stageLoc;
                        if (isOmeTiff && TryUnpackOmeMask(ref bts, w, h, out maskWidth, out maskHeight))
                        {
                            var grid = b.GetPhysicalAnnotationGrid();
                            var transform = GetOmeMaskTransform(b.meta.getMaskTransform(im, sc));
                            stageLoc = grid.ToWorld(transform.ToWorld(new PointD(x, y)));
                            physX = grid.X * transform.X;
                            physY = grid.Y * transform.Y;
                        }
                        else
                        {
                            (maskWidth, maskHeight) = GetMaskDimensionsForOmeMask(b, bts, w, h);
                            if (maskWidth <= 0 || maskHeight <= 0)
                                continue;
                            physX = w > 0 ? w / maskWidth : (b.PhysicalSizeX > 0 ? b.PhysicalSizeX : 1.0);
                            physY = h > 0 ? h / maskHeight : (b.PhysicalSizeY > 0 ? b.PhysicalSizeY : 1.0);
                            stageLoc = b.ToStageSpace(new PointD(x, y));
                        }
                        an = ROI.CreateMask(
                            co,
                            bts,
                            maskWidth,
                            maskHeight,
                            stageLoc,
                            physX,
                            physY,
                            preserveDimensions: true);
                        an.Text = b.meta.getMaskText(im, sc);
                        an.id = b.meta.getMaskID(im, sc);
                        an.roiID = roiID;
                        an.roiName = roiName;
                        an.shapeIndex = sc;
                        an.UpdateBoundingBox();
                        ome.xml.model.primitives.NonNegativeInteger nz = b.meta.getMaskTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = b.meta.getMaskTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = b.meta.getMaskTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);

                        ome.units.quantity.Length fl = b.meta.getMaskFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = b.meta.getMaskFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = b.meta.getMaskStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = ReadOmeMaskColor(col);
                        ome.units.quantity.Length fw = b.meta.getMaskStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = b.meta.getMaskFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = ReadOmeMaskColor(colf);
                    }
                    b.Annotations.Add(an);
                }
            }

            if (b.Annotations.Count == 0)
            {
                try
                {
                    b.Annotations.AddRange(OpenOMEROIs(file, serie));
                }
                catch (Exception e)
                {
                    Console.WriteLine("Fallback ROI import failed: " + e.Message);
                }
            }

            List<string> serFiles = new List<string>();
            serFiles.AddRange(reader.getSeriesUsedFiles());

            b.Buffers = new List<Bitmap>();
            if (b.Type == ImageType.pyramidal)
            {
                try
                {
                    // The root SVS pyramid can use OpenSlide on macOS even when Bio-Formats groups its levels.
                    bool macSvsRoot = OperatingSystem.IsMacOS() && serie == 0 &&
                        file.EndsWith(".svs", StringComparison.OrdinalIgnoreCase);
                    if (useOpenSlide && (reader.hasFlattenedResolutions() || macSvsRoot) &&
                        !file.EndsWith("ome.tif", StringComparison.OrdinalIgnoreCase) &&
                        OpenSlideImage.DetectVendor(file) != null)
                    {
                        Status = "Opening file with OpenSlide.";
                        Console.WriteLine("Opening file with OpenSlide.");
                        b.openSlideImage = OpenSlideImage.Open(file);
                        b.openslideBase = (OpenSlideBase)OpenSlideGTK.SlideSourceBase.Create(file, true);
                        b.openslideBase.Image = b.openSlideImage;
                        // Bio-Formats may expose an associated thumbnail as another
                        // monotonically smaller resolution. OpenSlide's level count is
                        // the authoritative native pyramid boundary; later entries must
                        // be generated by the synthetic-level geometry path.
                        b.PyramidNativeLevelCount = Math.Min(
                            b.Resolutions.Count,
                            Math.Max(1, b.openSlideImage.LevelCount));
                    }
                    else
                    {
                        Status = "Opening file with BioFormats.";
                        Console.WriteLine("Opening file with BioFormats.");
                        SlideImage sm = SlideImage.Open(b);
                        b.slideBase = (SlideBase)SlideBase.Create(b, sm);
                        b.slideBase.Image = sm;
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message.ToString());
                    b.slideBase = (SlideBase)SlideBase.Create(b, SlideImage.Open(b));
                }
                tile = true;
            }
            // read the image data bytes
            reader.setSeries(serie);
            int pages = reader.getImageCount();
            bool inter = reader.isInterleaved();
            int z = 0;
            int c = 0;
            int t = 0;
            if (!tile)
            {
                Status = "Reading image planes.";
                try
                {
                    int rgbBytesPerPixel =
                        PixelFormat == PixelFormat.Format48bppRgb ? 6 :
                        PixelFormat == PixelFormat.Format24bppRgb ? 3 : 1;
                    for (int p = 0; p < pages; p++)
                    {
                        Progress = ((float)p / (float)pages) * 100;
                        Bitmap bf;
                        byte[] bytes = reader.openBytes(p);
                        // OME-TIFF may expose planar samples even when its TIFF strips are packed.
                        if (PixelFormat == PixelFormat.Format48bppRgb && !isOmeTiff)
                        {
                            inter = true;
                        }
                        else if (PixelFormat == PixelFormat.Format24bppRgb &&
                                 bytes.Length > SizeX * SizeY * rgbBytesPerPixel)
                        {
                            inter = true;
                        }
                        bf = new Bitmap(file, SizeX, SizeY, PixelFormat, bytes, new ZCT(z, c, t), p, null, b.littleEndian, inter);
                        // AForge stores 24-bit display buffers in BGR order.
                        if (isOmeTiff && PixelFormat == PixelFormat.Format24bppRgb)
                            bf.SwitchRedBlue();
                        b.Buffers.Add(bf);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }

            }
            else
            {
                Status = "Reading tiles.";
                b.imRead = reader;
                for (int p = 0; p < pages; p++)
                {
                    Progress = ((float)p / (float)pages) * 100;
                    b.Buffers.Add(b.GetTile(p, b.Level, tilex, tiley, tileSizeX, tileSizeY).Result);
                }
            }
            int pls;
            try
            {
                pls = b.meta.getPlaneCount(serie);
            }
            catch (Exception)
            {
                pls = 0;
            }
            if (pls == b.Buffers.Count)
                for (int bi = 0; bi < b.Buffers.Count; bi++)
                {
                    Plane pl = new Plane();
                    pl.Coordinate = new ZCT();
                    double px = ReadOmeLength(b.meta.getPlanePositionX(serie, bi), isOmeTiff) ?? 0;
                    double py = ReadOmeLength(b.meta.getPlanePositionY(serie, bi), isOmeTiff) ?? 0;
                    double pz = ReadOmeLength(b.meta.getPlanePositionZ(serie, bi), isOmeTiff) ?? 0;
                    pl.Location = new AForge.Point3D(px, py, pz);
                    int cc = 0; int zc = 0; int tc = 0;
                    if (b.meta.getPlaneTheC(serie, bi) != null)
                        cc = b.meta.getPlaneTheC(serie, bi).getNumberValue().intValue();
                    if (b.meta.getPlaneTheZ(serie, bi) != null)
                        zc = b.meta.getPlaneTheZ(serie, bi).getNumberValue().intValue();
                    if (b.meta.getPlaneTheT(serie, bi) != null)
                        tc = b.meta.getPlaneTheT(serie, bi).getNumberValue().intValue();
                    pl.Coordinate = new ZCT(zc, cc, tc);
                    pl.Delta = b.meta.getPlaneDeltaT(serie, bi)?.value(ome.units.UNITS.SECOND)?.doubleValue() ?? 0;
                    pl.Exposure = b.meta.getPlaneExposureTime(serie, bi)?.value(ome.units.UNITS.SECOND)?.doubleValue() ?? 0;
                    b.Buffers[bi].Plane = pl;
                }
            //Bioformats gives a size of 3 for C when saved in ImageJ as RGB. We need to correct for this as C should be 1 for RGB.
            if (RGBChannelCount >= 3)
            {
                b.sizeC = sumSamples / b.Channels[0].SamplesPerPixel;
            }
            string ord = reader.getDimensionOrder();
            if (ord == "XYZCT")
                b.UpdateCoords(b.SizeZ, b.SizeC, b.SizeT, Order.ZCT);
            else if (ord == "XYCZT")
                b.UpdateCoords(b.SizeZ, b.SizeC, b.SizeT, Order.CZT);
            else if (ord == "XYTCZ")
                b.UpdateCoords(b.SizeZ, b.SizeC, b.SizeT, Order.TCZ);
            AutoThreshold(b, true);
            if (b.bitsPerPixel > 8)
                b.StackThreshold(true);
            else
                b.StackThreshold(false);
            try
            {
                if (b.Type == ImageType.stack)
                    reader.close();
                if (addToImages)
                    Images.AddImage(b);
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }
            b.Loading = false;
            Recorder.Record($"BioImage.OpenOME(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {serie}, {tab.ToString().ToLowerInvariant()}, {addToImages.ToString().ToLowerInvariant()}, {tile.ToString().ToLowerInvariant()}, {tilex}, {tiley}, {tileSizeX}, {tileSizeY});");
            return b;
        }

        /// <summary>
        /// Gets stored metadata for the logical plane at the requested Z, C and T.
        /// Exposure and elapsed time are reported in seconds. Returns null when no
        /// metadata is available. Camera Zarr planes are looked up without reading pixels.
        /// </summary>
        public Plane GetPlaneMetadata(ZCT coordinate)
        {
            if ((uint)coordinate.Z >= (uint)SizeZ || (uint)coordinate.C >= (uint)SizeC ||
                (uint)coordinate.T >= (uint)SizeT)
                return null;

            if (cameraZarrMetadata != null)
                return cameraZarrMetadata.GetPlane(coordinate);

            int index = GetFrameIndex(coordinate.Z, coordinate.C, coordinate.T);
            if ((uint)index >= (uint)Buffers.Count)
                return null;

            Plane plane = Buffers[index]?.Plane;
            return plane != null && plane.Coordinate.Equals(coordinate) ? plane : null;
        }

        public int GetFrameIndex(int z, int c, int t)
        {
            try
            {
                if (StackOrder == Order.ZCT)
                {
                    return Coords[z, c, t];
                }
                else if (StackOrder == Order.CZT)
                {
                    return Coords[c, z, t];
                }
                else
                    return Coords[t, c, z];
            }
            catch (Exception e)
            {
                return 0;
            }

        }
        public void SetFrameIndex(int z, int c, int t, int val)
        {
            Coords[z, c, t] = val;
        }
        public ImageReader imRead;
        public Tiff tifRead;
        public OpenSlideImage openSlideImage;
        static Bitmap bm;
        public enum BackEnd
        {
            OpenSlide,
            Bioformats,
            LibVips,
        }
        static bool useVips = true;
        static bool useGPU = true;

        /// <summary>
        /// Returns a thumbnail <see cref="Bitmap"/> for the specified well-field of an HCS
        /// OME-Zarr plate.  The lowest-resolution pyramid level is used so the fetch is fast.
        ///
        /// <para>
        /// The method reads the full spatial extent of the chosen field at the coarsest
        /// available pyramid level, packs the result into an RGBA <see cref="Bitmap"/> and
        /// returns it.  If <paramref name="fieldIndex"/> is out of range, or if this image
        /// is not a zarr HCS plate, <see langword="null"/> is returned.
        /// </para>
        /// </summary>
        /// <param name="fieldIndex">
        /// Zero-based index into <see cref="ZarrWellLevels"/> identifying the well-field.
        /// </param>
        /// <param name="z">Z-plane index (0-based).</param>
        /// <param name="c">Channel index (0-based).</param>
        /// <param name="t">Time-point index (0-based).</param>
        /// <summary>
        /// Converts a 16-bit grayscale bitmap to 8-bit BGRA using the supplied display
        /// range, so pixels between [min, max] are mapped to [0, 255].
        /// If min >= max (uninitialised channel range, as happens for pyramidal images
        /// whose buffers are never loaded), the range is derived from the tile's own
        /// pixel data so the display is always meaningful.
        /// Falls back to plain GetImageRGBA() for non-16-bit formats.
        /// </summary>
        private static unsafe Bitmap RangedRGBA(Bitmap bm, int min, int max)
        {
            return RangedRGBA(bm, min, max, out _, out _);
        }

        private static unsafe Bitmap RangedRGBA(Bitmap bm, int min, int max,
            out int outMin, out int outMax)
        {
            if (bm.PixelFormat != PixelFormat.Format16bppGrayScale)
            {
                outMin = min;
                outMax = max;
                var rgba = bm.GetImageRGBA();
                bm.Dispose();
                return rgba;
            }

            int w = bm.Width, h = bm.Height;
            // The Bitmap.LittleEndian flag follows the Bio-Formats convention where
            // LittleEndian=true means the data came from a little-endian source and
            // is already in native byte order on x86 — NO swap needed.
            // LittleEndian=false means big-endian source — bytes must be swapped.
            bool swap = !bm.LittleEndian;

            // Ensure a valid range — fall back to full 16-bit range rather than
            // scanning per-tile (which would produce inconsistent brightness across tiles).
            if (min >= max)
            {
                min = 0;
                max = ushort.MaxValue;
            }

            outMin = min;
            outMax = max;

            float scale = 255f / (max - min);
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);

            fixed (byte* srcBytes = bm.Bytes)
            fixed (byte* dstBytes = dst.Bytes)
            {
                int rowStride = GetSourceRowStride(bm.Bytes, h, w * 2);
                for (int y = 0; y < h; y++)
                {
                    ushort* src16 = (ushort*)(srcBytes + y * rowStride);
                    for (int x = 0; x < w; x++)
                    {
                        ushort v = src16[x];
                        if (swap) v = (ushort)((v << 8) | (v >> 8));
                        byte g = (byte)System.Math.Clamp((v - min) * scale, 0f, 255f);
                        int d = (y * w + x) * 4;
                        dstBytes[d + 0] = g;   // B
                        dstBytes[d + 1] = g;   // G
                        dstBytes[d + 2] = g;   // R
                        dstBytes[d + 3] = 255; // A
                    }
                }
            }
            bm.Dispose();
            return dst;
        }

        public async Task<Bitmap> GetWellFieldBitmap(int fieldIndex, int z = 0, int c = 0, int t = 0)
        {
            // Ensure the zarr reader and plate structure are initialised.
            if (zarrReader == null)
                zarrReader = await OmeZarrReader.OpenAsync(SourceFile).ConfigureAwait(false);

            if (multiscale == null)
            {
                var (ms, plateNode) = await ResolveMultiscaleAsync(zarrReader, SourceFile).ConfigureAwait(false);
                multiscale = ms;
                zarrPlate  = plateNode;

                if (plateNode != null && Plate == null)
                    await BuildZarrWellPlate(this, plateNode, SourceFile).ConfigureAwait(false);
            }

            // Validate field index bounds.
            if (ZarrWellLevels.Count == 0 || fieldIndex < 0 || fieldIndex >= ZarrWellLevels.Count)
                return null;

            // Lazy-load: if this field's levels haven't been loaded yet, load them now
            // using the same pattern as GetTile so every well field can be displayed.
            if (ZarrWellLevels[fieldIndex] == null && Plate != null)
            {
                string fieldUrl = null;
                foreach (var well in Plate.Wells)
                {
                    foreach (var sample in well.Samples)
                    {
                        if (sample.Index == fieldIndex)
                        {
                            fieldUrl = Filename.TrimEnd('/') + "/"
                                     + well.ID.Trim('/') + "/"
                                     + sample.ID;
                            break;
                        }
                    }
                    if (fieldUrl != null) break;
                }

                if (fieldUrl != null)
                {
                    try
                    {
                        var fieldReader = await OmeZarrReader.OpenAsync(fieldUrl).ConfigureAwait(false);
                        var fieldMs     = await fieldReader.AsMultiscaleImageAsync().ConfigureAwait(false);
                        var fLevels     = (await fieldMs.OpenAllResolutionLevelsAsync().ConfigureAwait(false)).ToList();
                        ZarrWellLevels[fieldIndex] = fLevels;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"GetWellFieldBitmap: failed to lazy-load well field {fieldIndex} from {fieldUrl}: {ex.Message}");
                    }
                }
            }

            var fieldLevels = ZarrWellLevels[fieldIndex];
            if (fieldLevels == null || fieldLevels.Count == 0)
                return null;

            // Use the coarsest (last) pyramid level for a cheap thumbnail.
            int thumbLevel = fieldLevels.Count - 1;
            var levelNode  = fieldLevels[thumbLevel];
            var shape      = levelNode.Shape;

            // Shape axes are (..., y, x) — last two are always spatial.
            int rank  = shape.Length;
            int imgW  = (int)shape[rank - 1];
            int imgH  = (int)shape[rank - 2];

            if (imgW <= 0 || imgH <= 0)
                return null;

            // Clamp z/c/t to valid ranges derived from the non-spatial axes.
            // Axis order is typically (t, c, z, y, x) for OME-Zarr.
            var axes = levelNode.EffectiveAxes;
            int safeZ = z, safeC = c, safeT = t;
            for (int i = 0; i < axes.Length; i++)
            {
                switch (axes[i].Name.ToLowerInvariant())
                {
                    case "z": safeZ = (int)Math.Clamp(z, 0, shape[i] - 1); break;
                    case "c": safeC = (int)Math.Clamp(c, 0, shape[i] - 1); break;
                    case "t": safeT = (int)Math.Clamp(t, 0, shape[i] - 1); break;
                }
            }

            int channelCount = GetAxisSize(levelNode, "c", 1);
            if (channelCount == 3)
            {
                try
                {
                    var red = await levelNode.ReadTileAsync(
                        tileOriginX: 0,
                        tileOriginY: 0,
                        tileSizeX:   imgW,
                        tileSizeY:   imgH,
                        z: safeZ,
                        c: 0,
                        t: safeT).ConfigureAwait(false);
                    var green = await levelNode.ReadTileAsync(
                        tileOriginX: 0,
                        tileOriginY: 0,
                        tileSizeX:   imgW,
                        tileSizeY:   imgH,
                        z: safeZ,
                        c: 1,
                        t: safeT).ConfigureAwait(false);
                    var blue = await levelNode.ReadTileAsync(
                        tileOriginX: 0,
                        tileOriginY: 0,
                        tileSizeX:   imgW,
                        tileSizeY:   imgH,
                        z: safeZ,
                        c: 2,
                        t: safeT).ConfigureAwait(false);

                    if (red != null && green != null && blue != null &&
                        red.DataType == "uint8" && green.DataType == "uint8" && blue.DataType == "uint8")
                    {
                        var rs = red.Shape;
                        int rgbPlaneW = (int)rs[rs.Length - 1];
                        int rgbPlaneH = (int)rs[rs.Length - 2];
                        int pixelCount = rgbPlaneW * rgbPlaneH;
                        byte[] rgbPixels = new byte[pixelCount * 4];
                        int copyCount = Math.Min(pixelCount,
                            Math.Min(red.Data.Length, Math.Min(green.Data.Length, blue.Data.Length)));

                        for (int i = 0; i < copyCount; i++)
                        {
                            int d = i * 4;
                            rgbPixels[d + 0] = blue.Data[i];
                            rgbPixels[d + 1] = green.Data[i];
                            rgbPixels[d + 2] = red.Data[i];
                            rgbPixels[d + 3] = 255;
                        }

                        var rgbCoord = new ZCT(safeZ, 0, safeT);
                        var rgbBitmap = new Bitmap("", rgbPlaneW, rgbPlaneH, PixelFormat.Format32bppArgb, rgbPixels, rgbCoord, 0, null, true, true);
                        return rgbBitmap;
                    }
                }
                catch
                {
                    // Fall back to the single-channel path below.
                }
            }

            // Read the full spatial plane at the chosen z/c/t.
            var plane = await levelNode.ReadTileAsync(
                tileOriginX: 0,
                tileOriginY: 0,
                tileSizeX:   imgW,
                tileSizeY:   imgH,
                z: safeZ,
                c: safeC,
                t: safeT).ConfigureAwait(false);

            // Derive actual returned dimensions from shape (avoids dependency on
            // PlaneResult.Width/Height which may not exist in all build configurations).
            var ps     = plane.Shape;
            int planeW = (int)ps[ps.Length - 1];
            int planeH = (int)ps[ps.Length - 2];

            PixelFormat fmt;
            int elementSize;
            if (plane.DataType == "uint16")
            {
                fmt         = PixelFormat.Format16bppGrayScale;
                elementSize = 2;
            }
            else if (plane.DataType == "uint8")
            {
                fmt         = PixelFormat.Format8bppIndexed;
                elementSize = 1;
            }
            else
            {
                throw new NotSupportedException(
                    $"GetWellFieldBitmap: unsupported data type '{plane.DataType}'.");
            }

            // Pack into a padded buffer sized to the actual plane dimensions.
            int stride    = planeW * elementSize;
            byte[] pixels = new byte[planeH * stride];
            int copyBytes = Math.Min(plane.Data.Length, pixels.Length);
            Buffer.BlockCopy(plane.Data, 0, pixels, 0, copyBytes);

            var coord = new ZCT(safeZ, safeC, safeT);
            var bm = new Bitmap("", planeW, planeH, fmt, pixels, coord, 0, null, true, false);
            int rMin1 = 0, rMax1 = 0;
            if (Channels.Count > 0)
            {
                int chIdx = Math.Clamp(c, 0, Channels.Count - 1);
                rMin1 = Channels[chIdx].RangeR.Min;
                rMax1 = Channels[chIdx].RangeR.Max;
            }
            if (fmt == PixelFormat.Format16bppGrayScale &&
                IsZarrSource &&
                ZarrDisplayMax > ZarrDisplayMin)
            {
                rMin1 = ZarrDisplayMin;
                rMax1 = ZarrDisplayMax;
            }
            return RangedRGBA(bm, rMin1, rMax1);
        }

        public async Task<Bitmap> GetTile(int index, int level, int tilex, int tiley, int tileSizeX, int tileSizeY)
            => await GetTile(index, level, tilex, tiley, tileSizeX, tileSizeY, null).ConfigureAwait(false);

        public async Task<Bitmap> GetTile(int index, int level, int tilex, int tiley, int tileSizeX, int tileSizeY, AForge.ZCT? coordinateOverride, bool returnRaw = false)
        {
            BioImage b = this;
            Bitmap syntheticTile = await GetSyntheticPyramidTileAsync(index, level, tilex, tiley, tileSizeX, tileSizeY, coordinateOverride, returnRaw).ConfigureAwait(false);
            if (syntheticTile != null)
                return syntheticTile;

            if (b.IsZarrSource)
            {
                if (zarrReader == null)
                    zarrReader = await OmeZarrReader.OpenAsync(b.SourceFile);

                if (multiscale == null)
                {
                    var (ms, plateNode) = await ResolveMultiscaleAsync(zarrReader, b.SourceFile).ConfigureAwait(false);
                    multiscale = ms;
                    imagef     = ms;   // keep imagef in sync with multiscale
                    zarrPlate  = plateNode;

                    if (plateNode != null && Plate == null)
                        await BuildZarrWellPlate(b, plateNode, b.SourceFile).ConfigureAwait(false);
                }

                // For HCS plates, ZarrWellLevels[b.Level] holds the levels for the
                // currently selected well-field (set by PlateTool via b.Level).
                List<ResolutionLevelNode> activeLevels;
                if (Type == ImageType.well && ZarrWellLevels.Count > 0)
                {
                    int fieldIndex = Math.Clamp(b.WellIndex, 0, ZarrWellLevels.Count - 1);

                    // Lazy-load: ZarrWellLevels entries are null for fields that were not
                    // the active well at initial load time.  When the user switches to a
                    // different well we load its levels on demand here so every well can
                    // be displayed without requiring a full reload of the image.
                    if (ZarrWellLevels[fieldIndex] == null && b.Plate != null)
                    {
                        // Reconstruct the field URL from the plate well/sample metadata.
                        // Sample.Index is assigned sequentially across all wells/fields in
                        // the same order BuildZarrWellPlate iterates them, so we find the
                        // sample whose Index matches fieldIndex.
                        string fieldUrl = null;
                        foreach (var well in b.Plate.Wells)
                        {
                            foreach (var sample in well.Samples)
                            {
                                if (sample.Index == fieldIndex)
                                {
                                    // well.ID == wellMeta.Path (e.g. "A/1")
                                    // sample.ID == fieldIdx as string (e.g. "0")
                                    fieldUrl = b.SourceFile.TrimEnd('/') + "/"
                                             + well.ID.Trim('/') + "/"
                                             + sample.ID;
                                    break;
                                }
                            }
                            if (fieldUrl != null) break;
                        }

                        if (fieldUrl != null)
                        {
                            try
                            {
                                var fieldReader = await OmeZarrReader.OpenAsync(fieldUrl).ConfigureAwait(false);
                                var fieldMs     = await fieldReader.AsMultiscaleImageAsync().ConfigureAwait(false);
                                var fLevels     = (await fieldMs.OpenAllResolutionLevelsAsync().ConfigureAwait(false)).ToList();
                                ZarrWellLevels[fieldIndex] = fLevels;
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"GetTile: failed to lazy-load well field {fieldIndex} from {fieldUrl}: {ex.Message}");
                            }
                        }
                    }

                    // If still null (field does not exist or failed to load) fall back to
                    // the first successfully loaded field so we return something rather than
                    // crashing with a NullReferenceException.
                    activeLevels = ZarrWellLevels[fieldIndex]
                        ?? ZarrWellLevels.FirstOrDefault(l => l != null)
                        ?? (levels ??= (await multiscale.OpenAllResolutionLevelsAsync()).ToList());
                }
                else
                {
                    if (levels == null)
                        levels = (await multiscale.OpenAllResolutionLevelsAsync()).ToList();
                    activeLevels = levels;
                }

                // Within a field the level parameter selects the pyramid level.
                // Bug fix: HCS plates must also honour the requested pyramid level —
                // previously ZarrWellLevels paths were hard-coded to level 0, which
                // caused the viewer to always fetch full-resolution data regardless of
                // the current zoom, producing wrong edge-tile extents and stripe artefacts.
                int pyramidLevel = Math.Clamp(level, 0, activeLevels.Count - 1);

                // Determine level dimensions BEFORE calling ReadTileAsync so we can
                // guard against out-of-bounds tile requests.  GetAxisSize only reads
                // the zarr node shape (metadata), not pixel data, so this is cheap.
                int levelW = GetAxisSize(activeLevels[pyramidLevel], "x");
                int levelH = GetAxisSize(activeLevels[pyramidLevel], "y");

                // Fall back to b.Resolutions only when GetAxisSize returns 0.
                if (levelW == 0 || levelH == 0)
                {
                    int resLevel = Math.Clamp(pyramidLevel, 0, b.Resolutions.Count - 1);
                    levelW = b.Resolutions[resLevel].SizeX;
                    levelH = b.Resolutions[resLevel].SizeY;
                }

                int actualW = Math.Max(0, Math.Min(tileSizeX, levelW - tilex));
                int actualH = Math.Max(0, Math.Min(tileSizeY, levelH - tiley));

                // Guard: tile origin is entirely outside the image — return a zeroed tile
                // immediately WITHOUT calling ReadTileAsync.  Out-of-bounds coordinates
                // cause the zarr reader to clamp/wrap to chunk 0 and return pixel data from
                // a different plane, producing the bright-noise strip at the image boundary.
                ZCT tileCoord = coordinateOverride ?? b.Coordinate;
                if (coordinateOverride == null &&
                    index >= 0 && index < b.Buffers.Count && b.Buffers[index] != null)
                {
                    tileCoord = b.Buffers[index].Coordinate;
                }

                if (actualW <= 0 || actualH <= 0)
                {

                    PixelFormat fmtEmpty = b.Resolutions.Count > 0
                        ? b.Resolutions[Math.Clamp(pyramidLevel, 0, b.Resolutions.Count - 1)].PixelFormat
                        : AForge.PixelFormat.Format16bppGrayScale;
                    int emptyBytesPerPixel = Bitmap.GetPixelFormatSize(fmtEmpty) / 8;
                    return new Bitmap("", tileSizeX, tileSizeY, fmtEmpty,
                        new byte[tileSizeY * tileSizeX * emptyBytesPerPixel], tileCoord, index);
                }

                // Bug fix: ReadTileAsync parameter order is (x, y, sizeX, sizeY, z, c, t).
                // Previously T was passed as z and Z as t, which reads the wrong slice on
                // images with more than one z or t index.
                var cameraMetadata = b.cameraZarrMetadata;
                PixelFormat levelFormat = b.Resolutions.Count > 0
                    ? b.Resolutions[Math.Clamp(pyramidLevel, 0, b.Resolutions.Count - 1)].PixelFormat
                    : PixelFormat.Format16bppGrayScale;
                // Older RGB Zarr stores can have a packed pixel format without camera metadata.
                if (cameraMetadata?.SamplesPerChannel == 3 || levelFormat == PixelFormat.Format48bppRgb)
                {
                    int sampleBytes = levelFormat == PixelFormat.Format48bppRgb ? 2 : 1;
                    byte[] pixels = await ReadZarrRgbTileAsync(activeLevels[pyramidLevel],
                        tilex, tiley, actualW, actualH, tileCoord, sampleBytes).ConfigureAwait(false);
                    if (returnRaw)
                        return CreateAForgeBitmap(actualW, actualH, levelFormat, pixels, tileCoord, true, true);

                    // Camera Zarr tiles are packed in BGR order. Keep that order when taking
                    // the high byte of each 16-bit sample for the BGRA renderer.
                    byte[] display = new byte[checked(actualW * actualH * 4)];
                    for (int pixel = 0; pixel < display.Length / 4; pixel++)
                    {
                        int input = pixel * 3 * sampleBytes + sampleBytes - 1;
                        int output = pixel * 4;
                        display[output] = pixels[input];
                        display[output + 1] = pixels[input + sampleBytes];
                        display[output + 2] = pixels[input + 2 * sampleBytes];
                        display[output + 3] = 255;
                    }
                    return CreateAForgeBitmap(actualW, actualH, PixelFormat.Format32bppArgb, display, tileCoord, true, true);
                }

                int channelCount = GetAxisSize(activeLevels[pyramidLevel], "c", 1);
                if (cameraMetadata == null && channelCount == 3)
                {
                    try
                    {
                        var red = await activeLevels[pyramidLevel].ReadTileAsync(
                            tilex, tiley, actualW, actualH,
                            z: tileCoord.Z,
                            c: 0,
                            t: tileCoord.T).ConfigureAwait(false);
                        var green = await activeLevels[pyramidLevel].ReadTileAsync(
                            tilex, tiley, actualW, actualH,
                            z: tileCoord.Z,
                            c: 1,
                            t: tileCoord.T).ConfigureAwait(false);
                        var blue = await activeLevels[pyramidLevel].ReadTileAsync(
                            tilex, tiley, actualW, actualH,
                            z: tileCoord.Z,
                            c: 2,
                            t: tileCoord.T).ConfigureAwait(false);

                        if (red != null && green != null && blue != null &&
                            red.DataType == "uint8" && green.DataType == "uint8" && blue.DataType == "uint8")
                        {
                            GetRegionDimensions(red, actualW, actualH, out int rgbPlaneW, out int rgbPlaneH);
                            int pixelCount = rgbPlaneW * rgbPlaneH;
                            byte[] rgbPixels = new byte[pixelCount * 4];
                            int copyCount = Math.Min(pixelCount,
                                Math.Min(red.Data.Length, Math.Min(green.Data.Length, blue.Data.Length)));
                            for (int i = 0; i < copyCount; i++)
                            {
                                int d = i * 4;
                                rgbPixels[d + 0] = blue.Data[i];
                                rgbPixels[d + 1] = green.Data[i];
                                rgbPixels[d + 2] = red.Data[i];
                                rgbPixels[d + 3] = 255;
                            }

                            Bitmap rgbBm = new Bitmap(
                                "",
                                rgbPlaneW,
                                rgbPlaneH,
                                AForge.PixelFormat.Format32bppArgb,
                                rgbPixels,
                                tileCoord,
                                index,
                                null,
                                true,
                                true);

                            if (returnRaw)
                                return rgbBm;

                            return rgbBm;
                        }
                    }
                    catch
                    {
                        // Fall back to the single-channel path below.
                    }
                }

                var planef = await activeLevels[pyramidLevel].ReadTileAsync(
                    tilex, tiley, actualW, actualH,
                    z: tileCoord.Z,
                    c: tileCoord.C,
                    t: tileCoord.T);

                if (planef.DataType == "uint16")
                {
                    GetRegionDimensions(planef, actualW, actualH, out int planeW, out int planeH);
                    int srcStride = planeW * 2;
                    int dstStride = tileSizeX * 2;
                    byte[] tileData = new byte[tileSizeY * dstStride];
                    int copyH = Math.Min(actualH, planeH);
                    int copyWBytes = Math.Min(actualW, planeW) * 2;

                    for (int row = 0; row < copyH; row++)
                    {
                        Buffer.BlockCopy(
                            planef.Data,
                            row * srcStride,
                            tileData,
                            row * dstStride,
                            Math.Min(copyWBytes, dstStride));
                    }

                    if (returnRaw)
                    {
                        Bitmap bm = new Bitmap(
                            "",
                            tileSizeX,
                            tileSizeY,
                            AForge.PixelFormat.Format16bppGrayScale,
                            tileData,
                            tileCoord,
                            index,
                            null,
                            true,
                            true);
                        return bm;
                    }

                    if (b.IsZarrSource)
                        b.EnsureZarrDisplayRange(planef.Data, true, planeW, planeH);

                    int rMin2 = 0;
                    int rMax2 = ushort.MaxValue;
                    lock (b.ZarrDisplayRangeSync)
                    {
                        if (b.ZarrDisplayMax > b.ZarrDisplayMin)
                        {
                            rMin2 = b.ZarrDisplayMin;
                            rMax2 = (ushort)b.ZarrDisplayMax;
                        }
                    }
                    if (rMax2 <= rMin2)
                    {
                        rMin2 = 0;
                        rMax2 = ushort.MaxValue;
                    }

                    byte[] bgra = new byte[tileSizeX * tileSizeY * 4];
                    float scale = rMax2 > rMin2 ? 255f / (rMax2 - rMin2) : 1f;
                    int pixels = tileSizeX * tileSizeY;
                    int srcPixelCount = Math.Min(pixels, tileData.Length / 2);
                    for (int i = 0; i < srcPixelCount; i++)
                    {
                        int s = i * 2;
                        ushort v = (ushort)(tileData[s] | (tileData[s + 1] << 8));
                        byte g = (byte)System.Math.Clamp((v - rMin2) * scale, 0f, 255f);
                        int d = i * 4;
                        bgra[d + 0] = g;
                        bgra[d + 1] = g;
                        bgra[d + 2] = g;
                        bgra[d + 3] = 255;
                    }

                    return new Bitmap(
                        "",
                        tileSizeX,
                        tileSizeY,
                        AForge.PixelFormat.Format32bppArgb,
                        bgra,
                        tileCoord,
                        index,
                        null,
                        true,
                        true);
                }
                else if (planef.DataType == "uint8")
                {
                    PixelFormat fmt = AForge.PixelFormat.Format8bppIndexed;
                    int elementSize = 1;
                    int dstStride = tileSizeX * elementSize;
                    GetRegionDimensions(planef, actualW, actualH, out int planeW, out int planeH);
                    int srcStride = planeW * elementSize;

                    byte[] tileData = new byte[tileSizeY * dstStride];
                    int copyH = Math.Min(actualH, planeH);
                    int copyRowBytes = Math.Min(srcStride, dstStride);

                    if (copyRowBytes > 0 && copyH > 0)
                    {
                        for (int row = 0; row < copyH; row++)
                        {
                            Buffer.BlockCopy(
                                planef.Data,
                                row * srcStride,
                                tileData,
                                row * dstStride,
                                copyRowBytes);
                        }
                    }

                    Bitmap bm = new Bitmap(
                        "",
                        tileSizeX,
                        tileSizeY,
                        fmt,
                        tileData,
                    tileCoord,
                    index,
                    null,
                    true,
                    true);
                    if (returnRaw)
                        return bm;

                    int rMin2 = 0, rMax2 = 0;
                    if (b.Channels.Count > 0)
                    {
                        int chIdx = Math.Clamp(b.Coordinate.C, 0, b.Channels.Count - 1);
                        rMin2 = b.Channels[chIdx].RangeR.Min;
                        rMax2 = b.Channels[chIdx].RangeR.Max;
                    }
                    if (rMin2 >= rMax2)
                    {
                        rMin2 = 0;
                        rMax2 = byte.MaxValue;
                    }
                    return RangedRGBA(bm, rMin2, rMax2);
                }
                else
                {
                    throw new NotSupportedException(planef.DataType + " is not supported.");
                }
            }
            if (b.Tag != null)
            {
                if (b.Tag.ToString() == "OMERO")
                {
                    //This is a OMERO file we need to update it.
                    int i = 0;
                    for (int z = 0; z < b.SizeZ; z++)
                    {
                        for (int c = 0; c < b.SizeC; c++)
                        {
                            for (int t = 0; t < b.SizeT; t++)
                            {
                                if (i == index)
                                    return OMERO.GetTile(b, new ZCT(z, c, t), tilex, tiley, tileSizeX, tileSizeY, level).Result;
                                i++;
                            }
                        }
                    }
                }
            }
            if (vips && b.openSlideImage == null && b.imRead?.hasFlattenedResolutions() != false)
            {
                // Native OME-TIFF pyramids need Bio-Formats to select both
                // the resolution and the requested Z/C/T plane.
                Bitmap bmp = ExtractRegionFromTiledTiff(b, tilex, tiley, tileSizeX, tileSizeY, level);
                if (bmp != null)
                {
                    return bmp;
                }
                else
                    vips = false;
            }
            // Native OpenSlide can read an arbitrary rectangular region. Prefer it
            // for native levels so callers that request a complete level do not get
            // a single 256x256 map tile padded with black pixels.
            if (b.openSlideImage != null &&
                level >= 0 && level < b.openSlideImage.LevelCount)
            {
                double downsample = b.openSlideImage.GetLevelDownsample(level);
                long level0X = (long)Math.Round(tilex * downsample);
                long level0Y = (long)Math.Round(tiley * downsample);

                byte[] bts = b.openSlideImage.ReadRegion(level, level0X, level0Y, tileSizeX, tileSizeY);
                bts = NormalizeArgbTileBytes(bts, tileSizeX, tileSizeY);
                Bitmap bm = new Bitmap("", tileSizeX, tileSizeY, AForge.PixelFormat.Format32bppArgb, bts, new ZCT(), 0);
                return bm;
            }

            // Synthetic levels still require the level-aware tiled wrapper.
            if (b.OpenSlideBase != null)
            {
                var schemaResolution = b.OpenSlideBase.Schema.Resolutions[level];
                int sourceTileWidth = Math.Max(1, schemaResolution.TileWidth);
                int sourceTileHeight = Math.Max(1, schemaResolution.TileHeight);
                int firstColumn = Math.Max(0, tilex / sourceTileWidth);
                int firstRow = Math.Max(0, tiley / sourceTileHeight);
                int lastColumn = Math.Max(firstColumn, (tilex + Math.Max(1, tileSizeX) - 1) / sourceTileWidth);
                int lastRow = Math.Max(firstRow, (tiley + Math.Max(1, tileSizeY) - 1) / sourceTileHeight);
                byte[] regionBytes = new byte[Math.Max(0, tileSizeX * tileSizeY * 4)];

                for (int row = firstRow; row <= lastRow; row++)
                {
                    for (int column = firstColumn; column <= lastColumn; column++)
                    {
                        TileInfo tileInfo = new TileInfo
                        {
                            Index = new TileIndex(column, row, level)
                        };
                        byte[] sourceTile = b.OpenSlideBase.GetTile(tileInfo);
                        if (sourceTile == null || sourceTile.Length < sourceTileWidth * sourceTileHeight * 4)
                            continue;

                        int sourceX = column * sourceTileWidth;
                        int sourceY = row * sourceTileHeight;
                        int copyX0 = Math.Max(tilex, sourceX);
                        int copyY0 = Math.Max(tiley, sourceY);
                        int copyX1 = Math.Min(tilex + tileSizeX, sourceX + sourceTileWidth);
                        int copyY1 = Math.Min(tiley + tileSizeY, sourceY + sourceTileHeight);
                        int copyWidth = Math.Max(0, copyX1 - copyX0);
                        int copyHeight = Math.Max(0, copyY1 - copyY0);

                        for (int copyRow = 0; copyRow < copyHeight; copyRow++)
                        {
                            int sourceOffset = (((copyY0 - sourceY) + copyRow) * sourceTileWidth + (copyX0 - sourceX)) * 4;
                            int destinationOffset = (((copyY0 - tiley) + copyRow) * tileSizeX + (copyX0 - tilex)) * 4;
                            Buffer.BlockCopy(sourceTile, sourceOffset, regionBytes, destinationOffset, copyWidth * 4);
                        }
                    }
                }

                Bitmap bm = new Bitmap("", tileSizeX, tileSizeY, AForge.PixelFormat.Format32bppArgb, regionBytes, new ZCT(), 0);
                return bm;
            }
            // Fallback for OpenSlide implementations that do not expose a valid
            // native level count.
            if (b.openSlideImage != null)
            {
                double downsample = b.GetLevelDownsample(level);
                long level0X = (long)Math.Round(tilex * downsample);
                long level0Y = (long)Math.Round(tiley * downsample);

                byte[] bts = b.openSlideImage.ReadRegion(level, level0X, level0Y, tileSizeX, tileSizeY);
                bts = NormalizeArgbTileBytes(bts, tileSizeX, tileSizeY);
                Bitmap bm = new Bitmap("", tileSizeX, tileSizeY, AForge.PixelFormat.Format32bppArgb, bts, new ZCT(), 0);
                if (returnRaw)
                    return bm;
                return bm;
            }

            try
            {
                var imRead = b.imRead;
                if (imRead == null)
                    return null;

                lock (imRead)
                {
                    int sourceSeries = Math.Clamp(b.series, 0, Math.Max(0, imRead.getSeriesCount() - 1));
                    if (imRead.getSeries() != sourceSeries)
                        imRead.setSeries(sourceSeries);

                    int resolutionCount = Math.Max(1, imRead.getResolutionCount());
                    if (resolutionCount > 1)
                    {
                        // Native pyramid levels belonging to one Bio-Formats
                        // series must be selected with setResolution. Treating
                        // the level as a series index reads a different scene in
                        // formats such as ZVI and contaminates processed pyramids.
                        imRead.setResolution(Math.Clamp(level, 0, resolutionCount - 1));
                    }
                    else
                    {
                        // A few readers expose flattened pyramids as consecutive
                        // series. GetResolutions validates that those series cover
                        // the same physical field before adding them as levels.
                        int levelSeries = Math.Clamp(sourceSeries + level, 0, Math.Max(0, imRead.getSeriesCount() - 1));
                        if (imRead.getSeries() != levelSeries)
                            imRead.setSeries(levelSeries);
                        imRead.setResolution(0);
                    }
                    int SizeX = imRead.getSizeX();
                    int SizeY = imRead.getSizeY();
                    bool flat = imRead.hasFlattenedResolutions();
                    bool littleEndian = imRead.isLittleEndian();
                    bool interleaved = imRead.getRGBChannelCount() <= 1 || imRead.isInterleaved();
                    PixelFormat PixelFormat = b.Resolutions[level].PixelFormat;
                    if (tilex < 0)
                        tilex = 0;
                    if (tiley < 0)
                        tiley = 0;
                    if (tilex >= SizeX)
                        tilex = SizeX;
                    if (tiley >= SizeY)
                        tiley = SizeY;
                    int sx = tileSizeX;
                    if (tilex + tileSizeX > SizeX)
                        sx -= (tilex + tileSizeX) - (SizeX);
                    int sy = tileSizeY;
                    if (tiley + tileSizeY > SizeY)
                        sy -= (tiley + tileSizeY) - (SizeY);
                    // Some legacy flattened readers reject requests one pixel wide or high.
                    int minimumTileExtent = flat ? 2 : 1;
                    if (sx < minimumTileExtent || sy < minimumTileExtent)
                        return null;
                    byte[] bytesr = b.imRead.openBytes(index, tilex, tiley, sx, sy);
                    var raw = new Bitmap(b.file, sx, sy, PixelFormat, bytesr, new ZCT(), index, null, littleEndian, interleaved);
                    // ImageJ pyramid processing explicitly asks for the source
                    // samples. Returning RangedRGBA here silently converted a
                    // 16-bit grayscale ZVI level into display RGB before the
                    // command ran, and the converted level was then written back
                    // with the wrong pixel layout and apparent magnification.
                    if (returnRaw)
                        return raw;

                    // Bio-Formats supplies RGB samples for TIFF, while AForge's
                    // 24-bit display conversion expects BGR.
                    if (PixelFormat == AForge.PixelFormat.Format24bppRgb && imRead.getReader() is OMETiffReader)
                        raw.SwitchRedBlue();

                    if (PixelFormat == AForge.PixelFormat.Format16bppGrayScale &&
                        b.IsZarrSource)
                    {
                        b.EnsureZarrDisplayRange(bytesr, littleEndian, sx, sy);
                    }

                    int rMin3 = 0, rMax3 = 0;
                    if (PixelFormat == AForge.PixelFormat.Format16bppGrayScale &&
                        b.IsZarrSource)
                    {
                        lock (b.ZarrDisplayRangeSync)
                        {
                            rMin3 = b.ZarrDisplayMin;
                            rMax3 = b.ZarrDisplayMax;
                        }
                    }
                    else if (PixelFormat == AForge.PixelFormat.Format16bppGrayScale)
                    {
                        rMin3 = 0;
                        rMax3 = ushort.MaxValue;
                    }
                    else if (b.Channels.Count > 0)
                    {
                        int chIdx3 = Math.Clamp(index % Math.Max(1, b.Channels.Count), 0, b.Channels.Count - 1);
                        rMin3 = b.Channels[chIdx3].RangeR.Min;
                        rMax3 = b.Channels[chIdx3].RangeR.Max;
                        if (rMin3 >= rMax3)
                        {
                            rMin3 = 0;
                            rMax3 = byte.MaxValue;
                        }
                    }
                    return RangedRGBA(raw, rMin3, rMax3);
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
                return null;
            }
        }

        public Task<byte[]> GetTileBytesRaw(int index, int level, int tilex, int tiley, int tileSizeX, int tileSizeY, AForge.ZCT? coordinateOverride = null) =>
            GetTileBytesRaw(index, level, tilex, tiley, tileSizeX, tileSizeY, coordinateOverride, CancellationToken.None);

        private async Task<byte[]> GetTileBytesRaw(int index, int level, int tilex, int tiley, int tileSizeX, int tileSizeY,
            AForge.ZCT? coordinateOverride, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsZarrSource)
            {
                if (zarrReader == null)
                    zarrReader = await OmeZarrReader.OpenAsync(SourceFile, cancellationToken).ConfigureAwait(false);

                if (multiscale == null)
                {
                    var (ms, plateNode) = await ResolveMultiscaleAsync(zarrReader, SourceFile).ConfigureAwait(false);
                    multiscale = ms;
                    imagef = ms;
                    zarrPlate = plateNode;

                    if (plateNode != null && Plate == null)
                        await BuildZarrWellPlate(this, plateNode, SourceFile).ConfigureAwait(false);
                }

                List<ResolutionLevelNode> activeLevels;
                if (Type == ImageType.well && ZarrWellLevels.Count > 0)
                {
                    int fieldIndex = Math.Clamp(WellIndex, 0, ZarrWellLevels.Count - 1);
                    activeLevels = ZarrWellLevels[fieldIndex]
                        ?? ZarrWellLevels.FirstOrDefault(l => l != null)
                        ?? (levels ??= (await multiscale.OpenAllResolutionLevelsAsync(ct: cancellationToken).ConfigureAwait(false)).ToList());
                }
                else
                {
                    if (levels == null)
                        levels = (await multiscale.OpenAllResolutionLevelsAsync(ct: cancellationToken).ConfigureAwait(false)).ToList();
                    activeLevels = levels;
                }

                int pyramidLevel = Math.Clamp(level, 0, activeLevels.Count - 1);
                int levelW = GetAxisSize(activeLevels[pyramidLevel], "x");
                int levelH = GetAxisSize(activeLevels[pyramidLevel], "y");
                if (levelW == 0 || levelH == 0)
                {
                    int resLevel = Math.Clamp(pyramidLevel, 0, Resolutions.Count - 1);
                    levelW = Resolutions[resLevel].SizeX;
                    levelH = Resolutions[resLevel].SizeY;
                }

                int actualW = Math.Max(0, Math.Min(tileSizeX, levelW - tilex));
                int actualH = Math.Max(0, Math.Min(tileSizeY, levelH - tiley));
                if (actualW <= 0 || actualH <= 0)
                {
                    var pixelFormat = Resolutions[Math.Clamp(pyramidLevel, 0, Resolutions.Count - 1)].PixelFormat;
                    int emptyBytesPerPixel = Bitmap.GetPixelFormatSize(pixelFormat) / 8;
                    return new byte[tileSizeX * tileSizeY * emptyBytesPerPixel];
                }

                ZCT tileCoord = coordinateOverride ?? Coordinate;
                if (coordinateOverride == null && index >= 0 && index < Buffers.Count && Buffers[index] != null)
                    tileCoord = Buffers[index].Coordinate;

                PixelFormat levelFormat = Resolutions.Count > 0
                    ? Resolutions[Math.Clamp(pyramidLevel, 0, Resolutions.Count - 1)].PixelFormat
                    : PixelFormat.Format16bppGrayScale;
                if (cameraZarrMetadata?.SamplesPerChannel == 3 || levelFormat == PixelFormat.Format48bppRgb)
                {
                    int sampleBytes = levelFormat == PixelFormat.Format48bppRgb ? 2 : 1;
                    return await ReadZarrRgbTileAsync(activeLevels[pyramidLevel],
                        tilex, tiley, actualW, actualH, tileCoord, sampleBytes, cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                }

                var planef = await activeLevels[pyramidLevel].ReadTileAsync(
                    tilex, tiley, actualW, actualH,
                    z: tileCoord.Z,
                    c: tileCoord.C,
                    t: tileCoord.T,
                    ct: cancellationToken).ConfigureAwait(false);

                if (planef == null || planef.Data == null)
                {
                    int fallbackBytes = tileSizeX * tileSizeY *
                        ((Resolutions[Math.Clamp(pyramidLevel, 0, Resolutions.Count - 1)].PixelFormat == AForge.PixelFormat.Format16bppGrayScale) ? 2 : 1);
                    return new byte[fallbackBytes];
                }

                int bytesPerPixel = (Resolutions[Math.Clamp(pyramidLevel, 0, Resolutions.Count - 1)].PixelFormat == AForge.PixelFormat.Format16bppGrayScale) ? 2 : 1;
                GetRegionDimensions(planef, actualW, actualH, out int planeW, out int planeH);

                int copyW = actualW;
                int copyH = actualH;
                if (planeW > 0)
                    copyW = Math.Min(copyW, planeW);
                if (planeH > 0)
                    copyH = Math.Min(copyH, planeH);

                if (planeW > 0 && planeH > 0 && copyW > 0 && copyH > 0)
                {
                    int srcStride = planeW * bytesPerPixel;
                    int dstStride = copyW * bytesPerPixel;
                    byte[] cropped = new byte[copyW * copyH * bytesPerPixel];
                    int copyRowBytes = Math.Min(dstStride, srcStride);
                    for (int row = 0; row < copyH; row++)
                    {
                        int srcRow = row * srcStride;
                        int dstRow = row * dstStride;
                        if (srcRow >= planef.Data.Length)
                            break;
                        Buffer.BlockCopy(
                            planef.Data,
                            srcRow,
                            cropped,
                            dstRow,
                            Math.Min(copyRowBytes, planef.Data.Length - srcRow));
                    }

                    return cropped;
                }

                return planef.Data;
            }

            // An OME-TIFF preview buffer belongs to the base level. Read from the
            // selected pyramid level before considering in-memory or flattened sources.
            if (!useInMemoryBuffersAsSource && isPyramidal && imRead != null && !imRead.hasFlattenedResolutions())
            {
                using var pyramidTile = await GetTile(index, level, tilex, tiley, tileSizeX, tileSizeY,
                    coordinateOverride, true).ConfigureAwait(false);
                return pyramidTile?.Bytes;
            }

            // Processed ImageJ levels are ordinary in-memory BioImages. Read the
            // requested rectangle directly from their buffers before falling back
            // to an original file reader; otherwise SavePyramidalZarr receives no
            // pixels and writes an all-zero pyramid.
            byte[] bufferedTile = TryGetRawTileFromBuffer(
                index, tilex, tiley, tileSizeX, tileSizeY);
            if (bufferedTile != null)
                return bufferedTile;

            if (imRead != null)
            {
                lock (imRead)
                {
                    if (imRead.getSeries() != level)
                        imRead.setSeries(level);

                    int sizeX = imRead.getSizeX();
                    int sizeY = imRead.getSizeY();
                    if (tilex < 0) tilex = 0;
                    if (tiley < 0) tiley = 0;
                    if (tilex >= sizeX) tilex = sizeX;
                    if (tiley >= sizeY) tiley = sizeY;

                    int sx = tileSizeX;
                    if (tilex + tileSizeX > sizeX)
                        sx -= (tilex + tileSizeX) - sizeX;
                    int sy = tileSizeY;
                    if (tiley + tileSizeY > sizeY)
                        sy -= (tiley + tileSizeY) - sizeY;

                    if (sx <= 0 || sy <= 0)
                        return Array.Empty<byte>();

                    return imRead.openBytes(index, tilex, tiley, sx, sy);
                }
            }

            using Bitmap tile = await GetTile(index, level, tilex, tiley, tileSizeX, tileSizeY, coordinateOverride, true).ConfigureAwait(false);
            return tile?.Bytes;
        }

        private static void GetRegionDimensions(RegionResult region, int fallbackWidth, int fallbackHeight, out int width, out int height)
        {
            width = Math.Max(1, fallbackWidth);
            height = Math.Max(1, fallbackHeight);

            if (region?.Shape == null || region.Shape.Length == 0)
                return;

            if (region.Axes != null && region.Axes.Length == region.Shape.Length)
            {
                for (int i = 0; i < region.Axes.Length; i++)
                {
                    string axisName = region.Axes[i].Name?.ToLowerInvariant() ?? string.Empty;
                    if (axisName == "x")
                        width = (int)Math.Max(1, region.Shape[i]);
                    else if (axisName == "y")
                        height = (int)Math.Max(1, region.Shape[i]);
                }
                return;
            }

            if (region.Shape.Length >= 2)
            {
                width = (int)Math.Max(1, region.Shape[^1]);
                height = (int)Math.Max(1, region.Shape[^2]);
            }
        }

        private static void SwapBytePairsInPlace(byte[] data)
        {
            if (data == null)
                return;

            for (int i = 0; i + 1 < data.Length; i += 2)
            {
                byte b0 = data[i];
                data[i] = data[i + 1];
                data[i + 1] = b0;
            }
        }

        private byte[]? TryGetRawTileFromBuffer(int index, int tilex, int tiley, int sx, int sy)
        {
            if (index < 0 || index >= Buffers.Count)
                return null;

            Bitmap buffer = Buffers[index];
            if (buffer == null || buffer.Bytes == null || buffer.Bytes.Length == 0)
                return null;

            int bytesPerPixel = GetBytesPerPixel(buffer.PixelFormat);
            if (bytesPerPixel <= 0)
                return null;

            if (tilex < 0 || tiley < 0 || sx <= 0 || sy <= 0)
                return null;
            if (tilex + sx > buffer.SizeX || tiley + sy > buffer.SizeY)
                return null;

            int rowBytes = sx * bytesPerPixel;
            int srcStride = buffer.Stride > 0 ? buffer.Stride : buffer.SizeX * bytesPerPixel;
            int dstBytes = rowBytes * sy;
            var output = new byte[dstBytes];

            for (int row = 0; row < sy; row++)
            {
                int srcOffset = (tiley + row) * srcStride + tilex * bytesPerPixel;
                int dstOffset = row * rowBytes;
                Buffer.BlockCopy(buffer.Bytes, srcOffset, output, dstOffset, rowBytes);
            }

            if (!buffer.LittleEndian && (buffer.PixelFormat == PixelFormat.Format16bppGrayScale || buffer.PixelFormat == PixelFormat.Format48bppRgb))
                SwapBytePairsInPlace(output);

            return output;
        }

        private static int GetBytesPerPixel(PixelFormat format)
        {
            return format switch
            {
                PixelFormat.Format8bppIndexed => 1,
                PixelFormat.Format16bppGrayScale => 2,
                PixelFormat.Format24bppRgb => 3,
                PixelFormat.Format32bppArgb => 4,
                PixelFormat.Format32bppPArgb => 4,
                PixelFormat.Format32bppRgb => 4,
                PixelFormat.Format48bppRgb => 6,
                PixelFormat.Format64bppArgb => 8,
                PixelFormat.Format64bppPArgb => 8,
                _ => 1
            };
        }

        private static byte[] NormalizeArgbTileBytes(byte[] bytes, int width, int height)
        {
            int expectedLength = Math.Max(0, width) * Math.Max(0, height) * 4;
            if (expectedLength == 0)
                return Array.Empty<byte>();

            if (bytes == null || bytes.Length == 0)
            {
                byte[] opaqueBlank = new byte[expectedLength];
                for (int i = 3; i < opaqueBlank.Length; i += 4)
                    opaqueBlank[i] = 255;
                return opaqueBlank;
            }

            if (bytes.Length == expectedLength)
                return bytes;

            byte[] normalized = new byte[expectedLength];
            Buffer.BlockCopy(bytes, 0, normalized, 0, Math.Min(bytes.Length, normalized.Length));

            for (int i = 3; i < normalized.Length; i += 4)
            {
                if (normalized[i] == 0)
                    normalized[i] = 255;
            }

            return normalized;
        }

        private static ushort SnapUsedBitCeiling(ushort value)
        {
            if (value == 0)
                return 0;

            uint ceiling = 1;
            while (ceiling - 1 < value && ceiling < (1u << 16))
                ceiling <<= 1;

            return (ushort)Math.Min(ushort.MaxValue, ceiling - 1);
        }

        private static bool TrySeedZarrDisplayRange(byte[] bytes, bool littleEndian, int width, int height, out ushort displayMin, out ushort displayMax)
        {
            displayMin = 0;
            displayMax = 0;

            if (bytes == null || bytes.Length < 2 || width <= 0 || height <= 0)
                return false;

            int valueCount = Math.Min(width * height, bytes.Length / 2);
            if (valueCount <= 0)
                return false;

            ushort rawMax = 0;

            for (int valueIndex = 0; valueIndex < valueCount; valueIndex++)
            {
                int offset = valueIndex * 2;
                if (offset + 1 >= bytes.Length)
                    break;

                ushort value = littleEndian
                    ? (ushort)(bytes[offset] | (bytes[offset + 1] << 8))
                    : (ushort)((bytes[offset] << 8) | bytes[offset + 1]);
                if (value > rawMax) rawMax = value;
            }

            if (rawMax == 0)
                return false;

            displayMin = 0;
            displayMax = SnapUsedBitCeiling(rawMax);
            return true;
        }

        internal void EnsureZarrDisplayRange(byte[] bytes, bool littleEndian, int width, int height)
        {
            if (bytes == null || bytes.Length < 2 || width <= 0 || height <= 0)
                return;

            lock (ZarrDisplayRangeSync)
            {
                if (ZarrDisplayMax > ZarrDisplayMin)
                    return;

                if (TrySeedZarrDisplayRange(bytes, littleEndian, width, height, out ushort displayMin, out ushort displayMax))
                {
                    ZarrDisplayMin = displayMin;
                    ZarrDisplayMax = displayMax;
                }
                else
                {
                    ZarrDisplayMin = 0;
                    ZarrDisplayMax = ushort.MaxValue;
                }
            }
        }
        private bool IsEmpty(byte[] bts)
        {
            for (int i = 0; i < bts.Length; i++)
            {
                if (bts[i] > 0)
                    return false;
            }
            return true;
        }
        public BioImage GetRegion(int x, int y, int w, int h)
        {
            string id = System.IO.Path.GetFileNameWithoutExtension(Filename);
            id.Replace(".ome", "");
            BioImage bm = Copy();
            bm.ID = id + ".ome.tif";
            bm.Filename = id + ".ome.tif";
            bm.Volume = new VolumeD(new Point3D(StageSizeX + (PhysicalSizeX * PyramidalOrigin.X), StageSizeY + (PhysicalSizeY * PyramidalOrigin.Y), StageSizeZ),
                new Point3D(w * PhysicalSizeX, h * PhysicalSizeY, SizeZ * PhysicalSizeZ));
            bm.Resolutions.Add(new Resolution(w, h, bm.Buffers[0].PixelFormat, PhysicalSizeX, PhysicalSizeY, PhysicalSizeZ, StageSizeX, StageSizeY, StageSizeZ));
            bm.Resolutions.RemoveAt(0);
            Recorder.AddLine("BioLib.Images.GetImage(\"" + bm.ID + "\").GetRegion(" + x + "," + y + "," + w + "," + h + ");", false);
            return bm;
        }
        /// This function sets the minimum and maximum values of the image to the minimum and maximum
        /// values of the stack
        /// 
        /// @param bit16 true = 16 bit, false = 8 bit
        public void StackThreshold(bool bit16)
        {
            try
            {
                if (bit16)
                {
                    for (int ch = 0; ch < Channels.Count; ch++)
                    {
                        for (int i = 0; i < Channels[ch].range.Length; i++)
                        {
                            Channels[ch].range[i].Min = (int)Channels[ch].stats[i].StackMin;
                            Channels[ch].range[i].Max = (int)Channels[ch].stats[i].StackMax;
                        }
                        Channels[ch].BitsPerPixel = 16;
                    }
                }
                else
                {
                    for (int ch = 0; ch < Channels.Count; ch++)
                    {
                        for (int i = 0; i < Channels[ch].range.Length; i++)
                        {
                            Channels[ch].range[i].Min = (int)Channels[ch].stats[i].StackMin;
                            Channels[ch].range[i].Max = (int)Channels[ch].stats[i].StackMax;
                        }
                        Channels[ch].BitsPerPixel = 8;
                    }
                }
            }
            catch (Exception e)
            {

            }
            Recorder.AddLine("BioLib.Images.GetImage(\"" + id + "\").StackThreshold(" + bit16.ToString().ToLower() + ");", true);
        }
        /// > If the number is less than or equal to 255, then it's 8 bits. If it's less than or equal
        /// to 512, then it's 9 bits. If it's less than or equal to 1023, then it's 10 bits. If it's
        /// less than or equal to 2047, then it's 11 bits. If it's less than or equal to 4095, then it's
        /// 12 bits. If it's less than or equal to 8191, then it's 13 bits. If it's less than or equal
        /// to 16383, then it's 14 bits. If it's less than or equal to 32767, then it's 15 bits. If it's
        /// less than or equal to 65535, then it's 16 bits
        /// 
        /// @param bt The number of bits per pixel.
        /// 
        /// @return The number of bits per pixel.
        public static int GetBitsPerPixel(int bt)
        {
            if (bt <= 255)
                return 8;
            if (bt <= 512)
                return 9;
            else if (bt <= 1023)
                return 10;
            else if (bt <= 2047)
                return 11;
            else if (bt <= 4095)
                return 12;
            else if (bt <= 8191)
                return 13;
            else if (bt <= 16383)
                return 14;
            else if (bt <= 32767)
                return 15;
            else
                return 16;
        }
        /// It returns the maximum value of a bit.
        /// 
        /// @param bt bit depth
        /// 
        /// @return The maximum value of a bit.
        public static int GetBitMaxValue(int bt)
        {
            if (bt == 8)
                return 255;
            if (bt == 9)
                return 512;
            else if (bt == 10)
                return 1023;
            else if (bt == 11)
                return 2047;
            else if (bt == 12)
                return 4095;
            else if (bt == 13)
                return 8191;
            else if (bt == 14)
                return 16383;
            else if (bt == 15)
                return 32767;
            else
                return 65535;
        }
        private static int GetSourceRowStride(byte[] data, int height, int expectedRowBytes)
        {
            if (height > 0 && data != null && data.Length % height == 0)
            {
                int stride = data.Length / height;
                if (stride >= expectedRowBytes)
                    return stride;
            }

            return expectedRowBytes;
        }
        /// <summary>
        /// The function takes a list of points in stage space and converts them to image space using
        /// the provided stage and physical size parameters.
        /// </summary>
        /// <param name="p">A list of PointD objects representing points in stage space.</param>
        /// <param name="stageSizeX">The width of the stage or canvas in pixels.</param>
        /// <param name="stageSizeY">The stageSizeY parameter represents the size of the stage or canvas
        /// in the Y-axis direction. It is used to calculate the Y-coordinate of each point in the p
        /// list in image space.</param>
        /// <param name="physicalSizeX">The physical size of the X-axis in the image space.</param>
        /// <param name="physicalSizeY">The physical size of the Y-axis in the coordinate system of the
        /// stage or image.</param>
        /// <returns>
        /// The method is returning an array of PointD objects.
        /// </returns>
        public static PointD[] ToImageSpace(List<PointD> p, double stageSizeX, double stageSizeY, double physicalSizeX, double physicalSizeY)
        {
            PointD[] ps = new PointD[p.Count];
            for (int i = 0; i < p.Count; i++)
            {
                PointD pp = new PointD();
                pp.X = ((p[i].X - stageSizeX) / physicalSizeX);
                pp.Y = ((p[i].Y - stageSizeY) / physicalSizeY);
                ps[i] = pp;
            }
            return ps;
        }
        /// If the bits per pixel is 8, then the pixel format is either 8bppIndexed, 24bppRgb, or
        /// 32bppArgb. If the bits per pixel is 16, then the pixel format is either 16bppGrayScale or
        /// 48bppRgb
        /// 
        /// @param rgbChannelCount The number of channels in the image. For example, a grayscale image
        /// has 1 channel, a color image has 3 channels (red, green, blue).
        /// @param bitsPerPixel 8 or 16
        /// 
        /// @return The PixelFormat of the image.
        public static PixelFormat GetPixelFormat(int rgbChannelCount, int bitsPerPixel)
        {
            if (bitsPerPixel == 8)
            {
                if (rgbChannelCount == 1)
                    return PixelFormat.Format8bppIndexed;
                else if (rgbChannelCount == 3)
                    return PixelFormat.Format24bppRgb;
                else if (rgbChannelCount == 4)
                    return PixelFormat.Format32bppArgb;
            }
            else
            {
                if (rgbChannelCount == 1)
                    return PixelFormat.Format16bppGrayScale;
                if (rgbChannelCount == 3)
                    return PixelFormat.Format48bppRgb;
            }
            throw new NotSupportedException("Not supported pixel format.");
        }
        /// The function returns the appropriate PixelFormat based on the number of RGB channels and the
        /// pixel type.
        /// 
        /// @param rgbChannelCount The `rgbChannelCount` parameter represents the number of channels in
        /// the RGB color model. It can have a value of either 1 (for grayscale images) or 3 (for RGB
        /// color images).
        /// @param px The parameter "px" is of type ome.xml.model.enums.PixelType. It represents the
        /// pixel type of the image, such as INT8, UINT8, INT16, or UINT16.
        /// 
        /// @return The method returns a PixelFormat value based on the input parameters.
        public static PixelFormat GetPixelFormat(int rgbChannelCount, ome.xml.model.enums.PixelType px)
        {
            if (rgbChannelCount == 1)
            {
                if (px == ome.xml.model.enums.PixelType.INT8 || px == ome.xml.model.enums.PixelType.UINT8)
                    return PixelFormat.Format8bppIndexed;
                else if (px == ome.xml.model.enums.PixelType.INT16 || px == ome.xml.model.enums.PixelType.UINT16)
                    return PixelFormat.Format16bppGrayScale;
                else if (px == ome.xml.model.enums.PixelType.FLOAT)
                    return PixelFormat.Float;
            }
            else if (rgbChannelCount == 3)
            {
                if (px == ome.xml.model.enums.PixelType.INT8 || px == ome.xml.model.enums.PixelType.UINT8)
                    return PixelFormat.Format24bppRgb;
                else if (px == ome.xml.model.enums.PixelType.INT16 || px == ome.xml.model.enums.PixelType.UINT16)
                    return PixelFormat.Format48bppRgb;
            }
            else
                return PixelFormat.Format32bppArgb;
            throw new InvalidDataException("RGBChannels Count of " + rgbChannelCount + " not supported.");
        }
        /// It opens a file, checks if it's tiled, if it is, it opens it as a tiled image, if not, it
        /// opens it as a normal image
        /// 
        /// @param file the file path
        /// @param tab open in new tab
        /// @param addToImages add to images list.
        /// @return An array of BioImage objects.
        public static BioImage[] OpenOMESeries(string file, bool tab, bool addToImages)
        {
            EnsureBioFormatsInitialized();
            int count;
            try
            {
                Status = "Opening OME Image: " + file;
                count = GetSeriesCount(file);
            }
            catch (Exception)
            {
                return null;
            }
            BioImage[] bs = new BioImage[count];
            for (int i = 0; i < count; i++)
            {
                bs[i] = OpenOME(file, i, tab, addToImages, false, 0, 0, 0, 0);
                if (bs[i] == null)
                    return null;
            }
            Recorder.Record($"BioImage.OpenOMESeries(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {tab.ToString().ToLowerInvariant()}, {addToImages.ToString().ToLowerInvariant()});");
            return bs;
        }
        /// It opens a file in a new thread.
        /// 
        /// @param file The file to open
        public static async Task OpenAsync(string file, bool OME, bool newtab, bool images, int series)
        {
            openfile = file;
            omes = OME;
            tab = newtab;
            add = images;
            serie = series;
            await Task.Run(OpenThread);
        }
        /// It opens a file asynchronously
        /// 
        /// @param files The file(s) to open.
        public static async Task OpenAsync(string[] files, bool OME, bool tab, bool images)
        {
            foreach (string file in files)
            {
                await OpenAsync(file, OME, tab, images, 0);
            }
        }
        public static void Open(string file)
        {
            OpenFile(file, true).Wait();
        }
        /// It opens a file
        /// 
        /// @param file The file to open.
        public static void Open(string file, int z = 0, int c = 0, int t = 0)
        {
            OpenFile(file, true).Wait();
        }
        /// It opens a file
        /// 
        /// @param files The files to open.
        public static void Open(string[] files, ZCT coord)
        {
            foreach (string file in files)
            {
                Open(file, coord.Z, coord.C, coord.T);
            }
        }
        /// It takes a list of files, opens them, and then combines them into a single BioImage object
        /// 
        /// @param files an array of file paths
        /// 
        /// @return A BioImage object.
        public static BioImage ImagesToStack(string[] files, bool tab)
        {
            BioImage[] bs = new BioImage[files.Length];
            int z = 0;
            int c = 0;
            int t = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string str = Path.GetFileNameWithoutExtension(files[i]);
                str = str.Replace(".ome", "");
                string[] st = str.Split('_');
                if (st.Length > 3)
                {
                    z = int.Parse(st[1].Replace("Z", ""));
                    c = int.Parse(st[2].Replace("C", ""));
                    t = int.Parse(st[3].Replace("T", ""));
                }
                if (i == 0)
                    bs[0] = OpenOME(files[i], tab);
                else
                {
                    bs[i] = OpenFileAsync(files[i], 0, tab, false).Result;
                }
            }
            BioImage b = BioImage.CopyInfo(bs[0], true, true);
            for (int i = 0; i < files.Length; i++)
            {
                for (int bc = 0; bc < bs[i].Buffers.Count; bc++)
                {
                    b.Buffers.Add(bs[i].Buffers[bc]);
                }
            }
            b.UpdateCoords(z + 1, c + 1, t + 1);
            b.Volume = new VolumeD(bs[0].Volume.Location, new Point3D(bs[0].SizeX * bs[0].PhysicalSizeX, bs[0].SizeY * bs[0].PhysicalSizeY, (z + 1) * bs[0].PhysicalSizeZ));
            Recorder.Record($"BioImage.ImagesToStack(new string[] {{ {string.Join(", ", files.Select(file => $"\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\""))} }}, {tab.ToString().ToLowerInvariant()});");
            return b;
        }
        /// The function takes a BioImage object, opens the file, and returns a updated BioImage object
        /// 
        /// @param BioImage This is the class that contains the image data.
        public static void Update(BioImage b)
        {
            b = OpenFile(b.file,b.Coordinate).Result;
        }

        private bool TryGetTile(int level, int tileX, int tileY, out SKBitmap bitmap)
        {
            var key = (level, tileX, tileY);

            lock (tileLock)
            {
                if (tileCache.TryGetValue(key, out bitmap))
                    return true;
            }

            // Opportunistic request
            RequestTile(level, tileX, tileY);

            bitmap = null;
            return false;
        }

        private double prev = 0;
        /// <summary>
        /// Updates the Buffers based on current pyramidal origin and resolution.
        /// </summary>
        public async Task UpdateBuffersPyramidal(int level)
        {
            try
            {
                if (Type != ImageType.pyramidal)
                    return;
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i].Dispose();
                }
                Buffers.Clear();
                for (int z = 0; z < SizeZ; z++)
                {
                    for (int c = 0; c < SizeC; c++)
                    {
                        for (int t = 0; t < SizeT; t++)
                        {
                            ZCT co = new ZCT(z, c, t);
                            if (openSlideImage != null)
                            {
                            startos:
                                double minX = PyramidalOrigin.X * Resolution;
                                double worldY = -PyramidalOrigin.Y * Resolution;  // Top of viewport in world coords (negative)
                                double width = PyramidalSize.Width * Resolution;
                                double height = PyramidalSize.Height * Resolution;
                                // In OSM, extent goes from bottom-Y to top-Y, so:
                                var extent = new Extent(minX, worldY - height, minX + width, worldY);
                                var slicep = new OpenSlideGTK.SliceParame();
                                slicep.DstPixelWidth = PyramidalSize.Width;
                                slicep.DstPixelHeight = PyramidalSize.Height;
                                slicep.Quality = 100;
                                var sliceInfo = new OpenSlideGTK.SliceInfo
                                {
                                    Extent = extent,
                                    Resolution = Resolution, 
                                    Parame = slicep,
                                };
                                byte[] bts = await openslideBase.GetSliceAsync(sliceInfo, level, Coordinate);
                                if (bts == null)
                                {
                                    pyramidalOrigin = new PointD(0, 0);
                                    resolution = this.OpenSlideBase.Schema.Resolutions.Last().Value.UnitsPerPixel;
                                    goto startos;
                                }
                                Bitmap bmp = new Bitmap((int)Math.Round(OpenSlideBase.destExtent.Width), (int)Math.Round(OpenSlideBase.destExtent.Height), PixelFormat.Format32bppArgb, bts, co, "");
                                Buffers.Add(bmp);
                            }
                            else
                            {
                            start:
                                double minX = PyramidalOrigin.X;
                                double minY = PyramidalOrigin.Y;
                                double width = PyramidalSize.Width * Resolution;
                                double height = PyramidalSize.Height * Resolution;
                                double maxX = minX + width;
                                double maxY = minY + height;
                                var extent = new Extent(minX, minY, maxX, maxY);
                                var slicep = new SliceParame();
                                slicep.DstPixelWidth = PyramidalSize.Width;
                                slicep.DstPixelHeight = PyramidalSize.Height;
                                slicep.Quality = 100;
                                var sliceInfo = new SliceInfo
                                {
                                    Extent = extent,
                                    Resolution = resolution,
                                    Coordinate = co,
                                    Parame = slicep,
                                };
                                byte[] bts = await SlideBase.GetSlice(sliceInfo, PyramidalOrigin, PyramidalSize);
                                if (bts == null)
                                {
                                    pyramidalOrigin = new PointD(0, 0);
                                    resolution = this.OpenSlideBase.Schema.Resolutions.Last().Value.UnitsPerPixel;
                                    goto start;
                                }
                                //SlideBase.SetSliceInfo(level, this.Resolutions[0].PixelFormat, Coordinate);
                                Bitmap bmp = new Bitmap((int)Math.Round(SlideBase.destExtent.Width), (int)Math.Round(SlideBase.destExtent.Height), PixelFormat.Format32bppArgb, bts, co, "");
                                Buffers.Add(bmp);
                            }
                        }
                    }
                }
                BioImage.AutoThreshold(this, false);
                if (bitsPerPixel > 8)
                    StackThreshold(true);
                else
                    StackThreshold(false);
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }
        }
        
        // ============================================================================
        // OPTIMIZATION 2: Adaptive tile batching based on viewport size
        // ============================================================================

        private int GetOptimalBatchSize()
        {
            // Small viewport (< 800x600): fetch all tiles at once
            if (PyramidalSize.Width < 800 && PyramidalSize.Height < 600)
                return 100;

            // Medium viewport (< 1920x1080): moderate batching
            if (PyramidalSize.Width < 1920 && PyramidalSize.Height < 1080)
                return 50;

            // Large viewport (fullscreen): aggressive batching
            // Process visible center tiles first, then outer tiles
            return 25;
        }

        // ============================================================================
        // OPTIMIZATION 4: Smarter pyramid level selection
        // ============================================================================

        private int GetOptimalPyramidLevel()
        {
            // This should use your existing TileUtil.GetLevel() logic
            // but with awareness of viewport size
            // For small viewports, can use higher detail levels
            // For large viewports, might need to drop to lower detail to maintain performance

            if (OpenSlideBase == null)
            {
                level = TileUtil.GetLevel(SlideBase.Schema.Resolutions, Resolution);
                // Adaptive level adjustment based on viewport size
                if (PyramidalSize.Width > 2560 || PyramidalSize.Height > 1440)
                {
                    // 4K or larger - consider dropping one level for performance
                    level = Math.Min(level + 1, SlideBase.Schema.Resolutions.Count - 1);
                }
            }
            else
            {
                level = TileUtil.GetLevel(OpenSlideBase.Schema.Resolutions, Resolution);
                // Adaptive level adjustment based on viewport size
                if (PyramidalSize.Width > 2560 || PyramidalSize.Height > 1440)
                {
                    // 4K or larger - consider dropping one level for performance
                    level = Math.Min(level + 1, OpenSlideBase.Schema.Resolutions.Count - 1);
                }
            }
            return level;
        }

        // ============================================================================
        // OPTIMIZATION 5: Tile cache warm-up prediction
        // ============================================================================

        /// <summary>
        /// Predictive prefetching - guess where user will pan and warm cache
        /// </summary>
        private void WarmCacheForLikelyPan(PointD currentOrigin, PointD previousOrigin)
        {
            // Calculate pan direction
            double dx = currentOrigin.X - previousOrigin.X;
            double dy = currentOrigin.Y - previousOrigin.Y;

            // If panning significantly, prefetch tiles in that direction
            double panThreshold = 10.0;  // pixels
            if (Math.Abs(dx) > panThreshold || Math.Abs(dy) > panThreshold)
            {
                // Normalize direction
                double length = Math.Sqrt(dx * dx + dy * dy);
                double dirX = dx / length;
                double dirY = dy / length;

                // Prefetch tiles in pan direction (fire and forget)
                Task.Run(() => {
                    PrefetchTilesInDirection(dirX, dirY);
                });
            }
        }

        // ============================================================================
        // HELPER METHODS
        // ============================================================================

        private Extent CalculateVisibleExtent(PointD origin, double width, double height, int level)
        {
            // Convert viewport to world coordinates at current level
            double minX = origin.X;
            double minY = origin.Y;
            double maxX = origin.X + width;
            double maxY = origin.Y + height;

            return new Extent(minX, minY, maxX, maxY);
        }

        private Extent ExpandExtent(Extent extent, double factor)
        {
            double width = extent.Width;
            double height = extent.Height;
            double extraWidth = width * (factor - 1.0) / 2.0;
            double extraHeight = height * (factor - 1.0) / 2.0;

            return new Extent(
                extent.MinX - extraWidth,
                extent.MinY - extraHeight,
                extent.MaxX + extraWidth,
                extent.MaxY + extraHeight
            );
        }

        private List<TileInfo> GetTilesForExtent(Extent extent, int level)
        {
            // Use BruTile's GetTileInfos with the specific extent
            ITileSchema schema = null;
            if (OpenSlideBase == null)
            {
                schema = SlideBase.Schema;
                var ex = extent.WorldToPixelInvertedY(schema.Resolutions[level].UnitsPerPixel);
                return schema.GetTileInfos(ex, level).ToList();
            }
            else
            {
                schema = OpenSlideBase.Schema;
                var ex = extent.WorldToPixelInvertedY(schema.Resolutions[level].UnitsPerPixel);
                return schema.GetTileInfos(ex, level).ToList();
            }
        }

        private async Task<byte[]> FetchSingleTileAsync(TileInfo tile, int level)
        {
            try
            {
                TileInfo tf = new TileInfo();
                tf.Index = new TileIndex(tile.Index.Col, tile.Index.Row, level);
                byte[] tileData;
                if (OpenSlideBase != null)
                   tileData = OpenSlideBase.GetTile(tf);
                else
                   tileData = SlideBase.GetTile(tf, Coordinate);
                // Process tile data...
                return tileData;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching tile: {ex.Message}");
            }
            return null;
        }
        private void PrefetchTilesInDirection(double dirX, double dirY)
        {
            if (!this.isPyramidal)
                return;

            var res = this.OpenSlideBase.Schema.Resolutions[Level];

            int tileW = res.TileWidth;
            int tileH = res.TileHeight;

            // Normalize direction
            double len = Math.Sqrt(dirX * dirX + dirY * dirY);
            if (len < 1e-6)
                return;

            dirX /= len;
            dirY /= len;

            const double prefetchDistancePx = 300;

            // Viewport in base-resolution pixels
            double viewW = this.PyramidalSize.Width * Resolution;
            double viewH = this.PyramidalSize.Height * Resolution;

            double viewX = PyramidalOrigin.X;
            double viewY = PyramidalOrigin.Y;

            // Predict future viewport
            double futureX = viewX + dirX * prefetchDistancePx * Resolution;
            double futureY = viewY + dirY * prefetchDistancePx * Resolution;

            // Union of current + future viewport
            double minX = Math.Min(viewX, futureX);
            double minY = Math.Min(viewY, futureY);
            double maxX = Math.Max(viewX + viewW, futureX + viewW);
            double maxY = Math.Max(viewY + viewH, futureY + viewH);

            // Tile indices
            int tileMinX = (int)Math.Floor(minX / tileW);
            int tileMinY = (int)Math.Floor(minY / tileH);
            int tileMaxX = (int)Math.Floor(maxX / tileW);
            int tileMaxY = (int)Math.Floor(maxY / tileH);

            // Clamp to image bounds
            int maxTileX = (int)Math.Ceiling(this.SizeX / (double)tileW) - 1;
            int maxTileY = (int)Math.Ceiling(this.SizeY / (double)tileH) - 1;

            tileMinX = Math.Max(0, tileMinX);
            tileMinY = Math.Max(0, tileMinY);
            tileMaxX = Math.Min(maxTileX, tileMaxX);
            tileMaxY = Math.Min(maxTileY, tileMaxY);

            // Prefetch tiles
            for (int ty = tileMinY; ty <= tileMaxY; ty++)
            {
                for (int tx = tileMinX; tx <= tileMaxX; tx++)
                {
                    //GetTile(this, 0, Level, tx, ty, tileW, tileH);
                    RequestTile(Level, tx, ty);
                }
            }
        }
        // Tile cache: key = (level, tx, ty)
        private readonly Dictionary<(int, int, int), SKBitmap> tileCache =
            new Dictionary<(int, int, int), SKBitmap>();

        // In-flight requests to avoid duplicates
        private readonly HashSet<(int, int, int)> tileRequestsInFlight =
            new HashSet<(int, int, int)>();

        private readonly object tileLock = new object();

        private static SKImage Convert24bppBitmapToSKImage(Bitmap sourceBitmap)
        {
            int width = sourceBitmap.Width;
            int height = sourceBitmap.Height;

            SKBitmap skBitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);

            BitmapData bitmapData = sourceBitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, sourceBitmap.PixelFormat);

            unsafe
            {
                byte* sourcePtr = (byte*)bitmapData.Scan0.ToPointer();
                byte* destPtr = (byte*)skBitmap.GetPixels().ToPointer();
                int srcStride = bitmapData.Stride;
                int dstStride = skBitmap.RowBytes;

                for (int y = 0; y < height; y++)
                {
                    byte* srcRow = sourcePtr + (y * srcStride);
                    byte* dstRow = destPtr + (y * dstStride);

                    for (int x = 0; x < width; x++)
                    {
                        int src = x * 3;
                        int dst = x * 4;
                        dstRow[dst + 0] = srcRow[src + 0]; // Blue
                        dstRow[dst + 1] = srcRow[src + 1]; // Green
                        dstRow[dst + 2] = srcRow[src + 2]; // Red
                        dstRow[dst + 3] = 255;             // Alpha (fully opaque)
                    }
                }
            }

            sourceBitmap.UnlockBits(bitmapData);

            return SKImage.FromBitmap(skBitmap);
        }
        private static SKImage Convert32bppBitmapToSKImage(Bitmap sourceBitmap)
        {
            if (sourceBitmap.PixelFormat != PixelFormat.Format32bppArgb &&
                sourceBitmap.PixelFormat != PixelFormat.Format32bppPArgb)
                throw new ArgumentException("Bitmap must be 32bpp ARGB or PARGB");

            int width = sourceBitmap.Width;
            int height = sourceBitmap.Height;

            var skBitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);

            BitmapData bitmapData = sourceBitmap.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                sourceBitmap.PixelFormat);

            unsafe
            {
                byte* srcBase = (byte*)bitmapData.Scan0.ToPointer();
                byte* dstBase = (byte*)skBitmap.GetPixels().ToPointer();

                int srcStride = bitmapData.Stride;
                int dstStride = skBitmap.RowBytes;
                int rowBytes = width * 4;

                for (int y = 0; y < height; y++)
                {
                    Buffer.MemoryCopy(
                        srcBase + y * srcStride,
                        dstBase + y * dstStride,
                        dstStride,
                        rowBytes);
                }
            }

            sourceBitmap.UnlockBits(bitmapData);

            return SKImage.FromBitmap(skBitmap);
        }
        private static SKImage Convert8bppBitmapToSKImage(Bitmap sourceBitmap)
        {
            // Ensure the input bitmap is 8bpp indexed
            if (sourceBitmap.PixelFormat != PixelFormat.Format8bppIndexed)
                throw new ArgumentException("Bitmap must be 8bpp indexed.", nameof(sourceBitmap));

            // Lock the bitmap for reading pixel data
            BitmapData bitmapData = sourceBitmap.LockBits(
                new Rectangle(0, 0, sourceBitmap.Width, sourceBitmap.Height),
                ImageLockMode.ReadOnly,
                sourceBitmap.PixelFormat);

            try
            {

                // Read the pixel data
                int dataSize = bitmapData.Stride * bitmapData.Height;
                byte[] pixelData = new byte[dataSize];
                Marshal.Copy(bitmapData.Scan0, pixelData, 0, dataSize);

                // Create an SKBitmap with the same dimensions as the input bitmap
                using (var skBitmap = new SKBitmap(sourceBitmap.Width, sourceBitmap.Height, SKColorType.Gray8, SKAlphaType.Premul))
                {
                    // Copy the pixel data into the SKBitmap
                    var skBitmapPixels = skBitmap.GetPixelSpan();
                    for (int y = 0; y < skBitmap.Height; y++)
                    {
                        int srcOffset = y * bitmapData.Stride;
                        int destOffset = y * skBitmap.Width;

                        for (int x = 0; x < skBitmap.Width; x++)
                        {
                            skBitmapPixels[destOffset + x] = pixelData[srcOffset + x];
                        }
                    }

                    // Create an SKImage from the SKBitmap
                    return SKImage.FromBitmap(skBitmap);
                }
            }
            finally
            {
                // Unlock the bitmap
                sourceBitmap.UnlockBits(bitmapData);
            }
        }
        /// <summary>
        /// Converts a 16-bit (gray or 48bpp RGB) bitmap to an SKImage, mapping the
        /// supplied per-channel min/max values to the 0-255 display range.
        /// This is the correct path for microscopy data which rarely uses the full
        /// 0-65535 range (e.g. 12-bit cameras top out at 4095).
        /// </summary>
        public static SKImage Convert16bppBitmapToSKImage(Bitmap sourceBitmap,
            int rMin = 0, int rMax = ushort.MaxValue,
            int gMin = 0, int gMax = ushort.MaxValue,
            int bMin = 0, int bMax = ushort.MaxValue)
        {
            int width  = sourceBitmap.Width;
            int height = sourceBitmap.Height;
            bool isGray = sourceBitmap.PixelFormat == PixelFormat.Format16bppGrayScale;

            // Clamp max != min to avoid divide-by-zero.
            if (rMax <= rMin) rMax = rMin + 1;
            if (gMax <= gMin) gMax = gMin + 1;
            if (bMax <= bMin) bMax = bMin + 1;

            float rScale = 255f / (rMax - rMin);
            float gScale = 255f / (gMax - gMin);
            float bScale = 255f / (bMax - bMin);

            SKBitmap skBitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);

            unsafe
            {
                fixed (byte* srcBytes = sourceBitmap.Bytes)
                {
                    byte* dst = (byte*)skBitmap.GetPixels().ToPointer();
                    bool swap = !sourceBitmap.LittleEndian;
                    int expectedRowStride = isGray ? width * 2 : width * 6;
                    int rowStride = GetSourceRowStride(sourceBitmap.Bytes, height, expectedRowStride);

                    if (isGray)
                    {
                        for (int y = 0; y < height; y++)
                        {
                            ushort* src16 = (ushort*)(srcBytes + y * rowStride);
                            for (int x = 0; x < width; x++)
                            {
                                ushort v = src16[x];
                                if (swap) v = (ushort)((v << 8) | (v >> 8));
                                byte g = (byte)System.Math.Clamp((v - rMin) * rScale, 0f, 255f);
                                int d = (y * width + x) * 4;
                                dst[d + 0] = g; // B
                                dst[d + 1] = g; // G
                                dst[d + 2] = g; // R
                                dst[d + 3] = 255;
                            }
                        }
                    }
                    else // Format48bppRgb: 3 × ushort per pixel
                    {
                        for (int y = 0; y < height; y++)
                        {
                            ushort* src16 = (ushort*)(srcBytes + y * rowStride);
                            for (int x = 0; x < width; x++)
                            {
                                ushort r = src16[x * 3 + 0];
                                ushort g = src16[x * 3 + 1];
                                ushort b = src16[x * 3 + 2];
                                if (swap)
                                {
                                    r = (ushort)((r << 8) | (r >> 8));
                                    g = (ushort)((g << 8) | (g >> 8));
                                    b = (ushort)((b << 8) | (b >> 8));
                                }
                                int d = (y * width + x) * 4;
                                dst[d + 0] = (byte)System.Math.Clamp((b - bMin) * bScale, 0f, 255f);
                                dst[d + 1] = (byte)System.Math.Clamp((g - gMin) * gScale, 0f, 255f);
                                dst[d + 2] = (byte)System.Math.Clamp((r - rMin) * rScale, 0f, 255f);
                                dst[d + 3] = 255;
                            }
                        }
                    }
                }
            }

            return SKImage.FromBitmap(skBitmap);
        }
        public static SKImage BitmapToSKImage(AForge.Bitmap bitm,
            int rMin = 0, int rMax = ushort.MaxValue,
            int gMin = 0, int gMax = ushort.MaxValue,
            int bMin = 0, int bMax = ushort.MaxValue)
        {
            if (bitm.PixelFormat == PixelFormat.Format24bppRgb)
                return Convert24bppBitmapToSKImage(bitm);
            if (bitm.PixelFormat == PixelFormat.Format32bppArgb)
                return Convert32bppBitmapToSKImage(bitm);
            if (bitm.PixelFormat == PixelFormat.Float)
                return Convert32bppBitmapToSKImage(bitm.GetImageRGBA());
            if (bitm.PixelFormat == PixelFormat.Format8bppIndexed)
                return Convert8bppBitmapToSKImage(bitm);
            if (bitm.PixelFormat == PixelFormat.Format16bppGrayScale ||
                bitm.PixelFormat == PixelFormat.Format48bppRgb)
                return Convert16bppBitmapToSKImage(bitm, rMin, rMax, gMin, gMax, bMin, bMax);
            else
                throw new NotSupportedException("PixelFormat " + bitm.PixelFormat + " is not supported for SKImage.");
        }

        private void RequestTile(int level, int tileX, int tileY)
        {
            var key = (level, tileX, tileY);

            lock (tileLock)
            {
                // Already cached
                if (tileCache.ContainsKey(key))
                    return;

                // Already being fetched
                if (tileRequestsInFlight.Contains(key))
                    return;

                tileRequestsInFlight.Add(key);
            }

            // Background fetch
            Task.Run(() =>
            {
                SKImage bmp = null;

                try
                {
                    if(openslideBase != null)
                    {
                        // BioLib-style tile fetch (adjust if needed)
                        bmp = BitmapToSKImage(GetTile(0, level, tileX, tileY, this.OpenSlideBase.Schema.GetTileWidth(level), this.OpenSlideBase.Schema.GetTileHeight(level)).Result);
                    }
                    
                }
                catch
                {
                    // Tile load failure should not crash renderer
                }

                lock (tileLock)
                {
                    tileRequestsInFlight.Remove(key);

                    if (bmp != null)
                        tileCache[key] = SKBitmap.FromImage(bmp);
                }
            });
        }

        public void UpdateBuffersWells()
        {
            try
            {
                if (Type != ImageType.well)
                    return;
                for (int i = 0; i < Buffers.Count; i++)
                {
                    Buffers[i].Dispose();
                }
                Buffers.Clear();
                if (imRead.getSeries() != Level)
                    this.imRead.setSeries(Level);
                int w = imRead.getSizeX();
                int h = imRead.getSizeY();
                for (int z = 0; z < SizeZ; z++)
                {
                    for (int c = 0; c < SizeC; c++)
                    {
                        for (int t = 0; t < SizeT; t++)
                        {
                            byte[] bm = this.imRead.openBytes(Coords[z, c, t]);
                            Bitmap bmp = new Bitmap(w, h, Resolutions[Level].PixelFormat, bm, new ZCT(z, c, t), "");
                            try { bmp.Stats = Statistics.FromBytes(bmp); } catch { }
                            Buffers.Add(bmp);
                        }
                    }
                }
                BioImage.AutoThreshold(this, false);
                if (bitsPerPixel > 8)
                    StackThreshold(true);
                else
                    StackThreshold(false);
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }
        }

        /// > Update() is a function that calls the Update() function of the parent class
        public void Update()
        {
            Update(this);
        }

        public void Rename(string name)
        {
            this.Filename = Path.GetFileName(name);
            this.ID = name;
            Recorder.Record($"{this}.Rename(\"{name.Replace("\\", "\\\\").Replace("\"", "\\\"")}\");");
        }
        static string openfile;
        static bool omes, tab, add;
        static int serie;
        static void OpenThread()
        {
            if (omes)
                OpenOME(openfile, serie, tab, add, false, 0, 0, 0, 0);
            else
                OpenFileAsync(openfile, serie, tab, add).Wait();
        }
        static string savefile, saveid;
        static bool some;
        static int sserie;
        static void SaveThread()
        {
            if (some)
                SaveOME(savefile, saveid);
            else
                SaveFile(savefile, saveid);
        }
        /// <summary>
        /// The SaveAsync function saves data to a file asynchronously.
        /// </summary>
        /// <param name="file">The file parameter is a string that represents the file path or name
        /// where the data will be saved.</param>
        /// <param name="id">The "id" parameter is a string that represents an identifier for the save
        /// operation. It could be used to uniquely identify the saved data or to specify a specific
        /// location or format for the saved file.</param>
        /// <param name="serie">The "serie" parameter is an integer that represents a series or sequence
        /// number. It is used as a parameter in the SaveAsync method.</param>
        /// <param name="ome">The "ome" parameter is a boolean value that determines whether or not to
        /// perform a specific action in the saving process.</param>
        public static async Task SaveAsync(string file, string id, int serie, bool ome)
        {
            savefile = file;
            saveid = id;
            some = ome;
            await Task.Run(SaveThread);
            Recorder.Record($"BioImage.SaveAsync(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", \"{id.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {serie}, {ome.ToString().ToLowerInvariant()});");
        }

        static List<string> sts = new List<string>();
        static void SaveSeriesThread()
        {
            if (omes)
            {
                BioImage[] bms = new BioImage[sts.Count];
                int i = 0;
                foreach (string st in sts)
                {
                    bms[i] = Images.GetImage(st);
                }
                SaveOMESeries(bms, savefile, Planes);
            }
            else
                SaveSeries(sts.ToArray(), savefile);
        }
        /// <summary>
        /// The function `SaveSeriesAsync` saves a series of `BioImage` objects to a file asynchronously.
        /// </summary>
        /// <param name="imgs">imgs is an array of BioImage objects.</param>
        /// <param name="file">The "file" parameter is a string that represents the file path where the
        /// series of BioImages will be saved.</param>
        /// <param name="ome">The "ome" parameter is a boolean flag that indicates whether the images
        /// should be saved in OME-TIFF format or not. If "ome" is set to true, the images will be saved
        /// in OME-TIFF format. If "ome" is set to false, the images will be</param>
        public static async Task SaveSeriesAsync(BioImage[] imgs, string file, bool ome)
        {
            sts.Clear();
            foreach (BioImage item in imgs)
            {
                sts.Add(item.ID);
            }
            savefile = file;
            some = ome;
            await Task.Run(SaveSeriesThread);
            Recorder.Record($"BioImage.SaveSeriesAsync(new BioImage[] {{ {string.Join(", ", imgs.Select(img => img.ToString()))} }}, \"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {ome.ToString().ToLowerInvariant()});");
        }
        static Enums.ForeignTiffCompression comp;
        static int compLev = 0;
        static BioImage[] bms;
        static void SavePyramidalThread()
        {
            SaveOMEPyramidal(bms, savefile, comp, compLev);
        }
        /// <summary>
        /// The function `SavePyramidalAsync` saves an array of `BioImage` objects as a pyramidal TIFF
        /// file asynchronously.
        /// </summary>
        /// <param name="imgs">imgs is an array of BioImage objects.</param>
        /// <param name="file">The "file" parameter is a string that represents the file path where the
        /// pyramidal image will be saved.</param>
        /// <param name="com">The parameter "com" is of type Enums.ForeignTiffCompression, which is an
        /// enumeration representing different compression options for the TIFF file.</param>
        /// <param name="compLevel">The `compLevel` parameter is an integer that represents the
        /// compression level for the TIFF file. It is used to specify the level of compression to be
        /// applied to the image data when saving the pyramidal image. The higher the compression level,
        /// the smaller the file size but potentially lower image quality.</param>
        public static async Task SavePyramidalAsync(BioImage[] imgs, string file, Enums.ForeignTiffCompression com, int compLevel)
        {
            bms = imgs;
            savefile = file;
            comp = com;
            compLev = compLevel;
            await Task.Run(SavePyramidalThread);
            Recorder.Record($"BioImage.SavePyramidalAsync(new BioImage[] {{ {string.Join(", ", imgs.Select(img => img.ToString()))} }}, \"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", Enums.ForeignTiffCompression.{com}, {compLevel});");
        }
        private static List<string> openOMEfile = new List<string>();
        /// It opens the OME file.
        private static void OpenOME()
        {
            foreach (string f in openOMEfile)
            {
                OpenOME(f, true);
            }
            openOMEfile.Clear();
        }
        private static string saveOMEfile;
        private static string saveOMEID;
        static NetVips.Image netim;
        /// The function checks if a given file is supported by the Vips library and returns true if it
        /// is, false otherwise.
        /// 
        /// @param file The "file" parameter is a string that represents the file path of the TIFF image
        /// that you want to load using the NetVips library.
        /// 
        /// @return The method is returning a boolean value. If the try block is executed successfully,
        /// it will return true. If an exception is caught, it will return false.
        public static bool VipsSupport(string file)
        {
            
            try
            {
                if (isOME(file))
                {
                    return true;
                }
                netim = NetVips.Image.Tiffload(file);
                Settings.AddSettings("VipsSupport", "true");
                netim.Close();
                netim.Dispose();
            }
            catch (Exception e)
            {
                Console.WriteLine(e.ToString());
                return false;
            }
            return true;
        }
        private static Stopwatch st = new Stopwatch();
        private static ServiceFactory factory;
        private static OMEXMLService service;
        private static ImageWriter writer;
        private loci.formats.meta.IMetadata meta;

        //We use UNIX type line endings since they are supported by ImageJ & BioGTK.
        public const char NewLine = '\n';
        public const string columns = "ROIID,ROINAME,TYPE,ID,SHAPEINDEX,TEXT,S,C,Z,T,X,Y,W,H,POINTS,STROKECOLOR,STROKECOLORW,FILLCOLOR,FONTSIZE\n";

        /// > Open the file, get the image description field, and return it as a string
        /// 
        /// @param file the path to the file
        /// 
        /// @return The image description of the tiff file.
        public static string? OpenXML(string file)
        {
            if (!IsTiffPath(file))
                return null;

            using var image = Tiff.Open(file, "r");
            Recorder.Record($"BioImage.OpenXML(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\");");
            return ReadTiffDescription(image);
        }

        private static HashSet<string> GetReferencedRoiIds(
            loci.formats.meta.IMetadata metadata,
            int series)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (metadata == null || series < 0)
                return ids;

            try
            {
                int count = metadata.getImageROIRefCount(series);
                for (int i = 0; i < count; i++)
                {
                    string id = metadata.getImageROIRef(series, i);
                    if (!string.IsNullOrWhiteSpace(id))
                        ids.Add(id);
                }
            }
            catch (Exception e)
            {
                Console.WriteLine("Unable to read image ROI references: " + e.Message);
            }

            return ids;
        }

        private static bool ShouldIncludeRoi(
            string roiId,
            HashSet<string> referencedRoiIds,
            bool includeUnreferencedRois)
        {
            if (referencedRoiIds != null && referencedRoiIds.Count > 0)
                return !string.IsNullOrWhiteSpace(roiId) && referencedRoiIds.Contains(roiId);

            // With multiple images, an unreferenced ROI cannot safely be assigned
            // to every series. Doing so places annotations from other ZVI scenes
            // outside the current image. Preserve the legacy behavior for files
            // containing a single image, where the association is unambiguous.
            return includeUnreferencedRois;
        }
        /// It reads the OME-XML file and converts the ROIs to a list of ROI objects
        /// 
        /// @param file the path to the OME-TIFF file
        /// @param series the series number of the image you want to open
        /// 
        /// @return A list of ROI objects.
        public static List<ROI> OpenOMEROIs(string file, int series)
        {
            List<ROI> Annotations = new List<ROI>();
            // create OME-XML metadata store
            ServiceFactory factory = new ServiceFactory();
            OMEXMLService service = (OMEXMLService)factory.getInstance(typeof(OMEXMLService));
            loci.formats.ome.OMEXMLMetadata meta = service.createOMEXMLMetadata();
            // create format reader
            file = file.Replace("\\", "/");
            var imageReader = new ImageReader();
            imageReader.setMetadataStore(meta);
            imageReader.setOriginalMetadataPopulated(true);
            imageReader.setMetadataFiltered(false);
            ConfigureBioFormatsResolutions(imageReader, file);
            imageReader.setId(file);
            imageReader.setSeries(series);
            int imageCount = imageReader.getImageCount();
            int seriesCount = imageReader.getSeriesCount();
            double physicalSizeX = 0;
            double physicalSizeY = 0;
            double physicalSizeZ = 0;
            double stageSizeX = 0;
            double stageSizeY = 0;
            double stageSizeZ = 0;
            int SizeX = imageReader.getSizeX();
            int SizeY = imageReader.getSizeY();
            int SizeZ = imageReader.getSizeY();
            bool isOmeTiff = imageReader.getReader() is OMETiffReader;
            try
            {
                physicalSizeX = ReadOmeLength(meta.getPixelsPhysicalSizeX(series), isOmeTiff) ?? 0;
                physicalSizeY = ReadOmeLength(meta.getPixelsPhysicalSizeY(series), isOmeTiff) ?? 0;
                physicalSizeZ = ReadOmeLength(meta.getPixelsPhysicalSizeZ(series), isOmeTiff) ?? 1;
                stageSizeX = ReadOmeLength(meta.getStageLabelX(series), isOmeTiff) ?? 0;
                stageSizeY = ReadOmeLength(meta.getStageLabelY(series), isOmeTiff) ?? 0;
                stageSizeZ = ReadOmeLength(meta.getStageLabelZ(series), isOmeTiff) ?? (isOmeTiff ? 0 : 1);
            }
            catch (Exception e)
            {
                stageSizeX = 0;
                stageSizeY = 0;
                stageSizeZ = 1;
            }
            VolumeD volume = new VolumeD(new Point3D(stageSizeX, stageSizeY, stageSizeZ), new Point3D(physicalSizeX * SizeX, physicalSizeY * SizeY, physicalSizeZ * SizeZ));
            int rc = meta.getROICount();
            HashSet<string> referencedRoiIds = GetReferencedRoiIds(meta, series);
            bool includeUnreferencedRois = seriesCount <= 1;
            for (int im = 0; im < rc; im++)
            {
                string roiID = meta.getROIID(im);
                if (!ShouldIncludeRoi(roiID, referencedRoiIds, includeUnreferencedRois))
                    continue;
                string roiName = meta.getROIName(im);
                ZCT co = new ZCT(0, 0, 0);
                int scount = 1;
                try
                {
                    scount = meta.getShapeCount(im);
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.Message.ToString());
                }
                for (int sc = 0; sc < scount; sc++)
                {
                    co = new ZCT(0, 0, 0);
                    string type;
                    try
                    {
                        type = meta.getShapeType(im, sc);
                    }
                    catch
                    {
                        type = null;
                    }
                    if (string.IsNullOrWhiteSpace(type))
                    {
                        try
                        {
                            byte[] maskProbe = meta.getMaskBinData(im, sc);
                            if (maskProbe != null && maskProbe.Length > 0)
                                type = "Mask";
                        }
                        catch
                        {
                            // ignore and fall through
                        }
                    }
                    if (string.IsNullOrWhiteSpace(type))
                        continue;
                    ROI an = new ROI();
                    an.roiID = roiID;
                    an.roiName = roiName;
                    an.shapeIndex = sc;
                    if (type == "Point")
                    {
                        an.type = ROI.Type.Point;
                        an.id = meta.getPointID(im, sc);
                        double dx = meta.getPointX(im, sc).doubleValue();
                        double dy = meta.getPointY(im, sc).doubleValue();
                        an.Points = new List<PointD> { ToStageSpace(new PointD(dx, dy), physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y) };
                        an.coord = new ZCT();
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getPointTheZ(im, sc);
                        if (nz != null)
                            an.coord.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getPointTheC(im, sc);
                        if (nc != null)
                            an.coord.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getPointTheT(im, sc);
                        if (nt != null)
                            an.coord.T = nt.getNumberValue().intValue();
                        an.Text = meta.getPointText(im, sc);
                        ome.units.quantity.Length fl = meta.getPointFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        an.family = meta.getPointFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getPointStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getPointStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getPointStrokeColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (type == "Line")
                    {
                        an.type = ROI.Type.Line;
                        an.id = meta.getLineID(im, sc);
                        double px1 = meta.getLineX1(im, sc).doubleValue();
                        double py1 = meta.getLineY1(im, sc).doubleValue();
                        double px2 = meta.getLineX2(im, sc).doubleValue();
                        double py2 = meta.getLineY2(im, sc).doubleValue();
                        an.AddPoint(ToStageSpace(new PointD(px1, py1), physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y));
                        an.AddPoint(ToStageSpace(new PointD(px2, py2), physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y));
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getLineTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getLineTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getLineTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = meta.getLineText(im, sc);
                        ome.units.quantity.Length fl = meta.getLineFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        an.family = meta.getLineFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getLineStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getLineStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getLineFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (type == "Rectangle")
                    {
                        an.type = ROI.Type.Rectangle;
                        an.id = meta.getRectangleID(im, sc);
                        double px = meta.getRectangleX(im, sc).doubleValue();
                        double py = meta.getRectangleY(im, sc).doubleValue();
                        double pw = meta.getRectangleWidth(im, sc).doubleValue();
                        double ph = meta.getRectangleHeight(im, sc).doubleValue();
                        an.BoundingBox = ToStageSpace(new RectangleD(px, py, pw, ph), physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y);
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getRectangleTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getRectangleTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getRectangleTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);

                        an.Text = meta.getRectangleText(im, sc);
                        ome.units.quantity.Length fl = meta.getRectangleFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        an.family = meta.getRectangleFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getRectangleStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getRectangleStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getRectangleFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                        ome.xml.model.enums.FillRule fr = meta.getRectangleFillRule(im, sc);
                    }
                    else
                    if (type == "Ellipse")
                    {
                        an.type = ROI.Type.Ellipse;
                        an.id = meta.getEllipseID(im, sc);
                        double px = meta.getEllipseX(im, sc).doubleValue();
                        double py = meta.getEllipseY(im, sc).doubleValue();
                        double ew = meta.getEllipseRadiusX(im, sc).doubleValue();
                        double eh = meta.getEllipseRadiusY(im, sc).doubleValue();
                        //We convert the ellipse radius to Rectangle
                        double w = ew * 2;
                        double h = eh * 2;
                        double x = px - ew;
                        double y = py - eh;
                        an.BoundingBox = ToStageSpace(new RectangleD(px, py, w, h), physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y);
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getEllipseTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getEllipseTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getEllipseTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = meta.getEllipseText(im, sc);
                        ome.units.quantity.Length fl = meta.getEllipseFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        an.family = meta.getEllipseFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getEllipseStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getEllipseStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getEllipseFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (type == "Polygon")
                    {
                        an.type = ROI.Type.Polygon;
                        an.id = meta.getPolygonID(im, sc);
                        an.closed = true;
                        string pxs = meta.getPolygonPoints(im, sc);
                        PointD[] pts = an.stringToPoints(pxs);
                        pts = ToStageSpace(pts, physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y);
                        if (pts.Length > 100)
                        {
                            an.type = ROI.Type.Freeform;
                        }
                        an.AddPoints(pts);
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getPolygonTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getPolygonTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getPolygonTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = meta.getPolygonText(im, sc);
                        ome.units.quantity.Length fl = meta.getPolygonFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        an.family = meta.getPolygonFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getPolygonStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getPolygonStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getPolygonFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (type == "Polyline")
                    {
                        an.type = ROI.Type.Polyline;
                        an.id = meta.getPolylineID(im, sc);
                        string pxs = meta.getPolylinePoints(im, sc);
                        PointD[] pts = an.stringToPoints(pxs);
                        for (int pi = 0; pi < pts.Length; pi++)
                        {
                            pts[pi] = ToStageSpace(pts[pi], physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y);
                        }
                        an.AddPoints(an.stringToPoints(pxs));
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getPolylineTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getPolylineTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getPolylineTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);
                        an.Text = meta.getPolylineText(im, sc);
                        ome.units.quantity.Length fl = meta.getPolylineFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        an.family = meta.getPolylineFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getPolylineStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getPolylineStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getPolylineFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                    }
                    else
                    if (type == "Label")
                    {
                        an.type = ROI.Type.Label;
                        an.id = meta.getLabelID(im, sc);

                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getLabelTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getLabelTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getLabelTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);

                        ome.units.quantity.Length fl = meta.getLabelFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = (float)fl.value().floatValue();
                        an.family = meta.getLabelFontFamily(im, sc)?.name() ?? an.family;
                        ome.xml.model.primitives.Color col = meta.getLabelStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = Color.FromArgb(col.getAlpha(), col.getRed(), col.getGreen(), col.getBlue());
                        ome.units.quantity.Length fw = meta.getLabelStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getLabelFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = Color.FromArgb(colf.getAlpha(), colf.getRed(), colf.getGreen(), colf.getBlue());
                        var pixel = new PointD(meta.getLabelX(im, sc).doubleValue(), meta.getLabelY(im, sc).doubleValue());
                        an.Points = [ToStageSpace(pixel, physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y)];
                        an.Text = meta.getLabelText(im, sc);
                    }
                    else
                    if (type == "Mask")
                    {
                        byte[] bts = meta.getMaskBinData(im, sc);

                        double h = meta.getMaskHeight(im, sc).doubleValue();
                        double w = meta.getMaskWidth(im, sc).doubleValue();
                        double x = meta.getMaskX(im, sc).doubleValue();
                        double y = meta.getMaskY(im, sc).doubleValue();
                        int maskWidth = 0, maskHeight = 0;
                        double maskPhysX, maskPhysY;
                        PointD stageLoc;
                        if (isOmeTiff && TryUnpackOmeMask(ref bts, w, h, out maskWidth, out maskHeight))
                        {
                            var grid = new AnnotationGrid(physicalSizeX > 0 ? physicalSizeX : 1,
                                physicalSizeY > 0 ? physicalSizeY : 1, volume.Location.X, volume.Location.Y);
                            var transform = GetOmeMaskTransform(meta.getMaskTransform(im, sc));
                            stageLoc = grid.ToWorld(transform.ToWorld(new PointD(x, y)));
                            maskPhysX = grid.X * transform.X;
                            maskPhysY = grid.Y * transform.Y;
                        }
                        else
                        {
                            (maskWidth, maskHeight) = GetMaskDimensionsForOmeMask(null, bts, w, h);
                            if (maskWidth <= 0 || maskHeight <= 0)
                                continue;
                            maskPhysX = w > 0 ? w / maskWidth : physicalSizeX;
                            maskPhysY = h > 0 ? h / maskHeight : physicalSizeY;
                            stageLoc = ToStageSpace(new PointD(x, y), physicalSizeX, physicalSizeY, volume.Location.X, volume.Location.Y);
                        }
                        an = ROI.CreateMask(
                            co,
                            bts,
                            maskWidth,
                            maskHeight,
                            stageLoc,
                            maskPhysX,
                            maskPhysY,
                            preserveDimensions: true);
                        an.Text = meta.getMaskText(im, sc);
                        an.id = meta.getMaskID(im, sc);
                        an.roiID = roiID;
                        an.roiName = roiName;
                        an.shapeIndex = sc;
                        an.UpdateBoundingBox();
                        ome.xml.model.primitives.NonNegativeInteger nz = meta.getMaskTheZ(im, sc);
                        if (nz != null)
                            co.Z = nz.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nc = meta.getMaskTheC(im, sc);
                        if (nc != null)
                            co.C = nc.getNumberValue().intValue();
                        ome.xml.model.primitives.NonNegativeInteger nt = meta.getMaskTheT(im, sc);
                        if (nt != null)
                            co.T = nt.getNumberValue().intValue();
                        an.coord = new ZCT(co.Z, co.C, co.T);

                        ome.units.quantity.Length fl = meta.getMaskFontSize(im, sc);
                        if (fl != null)
                            an.fontSize = fl.value().intValue();
                        ome.xml.model.enums.FontFamily ff = meta.getMaskFontFamily(im, sc);
                        if (ff != null)
                            an.family = ff.name();
                        ome.xml.model.primitives.Color col = meta.getMaskStrokeColor(im, sc);
                        if (col != null)
                            an.strokeColor = ReadOmeMaskColor(col);
                        ome.units.quantity.Length fw = meta.getMaskStrokeWidth(im, sc);
                        if (fw != null)
                            an.strokeWidth = (float)fw.value().floatValue();
                        ome.xml.model.primitives.Color colf = meta.getMaskFillColor(im, sc);
                        if (colf != null)
                            an.fillColor = ReadOmeMaskColor(colf);
                    }
                    Annotations.Add(an);
                }
            }

            imageReader.close();
            Recorder.Record($"BioImage.OpenOMEROIs(\"{file.Replace("\\", "\\\\").Replace("\"", "\\\"")}\", {series});");
            return Annotations;
        }
        /// It takes a list of ROI objects and returns a string of all the ROI objects in the list
        /// 
        /// @param Annotations List of ROI objects
        /// 
        /// @return A string of the ROI's
        public static string ROIsToString(List<ROI> Annotations)
        {
            string s = "";
            for (int i = 0; i < Annotations.Count; i++)
            {
                s += ROIToString(Annotations[i]);
            }
            return s;
        }
        /// This function takes an ROI object and returns a string that contains all the information
        /// about the ROI
        /// 
        /// @param ROI The ROI object
        /// 
        /// @return A string
        public static string ROIToString(ROI an)
        {
            PointD[] points = an.GetPoints();
            string pts = "";
            for (int j = 0; j < points.Length; j++)
            {
                if (j == points.Length - 1)
                    pts += points[j].X.ToString(CultureInfo.InvariantCulture) + "," + points[j].Y.ToString(CultureInfo.InvariantCulture);
                else
                    pts += points[j].X.ToString(CultureInfo.InvariantCulture) + "," + points[j].Y.ToString(CultureInfo.InvariantCulture) + " ";
            }
            char sep = (char)34;
            string sColor = sep.ToString() + an.strokeColor.A.ToString() + ',' + an.strokeColor.R.ToString() + ',' + an.strokeColor.G.ToString() + ',' + an.strokeColor.B.ToString() + sep.ToString();
            string bColor = sep.ToString() + an.fillColor.A.ToString() + ',' + an.fillColor.R.ToString() + ',' + an.fillColor.G.ToString() + ',' + an.fillColor.B.ToString() + sep.ToString();

            string line = an.roiID + ',' + an.roiName + ',' + an.type.ToString() + ',' + an.id + ',' + an.shapeIndex.ToString() + ',' +
                an.Text + ',' + an.serie + ',' + an.coord.Z.ToString() + ',' + an.coord.C.ToString() + ',' + an.coord.T.ToString() + ',' + an.X.ToString(CultureInfo.InvariantCulture) + ',' + an.Y.ToString(CultureInfo.InvariantCulture) + ',' +
                an.W.ToString(CultureInfo.InvariantCulture) + ',' + an.H.ToString(CultureInfo.InvariantCulture) + ',' + sep.ToString() + pts + sep.ToString() + ',' + sColor + ',' + an.strokeWidth.ToString(CultureInfo.InvariantCulture) + ',' + bColor + ',' + an.fontSize.ToString(CultureInfo.InvariantCulture) + ',' + NewLine;
            return line;
        }
        /// It takes a string and returns an ROI object
        /// 
        /// @param sts the string that contains the ROI data
        /// 
        /// @return A ROI object.
        public static ROI StringToROI(string sts)
        {
            //Works with either comma or tab separated values.
            if (sts.StartsWith("<?xml") || sts.StartsWith("{"))
                return null;
            ROI an = new ROI();
            string val = "";
            bool inSep = false;
            int col = 0;
            double x = 0;
            double y = 0;
            double w = 0;
            double h = 0;
            string line = sts;
            bool points = false;
            char sep = '"';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == sep)
                {
                    if (!inSep)
                    {
                        inSep = true;
                    }
                    else
                        inSep = false;
                    continue;
                }

                if ((c == ',' || c == '\t') && (!inSep || points))
                {
                    //ROIID,ROINAME,TYPE,ID,SHAPEINDEX,TEXT,C,Z,T,X,Y,W,H,POINTS,STROKECOLOR,STROKECOLORW,FILLCOLOR,FONTSIZE
                    if (col == 0)
                    {
                        //ROIID
                        an.roiID = val;
                    }
                    else
                    if (col == 1)
                    {
                        //ROINAME
                        an.roiName = val;
                    }
                    else
                    if (col == 2)
                    {
                        //TYPE
                        an.type = (ROI.Type)Enum.Parse(typeof(ROI.Type), val);
                        if (an.type == ROI.Type.Freeform || an.type == ROI.Type.Polygon)
                            an.closed = true;
                    }
                    else
                    if (col == 3)
                    {
                        //ID
                        an.id = val;
                    }
                    else
                    if (col == 4)
                    {
                        //SHAPEINDEX/
                        an.shapeIndex = int.Parse(val);
                    }
                    else
                    if (col == 5)
                    {
                        //TEXT/
                        an.Text = val;
                    }
                    else
                    if (col == 6)
                    {
                        an.serie = int.Parse(val);
                    }
                    else
                    if (col == 7)
                    {
                        an.coord.Z = int.Parse(val);
                    }
                    else
                    if (col == 8)
                    {
                        an.coord.C = int.Parse(val);
                    }
                    else
                    if (col == 9)
                    {
                        an.coord.T = int.Parse(val);
                    }
                    else
                    if (col == 10)
                    {
                        x = double.Parse(val, CultureInfo.InvariantCulture);
                    }
                    else
                    if (col == 11)
                    {
                        y = double.Parse(val, CultureInfo.InvariantCulture);
                    }
                    else
                    if (col == 12)
                    {
                        w = double.Parse(val, CultureInfo.InvariantCulture);
                    }
                    else
                    if (col == 13)
                    {
                        h = double.Parse(val, CultureInfo.InvariantCulture);
                    }
                    else
                    if (col == 14)
                    {
                        //POINTS
                        an.AddPoints(an.stringToPoints(val));
                        points = false;
                        an.BoundingBox = new RectangleD(x, y, w, h);
                    }
                    else
                    if (col == 15)
                    {
                        //STROKECOLOR
                        string[] st = val.Split(',');
                        an.strokeColor = Color.FromArgb(int.Parse(st[0]), int.Parse(st[1]), int.Parse(st[2]), int.Parse(st[3]));
                    }
                    else
                    if (col == 16)
                    {
                        //STROKECOLORW
                        an.strokeWidth = double.Parse(val, CultureInfo.InvariantCulture);
                    }
                    else
                    if (col == 17)
                    {
                        //FILLCOLOR
                        string[] st = val.Split(',');
                        an.fillColor = Color.FromArgb(int.Parse(st[0]), int.Parse(st[1]), int.Parse(st[2]), int.Parse(st[3]));
                    }
                    else
                    if (col == 18)
                    {
                        //FONTSIZE
                        double s = double.Parse(val, CultureInfo.InvariantCulture);
                        an.fontSize = (float)s;
                        an.family = "Times New Roman";
                    }
                    col++;
                    val = "";
                }
                else
                    val += c;
            }

            return an;
        }
        /// This function takes a list of ROIs and writes them to a CSV file
        /// 
        /// @param filename the name of the file to be saved
        /// @param Annotations List of ROI objects
        public static void ExportROIsCSV(string filename, List<ROI> Annotations)
        {
            string con = columns;
            con += ROIsToString(Annotations);
            File.WriteAllText(filename, con);
            Recorder.Record(BioLib.Recorder.GetCurrentMethodInfo(), false, filename, Annotations);
        }
        /// It reads the CSV file and converts each line into a ROI object
        /// 
        /// @param filename The path to the CSV file.
        /// 
        /// @return A list of ROI objects.
        public static List<ROI> ImportROIsCSV(string filename)
        {
            List<ROI> list = new List<ROI>();
            if (!File.Exists(filename))
                return list;
            string[] sts = File.ReadAllLines(filename);
            //We start reading from line 1.
            for (int i = 1; i < sts.Length; i++)
            {
                list.Add(StringToROI(sts[i]));
            }
            Recorder.Record($"BioImage.ImportROIsCSV(\"{filename}\");");
            return list;
        }
        /// ExportROIFolder(path, filename)
        /// 
        /// This function takes a folder path and a filename as input and exports all the ROIs in the
        /// folder as CSV files
        /// 
        /// @param path the path to the folder containing the OMERO ROI files
        /// @param filename the name of the file you want to export
        public static void ExportROIFolder(string path, string filename)
        {
            string[] fs = Directory.GetFiles(path);
            int i = 0;
            foreach (string f in fs)
            {
                List<ROI> annotations = OpenOMEROIs(f, 0);
                string ff = Path.GetFileNameWithoutExtension(f);
                ExportROIsCSV(path + "//" + ff + "-" + i.ToString() + ".csv", annotations);
                i++;
            }
            Recorder.Record($"BioImage.ExportROIFolder(\"{path}\", \"{filename}\");");
        }

        private static BioImage bstats = null;
        private static bool update = false;
        /// It takes a BioImage object, and calculates the mean histogram for each channel, and for the
        /// entire image. 
        /// 
        /// The BioImage object is a class that contains a list of buffers, each of which contains a
        /// byte array of pixel data. 
        /// 
        /// The function also calculates the mean histogram for each buffer, and stores it in the
        /// buffer's stats property. 
        /// 
        /// The function also calculates the mean histogram for each channel, and stores it in the
        /// channel's stats property. 
        /// 
        /// The function also calculates the mean histogram for the entire image, and stores it in the
        /// image's statistics property. 
        /// 
        /// The mean histogram is calculated by adding up the histograms of each buffer, and then
        /// dividing by the number of buffers. 
        /// 
        /// The histogram is calculated by looping through the byte array of pixel data, and
        /// incrementing the value of the histogram at the index of the pixel value. 
        /// 
        /// The histogram
        /// 
        /// @param BioImage This is the image object that contains the image data.
        /// @param updateImageStats if true, the image stats will be updated.
        public static void AutoThreshold(BioImage b, bool updateImageStats = true)
        {
            bstats = b;
            Statistics statistics = null;
            if (b.bitsPerPixel > 8)
                statistics = new Statistics(true);
            else
                statistics = new Statistics(false);
            for (int i = 0; i < b.Buffers.Count; i++)
            {
                if(b.Buffers[i] == null)
                { continue; }
                if (b.Buffers[i].Stats == null || updateImageStats)
                    b.Buffers[i].Stats = Statistics.FromBytes(b.Buffers[i]);
                if (b.Buffers[i].RGBChannelsCount == 1)
                    statistics.AddStatistics(b.Buffers[i].Stats[0]);
                else
                {
                    for (int r = 0; r < b.Buffers[i].RGBChannelsCount; r++)
                    {
                        statistics.AddStatistics(b.Buffers[i].Stats[r]);
                    }
                }
            }
            for (int c = 0; c < b.Channels.Count; c++)
            {
                if (b.Buffers[0] == null)
                { continue; }
                Statistics[] sts = new Statistics[b.Buffers[0].RGBChannelsCount];
                for (int i = 0; i < b.Buffers[0].RGBChannelsCount; i++)
                {
                    if (b.bitsPerPixel > 8)
                    {
                        sts[i] = new Statistics(true);
                    }
                    else
                        sts[i] = new Statistics(false);
                }
                for (int z = 0; z < b.SizeZ; z++)
                {
                    for (int t = 0; t < b.SizeT; t++)
                    {
                        int ind;
                        if (b.Channels.Count > b.SizeC)
                        {
                            ind = b.GetFrameIndex(z, 0, t);
                        }
                        else
                            ind = b.GetFrameIndex(z, c, t);
                        if(b.Buffers.Count > ind)
                        if (b.Buffers[ind].RGBChannelsCount == 1)
                            sts[0].AddStatistics(b.Buffers[ind].Stats[0]);
                        else
                        {
                            sts[0].AddStatistics(b.Buffers[ind].Stats[0]);
                            sts[1].AddStatistics(b.Buffers[ind].Stats[1]);
                            sts[2].AddStatistics(b.Buffers[ind].Stats[2]);
                            if (b.Buffers[ind].RGBChannelsCount == 4)
                                sts[3].AddStatistics(b.Buffers[ind].Stats[3]);
                        }
                    }
                }
                if (b.RGBChannelCount == 1)
                    sts[0].MeanHistogram();
                else
                {
                    sts[0].MeanHistogram();
                    sts[1].MeanHistogram();
                    sts[2].MeanHistogram();
                    if (b.Buffers[0].RGBChannelsCount == 4)
                        sts[3].MeanHistogram();
                }
                b.Channels[c].stats = sts;
            }
            statistics.MeanHistogram();
            b.statistics = statistics;
            Recorder.Record($"BioImage.AutoThreshold({b}, {updateImageStats.ToString().ToLowerInvariant()});");
        }
        /// It takes the current image, and finds the best threshold value for it
        public static void AutoThreshold()
        {
            AutoThreshold(bstats, update);
            Recorder.Record("BioImage.AutoThreshold();");
        }
        /// It creates a new thread that calls the AutoThreshold function
        /// 
        /// @param BioImage This is a class that holds the image data and some other information.
        public static void AutoThresholdThread(BioImage b)
        {
            bstats = b;
            Thread th = new Thread(AutoThreshold);
            th.Start();
        }
        /// The function finds the focus of a given BioImage at a specific channel and time by
        /// calculating the focus quality of each Z-plane and returning the coordinate with the highest
        /// focus quality.
        /// 
        /// @param BioImage A BioImage object that contains the image data.
        /// @param Channel The channel of the BioImage to analyze. A BioImage can have multiple
        /// channels, each representing a different fluorescent label or imaging modality.
        /// @param Time The time point at which the focus is being calculated.
        /// 
        /// @return an integer value which represents the coordinate of the image with the highest focus
        /// quality in a given channel and time.
        public static int FindFocus(BioImage im, int Channel, int Time)
        {
            long mf = 0;
            int fr = 0;
            List<double> dt = new List<double>();
            ZCT c = new ZCT(0, 0, 0);
            for (int i = 0; i < im.SizeZ; i++)
            {
                long f = CalculateFocusQuality(im.Buffers[im.GetFrameIndex(i, Channel, Time)]);
                dt.Add(f);
                if (f > mf)
                {
                    mf = f;
                    fr = im.GetFrameIndex(i, Channel, Time);
                }
            }

            Recorder.Record($"BioImage.FindFocus({im}, {Channel}, {Time});");
            return fr;
        }
        /// The function calculates the focus quality of a given bitmap image.
        /// 
        /// @param Bitmap A class representing a bitmap image, which contains information about the
        /// image's size, pixel data, and color channels.
        /// 
        /// @return The method is returning a long value which represents the calculated focus quality
        /// of the input Bitmap image.
        public static long CalculateFocusQuality(Bitmap b)
        {
            if (b.RGBChannelsCount == 1)
            {
                long sum = 0;
                long sumOfSquaresR = 0;
                for (int y = 0; y < b.SizeY; y++)
                    for (int x = 0; x < b.SizeX; x++)
                    {
                        ColorS pixel = b.GetPixel(x, y);
                        sum += pixel.R;
                        sumOfSquaresR += pixel.R * pixel.R;
                    }
                return sumOfSquaresR * b.SizeX * b.SizeY - sum * sum;
            }
            else
            {
                long sum = 0;
                long sumOfSquares = 0;
                for (int y = 0; y < b.SizeY; y++)
                    for (int x = 0; x < b.SizeX; x++)
                    {
                        ColorS pixel = b.GetPixel(x, y);
                        int p = (pixel.R + pixel.G + pixel.B) / 3;
                        sum += p;
                        sumOfSquares += p * p;
                    }
                Recorder.Record(BioLib.Recorder.GetCurrentMethodInfo(), true, b);
                return sumOfSquares * b.SizeX * b.SizeY - sum * sum;
            }
        }
        /// It disposes of all the buffers and channels in the image, removes the image from the Images
        /// list, and then forces the garbage collector to run
        public void Dispose()
        {
            string? ownedTemporaryZarr = temporaryZarrDirectory;
            temporaryZarrDirectory = null;
            try
            {
                imRead?.close();
            }
            catch
            {
            }
            imRead = null;

            try
            {
                zarrReader?.Dispose();
            }
            catch
            {
            }
            zarrReader = null;

            for (int i = 0; i < Buffers.Count; i++)
            {
                Buffers[i].Dispose();
            }
            for (int i = 0; i < Channels.Count; i++)
            {
                Channels[i].Dispose();
            }
            for (int i = 0; i < Annotations.Count; i++)
            {
                Annotations[i].Dispose();
            }
            DeleteTemporaryZarr(ownedTemporaryZarr);
        }
        /// This function returns the filename of the object, and the location of the object in the 3D
        /// space
        /// 
        /// @return The filename, and the location of the volume.
        public override string ToString()
        {
            return "BioLib.Images.GetImage(\"" + id + "\")";
        }
        public static int GetSeriesCount(string file)
        {
            file = file.Replace("\\", "/");
            var r = new ImageReader();
            try
            {
                ConfigureBioFormatsResolutions(r, file);
                r.setId(file);
                return r.getSeriesCount();
            }
            finally
            {
                try
                {
                    r.close();
                }
                catch
                {
                }
            }
        }

        /// This function divides each pixel in the image by a constant value
        /// 
        /// @param BioImage a class that contains a list of buffers (which are 2D arrays of floats)
        /// @param b the value to divide by
        /// 
        /// @return The image is being returned.
        public static BioImage operator /(BioImage a, float b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] / b;
            }
            return a;
        }
        public static BioImage operator *(BioImage a, float b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] / b;
            }
            return a;
        }
        /// This function adds a constant value to each pixel in the image
        /// 
        /// @param BioImage a class that contains a list of buffers (float[])
        /// @param b the value to add to the image
        /// 
        /// @return The image itself.
        public static BioImage operator +(BioImage a, float b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] + b;
            }
            return a;
        }
        /// Subtracts a scalar value from each pixel in the image
        /// 
        /// @param BioImage a class that contains a list of buffers (which are 2D arrays of floats)
        /// @param b the value to subtract from the image
        /// 
        /// @return The BioImage object is being returned.
        public static BioImage operator -(BioImage a, float b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] - b;
            }
            return a;
        }


        /// This function divides each pixel in the image by the value of the color
        /// 
        /// @param BioImage a class that contains a list of ColorS objects.
        /// @param ColorS a struct that contains a byte for each color channel (R, G, B, A)
        /// 
        /// @return A BioImage object.
        public static BioImage operator /(BioImage a, ColorS b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] / b;
            }
            return a;
        }
        /// This function takes a BioImage object and a ColorS object and returns a BioImage object
        /// 
        /// @param BioImage a class that contains a list of ColorS objects.
        /// @param ColorS a struct that contains a byte for each color channel (R, G, B, A)
        /// 
        /// @return A BioImage object
        public static BioImage operator *(BioImage a, ColorS b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] * b;
            }
            return a;
        }
        /// It takes a BioImage object and a ColorS object and adds the ColorS object to each buffer in
        /// the BioImage object
        /// 
        /// @param BioImage a class that contains a list of ColorS objects.
        /// @param ColorS a struct that contains a byte for each color channel (R, G, B, A)
        /// 
        /// @return A BioImage object
        public static BioImage operator +(BioImage a, ColorS b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] + b;
            }
            return a;
        }
        /// The function subtracts a color from each pixel in the image
        /// 
        /// @param BioImage a class that contains a list of ColorS objects.
        /// @param ColorS a struct that contains a byte for each color channel (R, G, B, A)
        /// 
        /// @return The image itself.
        public static BioImage operator -(BioImage a, ColorS b)
        {
            for (int i = 0; i < a.Buffers.Count; i++)
            {
                a.Buffers[i] = a.Buffers[i] - b;
            }
            return a;
        }
    }
}









