using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;


namespace MedVision.AnnotationViewer
{
    internal sealed partial class ViewerForm : Form
    {
        private void WireEvents()
        {
            selectAllAnnotationsButton.Click += delegate { SetFilteredAnnotationsChecked(true); };
            selectNoAnnotationsButton.Click += delegate { SetFilteredAnnotationsChecked(false); };
            annotationLabelFilter.SelectedIndexChanged += delegate
            {
                if (updatingAnnotationList) return;
                PopulateAnnotationList(currentShapes);
                pictureBox.Invalidate();
            };
            annotationList.ItemChecked += delegate(object sender, ItemCheckedEventArgs e)
            {
                if (updatingAnnotationList) return;
                AnnotationShape prediction = e.Item.Tag as AnnotationShape;
                if (prediction != null)
                {
                    if (e.Item.Checked) hiddenPredictionShapes.Remove(prediction);
                    else hiddenPredictionShapes.Add(prediction);
                    pictureBox.Invalidate();
                    return;
                }
                int index = AnnotationIndex(e.Item);
                if (index < 0 || index >= currentShapes.Count) return;
                if (e.Item.Checked) hiddenAnnotationIndexes.Remove(index);
                else hiddenAnnotationIndexes.Add(index);
                pictureBox.Invalidate();
            };
            annotationList.SelectedIndexChanged += delegate
            {
                if (syncingAnnotationSelection || updatingAnnotationList) return;
                selectedAnnotationIndex = annotationList.SelectedItems.Count == 0 ? -1 : AnnotationIndex(annotationList.SelectedItems[0]);
                pictureBox.Invalidate();
            };
            pictureBox.MouseDown += delegate(object sender, MouseEventArgs e)
            { if (e.Button == MouseButtons.Left) SelectCanvasAnnotation(e.Location); };
            imagePanel.MouseDown += delegate(object sender, MouseEventArgs e)
            { if (e.Button == MouseButtons.Left) { imagePanel.Focus(); SelectAnnotation(-1); } };
            browseButton.Click += delegate { BrowseForFolder(); };
            reloadButton.Click += async delegate { await LoadFolderAsync(folderText.Text,
                predictionsOnly && string.Equals(folderText.Text, loadedFolder, StringComparison.OrdinalIgnoreCase)); };
            folderText.KeyDown += async delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await OpenFolderAsync(folderText.Text);
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    folderText.Text = loadedFolder ?? string.Empty;
                    e.SuppressKeyPress = true;
                }
            };
            statsButton.Click += async delegate { await ShowAnnotationStatsAsync(); };
            searchText.TextChanged += delegate { ApplyFileFilter(); };
            searchText.KeyDown += SearchTextKeyDown;
            clearSearchButton.Click += delegate { searchText.Clear(); };
            predBrowseButton.Click += delegate { BrowseForPredictionFolder(); };
            predFolderText.TextChanged += delegate
            {
                if (settingPredictionPath) return;
                if (predictionsOnly && predFolderText.TextLength == 0)
                {
                    SetDataset(null, new List<ImageRecord>(), false);
                    SetStatus("已移除预测目录");
                }
                else if (predictionsOnly || records.Count == 0)
                {
                    clearPredButton.Enabled = predFolderText.TextLength > 0;
                    SetStatus("按 Enter 打开包含图片和同名 Points JSON 的预测目录。");
                }
                else OnPredictionFolderChanged();
            };
            predFolderText.KeyDown += async delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await OpenPredictionFolderAsync(predFolderText.Text);
                }
                else if (e.KeyCode == Keys.Escape && predictionsOnly)
                {
                    e.SuppressKeyPress = true;
                    SetPredictionPath(loadedFolder);
                    UpdateCurrentStatus();
                }
            };
            comparisonStatsButton.Click += async delegate { await ShowComparisonStatsAsync(); };
            exportCompareButton.Click += async delegate { await ExportComparisonImagesAsync(); };
            iouNumeric.ValueChanged += delegate
            {
                RenderCurrent();
                UpdateCurrentStatus();
            };
            confidenceNumeric.ValueChanged += delegate
            {
                ApplyConfidenceFilter();
                if (predictionsOnly) { UpdateFileInfo(); fileList.Invalidate(); }
                RenderCurrent();
                UpdateCurrentStatus();
            };
            showGtCheckBox.CheckedChanged += delegate
            {
                RenderCurrent();
                UpdateCurrentStatus();
            };
            showPredCheckBox.CheckedChanged += delegate
            {
                RenderCurrent();
                UpdateCurrentStatus();
            };
            errorAnalysisCheckBox.CheckedChanged += delegate
            {
                RenderCurrent();
                UpdateCurrentStatus();
            };
            previousButton.Click += delegate { MoveSelection(-1); };
            nextButton.Click += delegate { MoveSelection(1); };
            fitButton.Click += delegate { autoFit = true; FitToWindow(); };
            zoomInButton.Click += delegate { SetZoom(zoom * 1.25f); };
            zoomOutButton.Click += delegate { SetZoom(zoom / 1.25f); };
            actualSizeButton.Click += delegate
            {
                autoFit = false;
                SetZoom(1.0f);
            };
            labelsButton.Click += delegate { labelsButton.Checked = !labelsButton.Checked; RenderCurrent(); };
            fileList.SelectedIndexChanged += delegate
            {
                if (!changingSelection)
                {
                    LoadSelectedRecord();
                }
            };
            imagePanel.Resize += delegate
            {
                imagePanel.Invalidate();
                if (autoFit)
                {
                    FitToWindow();
                }
                else RenderCurrent();
            };
            imagePanel.MouseWheel += delegate(object sender, MouseEventArgs e)
            {
                if ((ModifierKeys & Keys.Control) == Keys.Control)
                {
                    autoFit = false;
                    SetZoom(e.Delta > 0 ? zoom * 1.15f : zoom / 1.15f);
                }
            };


            pictureBox.MouseWheel += delegate(object sender, MouseEventArgs e)
            {
                if ((ModifierKeys & Keys.Control) == Keys.Control)
                {
                    autoFit = false;
                    SetZoom(e.Delta > 0 ? zoom * 1.15f : zoom / 1.15f);
                }
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!isBusy) return;
                e.Cancel = true;
                closeAfterWork = true;
                if (workCancellation != null) workCancellation.Cancel();
            };
            KeyDown += async delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.F)
                {
                    searchText.Focus();
                    searchText.SelectAll();
                    e.SuppressKeyPress = true;
                    return;
                }
                if (e.Control && e.KeyCode == Keys.O)
                {
                    if (!isBusy) BrowseForFolder();
                    e.SuppressKeyPress = true;
                    return;
                }
                if (e.Control && e.KeyCode == Keys.L)
                {
                    folderText.Focus();
                    folderText.SelectAll();
                    e.SuppressKeyPress = true;
                    return;
                }
                if (isBusy || folderText.ContainsFocus || searchText.ContainsFocus ||
                    predFolderText.ContainsFocus || iouNumeric.Parent.ContainsFocus || confidenceNumeric.Parent.ContainsFocus ||
                    annotationLabelFilter.ContainsFocus) return;
                if (e.Control && e.KeyCode == Keys.Z)
                {
                    e.SuppressKeyPress = true;
                    await UndoEditAsync();
                    return;
                }
                if (e.KeyCode == Keys.Delete && e.Modifiers == Keys.None)
                {
                    if (fileList.ContainsFocus) { e.SuppressKeyPress = true; await DeleteImageAsync(); }
                    else if (annotationList.ContainsFocus || imagePanel.ContainsFocus)
                    { e.SuppressKeyPress = true; await DeleteAnnotationAsync(); }
                    return;
                }
                if (e.KeyCode == Keys.Left)
                {
                    MoveSelection(-1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Right)
                {
                    MoveSelection(1);
                    e.Handled = true;
                }
                else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add))
                {
                    autoFit = false;
                    SetZoom(zoom * 1.25f);
                    e.Handled = true;
                }
                else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract))
                {
                    autoFit = false;
                    SetZoom(zoom / 1.25f);
                    e.Handled = true;
                }
            };
        }
    }
}
