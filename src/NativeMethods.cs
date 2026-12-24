using System;
using System.Runtime.InteropServices;

namespace DeskBox
{
    internal static class NativeMethods
    {
        // Window Styles & Messages
        public const int GWL_EXSTYLE = -20;
        public const int GWLP_HWNDPARENT = -8;

        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_ACTIVATE = 1;
        public const int MA_NOACTIVATE = 3;

        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WM_GETMINMAXINFO = 0x0024;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_COMMAND = 0x0111;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;
        public const int SC_CLOSE = 0xF060;
        public const int WM_MOVING = 0x0216;
        public const int WM_ENTERSIZEMOVE = 0x0231;

        public const uint GW_HWNDNEXT = 2;
        public const uint GW_HWNDPREV = 3;
        public const int SW_HIDE = 0;
        public const int SW_SHOWNOACTIVATE = 4;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
        public const int WM_EXITSIZEMOVE = 0x0232;
        public const int WM_DROPFILES = 0x0233;
        public const int WM_DWMCOMPOSITIONCHANGED = 0x031E;
        public const int WM_LBUTTONDOWN = 0x0201;
        public const int WH_MOUSE_LL = 14;
        public const int LVM_GETSELECTEDCOUNT = 0x1032;

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT Point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetDoubleClickTime();

        /// <summary>
        /// Returns true if the screen point hits the Windows desktop surface (SysListView32 / SHELLDLL_DefView / WorkerW / Progman),
        /// NOT any application window, taskbar, or DeskBox card.
        /// </summary>
        public static bool IsPointOnDesktopSurface(POINT pt, out bool hitVisibleListView)
        {
            hitVisibleListView = false;
            IntPtr hwnd = WindowFromPoint(pt);
            if (hwnd == IntPtr.Zero) return false;

            IntPtr defView = FindShellDefView();
            IntPtr listView = FindDesktopListView();
            IntPtr desktopHost = FindDesktopHostWindow();

            if (listView != IntPtr.Zero && hwnd == listView)
            {
                hitVisibleListView = IsWindowVisible(listView);
                return true;
            }
            if (defView != IntPtr.Zero && (hwnd == defView || GetParent(hwnd) == defView))
            {
                return true;
            }
            if (desktopHost != IntPtr.Zero && hwnd == desktopHost)
            {
                return true;
            }
            return IsDesktopWindow(hwnd);
        }

        public static int GetDesktopSelectedIconCount()
        {
            IntPtr listView = FindDesktopListView();
            if (listView == IntPtr.Zero || !IsWindowVisible(listView)) return 0;
            return SendMessage(listView, LVM_GETSELECTEDCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
        }

        public const int HTCAPTION = 2;
        public const int HTLEFT = 10;
        public const int HTRIGHT = 11;
        public const int HTTOP = 12;
        public const int HTTOPLEFT = 13;
        public const int HTTOPRIGHT = 14;
        public const int HTBOTTOM = 15;
        public const int HTBOTTOMLEFT = 16;
        public const int HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        public static readonly IntPtr HWND_TOP = new IntPtr(0);
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        // Hotkey modifiers
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        // Win10 Acrylic / Blur Behind
        public enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
            ACCENT_INVALID_STATE = 5
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public AccentState AccentState;
            public int AccentFlags;
            public uint GradientColor; // AABBGGRR
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        public const int WCA_ACCENT_POLICY = 19;

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        public const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        public const int DWMWA_DISALLOW_PEEK = 11;
        public const int DWMWA_EXCLUDED_FROM_PEEK = 12;
        public const int DWMWA_CLOAKED = 14;

        public static void ConfigureDesktopWidgetDwm(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            int yes = 1;
            int size = Marshal.SizeOf(typeof(int));
            DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref yes, size);
            DwmSetWindowAttribute(hwnd, DWMWA_DISALLOW_PEEK, ref yes, size);
            DwmSetWindowAttribute(hwnd, DWMWA_EXCLUDED_FROM_PEEK, ref yes, size);
        }

        public static bool IsWindowCloaked(IntPtr hwnd)
        {
            int cloaked = 0;
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, Marshal.SizeOf(typeof(int))) == 0)
            {
                return cloaked != 0;
            }
            return false;
        }

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("user32.dll")]
        public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
        private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        public static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8)
                return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
            return SetWindowLong32(hWnd, nIndex, dwNewLong);
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        /// <summary>
        /// Returns true if candidateAbove appears ABOVE targetBelow in the Windows Z-order.
        /// Used to detect when Win+D raises WorkerW/Progman above our fences.
        /// </summary>
        public static bool IsWindowAbove(IntPtr candidateAbove, IntPtr targetBelow)
        {
            if (candidateAbove == IntPtr.Zero || targetBelow == IntPtr.Zero) return false;
            IntPtr cur = GetWindow(targetBelow, GW_HWNDPREV);
            int guard = 0;
            while (cur != IntPtr.Zero && guard < 400)
            {
                if (cur == candidateAbove) return true;
                cur = GetWindow(cur, GW_HWNDPREV);
                guard++;
            }
            return false;
        }

        /// <summary>
        /// Finds the HWND to pass as hwndInsertAfter in SetWindowPos so that our fence sits
        /// IMMEDIATELY ABOVE the desktop host (WorkerW/Progman) and BELOW all other normal apps.
        /// If the desktop host itself was raised to the top (e.g. Win+D), returns HWND_TOP.
        /// </summary>
        public static IntPtr GetInsertAfterJustAboveDesktop(IntPtr desktopHost, System.Collections.Generic.HashSet<IntPtr> ownFenceHwnds)
        {
            if (desktopHost == IntPtr.Zero) return HWND_BOTTOM;

            IntPtr prev = GetWindow(desktopHost, GW_HWNDPREV);
            int guard = 0;
            while (prev != IntPtr.Zero && guard < 400)
            {
                bool isOwn = (ownFenceHwnds != null && ownFenceHwnds.Contains(prev));
                if (!isOwn && IsWindowVisible(prev) && !IsIconic(prev) && !IsWindowCloaked(prev))
                {
                    // Skip topmost windows (WS_EX_TOPMOST = 0x8) and tool/shell helper windows (WS_EX_TOOLWINDOW = 0x80)
                    int ex = GetWindowLong(prev, GWL_EXSTYLE);
                    if ((ex & 0x00000008) == 0 && (ex & WS_EX_TOOLWINDOW) == 0)
                    {
                        return prev;
                    }
                }
                prev = GetWindow(prev, GW_HWNDPREV);
                guard++;
            }

            // Nothing normal is above the desktop host (e.g. Win+D Show Desktop is active!) -> place right on top!
            return HWND_TOP;
        }

        /// <summary>
        /// Returns true if any normal, visible, non-minimized application window sits BELOW hwnd in Z-order.
        /// Used as a lightweight self-healing check so fences & sticky notes NEVER cover normal apps.
        /// </summary>
        public static bool HasNormalWindowBelow(IntPtr hwnd, System.Collections.Generic.HashSet<IntPtr> ownFenceHwnds)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr desktopHost = FindDesktopHostWindow();
            IntPtr next = GetWindow(hwnd, GW_HWNDNEXT);
            int guard = 0;
            while (next != IntPtr.Zero && next != desktopHost && guard < 400)
            {
                bool isOwn = (ownFenceHwnds != null && ownFenceHwnds.Contains(next));
                if (!isOwn && !IsDesktopWindow(next) && IsWindowVisible(next) && !IsIconic(next) && !IsWindowCloaked(next))
                {
                    int ex = GetWindowLong(next, GWL_EXSTYLE);
                    if ((ex & 0x00000008) == 0 && (ex & WS_EX_TOOLWINDOW) == 0)
                    {
                        return true;
                    }
                }
                next = GetWindow(next, GW_HWNDNEXT);
                guard++;
            }
            return false;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("shell32.dll")]
        public static extern void DragAcceptFiles(IntPtr hwnd, bool fAccept);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint DragQueryFile(IntPtr hDrop, uint iFile, System.Text.StringBuilder lpszFile, uint cch);

        [DllImport("shell32.dll")]
        public static extern void DragFinish(IntPtr hDrop);

        public static bool IsDesktopWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
            GetClassName(hwnd, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls == "Progman") return true;
            if (cls == "WorkerW")
            {
                return FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;
            }
            return false;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint PrivateExtractIcons(
            string lpszFile,
            int nIconIndex,
            int cxIcon,
            int cyIcon,
            IntPtr[] phicon,
            uint[] piconid,
            uint nIcons,
            uint flags);

        // Shell Icon Extraction
        public const uint SHGFI_PIDL = 0x000000008;
        public const uint SHGFI_ICON = 0x000000100;
        public const uint SHGFI_SYSICONINDEX = 0x000004000;
        public const uint SHGFI_LARGEICON = 0x000000000;
        public const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
        public const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

        public const uint SIGDN_NORMALDISPLAY = 0x00000000;
        public const uint SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;
        public const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;

        public const int SHIL_LARGE = 0x0;       // 32x32
        public const int SHIL_EXTRALARGE = 0x2;  // 48x48
        public const int SHIL_JUMBO = 0x4;       // 256x256
        public const int ILD_TRANSPARENT = 0x00000001;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetFileInfoW")]
        public static extern IntPtr SHGetFileInfoPidl(IntPtr pidl, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdnName, out IntPtr ppszName);

        [DllImport("shell32.dll")]
        public static extern IntPtr ILCombine(IntPtr pidl1, IntPtr pidl2);

        [DllImport("shell32.dll")]
        public static extern void ILFree(IntPtr pidl);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        public const uint SIID_RECYCLER = 31;
        public const uint SIID_RECYCLERFULL = 32;
        public const uint SHGSI_SYSICONINDEX = 0x000004000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHSTOCKICONINFO
        {
            public uint cbSize;
            public IntPtr hIcon;
            public int iSysImageIndex;
            public int iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szPath;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref SHSTOCKICONINFO psii);

        public static bool IsRecycleBinPath(string path)
        {
            return !string.IsNullOrEmpty(path) && path.ToUpperInvariant().Contains("645FF040-5081-101B-9F08-00AA002F954E");
        }

        public static long GetRecycleBinItemCount()
        {
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                if (SHQueryRecycleBin(null, ref info) == 0)
                {
                    return info.i64NumItems;
                }
            }
            catch { }
            return 0;
        }

        [DllImport("shell32.dll", EntryPoint = "#727")]
        public static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [ComImport]
        [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IImageList
        {
            int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            int SetOverlayImage(int iImage, int iOverlay);
            int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            int Draw(IntPtr pimldp);
            int Remove(int i);
            int GetIcon(int i, int flags, out IntPtr picon);
        }

        /// <summary>
        /// Finds the desktop window hosting SHELLDLL_DefView (Progman or WorkerW).
        /// Setting a fence window's owner to this HWND allows it to survive Win+D (Show Desktop).
        /// </summary>
        public static IntPtr FindDesktopHostWindow()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero)
                    return progman;
            }

            IntPtr workerW = IntPtr.Zero;
            while ((workerW = FindWindowEx(IntPtr.Zero, workerW, "WorkerW", null)) != IntPtr.Zero)
            {
                IntPtr defView = FindWindowEx(workerW, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero)
                    return workerW;
            }

            return progman;
        }

        public static IntPtr FindShellDefView()
        {
            IntPtr host = FindDesktopHostWindow();
            if (host == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null);
        }

        public static IntPtr FindDesktopListView()
        {
            IntPtr defView = FindShellDefView();
            if (defView == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        }

        public static bool IsRegistryHideIconsSet()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("HideIcons");
                        if (val != null) return Convert.ToInt32(val) != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool AreNativeDesktopIconsVisible()
        {
            IntPtr listView = FindDesktopListView();
            if (listView != IntPtr.Zero)
            {
                return IsWindowVisible(listView);
            }
            return !IsRegistryHideIconsSet();
        }

        /// <summary>
        /// Softly hides/shows Windows' desktop SysListView32 window WITHOUT permanently setting
        /// Explorer's HideIcons=1 registry flag (matching ClearDesk's safe lifecycle):
        /// - On reboot, Windows naturally shows original desktop icons until DeskBox launches and hides them.
        /// - On DeskBox exit (or uninstall/crash), original desktop icons always come back cleanly.
        /// </summary>
        public static bool SetNativeDesktopIconsVisible(bool visible)
        {
            IntPtr defView = FindShellDefView();
            if (defView == IntPtr.Zero) return false;

            IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
            if (listView == IntPtr.Zero) return false;

            // Ensure Windows' persistent HideIcons registry setting stays 0 so reboot never loses icons
            if (IsRegistryHideIconsSet())
            {
                SendMessage(defView, WM_COMMAND, new IntPtr(0x7402), IntPtr.Zero);
            }

            ShowWindow(listView, visible ? SW_SHOW : SW_HIDE);
            return true;
        }

        public static bool ToggleNativeDesktopIcons()
        {
            IntPtr defView = FindShellDefView();
            if (defView == IntPtr.Zero) return false;
            SendMessage(defView, WM_COMMAND, new IntPtr(0x7402), IntPtr.Zero);
            return true;
        }

        public static void ApplyAcrylicBlur(IntPtr hwnd, AccentState state, uint abgrColor)
        {
            if (hwnd == IntPtr.Zero) return;
            AccentPolicy accent = new AccentPolicy();
            accent.AccentState = state;
            accent.AccentFlags = (state == AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND) ? 2 : 0;
            accent.GradientColor = abgrColor;
            accent.AnimationId = 0;

            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = WCA_ACCENT_POLICY;
                data.SizeOfData = size;
                data.Data = ptr;
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public static void ExtendGlassFrame(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            MARGINS m = new MARGINS();
            m.cxLeftWidth = -1;
            m.cxRightWidth = -1;
            m.cyTopHeight = -1;
            m.cyBottomHeight = -1;
            DwmExtendFrameIntoClientArea(hwnd, ref m);
        }

        public static void ApplyRoundedRegion(IntPtr hwnd, int pixelWidth, int pixelHeight, int radiusPx)
        {
            if (hwnd == IntPtr.Zero || pixelWidth <= 0 || pixelHeight <= 0) return;
            IntPtr rgn = CreateRoundRectRgn(0, 0, pixelWidth + 1, pixelHeight + 1, radiusPx * 2, radiusPx * 2);
            if (rgn != IntPtr.Zero)
            {
                // SetWindowRgn takes ownership of rgn on success
                if (SetWindowRgn(hwnd, rgn, true) == 0)
                {
                    DeleteObject(rgn);
                }
            }
        }

        public static void ClearWindowRegion(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            SetWindowRgn(hwnd, IntPtr.Zero, true);
        }

        public static uint ToAbgr(byte a, byte r, byte g, byte b)
        {
            return ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
        }
    }
}
