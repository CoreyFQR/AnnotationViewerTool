using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MedVision.AnnotationViewer
{
    internal sealed partial class ViewerForm
    {
        private readonly Label canvasTitle = Theme.Label("标注查看", 12, Theme.Ink, true);
        private readonly Label zoomLabel = Theme.Label("—", 9, Theme.Muted);
        private readonly Label annotationCount = Theme.Label("当前标注", 10, Theme.Ink);
        private readonly Label brandTitle = Theme.Label("Annatation Viewer", 18, Theme.Ink);
        private readonly Label brandSubtitle = Theme.Label("标注工作台 · " + AppInfo.Version, 8, Theme.Muted);
        private readonly Button clearPredButton = new ModernButton();
        private readonly Button cancelWorkButton = new ModernButton();
        private readonly ProgressBar progressBar = new ProgressBar();
        private Control workspace;
        private readonly SplitContainer librarySplit = new SplitContainer();
        private readonly SplitContainer inspectorSplit = new SplitContainer();
        private readonly ToolTip fileToolTip = new ToolTip { AutoPopDelay = 30000, InitialDelay = 300, ReshowDelay = 100 };
        private int hoveredFile = -1;

        private void InitializePanelWidths()
        {
            using (Graphics g = CreateGraphics())
            {
                float dpi = g.DpiX / 96F;
                librarySplit.Panel1MinSize = (int)(200 * dpi);
                librarySplit.Panel2MinSize = (int)(688 * dpi);
                librarySplit.SplitterDistance = Math.Max(librarySplit.Panel1MinSize,
                    Math.Min((int)(270 * dpi), librarySplit.Width - librarySplit.Panel2MinSize - librarySplit.SplitterWidth));
                inspectorSplit.Panel1MinSize = (int)(330 * dpi);
                inspectorSplit.Panel2MinSize = (int)(350 * dpi);
                inspectorSplit.SplitterDistance = Math.Max(inspectorSplit.Panel1MinSize,
                    inspectorSplit.Width - inspectorSplit.SplitterWidth - (int)(350 * dpi));
            }
        }

        private void BuildLayout()
        {
            SuspendLayout();
            TableLayoutPanel root = Theme.Rows(76, -100, 34);
            root.SuspendLayout();
            root.BackColor = Theme.Background;
            root.Padding = new Padding(18, 0, 18, 8);
            root.Controls.Add(BuildHeader(), 0, 0);

            librarySplit.Size = new Size(1400, 700);
            librarySplit.Dock = DockStyle.Fill;
            librarySplit.Margin = new Padding(0, 8, 0, 6);
            librarySplit.SplitterWidth = 8;
            librarySplit.SplitterDistance = 270;
            librarySplit.Panel1MinSize = 200;
            librarySplit.Panel2MinSize = 688;
            librarySplit.FixedPanel = FixedPanel.Panel1;
            librarySplit.AccessibleName = "图像库宽度";
            librarySplit.Paint += DrawSplitterGrip;
            librarySplit.Panel1.Controls.Add(BuildLibrary());
            inspectorSplit.Size = new Size(1120, 700);
            inspectorSplit.Dock = DockStyle.Fill;
            inspectorSplit.SplitterWidth = 8;
            inspectorSplit.SplitterDistance = 762;
            inspectorSplit.Panel1MinSize = 330;
            inspectorSplit.Panel2MinSize = 350;
            inspectorSplit.FixedPanel = FixedPanel.Panel2;
            inspectorSplit.AccessibleName = "检查面板宽度";
            inspectorSplit.Paint += DrawSplitterGrip;
            inspectorSplit.Panel1.Controls.Add(BuildCanvas());
            inspectorSplit.Panel2.Controls.Add(BuildInspector());
            librarySplit.Panel2.Controls.Add(inspectorSplit);
            workspace = librarySplit;
            root.Controls.Add(librarySplit, 0, 1);

            TableLayoutPanel status = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.ForeColor = Theme.Muted;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.AutoEllipsis = true;
            status.Controls.Add(statusLabel, 0, 0);
            progressBar.Dock = DockStyle.Fill;
            progressBar.Margin = new Padding(8, 9, 8, 9);
            progressBar.Style = ProgressBarStyle.Marquee;
            progressBar.Visible = false;
            status.Controls.Add(progressBar, 1, 0);
            Theme.Button(cancelWorkButton, "取消", false);
            cancelWorkButton.Dock = DockStyle.Fill;
            cancelWorkButton.Visible = false;
            cancelWorkButton.Click += delegate { if (workCancellation != null) workCancellation.Cancel(); };
            status.Controls.Add(cancelWorkButton, 2, 0);
            root.Controls.Add(status, 0, 2);
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += async delegate(object sender, DragEventArgs e)
            {
                string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0 && Directory.Exists(paths[0]))
                    await OpenFolderAsync(paths[0]);
            };
            Theme.ConstrainSingleRows(root);
            Theme.MakeOpaque(root, Theme.Background);
            Controls.Add(root);
            root.ResumeLayout(false);
            ResumeLayout(true);
        }

        private Control BuildHeader()
        {
            TableLayoutPanel header = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3,
                Padding = new Padding(0, 12, 0, 12), Margin = new Padding(0) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            PictureBox logo = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
                Margin = new Padding(0, 0, 10, 0) };
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MedVision.logo.png"))
            {
                if (stream != null) using (Image original = Image.FromStream(stream)) logo.Image = new Bitmap(original);
            }
            logo.Disposed += delegate { if (logo.Image != null) logo.Image.Dispose(); };
            header.Controls.Add(logo, 0, 0);
            TableLayoutPanel brand = Theme.Rows(30, 22);
            brandTitle.Font = new Font("Segoe UI", 19F, FontStyle.Bold);
            brand.Controls.Add(brandTitle, 0, 0);
            brand.Controls.Add(brandSubtitle, 0, 1);
            header.Controls.Add(brand, 1, 0);
            header.Controls.Add(BuildFolderBar(), 2, 0);
            return header;
        }

        private Control BuildFolderBar()
        {
            TableLayoutPanel bar = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4,
                BackColor = Theme.Background, Padding = new Padding(12, 5, 8, 5), Margin = new Padding(0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            bar.Controls.Add(Theme.Label("数据目录", 9, Theme.Ink), 0, 0);
            folderText.ReadOnly = false;
            folderText.AccessibleName = "数据集目录";
            bar.Controls.Add(new TextField(folderText), 1, 0);
            Theme.Button(browseButton, "打开文件夹", true);
            Theme.Button(reloadButton, "刷新", false);
            browseButton.Dock = reloadButton.Dock = DockStyle.Fill;
            bar.Controls.Add(browseButton, 2, 0);
            bar.Controls.Add(reloadButton, 3, 0);
            return bar;
        }

        private Control BuildLibrary()
        {
            TableLayoutPanel library = Theme.CardRows(34, 42, 24, 40, 30, -100);
            library.BackColor = Color.White;
            library.Padding = new Padding(14, 10, 14, 8);
            library.Margin = Padding.Empty;
            library.Controls.Add(Theme.Label("图像库", 12, Theme.Ink), 0, 0);
            Theme.Button(statsButton, "标注统计", false);
            statsButton.Dock = DockStyle.Fill;
            library.Controls.Add(statsButton, 0, 1);
            library.Controls.Add(Theme.Label("搜索文件名", 9, Theme.Ink), 0, 2);
            TableLayoutPanel search = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            search.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
            searchText.AccessibleName = "搜索图片或标注文件名";
            Theme.Button(clearSearchButton, "清空", false);
            clearSearchButton.Dock = DockStyle.Fill;
            clearSearchButton.Enabled = false;
            search.Controls.Add(new TextField(searchText), 0, 0);
            search.Controls.Add(clearSearchButton, 1, 0);
            library.Controls.Add(search, 0, 3);
            fileInfoLabel.Dock = DockStyle.Fill;
            fileInfoLabel.ForeColor = Theme.Muted;
            fileInfoLabel.Text = "0 张图 / 0 个框";
            fileInfoLabel.TextAlign = ContentAlignment.MiddleLeft;
            fileInfoLabel.AutoEllipsis = true;
            library.Controls.Add(fileInfoLabel, 0, 4);
            fileList.Dock = DockStyle.Fill;
            fileList.BorderStyle = BorderStyle.None;
            fileList.IntegralHeight = false;
            fileList.DrawMode = DrawMode.OwnerDrawFixed;
            fileList.DrawItem += DrawFileItem;
            fileList.HorizontalScrollbar = true;
            fileList.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                int index = fileList.IndexFromPoint(e.Location);
                if (index == hoveredFile) return;
                hoveredFile = index;
                fileToolTip.SetToolTip(fileList, index >= 0 && index < visibleRecords.Count ? visibleRecords[index].DisplayName : null);
            };
            fileList.MouseLeave += delegate { hoveredFile = -1; fileToolTip.SetToolTip(fileList, null); };
            library.Controls.Add(fileList, 0, 5);
            return library;
        }

        private Control BuildCanvas()
        {
            TableLayoutPanel area = Theme.Rows(44, -100, 50);
            area.BackColor = Color.White;
            area.Margin = Padding.Empty;
            canvasTitle.Margin = new Padding(14, 0, 0, 0);
            canvasTitle.Padding = new Padding(0, 0, 10, 0);
            TableLayoutPanel caption = new BufferedTableLayoutPanel { RoundTop = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            caption.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            caption.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            zoomLabel.Dock = DockStyle.Fill;
            zoomLabel.TextAlign = ContentAlignment.MiddleRight;
            zoomLabel.Margin = new Padding(0, 0, 14, 0);
            caption.Controls.Add(canvasTitle, 0, 0);
            caption.Controls.Add(zoomLabel, 1, 0);
            area.Controls.Add(caption, 0, 0);
            imagePanel.Dock = DockStyle.Fill;
            imagePanel.AutoScroll = true;
            imagePanel.BackColor = Theme.Canvas;
            imagePanel.Margin = new Padding(0);
            imagePanel.Paint += PaintEmptyCanvas;
            pictureBox.SizeMode = PictureBoxSizeMode.Normal;
            pictureBox.BackColor = Theme.Canvas;
            pictureBox.Visible = false;
            pictureBox.Paint += PaintImage;
            imagePanel.Controls.Add(pictureBox);
            area.Controls.Add(imagePanel, 0, 1);
            FlowLayoutPanel toolbar = new BufferedFlowLayoutPanel { RoundBottom = true, Dock = DockStyle.Fill,
                WrapContents = false, AutoScroll = true, Padding = new Padding(8, 5, 8, 5), Margin = new Padding(0) };
            Button[] buttons = { previousButton, nextButton, zoomOutButton, zoomInButton, actualSizeButton, fitButton };
            string[] titles = { "←", "→", "−", "+", "100%", "适应窗口" };
            for (int i = 0; i < buttons.Length; i++)
            {
                Theme.Button(buttons[i], titles[i], false);
                buttons[i].Width = i < 4 ? 38 : i == 4 ? 62 : 82;
                toolbar.Controls.Add(buttons[i]);
            }
            Theme.Button(labelsButton, "显示标签", false);
            labelsButton.Width = 82;
            labelsButton.Checked = true;
            toolbar.Controls.Add(labelsButton);
            area.Controls.Add(toolbar, 0, 2);
            return area;
        }

        private Control BuildInspector()
        {
            TableLayoutPanel inspector = Theme.CardRows(34, 24, 40, 40, 40, 40, 36, 40, 42, 42, 40, -100);
            inspector.BackColor = Color.White;
            inspector.Padding = new Padding(14, 10, 14, 8);
            inspector.Controls.Add(Theme.Label("检查与对比", 12, Theme.Ink), 0, 0);
            inspector.Controls.Add(Theme.Label("预测目录", 9, Theme.Ink), 0, 1);
            predFolderText.AccessibleName = "Points JSON 或 YOLO TXT 预测目录";
            fileToolTip.SetToolTip(predBrowseButton, "直接查看含图片的 Points JSON 目录，或为已打开的 GT 匹配预测文件。");
            fileToolTip.SetToolTip(predFolderText, "输入预测目录后按 Enter 打开。");
            inspector.Controls.Add(new TextField(predFolderText), 0, 2);
            TableLayoutPanel predButtons = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            predButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
            predButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            Theme.Button(predBrowseButton, "选择预测目录", false);
            Theme.Button(clearPredButton, "移除", false);
            predBrowseButton.Dock = clearPredButton.Dock = DockStyle.Fill;
            predButtons.Controls.Add(predBrowseButton, 0, 0);
            predButtons.Controls.Add(clearPredButton, 1, 0);
            clearPredButton.Click += delegate { predFolderText.Clear(); };
            inspector.Controls.Add(predButtons, 0, 3);
            TableLayoutPanel threshold = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            threshold.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            threshold.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            iouLabel.Text = "IoU 匹配阈值";
            iouLabel.Dock = DockStyle.Fill;
            iouLabel.TextAlign = ContentAlignment.MiddleLeft;
            iouLabel.ForeColor = Theme.Ink;
            iouNumeric.DecimalPlaces = 2;
            iouNumeric.Minimum = 0.01M;
            iouNumeric.Maximum = 1M;
            iouNumeric.Increment = 0.05M;
            iouNumeric.Value = 0.5M;
            iouNumeric.AccessibleName = "IoU 匹配阈值";
            threshold.Controls.Add(iouLabel, 0, 0);
            threshold.Controls.Add(new NumericField(iouNumeric), 1, 0);
            inspector.Controls.Add(threshold, 0, 4);
            TableLayoutPanel confidence = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            confidence.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            confidence.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            confidenceLabel.Text = "置信度阈值";
            confidenceLabel.Dock = DockStyle.Fill;
            confidenceLabel.TextAlign = ContentAlignment.MiddleLeft;
            confidenceLabel.ForeColor = Theme.Ink;
            confidenceNumeric.DecimalPlaces = 2;
            confidenceNumeric.Minimum = 0M;
            confidenceNumeric.Maximum = 1M;
            confidenceNumeric.Increment = 0.05M;
            confidenceNumeric.Value = 0.25M;
            confidenceNumeric.AccessibleName = "置信度阈值";
            confidence.Controls.Add(confidenceLabel, 0, 0);
            confidence.Controls.Add(new NumericField(confidenceNumeric), 1, 0);
            fileToolTip.SetToolTip(confidenceLabel, "仅保留置信度不低于阈值的预测；0.00 显示全部。未提供置信度的旧格式预测保留。");
            inspector.Controls.Add(confidence, 0, 5);
            FlowLayoutPanel options = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            errorAnalysisCheckBox.Text = "错误分析";
            showGtCheckBox.Text = "显示GT";
            showPredCheckBox.Text = "显示预测";
            CheckBox[] displayOptions = { errorAnalysisCheckBox, showGtCheckBox, showPredCheckBox };
            for (int i = 0; i < displayOptions.Length; i++)
            {
                displayOptions[i].AutoSize = true;
                displayOptions[i].Margin = new Padding(0, 3, i < 2 ? 6 : 0, 3);
                displayOptions[i].TabIndex = i;
                options.Controls.Add(displayOptions[i]);
            }
            fileToolTip.SetToolTip(errorAnalysisCheckBox, "按 TP / FP / FN 显示匹配结果；显示GT控制 FN，显示预测控制 TP 和 FP。");
            fileToolTip.SetToolTip(showGtCheckBox, "显示或隐藏 GT；错误分析中控制 FN 漏检框。");
            fileToolTip.SetToolTip(showPredCheckBox, "显示或隐藏预测框；错误分析中控制 TP 正确预测和 FP 误检框。");
            inspector.Controls.Add(options, 0, 6);
            Theme.Button(comparisonStatsButton, "统计误差  ·  TP / FP / FN", false);
            comparisonStatsButton.Dock = DockStyle.Fill;
            inspector.Controls.Add(comparisonStatsButton, 0, 7);
            Theme.Button(exportCompareButton, "导出对比图", true);
            exportCompareButton.Dock = DockStyle.Fill;
            inspector.Controls.Add(exportCompareButton, 0, 8);
            TableLayoutPanel annotationHeader = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty };
            annotationHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            annotationHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
            annotationHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            annotationHeader.Controls.Add(annotationCount, 0, 0);
            Theme.Button(selectAllAnnotationsButton, "全选", false);
            Theme.Button(selectNoAnnotationsButton, "全不选", false);
            selectAllAnnotationsButton.Dock = selectNoAnnotationsButton.Dock = DockStyle.Fill;
            selectAllAnnotationsButton.AccessibleName = "全选当前筛选的标注";
            selectNoAnnotationsButton.AccessibleName = "全不选当前筛选的标注";
            fileToolTip.SetToolTip(selectAllAnnotationsButton, "勾选当前标签筛选中的 GT 和预测框；画面同时受显示开关控制。");
            fileToolTip.SetToolTip(selectNoAnnotationsButton, "取消勾选当前标签筛选中的 GT 和预测框。");
            annotationHeader.Controls.Add(selectAllAnnotationsButton, 1, 0);
            annotationHeader.Controls.Add(selectNoAnnotationsButton, 2, 0);
            inspector.Controls.Add(annotationHeader, 0, 9);
            TableLayoutPanel annotationFilterRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            annotationFilterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            annotationFilterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            annotationFilterRow.Controls.Add(Theme.Label("标签筛选", 9, Theme.Ink), 0, 0);
            annotationLabelFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            annotationLabelFilter.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            annotationLabelFilter.AccessibleName = "按标签筛选当前标注";
            annotationLabelFilter.IntegralHeight = false;
            annotationLabelFilter.MaxDropDownItems = 12;
            annotationFilterRow.Controls.Add(annotationLabelFilter, 1, 0);
            inspector.Controls.Add(annotationFilterRow, 0, 10);
            annotationList.Dock = DockStyle.Fill;
            annotationList.View = View.Details;
            annotationList.CheckBoxes = true;
            annotationList.AccessibleName = "当前标注（勾选显示）";
            annotationList.FullRowSelect = true;
            annotationList.HideSelection = false;
            annotationList.MultiSelect = false;
            annotationList.BorderStyle = BorderStyle.None;
            annotationList.ForeColor = Theme.Ink;
            annotationList.Columns.Add("#", 58);
            annotationList.Columns.Add("标签", 102);
            annotationList.Columns.Add("置信度", 78);
            annotationList.Columns.Add("类型", 86);
            annotationList.Columns.Add("坐标", 160);
            inspector.Controls.Add(annotationList, 0, 11);
            return inspector;
        }

        private void DrawFileItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= visibleRecords.Count) return;
            ImageRecord record = visibleRecords[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            float scale = ControlGeometry.SystemScale;
            using (Brush background = new SolidBrush(selected ? Theme.SoftAccent : Color.White))
                e.Graphics.FillRectangle(background, e.Bounds);
            if (selected) using (Brush accent = new SolidBrush(Theme.Accent))
                e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 8 * scale, 3 * scale, e.Bounds.Height - 16 * scale);
            FileListBox list = (FileListBox)fileList;
            int textHeight = list.TextLineHeight;
            int textTop = e.Bounds.Y + Math.Max(0, (e.Bounds.Height - 2 * textHeight - list.TextLineGap) / 2);
            Rectangle name = new Rectangle(e.Bounds.X + (int)Math.Ceiling(12 * scale) - list.HorizontalOffset,
                textTop, Math.Max(1, Math.Max(e.Bounds.Width, fileList.HorizontalExtent) - (int)Math.Ceiling(22 * scale)), textHeight);
            TextRenderer.DrawText(e.Graphics, record.DisplayName, fileList.Font, name,
                selected ? Theme.Accent : Theme.Ink, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            name.Y += textHeight + list.TextLineGap;
            string count = predictionsOnly ? record.CountAtThreshold((float)confidenceNumeric.Value) + "/" + record.ShapeCount + " 个预测框"
                : record.ShapeCount + " 个框";
            TextRenderer.DrawText(e.Graphics, record.AnnotationKind + "   ·   " + count,
                fileList.Font, name, Theme.Muted, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void DrawSplitterGrip(object sender, PaintEventArgs e)
        {
            SplitContainer split = (SplitContainer)sender;
            Rectangle bounds = split.SplitterRectangle;
            using (Brush brush = new SolidBrush(Theme.Divider))
                for (int i = -1; i <= 1; i++) e.Graphics.FillEllipse(brush,
                    bounds.Left + bounds.Width / 2 - 1, bounds.Top + bounds.Height / 2 + i * 7, 3, 3);
        }
    }
}
