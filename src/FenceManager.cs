using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace DeskBox
{
    public class FenceManager : IDisposable
    {
        private const int HOTKEY_TOGGLE_HIDE = 9001;
        private const int HOTKEY_QUICK_PEEK = 9002;
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegName = "DeskBox";

        public AppConfig Config { get; private set; }

        private readonly Dictionary<string, FenceWindow> _windows = new Dictionary<string, FenceWindow>();
        private readonly DispatcherTimer _saveDebounce;
        private readonly DispatcherTimer _desktopZOrderTimer;
        private WinForms.NotifyIcon _trayIcon;
        private System.Windows.Controls.ContextMenu _activeTrayMenu;
        private Window _hotkeyHostWindow;
        private IntPtr _hotkeyHwnd = IntPtr.Zero;
        private AlignmentOverlay _alignmentOverlay;
        private SettingsWindow _settingsWindow;
        private bool _isPeeking = false;
        private bool _disposed = false;
        private bool? _lastRecycleBinFull = null;
        private int _recycleCheckCounter = 0;

        // Global low-level mouse hook for blank-desktop double-click toggle (when all icon boxes are unlocked)
        private IntPtr _mouseHookHandle = IntPtr.Zero;
        private NativeMethods.LowLevelMouseProc _mouseHookProc;
        private int _lastDeskClickTick = 0;
        private NativeMethods.POINT _lastDeskClickPt;

        public FenceManager()
        {
            _saveDebounce = new DispatcherTimer();
            _saveDebounce.Interval = TimeSpan.FromMilliseconds(350);
            _saveDebounce.Tick += delegate
            {
                _saveDebounce.Stop();
                ConfigStore.Save(Config);
            };

            // Passive desktop-owner monitor (only re-binds if explorer.exe restarts or WorkerW changes;
            // does NOT interfere with normal Win+D transitions so there is ZERO flash).
            _desktopZOrderTimer = new DispatcherTimer();
            _desktopZOrderTimer.Interval = TimeSpan.FromMilliseconds(500);
            _desktopZOrderTimer.Tick += OnDesktopZOrderTick;
        }

        public IntPtr GetInsertAfterAboveDesktop()
        {
            IntPtr desktopHost = NativeMethods.FindDesktopHostWindow();
            if (desktopHost == IntPtr.Zero) return NativeMethods.HWND_BOTTOM;

            HashSet<IntPtr> ownHwnds = new HashSet<IntPtr>();
            foreach (FenceWindow w in _windows.Values)
            {
                if (w.WindowHandle != IntPtr.Zero) ownHwnds.Add(w.WindowHandle);
            }
            return NativeMethods.GetInsertAfterJustAboveDesktop(desktopHost, ownHwnds);
        }

        private void OnDesktopZOrderTick(object sender, EventArgs e)
        {
            if (Config == null || Config.AllHidden || _isPeeking) return;

            IntPtr defView = NativeMethods.FindShellDefView();
            IntPtr owner = (defView != IntPtr.Zero) ? defView : NativeMethods.FindDesktopHostWindow();
            if (owner == IntPtr.Zero) return;

            HashSet<IntPtr> ownHwnds = new HashSet<IntPtr>();
            foreach (FenceWindow w in _windows.Values)
            {
                if (w.WindowHandle != IntPtr.Zero) ownHwnds.Add(w.WindowHandle);
            }

            foreach (FenceWindow win in _windows.Values)
            {
                if (win.Visibility != Visibility.Visible || win.WindowHandle == IntPtr.Zero) continue;

                if (win.AttachedDesktopOwner != owner)
                {
                    win.AttachToDesktopOwner(owner);
                    win.SendToDesktopBottom();
                }

                if (NativeMethods.IsIconic(win.WindowHandle))
                {
                    win.EnsureVisibleAboveDesktop();
                }
                else if (NativeMethods.HasNormalWindowBelow(win.WindowHandle, ownHwnds))
                {
                    win.SendToDesktopBottom();
                }
            }

            // Re-apply soft desktop icon hide if explorer.exe restarted while DeskBox is running
            if (Config.HideNativeDesktopIcons && !Config.AllHidden && NativeMethods.AreNativeDesktopIconsVisible())
            {
                NativeMethods.SetNativeDesktopIconsVisible(false);
            }

            // Live Recycle Bin full/empty icon sync (~every 1.0s, <0.2ms overhead)
            _recycleCheckCounter++;
            if (_recycleCheckCounter >= 2)
            {
                _recycleCheckCounter = 0;
                CheckAndSyncRecycleBinState();
            }
        }

        private void CheckAndSyncRecycleBinState()
        {
            bool anyBin = false;
            foreach (FenceWindow win in _windows.Values)
            {
                if (!win.Model.IsNote && !win.Model.IsMonitor && !win.Model.IsFolderPortal && win.Model.Items != null)
                {
                    if (win.Model.Items.Any(delegate(FenceItemModel it) { return NativeMethods.IsRecycleBinPath(it.Path); }))
                    {
                        anyBin = true;
                        break;
                    }
                }
            }
            if (!anyBin) return;

            bool isFull = NativeMethods.GetRecycleBinItemCount() > 0;
            if (_lastRecycleBinFull.HasValue && _lastRecycleBinFull.Value == isFull) return;
            _lastRecycleBinFull = isFull;
            RefreshRecycleBinIcons();
        }

        public void RefreshRecycleBinIcons()
        {
            _lastRecycleBinFull = NativeMethods.GetRecycleBinItemCount() > 0;
            foreach (FenceWindow win in _windows.Values)
            {
                if (!win.Model.IsNote && !win.Model.IsMonitor && !win.Model.IsFolderPortal && win.Model.Items != null)
                {
                    bool hasBin = win.Model.Items.Any(delegate(FenceItemModel it) { return NativeMethods.IsRecycleBinPath(it.Path); });
                    if (hasBin)
                    {
                        win.RefreshItems();
                    }
                }
            }
        }

        public void Start()
        {
            // Briefly boost process priority during cold boot so DeskBox wins CPU scheduling right away
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }

            AppConfig loaded = ConfigStore.Load();
            bool isFirstRun = (loaded == null);
            if (loaded == null)
            {
                Config = new AppConfig();
                Loc.SetLanguage(Config.Language);
                Config.Fences = DesktopImporter.BuildDefaultStarterFences();
                ConfigStore.Save(Config);
            }
            else
            {
                Config = loaded;
                Loc.SetLanguage(Config.Language);
            }

            // 1. FIRST PRIORITY (millisecond #1): hide native desktop icons immediately BEFORE building UI/icons!
            if (!Config.AllHidden && Config.HideNativeDesktopIcons)
            {
                if (!NativeMethods.SetNativeDesktopIconsVisible(false))
                {
                    DispatcherTimer retryHide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
                    int attempts = 0;
                    retryHide.Tick += delegate
                    {
                        attempts++;
                        if (NativeMethods.SetNativeDesktopIconsVisible(false) || attempts >= 60)
                        {
                            retryHide.Stop();
                        }
                    };
                    retryHide.Start();
                }
            }

            // 2. Spawn all glass cards immediately (uses 3ms disk-cached blurred wallpaper)
            foreach (FenceModel model in Config.Fences)
            {
                SpawnFenceWindow(model);
            }

            if (Config.AllHidden)
            {
                SetAllHidden(true, false);
            }

            // 3. Defer non-visual setup (tray icon supersampling, hotkeys, mouse hook) by 1 UI tick
            //    so desktop glass cards paint first with zero startup stutter!
            if (Application.Current != null)
            {
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    SetupTrayIcon();
                    SetupGlobalHotkeys();
                    SetupDesktopDoubleClickHook();
                    SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                    _desktopZOrderTimer.Start();

                    // Restore Normal process priority once startup finishes
                    try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal; } catch { }

                    if (isFirstRun && _trayIcon != null)
                    {
                        _trayIcon.ShowBalloonTip(
                            4500,
                            Loc.T("DeskBox 桌面格子已启动", "DeskBox is running"),
                            Loc.T("已为你生成桌面收纳格子。双击标题栏可卷起折叠，右键右下角托盘图标可新建格子或调整毛玻璃样式。",
                                  "Your desktop glass boxes are ready. Double-click a title bar to roll up, or right-click the tray icon for settings."),
                            WinForms.ToolTipIcon.Info);
                    }
                }));
            }
            else
            {
                SetupTrayIcon();
                SetupGlobalHotkeys();
                SetupDesktopDoubleClickHook();
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                _desktopZOrderTimer.Start();
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Normal; } catch { }
            }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new WinForms.NotifyIcon();
            _trayIcon.Text = "DeskBox";
            _trayIcon.Icon = CreateTrayIcon();
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { ToggleAllHidden(); };
            _trayIcon.MouseUp += delegate(object s, WinForms.MouseEventArgs ev)
            {
                if (ev.Button == WinForms.MouseButtons.Right)
                {
                    if (Application.Current != null)
                    {
                        Application.Current.Dispatcher.BeginInvoke(new Action(ShowFluentTrayMenu));
                    }
                }
            };
        }

        private void ShowFluentTrayMenu()
        {
            if (_activeTrayMenu != null && _activeTrayMenu.IsOpen)
            {
                _activeTrayMenu.IsOpen = false;
            }

            System.Windows.Controls.ContextMenu menu = MenuTheme.CreateFluentMenu(Config.Theme);

            AddTrayItem(menu, Loc.T("打开设置", "Open Settings"), false, null, delegate { ShowSettingsWindow(); });

            System.Windows.Controls.MenuItem newSub = new System.Windows.Controls.MenuItem { Header = Loc.T("新建格子", "New Box") };
            AddTraySubItem(newSub, Loc.T("空白分组格子", "Empty Group Box"), delegate { CreateNewVirtualFence(); });
            AddTraySubItem(newSub, Loc.T("映射本地文件夹...", "Folder Portal..."), delegate { CreateNewPortalFence(); });
            AddTraySubItem(newSub, Loc.T("一键分类桌面图标", "Auto-Organize Desktop Icons"), delegate { RunAutoImportDesktop(true); });
            menu.Items.Add(newSub);

            AddTrayItem(menu, Loc.T("新建桌面便签", "New Sticky Note"), false, null, delegate { CreateNewNoteFence(); });
            bool monitorVisible = IsPerformanceMonitorVisible();
            AddTrayItem(menu,
                monitorVisible ? Loc.T("关闭性能监控", "Close Performance Monitor") : Loc.T("显示性能监控", "Show Performance Monitor"),
                monitorVisible,
                null,
                delegate { SetPerformanceMonitorVisible(!monitorVisible); });

            menu.Items.Add(new System.Windows.Controls.Separator());

            bool nativeIconsVisible = NativeMethods.AreNativeDesktopIconsVisible();
            AddTrayItem(menu, Config.AllHidden ? Loc.T("显示所有格子", "Show All Boxes") : Loc.T("隐藏所有格子", "Hide All Boxes"), false, null, delegate { ToggleAllHidden(); });
            AddTrayItem(menu, nativeIconsVisible ? Loc.T("隐藏桌面原图标", "Hide Desktop Icons") : Loc.T("显示桌面原图标", "Show Desktop Icons"), false, null, delegate { ToggleSystemDesktopIcons(); });
            AddTrayItem(menu, Loc.T("一键整齐排列格子", "Auto-Arrange Boxes"), false, null, delegate { AutoArrangeAllFences(); });
            AddTrayItem(menu, Config.LockLayout ? Loc.T("解锁全部格子", "Unlock All Boxes") : Loc.T("锁定全部格子", "Lock All Boxes"), Config.LockLayout, null, delegate
            {
                SetGlobalLock(!Config.LockLayout);
            });

            menu.Items.Add(new System.Windows.Controls.Separator());
            AddTrayItem(menu, Loc.T("退出 DeskBox", "Exit DeskBox"), false, "Danger", delegate { ShutdownApp(); });

            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            _activeTrayMenu = menu;

            if (_hotkeyHwnd != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(_hotkeyHwnd);
            }
            menu.IsOpen = true;
        }

        private static void AddTrayItem(System.Windows.Controls.ContextMenu menu, string header, bool isChecked, string tag, Action onClick)
        {
            System.Windows.Controls.MenuItem mi = new System.Windows.Controls.MenuItem();
            mi.Header = header;
            mi.IsChecked = isChecked;
            if (!string.IsNullOrEmpty(tag)) mi.Tag = tag;
            mi.Click += delegate { onClick(); };
            menu.Items.Add(mi);
        }

        private static void AddTraySubItem(System.Windows.Controls.MenuItem parent, string header, Action onClick)
        {
            System.Windows.Controls.MenuItem mi = new System.Windows.Controls.MenuItem();
            mi.Header = header;
            mi.Click += delegate { onClick(); };
            parent.Items.Add(mi);
        }

        private void SetupGlobalHotkeys()
        {
            _hotkeyHostWindow = new Window();
            _hotkeyHostWindow.Width = 0;
            _hotkeyHostWindow.Height = 0;
            _hotkeyHostWindow.WindowStyle = WindowStyle.None;
            _hotkeyHostWindow.ShowInTaskbar = false;
            _hotkeyHostWindow.ShowActivated = false;
            _hotkeyHostWindow.Visibility = Visibility.Hidden;

            WindowInteropHelper helper = new WindowInteropHelper(_hotkeyHostWindow);
            _hotkeyHwnd = helper.EnsureHandle();
            HwndSource src = HwndSource.FromHwnd(_hotkeyHwnd);
            if (src != null)
            {
                src.AddHook(HotkeyWndProc);
            }

            NativeMethods.RegisterHotKey(_hotkeyHwnd, HOTKEY_TOGGLE_HIDE, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x48);
            NativeMethods.RegisterHotKey(_hotkeyHwnd, HOTKEY_QUICK_PEEK, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x50);
        }

        private void SetupDesktopDoubleClickHook()
        {
            if (_mouseHookHandle != IntPtr.Zero) return;
            _mouseHookProc = OnLowLevelMouseProc;
            try
            {
                using (Process curProc = Process.GetCurrentProcess())
                using (ProcessModule curMod = curProc.MainModule)
                {
                    IntPtr hMod = NativeMethods.GetModuleHandle(curMod != null ? curMod.ModuleName : null);
                    _mouseHookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseHookProc, hMod, 0);
                }
            }
            catch { }
        }

        private bool AreAllIconBoxesUnlocked()
        {
            if (Config == null) return false;
            if (Config.LockLayout) return false;
            int boxCount = 0;
            foreach (FenceModel m in Config.Fences)
            {
                if (!m.IsNote && !m.IsMonitor)
                {
                    boxCount++;
                    if (m.IsLocked) return false;
                }
            }
            if (boxCount == 0 && Config.Fences.Count > 0)
            {
                foreach (FenceModel m in Config.Fences)
                {
                    if (m.IsLocked) return false;
                }
            }
            return true;
        }

        private IntPtr OnLowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            // Fast-path: ignore mouse move / wheel / right-click immediately (< 1 microsecond)
            if (nCode >= 0 && wParam.ToInt32() == NativeMethods.WM_LBUTTONDOWN)
            {
                try
                {
                    if (AreAllIconBoxesUnlocked())
                    {
                        NativeMethods.MSLLHOOKSTRUCT info = (NativeMethods.MSLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(
                            lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));

                        bool hitVisibleListView;
                        if (NativeMethods.IsPointOnDesktopSurface(info.pt, out hitVisibleListView))
                        {
                            int nowTick = Environment.TickCount;
                            int dblTime = (int)Math.Max(250, Math.Min(700, NativeMethods.GetDoubleClickTime()));
                            int dt = unchecked(nowTick - _lastDeskClickTick);
                            bool nearPrev = Math.Abs(info.pt.x - _lastDeskClickPt.x) <= 6
                                         && Math.Abs(info.pt.y - _lastDeskClickPt.y) <= 6;

                            if (dt > 0 && dt <= dblTime && nearPrev)
                            {
                                _lastDeskClickTick = 0;
                                bool checkSelection = hitVisibleListView;
                                if (Application.Current != null)
                                {
                                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        // Delay 35ms so Explorer finishes processing the click; if a real desktop icon
                                        // is selected (being launched), do NOT trigger desktop toggle!
                                        DispatcherTimer delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                                        delay.Tick += delegate
                                        {
                                            delay.Stop();
                                            if (!AreAllIconBoxesUnlocked()) return;
                                            if (checkSelection && NativeMethods.GetDesktopSelectedIconCount() > 0) return;
                                            ToggleSystemDesktopIcons();
                                        };
                                        delay.Start();
                                    }));
                                }
                            }
                            else
                            {
                                _lastDeskClickTick = nowTick;
                                _lastDeskClickPt = info.pt;
                            }
                        }
                        else
                        {
                            _lastDeskClickTick = 0;
                        }
                    }
                    else
                    {
                        _lastDeskClickTick = 0;
                    }
                }
                catch { }
            }
            return NativeMethods.CallNextHookEx(_mouseHookHandle, nCode, wParam, lParam);
        }

        private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_TOGGLE_HIDE)
                {
                    ToggleAllHidden();
                    handled = true;
                }
                else if (id == HOTKEY_QUICK_PEEK)
                {
                    TogglePeekMode();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private FenceWindow SpawnFenceWindow(FenceModel model)
        {
            FenceWindow win = new FenceWindow(this, model);
            _windows[model.Id] = win;
            if (!Config.AllHidden && !model.IsHidden)
            {
                win.Show();
            }
            return win;
        }

        private System.Windows.Point FindSmartPlacement(double w, double h, bool preferRightSide)
        {
            Rect work = SystemParameters.WorkArea;
            const double gap = 16.0;
            const double margin = 32.0;

            List<Rect> occupied = new List<Rect>();
            foreach (FenceModel f in Config.Fences)
            {
                double fh = f.IsCollapsed ? FenceWindow.CollapsedHeaderHeight : Math.Max(120, f.ExpandedHeight);
                occupied.Add(new Rect(f.Left, f.Top, Math.Max(200, f.Width), fh));
            }

            Func<double, double, bool> isFree = delegate(double x, double y)
            {
                if (x < work.Left + 8 || y < work.Top + 8) return false;
                if (x + w > work.Right - 8 || y + h > work.Bottom - 8) return false;
                Rect cand = new Rect(x - 4, y - 4, w + 8, h + 8);
                foreach (Rect r in occupied)
                {
                    if (cand.IntersectsWith(r)) return false;
                }
                return true;
            };

            List<System.Windows.Point> candidates = new List<System.Windows.Point>();

            if (preferRightSide)
            {
                // For sticky notes, prefer clean top-right area first
                candidates.Add(new System.Windows.Point(Math.Round((work.Right - w - 48) / 8.0) * 8.0, work.Top + 48));
            }

            // Try clean 16px-gap neighbors of existing cards (right first, then below, then left)
            foreach (FenceModel f in Config.Fences)
            {
                double fh = f.IsCollapsed ? FenceWindow.CollapsedHeaderHeight : Math.Max(120, f.ExpandedHeight);
                candidates.Add(new System.Windows.Point(f.Left + f.Width + gap, f.Top));
                candidates.Add(new System.Windows.Point(f.Left, f.Top + fh + gap));
                candidates.Add(new System.Windows.Point(f.Left - w - gap, f.Top));
            }

            foreach (System.Windows.Point pt in candidates)
            {
                if (isFree(pt.X, pt.Y)) return pt;
            }

            // Grid scan across entire work area for any open space
            for (double y = work.Top + margin; y + h <= work.Bottom - margin; y += 48)
            {
                for (double x = work.Left + margin; x + w <= work.Right - margin; x += 48)
                {
                    if (isFree(x, y)) return new System.Windows.Point(x, y);
                }
            }

            // Fallback: center of work area
            return new System.Windows.Point(
                Math.Max(work.Left + 24, work.Left + (work.Width - w) / 2.0),
                Math.Max(work.Top + 24, work.Top + (work.Height - h) / 2.0));
        }

        private void EnsureNewBoxUnlockedWhileKeepingExistingLocked()
        {
            if (Config.LockLayout)
            {
                // Keep all existing icon boxes locked, but release global LockLayout so the newly created box
                // can be freely dragged & resized into position immediately!
                Config.LockLayout = false;
                foreach (FenceModel m in Config.Fences)
                {
                    if (!m.IsNote && !m.IsMonitor) m.IsLocked = true;
                }
            }
        }

        private string GenerateNextBoxTitle()
        {
            int idx = Config.Fences.Count(delegate(FenceModel f) { return !f.IsNote && !f.IsMonitor; }) + 1;
            while (true)
            {
                string candidate = Loc.F("分组 {0}", "Box {0}", idx);
                bool exists = Config.Fences.Any(delegate(FenceModel f)
                {
                    return !f.IsNote && !f.IsMonitor && string.Equals(f.Title, candidate, StringComparison.OrdinalIgnoreCase);
                });
                if (!exists) return candidate;
                idx++;
            }
        }

        public bool IsPerformanceMonitorVisible()
        {
            if (Config == null || Config.Fences == null) return false;
            return Config.Fences.Any(delegate(FenceModel f) { return f.IsMonitor && !f.IsHidden; });
        }

        public void SetAnyWindowInteracting(bool interacting)
        {
            foreach (FenceWindow win in _windows.Values)
            {
                if (win != null && win.Model != null && win.Model.IsMonitor)
                {
                    win.SetMonitorAnimationsPaused(interacting);
                }
            }
        }

        public void SetPerformanceMonitorVisible(bool visible)
        {
            if (Config == null) return;
            List<FenceModel> monitors = Config.Fences.Where(delegate(FenceModel f) { return f.IsMonitor; }).ToList();

            if (visible)
            {
                if (monitors.Count == 0)
                {
                    CreateNewMonitorFence();
                    return;
                }
                FenceModel mon = monitors[0];
                mon.IsHidden = false;
                if (Config.AllHidden) SetAllHidden(false, false);

                FenceWindow win;
                if (_windows.TryGetValue(mon.Id, out win))
                {
                    win.Show();
                    win.SendToDesktopBottom();
                    win.ResumeMonitorIfNeeded();
                }
                else
                {
                    SpawnFenceWindow(mon);
                }
                SaveConfigDebounced();
            }
            else
            {
                foreach (FenceModel mon in monitors)
                {
                    mon.IsHidden = true;
                    FenceWindow win;
                    if (_windows.TryGetValue(mon.Id, out win))
                    {
                        win.PauseMonitorIfNeeded();
                        win.Hide();
                    }
                }
                SaveConfigDebounced();
            }
        }

        public void CreateNewMonitorFence()
        {
            FenceModel refCard = Config.Fences.FirstOrDefault(delegate(FenceModel f) { return f.IsNote; })
                              ?? Config.Fences.FirstOrDefault(delegate(FenceModel f) { return !f.IsMonitor; });
            double monW = (refCard != null) ? Math.Max(340, Math.Min(440, refCard.Width)) : 408;
            double monH = 424;
            System.Windows.Point pos = FindSmartPlacement(monW, monH, true);

            FenceModel model = new FenceModel();
            model.Title = Loc.T("性能监控", "System Monitor");
            model.IsMonitor = true;
            model.IsLocked = false;
            model.MonitorRefreshMs = 1000;
            model.MonitorShowGpu = true;
            model.MonitorShowRam = true;
            model.MonitorShowNet = true;
            model.MonitorShowDisk = true;
            model.Left = pos.X;
            model.Top = pos.Y;
            model.Width = monW;
            model.Height = monH;
            model.ExpandedHeight = monH;

            Config.Fences.Add(model);
            if (Config.AllHidden) SetAllHidden(false, false);

            SpawnFenceWindow(model);
            SaveConfigDebounced();
        }

        public void CreateNewNoteFence()
        {
            double noteW = 340;
            double noteH = 346;
            System.Windows.Point pos = FindSmartPlacement(noteW, noteH, true);

            FenceModel model = new FenceModel();
            model.Title = Loc.T("便签", "Sticky Note");
            model.IsNote = true;
            model.IsLocked = false;
            model.NoteContent = "";
            model.NoteFontSize = 14.5;
            model.Left = pos.X;
            model.Top = pos.Y;
            model.Width = noteW;
            model.Height = noteH;
            model.ExpandedHeight = noteH;

            Config.Fences.Add(model);
            if (Config.AllHidden) SetAllHidden(false, false);

            SpawnFenceWindow(model);
            SaveConfigDebounced();
        }

        public void CreateNewVirtualFence()
        {
            EnsureNewBoxUnlockedWhileKeepingExistingLocked();

            int boxCount = Config.Fences.Count(delegate(FenceModel f) { return !f.IsNote && !f.IsMonitor; });
            string[] accents = new string[] { "#60A5FA", "#34D399", "#F59E0B", "#A78BFA", "#F472B6" };

            FenceModel firstBox = Config.Fences.FirstOrDefault(delegate(FenceModel f) { return !f.IsNote && !f.IsMonitor; });
            double newW = (firstBox != null) ? Math.Max(300, Math.Min(520, firstBox.Width)) : 408;
            double newH = 272;
            System.Windows.Point pos = FindSmartPlacement(newW, newH, false);

            FenceModel model = new FenceModel();
            model.Title = GenerateNextBoxTitle();
            model.AccentColor = accents[boxCount % accents.Length];
            model.IsLocked = false;
            model.Left = pos.X;
            model.Top = pos.Y;
            model.Width = newW;
            model.Height = newH;
            model.ExpandedHeight = newH;

            Config.Fences.Add(model);
            if (Config.AllHidden) SetAllHidden(false, false);

            FenceWindow win = SpawnFenceWindow(model);
            SaveConfigDebounced();
            win.BeginTitleEdit();
        }

        public void CreateNewPortalFence()
        {
            using (WinForms.FolderBrowserDialog dlg = new WinForms.FolderBrowserDialog())
            {
                dlg.Description = Loc.T("选择要实时映射到桌面的本地文件夹", "Select a local folder to mirror on your desktop");
                if (dlg.ShowDialog() != WinForms.DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath))
                    return;

                EnsureNewBoxUnlockedWhileKeepingExistingLocked();

                FenceModel firstBox = Config.Fences.FirstOrDefault(delegate(FenceModel f) { return !f.IsNote && !f.IsMonitor; });
                double newW = (firstBox != null) ? Math.Max(300, Math.Min(520, firstBox.Width)) : 408;
                double newH = 272;
                System.Windows.Point pos = FindSmartPlacement(newW, newH, false);

                FenceModel model = new FenceModel();
                model.Title = IconService.GetFriendlyDisplayName(dlg.SelectedPath);
                model.IsFolderPortal = true;
                model.PortalPath = dlg.SelectedPath;
                model.AccentColor = "#34D399";
                model.IsLocked = false;
                model.Left = pos.X;
                model.Top = pos.Y;
                model.Width = newW;
                model.Height = newH;
                model.ExpandedHeight = newH;

                Config.Fences.Add(model);
                if (Config.AllHidden) SetAllHidden(false, false);

                SpawnFenceWindow(model);
                SaveConfigDebounced();
            }
        }

        public void RunAutoImportDesktop(bool confirmReplace)
        {
            if (confirmReplace && Config.Fences.Count > 0)
            {
                MessageBoxResult r = MessageBox.Show(
                    Loc.T("将扫描当前 Windows 桌面文件并自动生成分类盒子（常用软件 / 文档 / 文件夹 / 影音）。\n\n选「是」= 追加新分类盒子\n选「否」= 清空现有盒子并重新生成\n选「取消」= 取消",
                          "Scan your Windows desktop and group files into boxes (Apps / Documents / Folders / Media).\n\nYes = Append new boxes\nNo = Replace existing boxes\nCancel = Cancel"),
                    Loc.T("一键分类桌面图标", "Auto-Organize Desktop Icons"),
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (r == MessageBoxResult.Cancel) return;
                if (r == MessageBoxResult.No)
                {
                    CloseAllFenceWindows();
                    Config.Fences.Clear();
                }
            }

            List<FenceModel> scanned = DesktopImporter.ScanDesktopIntoFences();
            if (scanned.Count == 0)
            {
                MessageBox.Show(
                    Loc.T("桌面目前没有可导入的文件或快捷方式。", "No files or shortcuts were found on your desktop."),
                    "DeskBox", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (Config.AllHidden) SetAllHidden(false, false);

            foreach (FenceModel m in scanned)
            {
                Config.Fences.Add(m);
                SpawnFenceWindow(m);
            }

            SaveConfigDebounced();
        }

        public void DeleteFence(string fenceId)
        {
            FenceWindow win;
            if (_windows.TryGetValue(fenceId, out win))
            {
                _windows.Remove(fenceId);
                win.ForceClose();
            }

            Config.Fences.RemoveAll(delegate(FenceModel f) { return f.Id == fenceId; });
            SaveConfigDebounced();
        }

        public void RemoveItemFromFence(string fenceId, string itemPath)
        {
            FenceWindow win;
            if (_windows.TryGetValue(fenceId, out win) && !win.Model.IsFolderPortal)
            {
                win.Model.Items.RemoveAll(delegate(FenceItemModel i)
                {
                    return string.Equals(i.Path, itemPath, StringComparison.OrdinalIgnoreCase);
                });
                win.RefreshItems();
                SaveConfigDebounced();
            }
        }

        public void ToggleAllHidden()
        {
            SetAllHidden(!Config.AllHidden, true);
        }

        public void SetAllHidden(bool hidden, bool persist)
        {
            Config.AllHidden = hidden;

            if (hidden && _isPeeking)
            {
                _isPeeking = false;
                foreach (FenceWindow win in _windows.Values)
                {
                    win.SetPeekMode(false);
                }
            }

            foreach (FenceWindow win in _windows.Values)
            {
                if (hidden || win.Model.IsHidden)
                {
                    win.Hide();
                }
                else
                {
                    win.Show();
                    win.SendToDesktopBottom();
                }
            }

            if (!hidden && Config.HideNativeDesktopIcons)
            {
                NativeMethods.SetNativeDesktopIconsVisible(false);
            }

            if (persist) SaveConfigDebounced();
        }

        public void TogglePeekMode()
        {
            if (Config.AllHidden)
            {
                SetAllHidden(false, false);
            }

            _isPeeking = !_isPeeking;

            foreach (FenceWindow win in _windows.Values)
            {
                win.SetPeekMode(_isPeeking);
            }
        }

        public void ToggleSystemDesktopIcons()
        {
            bool currentlyVisible = NativeMethods.AreNativeDesktopIconsVisible();
            bool targetVisible = !currentlyVisible;
            if (!NativeMethods.SetNativeDesktopIconsVisible(targetVisible))
            {
                MessageBox.Show(
                    Loc.T("未找到系统桌面图标宿主窗口（SHELLDLL_DefView）。", "Could not locate Windows desktop icon host (SHELLDLL_DefView)."),
                    "DeskBox", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Config.HideNativeDesktopIcons = !targetVisible;
            SaveConfigDebounced();
        }

        public void SetGlobalLock(bool locked)
        {
            Config.LockLayout = locked;
            foreach (FenceModel m in Config.Fences)
            {
                // Keep sticky notes and performance monitors independent from global fence lock/unlock
                if (!m.IsNote && !m.IsMonitor)
                {
                    m.IsLocked = locked;
                }
            }
            ApplyAppearanceToAll();
            SaveConfigDebounced();
        }

        public void UnlockSingleFromGlobal(string fenceId)
        {
            Config.LockLayout = false;
            foreach (FenceModel m in Config.Fences)
            {
                if (!m.IsNote && !m.IsMonitor)
                {
                    m.IsLocked = (m.Id != fenceId);
                }
            }
            ApplyAppearanceToAll();
            SaveConfigDebounced();
        }

        public void ApplyAppearanceToAll()
        {
            foreach (FenceWindow win in _windows.Values)
            {
                win.ApplyThemeAndGlass(false);
            }
        }

        public void ApplyLanguage(string langCode)
        {
            Config.Language = string.IsNullOrEmpty(langCode) ? "Auto" : langCode;
            Loc.SetLanguage(Config.Language);

            if (_trayIcon != null)
            {
                _trayIcon.Text = "DeskBox";
            }
            foreach (FenceWindow win in _windows.Values)
            {
                win.RefreshLanguage();
            }
            if (_settingsWindow != null && _settingsWindow.IsLoaded)
            {
                _settingsWindow.RebuildForLanguage();
            }
            SaveConfigDebounced();
        }

        public void ShowSettingsWindow()
        {
            if (_settingsWindow != null && _settingsWindow.IsLoaded)
            {
                _settingsWindow.Activate();
                return;
            }
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += delegate { _settingsWindow = null; };
            _settingsWindow.Show();
        }

        public bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppRegName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public void SetStartupEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exePath = Assembly.GetExecutingAssembly().Location;
                        key.SetValue(AppRegName, string.Format("\"{0}\"", exePath));
                    }
                    else
                    {
                        key.DeleteValue(AppRegName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("设置开机自启失败：", "Failed to update startup setting: ") + ex.Message, "DeskBox", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void ShowAlignmentGuides(List<GuideLine> guides)
        {
            if (_alignmentOverlay == null)
            {
                _alignmentOverlay = new AlignmentOverlay();
            }
            _alignmentOverlay.ShowGuides(guides);
        }

        public void ClearAlignmentGuides()
        {
            if (_alignmentOverlay != null)
            {
                _alignmentOverlay.HideGuides();
            }
        }

        /// <summary>
        /// Computes magnetic edge alignment (Left/Right/Top/Bottom/Center) and standard 20px gap snapping
        /// when dragging a fence near other visible fences.
        /// </summary>
        public SnapResult ComputeMoveSnap(string movingFenceId, double left, double top, double width, double height)
        {
            SnapResult res = new SnapResult { Left = left, Top = top, Width = width, Height = height };
            const double snapTol = 10.0;
            const double standardGap = 16.0;

            double bestDx = double.MaxValue;
            double snapLeft = left;
            GuideLine bestXGuide = null;

            double bestDy = double.MaxValue;
            double snapTop = top;
            GuideLine bestYGuide = null;

            foreach (FenceWindow other in _windows.Values)
            {
                if (other.Model.Id == movingFenceId || other.Visibility != Visibility.Visible) continue;

                double oL = other.Left;
                double oT = other.Top;
                double oW = other.ActualWidth > 0 ? other.ActualWidth : other.Width;
                double oH = other.ActualHeight > 0 ? other.ActualHeight : other.Height;
                double oR = oL + oW;
                double oB = oT + oH;
                double oCx = oL + oW / 2.0;
                double oCy = oT + oH / 2.0;

                double r = left + width;
                double b = top + height;
                double cx = left + width / 2.0;
                double cy = top + height / 2.0;

                double minY = Math.Min(top, oT) - 16;
                double maxY = Math.Max(b, oB) + 16;
                double minX = Math.Min(left, oL) - 16;
                double maxX = Math.Max(r, oR) + 16;

                // --- Horizontal Alignment Candidates ---
                TryAxisSnap(oL - left, snapTol, ref bestDx, ref snapLeft, left, ref bestXGuide,
                    new GuideLine { X1 = oL, Y1 = minY, X2 = oL, Y2 = maxY, IsGap = false });
                TryAxisSnap(oR - r, snapTol, ref bestDx, ref snapLeft, left, ref bestXGuide,
                    new GuideLine { X1 = oR, Y1 = minY, X2 = oR, Y2 = maxY, IsGap = false });
                TryAxisSnap(oCx - cx, snapTol, ref bestDx, ref snapLeft, left, ref bestXGuide,
                    new GuideLine { X1 = oCx, Y1 = minY, X2 = oCx, Y2 = maxY, IsGap = false });

                // Horizontal Standard Gap (only if vertically overlapping)
                double vOverlapMin = Math.Max(top, oT);
                double vOverlapMax = Math.Min(b, oB);
                if (vOverlapMax > vOverlapMin + 12)
                {
                    double midY = (vOverlapMin + vOverlapMax) / 2.0;
                    // Moving fence placed to the RIGHT of other with 16px gap
                    double dRightGap = (oR + standardGap) - left;
                    TryAxisSnap(dRightGap, snapTol, ref bestDx, ref snapLeft, left, ref bestXGuide,
                        new GuideLine { X1 = oR, Y1 = midY, X2 = oR + standardGap, Y2 = midY, IsGap = true, Label = "16px" });
                    // Moving fence placed to the LEFT of other with 16px gap
                    double dLeftGap = (oL - standardGap) - r;
                    TryAxisSnap(dLeftGap, snapTol, ref bestDx, ref snapLeft, left, ref bestXGuide,
                        new GuideLine { X1 = oL - standardGap, Y1 = midY, X2 = oL, Y2 = midY, IsGap = true, Label = "16px" });
                }

                // --- Vertical Alignment Candidates ---
                TryAxisSnap(oT - top, snapTol, ref bestDy, ref snapTop, top, ref bestYGuide,
                    new GuideLine { X1 = minX, Y1 = oT, X2 = maxX, Y2 = oT, IsGap = false });
                TryAxisSnap(oB - b, snapTol, ref bestDy, ref snapTop, top, ref bestYGuide,
                    new GuideLine { X1 = minX, Y1 = oB, X2 = maxX, Y2 = oB, IsGap = false });
                TryAxisSnap(oCy - cy, snapTol, ref bestDy, ref snapTop, top, ref bestYGuide,
                    new GuideLine { X1 = minX, Y1 = oCy, X2 = maxX, Y2 = oCy, IsGap = false });

                // Vertical Standard Gap (only if horizontally overlapping)
                double hOverlapMin = Math.Max(left, oL);
                double hOverlapMax = Math.Min(r, oR);
                if (hOverlapMax > hOverlapMin + 12)
                {
                    double midX = (hOverlapMin + hOverlapMax) / 2.0;
                    // Moving fence placed BELOW other with 16px gap
                    double dBottomGap = (oB + standardGap) - top;
                    TryAxisSnap(dBottomGap, snapTol, ref bestDy, ref snapTop, top, ref bestYGuide,
                        new GuideLine { X1 = midX, Y1 = oB, X2 = midX, Y2 = oB + standardGap, IsGap = true, Label = "16px" });
                    // Moving fence placed ABOVE other with 16px gap
                    double dTopGap = (oT - standardGap) - b;
                    TryAxisSnap(dTopGap, snapTol, ref bestDy, ref snapTop, top, ref bestYGuide,
                        new GuideLine { X1 = midX, Y1 = oT - standardGap, X2 = midX, Y2 = oT, IsGap = true, Label = "16px" });
                }
            }

            if (bestXGuide != null)
            {
                res.Left = snapLeft;
                res.SnappedX = true;
                res.Guides.Add(bestXGuide);
            }
            if (bestYGuide != null)
            {
                res.Top = snapTop;
                res.SnappedY = true;
                res.Guides.Add(bestYGuide);
            }

            // Also show secondary matching edge guide (e.g. if both Left AND Right align simultaneously!)
            double finalR = res.Left + width;
            double finalB = res.Top + height;
            foreach (FenceWindow other in _windows.Values)
            {
                if (other.Model.Id == movingFenceId || other.Visibility != Visibility.Visible) continue;
                double oL = other.Left;
                double oT = other.Top;
                double oR = oL + (other.ActualWidth > 0 ? other.ActualWidth : other.Width);
                double oB = oT + (other.ActualHeight > 0 ? other.ActualHeight : other.Height);

                if (res.SnappedX && Math.Abs(finalR - oR) < 1.5 && (bestXGuide == null || Math.Abs(bestXGuide.X1 - oR) > 2))
                {
                    res.Guides.Add(new GuideLine { X1 = oR, Y1 = Math.Min(res.Top, oT) - 16, X2 = oR, Y2 = Math.Max(finalB, oB) + 16, IsGap = false });
                }
                if (res.SnappedY && Math.Abs(finalB - oB) < 1.5 && (bestYGuide == null || Math.Abs(bestYGuide.Y1 - oB) > 2))
                {
                    res.Guides.Add(new GuideLine { X1 = Math.Min(res.Left, oL) - 16, Y1 = oB, X2 = Math.Max(finalR, oR) + 16, Y2 = oB, IsGap = false });
                }
            }

            return res;
        }

        /// <summary>
        /// Computes magnetic edge alignment and standard 20px gap snapping when resizing edges/corners.
        /// </summary>
        public SnapResult ComputeResizeSnap(string resizingFenceId, string edge, double left, double top, double width, double height)
        {
            SnapResult res = new SnapResult { Left = left, Top = top, Width = width, Height = height };
            const double snapTol = 10.0;
            const double standardGap = 16.0;
            const double minW = 220.0;
            const double minH = 140.0;

            double right = left + width;
            double bottom = top + height;

            foreach (FenceWindow other in _windows.Values)
            {
                if (other.Model.Id == resizingFenceId || other.Visibility != Visibility.Visible) continue;

                double oL = other.Left;
                double oT = other.Top;
                double oW = other.ActualWidth > 0 ? other.ActualWidth : other.Width;
                double oH = other.ActualHeight > 0 ? other.ActualHeight : other.Height;
                double oR = oL + oW;
                double oB = oT + oH;

                double minY = Math.Min(top, oT) - 16;
                double maxY = Math.Max(bottom, oB) + 16;
                double minX = Math.Min(left, oL) - 16;
                double maxX = Math.Max(right, oR) + 16;

                if (edge.Contains("R") && !res.SnappedX)
                {
                    if (Math.Abs(right - oR) <= snapTol && (oR - left) >= minW)
                    {
                        res.Width = oR - left;
                        res.SnappedX = true;
                        res.Guides.Add(new GuideLine { X1 = oR, Y1 = minY, X2 = oR, Y2 = maxY, IsGap = false });
                    }
                    else if (Math.Abs(right - (oL - standardGap)) <= snapTol && (oL - standardGap - left) >= minW)
                    {
                        double targetR = oL - standardGap;
                        res.Width = targetR - left;
                        res.SnappedX = true;
                        double midY = (Math.Max(top, oT) + Math.Min(bottom, oB)) / 2.0;
                        res.Guides.Add(new GuideLine { X1 = targetR, Y1 = midY, X2 = oL, Y2 = midY, IsGap = true, Label = "16px" });
                    }
                }
                if (edge.Contains("L") && !res.SnappedX)
                {
                    if (Math.Abs(left - oL) <= snapTol && (right - oL) >= minW)
                    {
                        res.Left = oL;
                        res.Width = right - oL;
                        res.SnappedX = true;
                        res.Guides.Add(new GuideLine { X1 = oL, Y1 = minY, X2 = oL, Y2 = maxY, IsGap = false });
                    }
                    else if (Math.Abs(left - (oR + standardGap)) <= snapTol && (right - (oR + standardGap)) >= minW)
                    {
                        double targetL = oR + standardGap;
                        res.Left = targetL;
                        res.Width = right - targetL;
                        res.SnappedX = true;
                        double midY = (Math.Max(top, oT) + Math.Min(bottom, oB)) / 2.0;
                        res.Guides.Add(new GuideLine { X1 = oR, Y1 = midY, X2 = targetL, Y2 = midY, IsGap = true, Label = "16px" });
                    }
                }
                if (edge.Contains("B") && !res.SnappedY)
                {
                    if (Math.Abs(bottom - oB) <= snapTol && (oB - top) >= minH)
                    {
                        res.Height = oB - top;
                        res.SnappedY = true;
                        res.Guides.Add(new GuideLine { X1 = minX, Y1 = oB, X2 = maxX, Y2 = oB, IsGap = false });
                    }
                    else if (Math.Abs(bottom - (oT - standardGap)) <= snapTol && (oT - standardGap - top) >= minH)
                    {
                        double targetB = oT - standardGap;
                        res.Height = targetB - top;
                        res.SnappedY = true;
                        double midX = (Math.Max(left, oL) + Math.Min(right, oR)) / 2.0;
                        res.Guides.Add(new GuideLine { X1 = midX, Y1 = targetB, X2 = midX, Y2 = oT, IsGap = true, Label = "16px" });
                    }
                }
                if (edge.Contains("T") && !res.SnappedY)
                {
                    if (Math.Abs(top - oT) <= snapTol && (bottom - oT) >= minH)
                    {
                        res.Top = oT;
                        res.Height = bottom - oT;
                        res.SnappedY = true;
                        res.Guides.Add(new GuideLine { X1 = minX, Y1 = oT, X2 = maxX, Y2 = oT, IsGap = false });
                    }
                    else if (Math.Abs(top - (oB + standardGap)) <= snapTol && (bottom - (oB + standardGap)) >= minH)
                    {
                        double targetT = oB + standardGap;
                        res.Top = targetT;
                        res.Height = bottom - targetT;
                        res.SnappedY = true;
                        double midX = (Math.Max(left, oL) + Math.Min(right, oR)) / 2.0;
                        res.Guides.Add(new GuideLine { X1 = midX, Y1 = oB, X2 = midX, Y2 = targetT, IsGap = true, Label = "16px" });
                    }
                }
            }

            return res;
        }

        private static void TryAxisSnap(
            double delta,
            double tolerance,
            ref double bestAbsDelta,
            ref double bestSnappedCoord,
            double originalCoord,
            ref GuideLine bestGuide,
            GuideLine candidateGuide)
        {
            double abs = Math.Abs(delta);
            if (abs <= tolerance && abs < bestAbsDelta)
            {
                bestAbsDelta = abs;
                bestSnappedCoord = originalCoord + delta;
                bestGuide = candidateGuide;
            }
        }

        /// <summary>
        /// Neatly aligns all visible fences into an even grid with uniform 20px spacing and matching widths.
        /// </summary>
        public void AutoArrangeAllFences()
        {
            if (Config == null || Config.Fences.Count == 0) return;

            Rect work = SystemParameters.WorkArea;
            double gap = 16.0;
            double startX = work.Left + 32;
            double startY = work.Top + 32;
            double colWidth = 408.0;
            double curX = startX;
            double curY = startY;

            foreach (FenceModel m in Config.Fences)
            {
                double h = m.IsCollapsed ? FenceWindow.CollapsedHeaderHeight : Math.Max(260, m.ExpandedHeight);
                if (curY + h > work.Bottom - 24 && curY > startY)
                {
                    curY = startY;
                    curX += colWidth + gap;
                }

                m.Left = curX;
                m.Top = curY;
                m.Width = colWidth;
                if (!m.IsCollapsed)
                {
                    m.Height = h;
                    m.ExpandedHeight = h;
                }

                FenceWindow win;
                if (_windows.TryGetValue(m.Id, out win))
                {
                    win.ApplyBoundsFromModel();
                }

                curY += h + gap;
            }

            SaveConfigDebounced();
        }

        public void SaveConfigDebounced()
        {
            _saveDebounce.Stop();
            _saveDebounce.Start();
        }

        private void CloseAllFenceWindows()
        {
            foreach (FenceWindow win in _windows.Values.ToList())
            {
                win.ForceClose();
            }
            _windows.Clear();
        }

        public void PrepareForSessionEnding()
        {
            foreach (FenceWindow win in _windows.Values.ToList())
            {
                win.AllowCloseForShutdown();
            }
            _saveDebounce.Stop();
            ConfigStore.Save(Config);
        }

        public void ShutdownApp()
        {
            _saveDebounce.Stop();
            ConfigStore.Save(Config);

            // Restore native Windows desktop icons when user explicitly exits DeskBox
            // so the user is never left with an empty desktop. (Config.HideNativeDesktopIcons stays
            // persisted so icons will automatically hide again the next time DeskBox starts.)
            if (!NativeMethods.AreNativeDesktopIconsVisible())
            {
                NativeMethods.SetNativeDesktopIconsVisible(true);
            }

            Dispose();
            if (Application.Current != null)
                Application.Current.Shutdown();
        }

        private static Icon CreateTrayIcon()
        {
            // Render Scheme-A "Bento Aurora" at 128x128 then downsample to crisp 32x32 for silky tray rendering
            const int hi = 128;
            using (Bitmap master = new Bitmap(hi, hi, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(master))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                float pad = 4f;
                float bw = hi - pad * 2f;
                using (GraphicsPath bg = RoundedRectF(pad, pad, bw, bw, bw * 0.24f))
                using (LinearGradientBrush br = new LinearGradientBrush(
                    new RectangleF(pad, pad, bw, bw),
                    Color.FromArgb(255, 255, 255, 255),
                    Color.FromArgb(255, 242, 247, 255),
                    45f))
                using (Pen border = new Pen(Color.FromArgb(210, 203, 218, 238), 2f))
                {
                    g.FillPath(br, bg);
                    g.DrawPath(border, bg);
                }

                float inner = hi * 0.72f;
                float ox = (hi - inner) / 2f;
                float oy = (hi - inner) / 2f;
                float sc = inner / 100f;

                DrawTrayBentoTile(g, ox + 8 * sc, oy + 10 * sc, 54 * sc, 38 * sc, 12 * sc, Color.FromArgb(37, 99, 235), Color.FromArgb(56, 189, 248));
                DrawTrayBentoTile(g, ox + 68 * sc, oy + 10 * sc, 26 * sc, 54 * sc, 12 * sc, Color.FromArgb(56, 189, 248), Color.FromArgb(45, 212, 191));
                DrawTrayBentoTile(g, ox + 8 * sc, oy + 56 * sc, 24 * sc, 34 * sc, 11 * sc, Color.FromArgb(79, 70, 229), Color.FromArgb(168, 85, 247));
                DrawTrayBentoTile(g, ox + 38 * sc, oy + 56 * sc, 24 * sc, 34 * sc, 11 * sc, Color.FromArgb(6, 182, 212), Color.FromArgb(129, 140, 248));
                DrawTrayBentoTile(g, ox + 68 * sc, oy + 70 * sc, 26 * sc, 20 * sc, 10 * sc, Color.FromArgb(139, 92, 246), Color.FromArgb(236, 72, 153));

                using (Bitmap bmp32 = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics g32 = Graphics.FromImage(bmp32))
                {
                    g32.SmoothingMode = SmoothingMode.HighQuality;
                    g32.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g32.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g32.Clear(Color.Transparent);
                    g32.DrawImage(master, 0, 0, 32, 32);

                    IntPtr hIcon = bmp32.GetHicon();
                    Icon icon = (Icon)Icon.FromHandle(hIcon).Clone();
                    NativeMethods.DestroyIcon(hIcon);
                    return icon;
                }
            }
        }

        private static void DrawTrayBentoTile(Graphics g, float x, float y, float w, float h, float r, Color c1, Color c2)
        {
            using (GraphicsPath gp = RoundedRectF(x, y, w, h, r))
            using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(x, y, w, h), c1, c2, 45f))
            {
                g.FillPath(br, gp);
            }
        }

        private static GraphicsPath RoundedRectF(float x, float y, float w, float h, float r)
        {
            float d = Math.Min(r * 2f, Math.Min(w, h));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.Desktop)
            {
                WallpaperBlurService.Invalidate();
                if (Application.Current != null)
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ApplyAppearanceToAll();
                    }));
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _desktopZOrderTimer.Stop(); } catch { }
            try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
            try
            {
                if (_mouseHookHandle != IntPtr.Zero)
                {
                    NativeMethods.UnhookWindowsHookEx(_mouseHookHandle);
                    _mouseHookHandle = IntPtr.Zero;
                }
            }
            catch { }

            try
            {
                if (_hotkeyHostWindow != null)
                {
                    IntPtr hwnd = new WindowInteropHelper(_hotkeyHostWindow).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        NativeMethods.UnregisterHotKey(hwnd, HOTKEY_TOGGLE_HIDE);
                        NativeMethods.UnregisterHotKey(hwnd, HOTKEY_QUICK_PEEK);
                    }
                    _hotkeyHostWindow.Close();
                }
            }
            catch { }

            CloseAllFenceWindows();

            if (_settingsWindow != null)
            {
                try { _settingsWindow.Close(); } catch { }
            }

            if (_alignmentOverlay != null)
            {
                try { _alignmentOverlay.Close(); } catch { }
                _alignmentOverlay = null;
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }
    }
}
