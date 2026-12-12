using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MedVision.AnnotationViewer
{
    internal static partial class Tests
    {
        private static string MakePointsFixture()
        {
            string root = Path.Combine(qa, "points-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            foreach (var name in new[] { "a[1,2]", "b", "empty", "zero" })
                File.Copy(Path.Combine(dataset, "train", "images", "sample_001.png"), Path.Combine(root, name + ".png"));
            File.WriteAllText(Path.Combine(root, "a[1,2].json"),
                "{\"Version\":[\"2.0.0.6\"],\"label\":[\"孢子\",\"假菌丝\"],\"number\":[1,1]," +
                "\"points\":[[270,220,405,375,1,7549],[610,390,765,505,0,2533]]}");
            File.WriteAllText(Path.Combine(root, "b.json"),
                "{\"label\":[\"假菌丝\"],\"number\":{\"假菌丝\":1,\"孢子\":0},\"points\":[[10.5,20,40,60,0]]}");
            File.WriteAllText(Path.Combine(root, "empty.json"), "{\"label\":[],\"number\":[],\"points\":[]}");
            File.WriteAllText(Path.Combine(root, "zero.json"), "{\"label\":[],\"number\":{\"孢子\":0},\"points\":[]}");
            return root;
        }

        private static void TestPointsJson()
        {
            var root = MakePointsFixture();
            var records = DatasetScanner.BuildRecordsRecursively(root);
            Check(records.Count == 4 && records.All(r => r.AnnotationKind == AnnotationFormats.Points) &&
                records.Count(r => r.ShapeCount == 0) == 2, "Points JSON includes zero-box images with either count format");
            var record = records.Single(r => r.ShapeCount == 2);
            byte[] before = File.ReadAllBytes(record.AnnotationPath);
            var shapes = AnnotationReader.LoadAnnotations(record, 960, 720);
            Check(shapes.Select(s => s.Label).SequenceEqual(new[] { "假菌丝", "孢子" }) &&
                shapes.All(s => s.ShapeType == "rectangle" && !s.ClassId.HasValue && !s.Confidence.HasValue) &&
                shapes[0].Bounds == new RectangleF(270, 220, 135, 155), "points use pixel corners and file-local names in row order");
            var stats = StatisticsService.BuildStatsRows(root, records);
            var selected = stats.Single(s => s.LabelName == "假菌丝");
            Check(selected.BoxCount == 2 && selected.ImageCount == 2 && stats.Single(s => s.IsTotal).BoxCount == 3 &&
                File.ReadAllBytes(record.AnnotationPath).SequenceEqual(before), "statistics merge local labels without rewriting JSON");
            var changes = AnnotationEditor.RemoveCategories(root, records, new[] { selected }, CancellationToken.None);
            var transaction = EditTransaction.Apply(root, changes, CancellationToken.None);
            var after = AnnotationReader.LoadJsonObject(record.AnnotationPath);
            var other = AnnotationReader.LoadJsonObject(Path.Combine(root, "b.json"));
            Check(!after.ContainsKey("shapes") && ((object[])after["number"]).Cast<int>().SequenceEqual(new[] { 1, 0 }) &&
                (int)((object[])((object[])after["points"]).Single())[5] == 2533 && ((object[])after["Version"]).Length == 1 &&
                AnnotationReader.LoadAnnotations(record, 960, 720).Single().Label == "孢子",
                "deleting a class keeps Points JSON rows, additional fields and label indexes intact");
            Check(((object[])other["points"]).Length == 0 && (int)((Dictionary<string, object>)other["number"])["假菌丝"] == 0,
                "deleting the final row preserves named counts");
            transaction.Undo();
            Check(File.ReadAllBytes(record.AnnotationPath).SequenceEqual(before), "undo restores Points JSON byte for byte");

            var edge = new AnnotationShape("假菌丝", "rectangle", new[] { new PointF(390, 100), new PointF(400, 150) });
            using (var bitmap = new Bitmap(400, 180))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                AnnotationRenderer.Draw(graphics, new[] { edge }, new AnnotationShape[0], 1, ViewMode.Annotations, true, 0.5F);
                Check(bitmap.GetPixel(365, 95).A > 0 && bitmap.GetPixel(390, 125).A > 0 && bitmap.GetPixel(365, 125).A == 0,
                    "right-edge label moves inside the canvas without moving the rectangle");
                graphics.Clear(Color.Transparent);
                graphics.SetClip(new Rectangle(0, 0, 180, 180));
                AnnotationRenderer.Draw(graphics, new[] { edge }, new AnnotationShape[0], 1, ViewMode.Annotations, true, 0.5F,
                    canvasWidth: bitmap.Width);
                Check(bitmap.GetPixel(145, 95).A == 0, "partial repaint does not anchor labels to the clip edge");
            }

            string path = Path.Combine(root, "test.json");
            File.WriteAllText(path, "{\"shapes\":[{\"label\":\"原标签\",\"points\":[[1,2],[3,4]]}],\"label\":[],\"points\":[]}");
            var rectangle = AnnotationReader.LoadLabelMeAnnotations(path).Single();
            Check(rectangle.Label == "原标签" && rectangle.ShapeType == "rectangle",
                "LabelMe shapes take precedence and missing type defaults to rectangle for two points");
            foreach (string invalid in new[] { "{}", "{\"shapes\":null,\"label\":[],\"points\":[]}",
                "{\"label\":[\"A\"],\"points\":[[0,0,1,2,1]]}", "{\"label\":[\"A\"],\"points\":[[0,0,1,2,0.5]]}",
                "{\"label\":[\"A\"],\"points\":[[0,0,1]]}", "{\"label\":[\"A\"],\"points\":[[null,0,1,2,0]]}",
                "{\"label\":[\"A\"],\"points\":[[0,1,1,1,0]]}" })
            {
                File.WriteAllText(path, invalid);
                Throws<InvalidDataException>(() => AnnotationReader.LoadLabelMeAnnotations(path), "reject invalid JSON annotation " + invalid);
            }
        }

        private static async Task TestPointsJsonUi(ViewerForm form)
        {
            await form.OpenFolderAsync(MakePointsFixture());
            var files = Field<ListBox>(form, "fileList");
            var records = Field<List<ImageRecord>>(form, "visibleRecords");
            var list = Field<ListView>(form, "annotationList");
            files.SelectedIndex = records.FindIndex(r => r.ShapeCount == 2);
            Check(Field<Image>(form, "sourceImage") != null && list.Items.Count == 2 &&
                list.Items[0].SubItems[1].Text == "假菌丝" && list.Items[0].SubItems[2].Text == "rectangle",
                "Points JSON opens in the viewer with rectangle rows and Chinese labels");
            SaveForm(form, "ui-points-json.png");
            files.SelectedIndex = records.FindIndex(r => r.ShapeCount == 0);
            Check(Field<Image>(form, "sourceImage") != null && list.Items.Count == 0 &&
                Field<List<AnnotationShape>>(form, "currentShapes").Count == 0, "empty Points JSON shows image without stale boxes");
            await form.OpenFolderAsync(dataset);
        }
    }
}
