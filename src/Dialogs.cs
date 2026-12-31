using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace OpenViewer
{
    public sealed class ResizeDialog : Form
    {
        private readonly int _origW;
        private readonly int _origH;
        private readonly ThemePalette _palette;
        private bool _updating;

        private RadioButton _rbPixels;
        private RadioButton _rbPercent;
        private NumericUpDown _numW;
        private NumericUpDown _numH;
        private CheckBox _chkKeepRatio;
        private Label _lblUnitW;
        private Label _lblUnitH;
        private Label _lblPreview;
        private Button _btnOk;
        private Button _btnCancel;

        public int TargetWidth { get; private set; }
        public int TargetHeight { get; private set; }

        public ResizeDialog(int origWidth, int origHeight, ThemePalette palette)
        {
            _origW = Math.Max(1, origWidth);
            _origH = Math.Max(1, origHeight);
            _palette = palette ?? ThemePalette.Dark;
            TargetWidth = _origW;
            TargetHeight = _origH;

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Malgun Gothic", 9f);
            Text = "크기 조절";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(370, 265);

            BuildUi();
            ApplyTheme();
            UpdatePreview();
        }

        private void BuildUi()
        {
            Panel brand = ThemePalette.CreateBrandBar();

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(16, 14, 16, 14);
            root.ColumnCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44f));
            root.RowCount = 6;
            for (int i = 0; i < 6; i++)
            {
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            // 단위 선택
            Label lblMode = new Label();
            lblMode.Text = "기준 단위";
            lblMode.AutoSize = true;
            lblMode.Anchor = AnchorStyles.Left;
            lblMode.Margin = new Padding(0, 6, 4, 8);

            FlowLayoutPanel modePanel = new FlowLayoutPanel();
            modePanel.AutoSize = true;
            modePanel.WrapContents = false;
            modePanel.Margin = new Padding(0, 2, 0, 8);

            _rbPixels = new RadioButton();
            _rbPixels.Text = "픽셀 (px)";
            _rbPixels.AutoSize = true;
            _rbPixels.Checked = true;
            _rbPixels.Margin = new Padding(0, 2, 16, 2);
            _rbPixels.CheckedChanged += OnUnitChanged;

            _rbPercent = new RadioButton();
            _rbPercent.Text = "비율 (%)";
            _rbPercent.AutoSize = true;
            _rbPercent.Margin = new Padding(0, 2, 4, 2);

            modePanel.Controls.Add(_rbPixels);
            modePanel.Controls.Add(_rbPercent);
            root.Controls.Add(lblMode, 0, 0);
            root.Controls.Add(modePanel, 1, 0);
            root.SetColumnSpan(modePanel, 2);

            // 가로
            Label lblW = new Label();
            lblW.Text = "가로";
            lblW.AutoSize = true;
            lblW.Anchor = AnchorStyles.Left;
            lblW.Margin = new Padding(0, 6, 4, 8);

            _numW = new NumericUpDown();
            _numW.Minimum = 1;
            _numW.Maximum = 20000;
            _numW.Value = _origW;
            _numW.Dock = DockStyle.Fill;
            _numW.Margin = new Padding(0, 3, 6, 8);
            _numW.ValueChanged += OnWidthChanged;

            _lblUnitW = new Label();
            _lblUnitW.Text = "px";
            _lblUnitW.AutoSize = true;
            _lblUnitW.Anchor = AnchorStyles.Left;
            _lblUnitW.Margin = new Padding(2, 6, 0, 8);

            root.Controls.Add(lblW, 0, 1);
            root.Controls.Add(_numW, 1, 1);
            root.Controls.Add(_lblUnitW, 2, 1);

            // 세로
            Label lblH = new Label();
            lblH.Text = "세로";
            lblH.AutoSize = true;
            lblH.Anchor = AnchorStyles.Left;
            lblH.Margin = new Padding(0, 6, 4, 8);

            _numH = new NumericUpDown();
            _numH.Minimum = 1;
            _numH.Maximum = 20000;
            _numH.Value = _origH;
            _numH.Dock = DockStyle.Fill;
            _numH.Margin = new Padding(0, 3, 6, 8);
            _numH.ValueChanged += OnHeightChanged;

            _lblUnitH = new Label();
            _lblUnitH.Text = "px";
            _lblUnitH.AutoSize = true;
            _lblUnitH.Anchor = AnchorStyles.Left;
            _lblUnitH.Margin = new Padding(2, 6, 0, 8);

            root.Controls.Add(lblH, 0, 2);
            root.Controls.Add(_numH, 1, 2);
            root.Controls.Add(_lblUnitH, 2, 2);

            // 비율 유지
            _chkKeepRatio = new CheckBox();
            _chkKeepRatio.Text = "가로·세로 비율 유지";
            _chkKeepRatio.AutoSize = true;
            _chkKeepRatio.Checked = true;
            _chkKeepRatio.Margin = new Padding(0, 4, 0, 10);
            root.Controls.Add(_chkKeepRatio, 1, 3);
            root.SetColumnSpan(_chkKeepRatio, 2);

            // 결과 미리보기
            _lblPreview = new Label();
            _lblPreview.AutoSize = true;
            _lblPreview.Margin = new Padding(0, 4, 0, 14);
            root.Controls.Add(_lblPreview, 0, 4);
            root.SetColumnSpan(_lblPreview, 3);

            // 버튼 영역
            FlowLayoutPanel btnRow = new FlowLayoutPanel();
            btnRow.FlowDirection = FlowDirection.RightToLeft;
            btnRow.Dock = DockStyle.Fill;
            btnRow.AutoSize = true;
            btnRow.WrapContents = false;
            btnRow.Margin = new Padding(0, 6, 0, 0);

            _btnCancel = new Button();
            _btnCancel.Text = "취소";
            _btnCancel.DialogResult = DialogResult.Cancel;
            _btnCancel.Size = new Size(84, 30);
            _btnCancel.Margin = new Padding(6, 0, 0, 0);

            _btnOk = new Button();
            _btnOk.Text = "적용";
            _btnOk.Size = new Size(84, 30);
            _btnOk.Click += delegate
            {
                ComputeTargetPixels();
                DialogResult = DialogResult.OK;
                Close();
            };

            btnRow.Controls.Add(_btnCancel);
            btnRow.Controls.Add(_btnOk);
            root.Controls.Add(btnRow, 0, 5);
            root.SetColumnSpan(btnRow, 3);

            Controls.Add(root);
            Controls.Add(brand);
            AcceptButton = _btnOk;
            CancelButton = _btnCancel;
        }

        private void ApplyTheme()
        {
            BackColor = _palette.WindowBack;
            ForeColor = _palette.TextPrimary;
            _numW.BackColor = _palette.InputBack;
            _numW.ForeColor = _palette.TextPrimary;
            _numH.BackColor = _palette.InputBack;
            _numH.ForeColor = _palette.TextPrimary;
            _lblPreview.ForeColor = _palette.Accent;
            ThemePalette.StyleButton(_btnOk, _palette, true);
            ThemePalette.StyleButton(_btnCancel, _palette, false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyDarkTitleBar(Handle, _palette.IsDark);
        }

        private void OnUnitChanged(object sender, EventArgs e)
        {
            _updating = true;
            try
            {
                if (_rbPixels.Checked)
                {
                    _lblUnitW.Text = "px";
                    _lblUnitH.Text = "px";
                    _numW.Minimum = 1;
                    _numW.Maximum = 20000;
                    _numH.Minimum = 1;
                    _numH.Maximum = 20000;
                    _numW.Value = Math.Max(1, Math.Min(20000, TargetWidth));
                    _numH.Value = Math.Max(1, Math.Min(20000, TargetHeight));
                }
                else
                {
                    _lblUnitW.Text = "%";
                    _lblUnitH.Text = "%";
                    _numW.Minimum = 1;
                    _numW.Maximum = 500;
                    _numH.Minimum = 1;
                    _numH.Maximum = 500;
                    int pw = Math.Max(1, Math.Min(500, (int)Math.Round(TargetWidth * 100.0 / _origW)));
                    int ph = Math.Max(1, Math.Min(500, (int)Math.Round(TargetHeight * 100.0 / _origH)));
                    _numW.Value = pw;
                    _numH.Value = ph;
                }
            }
            finally
            {
                _updating = false;
            }
            UpdatePreview();
        }

        private void OnWidthChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _updating = true;
            try
            {
                if (_chkKeepRatio.Checked)
                {
                    if (_rbPixels.Checked)
                    {
                        decimal h = Math.Max(1, Math.Min(_numH.Maximum, Math.Round(_numW.Value * _origH / _origW)));
                        _numH.Value = h;
                    }
                    else
                    {
                        _numH.Value = _numW.Value;
                    }
                }
            }
            finally
            {
                _updating = false;
            }
            UpdatePreview();
        }

        private void OnHeightChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _updating = true;
            try
            {
                if (_chkKeepRatio.Checked)
                {
                    if (_rbPixels.Checked)
                    {
                        decimal w = Math.Max(1, Math.Min(_numW.Maximum, Math.Round(_numH.Value * _origW / _origH)));
                        _numW.Value = w;
                    }
                    else
                    {
                        _numW.Value = _numH.Value;
                    }
                }
            }
            finally
            {
                _updating = false;
            }
            UpdatePreview();
        }

        private void ComputeTargetPixels()
        {
            if (_rbPixels.Checked)
            {
                TargetWidth = (int)_numW.Value;
                TargetHeight = (int)_numH.Value;
            }
            else
            {
                TargetWidth = Math.Max(1, (int)Math.Round(_origW * ((double)_numW.Value / 100.0)));
                TargetHeight = Math.Max(1, (int)Math.Round(_origH * ((double)_numH.Value / 100.0)));
            }
        }

        private void UpdatePreview()
        {
            ComputeTargetPixels();
            _lblPreview.Text = string.Format(
                CultureInfo.InvariantCulture,
                "원본 {0} × {1} px  →  변경 후 {2} × {3} px",
                _origW, _origH, TargetWidth, TargetHeight);
        }
    }

    public sealed class SettingsDialog : Form
    {
        private readonly AppSettings _settings;
        private readonly string _iniPath;

        private RadioButton _rbDark;
        private RadioButton _rbLight;
        private RadioButton _rbSystem;
        private RadioButton _rbWheelZoom;
        private RadioButton _rbWheelNav;
        private CheckBox _chkEscClose;
        private Label _lblAssocStatus;
        private Label _lblAssocGuide;
        private Button _btnRegister;
        private Button _btnOpenDefaultApps;
        private Button _btnUnregister;
        private LinkLabel _lnkVersionCheck;
        private Button _btnClose;

        private const string UpdateCheckUrl = "https://openpersonlab.com/tool?id=openviewer";

        private GroupBox _grpTheme;
        private GroupBox _grpControl;
        private GroupBox _grpAssoc;

        public event EventHandler ThemePreviewChanged;

        public SettingsDialog(AppSettings settings, string iniPath)
        {
            _settings = settings;
            _iniPath = iniPath;

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Malgun Gothic", 9f);
            Text = "설정";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(540, 465);

            BuildUi();
            LoadFromSettings();
            ApplyTheme();
            RefreshAssocStatus();
        }

        private void BuildUi()
        {
            Panel brand = ThemePalette.CreateBrandBar();

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(16, 14, 16, 14);
            root.ColumnCount = 1;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // 1. 화면 테마
            _grpTheme = new GroupBox();
            _grpTheme.Text = "화면 테마 (즉시 적용)";
            _grpTheme.Dock = DockStyle.Fill;
            _grpTheme.AutoSize = true;
            _grpTheme.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpTheme.Padding = new Padding(12, 6, 12, 8);
            _grpTheme.Margin = new Padding(0, 0, 0, 8);

            FlowLayoutPanel themeFlow = new FlowLayoutPanel();
            themeFlow.Dock = DockStyle.Fill;
            themeFlow.AutoSize = true;
            themeFlow.WrapContents = true;

            _rbLight = new RadioButton();
            _rbLight.Text = "라이트 (기본)";
            _rbLight.AutoSize = true;
            _rbLight.Margin = new Padding(0, 4, 18, 4);
            _rbLight.CheckedChanged += OnThemeOptionChanged;

            _rbDark = new RadioButton();
            _rbDark.Text = "다크";
            _rbDark.AutoSize = true;
            _rbDark.Margin = new Padding(0, 4, 18, 4);
            _rbDark.CheckedChanged += OnThemeOptionChanged;

            _rbSystem = new RadioButton();
            _rbSystem.Text = "Windows 시스템";
            _rbSystem.AutoSize = true;
            _rbSystem.Margin = new Padding(0, 4, 6, 4);
            _rbSystem.CheckedChanged += OnThemeOptionChanged;

            themeFlow.Controls.Add(_rbLight);
            themeFlow.Controls.Add(_rbDark);
            themeFlow.Controls.Add(_rbSystem);
            _grpTheme.Controls.Add(themeFlow);

            // 2. 조작 설정
            _grpControl = new GroupBox();
            _grpControl.Text = "마우스 휠 · 단축키";
            _grpControl.Dock = DockStyle.Fill;
            _grpControl.AutoSize = true;
            _grpControl.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _grpControl.Padding = new Padding(12, 6, 12, 8);
            _grpControl.Margin = new Padding(0, 0, 0, 8);

            FlowLayoutPanel ctrlFlow = new FlowLayoutPanel();
            ctrlFlow.Dock = DockStyle.Fill;
            ctrlFlow.FlowDirection = FlowDirection.TopDown;
            ctrlFlow.AutoSize = true;
            ctrlFlow.WrapContents = false;

            _rbWheelZoom = new RadioButton();
            _rbWheelZoom.Text = "마우스 휠: 확대/축소 (Ctrl+휠은 항상 확대/축소)";
            _rbWheelZoom.AutoSize = true;
            _rbWheelZoom.Margin = new Padding(0, 3, 0, 4);
            _rbWheelZoom.CheckedChanged += OnControlOptionChanged;

            _rbWheelNav = new RadioButton();
            _rbWheelNav.Text = "마우스 휠: 이전·다음 사진 넘기기";
            _rbWheelNav.AutoSize = true;
            _rbWheelNav.Margin = new Padding(0, 2, 0, 8);
            _rbWheelNav.CheckedChanged += OnControlOptionChanged;

            _chkEscClose = new CheckBox();
            _chkEscClose.Text = "일반 화면에서 Esc 키를 누르면 프로그램 종료";
            _chkEscClose.AutoSize = true;
            _chkEscClose.Margin = new Padding(0, 2, 0, 2);
            _chkEscClose.CheckedChanged += OnControlOptionChanged;

            ctrlFlow.Controls.Add(_rbWheelZoom);
            ctrlFlow.Controls.Add(_rbWheelNav);
            ctrlFlow.Controls.Add(_chkEscClose);
            _grpControl.Controls.Add(ctrlFlow);

            // 3. 기본 뷰어 연결
            _grpAssoc = new GroupBox();
            _grpAssoc.Text = "기본 뷰어 연결";
            _grpAssoc.Dock = DockStyle.Fill;
            _grpAssoc.Padding = new Padding(12, 10, 12, 10);
            _grpAssoc.Margin = new Padding(0, 0, 0, 10);

            TableLayoutPanel assocGrid = new TableLayoutPanel();
            assocGrid.Dock = DockStyle.Fill;
            assocGrid.ColumnCount = 1;
            assocGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            assocGrid.RowCount = 3;
            assocGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            assocGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            assocGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _lblAssocStatus = new Label();
            _lblAssocStatus.AutoSize = true;
            _lblAssocStatus.Margin = new Padding(0, 0, 0, 10);

            FlowLayoutPanel assocBtns = new FlowLayoutPanel();
            assocBtns.AutoSize = true;
            assocBtns.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            assocBtns.WrapContents = true;
            assocBtns.Margin = new Padding(0, 0, 0, 10);

            _btnRegister = new Button();
            _btnRegister.Text = "기본 앱 목록에 등록";
            _btnRegister.AutoSize = true;
            _btnRegister.MinimumSize = new Size(0, 32);
            _btnRegister.Padding = new Padding(10, 2, 10, 2);
            _btnRegister.Margin = new Padding(0, 0, 6, 4);
            _btnRegister.Click += OnRegisterAssoc;

            _btnOpenDefaultApps = new Button();
            _btnOpenDefaultApps.Text = "Windows 기본 앱 설정 열기";
            _btnOpenDefaultApps.AutoSize = true;
            _btnOpenDefaultApps.MinimumSize = new Size(0, 32);
            _btnOpenDefaultApps.Padding = new Padding(10, 2, 10, 2);
            _btnOpenDefaultApps.Margin = new Padding(0, 0, 6, 4);
            _btnOpenDefaultApps.Click += delegate { FileAssocHelper.OpenWindowsDefaultAppsSettings(); };

            _btnUnregister = new Button();
            _btnUnregister.Text = "등록 해제";
            _btnUnregister.AutoSize = true;
            _btnUnregister.MinimumSize = new Size(0, 32);
            _btnUnregister.Padding = new Padding(10, 2, 10, 2);
            _btnUnregister.Margin = new Padding(0, 0, 0, 4);
            _btnUnregister.Click += OnUnregisterAssoc;

            assocBtns.Controls.Add(_btnRegister);
            assocBtns.Controls.Add(_btnOpenDefaultApps);
            assocBtns.Controls.Add(_btnUnregister);

            _lblAssocGuide = new Label();
            _lblAssocGuide.Text =
                "등록 후 [Windows 기본 앱 설정 열기]에서 '열린뷰어'를 선택해\n" +
                "JPG·PNG 등 사진 파일의 기본 앱으로 지정하십시오.";
            _lblAssocGuide.Dock = DockStyle.Fill;
            _lblAssocGuide.AutoSize = false;

            assocGrid.Controls.Add(_lblAssocStatus, 0, 0);
            assocGrid.Controls.Add(assocBtns, 0, 1);
            assocGrid.Controls.Add(_lblAssocGuide, 0, 2);
            _grpAssoc.Controls.Add(assocGrid);

            // 4. 하단 버전 확인 링크 + 닫기
            TableLayoutPanel bottomRow = new TableLayoutPanel();
            bottomRow.Dock = DockStyle.Fill;
            bottomRow.AutoSize = true;
            bottomRow.ColumnCount = 2;
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottomRow.Margin = new Padding(0, 6, 0, 0);

            _lnkVersionCheck = new LinkLabel();
            _lnkVersionCheck.Text = "열린뷰어 v1.0 · 최신 버전 확인 (openpersonlab.com)";
            _lnkVersionCheck.AutoSize = true;
            _lnkVersionCheck.Anchor = AnchorStyles.Left;
            _lnkVersionCheck.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkVersionCheck.Margin = new Padding(0, 8, 8, 0);
            _lnkVersionCheck.LinkClicked += OnOpenUpdateLink;

            _btnClose = new Button();
            _btnClose.Text = "닫기";
            _btnClose.Size = new Size(88, 32);
            _btnClose.DialogResult = DialogResult.OK;

            bottomRow.Controls.Add(_lnkVersionCheck, 0, 0);
            bottomRow.Controls.Add(_btnClose, 1, 0);

            root.Controls.Add(_grpTheme, 0, 0);
            root.Controls.Add(_grpControl, 0, 1);
            root.Controls.Add(_grpAssoc, 0, 2);
            root.Controls.Add(bottomRow, 0, 3);

            Controls.Add(root);
            Controls.Add(brand);
            AcceptButton = _btnClose;
            CancelButton = _btnClose;
        }

        private void LoadFromSettings()
        {
            _rbDark.Checked = (_settings.Theme == ThemeMode.Dark);
            _rbLight.Checked = (_settings.Theme == ThemeMode.Light);
            _rbSystem.Checked = (_settings.Theme == ThemeMode.System);
            _rbWheelZoom.Checked = (_settings.WheelBehavior == WheelMode.Zoom);
            _rbWheelNav.Checked = (_settings.WheelBehavior == WheelMode.Navigate);
            _chkEscClose.Checked = _settings.EscClosesWindow;
        }

        private void OnThemeOptionChanged(object sender, EventArgs e)
        {
            RadioButton rb = sender as RadioButton;
            if (rb == null || !rb.Checked) return;

            if (_rbDark.Checked) _settings.Theme = ThemeMode.Dark;
            else if (_rbLight.Checked) _settings.Theme = ThemeMode.Light;
            else _settings.Theme = ThemeMode.System;

            _settings.Save(_iniPath);
            ApplyTheme();
            if (ThemePreviewChanged != null)
            {
                ThemePreviewChanged(this, EventArgs.Empty);
            }
        }

        private void OnControlOptionChanged(object sender, EventArgs e)
        {
            _settings.WheelBehavior = _rbWheelNav.Checked ? WheelMode.Navigate : WheelMode.Zoom;
            _settings.EscClosesWindow = _chkEscClose.Checked;
            _settings.Save(_iniPath);
        }

        private void OnRegisterAssoc(object sender, EventArgs e)
        {
            try
            {
                FileAssocHelper.Register(Application.ExecutablePath);
                RefreshAssocStatus();
                DialogResult openRes = MessageBox.Show(
                    this,
                    "열린뷰어를 기본 앱 목록에 등록했습니다.\n지금 Windows 기본 앱 설정을 열어 기본 뷰어로 지정하시겠습니까?",
                    "등록 완료",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (openRes == DialogResult.Yes)
                {
                    FileAssocHelper.OpenWindowsDefaultAppsSettings();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "등록 중 오류가 발생했습니다.\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnUnregisterAssoc(object sender, EventArgs e)
        {
            try
            {
                FileAssocHelper.Unregister(Application.ExecutablePath);
                RefreshAssocStatus();
                MessageBox.Show(this, "열린뷰어 기본 앱 등록을 해제했습니다.", "해제 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "등록 해제 중 오류가 발생했습니다.\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RefreshAssocStatus()
        {
            bool reg = FileAssocHelper.IsRegistered();
            _lblAssocStatus.Text = reg
                ? "연결 상태: 등록됨 — 사진 파일의 기본 앱으로 지정할 수 있습니다."
                : "연결 상태: 미등록 — 등록 후 Windows 기본 앱에서 선택할 수 있습니다.";
            _btnUnregister.Enabled = reg;
        }

        private void OnOpenUpdateLink(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(UpdateCheckUrl);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "브라우저를 열 수 없습니다.\n" + ex.Message, "열린뷰어", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyTheme()
        {
            ThemePalette p = ThemePalette.ForSettings(_settings);
            BackColor = p.WindowBack;
            ForeColor = p.TextPrimary;
            _grpTheme.ForeColor = p.TextPrimary;
            _grpControl.ForeColor = p.TextPrimary;
            _grpAssoc.ForeColor = p.TextPrimary;
            _lblAssocStatus.ForeColor = p.Accent;
            _lblAssocGuide.ForeColor = p.TextMuted;
            _lnkVersionCheck.LinkColor = p.Accent;
            _lnkVersionCheck.VisitedLinkColor = p.Accent;
            _lnkVersionCheck.ActiveLinkColor = ThemePalette.BrandSky;

            ThemePalette.StyleButton(_btnRegister, p, true);
            ThemePalette.StyleButton(_btnOpenDefaultApps, p, false);
            ThemePalette.StyleButton(_btnUnregister, p, false);
            ThemePalette.StyleButton(_btnClose, p, false);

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
    }
}
