using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace OpenViewer
{
    public sealed class MainForm : Form
    {
        private readonly string _iniPath;
        private readonly AppSettings _settings;
        private readonly ImageCache _cache;
        private readonly ToolTip _toolTip;
        private readonly List<Bitmap> _glyphBitmaps = new List<Bitmap>();

        private List<string> _files = new List<string>();
        private int _currentIndex = -1;
        private LoadedImage _currentLoaded;

        // 단일 사진 편집 상태 및 Undo 스택
        private Bitmap _editedBitmap;
        private readonly List<Bitmap> _undoStack = new List<Bitmap>();
        private const int MaxUndoSteps = 10;

        // 전체화면 복원 상태
        private bool _isFullscreen;
        private FormBorderStyle _savedBorderStyle;
        private FormWindowState _savedWindowState;
        private Rectangle _savedBounds;

        // 상단 헤더 바
        private Panel _brandBar;
        private Panel _headerBar;
        private FlowLayoutPanel _headerLeft;
        private FlowLayoutPanel _headerRight;
        private Panel _headerLogoBox;
        private Label _lblBrandTitle;
        private Label _lblVersionBadge;
        private FlowLayoutPanel _cropBar;

        // 중앙 스테이지 (캔버스 + 빈 시작 카드)
        private Panel _stageHost;
        private CanvasControl _canvas;
        private Panel _startCard;
        private Panel _startLogoBox;
        private Label _lblStartTitle;
        private Label _lblStartSub;
        private Button _btnStartOpen;
        private Button _btnStartBatch;
        private Button _btnStartAssoc;
        private Panel _startDivider;
        private Label _lblStartShortcuts;

        // 하단 필름스트립 및 상태/빠른 조작 바
        private FilmstripControl _filmstrip;
        private Panel _statusBar;
        private Label _lblStatusLeft;
        private FlowLayoutPanel _statusQuickFlow;

        // 상단 핵심 버튼 (슬림 9버튼)
        private Button _btnOpen;
        private Button _btnCrop;
        private Button _btnRotate;
        private Button _btnResize;
        private Button _btnUndo;
        private Button _btnSave;
        private Button _btnBatch;
        private Button _btnSettings;
        private Button _btnThemeToggle;
        private ContextMenuStrip _rotateMenu;

        // 자르기 바
        private Label _lblCropTitle;
        private Button _btnCropFree;
        private Button _btnCrop1x1;
        private Button _btnCrop4x3;
        private Button _btnCrop16x9;
        private Label _lblCropSize;
        private Button _btnCropApply;
        private Button _btnCropCancel;

        // 하단 빠른 조작 버튼
        private Button _btnZoomOut;
        private Button _btnZoomLevel;
        private Button _btnZoomIn;
        private Button _btnZoomFit;
        private Button _btnFilmstrip;
        private Button _btnInfo;
        private Button _btnDelete;

        private readonly List<Panel> _dividers = new List<Panel>();

        public MainForm(string initialPath)
        {
            _iniPath = AppSettings.GetDefaultIniPath();
            _settings = AppSettings.Load(_iniPath);
            _cache = new ImageCache(4);
            _toolTip = new ToolTip();

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Malgun Gothic", 9f, FontStyle.Regular);
            Text = "열린뷰어 v1.0";
            MinimumSize = new Size(860, 540);
            Size = new Size(1120, 740);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            KeyPreview = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            BuildLayout();
            ApplyTheme();

            _canvas.ShowInfoOverlay = _settings.ShowInfoOverlay;
            _filmstrip.Visible = _settings.ShowFilmstrip;
            UpdateStartCardVisibility();
            UpdateActionStates();
            UpdateStatusBar();

            if (!string.IsNullOrEmpty(initialPath))
            {
                Load += delegate { OpenPath(initialPath); };
            }
        }

        private void BuildLayout()
        {
            _brandBar = ThemePalette.CreateBrandBar();

            // ===== 슬림 상단 바 (좌: 핵심 작업 / 우: 설정 + 다크·라이트 원클릭 토글) =====
            _headerBar = new Panel();
            _headerBar.Dock = DockStyle.Top;
            _headerBar.Height = 42;
            _headerBar.Padding = new Padding(8, 5, 8, 5);
            _headerBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                ThemePalette p = ThemePalette.ForSettings(_settings);
                using (Pen line = new Pen(p.Border, 1f))
                {
                    e.Graphics.DrawLine(line, 0, _headerBar.Height - 1, _headerBar.Width, _headerBar.Height - 1);
                }
            };

            _headerLeft = new FlowLayoutPanel();
            _headerLeft.Dock = DockStyle.Left;
            _headerLeft.AutoSize = true;
            _headerLeft.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _headerLeft.WrapContents = false;
            _headerLeft.BackColor = Color.Transparent;

            _headerRight = new FlowLayoutPanel();
            _headerRight.Dock = DockStyle.Right;
            _headerRight.AutoSize = true;
            _headerRight.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _headerRight.WrapContents = false;
            _headerRight.BackColor = Color.Transparent;

            // 상단 좌측 브랜드 마크 + 버전 배지
            _headerLogoBox = new Panel();
            _headerLogoBox.Size = new Size(22, 22);
            _headerLogoBox.Margin = new Padding(2, 4, 5, 4);
            _headerLogoBox.Paint += delegate(object sender, PaintEventArgs e)
            {
                ThemePalette.DrawAppLogo(e.Graphics, new Rectangle(1, 1, _headerLogoBox.Width - 2, _headerLogoBox.Height - 2));
            };

            _lblBrandTitle = new Label();
            _lblBrandTitle.Text = "열린뷰어";
            _lblBrandTitle.Font = new Font("Malgun Gothic", 9.5f, FontStyle.Bold);
            _lblBrandTitle.AutoSize = true;
            _lblBrandTitle.Margin = new Padding(0, 6, 4, 4);

            _lblVersionBadge = new Label();
            _lblVersionBadge.Text = "v1.0";
            _lblVersionBadge.Font = new Font("Malgun Gothic", 7.8f, FontStyle.Bold);
            _lblVersionBadge.AutoSize = true;
            _lblVersionBadge.Padding = new Padding(5, 1, 5, 2);
            _lblVersionBadge.Margin = new Padding(0, 6, 2, 4);

            _headerLeft.Controls.Add(_headerLogoBox);
            _headerLeft.Controls.Add(_lblBrandTitle);
            _headerLeft.Controls.Add(_lblVersionBadge);
            _headerLeft.Controls.Add(CreateVerticalDivider(20));

            _btnOpen = CreateHeaderButton("열기", "사진 파일 열기 (Ctrl+O)", delegate { OpenFileDialogAndLoad(); });
            _headerLeft.Controls.Add(_btnOpen);
            _headerLeft.Controls.Add(CreateVerticalDivider(20));

            _btnCrop = CreateHeaderButton("자르기", "사진 자르기 (C)", delegate { ToggleCropMode(); });
            _btnRotate = CreateHeaderButton("회전 ▾", "회전 및 좌우 반전 (R / L / H)", OnRotateButtonClick);
            _btnResize = CreateHeaderButton("크기", "크기 조절", delegate { ShowResizeDialog(); });
            _btnUndo = CreateHeaderButton("되돌리기", "편집 되돌리기 (Ctrl+Z)", delegate { UndoEdit(); });
            _btnSave = CreateHeaderButton("저장", "다른 이름으로 저장 (Ctrl+Shift+S) · 원본 덮어쓰기 (Ctrl+S)", delegate { SaveAsImage(); });

            _headerLeft.Controls.Add(_btnCrop);
            _headerLeft.Controls.Add(_btnRotate);
            _headerLeft.Controls.Add(_btnResize);
            _headerLeft.Controls.Add(_btnUndo);
            _headerLeft.Controls.Add(_btnSave);
            _headerLeft.Controls.Add(CreateVerticalDivider(20));

            _btnBatch = CreateHeaderButton("일괄변환", "여러 장 일괄 변환·정리 (Ctrl+B)", delegate { OpenBatchForm(null); });
            _headerLeft.Controls.Add(_btnBatch);

            _btnSettings = CreateHeaderButton("설정", "테마·휠·기본 뷰어 설정", delegate { OpenSettingsDialog(); });
            _btnThemeToggle = CreateHeaderButton("다크", "라이트 / 다크 화면 전환", delegate { ToggleLightDarkTheme(); });
            _headerRight.Controls.Add(_btnSettings);
            _headerRight.Controls.Add(_btnThemeToggle);

            _headerBar.Controls.Add(_headerLeft);
            _headerBar.Controls.Add(_headerRight);

            // 회전 드롭다운 메뉴
            _rotateMenu = new ContextMenuStrip();
            _rotateMenu.Items.Add("오른쪽 90° 회전 (R)", null, delegate { ApplyRotateFlip(RotateFlipType.Rotate90FlipNone); });
            _rotateMenu.Items.Add("왼쪽 90° 회전 (L)", null, delegate { ApplyRotateFlip(RotateFlipType.Rotate270FlipNone); });
            _rotateMenu.Items.Add(new ToolStripSeparator());
            _rotateMenu.Items.Add("좌우 반전 (H)", null, delegate { ApplyRotateFlip(RotateFlipType.RotateNoneFlipX); });

            // ===== 자르기 컨텍스트 바 =====
            _cropBar = new FlowLayoutPanel();
            _cropBar.Dock = DockStyle.Top;
            _cropBar.AutoSize = true;
            _cropBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _cropBar.WrapContents = true;
            _cropBar.Padding = new Padding(10, 5, 10, 6);
            _cropBar.Visible = false;
            _cropBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                ThemePalette p = ThemePalette.ForSettings(_settings);
                using (Pen line = new Pen(p.Border, 1f))
                {
                    e.Graphics.DrawLine(line, 0, _cropBar.Height - 1, _cropBar.Width, _cropBar.Height - 1);
                }
            };

            _lblCropTitle = new Label();
            _lblCropTitle.Text = "자르기 비율";
            _lblCropTitle.AutoSize = true;
            _lblCropTitle.Margin = new Padding(2, 6, 8, 4);
            _cropBar.Controls.Add(_lblCropTitle);

            _btnCropFree = AddCropButton("자유", delegate { SetCropPreset(CropAspectPreset.Free); });
            _btnCrop1x1 = AddCropButton("1:1", delegate { SetCropPreset(CropAspectPreset.Ratio1x1); });
            _btnCrop4x3 = AddCropButton("4:3", delegate { SetCropPreset(CropAspectPreset.Ratio4x3); });
            _btnCrop16x9 = AddCropButton("16:9", delegate { SetCropPreset(CropAspectPreset.Ratio16x9); });

            _lblCropSize = new Label();
            _lblCropSize.Text = "";
            _lblCropSize.AutoSize = true;
            _lblCropSize.Margin = new Padding(12, 6, 12, 4);
            _cropBar.Controls.Add(_lblCropSize);

            _btnCropApply = AddCropButton("적용 (Enter)", delegate { CommitCrop(); });
            _btnCropCancel = AddCropButton("취소 (Esc)", delegate { CancelCropMode(); });

            // ===== 중앙 스테이지 (캔버스 + 시작 화면 카드) =====
            _stageHost = new Panel();
            _stageHost.Dock = DockStyle.Fill;
            _stageHost.AllowDrop = true;
            _stageHost.DragEnter += OnDragEnterFiles;
            _stageHost.DragDrop += OnDragDropFiles;

            _canvas = new CanvasControl();
            _canvas.Dock = DockStyle.Fill;
            _canvas.ZoomChanged += delegate { UpdateStatusBar(); };
            _canvas.CanvasDoubleClicked += delegate { ToggleFullscreen(); };
            _canvas.CanvasWheel += OnCanvasWheel;
            _canvas.CropSelectionChanged += delegate { UpdateCropSizeLabel(); };
            _canvas.NavigateRequested += delegate(int delta) { Navigate(delta); };

            BuildStartCard();

            _stageHost.Controls.Add(_startCard);
            _stageHost.Controls.Add(_canvas);
            _startCard.BringToFront();
            _stageHost.Resize += delegate { CenterStartCard(); };

            // ===== 하단 썸네일 바 =====
            _filmstrip = new FilmstripControl();
            _filmstrip.Dock = DockStyle.Bottom;
            _filmstrip.Height = 94;
            _filmstrip.Visible = false;
            _filmstrip.IndexSelected += delegate(int idx) { SelectIndex(idx); };

            // ===== 하단 상태바 + 우측 빠른 조작 =====
            _statusBar = new Panel();
            _statusBar.Dock = DockStyle.Bottom;
            _statusBar.Height = 34;
            _statusBar.Padding = new Padding(12, 3, 8, 3);
            _statusBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                ThemePalette p = ThemePalette.ForSettings(_settings);
                using (Pen line = new Pen(p.Border, 1f))
                {
                    e.Graphics.DrawLine(line, 0, 0, _statusBar.Width, 0);
                }
            };

            _lblStatusLeft = new Label();
            _lblStatusLeft.Dock = DockStyle.Fill;
            _lblStatusLeft.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatusLeft.AutoEllipsis = true;

            _statusQuickFlow = new FlowLayoutPanel();
            _statusQuickFlow.Dock = DockStyle.Right;
            _statusQuickFlow.AutoSize = true;
            _statusQuickFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _statusQuickFlow.WrapContents = false;
            _statusQuickFlow.BackColor = Color.Transparent;

            _btnZoomOut = CreateStatusMiniButton("−", "축소 (-)", 26, delegate { _canvas.ZoomBy(1.0 / 1.2, null); });
            _btnZoomLevel = CreateStatusMiniButton("100%", "원본 크기 100% (1)", 50, delegate { _canvas.SetActualSize(); });
            _btnZoomIn = CreateStatusMiniButton("+", "확대 (+)", 26, delegate { _canvas.ZoomBy(1.2, null); });
            _btnZoomFit = CreateStatusMiniButton("맞춤", "창에 맞춤 (0)", 44, delegate { _canvas.SetFitMode(); });

            _btnFilmstrip = CreateStatusQuickButton("썸네일", "하단 썸네일 바 (F)", delegate { ToggleFilmstrip(); });
            _btnInfo = CreateStatusQuickButton("정보", "사진 정보 오버레이 (Tab)", delegate { ToggleInfoOverlay(); });
            _btnDelete = CreateStatusQuickButton("삭제", "휴지통으로 이동 (Del)", delegate { DeleteCurrentToRecycleBin(); });

            _statusQuickFlow.Controls.Add(_btnZoomOut);
            _statusQuickFlow.Controls.Add(_btnZoomLevel);
            _statusQuickFlow.Controls.Add(_btnZoomIn);
            _statusQuickFlow.Controls.Add(_btnZoomFit);
            _statusQuickFlow.Controls.Add(CreateVerticalDivider(16));
            _statusQuickFlow.Controls.Add(_btnFilmstrip);
            _statusQuickFlow.Controls.Add(_btnInfo);
            _statusQuickFlow.Controls.Add(_btnDelete);

            _statusBar.Controls.Add(_lblStatusLeft);
            _statusBar.Controls.Add(_statusQuickFlow);

            // Dock 순서: Fill -> Bottom -> Top
            Controls.Add(_stageHost);
            Controls.Add(_filmstrip);
            Controls.Add(_statusBar);
            Controls.Add(_cropBar);
            Controls.Add(_headerBar);
            Controls.Add(_brandBar);

            DragEnter += OnDragEnterFiles;
            DragDrop += OnDragDropFiles;
            FormClosing += OnMainFormClosing;
        }

        private void BuildStartCard()
        {
            _startCard = new Panel();
            _startCard.Size = new Size(540, 290);
            _startCard.Padding = new Padding(28, 26, 28, 22);
            _startCard.AllowDrop = true;
            _startCard.DragEnter += OnDragEnterFiles;
            _startCard.DragDrop += OnDragDropFiles;
            _startCard.Paint += delegate(object sender, PaintEventArgs e)
            {
                ThemePalette p = ThemePalette.ForSettings(_settings);
                Rectangle r = new Rectangle(0, 0, _startCard.Width - 1, _startCard.Height - 1);
                using (Pen border = new Pen(p.Border, 1f))
                {
                    e.Graphics.DrawRectangle(border, r);
                }
            };

            TableLayoutPanel stack = new TableLayoutPanel();
            stack.Dock = DockStyle.Fill;
            stack.ColumnCount = 1;
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            stack.RowCount = 6;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 1. 로고
            _startLogoBox = new Panel();
            _startLogoBox.Size = new Size(56, 56);
            _startLogoBox.Anchor = AnchorStyles.None;
            _startLogoBox.Margin = new Padding(0, 0, 0, 10);
            _startLogoBox.Paint += delegate(object sender, PaintEventArgs e)
            {
                ThemePalette.DrawAppLogo(e.Graphics, new Rectangle(2, 2, _startLogoBox.Width - 4, _startLogoBox.Height - 4));
            };

            // 2. 타이틀
            _lblStartTitle = new Label();
            _lblStartTitle.Text = "열린뷰어";
            _lblStartTitle.Font = new Font("Malgun Gothic", 14.5f, FontStyle.Bold);
            _lblStartTitle.AutoSize = true;
            _lblStartTitle.Anchor = AnchorStyles.None;
            _lblStartTitle.Margin = new Padding(0, 0, 0, 4);

            // 3. 안내 문구
            _lblStartSub = new Label();
            _lblStartSub.Text = "사진을 끌어다 놓거나 바로 열어보세요";
            _lblStartSub.Font = new Font("Malgun Gothic", 9.5f, FontStyle.Regular);
            _lblStartSub.AutoSize = true;
            _lblStartSub.Anchor = AnchorStyles.None;
            _lblStartSub.Margin = new Padding(0, 0, 0, 18);

            // 4. 3개 핵심 CTA 버튼
            FlowLayoutPanel ctaRow = new FlowLayoutPanel();
            ctaRow.AutoSize = true;
            ctaRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ctaRow.WrapContents = false;
            ctaRow.Anchor = AnchorStyles.None;
            ctaRow.Margin = new Padding(0, 4, 0, 14);

            _btnStartOpen = CreateStartCtaButton("사진 열기", delegate { OpenFileDialogAndLoad(); });
            _btnStartBatch = CreateStartCtaButton("여러 장 일괄 변환", delegate { OpenBatchForm(null); });
            _btnStartAssoc = CreateStartCtaButton("기본 뷰어로 연결", OnStartAssocClick);

            ctaRow.Controls.Add(_btnStartOpen);
            ctaRow.Controls.Add(_btnStartBatch);
            ctaRow.Controls.Add(_btnStartAssoc);

            // 5. 구분선
            _startDivider = new Panel();
            _startDivider.Height = 1;
            _startDivider.Dock = DockStyle.Top;
            _startDivider.Margin = new Padding(8, 8, 8, 10);

            // 6. 핵심 단축키 1줄 안내
            _lblStartShortcuts = new Label();
            _lblStartShortcuts.Text = "←/→ 사진 이동  ·  휠 확대/축소  ·  Enter 전체화면  ·  C 자르기  ·  Ctrl+B 일괄 변환";
            _lblStartShortcuts.Font = new Font("Malgun Gothic", 8.3f, FontStyle.Regular);
            _lblStartShortcuts.AutoSize = true;
            _lblStartShortcuts.Anchor = AnchorStyles.None;
            _lblStartShortcuts.Margin = new Padding(0, 0, 0, 0);

            stack.Controls.Add(_startLogoBox, 0, 0);
            stack.Controls.Add(_lblStartTitle, 0, 1);
            stack.Controls.Add(_lblStartSub, 0, 2);
            stack.Controls.Add(ctaRow, 0, 3);
            stack.Controls.Add(_startDivider, 0, 4);
            stack.Controls.Add(_lblStartShortcuts, 0, 5);

            _startCard.Controls.Add(stack);
        }

        private void CenterStartCard()
        {
            if (_startCard == null || _stageHost == null) return;
            float dpi = NativeMethods.GetDpiScale(IsHandleCreated ? Handle : IntPtr.Zero);
            int cardW = Math.Min(_stageHost.ClientSize.Width - 32, (int)Math.Round(550 * dpi));
            int cardH = Math.Min(_stageHost.ClientSize.Height - 32, (int)Math.Round(288 * dpi));
            _startCard.Size = new Size(Math.Max(420, cardW), Math.Max(240, cardH));
            _startCard.Left = Math.Max(16, (_stageHost.ClientSize.Width - _startCard.Width) / 2);
            _startCard.Top = Math.Max(16, (_stageHost.ClientSize.Height - _startCard.Height) / 2);
        }

        private Button CreateHeaderButton(string text, string tip, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(0, 30);
            btn.Padding = new Padding(7, 2, 8, 2);
            btn.Margin = new Padding(0, 0, 3, 0);
            btn.TextImageRelation = TextImageRelation.ImageBeforeText;
            btn.ImageAlign = ContentAlignment.MiddleLeft;
            btn.TextAlign = ContentAlignment.MiddleLeft;
            btn.TabStop = false;
            btn.Click += onClick;
            _toolTip.SetToolTip(btn, tip);
            return btn;
        }

        private Button CreateStartCtaButton(string text, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(0, 36);
            btn.Padding = new Padding(12, 4, 14, 4);
            btn.Margin = new Padding(4, 0, 4, 0);
            btn.TextImageRelation = TextImageRelation.ImageBeforeText;
            btn.ImageAlign = ContentAlignment.MiddleLeft;
            btn.TextAlign = ContentAlignment.MiddleLeft;
            btn.TabStop = true;
            btn.Click += onClick;
            return btn;
        }

        private Button CreateStatusMiniButton(string text, string tip, int minW, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(minW, 26);
            btn.Padding = new Padding(4, 1, 4, 1);
            btn.Margin = new Padding(0, 1, 2, 0);
            btn.TabStop = false;
            btn.Click += onClick;
            _toolTip.SetToolTip(btn, tip);
            return btn;
        }

        private Button CreateStatusQuickButton(string text, string tip, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(0, 26);
            btn.Padding = new Padding(6, 1, 7, 1);
            btn.Margin = new Padding(0, 1, 2, 0);
            btn.TextImageRelation = TextImageRelation.ImageBeforeText;
            btn.ImageAlign = ContentAlignment.MiddleLeft;
            btn.TextAlign = ContentAlignment.MiddleLeft;
            btn.TabStop = false;
            btn.Click += onClick;
            _toolTip.SetToolTip(btn, tip);
            return btn;
        }

        private Panel CreateVerticalDivider(int height)
        {
            Panel div = new Panel();
            div.Width = 1;
            div.Height = height;
            div.Margin = new Padding(6, 5, 8, 4);
            _dividers.Add(div);
            return div;
        }

        private Button AddCropButton(string text, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.AutoSize = true;
            btn.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            btn.MinimumSize = new Size(0, 26);
            btn.Padding = new Padding(8, 2, 8, 2);
            btn.Margin = new Padding(0, 0, 4, 0);
            btn.TabStop = false;
            btn.Click += onClick;
            _cropBar.Controls.Add(btn);
            return btn;
        }

        private void ClearGlyphBitmaps()
        {
            for (int i = 0; i < _glyphBitmaps.Count; i++)
            {
                try { _glyphBitmaps[i].Dispose(); } catch { }
            }
            _glyphBitmaps.Clear();
        }

        private void SetButtonGlyph(Button btn, GlyphKind kind, Color color, int size)
        {
            Image old = btn.Image;
            Bitmap bmp = IconGlyphs.CreateGlyph(kind, color, size);
            btn.Image = bmp;
            _glyphBitmaps.Add(bmp);
            if (old != null)
            {
                Bitmap oldBmp = old as Bitmap;
                if (oldBmp != null) _glyphBitmaps.Remove(oldBmp);
                try { old.Dispose(); } catch { }
            }
        }

        public void ApplyTheme()
        {
            ThemePalette p = ThemePalette.ForSettings(_settings);
            float dpi = NativeMethods.GetDpiScale(IsHandleCreated ? Handle : IntPtr.Zero);
            int glyphSz = (int)Math.Round(15 * dpi);
            int smallGlyphSz = (int)Math.Round(14 * dpi);

            BackColor = p.WindowBack;
            ForeColor = p.TextPrimary;

            _headerBar.BackColor = p.ChromeBack;
            _lblBrandTitle.ForeColor = p.TextPrimary;
            _lblVersionBadge.BackColor = p.AccentSoftBack;
            _lblVersionBadge.ForeColor = p.Accent;
            _cropBar.BackColor = p.SurfaceBack;
            _stageHost.BackColor = p.WindowBack;
            _statusBar.BackColor = p.StatusBack;
            _lblStatusLeft.ForeColor = p.TextPrimary;
            _lblCropTitle.ForeColor = p.TextPrimary;
            _lblCropSize.ForeColor = p.Accent;

            // 시작 화면 카드
            _startCard.BackColor = p.CardBack;
            _lblStartTitle.ForeColor = p.TextPrimary;
            _lblStartSub.ForeColor = p.TextMuted;
            _startDivider.BackColor = p.Border;
            _lblStartShortcuts.ForeColor = p.TextMuted;

            ThemePalette.StyleButton(_btnStartOpen, p, true);
            SetButtonGlyph(_btnStartOpen, GlyphKind.Open, Color.White, glyphSz);
            ThemePalette.StyleButton(_btnStartBatch, p, false);
            SetButtonGlyph(_btnStartBatch, GlyphKind.Batch, p.TextPrimary, glyphSz);
            RefreshStartAssocButton(p, glyphSz);

            // 상단 슬림 버튼
            ThemePalette.StyleToolButton(_btnOpen, p, false);
            ThemePalette.StyleToolButton(_btnCrop, p, _canvas.IsCropMode);
            ThemePalette.StyleToolButton(_btnRotate, p, false);
            ThemePalette.StyleToolButton(_btnResize, p, false);
            ThemePalette.StyleToolButton(_btnUndo, p, false);
            ThemePalette.StyleToolButton(_btnSave, p, false);
            ThemePalette.StyleToolButton(_btnBatch, p, false);
            ThemePalette.StyleToolButton(_btnSettings, p, false);
            ThemePalette.StyleToolButton(_btnThemeToggle, p, false);

            SetButtonGlyph(_btnOpen, GlyphKind.Open, p.Accent, glyphSz);
            SetButtonGlyph(_btnCrop, GlyphKind.Crop, _canvas.IsCropMode ? p.Accent : p.TextPrimary, glyphSz);
            SetButtonGlyph(_btnRotate, GlyphKind.Rotate, p.TextPrimary, glyphSz);
            SetButtonGlyph(_btnResize, GlyphKind.Resize, p.TextPrimary, glyphSz);
            SetButtonGlyph(_btnUndo, GlyphKind.Undo, p.TextPrimary, glyphSz);
            SetButtonGlyph(_btnSave, GlyphKind.Save, p.TextPrimary, glyphSz);
            SetButtonGlyph(_btnBatch, GlyphKind.Batch, p.TextPrimary, glyphSz);
            SetButtonGlyph(_btnSettings, GlyphKind.Settings, p.TextMuted, glyphSz);

            _btnThemeToggle.Text = p.IsDark ? "라이트" : "다크";
            SetButtonGlyph(_btnThemeToggle, p.IsDark ? GlyphKind.Sun : GlyphKind.Moon, p.Accent, glyphSz);

            // 하단 빠른 조작 버튼
            ThemePalette.StyleToolButton(_btnZoomOut, p, false);
            ThemePalette.StyleToolButton(_btnZoomLevel, p, false);
            ThemePalette.StyleToolButton(_btnZoomIn, p, false);
            ThemePalette.StyleToolButton(_btnZoomFit, p, false);
            ThemePalette.StyleToolButton(_btnFilmstrip, p, _settings.ShowFilmstrip);
            ThemePalette.StyleToolButton(_btnInfo, p, _settings.ShowInfoOverlay);
            ThemePalette.StyleToolButton(_btnDelete, p, false);

            SetButtonGlyph(_btnFilmstrip, GlyphKind.Filmstrip, _settings.ShowFilmstrip ? p.Accent : p.TextMuted, smallGlyphSz);
            SetButtonGlyph(_btnInfo, GlyphKind.Info, _settings.ShowInfoOverlay ? p.Accent : p.TextMuted, smallGlyphSz);
            SetButtonGlyph(_btnDelete, GlyphKind.Trash, p.TextMuted, smallGlyphSz);

            for (int i = 0; i < _dividers.Count; i++)
            {
                _dividers[i].BackColor = p.Border;
            }

            ThemePalette.StyleButton(_btnCropFree, p, false);
            ThemePalette.StyleButton(_btnCrop1x1, p, false);
            ThemePalette.StyleButton(_btnCrop4x3, p, false);
            ThemePalette.StyleButton(_btnCrop16x9, p, false);
            ThemePalette.StyleButton(_btnCropApply, p, true);
            ThemePalette.StyleButton(_btnCropCancel, p, false);

            _canvas.ApplyTheme(p);
            _filmstrip.ApplyTheme(p);
            UpdateCropPresetHighlight();

            _headerBar.Invalidate();
            _statusBar.Invalidate();
            _startCard.Invalidate();

            if (IsHandleCreated)
            {
                NativeMethods.ApplyDarkTitleBar(Handle, p.IsDark);
            }
        }

        private void RefreshStartAssocButton(ThemePalette p, int glyphSz)
        {
            bool registered = FileAssocHelper.IsRegistered();
            if (registered)
            {
                _btnStartAssoc.Text = "기본 뷰어 등록됨";
                ThemePalette.StyleToolButton(_btnStartAssoc, p, true);
                SetButtonGlyph(_btnStartAssoc, GlyphKind.Check, p.Accent, glyphSz);
                _toolTip.SetToolTip(_btnStartAssoc, "클릭하면 Windows 기본 앱 설정을 엽니다.");
            }
            else
            {
                _btnStartAssoc.Text = "기본 뷰어로 연결";
                ThemePalette.StyleButton(_btnStartAssoc, p, false);
                SetButtonGlyph(_btnStartAssoc, GlyphKind.Link, p.TextPrimary, glyphSz);
                _toolTip.SetToolTip(_btnStartAssoc, "열린뷰어를 사진 기본 앱 목록에 등록합니다.");
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyDarkTitleBar(Handle, _settings.ResolveIsDark());
            CenterStartCard();
        }

        private void ToggleLightDarkTheme()
        {
            _settings.Theme = _settings.ResolveIsDark() ? ThemeMode.Light : ThemeMode.Dark;
            _settings.Save(_iniPath);
            ApplyTheme();
            UpdateStatusBar();
        }

        private void OnRotateButtonClick(object sender, EventArgs e)
        {
            if (GetActiveImage() == null) return;
            _rotateMenu.Show(_btnRotate, new Point(0, _btnRotate.Height + 2));
        }

        private void OnStartAssocClick(object sender, EventArgs e)
        {
            if (FileAssocHelper.IsRegistered())
            {
                FileAssocHelper.OpenWindowsDefaultAppsSettings();
                return;
            }

            try
            {
                FileAssocHelper.Register(Application.ExecutablePath);
                ApplyTheme();
                DialogResult res = MessageBox.Show(
                    this,
                    "열린뷰어가 기본 앱 목록에 등록되었습니다.\n지금 Windows 기본 앱 설정을 열어 사진 파일의 기본 앱으로 지정하시겠습니까?",
                    "기본 뷰어 연결",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (res == DialogResult.Yes)
                {
                    FileAssocHelper.OpenWindowsDefaultAppsSettings();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "기본 뷰어 등록 중 오류가 발생했습니다.\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ============================================================
        // 파일/폴더 열기 및 탐색
        // ============================================================

        public void OpenPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!ConfirmDiscardEdits()) return;

            if (Directory.Exists(path))
            {
                List<string> found = ImageEngine.ListFolderImages(path);
                if (found.Count == 0)
                {
                    MessageBox.Show(this, "선택한 폴더에 지원하는 사진 파일이 없습니다.", "열린뷰어", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _files = found;
                _cache.Clear();
                _filmstrip.SetFiles(_files, 0);
                ShowIndex(0);
                return;
            }

            if (File.Exists(path))
            {
                string full = Path.GetFullPath(path);
                List<string> list = ImageEngine.ListFolderImages(full);
                int idx = list.FindIndex(delegate(string s)
                {
                    return string.Equals(Path.GetFullPath(s), full, StringComparison.OrdinalIgnoreCase);
                });
                if (idx < 0)
                {
                    list.Insert(0, full);
                    idx = 0;
                }
                _files = list;
                _cache.Clear();
                _filmstrip.SetFiles(_files, idx);
                ShowIndex(idx);
            }
        }

        private void OpenFileDialogAndLoad()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "사진 열기";
                dlg.Filter = ImageEngine.OpenFileFilter;
                if (_currentIndex >= 0 && _currentIndex < _files.Count)
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(_files[_currentIndex]);
                }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    OpenPath(dlg.FileName);
                }
            }
        }

        public void Navigate(int delta)
        {
            if (_files.Count == 0) return;
            if (_canvas.IsCropMode) CancelCropMode();
            int next = _currentIndex + delta;
            if (next < 0) next = _files.Count - 1;
            else if (next >= _files.Count) next = 0;
            SelectIndex(next);
        }

        public void SelectIndex(int index)
        {
            if (index < 0 || index >= _files.Count) return;
            if (index == _currentIndex && _editedBitmap == null) return;
            if (!ConfirmDiscardEdits()) return;
            ShowIndex(index);
        }

        private void ShowIndex(int index)
        {
            CancelCropMode();
            ClearEditState();

            _currentIndex = index;
            string path = _files[index];
            _currentLoaded = _cache.GetOrLoad(path);

            _canvas.CanNavigate = _files.Count > 1;
            if (_currentLoaded == null || _currentLoaded.IsError)
            {
                string err = _currentLoaded != null ? _currentLoaded.ErrorMessage : "사진을 불러올 수 없습니다.";
                _canvas.SetImage(null, _currentLoaded != null ? _currentLoaded.Meta : null, err, false, true);
            }
            else
            {
                _canvas.SetImage(_currentLoaded.Image, _currentLoaded.Meta, null, _currentLoaded.Meta.IsAnimated, true);
            }

            UpdateStartCardVisibility();
            _filmstrip.SetSelectedIndex(index);
            _cache.PreloadNeighbors(_files, index);

            Text = Path.GetFileName(path) + " - 열린뷰어 v1.0";
            UpdateActionStates();
            UpdateStatusBar();
        }

        private void UpdateStartCardVisibility()
        {
            bool showStart = (_files.Count == 0);
            _canvas.Visible = !showStart;
            _startCard.Visible = showStart;
            _filmstrip.Visible = !_isFullscreen && _settings.ShowFilmstrip && !showStart;
            if (showStart)
            {
                CenterStartCard();
                _startCard.BringToFront();
            }
        }

        private Image GetActiveImage()
        {
            if (_editedBitmap != null) return _editedBitmap;
            if (_currentLoaded != null && !_currentLoaded.IsError) return _currentLoaded.Image;
            return null;
        }

        // ============================================================
        // 단일 사진 최소 편집 (자르기 / 90° 회전·반전 / 크기 조절 / Undo)
        // ============================================================

        public void ToggleCropMode()
        {
            if (GetActiveImage() == null) return;
            if (_canvas.IsCropMode)
            {
                CancelCropMode();
            }
            else
            {
                _canvas.EnterCropMode();
                _cropBar.Visible = true;
                ApplyTheme();
                UpdateCropSizeLabel();
            }
        }

        private void SetCropPreset(CropAspectPreset preset)
        {
            _canvas.SetCropAspect(preset);
            UpdateCropPresetHighlight();
            UpdateCropSizeLabel();
        }

        private void UpdateCropPresetHighlight()
        {
            ThemePalette p = ThemePalette.ForSettings(_settings);
            CropAspectPreset cur = _canvas.CropAspect;
            ThemePalette.StyleButton(_btnCropFree, p, cur == CropAspectPreset.Free);
            ThemePalette.StyleButton(_btnCrop1x1, p, cur == CropAspectPreset.Ratio1x1);
            ThemePalette.StyleButton(_btnCrop4x3, p, cur == CropAspectPreset.Ratio4x3);
            ThemePalette.StyleButton(_btnCrop16x9, p, cur == CropAspectPreset.Ratio16x9);
        }

        private void UpdateCropSizeLabel()
        {
            if (!_canvas.IsCropMode) return;
            Rectangle r = _canvas.GetCropPixelRect();
            _lblCropSize.Text = string.Format(CultureInfo.InvariantCulture, "선택: {0} × {1} px", r.Width, r.Height);
        }

        private void CommitCrop()
        {
            Image active = GetActiveImage();
            if (!_canvas.IsCropMode || active == null) return;

            Rectangle cropRect = _canvas.GetCropPixelRect();
            Bitmap cropped = ImageEngine.CropBitmap(active, cropRect);
            CancelCropMode();
            PushEditBitmap(cropped);
        }

        private void CancelCropMode()
        {
            if (!_canvas.IsCropMode && !_cropBar.Visible) return;
            _canvas.ExitCropMode();
            _cropBar.Visible = false;
            ApplyTheme();
        }

        private void ApplyRotateFlip(RotateFlipType op)
        {
            Image active = GetActiveImage();
            if (active == null) return;
            if (_canvas.IsCropMode) CancelCropMode();
            Bitmap next = ImageEngine.RotateFlipBitmap(active, op);
            PushEditBitmap(next);
        }

        private void ShowResizeDialog()
        {
            Image active = GetActiveImage();
            if (active == null) return;
            if (_canvas.IsCropMode) CancelCropMode();

            using (ResizeDialog dlg = new ResizeDialog(active.Width, active.Height, ThemePalette.ForSettings(_settings)))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (dlg.TargetWidth != active.Width || dlg.TargetHeight != active.Height)
                    {
                        Bitmap resized = ImageEngine.ResizeBitmap(active, dlg.TargetWidth, dlg.TargetHeight);
                        PushEditBitmap(resized);
                    }
                }
            }
        }

        private void PushEditBitmap(Bitmap newBitmap)
        {
            if (_editedBitmap != null)
            {
                _undoStack.Add(_editedBitmap);
                while (_undoStack.Count > MaxUndoSteps)
                {
                    _undoStack[0].Dispose();
                    _undoStack.RemoveAt(0);
                }
            }
            else if (_currentLoaded != null && !_currentLoaded.IsError && _currentLoaded.Image != null)
            {
                _undoStack.Add(ImageEngine.DetachBitmap(_currentLoaded.Image));
            }

            _editedBitmap = newBitmap;
            _canvas.SetImage(_editedBitmap, BuildActiveMeta(), null, false, true);
            UpdateActionStates();
            UpdateStatusBar();
        }

        public void UndoEdit()
        {
            if (_canvas.IsCropMode) CancelCropMode();
            if (_undoStack.Count == 0) return;

            if (_editedBitmap != null)
            {
                _editedBitmap.Dispose();
                _editedBitmap = null;
            }

            int lastIdx = _undoStack.Count - 1;
            Bitmap prev = _undoStack[lastIdx];
            _undoStack.RemoveAt(lastIdx);

            if (_undoStack.Count == 0 && _currentLoaded != null && !_currentLoaded.IsError)
            {
                prev.Dispose();
                _canvas.SetImage(_currentLoaded.Image, _currentLoaded.Meta, null, _currentLoaded.Meta.IsAnimated, true);
            }
            else
            {
                _editedBitmap = prev;
                _canvas.SetImage(_editedBitmap, BuildActiveMeta(), null, false, true);
            }

            UpdateActionStates();
            UpdateStatusBar();
        }

        private ImageMeta BuildActiveMeta()
        {
            ImageMeta m = new ImageMeta();
            if (_currentLoaded != null && _currentLoaded.Meta != null)
            {
                m.FilePath = _currentLoaded.Meta.FilePath;
                m.FileName = _currentLoaded.Meta.FileName;
                m.FileSizeBytes = _currentLoaded.Meta.FileSizeBytes;
                m.FormatName = _currentLoaded.Meta.FormatName;
                m.CameraModel = _currentLoaded.Meta.CameraModel;
                m.DateTaken = _currentLoaded.Meta.DateTaken;
                m.ExposureTime = _currentLoaded.Meta.ExposureTime;
                m.FNumber = _currentLoaded.Meta.FNumber;
                m.IsoSpeed = _currentLoaded.Meta.IsoSpeed;
                m.FocalLength = _currentLoaded.Meta.FocalLength;
                m.HasGps = _currentLoaded.Meta.HasGps;
            }
            Image img = GetActiveImage();
            if (img != null)
            {
                m.Width = img.Width;
                m.Height = img.Height;
            }
            return m;
        }

        private void ClearEditState()
        {
            if (_editedBitmap != null)
            {
                _editedBitmap.Dispose();
                _editedBitmap = null;
            }
            for (int i = 0; i < _undoStack.Count; i++)
            {
                _undoStack[i].Dispose();
            }
            _undoStack.Clear();
        }

        private bool ConfirmDiscardEdits()
        {
            if (_editedBitmap == null) return true;
            DialogResult res = MessageBox.Show(
                this,
                "편집한 내용이 저장되지 않았습니다.\n저장하지 않고 이동하시겠습니까?",
                "열린뷰어",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            return res == DialogResult.Yes;
        }

        // ============================================================
        // 저장 (다른 이름으로 저장 권장 / 원본 덮어쓰기 확인)
        // ============================================================

        private void SaveAsImage()
        {
            Image active = GetActiveImage();
            if (active == null) return;
            if (_canvas.IsCropMode) CommitCrop();
            active = GetActiveImage();
            if (active == null) return;

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "다른 이름으로 저장";
                dlg.Filter = "JPEG 이미지 (*.jpg)|*.jpg|PNG 이미지 (*.png)|*.png|BMP 이미지 (*.bmp)|*.bmp";
                if (_currentIndex >= 0 && _currentIndex < _files.Count)
                {
                    string curPath = _files[_currentIndex];
                    dlg.InitialDirectory = Path.GetDirectoryName(curPath);
                    string stem = Path.GetFileNameWithoutExtension(curPath);
                    string ext = (Path.GetExtension(curPath) ?? ".jpg").ToLowerInvariant();
                    dlg.FileName = stem + "_편집";
                    if (ext == ".png") dlg.FilterIndex = 2;
                    else if (ext == ".bmp") dlg.FilterIndex = 3;
                    else dlg.FilterIndex = 1;
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        ImageEngine.SaveImage(active, dlg.FileName, _settings.BatchJpegQuality, true);
                        _lblStatusLeft.Text = "저장 완료: " + Path.GetFileName(dlg.FileName);
                        ClearEditState();
                        if (_currentIndex >= 0 && _currentIndex < _files.Count)
                        {
                            string curDir = Path.GetDirectoryName(_files[_currentIndex]);
                            if (string.Equals(curDir, Path.GetDirectoryName(dlg.FileName), StringComparison.OrdinalIgnoreCase))
                            {
                                OpenPath(dlg.FileName);
                                return;
                            }
                        }
                        UpdateActionStates();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "저장할 수 없습니다.\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void SaveOverwriteOriginal()
        {
            Image active = GetActiveImage();
            if (active == null || _currentIndex < 0 || _currentIndex >= _files.Count) return;
            if (_canvas.IsCropMode) CommitCrop();
            active = GetActiveImage();
            if (active == null) return;

            string targetPath = _files[_currentIndex];
            string ext = (Path.GetExtension(targetPath) ?? string.Empty).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".bmp")
            {
                MessageBox.Show(
                    this,
                    "현재 형식(" + ext.ToUpperInvariant() + ")은 원본 덮어쓰기를 지원하지 않습니다.\n다른 이름으로 저장(Ctrl+Shift+S)을 사용하십시오.",
                    "열린뷰어",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                SaveAsImage();
                return;
            }

            DialogResult ans = MessageBox.Show(
                this,
                "원본 파일을 덮어쓰시겠습니까?\n원본이 변경되며 되돌릴 수 없습니다.\n\n대상: " + Path.GetFileName(targetPath),
                "원본 덮어쓰기 확인",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (ans != DialogResult.Yes) return;

            try
            {
                ImageEngine.SaveImage(active, targetPath, _settings.BatchJpegQuality, true);
                _canvas.SetImage(null, null, null, false, false);
                _cache.Invalidate(targetPath);
                ClearEditState();
                ShowIndex(_currentIndex);
                _lblStatusLeft.Text = "원본 덮어쓰기 완료: " + Path.GetFileName(targetPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "원본 파일에 저장할 수 없습니다.\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ============================================================
        // 빠른 관리 (휴지통 삭제 / 복사 / 오버레이 / 썸네일 / 전체화면)
        // ============================================================

        private void DeleteCurrentToRecycleBin()
        {
            if (_currentIndex < 0 || _currentIndex >= _files.Count) return;
            string path = _files[_currentIndex];
            DialogResult res = MessageBox.Show(
                this,
                "선택한 사진을 휴지통으로 이동하시겠습니까?\n\n" + Path.GetFileName(path),
                "휴지통으로 이동",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button1);
            if (res != DialogResult.Yes) return;

            CancelCropMode();
            ClearEditState();
            _canvas.SetImage(null, null, null, false, true);
            _currentLoaded = null;
            _cache.Invalidate(path);

            if (!NativeMethods.SendToRecycleBin(Handle, path))
            {
                MessageBox.Show(
                    this,
                    "파일을 휴지통으로 이동할 수 없습니다.\n다른 프로그램에서 사용 중인지 확인 후 다시 시도하십시오.",
                    "삭제 오류",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                ShowIndex(_currentIndex);
                return;
            }

            _files.RemoveAt(_currentIndex);
            if (_files.Count == 0)
            {
                _currentIndex = -1;
                _canvas.CanNavigate = false;
                _filmstrip.SetFiles(_files, -1);
                Text = "열린뷰어 v1.0";
                UpdateStartCardVisibility();
                UpdateActionStates();
                UpdateStatusBar();
            }
            else
            {
                if (_currentIndex >= _files.Count) _currentIndex = _files.Count - 1;
                _filmstrip.SetFiles(_files, _currentIndex);
                ShowIndex(_currentIndex);
            }
        }

        private void CopyCurrentToClipboard()
        {
            Image active = GetActiveImage();
            if (active == null) return;
            try
            {
                using (Bitmap copy = ImageEngine.DetachBitmap(active))
                {
                    Clipboard.SetImage(copy);
                }
                _lblStatusLeft.Text = "클립보드에 복사했습니다.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "클립보드에 복사할 수 없습니다.\n" + ex.Message, "열린뷰어", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void ToggleInfoOverlay()
        {
            _settings.ShowInfoOverlay = !_settings.ShowInfoOverlay;
            _canvas.ShowInfoOverlay = _settings.ShowInfoOverlay;
            _settings.Save(_iniPath);
            ApplyTheme();
        }

        public void ToggleFilmstrip()
        {
            _settings.ShowFilmstrip = !_settings.ShowFilmstrip;
            if (!_isFullscreen && _files.Count > 0)
            {
                _filmstrip.Visible = _settings.ShowFilmstrip;
            }
            _settings.Save(_iniPath);
            ApplyTheme();
        }

        public void ToggleFullscreen()
        {
            if (!_isFullscreen)
            {
                _savedBorderStyle = FormBorderStyle;
                _savedWindowState = WindowState;
                _savedBounds = Bounds;

                SuspendLayout();
                _brandBar.Visible = false;
                _headerBar.Visible = false;
                _cropBar.Visible = false;
                _filmstrip.Visible = false;
                _statusBar.Visible = false;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                Bounds = Screen.FromControl(this).Bounds;
                _isFullscreen = true;
                _canvas.IsFullscreen = true;
                ResumeLayout(true);
            }
            else
            {
                SuspendLayout();
                _isFullscreen = false;
                _canvas.IsFullscreen = false;
                FormBorderStyle = _savedBorderStyle;
                Bounds = _savedBounds;
                WindowState = _savedWindowState;
                _brandBar.Visible = true;
                _headerBar.Visible = true;
                _cropBar.Visible = _canvas.IsCropMode;
                _filmstrip.Visible = _settings.ShowFilmstrip && _files.Count > 0;
                _statusBar.Visible = true;
                ResumeLayout(true);
            }
        }

        private void OpenBatchForm(IList<string> explicitFiles)
        {
            IList<string> initial = explicitFiles;
            if (initial == null && _files.Count > 0)
            {
                initial = _files;
            }
            using (BatchForm dlg = new BatchForm(_settings, _iniPath, initial))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OpenSettingsDialog()
        {
            using (SettingsDialog dlg = new SettingsDialog(_settings, _iniPath))
            {
                dlg.ThemePreviewChanged += delegate { ApplyTheme(); UpdateStatusBar(); };
                dlg.ShowDialog(this);
            }
            ApplyTheme();
            UpdateStatusBar();
        }

        // ============================================================
        // 단축키 / 마우스 휠 / 드래그 앤 드롭
        // ============================================================

        private void OnCanvasWheel(object sender, MouseEventArgs e)
        {
            if (GetActiveImage() == null) return;
            bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
            if (ctrl || _settings.WheelBehavior == WheelMode.Zoom || _canvas.IsCropMode)
            {
                double factor = e.Delta > 0 ? 1.18 : (1.0 / 1.18);
                _canvas.ZoomBy(factor, e.Location);
            }
            else
            {
                Navigate(e.Delta > 0 ? -1 : 1);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) == Keys.Control;
            bool shift = (keyData & Keys.Shift) == Keys.Shift;

            if (ctrl && key == Keys.O) { OpenFileDialogAndLoad(); return true; }
            if (ctrl && shift && key == Keys.S) { SaveAsImage(); return true; }
            if (ctrl && !shift && key == Keys.S) { SaveOverwriteOriginal(); return true; }
            if (ctrl && key == Keys.Z) { UndoEdit(); return true; }
            if (ctrl && key == Keys.C) { CopyCurrentToClipboard(); return true; }
            if (ctrl && key == Keys.B) { OpenBatchForm(null); return true; }

            if (!ctrl)
            {
                switch (key)
                {
                    case Keys.Left:
                    case Keys.PageUp:
                    case Keys.Back:
                        Navigate(-1);
                        return true;
                    case Keys.Right:
                    case Keys.PageDown:
                    case Keys.Space:
                        Navigate(1);
                        return true;
                    case Keys.Oemplus:
                    case Keys.Add:
                        _canvas.ZoomBy(1.2, null);
                        return true;
                    case Keys.OemMinus:
                    case Keys.Subtract:
                        _canvas.ZoomBy(1.0 / 1.2, null);
                        return true;
                    case Keys.D1:
                    case Keys.NumPad1:
                        _canvas.SetActualSize();
                        return true;
                    case Keys.D0:
                    case Keys.NumPad0:
                        _canvas.SetFitMode();
                        return true;
                    case Keys.Enter:
                        if (_canvas.IsCropMode) { CommitCrop(); return true; }
                        if (GetActiveImage() != null) { ToggleFullscreen(); return true; }
                        break;
                    case Keys.Escape:
                        if (_canvas.IsCropMode) { CancelCropMode(); return true; }
                        if (_isFullscreen) { ToggleFullscreen(); return true; }
                        if (_settings.EscClosesWindow) { Close(); return true; }
                        return true;
                    case Keys.Tab:
                        if (GetActiveImage() != null) { ToggleInfoOverlay(); return true; }
                        break;
                    case Keys.F:
                        if (_files.Count > 0) { ToggleFilmstrip(); return true; }
                        break;
                    case Keys.Delete:
                        if (_files.Count > 0) { DeleteCurrentToRecycleBin(); return true; }
                        break;
                    case Keys.R:
                        if (GetActiveImage() != null) { ApplyRotateFlip(RotateFlipType.Rotate90FlipNone); return true; }
                        break;
                    case Keys.L:
                        if (GetActiveImage() != null) { ApplyRotateFlip(RotateFlipType.Rotate270FlipNone); return true; }
                        break;
                    case Keys.H:
                        if (GetActiveImage() != null) { ApplyRotateFlip(RotateFlipType.RotateNoneFlipX); return true; }
                        break;
                    case Keys.C:
                        if (GetActiveImage() != null) { ToggleCropMode(); return true; }
                        break;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnDragEnterFiles(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void OnDragDropFiles(object sender, DragEventArgs e)
        {
            string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped == null || dropped.Length == 0) return;

            if (dropped.Length == 1)
            {
                OpenPath(dropped[0]);
                return;
            }

            List<string> images = new List<string>();
            for (int i = 0; i < dropped.Length; i++)
            {
                if (File.Exists(dropped[i]) && ImageEngine.IsSupportedExtension(dropped[i]))
                {
                    images.Add(dropped[i]);
                }
            }
            if (images.Count == 0)
            {
                OpenPath(dropped[0]);
                return;
            }

            OpenPath(images[0]);
            DialogResult res = MessageBox.Show(
                this,
                string.Format(CultureInfo.InvariantCulture, "사진 {0}장이 추가되었습니다.\n일괄 변환·정리 창을 여시겠습니까?", images.Count),
                "열린뷰어",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res == DialogResult.Yes)
            {
                OpenBatchForm(images);
            }
        }

        // ============================================================
        // 상태 표시 및 UI 동기화
        // ============================================================

        private void UpdateActionStates()
        {
            bool hasImg = GetActiveImage() != null;
            bool hasFile = (_currentIndex >= 0 && _currentIndex < _files.Count);

            _btnCrop.Enabled = hasImg;
            _btnRotate.Enabled = hasImg;
            _btnResize.Enabled = hasImg;
            _btnUndo.Enabled = _undoStack.Count > 0;
            _btnSave.Enabled = hasImg;

            _btnZoomOut.Enabled = hasImg;
            _btnZoomLevel.Enabled = hasImg;
            _btnZoomIn.Enabled = hasImg;
            _btnZoomFit.Enabled = hasImg;
            _btnFilmstrip.Enabled = _files.Count > 0;
            _btnInfo.Enabled = hasImg;
            _btnDelete.Enabled = hasFile;
        }

        private void UpdateStatusBar()
        {
            if (_lblStatusLeft == null || _btnZoomLevel == null) return;
            Image active = GetActiveImage();
            if (_currentIndex < 0 || _currentIndex >= _files.Count)
            {
                _lblStatusLeft.Text = "열린뷰어 v1.0";
                _btnZoomLevel.Text = "100%";
                return;
            }

            string name = Path.GetFileName(_files[_currentIndex]);
            string dirty = (_editedBitmap != null) ? " [수정됨]" : string.Empty;
            if (active != null)
            {
                string sizeStr = (_currentLoaded != null && _currentLoaded.Meta != null)
                    ? ImageEngine.FormatFileSize(_currentLoaded.Meta.FileSizeBytes)
                    : string.Empty;
                _lblStatusLeft.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}{1}  ·  {2} / {3}  ·  {4} × {5} px  ·  {6}",
                    name,
                    dirty,
                    _currentIndex + 1,
                    _files.Count,
                    active.Width,
                    active.Height,
                    sizeStr);
                _btnZoomLevel.Text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", _canvas.ZoomFactor * 100.0);
            }
            else
            {
                _lblStatusLeft.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}  ·  {1} / {2}  (표시 불가)",
                    name,
                    _currentIndex + 1,
                    _files.Count);
                _btnZoomLevel.Text = "-";
            }
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!ConfirmDiscardEdits())
            {
                e.Cancel = true;
                return;
            }
            _settings.Save(_iniPath);
            _canvas.SetImage(null, null, null, false, false);
            ClearEditState();
            ClearGlyphBitmaps();
            _cache.Dispose();
        }
    }
}
