using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenViewer
{
    public sealed class NaturalStringComparer : IComparer<string>
    {
        public static readonly NaturalStringComparer Instance = new NaturalStringComparer();

        public int Compare(string x, string y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;
            try
            {
                return NativeMethods.StrCmpLogicalW(x, y);
            }
            catch
            {
                return CompareManaged(x, y);
            }
        }

        private static int CompareManaged(string a, string b)
        {
            int ia = 0, ib = 0;
            while (ia < a.Length && ib < b.Length)
            {
                if (char.IsDigit(a[ia]) && char.IsDigit(b[ib]))
                {
                    int sa = ia;
                    while (ia < a.Length && char.IsDigit(a[ia])) ia++;
                    int sb = ib;
                    while (ib < b.Length && char.IsDigit(b[ib])) ib++;

                    string na = a.Substring(sa, ia - sa).TrimStart('0');
                    string nb = b.Substring(sb, ib - sb).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int cmp = string.CompareOrdinal(na, nb);
                    if (cmp != 0) return cmp;
                    if ((ia - sa) != (ib - sb)) return (ia - sa).CompareTo(ib - sb);
                }
                else
                {
                    char ca = char.ToUpperInvariant(a[ia]);
                    char cb = char.ToUpperInvariant(b[ib]);
                    if (ca != cb) return ca.CompareTo(cb);
                    ia++;
                    ib++;
                }
            }
            return (a.Length - ia).CompareTo(b.Length - ib);
        }
    }

    public sealed class ImageMeta
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public long FileSizeBytes { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string FormatName { get; set; }
        public int FrameCount { get; set; }
        public bool IsAnimated { get; set; }
        public int ExifOrientation { get; set; }
        public string CameraModel { get; set; }
        public string DateTaken { get; set; }
        public string ExposureTime { get; set; }
        public string FNumber { get; set; }
        public string IsoSpeed { get; set; }
        public string FocalLength { get; set; }
        public bool HasGps { get; set; }
        public bool DecodedViaWic { get; set; }
    }

    public sealed class LoadedImage : IDisposable
    {
        public Image Image { get; private set; }
        public ImageMeta Meta { get; private set; }
        public string ErrorMessage { get; private set; }
        private MemoryStream _backingStream;
        private bool _disposed;

        public bool IsError
        {
            get { return Image == null || !string.IsNullOrEmpty(ErrorMessage); }
        }

        public LoadedImage(Image image, MemoryStream backingStream, ImageMeta meta)
        {
            Image = image;
            _backingStream = backingStream;
            Meta = meta;
        }

        public LoadedImage(string errorMessage, ImageMeta meta)
        {
            ErrorMessage = errorMessage;
            Meta = meta;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (Image != null)
            {
                try { Image.Dispose(); } catch { }
                Image = null;
            }
            if (_backingStream != null)
            {
                try { _backingStream.Dispose(); } catch { }
                _backingStream = null;
            }
        }
    }

    public sealed class BatchOptions
    {
        public BatchResizeMode ResizeMode { get; set; }
        public int MaxLongEdge { get; set; }
        public int Percent { get; set; }
        public bool NoUpscale { get; set; }
        public string OutputFormat { get; set; }
        public int JpegQuality { get; set; }
        public bool RenameEnabled { get; set; }
        public string RenamePrefix { get; set; }
        public int RenameStartNumber { get; set; }
        public bool StripExif { get; set; }
        public bool UseSubfolder { get; set; }
        public string SubfolderName { get; set; }
        public string CustomOutputFolder { get; set; }

        public BatchOptions()
        {
            ResizeMode = BatchResizeMode.MaxLongEdge;
            MaxLongEdge = 1920;
            Percent = 50;
            NoUpscale = true;
            OutputFormat = "JPG";
            JpegQuality = 85;
            RenameEnabled = false;
            RenamePrefix = "사진_";
            RenameStartNumber = 1;
            StripExif = true;
            UseSubfolder = true;
            SubfolderName = "변환결과";
            CustomOutputFolder = string.Empty;
        }
    }

    public sealed class BatchItemResult
    {
        public string SourcePath { get; set; }
        public string OutputPath { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; }
        public int OutputWidth { get; set; }
        public int OutputHeight { get; set; }
        public long OutputSizeBytes { get; set; }
    }

    public sealed class BatchSummary
    {
        public int TotalCount { get; set; }
        public int SuccessCount { get; set; }
        public int FailedCount { get; set; }
        public bool Cancelled { get; set; }
        public string LastOutputFolder { get; set; }
        public List<BatchItemResult> Items { get; private set; }

        public BatchSummary()
        {
            Items = new List<BatchItemResult>();
        }
    }

    public static class ImageEngine
    {
        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".webp", ".heic", ".heif"
        };

        private static readonly HashSet<string> WicPreferredExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".webp", ".heic", ".heif", ".ico"
        };

        public const string OpenFileFilter =
            "지원 이미지|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.ico;*.webp;*.heic;*.heif|" +
            "JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg|PNG (*.png)|*.png|GIF (*.gif)|*.gif|BMP (*.bmp)|*.bmp|" +
            "WebP / HEIC (*.webp;*.heic;*.heif)|*.webp;*.heic;*.heif|모든 파일 (*.*)|*.*";

        public static bool IsSupportedExtension(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            return !string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext);
        }

        public static List<string> ListFolderImages(string fileOrDirectory)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(fileOrDirectory)) return results;

            string dir = fileOrDirectory;
            if (File.Exists(fileOrDirectory))
            {
                dir = Path.GetDirectoryName(fileOrDirectory);
            }
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return results;

            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    if (IsSupportedExtension(files[i]))
                    {
                        results.Add(files[i]);
                    }
                }
                results.Sort(delegate(string a, string b)
                {
                    return NaturalStringComparer.Instance.Compare(Path.GetFileName(a), Path.GetFileName(b));
                });
            }
            catch
            {
            }
            return results;
        }

        public static LoadedImage LoadImage(string path)
        {
            ImageMeta meta = new ImageMeta();
            meta.FilePath = path ?? string.Empty;
            meta.FileName = string.IsNullOrEmpty(path) ? string.Empty : Path.GetFileName(path);
            meta.FrameCount = 1;
            meta.ExifOrientation = 1;

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new LoadedImage("파일을 찾을 수 없습니다. 이동되었거나 삭제되었는지 확인하십시오.", meta);
            }

            try
            {
                FileInfo fi = new FileInfo(path);
                meta.FileSizeBytes = fi.Length;
                if (fi.Length == 0)
                {
                    return new LoadedImage("빈 파일(0 바이트)이므로 표시할 수 없습니다.", meta);
                }
            }
            catch (Exception ex)
            {
                return new LoadedImage("파일 정보를 읽을 수 없습니다: " + ex.Message, meta);
            }

            string ext = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            meta.FormatName = ext.Length > 1 ? ext.Substring(1).ToUpperInvariant() : "IMAGE";

            // WebP / HEIC / HEIF / ICO는 Windows WIC 디코더 우선 시도
            if (WicPreferredExtensions.Contains(ext))
            {
                LoadedImage wicRes = TryLoadViaWic(path, meta, ext);
                if (wicRes != null && !wicRes.IsError)
                {
                    return wicRes;
                }
                if (ext == ".webp" || ext == ".heic" || ext == ".heif")
                {
                    if (wicRes != null) return wicRes;
                    return new LoadedImage(BuildCodecMissingMessage(ext), meta);
                }
                // .ico가 WIC에서 실패하면 GDI+ 폴백
                if (wicRes != null) wicRes.Dispose();
            }

            // GIF: 멀티프레임 애니메이션 지원 (MemoryStream 백업으로 원본 파일 잠금 방지)
            if (ext == ".gif")
            {
                LoadedImage gifRes = TryLoadGif(path, meta);
                if (gifRes != null) return gifRes;
            }

            // 일반 GDI+ 포맷 (JPG/PNG/BMP/TIFF/ICO 폴백)
            Exception gdiError = null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image raw = Image.FromStream(fs, false, false))
                {
                    ReadGdiExif(raw, meta);
                    meta.FormatName = ResolveFormatName(raw.RawFormat, ext);

                    Bitmap detached = DetachBitmap(raw);
                    if (meta.ExifOrientation >= 2 && meta.ExifOrientation <= 8)
                    {
                        ApplyExifOrientation(detached, meta.ExifOrientation);
                    }
                    meta.Width = detached.Width;
                    meta.Height = detached.Height;
                    return new LoadedImage(detached, null, meta);
                }
            }
            catch (Exception ex)
            {
                gdiError = ex;
            }

            // 확장자는 jpg/png지만 실제 포맷이 WebP/HEIC 등인 경우 WIC 자동 폴백
            LoadedImage fallbackWic = TryLoadViaWic(path, meta, ext);
            if (fallbackWic != null && !fallbackWic.IsError)
            {
                return fallbackWic;
            }
            if (fallbackWic != null) fallbackWic.Dispose();

            string detail = gdiError != null ? gdiError.Message : "지원하지 않거나 손상된 형식입니다.";
            return new LoadedImage("이미지를 열 수 없습니다. 손상된 파일이거나 지원하지 않는 형식입니다. (" + detail + ")", meta);
        }

        private static LoadedImage TryLoadGif(string path, ImageMeta meta)
        {
            MemoryStream ms = null;
            Image img = null;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                ms = new MemoryStream(bytes);
                img = Image.FromStream(ms, false, false);

                int frames = 1;
                try
                {
                    frames = img.GetFrameCount(FrameDimension.Time);
                }
                catch
                {
                    frames = 1;
                }

                meta.FormatName = "GIF";
                meta.FrameCount = frames;
                meta.Width = img.Width;
                meta.Height = img.Height;

                if (frames > 1 && ImageAnimator.CanAnimate(img))
                {
                    meta.IsAnimated = true;
                    return new LoadedImage(img, ms, meta);
                }

                // 정적 GIF는 디태치해 스트림 즉시 해제
                Bitmap bmp = DetachBitmap(img);
                img.Dispose();
                ms.Dispose();
                meta.IsAnimated = false;
                return new LoadedImage(bmp, null, meta);
            }
            catch
            {
                if (img != null) { try { img.Dispose(); } catch { } }
                if (ms != null) { try { ms.Dispose(); } catch { } }
                return null;
            }
        }

        private static LoadedImage TryLoadViaWic(string path, ImageMeta meta, string ext)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(
                        fs,
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);

                    if (decoder == null || decoder.Frames == null || decoder.Frames.Count == 0)
                    {
                        return new LoadedImage("이미지 프레임을 읽을 수 없습니다.", meta);
                    }

                    BitmapFrame selected = decoder.Frames[0];
                    if (ext == ".ico" && decoder.Frames.Count > 1)
                    {
                        long bestArea = (long)selected.PixelWidth * selected.PixelHeight;
                        for (int i = 1; i < decoder.Frames.Count; i++)
                        {
                            BitmapFrame cand = decoder.Frames[i];
                            long area = (long)cand.PixelWidth * cand.PixelHeight;
                            if (area > bestArea)
                            {
                                selected = cand;
                                bestArea = area;
                            }
                        }
                    }

                    ReadWicMetadata(selected.Metadata as BitmapMetadata, meta);

                    BitmapSource source = selected;
                    if (source.Format != PixelFormats.Bgra32)
                    {
                        FormatConvertedBitmap converted = new FormatConvertedBitmap();
                        converted.BeginInit();
                        converted.Source = source;
                        converted.DestinationFormat = PixelFormats.Bgra32;
                        converted.EndInit();
                        source = converted;
                    }

                    int w = source.PixelWidth;
                    int h = source.PixelHeight;
                    if (w <= 0 || h <= 0)
                    {
                        return new LoadedImage("유효하지 않은 이미지 해상도입니다.", meta);
                    }

                    Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    BitmapData data = bmp.LockBits(
                        new Rectangle(0, 0, w, h),
                        ImageLockMode.WriteOnly,
                        System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    try
                    {
                        source.CopyPixels(Int32Rect.Empty, data.Scan0, data.Stride * h, data.Stride);
                    }
                    finally
                    {
                        bmp.UnlockBits(data);
                    }

                    if (meta.ExifOrientation >= 2 && meta.ExifOrientation <= 8)
                    {
                        ApplyExifOrientation(bmp, meta.ExifOrientation);
                    }

                    meta.Width = bmp.Width;
                    meta.Height = bmp.Height;
                    meta.DecodedViaWic = true;
                    return new LoadedImage(bmp, null, meta);
                }
            }
            catch
            {
                if (ext == ".webp" || ext == ".heic" || ext == ".heif")
                {
                    return new LoadedImage(BuildCodecMissingMessage(ext), meta);
                }
                return new LoadedImage("이미지를 열 수 없습니다. 파일이 손상되었거나 지원하지 않는 형식입니다.", meta);
            }
        }

        private static string BuildCodecMissingMessage(string ext)
        {
            string label = (ext == ".webp") ? "WebP" : "HEIC";
            return string.Format(
                "이 PC에 {0} 코덱이 설치되어 있지 않아 표시할 수 없습니다.\n" +
                "Microsoft Store에서 {0} 이미지 확장을 설치한 뒤 다시 여십시오.",
                label);
        }

        public static Bitmap DetachBitmap(Image src)
        {
            Bitmap bmp = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            bmp.SetResolution(96f, 96f);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            return bmp;
        }

        public static void ApplyExifOrientation(Image img, int orientation)
        {
            if (img == null) return;
            switch (orientation)
            {
                case 2: img.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                case 3: img.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                case 4: img.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                case 5: img.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                case 6: img.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                case 7: img.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                case 8: img.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
            }
        }

        private static void ReadGdiExif(Image img, ImageMeta meta)
        {
            try
            {
                int[] ids = img.PropertyIdList;
                if (ids == null || ids.Length == 0) return;

                string make = null;
                string model = null;

                for (int i = 0; i < ids.Length; i++)
                {
                    int id = ids[i];
                    if (id == 0x8825 || (id >= 0x0001 && id <= 0x0004))
                    {
                        meta.HasGps = true;
                        continue;
                    }
                    if (id != 0x0112 && id != 0x010F && id != 0x0110 &&
                        id != 0x9003 && id != 0x0132 && id != 0x829A &&
                        id != 0x829D && id != 0x8827 && id != 0x920A)
                    {
                        continue;
                    }

                    PropertyItem prop = img.GetPropertyItem(id);
                    if (prop == null || prop.Value == null || prop.Value.Length == 0) continue;

                    switch (id)
                    {
                        case 0x0112:
                            if (prop.Value.Length >= 2)
                                meta.ExifOrientation = BitConverter.ToUInt16(prop.Value, 0);
                            break;
                        case 0x010F:
                            make = ReadAscii(prop.Value);
                            break;
                        case 0x0110:
                            model = ReadAscii(prop.Value);
                            break;
                        case 0x9003:
                            meta.DateTaken = ReadAscii(prop.Value);
                            break;
                        case 0x0132:
                            if (string.IsNullOrEmpty(meta.DateTaken))
                                meta.DateTaken = ReadAscii(prop.Value);
                            break;
                        case 0x829A:
                            meta.ExposureTime = FormatExposure(prop.Value);
                            break;
                        case 0x829D:
                            meta.FNumber = FormatFNumber(prop.Value);
                            break;
                        case 0x8827:
                            if (prop.Value.Length >= 2)
                                meta.IsoSpeed = "ISO " + BitConverter.ToUInt16(prop.Value, 0).ToString(CultureInfo.InvariantCulture);
                            break;
                        case 0x920A:
                            meta.FocalLength = FormatFocalLength(prop.Value);
                            break;
                    }
                }

                if (!string.IsNullOrEmpty(model))
                {
                    if (!string.IsNullOrEmpty(make) &&
                        model.IndexOf(make, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        meta.CameraModel = make + " " + model;
                    }
                    else
                    {
                        meta.CameraModel = model;
                    }
                }
                else if (!string.IsNullOrEmpty(make))
                {
                    meta.CameraModel = make;
                }
            }
            catch
            {
            }
        }

        private static void ReadWicMetadata(BitmapMetadata md, ImageMeta meta)
        {
            if (md == null) return;
            try
            {
                object orient = TryGetWicQuery(md, "System.Photo.Orientation")
                    ?? TryGetWicQuery(md, "/app1/ifd/{ushort=274}")
                    ?? TryGetWicQuery(md, "/ifd/{ushort=274}");
                if (orient != null)
                {
                    int val = Convert.ToInt32(orient, CultureInfo.InvariantCulture);
                    if (val >= 1 && val <= 8) meta.ExifOrientation = val;
                }
            }
            catch
            {
            }

            try
            {
                string model = md.CameraModel;
                string make = md.CameraManufacturer;
                if (!string.IsNullOrEmpty(model))
                {
                    meta.CameraModel = (!string.IsNullOrEmpty(make) && model.IndexOf(make, StringComparison.OrdinalIgnoreCase) < 0)
                        ? (make.Trim() + " " + model.Trim())
                        : model.Trim();
                }
                if (!string.IsNullOrEmpty(md.DateTaken))
                {
                    meta.DateTaken = md.DateTaken;
                }
            }
            catch
            {
            }
        }

        private static object TryGetWicQuery(BitmapMetadata md, string query)
        {
            try
            {
                if (md.ContainsQuery(query))
                {
                    return md.GetQuery(query);
                }
            }
            catch
            {
            }
            return null;
        }

        private static string ReadAscii(byte[] bytes)
        {
            return Encoding.ASCII.GetString(bytes).Trim('\0', ' ', '\t', '\r', '\n');
        }

        private static string FormatExposure(byte[] v)
        {
            if (v.Length < 8) return null;
            uint num = BitConverter.ToUInt32(v, 0);
            uint den = BitConverter.ToUInt32(v, 4);
            if (den == 0 || num == 0) return null;
            if (num >= den)
                return string.Format(CultureInfo.InvariantCulture, "{0:0.#}s", (double)num / den);
            int recip = (int)Math.Round((double)den / num);
            return "1/" + recip.ToString(CultureInfo.InvariantCulture) + "s";
        }

        private static string FormatFNumber(byte[] v)
        {
            if (v.Length < 8) return null;
            uint num = BitConverter.ToUInt32(v, 0);
            uint den = BitConverter.ToUInt32(v, 4);
            if (den == 0) return null;
            return string.Format(CultureInfo.InvariantCulture, "f/{0:0.#}", (double)num / den);
        }

        private static string FormatFocalLength(byte[] v)
        {
            if (v.Length < 8) return null;
            uint num = BitConverter.ToUInt32(v, 0);
            uint den = BitConverter.ToUInt32(v, 4);
            if (den == 0) return null;
            return string.Format(CultureInfo.InvariantCulture, "{0:0.#}mm", (double)num / den);
        }

        private static string ResolveFormatName(ImageFormat fmt, string ext)
        {
            if (fmt != null)
            {
                if (fmt.Equals(ImageFormat.Jpeg)) return "JPEG";
                if (fmt.Equals(ImageFormat.Png)) return "PNG";
                if (fmt.Equals(ImageFormat.Bmp)) return "BMP";
                if (fmt.Equals(ImageFormat.Gif)) return "GIF";
                if (fmt.Equals(ImageFormat.Tiff)) return "TIFF";
                if (fmt.Equals(ImageFormat.Icon)) return "ICO";
            }
            return ext.Length > 1 ? ext.Substring(1).ToUpperInvariant() : "IMAGE";
        }

        public static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024 * 1024) return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB", bytes / 1024.0);
            return string.Format(CultureInfo.InvariantCulture, "{0:0.00} MB", bytes / (1024.0 * 1024.0));
        }

        // ============================================================
        // 단일 사진 최소 편집 (자르기 / 90도 회전·반전 / 크기 조절)
        // ============================================================

        public static Bitmap CropBitmap(Image source, Rectangle cropRect)
        {
            if (source == null) throw new ArgumentNullException("source");
            int x = Math.Max(0, Math.Min(cropRect.X, source.Width - 1));
            int y = Math.Max(0, Math.Min(cropRect.Y, source.Height - 1));
            int w = Math.Max(1, Math.Min(cropRect.Width, source.Width - x));
            int h = Math.Max(1, Math.Min(cropRect.Height, source.Height - y));

            Bitmap dest = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            dest.SetResolution(96f, 96f);
            using (Graphics g = Graphics.FromImage(dest))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(source, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
            }
            return dest;
        }

        public static Bitmap RotateFlipBitmap(Image source, RotateFlipType op)
        {
            if (source == null) throw new ArgumentNullException("source");
            Bitmap copy = DetachBitmap(source);
            copy.RotateFlip(op);
            return copy;
        }

        public static Bitmap ResizeBitmap(Image source, int targetWidth, int targetHeight)
        {
            if (source == null) throw new ArgumentNullException("source");
            int w = Math.Max(1, targetWidth);
            int h = Math.Max(1, targetHeight);

            Bitmap dest = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            dest.SetResolution(96f, 96f);
            using (Graphics g = Graphics.FromImage(dest))
            {
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes attrs = new ImageAttributes())
                {
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(
                        source,
                        new Rectangle(0, 0, w, h),
                        0, 0, source.Width, source.Height,
                        GraphicsUnit.Pixel,
                        attrs);
                }
            }
            return dest;
        }

        public static void SaveImage(Image source, string destPath, int jpegQuality, bool stripExif)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (string.IsNullOrEmpty(destPath)) throw new ArgumentNullException("destPath");

            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string ext = (Path.GetExtension(destPath) ?? ".png").ToLowerInvariant();
            bool isJpg = (ext == ".jpg" || ext == ".jpeg");
            bool isBmp = (ext == ".bmp");
            int q = Math.Max(50, Math.Min(98, jpegQuality));

            // 임시 파일에 먼저 저장한 뒤 교체해 저장 실패 시 원본 손상 방지
            string tempPath = destPath + ".ovtmp_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Bitmap clean = null;
            try
            {
                Image toSave = source;
                if (stripExif || isJpg || isBmp)
                {
                    // JPG/BMP는 알파 채널을 흰 배경으로 합성하고 EXIF 메타데이터 완전 제거
                    System.Drawing.Imaging.PixelFormat pf = (isJpg || isBmp)
                        ? System.Drawing.Imaging.PixelFormat.Format24bppRgb
                        : System.Drawing.Imaging.PixelFormat.Format32bppArgb;
                    clean = new Bitmap(source.Width, source.Height, pf);
                    clean.SetResolution(96f, 96f);
                    using (Graphics g = Graphics.FromImage(clean))
                    {
                        if (isJpg || isBmp)
                        {
                            g.Clear(System.Drawing.Color.White);
                        }
                        else
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                        }
                        g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
                    }
                    toSave = clean;
                }

                if (isJpg)
                {
                    ImageCodecInfo jpgCodec = GetEncoder(ImageFormat.Jpeg);
                    if (jpgCodec != null)
                    {
                        using (EncoderParameters ep = new EncoderParameters(1))
                        {
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)q);
                            toSave.Save(tempPath, jpgCodec, ep);
                        }
                    }
                    else
                    {
                        toSave.Save(tempPath, ImageFormat.Jpeg);
                    }
                }
                else if (isBmp)
                {
                    toSave.Save(tempPath, ImageFormat.Bmp);
                }
                else
                {
                    toSave.Save(tempPath, ImageFormat.Png);
                }

                if (File.Exists(destPath))
                {
                    File.Delete(destPath);
                }
                File.Move(tempPath, destPath);
            }
            finally
            {
                if (clean != null) clean.Dispose();
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { }
                }
            }
        }

        private static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == format.Guid)
                    return codecs[i];
            }
            return null;
        }

        // ============================================================
        // 일괄 변환·정리 엔진 (원본 보호 + EXIF/GPS 제거)
        // ============================================================

        public static string PreviewBatchFileName(string sourcePath, int index, BatchOptions opt)
        {
            string ext = "." + NormalizeFormatExt(opt.OutputFormat);
            if (opt.RenameEnabled)
            {
                int num = opt.RenameStartNumber + index;
                string prefix = SanitizeFileNamePart(opt.RenamePrefix ?? string.Empty);
                return string.Format(CultureInfo.InvariantCulture, "{0}{1:D3}{2}", prefix, num, ext);
            }
            string stem = Path.GetFileNameWithoutExtension(sourcePath);
            return stem + ext;
        }

        public static BatchSummary RunBatch(
            IList<string> sourceFiles,
            BatchOptions options,
            Action<int, int, BatchItemResult> progressCallback,
            Func<bool> isCancelled)
        {
            BatchSummary summary = new BatchSummary();
            if (sourceFiles == null || sourceFiles.Count == 0) return summary;

            BatchOptions opt = options ?? new BatchOptions();
            summary.TotalCount = sourceFiles.Count;

            for (int i = 0; i < sourceFiles.Count; i++)
            {
                if (isCancelled != null && isCancelled())
                {
                    summary.Cancelled = true;
                    break;
                }

                string src = sourceFiles[i];
                BatchItemResult item = new BatchItemResult();
                item.SourcePath = src;

                try
                {
                    string outDir = ResolveBatchOutputDir(src, opt);
                    if (!Directory.Exists(outDir))
                    {
                        Directory.CreateDirectory(outDir);
                    }
                    summary.LastOutputFolder = outDir;

                    string fileName = PreviewBatchFileName(src, i, opt);
                    string destPath = EnsureSafeNonOverwritePath(src, Path.Combine(outDir, fileName));

                    using (LoadedImage loaded = LoadImage(src))
                    {
                        if (loaded.IsError)
                        {
                            item.Success = false;
                            item.Message = loaded.ErrorMessage;
                        }
                        else
                        {
                            int srcW = loaded.Image.Width;
                            int srcH = loaded.Image.Height;
                            int dstW, dstH;
                            ComputeBatchSize(srcW, srcH, opt, out dstW, out dstH);

                            Bitmap resized = null;
                            try
                            {
                                Image targetImg = loaded.Image;
                                if (dstW != srcW || dstH != srcH)
                                {
                                    resized = ResizeBitmap(loaded.Image, dstW, dstH);
                                    targetImg = resized;
                                }

                                SaveImage(targetImg, destPath, opt.JpegQuality, opt.StripExif);
                                item.Success = true;
                                item.OutputPath = destPath;
                                item.OutputWidth = targetImg.Width;
                                item.OutputHeight = targetImg.Height;
                                item.OutputSizeBytes = new FileInfo(destPath).Length;
                                item.Message = "완료";
                            }
                            finally
                            {
                                if (resized != null) resized.Dispose();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    item.Success = false;
                    item.Message = ex.Message;
                }

                if (item.Success) summary.SuccessCount++;
                else summary.FailedCount++;

                summary.Items.Add(item);
                if (progressCallback != null)
                {
                    progressCallback(i + 1, sourceFiles.Count, item);
                }
            }

            return summary;
        }

        private static string ResolveBatchOutputDir(string sourceFile, BatchOptions opt)
        {
            if (!opt.UseSubfolder && !string.IsNullOrWhiteSpace(opt.CustomOutputFolder))
            {
                return opt.CustomOutputFolder.Trim();
            }
            string srcDir = Path.GetDirectoryName(sourceFile) ?? Environment.CurrentDirectory;
            string sub = SanitizeFileNamePart(string.IsNullOrWhiteSpace(opt.SubfolderName) ? "변환결과" : opt.SubfolderName);
            if (string.IsNullOrWhiteSpace(sub)) sub = "변환결과";
            return Path.Combine(srcDir, sub);
        }

        private static string EnsureSafeNonOverwritePath(string sourcePath, string desiredDest)
        {
            string fullSrc = Path.GetFullPath(sourcePath);
            string fullDest = Path.GetFullPath(desiredDest);
            string dir = Path.GetDirectoryName(fullDest);
            string stem = Path.GetFileNameWithoutExtension(fullDest);
            string ext = Path.GetExtension(fullDest);

            // 원본 파일과 경로가 같으면 절대 덮어쓰지 않고 _변환 접미사 부여
            if (string.Equals(fullSrc, fullDest, StringComparison.OrdinalIgnoreCase))
            {
                stem = stem + "_변환";
                fullDest = Path.Combine(dir, stem + ext);
            }

            int seq = 1;
            while (File.Exists(fullDest) || string.Equals(fullSrc, fullDest, StringComparison.OrdinalIgnoreCase))
            {
                fullDest = Path.Combine(dir, string.Format(CultureInfo.InvariantCulture, "{0}_{1}{2}", stem, seq, ext));
                seq++;
            }
            return fullDest;
        }

        private static void ComputeBatchSize(int srcW, int srcH, BatchOptions opt, out int dstW, out int dstH)
        {
            dstW = srcW;
            dstH = srcH;
            if (opt.ResizeMode == BatchResizeMode.Original)
            {
                return;
            }

            if (opt.ResizeMode == BatchResizeMode.MaxLongEdge)
            {
                int longEdge = Math.Max(srcW, srcH);
                int maxEdge = Math.Max(64, opt.MaxLongEdge);
                if (opt.NoUpscale && longEdge <= maxEdge)
                {
                    return;
                }
                double scale = (double)maxEdge / longEdge;
                dstW = Math.Max(1, (int)Math.Round(srcW * scale));
                dstH = Math.Max(1, (int)Math.Round(srcH * scale));
                return;
            }

            if (opt.ResizeMode == BatchResizeMode.Percent)
            {
                int pct = Math.Max(5, Math.Min(400, opt.Percent));
                if (opt.NoUpscale && pct > 100) pct = 100;
                double scale = pct / 100.0;
                dstW = Math.Max(1, (int)Math.Round(srcW * scale));
                dstH = Math.Max(1, (int)Math.Round(srcH * scale));
            }
        }

        private static string NormalizeFormatExt(string format)
        {
            if (string.Equals(format, "PNG", StringComparison.OrdinalIgnoreCase)) return "png";
            if (string.Equals(format, "BMP", StringComparison.OrdinalIgnoreCase)) return "bmp";
            return "jpg";
        }

        private static string SanitizeFileNamePart(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (Array.IndexOf(invalid, ch) < 0)
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// 제한된 용량(기본 4장)의 LRU 이미지 캐시 및 이전·다음 사진 백그라운드 프리로더.
    /// 캐시에서 축출되는 항목은 즉시 Dispose해 메모리 누수를 차단합니다.
    /// </summary>
    public sealed class ImageCache : IDisposable
    {
        private readonly int _capacity;
        private readonly object _sync = new object();
        private readonly Dictionary<string, LoadedImage> _entries = new Dictionary<string, LoadedImage>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _lru = new LinkedList<string>();
        private string _pinnedKey;
        private int _preloadGeneration;
        private bool _disposed;

        public ImageCache(int capacity)
        {
            _capacity = Math.Max(3, Math.Min(5, capacity));
        }

        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _entries.Count;
                }
            }
        }

        public LoadedImage GetOrLoad(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (_sync)
            {
                if (_disposed) return null;
                LoadedImage existing;
                if (_entries.TryGetValue(path, out existing))
                {
                    TouchLru(path);
                    _pinnedKey = path;
                    return existing;
                }
            }

            LoadedImage loaded = ImageEngine.LoadImage(path);
            lock (_sync)
            {
                if (_disposed)
                {
                    loaded.Dispose();
                    return null;
                }

                LoadedImage raced;
                if (_entries.TryGetValue(path, out raced))
                {
                    loaded.Dispose();
                    TouchLru(path);
                    _pinnedKey = path;
                    return raced;
                }

                _entries[path] = loaded;
                _lru.AddFirst(path);
                _pinnedKey = path;
                EvictIfNeededLocked();
                return loaded;
            }
        }

        public void PreloadNeighbors(IList<string> files, int currentIndex)
        {
            if (files == null || files.Count <= 1) return;
            int gen = Interlocked.Increment(ref _preloadGeneration);

            List<string> targets = new List<string>(2);
            if (currentIndex + 1 < files.Count) targets.Add(files[currentIndex + 1]);
            if (currentIndex - 1 >= 0) targets.Add(files[currentIndex - 1]);
            if (targets.Count == 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    if (_disposed || Thread.VolatileRead(ref _preloadGeneration) != gen) return;
                    string target = targets[i];

                    lock (_sync)
                    {
                        if (_disposed || _entries.ContainsKey(target)) continue;
                    }

                    LoadedImage loaded = ImageEngine.LoadImage(target);
                    lock (_sync)
                    {
                        if (_disposed || Thread.VolatileRead(ref _preloadGeneration) != gen || _entries.ContainsKey(target))
                        {
                            loaded.Dispose();
                            continue;
                        }
                        _entries[target] = loaded;
                        _lru.AddFirst(target);
                        EvictIfNeededLocked();
                    }
                }
            });
        }

        public void Invalidate(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (_sync)
            {
                LoadedImage item;
                if (_entries.TryGetValue(path, out item))
                {
                    _entries.Remove(path);
                    RemoveLru(path);
                    if (string.Equals(_pinnedKey, path, StringComparison.OrdinalIgnoreCase))
                        _pinnedKey = null;
                    item.Dispose();
                }
            }
        }

        public void Clear()
        {
            Interlocked.Increment(ref _preloadGeneration);
            lock (_sync)
            {
                foreach (LoadedImage item in _entries.Values)
                {
                    item.Dispose();
                }
                _entries.Clear();
                _lru.Clear();
                _pinnedKey = null;
            }
        }

        private void TouchLru(string key)
        {
            RemoveLru(key);
            _lru.AddFirst(key);
        }

        private void RemoveLru(string key)
        {
            LinkedListNode<string> node = _lru.First;
            while (node != null)
            {
                if (string.Equals(node.Value, key, StringComparison.OrdinalIgnoreCase))
                {
                    _lru.Remove(node);
                    return;
                }
                node = node.Next;
            }
        }

        private void EvictIfNeededLocked()
        {
            while (_entries.Count > _capacity && _lru.Last != null)
            {
                LinkedListNode<string> candidate = _lru.Last;
                while (candidate != null &&
                       !string.IsNullOrEmpty(_pinnedKey) &&
                       string.Equals(candidate.Value, _pinnedKey, StringComparison.OrdinalIgnoreCase))
                {
                    candidate = candidate.Previous;
                }
                if (candidate == null) break;

                string victimKey = candidate.Value;
                _lru.Remove(candidate);
                LoadedImage victim;
                if (_entries.TryGetValue(victimKey, out victim))
                {
                    _entries.Remove(victimKey);
                    victim.Dispose();
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Clear();
        }
    }
}
