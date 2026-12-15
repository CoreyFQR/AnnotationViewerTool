using System;
using System.Linq;
using System.Windows.Forms;

namespace MedVision.AnnotationViewer
{
    internal sealed partial class ViewerForm
    {
        private readonly ComboBox annotationLabelFilter = new ModernComboBox();
        private readonly Button selectAllAnnotationsButton = new ModernButton();
        private readonly Button selectNoAnnotationsButton = new ModernButton();
        private bool updatingAnnotationList;

        private sealed class AnnotationLabelOption
        {
            public readonly string Label;
            public AnnotationLabelOption(string label) { Label = label; }
            public override string ToString()
            {
                if (Label == null) return "全部标签";
                if (Label.Length == 0) return "（空标签）";
                return Label == "全部标签" ? "标签：" + Label : Label;
            }
        }

        private void ResetAnnotationLabelFilter(bool preserveSelection = false)
        {
            var previous = preserveSelection ? annotationLabelFilter.SelectedItem as AnnotationLabelOption : null;
            updatingAnnotationList = true;
            annotationLabelFilter.BeginUpdate();
            try
            {
                annotationLabelFilter.Items.Clear();
                annotationLabelFilter.Items.Add(new AnnotationLabelOption(null));
                foreach (string label in currentShapes.Concat(currentPredShapes).Select(AnnotationFilterLabel)
                    .Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase))
                    annotationLabelFilter.Items.Add(new AnnotationLabelOption(label));
                annotationLabelFilter.SelectedIndex = 0;
                if (previous != null && previous.Label != null)
                    for (int i = 1; i < annotationLabelFilter.Items.Count; i++)
                        if (((AnnotationLabelOption)annotationLabelFilter.Items[i]).Label == previous.Label)
                            annotationLabelFilter.SelectedIndex = i;
                bool hasShapes = currentShapes.Count + currentPredShapes.Count > 0;
                annotationLabelFilter.Enabled = hasShapes;
                selectAllAnnotationsButton.Enabled = selectNoAnnotationsButton.Enabled = hasShapes;
            }
            finally
            {
                annotationLabelFilter.EndUpdate();
                updatingAnnotationList = false;
            }
        }

        private bool MatchesAnnotationLabel(AnnotationShape shape)
        {
            var option = annotationLabelFilter.SelectedItem as AnnotationLabelOption;
            return option == null || option.Label == null ||
                string.Equals(AnnotationFilterLabel(shape), option.Label, StringComparison.Ordinal);
        }

        private static string AnnotationFilterLabel(AnnotationShape shape)
        {
            string label = shape.Label ?? string.Empty;
            if (shape.ClassId.HasValue)
            {
                string prefix = shape.ClassId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";
                if (label.StartsWith(prefix, StringComparison.Ordinal)) return label.Substring(prefix.Length).Trim();
            }
            return label;
        }

        private static int AnnotationIndex(ListViewItem item)
        {
            return item != null && item.Tag is int ? (int)item.Tag : -1;
        }

        private void SetFilteredAnnotationsChecked(bool isChecked)
        {
            annotationList.BeginUpdate();
            try
            {
                foreach (ListViewItem item in annotationList.Items) item.Checked = isChecked;
            }
            finally { annotationList.EndUpdate(); }
            pictureBox.Invalidate();
        }

        private void UpdateAnnotationCount()
        {
            annotationCount.Text = sourceImage == null ? "当前标注" : (predictionsOnly ? "当前预测 · " : "当前标注 · ") +
                (annotationLabelFilter.SelectedIndex > 0 ? annotationList.Items.Count + "/" : string.Empty) +
                (currentShapes.Count + currentPredShapes.Count);
            fileToolTip.SetToolTip(annotationCount, annotationCount.Text);
        }
    }
}
