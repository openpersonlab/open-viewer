using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace OpenViewer
{
    public sealed class FilmstripControl : Control
    {
        private readonly object _thumbLock = new object();
        private readonly Dictionary<int, Bitmap> _thumbs = new Dictionary<int, Bitmap>();
        private readonly HashSet<int> _loading = new HashSet<int>();
        private IList<string> _files = new List<string>();
        private int _selectedIndex = -1;
        private int _scrollX;
        private int _generation;
        private ThemePalette _palette = ThemePalette.Dark;

        private const int MaxThumbCache = 64;

        public event Action<int> IndexSelected;

        public FilmstripControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Height = 92;
            Cursor = Cursors.Hand;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _palette = palette ?? ThemePalette.Dark;
            BackColor = _palette.ChromeBack;
            Invalidate();
        }

        public void SetFiles(IList<string> files, int selectedIndex)
        {
            Interlocked.Increment(ref _generation);
            ClearThumbs();
            _files = files ?? new List<string>();
            _selectedIndex = selectedIndex;
            _scrollX = 0;
            EnsureSelectedVisible();
            Invalidate();
        }

        public void SetSelectedIndex(int index)
        {
            _selectedIndex = index;
            EnsureSelectedVisible();
            Invalidate();
        }

        private float GetScale()
        {
            return NativeMethods.GetDpiScale(IsHandleCreated ? Handle : IntPtr.Zero);
        }

        private int ItemWidth { get { return (int)Math.Round(96 * GetScale()); } }
        private int ItemGap { get { return (int)Math.Round(8 * GetScale()); } }
        private int ItemStride { get { return ItemWidth + ItemGap; } }

        private int MaxScrollX()
        {
            int total = _files.Count * ItemStride + ItemGap;
            return Math.Max(0, total - ClientSize.Width);
        }

        private void EnsureSelectedVisible()
        {
            if (_selectedIndex < 0 || _files.Count == 0 || ClientSize.Width <= 0) return;
            int itemLeft = ItemGap + _selectedIndex * ItemStride;
            int itemRight = itemLeft + ItemWidth;
            if (itemLeft < _scrollX)
            {
                _scrollX = Math.Max(0, itemLeft - ItemGap);
            }
            else if (itemRight > _scrollX + ClientSize.Width)
            {
                _scrollX = Math.Min(MaxScrollX(), itemRight - ClientSize.Width + ItemGap);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_palette.ChromeBack);

            using (Pen topLine = new Pen(_palette.Border, 1f))
            {
                g.DrawLine(topLine, 0, 0, ClientSize.Width, 0);
            }

            if (_files == null || _files.Count == 0) return;

            float scale = GetScale();
            int stride = ItemStride;
            int itemW = ItemWidth;
            int padTop = (int)Math.Round(8 * scale);
            int captionH = (int)Math.Round(18 * scale);
            int thumbH = Math.Max(28, ClientSize.Height - padTop * 2 - captionH);

            int first = Math.Max(0, (_scrollX - ItemGap) / stride);
            int last = Math.Min(_files.Count - 1, (_scrollX + ClientSize.Width) / stride + 1);

            using (Font capFont = new Font("Malgun Gothic", 7.8f))
            using (SolidBrush slotBg = new SolidBrush(_palette.SurfaceBack))
            using (SolidBrush textBrush = new SolidBrush(_palette.TextMuted))
            using (SolidBrush activeTextBrush = new SolidBrush(_palette.TextPrimary))
            using (Pen normalBorder = new Pen(_palette.Border, 1f))
            using (Pen activeBorder = new Pen(ThemePalette.BrandSky, Math.Max(2f, 2f * scale)))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;

                for (int i = first; i <= last; i++)
                {
                    int x = ItemGap + i * stride - _scrollX;
                    Rectangle box = new Rectangle(x, padTop, itemW, thumbH);
                    g.FillRectangle(slotBg, box);

                    Bitmap thumb = GetOrRequestThumb(i, itemW - 4, thumbH - 4);
                    if (thumb != null)
                    {
                        float rw = (float)(box.Width - 4) / thumb.Width;
                        float rh = (float)(box.Height - 4) / thumb.Height;
                        float r = Math.Min(rw, rh);
                        int dw = Math.Max(1, (int)Math.Round(thumb.Width * r));
                        int dh = Math.Max(1, (int)Math.Round(thumb.Height * r));
                        int dx = box.X + (box.Width - dw) / 2;
                        int dy = box.Y + (box.Height - dh) / 2;
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(thumb, dx, dy, dw, dh);
                    }

                    bool isSelected = (i == _selectedIndex);
                    g.DrawRectangle(isSelected ? activeBorder : normalBorder, box);

                    string name = Path.GetFileName(_files[i]);
                    Rectangle capRect = new Rectangle(x, box.Bottom + 2, itemW, captionH);
                    g.DrawString(name, capFont, isSelected ? activeTextBrush : textBrush, capRect, sf);
                }
            }
        }

        private Bitmap GetOrRequestThumb(int index, int maxW, int maxH)
        {
            int gen = Thread.VolatileRead(ref _generation);
            lock (_thumbLock)
            {
                Bitmap existing;
                if (_thumbs.TryGetValue(index, out existing))
                {
                    return existing;
                }
                if (_loading.Contains(index))
                {
                    return null;
                }
                _loading.Add(index);
            }

            string path = _files[index];
            ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap thumb = null;
                try
                {
                    if (Thread.VolatileRead(ref _generation) != gen) return;
                    using (LoadedImage loaded = ImageEngine.LoadImage(path))
                    {
                        if (!loaded.IsError && loaded.Image != null)
                        {
                            double scale = Math.Min((double)maxW / loaded.Image.Width, (double)maxH / loaded.Image.Height);
                            if (scale > 1.0) scale = 1.0;
                            int tw = Math.Max(1, (int)Math.Round(loaded.Image.Width * scale));
                            int th = Math.Max(1, (int)Math.Round(loaded.Image.Height * scale));
                            thumb = ImageEngine.ResizeBitmap(loaded.Image, tw, th);
                        }
                    }
                }
                catch
                {
                    if (thumb != null) { thumb.Dispose(); thumb = null; }
                }
                finally
                {
                    bool added = false;
                    lock (_thumbLock)
                    {
                        _loading.Remove(index);
                        if (thumb != null && !IsDisposed && Thread.VolatileRead(ref _generation) == gen)
                        {
                            EvictDistantThumbsLocked(index);
                            _thumbs[index] = thumb;
                            added = true;
                        }
                        else if (thumb != null)
                        {
                            thumb.Dispose();
                        }
                    }
                    if (added && !IsDisposed && IsHandleCreated)
                    {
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
                }
            });

            return null;
        }

        private void EvictDistantThumbsLocked(int keepNearIndex)
        {
            while (_thumbs.Count >= MaxThumbCache)
            {
                int farthestKey = -1;
                int farthestDist = -1;
                foreach (int k in _thumbs.Keys)
                {
                    int dist = Math.Abs(k - keepNearIndex);
                    if (dist > farthestDist)
                    {
                        farthestDist = dist;
                        farthestKey = k;
                    }
                }
                if (farthestKey < 0) break;
                _thumbs[farthestKey].Dispose();
                _thumbs.Remove(farthestKey);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _files.Count == 0) return;
            int idx = (e.X + _scrollX - ItemGap) / ItemStride;
            if (idx >= 0 && idx < _files.Count)
            {
                if (IndexSelected != null)
                    IndexSelected(idx);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_files.Count == 0) return;
            int step = ItemStride * 2;
            _scrollX = Math.Max(0, Math.Min(MaxScrollX(), _scrollX - Math.Sign(e.Delta) * step));
            Invalidate();
        }

        private void ClearThumbs()
        {
            lock (_thumbLock)
            {
                foreach (Bitmap bmp in _thumbs.Values)
                {
                    try { bmp.Dispose(); } catch { }
                }
                _thumbs.Clear();
                _loading.Clear();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref _generation);
                ClearThumbs();
            }
            base.Dispose(disposing);
        }
    }
}
