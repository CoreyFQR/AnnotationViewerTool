using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace MedVision.AnnotationViewer
{
    // Rows contain two pixel corners, a file-local label index and an optional score in ten-thousandths.
    internal static class PointsJson
    {
        internal static List<AnnotationShape> Read(Dictionary<string, object> root, string path)
        {
            object labelValue, pointsValue;
            if (!root.TryGetValue("label", out labelValue) || !(labelValue is object[]) ||
                !root.TryGetValue("points", out pointsValue) || !(pointsValue is object[]))
                throw new InvalidDataException(Path.GetFileName(path) + "：缺少 shapes 数组，也未找到有效的 label 和 points 数组。");

            var labels = (object[])labelValue;
            var rows = (object[])pointsValue;
            var shapes = new List<AnnotationShape>(rows.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i] as object[];
                if (row == null || row.Length < 5 || !(row[4] is int))
                    throw InvalidRow(path, i, "需要四个矩形坐标和整数类别索引");
                int index = (int)row[4];
                if (index < 0 || index >= labels.Length || string.IsNullOrWhiteSpace(labels[index] as string))
                    throw InvalidRow(path, i, "类别索引无效或对应的标签为空");

                float left, top, right, bottom;
                if (!TryCoordinate(row[0], out left) || !TryCoordinate(row[1], out top) ||
                    !TryCoordinate(row[2], out right) || !TryCoordinate(row[3], out bottom) ||
                    right <= left || bottom <= top)
                    throw InvalidRow(path, i, "矩形坐标无效或宽高不大于零");

                float? confidence = null;
                if (row.Length >= 6 && row[5] != null)
                {
                    if (!(row[5] is int) || (int)row[5] < 0 || (int)row[5] > 10000)
                        throw InvalidRow(path, i, "第六列的置信度须为 0 到 10000 之间的整数");
                    confidence = (int)row[5] / 10000F;
                }

                // Local indexes can mean different classes across images. Match by name, as in LabelMe.
                shapes.Add(new AnnotationShape((string)labels[index], "rectangle",
                    new[] { new PointF(left, top), new PointF(right, bottom) }, null, confidence));
            }
            return shapes;
        }

        private static bool TryCoordinate(object value, out float coordinate)
        {
            coordinate = 0;
            if (!(value is int || value is long || value is decimal || value is double)) return false;
            coordinate = Convert.ToSingle(value);
            return !float.IsNaN(coordinate) && !float.IsInfinity(coordinate);
        }

        private static InvalidDataException InvalidRow(string path, int index, string reason)
        {
            return new InvalidDataException(Path.GetFileName(path) + "：points 第 " + (index + 1) + " 行" + reason + "。");
        }

        internal static int Remove(Dictionary<string, object> root, string path, ISet<int> remove)
        {
            // Validate the exact snapshot being edited. Keep the original rows, including extra columns.
            var shapes = Read(root, path);
            var rows = (object[])root["points"];
            var kept = rows.Where((row, i) => !remove.Contains(i)).ToArray();
            object number;
            if (root.TryGetValue("number", out number))
            {
                if (number is object[])
                {
                    int[] counts = new int[((object[])root["label"]).Length];
                    foreach (object[] row in kept) counts[(int)row[4]]++;
                    root["number"] = counts;
                }
                else if (number is Dictionary<string, object>)
                {
                    var counts = (Dictionary<string, object>)number;
                    foreach (var group in shapes.Select((shape, i) => new { shape.Label, Index = i }).GroupBy(s => s.Label))
                        counts[group.Key] = group.Count(s => !remove.Contains(s.Index));
                }
                else throw new InvalidDataException("无法更新此 JSON 的 number 字段，已取消删除。");
            }
            root["points"] = kept;
            return rows.Length;
        }
    }
}
