using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

namespace MedVision.AnnotationViewer
{
    internal enum ViewMode { Annotations, Overlay, GroundTruth, Errors, Predictions }

    /// <summary>One renderer shared by the live canvas and full resolution exports.</summary>
    internal static class AnnotationRenderer
    {
        private static readonly Color Green = Color.FromArgb(42, 216, 144);
        private static readonly Color Orange = Color.FromArgb(255, 170, 67);
        private static readonly Color Red = Color.FromArgb(255, 87, 111);
        private static readonly Color Blue = Color.FromArgb(91, 160, 255);

        public static void Draw(Graphics g, IList<AnnotationShape> gt, IList<AnnotationShape> pred,
            float scale, ViewMode mode, bool labels, float iou, MatchResult cachedMatch = null,
            ISet<int> hiddenGtIndexes = null, ISet<AnnotationShape> hiddenPredShapes = null,
            bool showGt = true, bool showPred = true, int canvasWidth = 0)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // A live repaint may cover only a strip of the image. Anchor labels to the full canvas.
            float rightEdge = canvasWidth > 0 ? canvasWidth : g.VisibleClipBounds.Right;
            using (Font font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold))
            {
                if (mode == ViewMode.Predictions)
                {
                    if (showPred)
                        for (int i = 0; i < pred.Count; i++)
                            if (hiddenPredShapes == null || !hiddenPredShapes.Contains(pred[i]))
                                DrawShape(g, pred[i], scale, ClassColor(pred[i]), "P" + (i + 1), false, labels, font, rightEdge);
                    return;
                }
                if (mode == ViewMode.Annotations)
                {
                    for (int i = 0; i < gt.Count; i++)
                        if (showGt && (hiddenGtIndexes == null || !hiddenGtIndexes.Contains(i)))
                            DrawShape(g, gt[i], scale, ClassColor(gt[i]), (i + 1).ToString(), false, labels, font, rightEdge);
                    return;
                }
                if (mode == ViewMode.Errors)
                {
                    MatchResult match = cachedMatch ?? DetectionMatcher.MatchDetections(gt, pred, iou);
                    // Match the complete input first; source visibility must never reclassify TP / FP / FN.
                    foreach (int index in match.MatchedPredIndexes)
                        if (showPred && (hiddenPredShapes == null || !hiddenPredShapes.Contains(pred[index])))
                            DrawShape(g, pred[index], scale, Green, "TP", false, labels, font, rightEdge);
                    foreach (int index in match.FalsePositiveIndexes)
                        if (showPred && (hiddenPredShapes == null || !hiddenPredShapes.Contains(pred[index])))
                            DrawShape(g, pred[index], scale, Red, "FP", false, labels, font, rightEdge);
                    foreach (int index in match.FalseNegativeIndexes)
                        if (showGt && (hiddenGtIndexes == null || !hiddenGtIndexes.Contains(index)))
                            DrawShape(g, gt[index], scale, Blue, "FN", true, labels, font, rightEdge);
                    if (showGt || showPred) Legend(g, showPred ? "TP 正确预测   ·   FP 误检" +
                        (showGt ? "   ·   FN 漏检" : string.Empty) : "FN 漏检", font);
                }
                else
                {
                    for (int i = 0; i < gt.Count; i++)
                        if (showGt && (hiddenGtIndexes == null || !hiddenGtIndexes.Contains(i)))
                            DrawShape(g, gt[i], scale, Green, "GT", false, labels, font, rightEdge);
                    bool drawPred = mode == ViewMode.Overlay && showPred;
                    if (drawPred)
                        foreach (AnnotationShape shape in pred)
                            if (hiddenPredShapes == null || !hiddenPredShapes.Contains(shape))
                                DrawShape(g, shape, scale, Orange, "Pred", true, labels, font, rightEdge);
                    if (showGt || drawPred) Legend(g, showGt ? (drawPred ?
                        "GT 绿色实线   ·   Pred 橙色虚线" : "GT 真实标注") : "Pred 橙色虚线", font);
                }
            }
        }

        internal static Color ClassColor(AnnotationShape shape)
        {
            string key = (shape.Label ?? string.Empty).Trim();
            if (shape.ClassId.HasValue)
            {
                string prefix = shape.ClassId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";
                if (key.StartsWith(prefix, StringComparison.Ordinal)) key = key.Substring(prefix.Length).Trim();
            }
            // Stable across images, filtering, deletion and app restarts; no palette wrap after six classes.
            uint hash = 2166136261;
            unchecked
            {
                foreach (char c in key.ToUpperInvariant()) hash = (hash ^ c) * 16777619;
                hash ^= hash >> 16; hash *= 0x85ebca6b;
                hash ^= hash >> 13; hash *= 0xc2b2ae35;
                hash ^= hash >> 16;
            }
            double hue = (hash % 3600) / 600.0;
            double x = 1 - Math.Abs(hue % 2 - 1);
            double r = hue < 1 || hue >= 5 ? 1 : hue < 2 ? x : hue >= 4 ? x : 0;
            double g = hue >= 1 && hue < 3 ? 1 : hue < 1 ? x : hue < 4 ? x : 0;
            double b = hue >= 3 && hue < 5 ? 1 : hue >= 2 && hue < 3 ? x : hue >= 5 ? x : 0;
            return Color.FromArgb((int)(65 + 190 * r), (int)(65 + 190 * g), (int)(65 + 190 * b));
        }

        private static void DrawShape(Graphics g, AnnotationShape shape, float scale, Color color,
            string prefix, bool dashed, bool labels, Font font, float rightEdge)
        {
            if (!shape.Bounds.HasValue) return;
            RectangleF bounds = shape.Bounds.Value;
            RectangleF box = new RectangleF(bounds.X * scale, bounds.Y * scale, bounds.Width * scale, bounds.Height * scale);
            using (Pen pen = new Pen(color, 2F))
            {
                if (dashed) pen.DashStyle = DashStyle.Dash;
                if (shape.Points.Count > 2 && string.Equals(shape.ShapeType, "polygon", StringComparison.OrdinalIgnoreCase))
                    g.DrawPolygon(pen, shape.Points.Select(p => new PointF(p.X * scale, p.Y * scale)).ToArray());
                else g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
            }
            if (!labels) return;
            string text = prefix + " · " + shape.Label;
            if (shape.Confidence.HasValue) text += " " + shape.ConfidenceText;
            SizeF size = g.MeasureString(text, font);
            float x = Math.Max(0, Math.Min(box.X, rightEdge - size.Width - 8));
            float y = Math.Max(0, box.Y - size.Height - 5);
            using (Brush background = new SolidBrush(Color.FromArgb(230, color)))
            using (Brush ink = new SolidBrush(Color.FromArgb(18, 29, 40)))
            {
                g.FillRectangle(background, x, y, size.Width + 8, size.Height + 4);
                g.DrawString(text, font, ink, x + 4, y + 2);
            }
        }

        private static void Legend(Graphics g, string text, Font font)
        {
            SizeF size = g.MeasureString(text, font);
            using (Brush background = new SolidBrush(Color.FromArgb(220, 20, 30, 43)))
            {
                g.FillRectangle(background, 12, 12, size.Width + 20, size.Height + 14);
                g.DrawString(text, font, Brushes.White, 22, 19);
            }
        }

        public static void Save(Image image, IList<AnnotationShape> gt, IList<AnnotationShape> pred,
            ViewMode mode, float iou, string outputPath)
        {
            using (Bitmap bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format24bppRgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.DrawImageUnscaled(image, 0, 0);
                Draw(graphics, gt, pred, 1F, mode, true, iou);
                bitmap.Save(outputPath, ImageFormat.Jpeg);
            }
        }
    }
}
