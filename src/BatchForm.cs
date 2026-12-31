using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace OpenViewer
{
    public sealed class BatchForm : Form
    {
        private readonly AppSettings _settings;
        private readonly string _iniPath;
        private readonly List<string> _files = new List<string>();
        private readonly List<string> _initialFolderFiles = new List<string>();

        private volatile bool _isRunning;
        private volatile bool _cancelRequested;
        private string _lastOutputFolder;

        // 좌측 목록 컨트롤
        private Label _lblListHeader;
        private ListView _listView;
        private Button _btnAddFiles;
        private Button _btnLoadFolder;
        private Button _btnRemoveSelected;
        private Button _btnClearList;

        // 우측 옵션 컨트롤
        private GroupBox _grpResize;
        private RadioButton _rbResizeOrig;
        private RadioButton _rbResizeLong;
        private RadioButton _rbResizePct;
        private Button _btnPreset1920;
        private Button _btnPreset1280;
        private Button _btnPreset800;
        private NumericUpDown _numMaxEdge;
        private NumericUpDown _numPercent;
        private CheckBox _chkNoUpscale;

        private GroupBox _grpFormat;
        private RadioButton _rbFmtJpg;
        private RadioButton _rbFmtPng;
        private RadioButton _rbFmtBmp;
        private TrackBar _trkQuality;
        private Label _lblQuality;

        private GroupBox _grpRename;
        private CheckBox _chkRename;
        private TextBox _txtPrefix;
        private NumericUpDown _numStartNo;
        private Label _lblRenamePreview;

        private GroupBox _grpSafety;
        private CheckBox _chkStripExif;
        private RadioButton _rbOutSubfolder;
        private TextBox _txtSubfolder;
        private RadioButton _rbOutCustom;
        private TextBox _txtCustomDir;
        private Button _btnBrowseDir;
        private Label _lblProtectNote;

        // 하단 진행률/실행 바
        private ProgressBar _progress;
        private Label _lblProgress;
        private Button _btnRun;
        private Button _btnCancelRun;
        private Button _btnOpenFolder;
        private Button _btnClose;

        public BatchForm(AppSettings settings, string iniPath, IList<string> initialFiles)
        {
            _settings = settings ?? new AppSettings();
            _iniPath = iniPath;

            if (initialFiles != null)
            {
                for (int i = 0; i < initialFiles.Count; i++)
                {
                    if (!string.IsNullOrEmpty(initialFiles[i]) && File.Exists(initialFiles[i]))
                    {
                        _initialFolderFiles.Add(initialFiles[i]);
                    }
                }
            }

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Malgun Gothic", 9f);
            Text = "일괄 변환·정리 - 열린뷰어";
            MinimumSize = new Size(880, 620);
            Size = new Size(1020, 690);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AllowDrop = true;

            BuildUi();
            LoadOptionsFromSettings();
            ApplyTheme();

            if (_initialFolderFiles.Count > 0)
            {
                AddFiles(_initialFolderFiles);
            }
            UpdateOptionEnableState();
            RefreshPreviewNames();
        }

        private void BuildUi()
        {
            Panel brand = ThemePalette.CreateBrandBar();

            TableLayoutPanel mainGrid = new TableLayoutPanel();
            mainGrid.Dock = DockStyle.Fill;
            mainGrid.Padding = new Padding(14, 12, 14, 12);
            mainGrid.ColumnCount = 2;
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53f));
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47f));
            mainGrid.RowCount = 2;
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            mainGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // ===== 좌측: 대상 파일 목록 =====
            TableLayoutPanel leftPane = new TableLayoutPanel();
            leftPane.Dock = DockStyle.Fill;
            leftPane.ColumnCount = 1;
            leftPane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            leftPane.RowCount = 3;
            leftPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftPane.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            leftPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftPane.Margin = new Padding(0, 0, 10, 0);

            _lblListHeader = new Label();
            _lblListHeader.Text = "변환 대상 목록 (0장) — 사진 파일이나 폴더를 끌어다 놓으십시오.";
            _lblListHeader.AutoSize = true;
            _lblListHeader.Margin = new Padding(0, 0, 0, 6);

            _listView = new ListView();
            _listView.Dock = DockStyle.Fill;
            _listView.View = View.Details;
            _listView.FullRowSelect = true;
            _listView.GridLines = false;
            _listView.HideSelection = false;
            _listView.Columns.Add("원본 파일", 180);
            _listView.Columns.Add("변환 후 파일명", 170);
            _listView.Columns.Add("상태", 100);

            FlowLayoutPanel listBtns = new FlowLayoutPanel();
            listBtns.Dock = DockStyle.Fill;
            listBtns.AutoSize = true;
            listBtns.WrapContents = true;
            listBtns.Margin = new Padding(0, 8, 0, 0);

            _btnAddFiles = CreateActionButton("파일 추가", OnAddFilesClick);
            _btnLoadFolder = CreateActionButton("현재 폴더 불러오기", OnLoadFolderClick);
            _btnRemoveSelected = CreateActionButton("선택 제외", OnRemoveSelectedClick);
            _btnClearList = CreateActionButton("목록 비우기", OnClearListClick);
            _btnLoadFolder.Enabled = _initialFolderFiles.Count > 0;

            listBtns.Controls.Add(_btnAddFiles);
            listBtns.Controls.Add(_btnLoadFolder);
            listBtns.Controls.Add(_btnRemoveSelected);
            listBtns.Controls.Add(_btnClearList);

            leftPane.Controls.Add(_lblListHeader, 0, 0);
            leftPane.Controls.Add(_listView, 0, 1);
            leftPane.Controls.Add(listBtns, 0, 2);

            // ===== 우측: 옵션 패널 (고DPI 대응 스크롤 가능) =====
            Panel rightScroll = new Panel();
            rightScroll.Dock = DockStyle.Fill;
            rightScroll.AutoScroll = true;
            rightScroll.Margin = new Padding(6, 0, 0, 0);

            // 1) 크기 조절
            _grpResize = new GroupBox();
            _grpResize.Text = "크기 조절";
            _grpResize.Dock = DockStyle.Top;
            _grpResize.AutoSize = true;
            _grpResize.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpResize.Padding = new Padding(10, 4, 10, 8);
            _grpResize.Margin = new Padding(0, 0, 0, 8);

            FlowLayoutPanel resizeGrid = new FlowLayoutPanel();
            resizeGrid.Dock = DockStyle.Fill;
            resizeGrid.FlowDirection = FlowDirection.TopDown;
            resizeGrid.WrapContents = false;
            resizeGrid.AutoSize = true;
            resizeGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            _rbResizeOrig = new RadioButton();
            _rbResizeOrig.Text = "원본 크기 유지";
            _rbResizeOrig.AutoSize = true;
            _rbResizeOrig.CheckedChanged += OnOptionChanged;

            FlowLayoutPanel longRow = new FlowLayoutPanel();
            longRow.Size = Size.Empty;
            longRow.AutoSize = true;
            longRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            longRow.WrapContents = true;
            longRow.Margin = new Padding(0, 1, 0, 1);

            _rbResizeLong = new RadioButton();
            _rbResizeLong.Text = "긴 변 최대(px)";
            _rbResizeLong.AutoSize = true;
            _rbResizeLong.Margin = new Padding(0, 5, 6, 2);
            _rbResizeLong.CheckedChanged += OnOptionChanged;

            _numMaxEdge = new NumericUpDown();
            _numMaxEdge.Minimum = 64;
            _numMaxEdge.Maximum = 20000;
            _numMaxEdge.Width = 78;
            _numMaxEdge.Margin = new Padding(0, 2, 6, 2);
            _numMaxEdge.ValueChanged += OnOptionChanged;

            _btnPreset1920 = CreateMiniButton("1920", delegate { _rbResizeLong.Checked = true; _numMaxEdge.Value = 1920; });
            _btnPreset1280 = CreateMiniButton("1280", delegate { _rbResizeLong.Checked = true; _numMaxEdge.Value = 1280; });
            _btnPreset800 = CreateMiniButton("800", delegate { _rbResizeLong.Checked = true; _numMaxEdge.Value = 800; });

            longRow.Controls.Add(_rbResizeLong);
            longRow.Controls.Add(_numMaxEdge);
            longRow.Controls.Add(_btnPreset1920);
            longRow.Controls.Add(_btnPreset1280);
            longRow.Controls.Add(_btnPreset800);

            FlowLayoutPanel pctRow = new FlowLayoutPanel();
            pctRow.Size = Size.Empty;
            pctRow.AutoSize = true;
            pctRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pctRow.WrapContents = false;
            pctRow.Margin = new Padding(0, 1, 0, 2);

            _rbResizePct = new RadioButton();
            _rbResizePct.Text = "비율 축소(%)";
            _rbResizePct.AutoSize = true;
            _rbResizePct.Margin = new Padding(0, 5, 8, 2);
            _rbResizePct.CheckedChanged += OnOptionChanged;

            _numPercent = new NumericUpDown();
            _numPercent.Minimum = 5;
            _numPercent.Maximum = 400;
            _numPercent.Width = 72;
            _numPercent.Margin = new Padding(0, 2, 4, 2);
            _numPercent.ValueChanged += OnOptionChanged;

            pctRow.Controls.Add(_rbResizePct);
            pctRow.Controls.Add(_numPercent);

            _chkNoUpscale = new CheckBox();
            _chkNoUpscale.Text = "원본보다 작을 때 확대 안 함";
            _chkNoUpscale.AutoSize = true;
            _chkNoUpscale.Margin = new Padding(2, 2, 0, 0);

            resizeGrid.Controls.Add(_rbResizeOrig);
            resizeGrid.Controls.Add(longRow);
            resizeGrid.Controls.Add(pctRow);
            resizeGrid.Controls.Add(_chkNoUpscale);
            _grpResize.Controls.Add(resizeGrid);

            // 2) 형식 · 용량 압축
            _grpFormat = new GroupBox();
            _grpFormat.Text = "형식 · 용량 압축";
            _grpFormat.Dock = DockStyle.Top;
            _grpFormat.AutoSize = true;
            _grpFormat.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpFormat.Padding = new Padding(10, 4, 10, 6);
            _grpFormat.Margin = new Padding(0, 0, 0, 8);

            FlowLayoutPanel fmtGrid = new FlowLayoutPanel();
            fmtGrid.Dock = DockStyle.Fill;
            fmtGrid.FlowDirection = FlowDirection.TopDown;
            fmtGrid.WrapContents = false;
            fmtGrid.AutoSize = true;
            fmtGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            FlowLayoutPanel fmtRow = new FlowLayoutPanel();
            fmtRow.AutoSize = true;
            fmtRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            fmtRow.WrapContents = true;

            _rbFmtJpg = new RadioButton();
            _rbFmtJpg.Text = "JPG (용량 압축)";
            _rbFmtJpg.AutoSize = true;
            _rbFmtJpg.Margin = new Padding(0, 2, 16, 2);
            _rbFmtJpg.CheckedChanged += OnOptionChanged;

            _rbFmtPng = new RadioButton();
            _rbFmtPng.Text = "PNG (무손실)";
            _rbFmtPng.AutoSize = true;
            _rbFmtPng.Margin = new Padding(0, 2, 16, 2);
            _rbFmtPng.CheckedChanged += OnOptionChanged;

            _rbFmtBmp = new RadioButton();
            _rbFmtBmp.Text = "BMP";
            _rbFmtBmp.AutoSize = true;
            _rbFmtBmp.Margin = new Padding(0, 2, 4, 2);
            _rbFmtBmp.CheckedChanged += OnOptionChanged;

            fmtRow.Controls.Add(_rbFmtJpg);
            fmtRow.Controls.Add(_rbFmtPng);
            fmtRow.Controls.Add(_rbFmtBmp);

            FlowLayoutPanel qRow = new FlowLayoutPanel();
            qRow.AutoSize = true;
            qRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            qRow.WrapContents = false;
            qRow.Margin = new Padding(0, 2, 0, 0);

            _trkQuality = new TrackBar();
            _trkQuality.Minimum = 50;
            _trkQuality.Maximum = 98;
            _trkQuality.TickFrequency = 6;
            _trkQuality.AutoSize = false;
            _trkQuality.Size = new Size(300, 28);
            _trkQuality.ValueChanged += delegate { UpdateQualityLabel(); };

            _lblQuality = new Label();
            _lblQuality.AutoSize = true;
            _lblQuality.Margin = new Padding(8, 6, 2, 0);

            qRow.Controls.Add(_trkQuality);
            qRow.Controls.Add(_lblQuality);

            fmtGrid.Controls.Add(fmtRow);
            fmtGrid.Controls.Add(qRow);
            _grpFormat.Controls.Add(fmtGrid);

            // 3) 파일명 변경
            _grpRename = new GroupBox();
            _grpRename.Text = "파일명 변경";
            _grpRename.Dock = DockStyle.Top;
            _grpRename.AutoSize = true;
            _grpRename.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpRename.Padding = new Padding(10, 4, 10, 8);
            _grpRename.Margin = new Padding(0, 0, 0, 8);

            FlowLayoutPanel renGrid = new FlowLayoutPanel();
            renGrid.Dock = DockStyle.Fill;
            renGrid.FlowDirection = FlowDirection.TopDown;
            renGrid.WrapContents = false;
            renGrid.AutoSize = true;
            renGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            _chkRename = new CheckBox();
            _chkRename.Text = "접두사 + 시작 번호로 일괄 변경";
            _chkRename.AutoSize = true;
            _chkRename.CheckedChanged += OnOptionChanged;

            FlowLayoutPanel renInputs = new FlowLayoutPanel();
            renInputs.AutoSize = true;
            renInputs.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            renInputs.WrapContents = true;
            renInputs.Margin = new Padding(0, 2, 0, 2);

            Label lblPre = new Label();
            lblPre.Text = "접두사";
            lblPre.AutoSize = true;
            lblPre.Margin = new Padding(0, 6, 4, 2);

            _txtPrefix = new TextBox();
            _txtPrefix.Width = 140;
            _txtPrefix.Margin = new Padding(0, 2, 12, 2);
            _txtPrefix.TextChanged += OnOptionChanged;

            Label lblStart = new Label();
            lblStart.Text = "시작 번호";
            lblStart.AutoSize = true;
            lblStart.Margin = new Padding(0, 6, 4, 2);

            _numStartNo = new NumericUpDown();
            _numStartNo.Minimum = 0;
            _numStartNo.Maximum = 99999;
            _numStartNo.Width = 72;
            _numStartNo.Margin = new Padding(0, 2, 0, 2);
            _numStartNo.ValueChanged += OnOptionChanged;

            renInputs.Controls.Add(lblPre);
            renInputs.Controls.Add(_txtPrefix);
            renInputs.Controls.Add(lblStart);
            renInputs.Controls.Add(_numStartNo);

            _lblRenamePreview = new Label();
            _lblRenamePreview.AutoSize = true;
            _lblRenamePreview.Margin = new Padding(2, 2, 0, 0);

            renGrid.Controls.Add(_chkRename);
            renGrid.Controls.Add(renInputs);
            renGrid.Controls.Add(_lblRenamePreview);
            _grpRename.Controls.Add(renGrid);

            // 4) 정보 제거 · 저장 위치
            _grpSafety = new GroupBox();
            _grpSafety.Text = "정보 제거 · 저장 위치";
            _grpSafety.Dock = DockStyle.Top;
            _grpSafety.AutoSize = true;
            _grpSafety.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpSafety.Padding = new Padding(10, 4, 10, 8);
            _grpSafety.Margin = new Padding(0, 0, 0, 2);

            FlowLayoutPanel safeGrid = new FlowLayoutPanel();
            safeGrid.Dock = DockStyle.Fill;
            safeGrid.FlowDirection = FlowDirection.TopDown;
            safeGrid.WrapContents = false;
            safeGrid.AutoSize = true;
            safeGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            _chkStripExif = new CheckBox();
            _chkStripExif.Text = "위치·촬영 정보(EXIF/GPS) 제거";
            _chkStripExif.AutoSize = true;
            _chkStripExif.Margin = new Padding(0, 2, 0, 4);

            FlowLayoutPanel subRow = new FlowLayoutPanel();
            subRow.AutoSize = true;
            subRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            subRow.WrapContents = true;
            subRow.Margin = new Padding(0, 1, 0, 2);

            _rbOutSubfolder = new RadioButton();
            _rbOutSubfolder.Text = "원본 폴더 하위 폴더";
            _rbOutSubfolder.AutoSize = true;
            _rbOutSubfolder.Checked = true;
            _rbOutSubfolder.Margin = new Padding(0, 4, 6, 2);
            _rbOutSubfolder.CheckedChanged += OnOptionChanged;

            _txtSubfolder = new TextBox();
            _txtSubfolder.Width = 130;
            _txtSubfolder.Margin = new Padding(0, 1, 0, 2);

            subRow.Controls.Add(_rbOutSubfolder);
            subRow.Controls.Add(_txtSubfolder);

            FlowLayoutPanel customRow = new FlowLayoutPanel();
            customRow.AutoSize = true;
            customRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            customRow.WrapContents = false;
            customRow.Margin = new Padding(0, 1, 0, 4);

            _rbOutCustom = new RadioButton();
            _rbOutCustom.Text = "지정 폴더";
            _rbOutCustom.AutoSize = true;
            _rbOutCustom.Margin = new Padding(0, 4, 6, 2);
            _rbOutCustom.CheckedChanged += OnOptionChanged;

            _txtCustomDir = new TextBox();
            _txtCustomDir.Width = 195;
            _txtCustomDir.Margin = new Padding(0, 2, 6, 2);

            _btnBrowseDir = CreateMiniButton("찾아보기", OnBrowseFolderClick);
            _btnBrowseDir.Margin = new Padding(0, 1, 0, 2);

            customRow.Controls.Add(_rbOutCustom);
            customRow.Controls.Add(_txtCustomDir);
            customRow.Controls.Add(_btnBrowseDir);

            _lblProtectNote = new Label();
            _lblProtectNote.Text = "원본 보호: 원본 파일은 덮어쓰지 않고 별도 폴더에 저장합니다.";
            _lblProtectNote.AutoSize = true;

            safeGrid.Controls.Add(_chkStripExif);
            safeGrid.Controls.Add(subRow);
            safeGrid.Controls.Add(customRow);
            safeGrid.Controls.Add(_lblProtectNote);
            _grpSafety.Controls.Add(safeGrid);

            // Dock=Top 역순 추가해 위에서 아래로 빈틈없이 적층
            rightScroll.Controls.Add(_grpSafety);
            rightScroll.Controls.Add(_grpRename);
            rightScroll.Controls.Add(_grpFormat);
            rightScroll.Controls.Add(_grpResize);

            // ===== 하단: 진행률 + 실행 버튼 =====
            TableLayoutPanel bottomBar = new TableLayoutPanel();
            bottomBar.Dock = DockStyle.Fill;
            bottomBar.AutoSize = true;
            bottomBar.ColumnCount = 2;
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomBar.Margin = new Padding(0, 12, 0, 0);

            TableLayoutPanel progStack = new TableLayoutPanel();
            progStack.Dock = DockStyle.Fill;
            progStack.AutoSize = true;
            progStack.ColumnCount = 1;
            progStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            progStack.Margin = new Padding(0, 0, 14, 0);

            _progress = new ProgressBar();
            _progress.Dock = DockStyle.Fill;
            _progress.Height = 16;
            _progress.Minimum = 0;
            _progress.Maximum = 100;

            _lblProgress = new Label();
            _lblProgress.Text = "대기 중";
            _lblProgress.AutoSize = true;
            _lblProgress.Margin = new Padding(0, 4, 0, 0);

            progStack.Controls.Add(_progress);
            progStack.Controls.Add(_lblProgress);

            FlowLayoutPanel runBtns = new FlowLayoutPanel();
            runBtns.AutoSize = true;
            runBtns.WrapContents = false;
            runBtns.Anchor = AnchorStyles.Right;

            _btnRun = CreateActionButton("변환 실행", OnRunBatchClick);
            _btnRun.MinimumSize = new Size(106, 34);
            _btnCancelRun = CreateActionButton("중단", delegate { _cancelRequested = true; });
            _btnCancelRun.MinimumSize = new Size(76, 34);
            _btnCancelRun.Enabled = false;
            _btnOpenFolder = CreateActionButton("결과 폴더 열기", OnOpenResultFolderClick);
            _btnOpenFolder.MinimumSize = new Size(116, 34);
            _btnOpenFolder.Enabled = false;
            _btnClose = CreateActionButton("닫기", delegate { Close(); });
            _btnClose.MinimumSize = new Size(76, 34);

            runBtns.Controls.Add(_btnRun);
            runBtns.Controls.Add(_btnCancelRun);
            runBtns.Controls.Add(_btnOpenFolder);
            runBtns.Controls.Add(_btnClose);

            bottomBar.Controls.Add(progStack, 0, 0);
            bottomBar.Controls.Add(runBtns, 1, 0);

            mainGrid.Controls.Add(leftPane, 0, 0);
            mainGrid.Controls.Add(rightScroll, 1, 0);
            mainGrid.Controls.Add(bottomBar, 0, 1);
            mainGrid.SetColumnSpan(bottomBar, 2);

            Controls.Add(mainGrid);
            Controls.Add(brand);

            DragEnter += delegate(object sender, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                    e.Effect = DragDropEffects.Copy;
            };
            DragDrop += OnDropFiles;
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (_isRunning)
                {
                    e.Cancel = true;
                    MessageBox.Show(this, "변환 작업이 진행 중입니다. 먼저 [중단]을 누르십시오.", "일괄 변환", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                SaveOptionsToSettings();
            };
        }

        private Button CreateActionButton(string text, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(84, 30);
            btn.Padding = new Padding(10, 2, 10, 2);
            btn.Margin = new Padding(0, 0, 6, 4);
            btn.Click += onClick;
            return btn;
        }

        private Button CreateMiniButton(string text, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(46, 25);
            btn.Padding = new Padding(6, 1, 6, 1);
            btn.Margin = new Padding(0, 1, 4, 2);
            btn.Click += onClick;
            return btn;
        }

        private void LoadOptionsFromSettings()
        {
            _rbResizeOrig.Checked = (_settings.BatchResize == BatchResizeMode.Original);
            _rbResizeLong.Checked = (_settings.BatchResize == BatchResizeMode.MaxLongEdge);
            _rbResizePct.Checked = (_settings.BatchResize == BatchResizeMode.Percent);
            _numMaxEdge.Value = Math.Max(_numMaxEdge.Minimum, Math.Min(_numMaxEdge.Maximum, _settings.BatchMaxLongEdge));
            _numPercent.Value = Math.Max(_numPercent.Minimum, Math.Min(_numPercent.Maximum, _settings.BatchPercent));
            _chkNoUpscale.Checked = _settings.BatchNoUpscale;

            _rbFmtJpg.Checked = string.Equals(_settings.BatchFormat, "JPG", StringComparison.OrdinalIgnoreCase);
            _rbFmtPng.Checked = string.Equals(_settings.BatchFormat, "PNG", StringComparison.OrdinalIgnoreCase);
            _rbFmtBmp.Checked = string.Equals(_settings.BatchFormat, "BMP", StringComparison.OrdinalIgnoreCase);
            if (!_rbFmtJpg.Checked && !_rbFmtPng.Checked && !_rbFmtBmp.Checked) _rbFmtJpg.Checked = true;
            _trkQuality.Value = Math.Max(50, Math.Min(98, _settings.BatchJpegQuality));
            UpdateQualityLabel();

            _chkRename.Checked = _settings.BatchRenameEnabled;
            _txtPrefix.Text = _settings.BatchRenamePrefix ?? "사진_";
            _numStartNo.Value = Math.Max(0, Math.Min(99999, _settings.BatchRenameStartNumber));

            _chkStripExif.Checked = _settings.BatchStripExif;
            _txtSubfolder.Text = string.IsNullOrWhiteSpace(_settings.BatchSubfolderName) ? "변환결과" : _settings.BatchSubfolderName;
        }

        private void SaveOptionsToSettings()
        {
            _settings.BatchResize = _rbResizeOrig.Checked
                ? BatchResizeMode.Original
                : (_rbResizePct.Checked ? BatchResizeMode.Percent : BatchResizeMode.MaxLongEdge);
            _settings.BatchMaxLongEdge = (int)_numMaxEdge.Value;
            _settings.BatchPercent = (int)_numPercent.Value;
            _settings.BatchNoUpscale = _chkNoUpscale.Checked;
            _settings.BatchFormat = _rbFmtPng.Checked ? "PNG" : (_rbFmtBmp.Checked ? "BMP" : "JPG");
            _settings.BatchJpegQuality = _trkQuality.Value;
            _settings.BatchRenameEnabled = _chkRename.Checked;
            _settings.BatchRenamePrefix = _txtPrefix.Text;
            _settings.BatchRenameStartNumber = (int)_numStartNo.Value;
            _settings.BatchStripExif = _chkStripExif.Checked;
            _settings.BatchSubfolderName = string.IsNullOrWhiteSpace(_txtSubfolder.Text) ? "변환결과" : _txtSubfolder.Text.Trim();
            _settings.Save(_iniPath);
        }

        private BatchOptions BuildCurrentOptions()
        {
            BatchOptions opt = new BatchOptions();
            opt.ResizeMode = _rbResizeOrig.Checked
                ? BatchResizeMode.Original
                : (_rbResizePct.Checked ? BatchResizeMode.Percent : BatchResizeMode.MaxLongEdge);
            opt.MaxLongEdge = (int)_numMaxEdge.Value;
            opt.Percent = (int)_numPercent.Value;
            opt.NoUpscale = _chkNoUpscale.Checked;
            opt.OutputFormat = _rbFmtPng.Checked ? "PNG" : (_rbFmtBmp.Checked ? "BMP" : "JPG");
            opt.JpegQuality = _trkQuality.Value;
            opt.RenameEnabled = _chkRename.Checked;
            opt.RenamePrefix = _txtPrefix.Text;
            opt.RenameStartNumber = (int)_numStartNo.Value;
            opt.StripExif = _chkStripExif.Checked;
            opt.UseSubfolder = _rbOutSubfolder.Checked;
            opt.SubfolderName = string.IsNullOrWhiteSpace(_txtSubfolder.Text) ? "변환결과" : _txtSubfolder.Text.Trim();
            opt.CustomOutputFolder = _txtCustomDir.Text.Trim();
            return opt;
        }

        private void ApplyTheme()
        {
            ThemePalette p = ThemePalette.ForSettings(_settings);
            BackColor = p.WindowBack;
            ForeColor = p.TextPrimary;

            _listView.BackColor = p.InputBack;
            _listView.ForeColor = p.TextPrimary;

            GroupBox[] groups = new GroupBox[] { _grpResize, _grpFormat, _grpRename, _grpSafety };
            for (int i = 0; i < groups.Length; i++) groups[i].ForeColor = p.TextPrimary;

            Control[] inputs = new Control[] { _numMaxEdge, _numPercent, _txtPrefix, _numStartNo, _txtSubfolder, _txtCustomDir };
            for (int i = 0; i < inputs.Length; i++)
            {
                inputs[i].BackColor = p.InputBack;
                inputs[i].ForeColor = p.TextPrimary;
            }

            _lblRenamePreview.ForeColor = p.Accent;
            _lblProtectNote.ForeColor = p.TextMuted;
            _lblProgress.ForeColor = p.TextMuted;

            Button[] stdBtns = new Button[]
            {
                _btnAddFiles, _btnLoadFolder, _btnRemoveSelected, _btnClearList,
                _btnPreset1920, _btnPreset1280, _btnPreset800, _btnBrowseDir,
                _btnCancelRun, _btnOpenFolder, _btnClose
            };
            for (int i = 0; i < stdBtns.Length; i++)
            {
                ThemePalette.StyleButton(stdBtns[i], p, false);
            }
            ThemePalette.StyleButton(_btnRun, p, true);

            if (IsHandleCreated)
            {
                NativeMethods.ApplyDarkTitleBar(Handle, p.IsDark);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyDarkTitleBar(Handle, _settings.ResolveIsDark());
        }

        private void OnOptionChanged(object sender, EventArgs e)
        {
            UpdateOptionEnableState();
            RefreshPreviewNames();
        }

        private void UpdateOptionEnableState()
        {
            _numMaxEdge.Enabled = _rbResizeLong.Checked;
            _numPercent.Enabled = _rbResizePct.Checked;
            _chkNoUpscale.Enabled = !_rbResizeOrig.Checked;

            _trkQuality.Enabled = _rbFmtJpg.Checked;
            _lblQuality.Enabled = _rbFmtJpg.Checked;

            _txtPrefix.Enabled = _chkRename.Checked;
            _numStartNo.Enabled = _chkRename.Checked;

            _txtSubfolder.Enabled = _rbOutSubfolder.Checked;
            _txtCustomDir.Enabled = _rbOutCustom.Checked;
            _btnBrowseDir.Enabled = _rbOutCustom.Checked;
        }

        private void UpdateQualityLabel()
        {
            _lblQuality.Text = string.Format(CultureInfo.InvariantCulture, "품질: {0}", _trkQuality.Value);
        }

        private void RefreshPreviewNames()
        {
            BatchOptions opt = BuildCurrentOptions();
            string sampleSrc = _files.Count > 0 ? _files[0] : "sample.jpg";
            _lblRenamePreview.Text = "미리보기: " + ImageEngine.PreviewBatchFileName(sampleSrc, 0, opt);

            _listView.BeginUpdate();
            try
            {
                for (int i = 0; i < _listView.Items.Count && i < _files.Count; i++)
                {
                    _listView.Items[i].SubItems[1].Text = ImageEngine.PreviewBatchFileName(_files[i], i, opt);
                }
            }
            finally
            {
                _listView.EndUpdate();
            }
        }

        private void AddFiles(IEnumerable<string> paths)
        {
            HashSet<string> existing = new HashSet<string>(_files, StringComparer.OrdinalIgnoreCase);
            List<string> toAdd = new List<string>();
            foreach (string raw in paths)
            {
                if (Directory.Exists(raw))
                {
                    List<string> dirImgs = ImageEngine.ListFolderImages(raw);
                    for (int i = 0; i < dirImgs.Count; i++)
                    {
                        if (existing.Add(dirImgs[i])) toAdd.Add(dirImgs[i]);
                    }
                }
                else if (File.Exists(raw) && ImageEngine.IsSupportedExtension(raw))
                {
                    string full = Path.GetFullPath(raw);
                    if (existing.Add(full)) toAdd.Add(full);
                }
            }

            if (toAdd.Count == 0) return;

            _files.AddRange(toAdd);
            RebuildListView();
        }

        private void RebuildListView()
        {
            BatchOptions opt = BuildCurrentOptions();
            _listView.BeginUpdate();
            try
            {
                _listView.Items.Clear();
                for (int i = 0; i < _files.Count; i++)
                {
                    ListViewItem item = new ListViewItem(Path.GetFileName(_files[i]));
                    item.SubItems.Add(ImageEngine.PreviewBatchFileName(_files[i], i, opt));
                    item.SubItems.Add("대기");
                    item.ToolTipText = _files[i];
                    _listView.Items.Add(item);
                }
            }
            finally
            {
                _listView.EndUpdate();
            }
            _lblListHeader.Text = string.Format(
                CultureInfo.InvariantCulture,
                "변환 대상 목록 ({0}장) — 사진 파일이나 폴더를 끌어다 놓으십시오.",
                _files.Count);
        }

        private void OnDropFiles(object sender, DragEventArgs e)
        {
            if (_isRunning) return;
            string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped != null && dropped.Length > 0)
            {
                AddFiles(dropped);
            }
        }

        private void OnAddFilesClick(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "일괄 변환할 이미지 선택";
                dlg.Filter = ImageEngine.OpenFileFilter;
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    AddFiles(dlg.FileNames);
                }
            }
        }

        private void OnLoadFolderClick(object sender, EventArgs e)
        {
            if (_initialFolderFiles.Count > 0)
            {
                AddFiles(_initialFolderFiles);
            }
        }

        private void OnRemoveSelectedClick(object sender, EventArgs e)
        {
            if (_listView.SelectedIndices.Count == 0) return;
            List<int> indices = new List<int>();
            foreach (int idx in _listView.SelectedIndices) indices.Add(idx);
            indices.Sort();
            for (int i = indices.Count - 1; i >= 0; i--)
            {
                int idx = indices[i];
                if (idx >= 0 && idx < _files.Count)
                {
                    _files.RemoveAt(idx);
                }
            }
            RebuildListView();
        }

        private void OnClearListClick(object sender, EventArgs e)
        {
            _files.Clear();
            RebuildListView();
        }

        private void OnBrowseFolderClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "변환 결과를 저장할 폴더를 선택하십시오.";
                if (Directory.Exists(_txtCustomDir.Text))
                {
                    dlg.SelectedPath = _txtCustomDir.Text;
                }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _rbOutCustom.Checked = true;
                    _txtCustomDir.Text = dlg.SelectedPath;
                }
            }
        }

        private void OnRunBatchClick(object sender, EventArgs e)
        {
            if (_isRunning) return;
            if (_files.Count == 0)
            {
                MessageBox.Show(this, "변환할 이미지가 없습니다. 먼저 파일을 추가하십시오.", "일괄 변환", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            BatchOptions opt = BuildCurrentOptions();
            if (!opt.UseSubfolder && string.IsNullOrWhiteSpace(opt.CustomOutputFolder))
            {
                MessageBox.Show(this, "지정 폴더 경로를 입력하거나 [찾아보기]로 선택하십시오.", "일괄 변환", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SaveOptionsToSettings();

            _isRunning = true;
            _cancelRequested = false;
            _lastOutputFolder = null;
            _progress.Minimum = 0;
            _progress.Maximum = _files.Count;
            _progress.Value = 0;
            _lblProgress.Text = "변환 준비 중...";
            SetControlsBusy(true);

            List<string> snapshot = new List<string>(_files);

            ThreadPool.QueueUserWorkItem(delegate
            {
                BatchSummary summary = ImageEngine.RunBatch(
                    snapshot,
                    opt,
                    delegate(int done, int total, BatchItemResult item)
                    {
                        if (IsDisposed || !IsHandleCreated) return;
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed) return;
                            _progress.Value = Math.Min(_progress.Maximum, done);
                            int idx = done - 1;
                            if (idx >= 0 && idx < _listView.Items.Count)
                            {
                                _listView.Items[idx].SubItems[2].Text = item.Success
                                    ? string.Format(CultureInfo.InvariantCulture, "완료 ({0})", ImageEngine.FormatFileSize(item.OutputSizeBytes))
                                    : "실패";
                            }
                            _lblProgress.Text = string.Format(CultureInfo.InvariantCulture, "변환 중... {0} / {1}", done, total);
                        });
                    },
                    delegate { return _cancelRequested; });

                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed) return;
                        _isRunning = false;
                        _lastOutputFolder = summary.LastOutputFolder;
                        SetControlsBusy(false);
                        _btnOpenFolder.Enabled = !string.IsNullOrEmpty(_lastOutputFolder) && Directory.Exists(_lastOutputFolder);

                        string stateText = summary.Cancelled ? "중단됨" : "변환 완료";
                        _lblProgress.Text = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} — 성공 {1}장, 실패 {2}장",
                            stateText, summary.SuccessCount, summary.FailedCount);
                    });
                }
            });
        }

        private void SetControlsBusy(bool busy)
        {
            _btnRun.Enabled = !busy;
            _btnCancelRun.Enabled = busy;
            _btnAddFiles.Enabled = !busy;
            _btnLoadFolder.Enabled = !busy && _initialFolderFiles.Count > 0;
            _btnRemoveSelected.Enabled = !busy;
            _btnClearList.Enabled = !busy;
            _btnClose.Enabled = !busy;
            _grpResize.Enabled = !busy;
            _grpFormat.Enabled = !busy;
            _grpRename.Enabled = !busy;
            _grpSafety.Enabled = !busy;
        }

        private void OnOpenResultFolderClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_lastOutputFolder) || !Directory.Exists(_lastOutputFolder)) return;
            try
            {
                Process.Start("explorer.exe", "\"" + _lastOutputFolder + "\"");
            }
            catch
            {
            }
        }
    }
}
