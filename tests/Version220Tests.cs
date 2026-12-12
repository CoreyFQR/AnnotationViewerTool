using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MedVision.AnnotationViewer
{
    internal static partial class Tests
    {
        private static void TestIndependentVisibilityRendering()
        {
            var tp = new AnnotationShape("cell", "rectangle", new[] { new PointF(30, 100), new PointF(100, 180) });
            var fn = new AnnotationShape("cell", "rectangle", new[] { new PointF(230, 100), new PointF(300, 180) });
            var fp = new AnnotationShape("other", "rectangle", new[] { new PointF(400, 100), new PointF(470, 180) });
            var gt = new[] { tp, fn };
            var pred = new[] { tp, fp };
            var match = DetectionMatcher.MatchDetections(gt, pred, 0.5F);
            Rectangle tpArea = new Rectangle(20, 60, 150, 140);
            Rectangle fnArea = new Rectangle(210, 60, 160, 140);
            // Leave space for the full prediction label so it does not overlap the FN test region at high DPI.
            const int width = 640;
            Rectangle fpArea = new Rectangle(390, 60, width - 390, 140);
            foreach (ViewMode mode in new[] { ViewMode.Overlay, ViewMode.Errors })
            foreach (bool showGt in new[] { false, true })
            foreach (bool showPred in new[] { false, true })
            using (var actual = new Bitmap(width, 220))
            using (var empty = new Bitmap(width, 220))
            using (var graphics = Graphics.FromImage(actual))
            {
                AnnotationRenderer.Draw(graphics, gt, pred, 1, mode, true, 0.5F, match, null, null, showGt, showPred);
                Check(RegionEquals(actual, empty, fnArea) == !showGt &&
                    RegionEquals(actual, empty, fpArea) == !showPred &&
                    RegionEquals(actual, empty, tpArea) == !(mode == ViewMode.Errors ? showPred : showGt || showPred),
                    "independent source switches render correct boxes and labels: " + mode + " GT=" + showGt + " Pred=" + showPred);
                if (!showGt && !showPred)
                    Check(RegionEquals(actual, empty, new Rectangle(0, 0, width, 220)), "both switches off leave no overlays or legend");
                graphics.Clear(Color.Transparent);
                AnnotationRenderer.Draw(graphics, gt, pred, 1, mode, true, 0.5F, match,
                    new HashSet<int> { 0, 1 }, new HashSet<AnnotationShape> { tp, fp });
                Check(RegionEquals(actual, empty, tpArea) && RegionEquals(actual, empty, fnArea) && RegionEquals(actual, empty, fpArea),
                    "bulk deselect hides GT, TP and FP boxes and labels in " + mode);
            }
            using (var actual = new Bitmap(width, 220))
            using (var empty = new Bitmap(width, 220))
            using (var graphics = Graphics.FromImage(actual))
            {
                AnnotationRenderer.Draw(graphics, gt, pred, 1, ViewMode.Errors, true, 0.5F, match, new HashSet<int> { 0 });
                Check(!RegionEquals(actual, empty, tpArea), "TP follows its prediction row independently of the matched GT checkbox");
                graphics.Clear(Color.Transparent);
                AnnotationRenderer.Draw(graphics, gt, pred, 1, ViewMode.Errors, true, 0.5F, match, null, new HashSet<AnnotationShape> { tp });
                Check(RegionEquals(actual, empty, tpArea) && !RegionEquals(actual, empty, fpArea) && !RegionEquals(actual, empty, fnArea) &&
                    match.TruePositiveCount == 1 && match.FalsePositiveCount == 1 && match.FalseNegativeCount == 1,
                    "hiding TP retains independent FP and FN and never changes matching statistics");
            }
        }

        private static async Task TestVersion220Ui(ViewerForm form)
        {
            string root = Path.Combine(qa, "visibility-220-" + Guid.NewGuid().ToString("N"));
            string predFolder = Path.Combine(root, "predictions");
            Directory.CreateDirectory(predFolder);
            File.WriteAllText(Path.Combine(root, "classes.txt"), "cell\nhypha\npred-only\n");
            foreach (string name in new[] { "a", "empty" })
                File.Copy(Path.Combine(dataset, "train", "images", "sample_001.png"), Path.Combine(root, name + ".png"));
            // Named LabelMe GT and numbered YOLO predictions must share the same category filter.
            string gtPath = Path.Combine(root, "a.json");
            File.WriteAllText(gtPath, "{\"shapes\":[" +
                "{\"label\":\"cell\",\"shape_type\":\"rectangle\",\"points\":[[144,288],[240,432]]}," +
                "{\"label\":\"hypha\",\"shape_type\":\"rectangle\",\"points\":[[432,288],[528,432]]}]}");
            File.WriteAllText(Path.Combine(root, "empty.json"), "{\"shapes\":[]}");
            string predPath = Path.Combine(predFolder, "a.txt");
            File.WriteAllText(predPath, "0 0.2 0.5 0.1 0.2 0.9\n1 0.8 0.5 0.1 0.2 0.3\n2 0.8 0.8 0.1 0.1 0.8\n");
            File.WriteAllText(Path.Combine(predFolder, "empty.txt"), "0 0.5 0.5 0.1 0.2 0.9\n");
            byte[] gtBytes = File.ReadAllBytes(gtPath), predBytes = File.ReadAllBytes(predPath);
            await form.OpenFolderAsync(root);
            var gtToggle = Field<CheckBox>(form, "showGtCheckBox");
            var predToggle = Field<CheckBox>(form, "showPredCheckBox");
            var errors = Field<CheckBox>(form, "errorAnalysisCheckBox");
            var list = Field<ListView>(form, "annotationList");
            var filter = Field<ComboBox>(form, "annotationLabelFilter");
            var all = Field<Button>(form, "selectAllAnnotationsButton");
            var none = Field<Button>(form, "selectNoAnnotationsButton");
            var confidence = Field<NumericUpDown>(form, "confidenceNumeric");
            var hiddenPred = Field<HashSet<AnnotationShape>>(form, "hiddenPredictionShapes");
            var hiddenGt = Field<HashSet<int>>(form, "hiddenAnnotationIndexes");
            Check(gtToggle.Checked && predToggle.Checked && gtToggle.Enabled && !predToggle.Enabled && !errors.Enabled,
                "source defaults show both, GT remains usable without predictions");
            gtToggle.Checked = false;
            Invoke(form, "SelectCanvasAnnotation", new Point(1, 1));
            Check(Field<int>(form, "selectedAnnotationIndex") == -1, "hidden GT cannot be selected without prediction data");
            gtToggle.Checked = true;
            Field<TextBox>(form, "predFolderText").Text = predFolder;
            Check(predToggle.Enabled && errors.Enabled && list.Items.Count == 5 && list.CheckedItems.Count == 5,
                "prediction loading adds individually checked prediction rows");
            Check(filter.Items.Count == 4 && filter.FindStringExact("pred-only") > 0,
                "category filter unifies LabelMe and YOLO names and includes prediction-only labels");
            none.PerformClick();
            Check(hiddenGt.SetEquals(new[] { 0, 1 }) && hiddenPred.Count == 3 && list.CheckedItems.Count == 0,
                "all-label deselect covers GT and predictions");
            filter.SelectedIndex = filter.FindStringExact("cell");
            Check(list.Items.Count == 2, "same-label filter includes GT and prediction together");
            all.PerformClick();
            Check(hiddenGt.SetEquals(new[] { 1 }) && hiddenPred.Count == 2 && list.CheckedItems.Count == 2,
                "filtered select-all restores only matching GT and predictions");
            filter.SelectedIndex = filter.FindStringExact("pred-only");
            Check(list.Items.Count == 1 && all.Enabled && none.Enabled, "prediction-only category supports bulk selection");
            all.PerformClick();
            none.PerformClick();
            Check(hiddenPred.Count == 2 && hiddenGt.SetEquals(new[] { 1 }), "prediction-only bulk selection leaves GT unchanged");
            filter.SelectedIndex = 0;
            all.PerformClick();
            list.Items[3].Checked = false;
            AnnotationShape hidden = (AnnotationShape)list.Items[3].Tag;
            confidence.Value = 0.5M;
            Check(list.Items.Count == 4 && !list.Items.Cast<ListViewItem>().Any(i => ReferenceEquals(i.Tag, hidden)),
                "confidence filtering removes below-threshold prediction rows");
            confidence.Value = 0.25M;
            Check(!list.Items.Cast<ListViewItem>().Single(i => ReferenceEquals(i.Tag, hidden)).Checked && hiddenPred.Count == 1,
                "confidence round-trip preserves hidden prediction identity without shifting to another row");
            all.PerformClick();
            list.Items[2].Selected = true;
            list.Focus();
            FormKey(form, Keys.Delete);
            await WaitForEdit(form);
            Check(Field<int>(form, "selectedAnnotationIndex") == -1 && File.ReadAllBytes(gtPath).SequenceEqual(gtBytes) &&
                File.ReadAllBytes(predPath).SequenceEqual(predBytes), "prediction row selection cannot delete GT or prediction source files");
            Invoke(form, "SelectAnnotation", -1);
            Check(list.SelectedItems.Count == 0, "clearing selection never selects prediction rows");
            errors.Checked = true;
            foreach (bool showGt in new[] { false, true })
            foreach (bool showPred in new[] { false, true })
            {
                gtToggle.Checked = showGt;
                predToggle.Checked = showPred;
                Check(errors.Checked, "source switches retain error analysis mode");
            }
            // Refresh a match after confidence changes, then visibility alone must preserve its identity.
            var matchMethod = typeof(ViewerForm).GetMethod("GetCurrentMatch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var before = matchMethod.Invoke(form, null);
            none.PerformClick();
            errors.Checked = false;
            errors.Checked = true;
            Check(ReferenceEquals(before, matchMethod.Invoke(form, null)), "bulk visibility and mode changes preserve matching cache");
            all.PerformClick();
            var options = (FlowLayoutPanel)errors.Parent;
            Check(errors.Text == "错误分析" && gtToggle.Text == "显示GT" && predToggle.Text == "显示预测" &&
                options.Controls[0] == errors && options.Controls[1] == gtToggle && options.Controls[2] == predToggle &&
                errors.Right <= gtToggle.Left && gtToggle.Right <= predToggle.Left,
                "2.2.0 display controls have the requested labels and order");
            SaveForm(form, "ui-" + AppInfo.Version + "-comparison.png");
            Size oldSize = form.Size;
            form.Size = new Size(1120, 720);
            form.PerformLayout();
            foreach (CheckBox toggle in new[] { errors, gtToggle, predToggle })
                Check(options.ClientRectangle.Contains(toggle.Bounds) && toggle.Width >= toggle.GetPreferredSize(Size.Empty).Width,
                    "minimum window fits complete display switch: " + toggle.Text);
            // The native list's client area already excludes the horizontal scrollbar.
            Rectangle firstRow = list.Items[0].Bounds;
            Check(firstRow.Top >= 0 && firstRow.Bottom <= list.ClientRectangle.Bottom,
                "minimum window displays a complete annotation row below its header and above its scrollbar");
            SaveForm(form, "ui-" + AppInfo.Version + "-compact.png");
            form.Size = oldSize;
            none.PerformClick();
            Field<ListBox>(form, "fileList").SelectedIndex = 1;
            Check(list.Items.Count == 1 && list.CheckedItems.Count == 1 && all.Enabled && none.Enabled && hiddenPred.Count == 0,
                "image with only predictions supports selection and resets previous visibility");
            none.PerformClick();
            Check(hiddenPred.Count == 1 && hiddenGt.Count == 0, "prediction-only image deselect hides its prediction");
            Field<ListBox>(form, "fileList").SelectedIndex = 0;
            Check(list.Items.Count == 5 && list.CheckedItems.Count == 5, "switching images resets both GT and prediction checkboxes");
            Field<TextBox>(form, "predFolderText").Clear();
            Check(list.Items.Count == 2 && filter.Items.Count == 3 && hiddenPred.Count == 0 && !errors.Checked && !predToggle.Enabled,
                "removing prediction directory clears prediction rows, labels, visibility and error mode");
            Field<TextBox>(form, "predFolderText").Text = predFolder;
            Field<TextBox>(form, "predFolderText").Text = Path.Combine(root, "missing");
            Check(list.Items.Count == 2 && hiddenPred.Count == 0 && !predToggle.Enabled, "invalid prediction directory removes stale prediction controls");
            Field<TextBox>(form, "predFolderText").Clear();
            Check(File.ReadAllBytes(gtPath).SequenceEqual(gtBytes) && File.ReadAllBytes(predPath).SequenceEqual(predBytes),
                "2.2.0 visibility operations preserve GT and prediction file bytes");
            await form.OpenFolderAsync(dataset);
        }
    }
}
