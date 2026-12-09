using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.Win32;
using GdiLinearGradientBrush = System.Drawing.Drawing2D.LinearGradientBrush;

namespace DeskBox
{
    public static class IconService
    {
        private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly object CacheLock = new object();
        private static Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");

        // --- IShellItemImageFactory：为商店(UWP/MSIX)等虚拟项取真实高清图标 ---
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx; public int cy; }
        [Flags]
        private enum SIIGBF { RESIZETOFIT = 0x00, BIGGERSIZEOK = 0x01, MEMORYONLY = 0x02, ICONONLY = 0x04, THUMBNAILONLY = 0x08, INCACHEONLY = 0x10 }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private static readonly bool IconTraceOn = string.Equals(Environment.GetEnvironmentVariable("DSH_DESKBOX_DROPLOG"), "1", StringComparison.Ordinal);
        private static void IconTrace(string msg)
        {
            if (!IconTraceOn) return;
            try
            {
                string p = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DeskBox_drop.log");
                System.IO.File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " [ICON][t" + System.Threading.Thread.CurrentThread.ManagedThreadId + " " + System.Threading.Thread.CurrentThread.GetApartmentState() + "] " + msg + "\r\n", System.Text.Encoding.UTF8);
            }
            catch { }
        }

        private static ImageSource TryExtractShellItemImage(string shellPath, int targetPx)
        {
            IShellItemImageFactory factory = null;
            IntPtr hbm = IntPtr.Zero;
            try
            {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                int hr1 = SHCreateItemFromParsingName(shellPath, IntPtr.Zero, ref iid, out factory);
                if (hr1 != 0 || factory == null) { IconTrace("SHCreateItem FAIL hr=0x" + hr1.ToString("X8") + " path=" + shellPath); return null; }
                SIZE sz;
                sz.cx = Math.Max(32, targetPx);
                sz.cy = Math.Max(32, targetPx);
                int hr2 = factory.GetImage(sz, SIIGBF.ICONONLY | SIIGBF.BIGGERSIZEOK, out hbm);
                if (hr2 != 0 || hbm == IntPtr.Zero) { IconTrace("GetImage FAIL hr=0x" + hr2.ToString("X8") + " targetPx=" + targetPx); return null; }
                BitmapSource bs = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                if (bs != null && bs.CanFreeze) bs.Freeze();
                IconTrace("GetImage OK " + (bs != null ? (bs.PixelWidth + "x" + bs.PixelHeight) : "null") + " targetPx=" + targetPx);
                return bs;
            }
            catch (Exception ex) { IconTrace("EX " + ex.GetType().Name + ":" + ex.Message); return null; }
            finally
            {
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (factory != null) { try { Marshal.ReleaseComObject(factory); } catch { } }
            }
        }

        private static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif", ".ico"
        };

        public static bool IsShellVirtualPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || path.StartsWith("::{", StringComparison.OrdinalIgnoreCase);
        }

        public static string GetFriendlyDisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            if (IsShellVirtualPath(path))
            {
                string upper = path.ToUpperInvariant();
                if (upper.Contains("20D04FE0-3AEA-1069-A2D8-08002B30309D")) return Loc.T("此电脑", "This PC");
                if (upper.Contains("645FF040-5081-101B-9F08-00AA002F954E")) return Loc.T("回收站", "Recycle Bin");
                if (upper.Contains("26EE0668-A00A-44D7-9371-BEB064C98683") || upper.Contains("5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0")) return Loc.T("控制面板", "Control Panel");
                if (upper.Contains("F02C1A0D-BE21-4350-88B0-7367FC96EF3C")) return Loc.T("网络", "Network");
                if (upper.Contains("59031A47-3F72-44A7-89C5-5595FE6B30EE")) return Loc.T("用户文件", "User Files");
                if (upper.Contains("APPSFOLDER"))
                {
                    string friendly = TryGetShellNormalDisplay(path);
                    if (!string.IsNullOrEmpty(friendly)) return friendly;
                }
                return path;
            }
            try
            {
                string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Directory.Exists(trimmed))
                {
                    string dirName = Path.GetFileName(trimmed);
                    return string.IsNullOrEmpty(dirName) ? trimmed : dirName;
                }

                string ext = Path.GetExtension(trimmed);
                if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".appref-ms", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetFileNameWithoutExtension(trimmed);
                }

                string name = Path.GetFileName(trimmed);
                return string.IsNullOrEmpty(name) ? trimmed : name;
            }
            catch
            {
                return path;
            }
        }

        // 取虚拟 Shell 项目（如 shell:AppsFolder\AUMID）的友好显示名（NORMALDISPLAY）。
        private static string TryGetShellNormalDisplay(string shellPath)
        {
            IntPtr pidl = IntPtr.Zero;
            try
            {
                uint attrs;
                if (NativeMethods.SHParseDisplayName(shellPath, IntPtr.Zero, out pidl, 0, out attrs) != 0 || pidl == IntPtr.Zero) return "";
                IntPtr p;
                if (NativeMethods.SHGetNameFromIDList(pidl, NativeMethods.SIGDN_NORMALDISPLAY, out p) == 0 && p != IntPtr.Zero)
                {
                    try { return Marshal.PtrToStringUni(p); }
                    finally { Marshal.FreeCoTaskMem(p); }
                }
            }
            catch { }
            finally { if (pidl != IntPtr.Zero) NativeMethods.ILFree(pidl); }
            return "";
        }

        public static ImageSource GetIcon(
            string path,
            string customIconPath,
            bool useModernFolderIcons,
            bool normalizeHd,
            int targetLogicalSize,
            double dpiScale)
        {
            if (string.IsNullOrEmpty(path) && string.IsNullOrEmpty(customIconPath)) return null;
            if (dpiScale < 1.0 || dpiScale > 4.0) dpiScale = 1.0;

            int targetPx = Math.Max(24, (int)Math.Round(targetLogicalSize * dpiScale));
            bool isRecycleBin = NativeMethods.IsRecycleBinPath(path);
            bool recycleBinFull = isRecycleBin && (NativeMethods.GetRecycleBinItemCount() > 0);
            long stampTicks = GetIconFileTimestampTicks(path, customIconPath);

            string cacheKey = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}",
                path ?? "",
                customIconPath ?? "",
                useModernFolderIcons ? "1" : "0",
                normalizeHd ? "1" : "0",
                targetPx,
                isRecycleBin ? (recycleBinFull ? "full" : "empty") : "",
                stampTicks);

            lock (CacheLock)
            {
                ImageSource cached;
                if (Cache.TryGetValue(cacheKey, out cached))
                    return cached;
            }

            ImageSource loaded = null;

            // 1. Custom user-selected icon (.png / .jpg / .ico)
            if (!string.IsNullOrEmpty(customIconPath) && File.Exists(customIconPath))
            {
                loaded = LoadCustomImageIcon(customIconPath, targetPx, dpiScale);
            }

            // 2. Modern Fluent Win11-style Folder icon on Windows 10 (only for real disk folders, NOT virtual shell CLSIDs)
            if (loaded == null && useModernFolderIcons && !string.IsNullOrEmpty(path) && !IsShellVirtualPath(path) && Directory.Exists(path))
            {
                loaded = RenderFluentFolderIcon(path, targetPx, dpiScale);
            }

            // 3. Direct crisp rounded thumbnail for image files
            if (loaded == null && normalizeHd && !string.IsNullOrEmpty(path) && !IsShellVirtualPath(path) && File.Exists(path))
            {
                string ext = Path.GetExtension(path) ?? "";
                if (ImageExts.Contains(ext) && !string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase))
                {
                    loaded = LoadImageFileThumbnail(path, targetPx, dpiScale);
                }
            }

            // 4. Single-pass pixel-exact HD Shell Icon (zero double-resampling, zero shortcut arrow)
            if (loaded == null)
            {
                loaded = ExtractPixelSharpShellIcon(path, normalizeHd, targetPx, dpiScale);
            }

            if (loaded != null)
            {
                if (loaded.CanFreeze) loaded.Freeze();
                lock (CacheLock)
                {
                    if (Cache.Count > 800) Cache.Clear();
                    Cache[cacheKey] = loaded;
                }
            }
            return loaded;
        }

        public static void ClearCache()
        {
            lock (CacheLock)
            {
                Cache.Clear();
            }
        }

        public static void InvalidatePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (CacheLock)
            {
                List<string> toRemove = new List<string>();
                foreach (string k in Cache.Keys)
                {
                    if (k.IndexOf(path, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        toRemove.Add(k);
                    }
                }
                foreach (string k in toRemove)
                {
                    Cache.Remove(k);
                }
            }
        }

        public static bool IsImageIconFile(string path)
        {
            if (string.IsNullOrEmpty(path) || IsShellVirtualPath(path)) return false;
            try
            {
                string ext = Path.GetExtension(path) ?? "";
                return ImageExts.Contains(ext);
            }
            catch
            {
                return false;
            }
        }

        private static long GetIconFileTimestampTicks(string path, string customIconPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(customIconPath) && File.Exists(customIconPath))
                {
                    return File.GetLastWriteTimeUtc(customIconPath).Ticks;
                }
                if (!string.IsNullOrEmpty(path) && !IsShellVirtualPath(path) && File.Exists(path))
                {
                    return File.GetLastWriteTimeUtc(path).Ticks;
                }
            }
            catch { }
            return 0;
        }

        private static ImageSource LoadCustomImageIcon(string imagePath, int targetPx, double dpiScale)
        {
            try
            {
                using (Bitmap raw = LoadBitmapFromFile(imagePath))
                {
                    if (raw == null) return null;
                    using (Bitmap crisp = ResizeSinglePass(raw, targetPx, 0, true))
                    {
                        return BitmapToImageSource(crisp, dpiScale);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource LoadImageFileThumbnail(string imagePath, int targetPx, double dpiScale)
        {
            try
            {
                FileInfo fi = new FileInfo(imagePath);
                if (fi.Length > 15 * 1024 * 1024) return null;
                using (Bitmap raw = LoadBitmapFromFile(imagePath))
                {
                    if (raw == null) return null;
                    int radius = Math.Max(6, targetPx / 6);
                    using (Bitmap thumb = RenderRoundedThumbnail(raw, targetPx, radius))
                    {
                        return BitmapToImageSource(thumb, dpiScale);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap LoadBitmapFromFile(string filePath)
        {
            string ext = Path.GetExtension(filePath) ?? "";
            if (string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase))
            {
                using (Icon ico = new Icon(filePath, 256, 256))
                {
                    return ico.ToBitmap();
                }
            }
            byte[] bytes = File.ReadAllBytes(filePath);
            using (MemoryStream ms = new MemoryStream(bytes))
            using (Image img = Image.FromStream(ms))
            {
                return new Bitmap(img);
            }
        }

        private static Bitmap RenderRoundedThumbnail(Bitmap src, int size, int radius)
        {
            Bitmap dst = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(System.Drawing.Color.Transparent);

                int pad = Math.Max(2, size / 24);
                Rectangle rect = new Rectangle(pad, pad, size - pad * 2, size - pad * 2);

                using (GraphicsPath clip = CreateRoundRect(rect, radius))
                {
                    g.SetClip(clip);
                    int minSide = Math.Min(src.Width, src.Height);
                    int sx = (src.Width - minSide) / 2;
                    int sy = (src.Height - minSide) / 2;
                    g.DrawImage(src, rect, new Rectangle(sx, sy, minSide, minSide), GraphicsUnit.Pixel);
                    g.ResetClip();

                    using (System.Drawing.Pen border = new System.Drawing.Pen(System.Drawing.Color.FromArgb(115, 255, 255, 255), 1.2f))
                    {
                        g.DrawPath(border, clip);
                    }
                }
            }
            return dst;
        }

        private static ImageSource RenderFluentFolderIcon(string folderPath, int targetPx, double dpiScale)
        {
            try
            {
                string name = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? "";
                string lower = name.ToLowerInvariant();
                bool isDownloads = lower.Contains("download") || lower.Contains("下载");
                bool isMusic = lower.Contains("music") || lower.Contains("音乐");
                bool isPictures = lower.Contains("picture") || lower.Contains("photo") || lower.Contains("图");

                // Render at 256px then single-pass crisp downsample to exact targetPx
                const int S = 256;
                using (Bitmap hi = new Bitmap(S, S, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(hi))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(System.Drawing.Color.Transparent);

                    using (GraphicsPath back = new GraphicsPath())
                    {
                        back.AddArc(22, 42, 32, 32, 180, 90);
                        back.AddLine(38, 42, 96, 42);
                        back.AddLine(112, 62, 218, 62);
                        back.AddArc(202, 62, 32, 32, 270, 90);
                        back.AddArc(202, 190, 32, 32, 0, 90);
                        back.AddArc(22, 190, 32, 32, 90, 90);
                        back.CloseFigure();

                        using (GdiLinearGradientBrush backBr = new GdiLinearGradientBrush(
                            new Rectangle(22, 42, 212, 180),
                            System.Drawing.Color.FromArgb(255, 236, 179, 52),
                            System.Drawing.Color.FromArgb(255, 204, 136, 18),
                            90f))
                        {
                            g.FillPath(backBr, back);
                        }
                    }

                    using (GraphicsPath paper = CreateRoundRect(new Rectangle(38, 74, 180, 38), 10))
                    using (SolidBrush paperBr = new SolidBrush(System.Drawing.Color.FromArgb(235, 255, 252, 242)))
                    {
                        g.FillPath(paperBr, paper);
                    }

                    Rectangle frontRect = new Rectangle(22, 86, 212, 136);
                    using (GraphicsPath front = CreateRoundRect(frontRect, 22))
                    {
                        using (GdiLinearGradientBrush frontBr = new GdiLinearGradientBrush(
                            frontRect,
                            System.Drawing.Color.FromArgb(255, 255, 222, 108),
                            System.Drawing.Color.FromArgb(255, 244, 183, 46),
                            90f))
                        {
                            g.FillPath(frontBr, front);
                        }

                        using (System.Drawing.Pen hiPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(155, 255, 250, 224), 3.5f))
                        {
                            g.DrawLine(hiPen, 42, 90, 214, 90);
                        }
                    }

                    if (isDownloads)
                    {
                        DrawDownloadBadge(g, 178, 178);
                    }
                    else if (isMusic)
                    {
                        DrawCircleBadge(g, 178, 178, System.Drawing.Color.FromArgb(245, 236, 72, 153), "♪");
                    }
                    else if (isPictures)
                    {
                        DrawCircleBadge(g, 178, 178, System.Drawing.Color.FromArgb(245, 59, 130, 246), "✦");
                    }

                    using (Bitmap finalBmp = new Bitmap(targetPx, targetPx, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using (Graphics fg = Graphics.FromImage(finalBmp))
                    {
                        fg.SmoothingMode = SmoothingMode.HighQuality;
                        fg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        fg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        fg.DrawImage(hi, new Rectangle(0, 0, targetPx, targetPx), new Rectangle(0, 0, S, S), GraphicsUnit.Pixel);
                        return BitmapToImageSource(finalBmp, dpiScale);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static void DrawDownloadBadge(Graphics g, int cx, int cy)
        {
            Rectangle badge = new Rectangle(cx - 34, cy - 34, 68, 68);
            using (GdiLinearGradientBrush br = new GdiLinearGradientBrush(
                badge,
                System.Drawing.Color.FromArgb(255, 59, 130, 246),
                System.Drawing.Color.FromArgb(255, 37, 99, 235),
                90f))
            {
                g.FillEllipse(br, badge);
            }
            using (System.Drawing.Pen ring = new System.Drawing.Pen(System.Drawing.Color.FromArgb(220, 255, 255, 255), 4f))
            {
                g.DrawEllipse(ring, badge);
            }
            using (SolidBrush arrow = new SolidBrush(System.Drawing.Color.White))
            {
                g.FillRectangle(arrow, cx - 6, cy - 17, 12, 20);
                System.Drawing.Point[] pts = new System.Drawing.Point[]
                {
                    new System.Drawing.Point(cx - 17, cy + 2),
                    new System.Drawing.Point(cx + 17, cy + 2),
                    new System.Drawing.Point(cx, cy + 21)
                };
                g.FillPolygon(arrow, pts);
            }
        }

        private static void DrawCircleBadge(Graphics g, int cx, int cy, System.Drawing.Color fill, string glyph)
        {
            Rectangle badge = new Rectangle(cx - 32, cy - 32, 64, 64);
            using (SolidBrush br = new SolidBrush(fill))
            {
                g.FillEllipse(br, badge);
            }
            using (System.Drawing.Pen ring = new System.Drawing.Pen(System.Drawing.Color.FromArgb(215, 255, 255, 255), 4f))
            {
                g.DrawEllipse(ring, badge);
            }
            using (Font f = new Font("Segoe UI Symbol", 26f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush txt = new SolidBrush(System.Drawing.Color.White))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(glyph, f, txt, new RectangleF(cx - 32, cy - 30, 64, 64), sf);
            }
        }

        private static ImageSource ExtractPixelSharpShellIcon(string path, bool normalizeHd, int targetPx, double dpiScale)
        {
            if (IconTraceOn && !string.IsNullOrEmpty(path) && IsShellVirtualPath(path))
                IconTrace("EXTRACT virtual path=[" + path + "] normalize=" + normalizeHd + " targetPx=" + targetPx);
            // 商店(UWP/MSIX)应用：①优先直读包内 altform-unplated 高清透明 PNG（无磁贴底板）；②兜底 IShellItemImageFactory + 去背裁切。
            if (path != null && path.IndexOf("AppsFolder", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ImageSource unplated = TryLoadUnplatedPackageIcon(path, targetPx, dpiScale);
                if (unplated != null) return unplated;

                int reqPx = normalizeHd ? Math.Max(256, targetPx) : targetPx;
                ImageSource shellImg = TryExtractShellItemImage(path, reqPx);
                if (shellImg != null)
                {
                    Bitmap bsBmp = BitmapSourceToBitmap(shellImg as BitmapSource);
                    if (bsBmp != null)
                    {
                        try
                        {
                            Bitmap cleaned = RemoveTilePlate(bsBmp);
                            if (cleaned != null)
                            {
                                try
                                {
                                    using (Bitmap crisp = ResizeSinglePass(cleaned, targetPx, 0, false))
                                        return BitmapToImageSource(crisp, dpiScale);
                                }
                                finally { cleaned.Dispose(); }
                            }
                        }
                        finally { bsBmp.Dispose(); }
                    }
                    return shellImg;
                }
            }
            IntPtr hIcon = IntPtr.Zero;
            IntPtr virtualPidl = IntPtr.Zero;
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = IntPtr.Zero;
                bool isVirtual = IsShellVirtualPath(path);
                bool isRecycleBin = NativeMethods.IsRecycleBinPath(path);

                if (isRecycleBin)
                {
                    bool binFull = NativeMethods.GetRecycleBinItemCount() > 0;
                    NativeMethods.SHSTOCKICONINFO sii = new NativeMethods.SHSTOCKICONINFO();
                    sii.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SHSTOCKICONINFO));
                    if (NativeMethods.SHGetStockIconInfo(
                        binFull ? NativeMethods.SIID_RECYCLERFULL : NativeMethods.SIID_RECYCLER,
                        NativeMethods.SHGSI_SYSICONINDEX,
                        ref sii) == 0)
                    {
                        shfi.iIcon = sii.iSysImageIndex;
                        res = new IntPtr(1);
                    }
                }
                else if (!isVirtual && !string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    // For .exe and .ico files on disk, extract the live icon directly from the binary first
                    // so recompiled/updated app icons NEVER get stuck on a stale Windows Shell icon cache!
                    string ext = Path.GetExtension(path) ?? "";
                    if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            IntPtr[] ph = new IntPtr[1];
                            uint[] pid = new uint[1];
                            int reqSize = normalizeHd ? 256 : Math.Max(48, targetPx);
                            uint extracted = NativeMethods.PrivateExtractIcons(path, 0, reqSize, reqSize, ph, pid, 1, 0);
                            if (extracted > 0 && ph[0] != IntPtr.Zero)
                            {
                                hIcon = ph[0];
                            }
                        }
                        catch { }
                    }

                    if (hIcon == IntPtr.Zero)
                    {
                        res = NativeMethods.SHGetFileInfo(path, 0, ref shfi, (uint)Marshal.SizeOf(shfi), NativeMethods.SHGFI_SYSICONINDEX);
                    }
                }
                else if (isVirtual)
                {
                    uint sfgao;
                    // 优先用完整字符串解析（SHParseDisplayName 直接支持 "shell:AppsFolder\AUMID" 与 "shell:::{CLSID}"）；
                    // 失败再退回去掉 "shell:" 前缀的形式（兼容旧的 "::{CLSID}" 存法）。
                    bool parsed = NativeMethods.SHParseDisplayName(path, IntPtr.Zero, out virtualPidl, 0, out sfgao) == 0 && virtualPidl != IntPtr.Zero;
                    if (!parsed && path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                    {
                        parsed = NativeMethods.SHParseDisplayName(path.Substring(6), IntPtr.Zero, out virtualPidl, 0, out sfgao) == 0 && virtualPidl != IntPtr.Zero;
                    }
                    if (parsed && virtualPidl != IntPtr.Zero)
                    {
                        res = NativeMethods.SHGetFileInfoPidl(
                            virtualPidl,
                            0,
                            ref shfi,
                            (uint)Marshal.SizeOf(shfi),
                            NativeMethods.SHGFI_PIDL | NativeMethods.SHGFI_SYSICONINDEX);
                    }
                }
                else
                {
                    bool exists = File.Exists(path) || Directory.Exists(path);
                    uint flags = NativeMethods.SHGFI_SYSICONINDEX;
                    uint attrs = 0;

                    if (!exists)
                    {
                        flags |= NativeMethods.SHGFI_USEFILEATTRIBUTES;
                        attrs = NativeMethods.FILE_ATTRIBUTE_NORMAL;
                    }

                    res = NativeMethods.SHGetFileInfo(path, attrs, ref shfi, (uint)Marshal.SizeOf(shfi), flags);
                }

                if (hIcon == IntPtr.Zero && res != IntPtr.Zero)
                {
                    int[] listOrder = normalizeHd
                        ? new int[] { NativeMethods.SHIL_JUMBO, NativeMethods.SHIL_EXTRALARGE, NativeMethods.SHIL_LARGE }
                        : new int[] { NativeMethods.SHIL_EXTRALARGE, NativeMethods.SHIL_LARGE };

                    foreach (int listType in listOrder)
                    {
                        NativeMethods.IImageList imgList;
                        int hr = NativeMethods.SHGetImageList(listType, ref IID_IImageList, out imgList);
                        if (hr == 0 && imgList != null)
                        {
                            try
                            {
                                imgList.GetIcon(shfi.iIcon, NativeMethods.ILD_TRANSPARENT, out hIcon);
                            }
                            finally
                            {
                                Marshal.ReleaseComObject(imgList);
                            }
                            if (hIcon != IntPtr.Zero) break;
                        }
                    }
                }

                if (hIcon == IntPtr.Zero)
                {
                    NativeMethods.SHFILEINFO shfi2 = new NativeMethods.SHFILEINFO();
                    if (isVirtual && virtualPidl != IntPtr.Zero)
                    {
                        NativeMethods.SHGetFileInfoPidl(
                            virtualPidl,
                            0,
                            ref shfi2,
                            (uint)Marshal.SizeOf(shfi2),
                            NativeMethods.SHGFI_PIDL | NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
                    }
                    else
                    {
                        bool exists = File.Exists(path) || Directory.Exists(path);
                        uint flags2 = NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON;
                        if (!exists) flags2 |= NativeMethods.SHGFI_USEFILEATTRIBUTES;
                        NativeMethods.SHGetFileInfo(path, exists ? 0 : NativeMethods.FILE_ATTRIBUTE_NORMAL, ref shfi2, (uint)Marshal.SizeOf(shfi2), flags2);
                    }
                    hIcon = shfi2.hIcon;
                }

                if (hIcon == IntPtr.Zero)
                    return null;

                if (!normalizeHd)
                {
                    return Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                }

                using (Bitmap raw = HIconToArgbBitmap(hIcon))
                {
                    if (raw == null)
                        return Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

                    // Single-pass downsample (or 1:1 native copy when small icon fits!) directly to exact targetPx
                    using (Bitmap crisp = ResizeSinglePass(raw, targetPx, 0, false))
                    {
                        return BitmapToImageSource(crisp, dpiScale);
                    }
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                    NativeMethods.DestroyIcon(hIcon);
                if (virtualPidl != IntPtr.Zero)
                    NativeMethods.ILFree(virtualPidl);
            }
        }

        // ===== 商店(UWP/MSIX)应用：直读包内 altform-unplated 高清透明 PNG，彻底去掉开始菜单磁贴底板 =====
        private static ImageSource TryLoadUnplatedPackageIcon(string shellPath, int targetPx, double dpiScale)
        {
            try
            {
                if (string.IsNullOrEmpty(shellPath)) return null;
                string p = shellPath;
                if (p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) p = p.Substring(6).Trim();
                int idx = p.IndexOf("AppsFolder", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return null;
                string aumid = p.Substring(idx + "AppsFolder".Length).TrimStart('\\', '/');
                if (string.IsNullOrEmpty(aumid)) return null;
                int bang = aumid.IndexOf('!');
                if (bang <= 0 || bang >= aumid.Length - 1) return null;
                string family = aumid.Substring(0, bang);
                string appId = aumid.Substring(bang + 1);
                string root = FindPackageRootFolder(family);
                if (string.IsNullOrEmpty(root)) { IconTrace("UNPLATED no package root for " + family); return null; }
                string manifest = Path.Combine(root, "AppxManifest.xml");
                if (!File.Exists(manifest)) { IconTrace("UNPLATED no manifest " + manifest); return null; }
                string logoRel = ReadManifestLogo(manifest, appId);
                if (string.IsNullOrEmpty(logoRel)) { IconTrace("UNPLATED no logo in manifest"); return null; }
                logoRel = logoRel.Replace('/', '\\');
                string logoDir = root;
                string relDir = Path.GetDirectoryName(logoRel);
                if (!string.IsNullOrEmpty(relDir)) logoDir = Path.Combine(root, relDir);
                string baseName = Path.GetFileNameWithoutExtension(logoRel);
                if (!Directory.Exists(logoDir)) logoDir = root;
                string chosen = PickBestLogoPng(logoDir, baseName);
                if (string.IsNullOrEmpty(chosen)) { IconTrace("UNPLATED no png for " + baseName + " @ " + logoDir); return null; }
                BitmapImage bi = new BitmapImage();
                using (FileStream fs = new FileStream(chosen, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = fs;
                    bi.EndInit();
                }
                bi.Freeze();
                IconTrace("UNPLATED hit " + chosen + " " + bi.PixelWidth + "x" + bi.PixelHeight + " targetPx=" + targetPx);
                Bitmap raw = BitmapSourceToBitmap(bi);
                if (raw == null) return bi;
                using (raw)
                {
                    using (Bitmap crisp = ResizeSinglePass(raw, targetPx, 0, false))
                        return BitmapToImageSource(crisp, dpiScale);
                }
            }
            catch (Exception ex) { IconTrace("UNPLATED EX " + ex.GetType().Name + ":" + ex.Message); return null; }
        }

        private static string FindPackageRootFolder(string family)
        {
            if (string.IsNullOrEmpty(family)) return null;
            int lastUs = family.LastIndexOf('_');
            string namePrefix = lastUs > 0 ? family.Substring(0, lastUs) : family;
            string publisher = lastUs > 0 ? family.Substring(lastUs + 1) : "";
            string repo = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            try
            {
                using (RegistryKey baseKey = Registry.CurrentUser.OpenSubKey(repo))
                {
                    if (baseKey == null) return null;
                    string[] subs = baseKey.GetSubKeyNames();
                    for (int i = 0; i < subs.Length; i++)
                    {
                        string sub = subs[i];
                        bool nameOk = sub.StartsWith(namePrefix + "_", StringComparison.OrdinalIgnoreCase)
                            && (publisher.Length == 0 || sub.IndexOf(publisher, StringComparison.OrdinalIgnoreCase) >= 0);
                        string fam = null; string root = null;
                        using (RegistryKey k = baseKey.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            object famObj = k.GetValue("PackageFamilyName");
                            if (famObj != null) fam = famObj.ToString();
                            object rootObj = k.GetValue("PackageRootFolder");
                            if (rootObj != null) root = rootObj.ToString();
                        }
                        if (string.IsNullOrEmpty(root)) continue;
                        bool famOk = !string.IsNullOrEmpty(fam) ? string.Equals(fam, family, StringComparison.OrdinalIgnoreCase) : nameOk;
                        if (famOk && Directory.Exists(root)) return root;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string ReadManifestLogo(string manifestPath, string appId)
        {
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(manifestPath);
                XmlNodeList all = doc.GetElementsByTagName("*");
                XmlElement firstApp = null; XmlElement chosen = null;
                for (int i = 0; i < all.Count; i++)
                {
                    XmlElement e = all[i] as XmlElement;
                    if (e == null) continue;
                    if (!string.Equals(e.LocalName, "Application", StringComparison.OrdinalIgnoreCase)) continue;
                    if (firstApp == null) firstApp = e;
                    if (string.Equals(GetXmlAttr(e, "Id"), appId, StringComparison.OrdinalIgnoreCase)) { chosen = e; break; }
                }
                if (chosen == null) chosen = firstApp;
                if (chosen == null) return null;
                XmlElement ve = FindFirstByLocalName(chosen, "VisualElements");
                if (ve == null) return null;
                string logo = GetXmlAttr(ve, "Square44x44Logo");
                if (string.IsNullOrEmpty(logo)) logo = GetXmlAttr(ve, "Square150x150Logo");
                if (string.IsNullOrEmpty(logo)) logo = GetXmlAttr(ve, "Square71x71Logo");
                if (string.IsNullOrEmpty(logo)) logo = GetXmlAttr(ve, "Square310x310Logo");
                if (string.IsNullOrEmpty(logo)) logo = GetXmlAttr(ve, "Logo");
                return string.IsNullOrEmpty(logo) ? null : logo;
            }
            catch { return null; }
        }

        private static XmlElement FindFirstByLocalName(XmlNode root, string localName)
        {
            if (root == null) return null;
            XmlElement el = root as XmlElement;
            if (el != null && string.Equals(el.LocalName, localName, StringComparison.OrdinalIgnoreCase)) return el;
            foreach (XmlNode c in root.ChildNodes)
            {
                XmlElement r = FindFirstByLocalName(c, localName);
                if (r != null) return r;
            }
            return null;
        }

        private static string GetXmlAttr(XmlElement e, string localName)
        {
            if (e == null) return "";
            string v = e.GetAttribute(localName);
            if (!string.IsNullOrEmpty(v)) return v;
            if (e.Attributes != null)
            {
                foreach (XmlAttribute a in e.Attributes)
                {
                    if (string.Equals(a.LocalName, localName, StringComparison.OrdinalIgnoreCase)) return a.Value;
                }
            }
            return "";
        }

        private static string PickBestLogoPng(string dir, string baseName)
        {
            try
            {
                if (!Directory.Exists(dir) || string.IsNullOrEmpty(baseName)) return null;
                string[] files = Directory.GetFiles(dir, "*.png");
                List<string> unplated = new List<string>();
                List<string> others = new List<string>();
                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    string fn = Path.GetFileNameWithoutExtension(f);
                    if (!(string.Equals(fn, baseName, StringComparison.OrdinalIgnoreCase) || fn.StartsWith(baseName + ".", StringComparison.OrdinalIgnoreCase))) continue;
                    string low = fn.ToLowerInvariant();
                    bool isUnplated = low.IndexOf("altform-unplated", StringComparison.Ordinal) >= 0;
                    if (isUnplated && low.IndexOf("contrast", StringComparison.Ordinal) >= 0) isUnplated = false;
                    if (isUnplated && low.IndexOf("lightunplated", StringComparison.Ordinal) >= 0) isUnplated = false;
                    if (isUnplated) unplated.Add(f); else others.Add(f);
                }
                List<string> pool = unplated.Count > 0 ? unplated : others;
                if (pool.Count == 0) return null;
                string best = null; double bestScore = -1.0;
                for (int i = 0; i < pool.Count; i++)
                {
                    string f = pool[i];
                    string fn = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    double score = ExtractTargetSizeNum(fn);
                    if (score <= 0) score = GuessScaleScore(fn);
                    try { score += new FileInfo(f).Length / 1000000.0; } catch { }
                    if (score > bestScore) { bestScore = score; best = f; }
                }
                return best;
            }
            catch { return null; }
        }

        private static double ExtractTargetSizeNum(string fnLower)
        {
            int idx = fnLower.IndexOf("targetsize-", StringComparison.Ordinal);
            if (idx < 0) return 0;
            int j = idx + "targetsize-".Length;
            int start = j;
            while (j < fnLower.Length && fnLower[j] >= '0' && fnLower[j] <= '9') j++;
            if (j <= start) return 0;
            double v;
            if (double.TryParse(fnLower.Substring(start, j - start), out v)) return v;
            return 0;
        }

        private static double GuessScaleScore(string fnLower)
        {
            string[] scales = new string[] { "scale-400", "scale-200", "scale-150", "scale-125", "scale-100", "scale-80", "scale-50" };
            double[] score = new double[] { 400, 200, 150, 125, 100, 80, 50 };
            for (int i = 0; i < scales.Length; i++) { if (fnLower.IndexOf(scales[i], StringComparison.Ordinal) >= 0) return score[i]; }
            return 0;
        }

        private static Bitmap BitmapSourceToBitmap(BitmapSource src)
        {
            if (src == null) return null;
            try
            {
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth; int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return null;
                Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { bgra.CopyPixels(Int32Rect.Empty, bd.Scan0, bd.Stride * h, bd.Stride); }
                finally { bmp.UnlockBits(bd); }
                return bmp;
            }
            catch { return null; }
        }

        private static Bitmap RemoveTilePlate(Bitmap src)
        {
            if (src == null) return null;
            int w = src.Width; int h = src.Height;
            Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp)) { g.DrawImageUnscaled(src, 0, 0); }
            if (w < 8 || h < 8) return bmp;
            BitmapData bd = null;
            try
            {
                bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                int stride = bd.Stride; int bytes = stride * h;
                byte[] buf = new byte[bytes];
                Marshal.Copy(bd.Scan0, buf, 0, bytes);
                int b0 = buf[0]; int g0 = buf[1]; int r0 = buf[2]; int a0 = buf[3];
                if (a0 < 240) { bmp.UnlockBits(bd); bd = null; return bmp; }
                int[] cxs = new int[] { 0, w - 1, 0, w - 1 };
                int[] cys = new int[] { 0, 0, h - 1, h - 1 };
                bool plateOk = true;
                for (int i = 1; i < 4; i++)
                {
                    int off = cys[i] * stride + cxs[i] * 4;
                    if (buf[off + 3] < 240 || Math.Abs(buf[off] - b0) > 8 || Math.Abs(buf[off + 1] - g0) > 8 || Math.Abs(buf[off + 2] - r0) > 8) { plateOk = false; break; }
                }
                if (!plateOk) { bmp.UnlockBits(bd); bd = null; return bmp; }
                bool[] visited = new bool[w * h];
                int[] queue = new int[w * h];
                int qt = 0;
                for (int x = 0; x < w; x++) { qt = FloodSeed(buf, stride, w, h, x, 0, b0, g0, r0, visited, queue, qt); qt = FloodSeed(buf, stride, w, h, x, h - 1, b0, g0, r0, visited, queue, qt); }
                for (int y = 0; y < h; y++) { qt = FloodSeed(buf, stride, w, h, 0, y, b0, g0, r0, visited, queue, qt); qt = FloodSeed(buf, stride, w, h, w - 1, y, b0, g0, r0, visited, queue, qt); }
                int qh = 0;
                while (qh < qt)
                {
                    int idx2 = queue[qh++]; int px = idx2 % w; int py = idx2 / w;
                    qt = FloodSeed(buf, stride, w, h, px - 1, py, b0, g0, r0, visited, queue, qt);
                    qt = FloodSeed(buf, stride, w, h, px + 1, py, b0, g0, r0, visited, queue, qt);
                    qt = FloodSeed(buf, stride, w, h, px, py - 1, b0, g0, r0, visited, queue, qt);
                    qt = FloodSeed(buf, stride, w, h, px, py + 1, b0, g0, r0, visited, queue, qt);
                }
                for (int i = 0; i < w * h; i++)
                {
                    if (visited[i]) { int yy = i / w; int xx = i - yy * w; buf[yy * stride + xx * 4 + 3] = 0; }
                }
                Marshal.Copy(buf, 0, bd.Scan0, bytes);
                bmp.UnlockBits(bd); bd = null;
                return bmp;
            }
            catch { if (bd != null) { try { bmp.UnlockBits(bd); } catch { } } return bmp; }
        }

        private static int FloodSeed(byte[] buf, int stride, int w, int h, int x, int y, int b0, int g0, int r0, bool[] visited, int[] queue, int qt)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return qt;
            int i = y * w + x;
            if (visited[i]) return qt;
            int off = y * stride + x * 4;
            bool transparent = buf[off + 3] < 1;
            bool match = Math.Abs(buf[off] - b0) <= 12 && Math.Abs(buf[off + 1] - g0) <= 12 && Math.Abs(buf[off + 2] - r0) <= 12;
            if (!transparent && !match) return qt;
            visited[i] = true; queue[qt] = i;
            return qt + 1;
        }

        private static Bitmap HIconToArgbBitmap(IntPtr hIcon)
        {
            try
            {
                BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return null;

                Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    bgra.CopyPixels(Int32Rect.Empty, bd.Scan0, bd.Stride * h, bd.Stride);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Single-pass pixel-sharp normalization directly to exact device pixels (targetPx x targetPx):
        /// - Extracts tight opaque bounds (fixes Win10 SHIL_JUMBO small-icon-in-corner bug).
        /// - If source icon is already close to or smaller than targetPx, copies 1:1 without blurry upscaling!
        /// - If source icon is larger (e.g. 256x256), performs ONE single high-quality bicubic pass to targetPx.
        /// </summary>
        private static Bitmap ResizeSinglePass(Bitmap src, int targetPx, int padding, bool roundCorners)
        {
            Rectangle bounds = GetOpaqueBounds(src);
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                bounds = new Rectangle(0, 0, src.Width, src.Height);
            }

            int usable = Math.Max(16, targetPx - padding * 2);
            double scale = Math.Min((double)usable / bounds.Width, (double)usable / bounds.Height);

            // Never upscale native 32px/48px icons excessively into blurry mush!
            // Allow at most 1.0x if icon is already >= 75% of targetPx (1:1 pixel crisp!), or max 1.25x for tiny icons.
            if (scale > 1.0)
            {
                if (Math.Max(bounds.Width, bounds.Height) >= (int)(usable * 0.72))
                    scale = 1.0;
                else if (scale > 1.35)
                    scale = 1.35;
            }

            int drawW = Math.Max(1, (int)Math.Round(bounds.Width * scale));
            int drawH = Math.Max(1, (int)Math.Round(bounds.Height * scale));
            int drawX = (targetPx - drawW) / 2;
            int drawY = (targetPx - drawH) / 2;

            Bitmap dst = new Bitmap(targetPx, targetPx, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(System.Drawing.Color.Transparent);

                if (drawW == bounds.Width && drawH == bounds.Height && !roundCorners)
                {
                    // Exact 1:1 pixel blit — zero resampling loss!
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.None;
                    g.DrawImage(src, new Rectangle(drawX, drawY, drawW, drawH), bounds, GraphicsUnit.Pixel);
                }
                else
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;

                    if (roundCorners)
                    {
                        using (GraphicsPath clip = CreateRoundRect(new Rectangle(drawX, drawY, drawW, drawH), Math.Max(6, targetPx / 5)))
                        {
                            g.SetClip(clip);
                            g.DrawImage(src, new Rectangle(drawX, drawY, drawW, drawH), bounds, GraphicsUnit.Pixel);
                            g.ResetClip();
                        }
                    }
                    else
                    {
                        g.DrawImage(src, new Rectangle(drawX, drawY, drawW, drawH), bounds, GraphicsUnit.Pixel);
                    }
                }
            }
            return dst;
        }

        private static Rectangle GetOpaqueBounds(Bitmap bmp)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            int minX = w, minY = h, maxX = -1, maxY = -1;

            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int byteCount = Math.Abs(bd.Stride) * h;
                byte[] pixels = new byte[byteCount];
                Marshal.Copy(bd.Scan0, pixels, 0, byteCount);

                for (int y = 0; y < h; y++)
                {
                    int row = y * bd.Stride;
                    for (int x = 0; x < w; x++)
                    {
                        byte alpha = pixels[row + x * 4 + 3];
                        if (alpha > 10)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            if (maxX < minX || maxY < minY)
                return Rectangle.Empty;

            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        private static ImageSource BitmapToImageSource(Bitmap bmp, double dpiScale)
        {
            double dpi = 96.0 * dpiScale;
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                BitmapSource src = BitmapSource.Create(
                    bmp.Width,
                    bmp.Height,
                    dpi,
                    dpi,
                    PixelFormats.Bgra32,
                    null,
                    bd.Scan0,
                    bd.Stride * bmp.Height,
                    bd.Stride);
                src.Freeze();
                return src;
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static GraphicsPath CreateRoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
