using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DeadSignalNative
{
    internal sealed class DrawingResourceCache : IDisposable
    {
        private readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>(StringComparer.Ordinal);
        private readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        private readonly Dictionary<string, Pen> pens = new Dictionary<string, Pen>(StringComparer.Ordinal);
        private readonly Dictionary<string, StringFormat> stringFormats = new Dictionary<string, StringFormat>(StringComparer.Ordinal);
        private readonly Dictionary<float, ImageAttributes> alphaAttributes = new Dictionary<float, ImageAttributes>();
        private bool disposed;

        public Font Font(float size, FontStyle style)
        {
            return Font("Segoe UI", size, style);
        }

        public Font Font(string family, float size, FontStyle style)
        {
            string key = family + "|" + Math.Round(size, 2).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "|" + ((int)style).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Font font;
            if (!fonts.TryGetValue(key, out font))
            {
                font = new Font(family, size, style);
                fonts[key] = font;
            }
            return font;
        }

        public SolidBrush Brush(Color color)
        {
            int key = color.ToArgb();
            SolidBrush brush;
            if (!brushes.TryGetValue(key, out brush))
            {
                brush = new SolidBrush(color);
                brushes[key] = brush;
            }
            return brush;
        }

        public Pen Pen(Color color, float width)
        {
            string key = color.ToArgb().ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + Math.Round(width, 2).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            Pen pen;
            if (!pens.TryGetValue(key, out pen))
            {
                pen = new Pen(color, width);
                pens[key] = pen;
            }
            return pen;
        }

        public StringFormat Format(StringAlignment alignment, StringAlignment lineAlignment, StringTrimming trimming, StringFormatFlags flags)
        {
            string key = ((int)alignment).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                ((int)lineAlignment).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                ((int)trimming).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                ((int)flags).ToString(System.Globalization.CultureInfo.InvariantCulture);
            StringFormat format;
            if (!stringFormats.TryGetValue(key, out format))
            {
                format = new StringFormat
                {
                    Alignment = alignment,
                    LineAlignment = lineAlignment,
                    Trimming = trimming,
                    FormatFlags = flags
                };
                stringFormats[key] = format;
            }
            return format;
        }

        public ImageAttributes AlphaAttributes(float alpha)
        {
            alpha = Math.Max(0f, Math.Min(1f, (float)Math.Round(alpha, 3)));
            ImageAttributes attributes;
            if (!alphaAttributes.TryGetValue(alpha, out attributes))
            {
                ColorMatrix matrix = new ColorMatrix();
                matrix.Matrix33 = alpha;
                attributes = new ImageAttributes();
                attributes.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                alphaAttributes[alpha] = attributes;
            }
            return attributes;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (Font font in fonts.Values) font.Dispose();
            foreach (SolidBrush brush in brushes.Values) brush.Dispose();
            foreach (Pen pen in pens.Values) pen.Dispose();
            foreach (StringFormat format in stringFormats.Values) format.Dispose();
            foreach (ImageAttributes attributes in alphaAttributes.Values) attributes.Dispose();
            fonts.Clear();
            brushes.Clear();
            pens.Clear();
            stringFormats.Clear();
            alphaAttributes.Clear();
        }
    }
}
