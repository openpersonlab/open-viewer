using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace OpenViewer
{
    public enum CropAspectPreset
    {
        Free = 0,
        Ratio1x1 = 1,
        Ratio4x3 = 2,
        Ratio16x9 = 3
    }

    public sealed class CanvasControl : Control
    {
        private enum CropDragMode
        {
            None,
            Move,
            NewRect,
            HandleNW,
            HandleN,
            HandleNE,
            HandleE,
            HandleSE,
            HandleS,
            HandleSW,
            HandleW
        }

        private Image _image;
        private ImageMeta _meta;
        private string _errorMessage;
        private bool _isAnimated;
        private bool _isAnimating;
        private bool _showInfoOverlay;
        private bool _isFullscreen;

        private bool _fitToWindow = true;
        private double _zoom = 1.0;
        private float _panX;
        private float _panY;

        private bool _isPanning;
        private Point _panLastMouse;

        // 좌·우 가장자리 호버 이전/다음 화살표
        private bool _canNavigate;
        private int _hoverEdge;   // -1: 왼쪽, 1: 오른쪽, 0: 없음
        private int _hoverButton; // -1: 왼쪽 버튼 위, 1: 오른쪽 버튼 위, 0: 없음

        // 자르기 상태 (이미지 픽셀 좌표 기준)
        private bool _cropMode;
        private RectangleF _cropRect;
        private CropAspectPreset _cropAspect = CropAspectPreset.Free;
        private CropDragMode _cropDrag = CropDragMode.None;
        private PointF _cropDragStartImg;
        private RectangleF _cropDragStartRect;

        private ThemePalette _palette = ThemePalette.Light;

        public event EventHandler ZoomChanged;
        public event EventHandler CanvasDoubleClicked;
        public event MouseEventHandler CanvasWheel;
        public event EventHandler CropSelectionChanged;
        public event Action<int> NavigateRequested;

        public CanvasControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            BackColor = _palette.CanvasBack;
            TabStop = true;
        }

        public bool IsFitToWindow { get { return _fitToWindow; } }
        public double ZoomFactor { get { return _zoom; } }
        public bool IsCropMode { get { return _cropMode; } }
        public CropAspectPreset CropAspect { get { return _cropAspect; } }

        public bool ShowInfoOverlay
        {
            get { return _showInfoOverlay; }
            set
            {
                if (_showInfoOverlay != value)
                {
                    _showInfoOverlay = value;
                    Invalidate();
                }
            }
        }

        public bool IsFullscreen
        {
            get { return _isFullscreen; }
            set
            {
                if (_isFullscreen != value)
                {
                    _isFullscreen = value;
                    if (_fitToWindow) RecalcFitZoom();
                    Invalidate();
                }
            }
        }

        public bool CanNavigate
        {
            get { return _canNavigate; }
            set
            {
                if (_canNavigate != value)
                {
                    _canNavigate = value;
                    if (!value)
                    {
                        _hoverEdge = 0;
                        _hoverButton = 0;
                    }
                    Invalidate();
                }
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Light;
            BackColor = (_image == null && string.IsNullOrEmpty(_errorMessage)) ? _palette.WindowBack : _palette.CanvasBack;
            Invalidate();
        }

        public void SetImage(Image image, ImageMeta meta, string errorMessage, bool isAnimated, bool resetView)
        {
            StopAnimation();
            _image = image;
            _meta = meta;
            _errorMessage = errorMessage;
            _isAnimated = isAnimated && image != null && ImageAnimator.CanAnimate(image);
            _cropMode = false;
            _cropDrag = CropDragMode.None;

            if (_isAnimated)
            {
                try
                {
                    ImageAnimator.Animate(_image, OnFrameChanged);
                    _isAnimating = true;
                }
                catch
                {
                    _isAnimated = false;
                    _isAnimating = false;
                }
            }

            if (resetView)
            {
                _fitToWindow = true;
                _panX = 0;
                _panY = 0;
                RecalcFitZoom();
            }
            else if (_fitToWindow)
            {
                RecalcFitZoom();
            }

            RaiseZoomChanged();
            Invalidate();
        }

        public void SetFitMode()
        {
            _fitToWindow = true;
            _panX = 0;
            _panY = 0;
            RecalcFitZoom();
            RaiseZoomChanged();
            Invalidate();
        }

        public void SetActualSize()
        {
            if (_image == null) return;
            _fitToWindow = false;
            _zoom = 1.0;
            _panX = 0;
            _panY = 0;
            RaiseZoomChanged();
            Invalidate();
        }

        public void ZoomBy(double factor, Point? anchorClient)
        {
            if (_image == null) return;
            double oldZoom = _zoom;
            double newZoom = Math.Max(0.05, Math.Min(16.0, oldZoom * factor));
            if (Math.Abs(newZoom - oldZoom) < 0.0001) return;

            _fitToWindow = false;

            if (anchorClient.HasValue)
            {
                Point p = anchorClient.Value;
                float cx = ClientSize.Width * 0.5f;
                float cy = ClientSize.Height * 0.5f;
                double imgX = (p.X - (cx + _panX)) / oldZoom;
                double imgY = (p.Y - (cy + _panY)) / oldZoom;
                _zoom = newZoom;
                _panX = (float)(p.X - cx - imgX * newZoom);
                _panY = (float)(p.Y - cy - imgY * newZoom);
            }
            else
            {
                _zoom = newZoom;
            }

            ClampPan();
            RaiseZoomChanged();
            Invalidate();
        }

        // ============================================================
        // 자르기 모드 (진입 시 전체 외곽 8방향 핸들 표시 + 비율 프리셋)
        // ============================================================

        public void EnterCropMode()
        {
            if (_image == null) return;
            _cropMode = true;
            _cropAspect = CropAspectPreset.Free;
            _cropDrag = CropDragMode.None;
            _fitToWindow = true;
            _panX = 0;
            _panY = 0;
            RecalcFitZoom();
            _cropRect = new RectangleF(0, 0, _image.Width, _image.Height);
            RaiseZoomChanged();
            RaiseCropChanged();
            Invalidate();
        }

        public void ExitCropMode()
        {
            if (!_cropMode) return;
            _cropMode = false;
            _cropDrag = CropDragMode.None;
            Cursor = Cursors.Default;
            if (_fitToWindow) RecalcFitZoom();
            Invalidate();
        }

        public void SetCropAspect(CropAspectPreset preset)
        {
            _cropAspect = preset;
            if (!_cropMode || _image == null) return;

            double ratio = GetAspectValue(preset);
            if (ratio > 0)
            {
                // 현재 선택 영역 중심 기준으로 비율에 맞게 조정
                float cx = _cropRect.X + _cropRect.Width * 0.5f;
                float cy = _cropRect.Y + _cropRect.Height * 0.5f;
                float w = _cropRect.Width;
                float h = (float)(w / ratio);
                if (h > _cropRect.Height)
                {
                    h = _cropRect.Height;
                    w = (float)(h * ratio);
                }
                if (w > _image.Width)
                {
                    w = _image.Width;
                    h = (float)(w / ratio);
                }
                if (h > _image.Height)
                {
                    h = _image.Height;
                    w = (float)(h * ratio);
                }
                w = Math.Max(4f, w);
                h = Math.Max(4f, h);

                float x = cx - w * 0.5f;
                float y = cy - h * 0.5f;
                x = Math.Max(0f, Math.Min(_image.Width - w, x));
                y = Math.Max(0f, Math.Min(_image.Height - h, y));
                _cropRect = new RectangleF(x, y, w, h);
                RaiseCropChanged();
                Invalidate();
            }
        }

        public Rectangle GetCropPixelRect()
        {
            if (_image == null) return Rectangle.Empty;
            int x = (int)Math.Round(_cropRect.X);
            int y = (int)Math.Round(_cropRect.Y);
            int w = (int)Math.Round(_cropRect.Width);
            int h = (int)Math.Round(_cropRect.Height);
            x = Math.Max(0, Math.Min(_image.Width - 1, x));
            y = Math.Max(0, Math.Min(_image.Height - 1, y));
            w = Math.Max(1, Math.Min(_image.Width - x, w));
            h = Math.Max(1, Math.Min(_image.Height - y, h));
            return new Rectangle(x, y, w, h);
        }

        private static double GetAspectValue(CropAspectPreset preset)
        {
            switch (preset)
            {
                case CropAspectPreset.Ratio1x1: return 1.0;
                case CropAspectPreset.Ratio4x3: return 4.0 / 3.0;
                case CropAspectPreset.Ratio16x9: return 16.0 / 9.0;
                default: return 0.0;
            }
        }

        private float GetDpiScale()
        {
            return NativeMethods.GetDpiScale(IsHandleCreated ? Handle : IntPtr.Zero);
        }

        private void RecalcFitZoom()
        {
            if (_image == null || ClientSize.Width <= 4 || ClientSize.Height <= 4)
            {
                _zoom = 1.0;
                return;
            }
            float dpi = GetDpiScale();
            int margin = _cropMode ? (int)Math.Round(26 * dpi) : (_isFullscreen ? 0 : (int)Math.Round(12 * dpi));
            double availW = Math.Max(16, ClientSize.Width - margin * 2);
            double availH = Math.Max(16, ClientSize.Height - margin * 2);
            double scaleX = availW / _image.Width;
            double scaleY = availH / _image.Height;
            double fit = Math.Min(scaleX, scaleY);
            // 창이 이미지보다 클 때도 과도하게 늘리지 않되, 자르기 시에는 정밀 조작을 위해 최대 1.0까지 맞춤
            if (!_cropMode && fit > 1.0)
            {
                fit = 1.0;
            }
            else if (_cropMode && fit > 4.0)
            {
                fit = 4.0;
            }
            _zoom = Math.Max(0.05, fit);
        }

        private RectangleF GetImageDisplayRect()
        {
            if (_image == null) return RectangleF.Empty;
            float w = (float)(_image.Width * _zoom);
            float h = (float)(_image.Height * _zoom);
            float x = (ClientSize.Width - w) * 0.5f + _panX;
            float y = (ClientSize.Height - h) * 0.5f + _panY;
            return new RectangleF(x, y, w, h);
        }

        private PointF ClientToImage(Point pt)
        {
            RectangleF disp = GetImageDisplayRect();
            if (disp.Width <= 0 || disp.Height <= 0 || _image == null) return PointF.Empty;
            float ix = (float)((pt.X - disp.X) / _zoom);
            float iy = (float)((pt.Y - disp.Y) / _zoom);
            return new PointF(ix, iy);
        }

        private RectangleF ImageRectToClient(RectangleF imgRect)
        {
            RectangleF disp = GetImageDisplayRect();
            return new RectangleF(
                (float)(disp.X + imgRect.X * _zoom),
                (float)(disp.Y + imgRect.Y * _zoom),
                (float)(imgRect.Width * _zoom),
                (float)(imgRect.Height * _zoom));
        }

        private void ClampPan()
        {
            if (_image == null) return;
            float dispW = (float)(_image.Width * _zoom);
            float dispH = (float)(_image.Height * _zoom);
            float maxX = Math.Max(0f, (dispW - ClientSize.Width) * 0.5f + 40f);
            float maxY = Math.Max(0f, (dispH - ClientSize.Height) * 0.5f + 40f);

            if (dispW <= ClientSize.Width) _panX = 0f;
            else _panX = Math.Max(-maxX, Math.Min(maxX, _panX));

            if (dispH <= ClientSize.Height) _panY = 0f;
            else _panY = Math.Max(-maxY, Math.Min(maxY, _panY));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_fitToWindow)
            {
                RecalcFitZoom();
                RaiseZoomChanged();
            }
            else
            {
                ClampPan();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float dpi = GetDpiScale();

            if (!string.IsNullOrEmpty(_errorMessage))
            {
                g.Clear(_palette.CanvasBack);
                DrawMessageCard(g, _errorMessage, true, dpi);
                return;
            }

            if (_image == null)
            {
                g.Clear(_palette.WindowBack);
                return;
            }

            g.Clear(_palette.CanvasBack);

            if (_isAnimated && _isAnimating)
            {
                try
                {
                    ImageAnimator.UpdateFrames(_image);
                }
                catch
                {
                }
            }

            RectangleF dest = GetImageDisplayRect();

            if (_meta != null && (_meta.FormatName == "PNG" || _meta.FormatName == "ICO" || _meta.FormatName == "GIF" || _meta.FormatName == "WEBP"))
            {
                DrawSubtleCheckerboard(g, dest);
            }

            g.InterpolationMode = (_zoom >= 3.0)
                ? InterpolationMode.NearestNeighbor
                : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;

            try
            {
                g.DrawImage(_image, dest);
            }
            catch
            {
            }

            if (_cropMode)
            {
                DrawCropOverlay(g, dest, dpi);
            }
            else if (_canNavigate && _hoverEdge != 0)
            {
                DrawHoverNavArrow(g, _hoverEdge, _hoverButton == _hoverEdge, dpi);
            }

            if (_showInfoOverlay)
            {
                DrawInfoOverlay(g, dpi);
            }
        }

        private RectangleF GetNavButtonRect(int side, float dpi)
        {
            float size = 44f * dpi;
            float pad = 18f * dpi;
            float y = (ClientSize.Height - size) * 0.5f;
            float x = (side < 0) ? pad : (ClientSize.Width - pad - size);
            return new RectangleF(x, y, size, size);
        }

        private void DrawHoverNavArrow(Graphics g, int side, bool hot, float dpi)
        {
            RectangleF rect = GetNavButtonRect(side, dpi);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int alpha = hot ? 215 : 145;
            Color bgCol = Color.FromArgb(alpha, 11, 30, 56);
            Color borderCol = hot ? ThemePalette.BrandSky : Color.FromArgb(130, 220, 229, 239);

            using (SolidBrush bg = new SolidBrush(bgCol))
            using (Pen border = new Pen(borderCol, Math.Max(1.2f, 1.3f * dpi)))
            using (Pen arrowPen = new Pen(Color.White, Math.Max(2f, 2.2f * dpi)))
            {
                arrowPen.StartCap = LineCap.Round;
                arrowPen.EndCap = LineCap.Round;
                arrowPen.LineJoin = LineJoin.Round;

                g.FillEllipse(bg, rect);
                g.DrawEllipse(border, rect);

                float cx = rect.X + rect.Width * 0.5f;
                float cy = rect.Y + rect.Height * 0.5f;
                float dx = 5.5f * dpi;
                float dy = 8.5f * dpi;
                if (side < 0)
                {
                    g.DrawLines(arrowPen, new PointF[]
                    {
                        new PointF(cx + dx * 0.55f, cy - dy),
                        new PointF(cx - dx * 0.85f, cy),
                        new PointF(cx + dx * 0.55f, cy + dy)
                    });
                }
                else
                {
                    g.DrawLines(arrowPen, new PointF[]
                    {
                        new PointF(cx - dx * 0.55f, cy - dy),
                        new PointF(cx + dx * 0.85f, cy),
                        new PointF(cx - dx * 0.55f, cy + dy)
                    });
                }
            }
        }

        private static void DrawSubtleCheckerboard(Graphics g, RectangleF area)
        {
            Rectangle clip = Rectangle.Round(area);
            if (clip.Width <= 0 || clip.Height <= 0) return;
            using (HatchBrush hb = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(44, 49, 58), Color.FromArgb(34, 38, 46)))
            {
                g.FillRectangle(hb, clip);
            }
        }

        private void DrawCropOverlay(Graphics g, RectangleF imgDisp, float dpi)
        {
            RectangleF cr = ImageRectToClient(_cropRect);

            // 바깥 영역 어둡게 마스킹
            using (Region outside = new Region(ClientRectangle))
            {
                outside.Exclude(cr);
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(148, 0, 0, 0)))
                {
                    g.FillRegion(dim, outside);
                }
            }

            // 3분할 가이드선
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen guidePen = new Pen(Color.FromArgb(110, 220, 229, 239), 1f))
            {
                float x1 = cr.Left + cr.Width / 3f;
                float x2 = cr.Left + cr.Width * 2f / 3f;
                float y1 = cr.Top + cr.Height / 3f;
                float y2 = cr.Top + cr.Height * 2f / 3f;
                g.DrawLine(guidePen, x1, cr.Top, x1, cr.Bottom);
                g.DrawLine(guidePen, x2, cr.Top, x2, cr.Bottom);
                g.DrawLine(guidePen, cr.Left, y1, cr.Right, y1);
                g.DrawLine(guidePen, cr.Left, y2, cr.Right, y2);
            }

            // 외곽선 (#29B6F6)
            using (Pen borderPen = new Pen(ThemePalette.BrandSky, Math.Max(1.5f, 2f * dpi)))
            {
                g.DrawRectangle(borderPen, cr.X, cr.Y, cr.Width, cr.Height);
            }

            // 8방향 조절 핸들 (모서리 4개 + 상하좌우 중앙 4개)
            float hs = 9f * dpi;
            PointF[] handles = GetHandlePoints(cr);
            using (SolidBrush fill = new SolidBrush(Color.White))
            using (Pen stroke = new Pen(ThemePalette.BrandBlue, Math.Max(1.5f, 1.5f * dpi)))
            {
                for (int i = 0; i < handles.Length; i++)
                {
                    RectangleF hr = new RectangleF(handles[i].X - hs * 0.5f, handles[i].Y - hs * 0.5f, hs, hs);
                    g.FillRectangle(fill, hr);
                    g.DrawRectangle(stroke, hr.X, hr.Y, hr.Width, hr.Height);
                }
            }

            // 선택 크기 배지
            Rectangle px = GetCropPixelRect();
            string badge = string.Format(CultureInfo.InvariantCulture, "{0} × {1} px", px.Width, px.Height);
            using (Font f = new Font("Malgun Gothic", 9f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(badge, f);
                float bx = Math.Max(6f, Math.Min(ClientSize.Width - sz.Width - 16f, cr.Left + 6f));
                float by = cr.Top - sz.Height - 10f;
                if (by < 6f) by = cr.Top + 6f;
                RectangleF br = new RectangleF(bx, by, sz.Width + 10f, sz.Height + 4f);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 11, 30, 56)))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillRectangle(bg, br);
                    g.DrawString(badge, f, fg, bx + 5f, by + 2f);
                }
            }
        }

        private static PointF[] GetHandlePoints(RectangleF cr)
        {
            float mx = cr.Left + cr.Width * 0.5f;
            float my = cr.Top + cr.Height * 0.5f;
            return new PointF[]
            {
                new PointF(cr.Left, cr.Top),     // 0: NW
                new PointF(mx, cr.Top),          // 1: N
                new PointF(cr.Right, cr.Top),    // 2: NE
                new PointF(cr.Right, my),        // 3: E
                new PointF(cr.Right, cr.Bottom), // 4: SE
                new PointF(mx, cr.Bottom),       // 5: S
                new PointF(cr.Left, cr.Bottom),  // 6: SW
                new PointF(cr.Left, my)          // 7: W
            };
        }

        private CropDragMode HitTestCrop(Point clientPt)
        {
            RectangleF cr = ImageRectToClient(_cropRect);
            float hitR = 11f * GetDpiScale();
            PointF[] pts = GetHandlePoints(cr);
            CropDragMode[] modes = new CropDragMode[]
            {
                CropDragMode.HandleNW, CropDragMode.HandleN, CropDragMode.HandleNE,
                CropDragMode.HandleE,  CropDragMode.HandleSE, CropDragMode.HandleS,
                CropDragMode.HandleSW, CropDragMode.HandleW
            };

            for (int i = 0; i < pts.Length; i++)
            {
                if (Math.Abs(clientPt.X - pts[i].X) <= hitR && Math.Abs(clientPt.Y - pts[i].Y) <= hitR)
                {
                    return modes[i];
                }
            }

            if (cr.Contains(clientPt))
            {
                return CropDragMode.Move;
            }
            return CropDragMode.NewRect;
        }

        private void DrawInfoOverlay(Graphics g, float dpi)
        {
            List<string> lines = new List<string>();
            if (_meta != null)
            {
                if (!string.IsNullOrEmpty(_meta.FileName))
                    lines.Add(_meta.FileName);
                string basic = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} × {1} px  ·  {2}  ·  {3}  ·  {4:0}%",
                    _image.Width,
                    _image.Height,
                    _meta.FormatName ?? "IMAGE",
                    ImageEngine.FormatFileSize(_meta.FileSizeBytes),
                    _zoom * 100.0);
                lines.Add(basic);

                if (_meta.IsAnimated && _meta.FrameCount > 1)
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "애니메이션: {0} 프레임", _meta.FrameCount));

                if (!string.IsNullOrEmpty(_meta.DateTaken))
                    lines.Add("촬영일시: " + _meta.DateTaken);

                if (!string.IsNullOrEmpty(_meta.CameraModel))
                    lines.Add("카메라: " + _meta.CameraModel);

                List<string> shot = new List<string>();
                if (!string.IsNullOrEmpty(_meta.FocalLength)) shot.Add(_meta.FocalLength);
                if (!string.IsNullOrEmpty(_meta.FNumber)) shot.Add(_meta.FNumber);
                if (!string.IsNullOrEmpty(_meta.ExposureTime)) shot.Add(_meta.ExposureTime);
                if (!string.IsNullOrEmpty(_meta.IsoSpeed)) shot.Add(_meta.IsoSpeed);
                if (shot.Count > 0)
                    lines.Add("노출: " + string.Join("  ", shot.ToArray()));

                if (_meta.HasGps)
                    lines.Add("위치 정보: 포함됨 (일괄 변환에서 제거 가능)");
            }
            else
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} × {1} px ({2:0}%)", _image.Width, _image.Height, _zoom * 100.0));
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Font titleFont = new Font("Malgun Gothic", 9.5f, FontStyle.Bold))
            using (Font bodyFont = new Font("Malgun Gothic", 8.8f, FontStyle.Regular))
            {
                float padX = 14f * dpi;
                float padY = 10f * dpi;
                float maxW = 0f;
                float totalH = padY * 2f;
                float[] lineHeights = new float[lines.Count];

                for (int i = 0; i < lines.Count; i++)
                {
                    Font f = (i == 0) ? titleFont : bodyFont;
                    SizeF sz = g.MeasureString(lines[i], f);
                    if (sz.Width > maxW) maxW = sz.Width;
                    lineHeights[i] = sz.Height + 2f * dpi;
                    totalH += lineHeights[i];
                }

                float boxW = Math.Min(ClientSize.Width - 24f * dpi, maxW + padX * 2f + 6f * dpi);
                RectangleF box = new RectangleF(12f * dpi, 12f * dpi, boxW, totalH);

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(208, 11, 22, 38)))
                using (Pen border = new Pen(Color.FromArgb(140, 41, 182, 246), 1f))
                using (SolidBrush accent = new SolidBrush(ThemePalette.BrandSky))
                using (SolidBrush fg = new SolidBrush(Color.White))
                using (SolidBrush fgMuted = new SolidBrush(ThemePalette.BrandIce))
                {
                    g.FillRectangle(bg, box);
                    g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
                    g.FillRectangle(accent, box.X, box.Y, 3f * dpi, box.Height);

                    float y = box.Y + padY;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        Font f = (i == 0) ? titleFont : bodyFont;
                        Brush b = (i == 0) ? fg : fgMuted;
                        RectangleF lr = new RectangleF(box.X + padX, y, box.Width - padX * 1.5f, lineHeights[i]);
                        using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
                        {
                            sf.Trimming = StringTrimming.EllipsisCharacter;
                            g.DrawString(lines[i], f, b, lr, sf);
                        }
                        y += lineHeights[i];
                    }
                }
            }
        }

        private void DrawMessageCard(Graphics g, string text, bool isError, float dpi)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Font f = new Font("Malgun Gothic", 10.5f, isError ? FontStyle.Bold : FontStyle.Regular))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                float maxW = Math.Max(240f, Math.Min(540f * dpi, ClientSize.Width - 40f * dpi));
                SizeF sz = g.MeasureString(text, f, (int)maxW, sf);

                float padX = 28f * dpi;
                float padY = 22f * dpi;
                RectangleF card = new RectangleF(
                    (ClientSize.Width - (sz.Width + padX * 2f)) * 0.5f,
                    (ClientSize.Height - (sz.Height + padY * 2f)) * 0.5f,
                    sz.Width + padX * 2f,
                    sz.Height + padY * 2f);

                using (SolidBrush bg = new SolidBrush(_palette.IsDark ? Color.FromArgb(228, 22, 29, 40) : Color.FromArgb(245, 255, 255, 255)))
                using (Pen border = new Pen(isError ? Color.FromArgb(220, 214, 80, 80) : _palette.Border, 1.5f))
                using (SolidBrush fg = new SolidBrush(isError ? _palette.DangerText : _palette.TextPrimary))
                {
                    g.FillRectangle(bg, card);
                    g.DrawRectangle(border, card.X, card.Y, card.Width, card.Height);
                    g.DrawString(text, f, fg, card, sf);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (_image == null || e.Button != MouseButtons.Left) return;

            if (_cropMode)
            {
                _cropDrag = ((Control.ModifierKeys & Keys.Shift) == Keys.Shift)
                    ? CropDragMode.NewRect
                    : HitTestCrop(e.Location);
                _cropDragStartImg = ClampToImage(ClientToImage(e.Location));
                _cropDragStartRect = _cropRect;
                if (_cropDrag == CropDragMode.NewRect)
                {
                    _cropRect = new RectangleF(_cropDragStartImg.X, _cropDragStartImg.Y, 1f, 1f);
                }
                Capture = true;
                return;
            }

            if (_canNavigate)
            {
                float dpi = GetDpiScale();
                if (_hoverEdge < 0 && GetNavButtonRect(-1, dpi).Contains(e.Location))
                {
                    if (NavigateRequested != null) NavigateRequested(-1);
                    return;
                }
                if (_hoverEdge > 0 && GetNavButtonRect(1, dpi).Contains(e.Location))
                {
                    if (NavigateRequested != null) NavigateRequested(1);
                    return;
                }
            }

            // 확대 상태에서 드래그 팬
            RectangleF disp = GetImageDisplayRect();
            if (disp.Width > ClientSize.Width || disp.Height > ClientSize.Height)
            {
                _isPanning = true;
                _panLastMouse = e.Location;
                Cursor = Cursors.SizeAll;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_image == null) return;

            if (_cropMode)
            {
                if (_cropDrag == CropDragMode.None)
                {
                    UpdateCropCursor(HitTestCrop(e.Location));
                    return;
                }
                PointF curImg = ClampToImage(ClientToImage(e.Location));
                ApplyCropDrag(curImg);
                RaiseCropChanged();
                Invalidate();
                return;
            }

            if (_isPanning)
            {
                _panX += e.X - _panLastMouse.X;
                _panY += e.Y - _panLastMouse.Y;
                _panLastMouse = e.Location;
                ClampPan();
                Invalidate();
                return;
            }

            if (_canNavigate)
            {
                float dpi = GetDpiScale();
                float edgeZone = Math.Min(ClientSize.Width * 0.18f, 92f * dpi);
                int newEdge = 0;
                int newBtn = 0;
                if (e.X <= edgeZone)
                {
                    newEdge = -1;
                    if (GetNavButtonRect(-1, dpi).Contains(e.Location)) newBtn = -1;
                }
                else if (e.X >= ClientSize.Width - edgeZone)
                {
                    newEdge = 1;
                    if (GetNavButtonRect(1, dpi).Contains(e.Location)) newBtn = 1;
                }

                if (newEdge != _hoverEdge || newBtn != _hoverButton)
                {
                    _hoverEdge = newEdge;
                    _hoverButton = newBtn;
                    Cursor = (newBtn != 0) ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverEdge != 0 || _hoverButton != 0)
            {
                _hoverEdge = 0;
                _hoverButton = 0;
                if (!_cropMode && !_isPanning) Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_isPanning)
            {
                _isPanning = false;
                Capture = false;
                Cursor = Cursors.Default;
            }
            if (_cropDrag != CropDragMode.None)
            {
                _cropDrag = CropDragMode.None;
                Capture = false;
                if (_cropRect.Width < 4f || _cropRect.Height < 4f)
                {
                    _cropRect = _cropDragStartRect;
                }
                RaiseCropChanged();
                Invalidate();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (!_cropMode && e.Button == MouseButtons.Left)
            {
                if (_canNavigate && _hoverButton != 0) return;
                if (CanvasDoubleClicked != null)
                    CanvasDoubleClicked(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (CanvasWheel != null)
            {
                CanvasWheel(this, e);
            }
        }

        private void UpdateCropCursor(CropDragMode hit)
        {
            switch (hit)
            {
                case CropDragMode.HandleNW:
                case CropDragMode.HandleSE: Cursor = Cursors.SizeNWSE; break;
                case CropDragMode.HandleNE:
                case CropDragMode.HandleSW: Cursor = Cursors.SizeNESW; break;
                case CropDragMode.HandleN:
                case CropDragMode.HandleS: Cursor = Cursors.SizeNS; break;
                case CropDragMode.HandleE:
                case CropDragMode.HandleW: Cursor = Cursors.SizeWE; break;
                case CropDragMode.Move: Cursor = Cursors.SizeAll; break;
                default: Cursor = Cursors.Cross; break;
            }
        }

        private PointF ClampToImage(PointF pt)
        {
            if (_image == null) return PointF.Empty;
            float x = Math.Max(0f, Math.Min(_image.Width, pt.X));
            float y = Math.Max(0f, Math.Min(_image.Height, pt.Y));
            return new PointF(x, y);
        }

        private void ApplyCropDrag(PointF cur)
        {
            float imgW = _image.Width;
            float imgH = _image.Height;
            const float minSz = 8f;
            double ratio = GetAspectValue(_cropAspect);

            if (_cropDrag == CropDragMode.Move)
            {
                float dx = cur.X - _cropDragStartImg.X;
                float dy = cur.Y - _cropDragStartImg.Y;
                float nx = Math.Max(0f, Math.Min(imgW - _cropDragStartRect.Width, _cropDragStartRect.X + dx));
                float ny = Math.Max(0f, Math.Min(imgH - _cropDragStartRect.Height, _cropDragStartRect.Y + dy));
                _cropRect = new RectangleF(nx, ny, _cropDragStartRect.Width, _cropDragStartRect.Height);
                return;
            }

            if (_cropDrag == CropDragMode.NewRect)
            {
                float x0 = _cropDragStartImg.X;
                float y0 = _cropDragStartImg.Y;
                float dx = cur.X - x0;
                float dy = cur.Y - y0;
                if (ratio > 0)
                {
                    float w = Math.Abs(dx);
                    float h = (float)(w / ratio);
                    if (h > Math.Abs(dy))
                    {
                        h = Math.Abs(dy);
                        w = (float)(h * ratio);
                    }
                    dx = dx >= 0 ? w : -w;
                    dy = dy >= 0 ? h : -h;
                }
                float left = Math.Max(0f, Math.Min(x0, x0 + dx));
                float top = Math.Max(0f, Math.Min(y0, y0 + dy));
                float right = Math.Min(imgW, Math.Max(x0, x0 + dx));
                float bottom = Math.Min(imgH, Math.Max(y0, y0 + dy));
                _cropRect = new RectangleF(left, top, Math.Max(1f, right - left), Math.Max(1f, bottom - top));
                return;
            }

            float l = _cropDragStartRect.Left;
            float t = _cropDragStartRect.Top;
            float r = _cropDragStartRect.Right;
            float b = _cropDragStartRect.Bottom;

            bool modL = (_cropDrag == CropDragMode.HandleW || _cropDrag == CropDragMode.HandleNW || _cropDrag == CropDragMode.HandleSW);
            bool modR = (_cropDrag == CropDragMode.HandleE || _cropDrag == CropDragMode.HandleNE || _cropDrag == CropDragMode.HandleSE);
            bool modT = (_cropDrag == CropDragMode.HandleN || _cropDrag == CropDragMode.HandleNW || _cropDrag == CropDragMode.HandleNE);
            bool modB = (_cropDrag == CropDragMode.HandleS || _cropDrag == CropDragMode.HandleSW || _cropDrag == CropDragMode.HandleSE);

            if (modL) l = Math.Max(0f, Math.Min(r - minSz, cur.X));
            if (modR) r = Math.Min(imgW, Math.Max(l + minSz, cur.X));
            if (modT) t = Math.Max(0f, Math.Min(b - minSz, cur.Y));
            if (modB) b = Math.Min(imgH, Math.Max(t + minSz, cur.Y));

            if (ratio > 0)
            {
                float w = r - l;
                float h = b - t;
                if ((modL || modR) && !(modT || modB))
                {
                    h = (float)(w / ratio);
                    float cy = (_cropDragStartRect.Top + _cropDragStartRect.Bottom) * 0.5f;
                    t = Math.Max(0f, cy - h * 0.5f);
                    b = Math.Min(imgH, t + h);
                    if (b - t < h) t = Math.Max(0f, b - h);
                    w = (float)((b - t) * ratio);
                    if (modL) l = r - w; else r = l + w;
                }
                else if ((modT || modB) && !(modL || modR))
                {
                    w = (float)(h * ratio);
                    float cx = (_cropDragStartRect.Left + _cropDragStartRect.Right) * 0.5f;
                    l = Math.Max(0f, cx - w * 0.5f);
                    r = Math.Min(imgW, l + w);
                    if (r - l < w) l = Math.Max(0f, r - w);
                    h = (float)((r - l) / ratio);
                    if (modT) t = b - h; else b = t + h;
                }
                else
                {
                    float targetH = (float)(w / ratio);
                    if (targetH <= h)
                    {
                        h = targetH;
                    }
                    else
                    {
                        w = (float)(h * ratio);
                    }
                    if (modL) l = r - w; else r = l + w;
                    if (modT) t = b - h; else b = t + h;
                }
            }

            l = Math.Max(0f, l);
            t = Math.Max(0f, t);
            r = Math.Min(imgW, r);
            b = Math.Min(imgH, b);
            _cropRect = new RectangleF(l, t, Math.Max(minSz, r - l), Math.Max(minSz, b - t));
        }

        private void OnFrameChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!IsDisposed) Invalidate();
                });
            }
            catch
            {
            }
        }

        private void StopAnimation()
        {
            if (_isAnimating && _image != null)
            {
                try
                {
                    ImageAnimator.StopAnimate(_image, OnFrameChanged);
                }
                catch
                {
                }
            }
            _isAnimating = false;
        }

        private void RaiseZoomChanged()
        {
            if (ZoomChanged != null) ZoomChanged(this, EventArgs.Empty);
        }

        private void RaiseCropChanged()
        {
            if (CropSelectionChanged != null) CropSelectionChanged(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopAnimation();
            }
            base.Dispose(disposing);
        }
    }
}
