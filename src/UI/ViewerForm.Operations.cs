using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MedVision.AnnotationViewer
{
    internal sealed partial class ViewerForm
    {
        private bool isBusy;
        private bool closeAfterWork;
        private CancellationTokenSource workCancellation;
        private string resolvedPredictionFolder;
        private string loadedFolder;
        private bool predictionsOnly;
        private bool settingPredictionPath;

        private async Task RunWorkAsync(string message, Func<CancellationToken, Task> action)
        {
            if (isBusy) return;
            isBusy = true;
            workCancellation = new CancellationTokenSource();
            browseButton.Enabled = reloadButton.Enabled = statsButton.Enabled = exportCompareButton.Enabled = false;
            workspace.Enabled = false;
            folderText.ReadOnly = true;
            progressBar.Visible = cancelWorkButton.Visible = true;
            SetStatus(message);
            try { await action(workCancellation.Token); }
            catch (OperationCanceledException) { SetStatus("操作已取消"); }
            catch (Exception ex)
            {
                SetStatus("操作失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "MedVision", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                workCancellation.Dispose();
                workCancellation = null;
                isBusy = false;
                workspace.Enabled = true;
                folderText.ReadOnly = false;
                browseButton.Enabled = reloadButton.Enabled = statsButton.Enabled = true;
                progressBar.Visible = cancelWorkButton.Visible = false;
                UpdatePredictionControlsState();
                if (closeAfterWork) Close();
            }
        }

        internal Task OpenFolderAsync(string folder)
        {
            return LoadFolderAsync(folder, false);
        }

        internal Task OpenPredictionFolderAsync(string folder)
        {
            return LoadFolderAsync(folder, true);
        }

        private async Task LoadFolderAsync(string folder, bool predictionRequest)
        {
            if (isBusy) return;
            string fullPath;
            try
            {
                string entered = Environment.ExpandEnvironmentVariables((folder ?? string.Empty).Trim().Trim('"'));
                if (entered.Length == 0 || !Directory.Exists(entered)) { SetStatus("目录不存在：" + entered); return; }
                fullPath = Path.GetFullPath(entered);
            }
            catch (Exception ex) { SetStatus("目录无效：" + ex.Message); return; }
            await RunWorkAsync("正在扫描数据目录…", async delegate(CancellationToken cancellation)
            {
                // A separate prediction folder can be overlaid on an already open GT dataset.
                if (predictionRequest && records.Count > 0 && !predictionsOnly)
                {
                    string predictions = PredictionResolver.ResolvePredictionLabelFolder(fullPath);
                    var snapshot = records.ToList();
                    int matches = await Task.Run(() => PredictionResolver.ValidateMapping(snapshot, predictions, cancellation), cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    if (matches > 0)
                    {
                        SetPredictionPath(fullPath);
                        OnPredictionFolderChanged(true);
                        return;
                    }
                }
                List<ImageRecord> loaded = await Task.Run(() => DatasetScanner.BuildRecordsRecursively(fullPath, cancellation), cancellation);
                cancellation.ThrowIfCancellationRequested();
                bool points = loaded.Count > 0 && loaded.All(r => r.AnnotationKind == AnnotationFormats.Points);
                if (predictionRequest && !points)
                {
                    SetStatus("请选含图片和同名 Points JSON 的目录。只有预测文件时，请先打开对应的 GT 数据。");
                    return;
                }
                bool standalone = points && (predictionRequest || loaded.Any(r => r.HasScores) || loaded.All(r => r.ShapeCount == 0));
                SetDataset(fullPath, loaded, standalone);
                if (loaded.Count == 0) SetStatus("未找到图片与同名 JSON / TXT 标注对，请检查所选目录。");
            });
        }

        private void SetPredictionPath(string path)
        {
            settingPredictionPath = true;
            try { predFolderText.Text = path; }
            finally { settingPredictionPath = false; }
        }

        private void SetDataset(string folder, List<ImageRecord> loaded, bool standalone)
        {
            ClearCurrentImage();
            records.Clear();
            records.AddRange(loaded);
            if (predictionsOnly != standalone || !string.Equals(loadedFolder, folder, StringComparison.OrdinalIgnoreCase))
                editHistory.Clear();
            predictionsOnly = standalone;
            loadedFolder = folder;
            folderText.Text = folder ?? string.Empty;
            resolvedPredictionFolder = null;
            SetPredictionPath(standalone ? folder : string.Empty);
            if (standalone) showPredCheckBox.Checked = true;
            UpdatePredictionControlsState();
            changingSelection = true;
            try { fileList.SelectedIndex = -1; }
            finally { changingSelection = false; }
            if (searchText.TextLength > 0) searchText.Clear();
            else ApplyFileFilter();
        }

        private async Task ShowAnnotationStatsAsync()
        {
            if (records.Count == 0) { SetStatus("请先打开数据目录。"); return; }
            List<ImageRecord> snapshot = new List<ImageRecord>(records);
            string root = loadedFolder;
            float? threshold = predictionsOnly ? (float?)confidenceNumeric.Value : null;
            List<StatsRow> rows = null;
            await RunWorkAsync("正在统计标注…", async delegate(CancellationToken cancellation)
            {
                var result = await Task.Run(() => StatisticsService.BuildStatsRows(root, snapshot, cancellation,
                    threshold.GetValueOrDefault()), cancellation);
                cancellation.ThrowIfCancellationRequested();
                rows = result;
                SetStatus(statsButton.Text + "完成 · " + snapshot.Count + " 张图");
            });
            if (rows != null && !IsDisposed && !closeAfterWork)
                using (StatisticsForm dialog = predictionsOnly ? StatisticsForm.Annotations(rows, root, predictionThreshold: threshold)
                    : StatisticsForm.Annotations(rows, root, DeleteCategoriesAsync)) dialog.ShowDialog(this);
        }

        private async Task ShowComparisonStatsAsync()
        {
            if (records.Count == 0 || !HasPredictionFolder()) return;
            List<ImageRecord> snapshot = new List<ImageRecord>(records);
            string root = loadedFolder;
            string predictions = resolvedPredictionFolder;
            float threshold = (float)iouNumeric.Value;
            float confidence = (float)confidenceNumeric.Value;
            List<ComparisonStatsRow> rows = null;
            await RunWorkAsync("正在计算 TP / FP / FN…", async delegate(CancellationToken cancellation)
            {
                var result = await Task.Run(() => {
                    PredictionResolver.ValidateMapping(snapshot, predictions);
                    return StatisticsService.BuildComparisonStatsRows(snapshot, predictions, threshold, root, cancellation, confidence);
                }, cancellation);
                cancellation.ThrowIfCancellationRequested();
                rows = result;
                SetStatus("误差统计完成 · IoU " + threshold.ToString("0.00") + " · 置信度 ≥ " + confidence.ToString("0.00"));
            });
            if (rows != null && !IsDisposed && !closeAfterWork)
                using (StatisticsForm dialog = StatisticsForm.Comparison(rows, root, predictions, threshold, confidence)) dialog.ShowDialog(this);
        }

        private async Task ExportComparisonImagesAsync()
        {
            if (records.Count == 0 || !HasPredictionFolder()) return;
            string destination;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "选择导出位置（自动创建独立子目录）" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                destination = Path.Combine(dialog.SelectedPath, "MedVision_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            }
            List<ImageRecord> snapshot = new List<ImageRecord>(records);
            string predictions = resolvedPredictionFolder;
            float threshold = (float)iouNumeric.Value;
            float confidence = (float)confidenceNumeric.Value;
            await RunWorkAsync("正在准备导出…", async delegate(CancellationToken cancellation)
            {
                var progress = new Progress<string>(message => { if (isBusy && !IsDisposed) SetStatus(message); });
                int count = await Task.Run(() => ComparisonExporter.Export(snapshot, predictions, threshold, destination, cancellation, progress, confidence), cancellation);
                cancellation.ThrowIfCancellationRequested();
                SetStatus("导出完成 · " + count + " 张图 · 置信度 ≥ " + confidence.ToString("0.00") + " · " + destination);
                MessageBox.Show(this, "已导出 " + count + " 张图的叠加图和错误分析图。\n\n" + destination,
                    "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }
    }
}
