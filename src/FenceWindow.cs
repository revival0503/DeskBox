using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace DeskBox
{
    public class FenceWindow : Window
    {
        public const double CollapsedHeaderHeight = 46.0;
        public const string DragItemFormat = "DeskBox.FenceItem";

        private const string LockedIconPath = "M7,11 V7.5 A5,5 0 0,1 17,7.5 V11 M5,11 H19 V20 H5 Z M12,14.5 V16.8";
        private const string UnlockedIconPath = "M7,11 V7 A4.8,4.8 0 0,1 16,4.8 M5,11 H19 V20 H5 Z";

        private readonly FenceManager _manager;
        public FenceModel Model { get; private set; }

        private IntPtr _hwnd = IntPtr.Zero;
        private IntPtr _attachedDesktopOwner = IntPtr.Zero;
        private bool _isPeeking = false;
        private bool _allowClose = false;
        private bool _isTemporarilyUnrolled = false;
        private bool _isHeaderPressed = false;
        private bool _isInNativeSizeMove = false;
        private bool _lastMoveSnappedX = false;
        private bool _lastMoveSnappedY = false;
        private NativeMethods.POINT _moveStartCursorPx;
        private double _moveStartLeftDip;
        private double _moveStartTopDip;
        private bool _isResizing = false;
        private string _resizeEdge = "";
        private Point _resizeStartScreenPx;
        private Rect _resizeStartBoundsDip;
        private Point _headerPressPoint;
        private DateTime _lastHeaderClickUtc = DateTime.MinValue;
        private string _searchQuery = "";

        // Hover-to-unroll timers
        private DispatcherTimer _hoverOpenTimer;
        private DispatcherTimer _hoverCloseTimer;

        // Folder Portal watcher
        private FileSystemWatcher _watcher;
        private DispatcherTimer _watcherDebounce;

        // UI Elements
        private Border _blurBorder;
        private ImageBrush _wallpaperBlurBrush;
        private ImageBrush _liquidGlassBrush;
        private Border _rootBorder;
        private Border _headerBorder;
        private Grid _gridIconGlyph;
        private TextBlock _titleText;
        private TextBox _titleEditor;
        private Border _portalBadge;
        private TextBlock _countBadge;
        private StackPanel _headerActions;
        private Button _searchBtn;
        private Button _collapseBtn;
        private Button _noteLockBtn;
        private Border _searchBarContainer;
        private TextBox _searchBox;
        private ScrollViewer _scrollViewer;
        private UniformGrid _itemsPanel;
        private TextBox _noteEditor;
        private TextBlock _notePlaceholder;
        private Canvas _noteResizeDecor;
        private ScrollViewer _monitorScroll;
        private MonitorPanelView _monitorView;
        private TextBlock _monitorSummaryText;
        private SystemMonitorService _monitorService;
        private DispatcherTimer _monitorTimer;
        private volatile bool _monitorSampling = false;
        private TextBlock _emptyHint;
        private Border _dropOverlay;
        private Grid _bodyGrid;
        private Canvas _insertBarCanvas;
        private Border _insertBar;
        private Grid _resizeLayer;

        // Item drag start tracking
        private Point _itemDragStartPoint;
        private FenceItemModel _dragCandidateItem;
        private Border _highlightedDropTile;

        public FenceWindow(FenceManager manager, FenceModel model)
        {
            _manager = manager;
            Model = model;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Background = Brushes.Transparent;
            AllowDrop = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            Title = model.Title;

            Left = model.Left;
            Top = model.Top;
            Width = Math.Max(220, model.Width);
            Height = model.IsCollapsed ? CollapsedHeaderHeight : Math.Max(140, model.ExpandedHeight);

            InitTimers();
            BuildVisualTree();
            ApplyThemeAndGlass(false);
            RefreshItems();
            SetupPortalWatcher();

            SourceInitialized += OnSourceInitialized;
            Loaded += delegate { SendToDesktopBottom(); };
            Activated += delegate { if (!_isPeeking) SendToDesktopBottom(); };
            LocationChanged += OnWindowLocationOrSizeChanged;
            SizeChanged += OnWindowSizeChanged;
            MouseEnter += OnWindowMouseEnter;
            MouseLeave += OnWindowMouseLeave;
            PreviewDragEnter += OnWindowDragEnter;
            PreviewDragOver += OnWindowDragOver;
            PreviewDragLeave += OnWindowDragLeave;
            PreviewDrop += OnWindowDrop;
            Closed += OnWindowClosed;
        }

        private void InitTimers()
        {
            _hoverOpenTimer = new DispatcherTimer();
            _hoverOpenTimer.Interval = TimeSpan.FromMilliseconds(220);
            _hoverOpenTimer.Tick += delegate
            {
                _hoverOpenTimer.Stop();
                if (Model.IsCollapsed && _manager.Config.HoverToUnroll && IsMouseOver && !_isTemporarilyUnrolled)
                {
                    _isTemporarilyUnrolled = true;
                    AnimateToHeight(Math.Max(160, Model.ExpandedHeight), true);
                }
            };

            _hoverCloseTimer = new DispatcherTimer();
            _hoverCloseTimer.Interval = TimeSpan.FromMilliseconds(360);
            _hoverCloseTimer.Tick += delegate
            {
                _hoverCloseTimer.Stop();
                if (Model.IsCollapsed && _isTemporarilyUnrolled && !IsMouseOver)
                {
                    _isTemporarilyUnrolled = false;
                    AnimateToHeight(CollapsedHeaderHeight, false);
                }
            };

            _watcherDebounce = new DispatcherTimer();
            _watcherDebounce.Interval = TimeSpan.FromMilliseconds(260);
            _watcherDebounce.Tick += delegate
            {
                _watcherDebounce.Stop();
                RefreshItems();
            };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;

            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle | NativeMethods.WS_EX_TOOLWINDOW);

            HwndSource src = HwndSource.FromHwnd(_hwnd);
            if (src != null)
            {
                src.AddHook(WndProc);
            }

            // Tell Windows DWM to exclude this fence from Aero Peek / Win+D fade & transition animations (zero flash!)
            NativeMethods.ConfigureDesktopWidgetDwm(_hwnd);

            // Bind owner directly to SHELLDLL_DefView (fallback desktopHost) so Win+D treats the fence
            // as a native part of the desktop layer with zero flicker, then re-register OLE AllowDrop.
            IntPtr defView = NativeMethods.FindShellDefView();
            IntPtr owner = (defView != IntPtr.Zero) ? defView : NativeMethods.FindDesktopHostWindow();
            AttachToDesktopOwner(owner);

            SendToDesktopBottom();
            ApplyThemeAndGlass(false);
            UpdateWallpaperBlurViewport();
        }

        public IntPtr AttachedDesktopOwner
        {
            get { return _attachedDesktopOwner; }
        }

        public void AttachToDesktopOwner(IntPtr desktopHost)
        {
            if (_hwnd == IntPtr.Zero) return;
            if (desktopHost != IntPtr.Zero && desktopHost != _attachedDesktopOwner)
            {
                NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_HWNDPARENT, desktopHost);
                _attachedDesktopOwner = desktopHost;

                // Re-register OLE IDropTarget AFTER changing owner so Desktop Drag & Drop remains 100% active
                AllowDrop = false;
                AllowDrop = true;
                NativeMethods.DragAcceptFiles(_hwnd, true);
            }
            else if (desktopHost == IntPtr.Zero)
            {
                AllowDrop = false;
                AllowDrop = true;
                NativeMethods.DragAcceptFiles(_hwnd, true);
            }
        }

        public IntPtr WindowHandle
        {
            get { return _hwnd; }
        }

        public void AllowCloseForShutdown()
        {
            _allowClose = true;
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                return;
            }
            base.OnClosing(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                // Notes allow normal activation so keyboard / Chinese IME typing & text selection work natively;
                // icon fences return MA_NOACTIVATE unless editing title/search so clicks never steal focus above normal apps.
                if (Model.IsNote)
                {
                    return IntPtr.Zero;
                }
                bool needsKeyboard = (_titleEditor != null && _titleEditor.Visibility == Visibility.Visible)
                                  || (_searchBarContainer != null && _searchBarContainer.Visibility == Visibility.Visible);
                int mouseMsg = (lParam.ToInt32() >> 16) & 0xFFFF;
                bool isRightClick = (mouseMsg == 0x0204 || mouseMsg == 0x0205);
                if (!needsKeyboard && !_isPeeking && !isRightClick)
                {
                    handled = true;
                    return new IntPtr(NativeMethods.MA_NOACTIVATE);
                }
            }
            else if (msg == NativeMethods.WM_WINDOWPOSCHANGING && !_isPeeking)
            {
                // Permanently lock fences & sticky notes to the bottom layer (below all normal app windows,
                // clamped directly above their desktop SHELLDLL_DefView owner by Windows).
                NativeMethods.WINDOWPOS wp = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((wp.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    wp.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                    Marshal.StructureToPtr(wp, lParam, true);
                }
            }
            else if (msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE || (cmd == NativeMethods.SC_CLOSE && !_allowClose))
                {
                    // Never allow Win+D minimize or accidental Alt+F4 / system close on desktop fences
                    handled = true;
                    return IntPtr.Zero;
                }
            }
            else if (msg == NativeMethods.WM_DROPFILES)
            {
                HandleWin32DropFiles(wParam);
                handled = true;
            }
            else if (msg == NativeMethods.WM_ENTERSIZEMOVE)
            {
                _isInNativeSizeMove = true;
                _manager.SetAnyWindowInteracting(true);
                _lastMoveSnappedX = false;
                _lastMoveSnappedY = false;
                NativeMethods.GetCursorPos(out _moveStartCursorPx);
                _moveStartLeftDip = Left;
                _moveStartTopDip = Top;
            }
            else if (msg == NativeMethods.WM_MOVING)
            {
                NativeMethods.RECT rc = (NativeMethods.RECT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.RECT));
                double dpi = GetCurrentDpiScale();
                int pxW = rc.Right - rc.Left;
                int pxH = rc.Bottom - rc.Top;
                double w = pxW / dpi;
                double h = pxH / dpi;

                // Compute TRUE unsnapped position from original drag anchor + live cursor delta
                // so pulling > 11px away smoothly breaks free from magnetic snap without ever sticking!
                NativeMethods.POINT curPx;
                NativeMethods.GetCursorPos(out curPx);
                double rawL = _moveStartLeftDip + (curPx.x - _moveStartCursorPx.x) / dpi;
                double rawT = _moveStartTopDip + (curPx.y - _moveStartCursorPx.y) / dpi;

                SnapResult snap = _manager.ComputeMoveSnap(Model.Id, rawL, rawT, w, h);
                _lastMoveSnappedX = snap.SnappedX;
                _lastMoveSnappedY = snap.SnappedY;

                int finalL = (int)Math.Round(snap.Left * dpi);
                int finalT = (int)Math.Round(snap.Top * dpi);
                rc.Left = finalL;
                rc.Right = finalL + pxW;
                rc.Top = finalT;
                rc.Bottom = finalT + pxH;
                Marshal.StructureToPtr(rc, lParam, true);

                _manager.ShowAlignmentGuides(snap.Guides);
            }
            else if (msg == NativeMethods.WM_EXITSIZEMOVE)
            {
                _isInNativeSizeMove = false;
                _manager.SetAnyWindowInteracting(false);
                _manager.ClearAlignmentGuides();

                if (_manager.Config.SnapToGrid)
                {
                    if (!_lastMoveSnappedX) Left = Math.Round(Left / 8.0) * 8.0;
                    if (!_lastMoveSnappedY) Top = Math.Round(Top / 8.0) * 8.0;
                }

                Model.Left = Left;
                Model.Top = Top;
                Model.Width = Width;
                if (!Model.IsCollapsed)
                {
                    Model.Height = Height;
                    Model.ExpandedHeight = Height;
                }

                UpdateWallpaperBlurViewport();
                if (string.Equals(_manager.Config.Theme, "LiquidGlass", StringComparison.OrdinalIgnoreCase))
                {
                    ApplyGlassOnly(false);
                }
                UpdateGridColumns();
                SendToDesktopBottom();
                _manager.SaveConfigDebounced();
            }
            else if (msg == NativeMethods.WM_GETMINMAXINFO)
            {
                NativeMethods.MINMAXINFO mmi = (NativeMethods.MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MINMAXINFO));
                double dpi = GetCurrentDpiScale();
                mmi.ptMinTrackSize.x = (int)Math.Round(220 * dpi);
                mmi.ptMinTrackSize.y = (int)Math.Round((Model.IsCollapsed ? CollapsedHeaderHeight : 140) * dpi);
                Marshal.StructureToPtr(mmi, lParam, true);
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void ApplyBoundsFromModel()
        {
            Left = Model.Left;
            Top = Model.Top;
            Width = Math.Max(220, Model.Width);
            Height = Model.IsCollapsed ? CollapsedHeaderHeight : Math.Max(140, Model.ExpandedHeight);
            UpdateWallpaperBlurViewport();
            UpdateGridColumns();
        }

        public void SendToDesktopBottom()
        {
            if (_hwnd == IntPtr.Zero || _isPeeking) return;
            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_BOTTOM,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        public void EnsureVisibleAboveDesktop()
        {
            if (_hwnd == IntPtr.Zero || _isPeeking || Visibility != Visibility.Visible) return;
            if (NativeMethods.IsIconic(_hwnd))
            {
                NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_RESTORE);
            }
            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_BOTTOM,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void HandleWin32DropFiles(IntPtr hDrop)
        {
            try
            {
                uint count = NativeMethods.DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
                if (count == 0) return;

                List<string> files = new List<string>();
                for (uint i = 0; i < count; i++)
                {
                    uint len = NativeMethods.DragQueryFile(hDrop, i, null, 0);
                    System.Text.StringBuilder sb = new System.Text.StringBuilder((int)len + 2);
                    NativeMethods.DragQueryFile(hDrop, i, sb, (uint)sb.Capacity);
                    string p = sb.ToString();
                    if (!string.IsNullOrEmpty(p)) files.Add(p);
                }

                DropLog("WINFILES count=" + files.Count + " files=[" + string.Join("|", files.ToArray()) + "]");

                if (files.Count > 0)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (Model.IsFolderPortal) HandleDropIntoPortal(files.ToArray());
                        else AddPathsToVirtualFence(files);
                    }));
                }
            }
            finally
            {
                NativeMethods.DragFinish(hDrop);
            }
        }

        public void SetPeekMode(bool peek)
        {
            _isPeeking = peek;
            if (_hwnd == IntPtr.Zero) return;
            if (peek)
            {
                NativeMethods.SetWindowPos(
                    _hwnd,
                    NativeMethods.HWND_TOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
            else
            {
                NativeMethods.SetWindowPos(
                    _hwnd,
                    NativeMethods.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                SendToDesktopBottom();
            }
        }

        private void BuildVisualTree()
        {
            Grid outerGrid = new Grid();

            // Layer 1: GPU-clipped anti-aliased frosted wallpaper blur (zero Win10 square corners!)
            _blurBorder = new Border();
            _blurBorder.CornerRadius = new CornerRadius(_manager.Config.CornerRadius);
            _blurBorder.IsHitTestVisible = false;
            outerGrid.Children.Add(_blurBorder);

            // Layer 2: Seamless luminous liquid-glass surface & 1px specular border
            _rootBorder = new Border();
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.CornerRadius = new CornerRadius(_manager.Config.CornerRadius);
            _rootBorder.SnapsToDevicePixels = true;

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CollapsedHeaderHeight) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Optional inline search bar
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // --- Seamless Liquid-Glass Header (ClearDesk-inspired) ---
            _headerBorder = new Border();
            _headerBorder.CornerRadius = new CornerRadius(_manager.Config.CornerRadius, _manager.Config.CornerRadius, 0, 0);
            _headerBorder.Padding = Model.IsNote
                ? (Model.IsCollapsed ? new Thickness(20, 0, 14, 0) : new Thickness(20, 12, 14, 0))
                : new Thickness(16, 4, 12, 0);
            _headerBorder.Cursor = Cursors.SizeAll;
            _headerBorder.MouseLeftButtonDown += OnHeaderMouseLeftButtonDown;
            _headerBorder.MouseMove += OnHeaderMouseMove;
            _headerBorder.MouseLeftButtonUp += OnHeaderMouseLeftButtonUp;
            _headerBorder.MouseRightButtonUp += OnHeaderMouseRightButtonUp;

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Mini 9-dot grid glyph
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Title
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Portal badge
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Count
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Action buttons

            // Crisp 3x3 mini grid emblem (hidden on Notes so title aligns flush-left with note text like ClearDesk)
            _gridIconGlyph = Model.IsNote
                ? BuildNoteEmblem()
                : (Model.IsMonitor ? BuildMonitorEmblem() : BuildMiniGridGlyph());
            _gridIconGlyph.Margin = new Thickness(0, 0, 10, 0);
            _gridIconGlyph.VerticalAlignment = VerticalAlignment.Center;
            if (Model.IsNote) _gridIconGlyph.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_gridIconGlyph, 0);
            headerGrid.Children.Add(_gridIconGlyph);

            Grid titleContainer = new Grid();
            titleContainer.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(titleContainer, 1);

            _titleText = new TextBlock();
            _titleText.Text = Model.Title;
            _titleText.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _titleText.FontSize = (Model.IsNote || Model.IsMonitor) ? 14.5 : 14;
            _titleText.FontWeight = (Model.IsNote || Model.IsMonitor) ? FontWeights.SemiBold : FontWeights.Medium;
            _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            _titleText.HorizontalAlignment = HorizontalAlignment.Left;
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            titleContainer.Children.Add(_titleText);

            _titleEditor = new TextBox();
            _titleEditor.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _titleEditor.FontSize = 14;
            _titleEditor.Padding = new Thickness(6, 2, 6, 2);
            _titleEditor.HorizontalAlignment = HorizontalAlignment.Left;
            _titleEditor.MinWidth = 110;
            _titleEditor.MaxWidth = 220;
            _titleEditor.Visibility = Visibility.Collapsed;
            _titleEditor.Background = new SolidColorBrush(Color.FromArgb(205, 22, 28, 42));
            _titleEditor.Foreground = Brushes.White;
            _titleEditor.CaretBrush = Brushes.White;
            _titleEditor.BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
            _titleEditor.KeyDown += OnTitleEditorKeyDown;
            _titleEditor.LostFocus += delegate { CommitTitleEdit(); };
            titleContainer.Children.Add(_titleEditor);

            headerGrid.Children.Add(titleContainer);

            _portalBadge = new Border();
            _portalBadge.CornerRadius = new CornerRadius(10);
            _portalBadge.Padding = new Thickness(7, 2, 7, 2);
            _portalBadge.Margin = new Thickness(6, 0, 2, 0);
            _portalBadge.VerticalAlignment = VerticalAlignment.Center;
            _portalBadge.Background = new SolidColorBrush(Color.FromArgb(65, 52, 211, 153));
            _portalBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(100, 110, 231, 183));
            _portalBadge.BorderThickness = new Thickness(1);
            _portalBadge.Cursor = Cursors.Hand;
            _portalBadge.ToolTip = Loc.T("点击打开映射文件夹", "Click to open mirrored folder");
            TextBlock portalLbl = new TextBlock();
            portalLbl.Text = Loc.T("映射", "Portal");
            portalLbl.FontSize = 10.5;
            portalLbl.Foreground = new SolidColorBrush(Color.FromRgb(209, 250, 229));
            _portalBadge.Child = portalLbl;
            _portalBadge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                OpenPortalFolderInExplorer();
            };
            Grid.SetColumn(_portalBadge, 2);
            headerGrid.Children.Add(_portalBadge);

            _countBadge = new TextBlock();
            _countBadge.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_countBadge, 3);
            headerGrid.Children.Add(_countBadge);

            if (Model.IsMonitor)
            {
                _monitorSummaryText = new TextBlock();
                _monitorSummaryText.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
                _monitorSummaryText.FontSize = 11.5;
                _monitorSummaryText.FontWeight = FontWeights.Medium;
                _monitorSummaryText.VerticalAlignment = VerticalAlignment.Center;
                _monitorSummaryText.Margin = new Thickness(8, 0, 6, 0);
                _monitorSummaryText.Visibility = Model.IsCollapsed ? Visibility.Visible : Visibility.Collapsed;
                Grid.SetColumn(_monitorSummaryText, 3);
                headerGrid.Children.Add(_monitorSummaryText);
            }

            _headerActions = new StackPanel();
            _headerActions.Orientation = Orientation.Horizontal;
            _headerActions.VerticalAlignment = VerticalAlignment.Center;
            _headerActions.Opacity = 0.85;
            Grid.SetColumn(_headerActions, 4);

            // Crisp SVG-path circular search button (hidden for Notes & Monitors to keep headers ultra-clean)
            _searchBtn = CreateVectorHeaderButton(
                "M13.5,4 A6.5,6.5 0 1,1 13.49,4 Z M8.9,15.1 L4.5,19.5",
                Loc.T("在当前格子内搜索", "Search in this box"),
                true);
            _searchBtn.Click += delegate { ToggleSearchBar(); };
            if (Model.IsNote || Model.IsMonitor) _searchBtn.Visibility = Visibility.Collapsed;
            _headerActions.Children.Add(_searchBtn);

            _collapseBtn = CreateVectorHeaderButton(
                Model.IsCollapsed ? "M6,9 L12,15 L18,9" : "M6,15 L12,9 L18,15",
                Loc.T("卷起折叠 / 展开（也可双击标题栏）", "Roll up / Expand (or double-click header)"),
                false);
            _collapseBtn.Click += delegate { ToggleCollapse(); };
            _headerActions.Children.Add(_collapseBtn);

            if (Model.IsNote || Model.IsMonitor)
            {
                _noteLockBtn = CreateVectorHeaderButton(
                    Model.IsLocked ? LockedIconPath : UnlockedIconPath,
                    Model.IsLocked
                        ? Loc.T("已锁定（点击解锁移动与缩放）", "Locked (click to unlock move & resize)")
                        : Loc.T("未锁定（点击锁定位置）", "Unlocked (click to lock position)"),
                    false);
                _noteLockBtn.Click += delegate { ToggleSingleNoteLock(); };
                _headerActions.Children.Add(_noteLockBtn);
            }

            headerGrid.Children.Add(_headerActions);
            _headerBorder.Child = headerGrid;
            Grid.SetRow(_headerBorder, 0);
            layout.Children.Add(_headerBorder);

            // --- Inline Search Pill (toggled by Search icon) ---
            _searchBarContainer = new Border();
            _searchBarContainer.Margin = new Thickness(16, 2, 16, 4);
            _searchBarContainer.Padding = new Thickness(10, 4, 10, 4);
            _searchBarContainer.CornerRadius = new CornerRadius(10);
            _searchBarContainer.Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            _searchBarContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255));
            _searchBarContainer.BorderThickness = new Thickness(1);
            _searchBarContainer.Visibility = Visibility.Collapsed;

            Grid searchInner = new Grid();
            searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchBox = new TextBox();
            _searchBox.Background = Brushes.Transparent;
            _searchBox.BorderThickness = new Thickness(0);
            _searchBox.Foreground = Brushes.White;
            _searchBox.CaretBrush = Brushes.White;
            _searchBox.FontSize = 12.5;
            _searchBox.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _searchBox.TextChanged += delegate
            {
                _searchQuery = (_searchBox.Text ?? "").Trim();
                RefreshItems();
            };
            _searchBox.KeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape)
                {
                    CloseSearchBar();
                    ev.Handled = true;
                }
            };
            Grid.SetColumn(_searchBox, 0);
            searchInner.Children.Add(_searchBox);

            Button clearSearchBtn = CreateCircleHeaderButton("✕", Loc.T("关闭搜索", "Close search"), false);
            clearSearchBtn.Width = 20;
            clearSearchBtn.Height = 20;
            clearSearchBtn.FontSize = 10;
            clearSearchBtn.Click += delegate { CloseSearchBar(); };
            Grid.SetColumn(clearSearchBtn, 1);
            searchInner.Children.Add(clearSearchBtn);

            _searchBarContainer.Child = searchInner;
            Grid.SetRow(_searchBarContainer, 1);
            layout.Children.Add(_searchBarContainer);

            // --- Content Area ---
            Grid bodyGrid = new Grid();
            _bodyGrid = bodyGrid;
            Grid.SetRow(bodyGrid, 2);

            _scrollViewer = new ScrollViewer();
            _scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scrollViewer.Template = BuildOverlayScrollViewerTemplate();
            _scrollViewer.Padding = new Thickness(14, 10, 14, 12);
            // Tiny non-zero alpha ensures 100% solid WPF hit-testing even on empty fences
            _scrollViewer.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
            _scrollViewer.Focusable = false;
            _scrollViewer.FocusVisualStyle = null;
            _scrollViewer.Resources.Add(typeof(ScrollBar), BuildSlimScrollBarStyle(false));
            _scrollViewer.PreviewMouseLeftButtonDown += delegate
            {
                if (_titleEditor != null && _titleEditor.Visibility == Visibility.Visible)
                {
                    CommitTitleEdit();
                }
            };
            _scrollViewer.MouseRightButtonUp += OnBodyMouseRightButtonUp;

            _itemsPanel = new UniformGrid();
            _itemsPanel.Columns = 4;
            _itemsPanel.VerticalAlignment = VerticalAlignment.Top;
            _itemsPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            _scrollViewer.Content = _itemsPanel;
            bodyGrid.Children.Add(_scrollViewer);

            _emptyHint = new TextBlock();
            _emptyHint.Text = Loc.T("将桌面图标、文件或文件夹拖到这里\n双击标题栏可卷起折叠", "Drag desktop icons, files or folders here\nDouble-click header to roll up");
            _emptyHint.TextAlignment = TextAlignment.Center;
            _emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyHint.VerticalAlignment = VerticalAlignment.Center;
            _emptyHint.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            _emptyHint.FontSize = 12.5;
            _emptyHint.LineHeight = 22;
            _emptyHint.IsHitTestVisible = false;
            _emptyHint.Visibility = Visibility.Collapsed;
            bodyGrid.Children.Add(_emptyHint);

            _dropOverlay = new Border();
            _dropOverlay.CornerRadius = new CornerRadius(12);
            _dropOverlay.Margin = new Thickness(10);
            _dropOverlay.BorderThickness = new Thickness(1.5);
            _dropOverlay.BorderBrush = new SolidColorBrush(Color.FromArgb(210, 147, 197, 253));
            _dropOverlay.Background = new SolidColorBrush(Color.FromArgb(55, 59, 130, 246));
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;
            TextBlock dropTxt = new TextBlock();
            dropTxt.Text = Loc.T("松开鼠标放入此格子", "Drop to add to this box");
            dropTxt.Foreground = Brushes.White;
            dropTxt.FontSize = 13.5;
            dropTxt.FontWeight = FontWeights.SemiBold;
            dropTxt.HorizontalAlignment = HorizontalAlignment.Center;
            dropTxt.VerticalAlignment = VerticalAlignment.Center;
            _dropOverlay.Child = dropTxt;
            bodyGrid.Children.Add(_dropOverlay);

            // Live glowing vertical insertion bar ("|") shown when dragging icons between any two slots
            _insertBarCanvas = new Canvas();
            _insertBarCanvas.IsHitTestVisible = false;
            _insertBarCanvas.ClipToBounds = true;
            _insertBar = new Border();
            _insertBar.Width = 3.5;
            _insertBar.Height = 64;
            _insertBar.CornerRadius = new CornerRadius(1.75);
            _insertBar.Background = new SolidColorBrush(Color.FromArgb(245, 224, 242, 254));
            _insertBar.BorderBrush = new SolidColorBrush(Color.FromArgb(220, 56, 189, 248));
            _insertBar.BorderThickness = new Thickness(0.7);
            _insertBar.Visibility = Visibility.Collapsed;
            _insertBarCanvas.Children.Add(_insertBar);
            bodyGrid.Children.Add(_insertBarCanvas);

            if (Model.IsNote)
            {
                _scrollViewer.Visibility = Visibility.Collapsed;
                _emptyHint.Visibility = Visibility.Collapsed;

                double noteFontSize = Model.NoteFontSize > 0 ? Model.NoteFontSize : 14.5;

                // Left=18 + WPF TextBox internal 2px text inset = 20 DIP, flush-left with header title (Padding.Left=20)
                // Top=12 below 46 DIP header = 58 DIP from card top, matching ClearDesk sticky note vertical rhythm
                Grid noteContainer = new Grid();
                noteContainer.Margin = new Thickness(18, 12, 20, 18);

                _notePlaceholder = new TextBlock();
                _notePlaceholder.Text = Loc.T("点击此处输入便签内容...\n支持多行记事、自动保存", "Click here to take notes...\nMulti-line text, auto-saved");
                _notePlaceholder.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
                _notePlaceholder.FontSize = noteFontSize;
                _notePlaceholder.LineHeight = noteFontSize * 1.56;
                _notePlaceholder.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                _notePlaceholder.Opacity = 0.55;
                _notePlaceholder.IsHitTestVisible = false;
                _notePlaceholder.Margin = new Thickness(2, 0, 0, 0);
                noteContainer.Children.Add(_notePlaceholder);

                _noteEditor = new TextBox();
                _noteEditor.Text = Model.NoteContent ?? "";
                _noteEditor.AcceptsReturn = true;
                _noteEditor.AcceptsTab = true;
                _noteEditor.TextWrapping = TextWrapping.Wrap;
                _noteEditor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                _noteEditor.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                _noteEditor.Background = Brushes.Transparent;
                _noteEditor.BorderThickness = new Thickness(0);
                _noteEditor.Padding = new Thickness(0);
                _noteEditor.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
                _noteEditor.FontSize = noteFontSize;
                TextBlock.SetLineHeight(_noteEditor, noteFontSize * 1.56);
                TextBlock.SetLineStackingStrategy(_noteEditor, LineStackingStrategy.BlockLineHeight);
                _noteEditor.SelectionBrush = new SolidColorBrush(Color.FromArgb(140, 96, 165, 250));
                _noteEditor.Resources.Add(typeof(ScrollBar), BuildSlimScrollBarStyle(false));
                _noteEditor.TextChanged += delegate
                {
                    Model.NoteContent = _noteEditor.Text ?? "";
                    _notePlaceholder.Visibility = string.IsNullOrEmpty(Model.NoteContent) ? Visibility.Visible : Visibility.Collapsed;
                    _manager.SaveConfigDebounced();
                };
                _noteEditor.ContextMenuOpening += delegate(object s, ContextMenuEventArgs ev)
                {
                    ev.Handled = true;
                    ShowNoteContextMenu();
                };
                _notePlaceholder.Visibility = string.IsNullOrEmpty(Model.NoteContent) ? Visibility.Visible : Visibility.Collapsed;
                noteContainer.Children.Add(_noteEditor);

                if (Model.IsCollapsed)
                {
                    noteContainer.Visibility = Visibility.Collapsed;
                }
                noteContainer.Tag = "NoteBody";
                bodyGrid.Children.Add(noteContainer);

                // Subtle bottom-right diagonal resize mark ("//") hugging the rounded corner just like ClearDesk
                _noteResizeDecor = new Canvas();
                _noteResizeDecor.Width = 14;
                _noteResizeDecor.Height = 14;
                _noteResizeDecor.HorizontalAlignment = HorizontalAlignment.Right;
                _noteResizeDecor.VerticalAlignment = VerticalAlignment.Bottom;
                _noteResizeDecor.Margin = new Thickness(0, 0, 8, 8);
                _noteResizeDecor.IsHitTestVisible = false;
                _noteResizeDecor.Children.Add(new Line { X1 = 2, Y1 = 13, X2 = 13, Y2 = 2, Stroke = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                _noteResizeDecor.Children.Add(new Line { X1 = 7.5, Y1 = 13, X2 = 13, Y2 = 7.5, Stroke = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                if (Model.IsCollapsed) _noteResizeDecor.Visibility = Visibility.Collapsed;
                bodyGrid.Children.Add(_noteResizeDecor);
            }
            else if (Model.IsMonitor)
            {
                _scrollViewer.Visibility = Visibility.Collapsed;
                _emptyHint.Visibility = Visibility.Collapsed;

                _monitorView = new MonitorPanelView(Model);
                _monitorScroll = new ScrollViewer();
                _monitorScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                _monitorScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                _monitorScroll.Template = BuildOverlayScrollViewerTemplate();
                _monitorScroll.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
                _monitorScroll.Focusable = false;
                _monitorScroll.FocusVisualStyle = null;
                _monitorScroll.Resources.Add(typeof(ScrollBar), BuildSlimScrollBarStyle(false));
                _monitorScroll.Content = _monitorView;
                _monitorScroll.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    ShowMonitorContextMenu();
                };
                if (Model.IsCollapsed)
                {
                    _monitorScroll.Visibility = Visibility.Collapsed;
                }
                bodyGrid.Children.Add(_monitorScroll);
                if (!Model.IsHidden)
                {
                    StartMonitorTelemetry();
                }
            }
            else if (Model.IsCollapsed)
            {
                _scrollViewer.Visibility = Visibility.Collapsed;
                _emptyHint.Visibility = Visibility.Collapsed;
            }

            layout.Children.Add(bodyGrid);
            _rootBorder.Child = layout;
            outerGrid.Children.Add(_rootBorder);

            _resizeLayer = BuildResizeLayer();
            outerGrid.Children.Add(_resizeLayer);

            Content = outerGrid;
        }

        private Grid BuildMonitorEmblem()
        {
            Grid g = new Grid { Width = 14, Height = 14 };
            Viewbox vb = new Viewbox { Width = 14, Height = 14, Stretch = Stretch.Uniform };
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse("M2.5,12 H6.5 L9.2,5.5 L14.2,18.5 L17,12 H21.5");
            p.Stroke = Brushes.White;
            p.StrokeThickness = 2.0;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Width = 24;
            p.Height = 24;
            vb.Child = p;
            g.Children.Add(vb);
            g.Tag = p;
            return g;
        }

        public void PauseMonitorIfNeeded()
        {
            if (_monitorTimer != null) _monitorTimer.Stop();
            if (_monitorView != null) _monitorView.SetExternalPause(true);
        }

        public void SetMonitorAnimationsPaused(bool paused)
        {
            if (!Model.IsMonitor) return;
            if (_monitorView != null) _monitorView.SetExternalPause(paused);
            if (_monitorTimer != null && !Model.IsHidden)
            {
                if (paused) _monitorTimer.Stop();
                else if (!_monitorTimer.IsEnabled) _monitorTimer.Start();
            }
        }

        public void ResumeMonitorIfNeeded()
        {
            if (!Model.IsMonitor) return;
            if (_monitorView != null) _monitorView.SetExternalPause(false);
            if (_monitorTimer != null)
            {
                if (!_monitorTimer.IsEnabled) _monitorTimer.Start();
                TriggerMonitorSample();
            }
            else
            {
                StartMonitorTelemetry();
            }
        }

        private void StartMonitorTelemetry()
        {
            if (_monitorService == null)
            {
                _monitorService = new SystemMonitorService();
            }
            if (_monitorTimer == null)
            {
                _monitorTimer = new DispatcherTimer();
                int ms = (Model.MonitorRefreshMs >= 500 && Model.MonitorRefreshMs <= 5000) ? Model.MonitorRefreshMs : 1000;
                _monitorTimer.Interval = TimeSpan.FromMilliseconds(ms);
                _monitorTimer.Tick += delegate { TriggerMonitorSample(); };
                _monitorTimer.Start();
            }

            // Take a quick first reading 260ms after launch so delta CPU/network metrics appear immediately
            DispatcherTimer firstTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            firstTick.Tick += delegate
            {
                firstTick.Stop();
                TriggerMonitorSample();
            };
            firstTick.Start();
        }

        private void TriggerMonitorSample()
        {
            if (!Model.IsMonitor || _monitorService == null || _monitorView == null) return;
            if (Visibility != Visibility.Visible) return;
            if (_monitorSampling) return;

            _monitorSampling = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                SystemSnapshot snap = null;
                try
                {
                    if (_monitorService != null) snap = _monitorService.Sample();
                }
                catch { }
                finally
                {
                    _monitorSampling = false;
                }

                if (snap != null)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_monitorView != null)
                        {
                            _monitorView.UpdateSnapshot(snap);
                        }
                        if (_monitorSummaryText != null)
                        {
                            _monitorSummaryText.Text = MonitorPanelView.BuildCollapsedSummary(snap);
                        }
                    }));
                }
            });
        }

        private Grid BuildNoteEmblem()
        {
            Grid g = new Grid { Width = 13, Height = 13 };
            Viewbox vb = new Viewbox { Width = 13, Height = 13, Stretch = Stretch.Uniform };
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse("M5,3 H19 A2,2 0 0,1 21,5 V15 L15,21 H5 A2,2 0 0,1 3,19 V5 A2,2 0 0,1 5,3 Z M14,21 V15 H21 M7.5,8.5 H16.5 M7.5,12.5 H13.5");
            p.Stroke = Brushes.White;
            p.StrokeThickness = 1.8;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Width = 24;
            p.Height = 24;
            vb.Child = p;
            g.Children.Add(vb);
            g.Tag = p;
            return g;
        }

        private Grid BuildMiniGridGlyph()
        {
            Grid g = new Grid();
            g.Width = 12;
            g.Height = 12;
            for (int r = 0; r < 3; r++) g.RowDefinitions.Add(new RowDefinition());
            for (int c = 0; c < 3; c++) g.ColumnDefinitions.Add(new ColumnDefinition());

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Rectangle dot = new Rectangle();
                    dot.Width = 2.6;
                    dot.Height = 2.6;
                    dot.RadiusX = 0.7;
                    dot.RadiusY = 0.7;
                    dot.Fill = Brushes.White;
                    Grid.SetRow(dot, r);
                    Grid.SetColumn(dot, c);
                    g.Children.Add(dot);
                }
            }
            return g;
        }

        /// <summary>
        /// Overlay ScrollViewer template so the slim vertical scrollbar floats cleanly inside the right padding
        /// when content overflows WITHOUT shifting the 4-column icon symmetry by even 1 pixel.
        /// </summary>
        private static ControlTemplate BuildOverlayScrollViewerTemplate()
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollViewer'>" +
                "  <Grid Background='{TemplateBinding Background}'>" +
                "    <ScrollContentPresenter x:Name='PART_ScrollContentPresenter' " +
                "                            CanContentScroll='{TemplateBinding CanContentScroll}' " +
                "                            CanHorizontallyScroll='False' " +
                "                            CanVerticallyScroll='True' " +
                "                            Margin='{TemplateBinding Padding}'/>" +
                "    <ScrollBar x:Name='PART_VerticalScrollBar' " +
                "               HorizontalAlignment='Right' " +
                "               VerticalAlignment='Stretch' " +
                "               Margin='0,6,7,12' " +
                "               Orientation='Vertical' " +
                "               Cursor='Arrow' " +
                "               Value='{Binding VerticalOffset, Mode=OneWay, RelativeSource={RelativeSource TemplatedParent}}' " +
                "               Maximum='{TemplateBinding ScrollableHeight}' " +
                "               ViewportSize='{TemplateBinding ViewportHeight}' " +
                "               Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'/>" +
                "  </Grid>" +
                "</ControlTemplate>";
            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private static Style BuildSlimScrollBarStyle(bool isLight)
        {
            string restBg = isLight ? "#440F172A" : "#66FFFFFF";
            string hoverBg = isLight ? "#820F172A" : "#B8FFFFFF";
            string xaml = string.Format(
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
                "  <Setter Property='Width' Value='5'/>" +
                "  <Setter Property='MinWidth' Value='5'/>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollBar'>" +
                "        <Grid Background='Transparent'>" +
                "          <Track Name='PART_Track' IsDirectionReversed='True'>" +
                "            <Track.Thumb>" +
                "              <Thumb Cursor='Hand'>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Border x:Name='Pill' CornerRadius='2.5' Background='{0}'/>" +
                "                    <ControlTemplate.Triggers>" +
                "                      <Trigger Property='IsMouseOver' Value='True'>" +
                "                        <Setter TargetName='Pill' Property='Background' Value='{1}'/>" +
                "                      </Trigger>" +
                "                      <Trigger Property='IsDragging' Value='True'>" +
                "                        <Setter TargetName='Pill' Property='Background' Value='{1}'/>" +
                "                      </Trigger>" +
                "                    </ControlTemplate.Triggers>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>",
                restBg, hoverBg);
            return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private Button CreateVectorHeaderButton(string pathData, string tooltip, bool ringed)
        {
            Button btn = CreateCircleHeaderButton("", tooltip, ringed);
            Viewbox vb = new Viewbox();
            vb.Width = ringed ? 13 : 13;
            vb.Height = ringed ? 13 : 13;
            vb.Stretch = Stretch.Uniform;

            System.Windows.Shapes.Path path = new System.Windows.Shapes.Path();
            path.Data = Geometry.Parse(pathData);
            path.Stroke = Brushes.White;
            path.StrokeThickness = 1.6;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
            path.Width = 24;
            path.Height = 24;
            vb.Child = path;

            btn.Content = vb;
            btn.Tag = path;
            return btn;
        }

        private Button CreateCircleHeaderButton(string glyph, string tooltip, bool ringed)
        {
            Button btn = new Button();
            btn.Content = glyph;
            btn.ToolTip = tooltip;
            btn.Width = ringed ? 28 : 26;
            btn.Height = ringed ? 28 : 26;
            btn.Margin = new Thickness(4, 0, 0, 0);
            btn.Cursor = Cursors.Hand;
            btn.FontSize = ringed ? 12 : 14;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Focusable = false;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            bd.SetValue(Border.BackgroundProperty, ringed ? (Brush)new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)) : Brushes.Transparent);
            if (ringed)
            {
                bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)));
                bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            }

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hoverTrig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrig.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)), "bd"));
            tpl.Triggers.Add(hoverTrig);

            btn.Template = tpl;
            return btn;
        }

        private void ToggleSearchBar()
        {
            if (Model.IsCollapsed)
            {
                ToggleCollapse();
            }

            if (_searchBarContainer.Visibility == Visibility.Visible)
            {
                CloseSearchBar();
            }
            else
            {
                _searchBarContainer.Visibility = Visibility.Visible;
                Activate();
                _searchBox.Focus();
            }
        }

        private void CloseSearchBar()
        {
            _searchBox.Text = "";
            _searchQuery = "";
            _searchBarContainer.Visibility = Visibility.Collapsed;
            RefreshItems();
            SendToDesktopBottom();
        }

        private Grid BuildResizeLayer()
        {
            Grid g = new Grid();
            double grip = 6;
            double corner = 18;

            AddResizeGrip(g, "L", HorizontalAlignment.Left, VerticalAlignment.Stretch, grip, double.NaN, Cursors.SizeWE);
            AddResizeGrip(g, "R", HorizontalAlignment.Right, VerticalAlignment.Stretch, grip, double.NaN, Cursors.SizeWE);
            AddResizeGrip(g, "T", HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, grip, Cursors.SizeNS);
            AddResizeGrip(g, "B", HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, grip, Cursors.SizeNS);

            AddResizeGrip(g, "TL", HorizontalAlignment.Left, VerticalAlignment.Top, corner, corner, Cursors.SizeNWSE);
            AddResizeGrip(g, "TR", HorizontalAlignment.Right, VerticalAlignment.Top, corner, corner, Cursors.SizeNESW);
            AddResizeGrip(g, "BL", HorizontalAlignment.Left, VerticalAlignment.Bottom, corner, corner, Cursors.SizeNESW);
            AddResizeGrip(g, "BR", HorizontalAlignment.Right, VerticalAlignment.Bottom, corner, corner, Cursors.SizeNWSE);

            return g;
        }

        private void AddResizeGrip(Grid parent, string edge, HorizontalAlignment ha, VerticalAlignment va, double w, double h, Cursor cursor)
        {
            Border b = new Border();
            // 1/255 alpha ensures Win32 WS_EX_LAYERED hit-testing catches even rounded corner arcs cleanly
            b.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
            b.HorizontalAlignment = ha;
            b.VerticalAlignment = va;
            if (!double.IsNaN(w)) b.Width = w;
            if (!double.IsNaN(h)) b.Height = h;
            b.Cursor = cursor;
            b.Tag = edge;
            b.MouseLeftButtonDown += OnResizeMouseDown;
            b.MouseMove += OnResizeMouseMove;
            b.MouseLeftButtonUp += OnResizeMouseUp;
            parent.Children.Add(b);
        }

        public void ApplyThemeAndGlass(bool fastDragMode)
        {
            ThemePalette palette = ThemePalette.Get(_manager.Config.Theme);
            double opacity = Math.Max(0.25, Math.Min(0.98, _manager.Config.Opacity));
            byte alpha = (byte)(opacity * 255);

            int radius = _manager.Config.CornerRadius;
            bool isLiquidGlass = string.Equals(palette.Name, "LiquidGlass", StringComparison.OrdinalIgnoreCase);

            _blurBorder.CornerRadius = new CornerRadius(radius);
            _rootBorder.CornerRadius = new CornerRadius(radius);
            _headerBorder.CornerRadius = new CornerRadius(radius, radius, 0, 0);

            if (isLiquidGlass)
            {
                // All bevel refraction, chromatic rim dispersion & directional Fresnel specular highlights
                // are rendered seamlessly in the physical optical backdrop without plastic overlay seams.
                _rootBorder.BorderThickness = new Thickness(0);
                _rootBorder.BorderBrush = Brushes.Transparent;
            }
            else
            {
                _rootBorder.BorderThickness = new Thickness(1);
                _rootBorder.BorderBrush = BrushFromHex(palette.BorderHex);
            }
            // Keep header seamlessly transparent so there is zero color band or seam when expanded/collapsed
            _headerBorder.Background = Brushes.Transparent;
            _titleText.Foreground = BrushFromHex(palette.TitleTextHex);
            _countBadge.Foreground = BrushFromHex(palette.SubTextHex);
            _emptyHint.Foreground = BrushFromHex(palette.SubTextHex);

            SolidColorBrush glyphBrush = BrushFromHex(palette.TitleTextHex);
            try
            {
                if (!string.IsNullOrEmpty(Model.AccentColor) && palette.Name != "Crystal" && !isLiquidGlass)
                {
                    glyphBrush = BrushFromHex(Model.AccentColor);
                }
            }
            catch { }

            foreach (UIElement el in _gridIconGlyph.Children)
            {
                Rectangle r = el as Rectangle;
                if (r != null) r.Fill = glyphBrush;
            }
            System.Windows.Shapes.Path emblemPath = _gridIconGlyph.Tag as System.Windows.Shapes.Path;
            if (emblemPath != null) emblemPath.Stroke = glyphBrush;

            if (Model.IsNote && _noteEditor != null)
            {
                SolidColorBrush noteFg = BrushFromHex(palette.ItemTextHex);
                double nfs = Model.NoteFontSize > 0 ? Model.NoteFontSize : 14.5;
                _noteEditor.Foreground = noteFg;
                _noteEditor.CaretBrush = noteFg;
                _noteEditor.FontSize = nfs;
                TextBlock.SetLineHeight(_noteEditor, nfs * 1.56);
                if (_notePlaceholder != null)
                {
                    _notePlaceholder.Foreground = BrushFromHex(palette.SubTextHex);
                    _notePlaceholder.FontSize = nfs;
                    _notePlaceholder.LineHeight = nfs * 1.56;
                }
                if (_noteResizeDecor != null)
                {
                    SolidColorBrush gripStroke = (palette.Name == "Light")
                        ? new SolidColorBrush(Color.FromArgb(120, 15, 23, 42))
                        : new SolidColorBrush(Color.FromArgb(165, 255, 255, 255));
                    foreach (UIElement ln in _noteResizeDecor.Children)
                    {
                        Line l = ln as Line;
                        if (l != null) l.Stroke = gripStroke;
                    }
                }
            }

            bool isLightPalette = (palette.Name == "Light");
            Style sbStyle = BuildSlimScrollBarStyle(isLightPalette);
            if (_scrollViewer != null) _scrollViewer.Resources[typeof(ScrollBar)] = sbStyle;
            if (_noteEditor != null) _noteEditor.Resources[typeof(ScrollBar)] = sbStyle;
            if (_monitorScroll != null) _monitorScroll.Resources[typeof(ScrollBar)] = sbStyle;
            if (_monitorView != null) _monitorView.ApplyTheme(palette);
            if (_monitorSummaryText != null) _monitorSummaryText.Foreground = BrushFromHex(palette.SubTextHex);
            if (Model.IsMonitor)
            {
                System.Windows.Media.Effects.Effect hdrFx = palette.UseTextShadow
                    ? new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.42 }
                    : null;
                _titleText.Effect = hdrFx;
                _gridIconGlyph.Effect = hdrFx;
            }

            if (isLightPalette)
            {
                _searchBox.Foreground = new SolidColorBrush(Color.FromRgb(24, 24, 27));
                _searchBox.CaretBrush = new SolidColorBrush(Color.FromRgb(24, 24, 27));
                _searchBarContainer.CornerRadius = new CornerRadius(10);
                _searchBarContainer.Background = new SolidColorBrush(Color.FromArgb(95, 255, 255, 255));
                _searchBarContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0));
            }
            else if (isLiquidGlass)
            {
                _searchBox.Foreground = Brushes.White;
                _searchBox.CaretBrush = Brushes.White;
                _searchBarContainer.CornerRadius = new CornerRadius(14);
                _searchBarContainer.Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
                _searchBarContainer.BorderBrush = CreateLiquidGlassOuterRimBrush();
            }
            else
            {
                _searchBox.Foreground = Brushes.White;
                _searchBox.CaretBrush = Brushes.White;
                _searchBarContainer.CornerRadius = new CornerRadius(10);
                _searchBarContainer.Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
                _searchBarContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255));
            }

            SolidColorBrush hdrFg = BrushFromHex(palette.TitleTextHex);
            foreach (UIElement el in _headerActions.Children)
            {
                Button btn = el as Button;
                if (btn != null)
                {
                    btn.Foreground = hdrFg;
                    System.Windows.Shapes.Path iconPath = btn.Tag as System.Windows.Shapes.Path;
                    if (iconPath != null) iconPath.Stroke = hdrFg;
                }
            }

            ApplyGlassOnly(fastDragMode);
            UpdateLockVisualState();
            RefreshItems();
        }

        private bool IsEffectivelyLocked()
        {
            // Sticky notes and performance monitors have their own independent lock state; global fence lock never affects them
            if (Model.IsNote || Model.IsMonitor) return Model.IsLocked;
            return _manager.Config.LockLayout || Model.IsLocked;
        }

        private void ToggleSingleNoteLock()
        {
            Model.IsLocked = !Model.IsLocked;
            UpdateLockVisualState();
            _manager.SaveConfigDebounced();
        }

        private void ToggleSingleFenceLock()
        {
            if (IsEffectivelyLocked())
            {
                // Unlock ONLY this single fence; if global LockLayout was on, keep other fences locked individually
                if (_manager.Config.LockLayout)
                {
                    _manager.UnlockSingleFromGlobal(Model.Id);
                }
                else
                {
                    Model.IsLocked = false;
                    UpdateLockVisualState();
                    _manager.SaveConfigDebounced();
                }
            }
            else
            {
                Model.IsLocked = true;
                UpdateLockVisualState();
                _manager.SaveConfigDebounced();
            }
        }

        private void ToggleGlobalLock()
        {
            _manager.SetGlobalLock(!IsEffectivelyLocked());
        }

        private void UpdateLockVisualState()
        {
            bool locked = IsEffectivelyLocked();
            if (_headerBorder != null)
            {
                _headerBorder.Cursor = locked ? Cursors.Arrow : Cursors.SizeAll;
            }
            if (_resizeLayer != null)
            {
                _resizeLayer.IsHitTestVisible = !locked;
            }
            if (_noteResizeDecor != null)
            {
                _noteResizeDecor.Visibility = (locked || (Model.IsCollapsed && !_isTemporarilyUnrolled))
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
            if (_noteLockBtn != null)
            {
                UpdateVectorButtonPath(_noteLockBtn, locked ? LockedIconPath : UnlockedIconPath);
                if (Model.IsMonitor)
                {
                    _noteLockBtn.ToolTip = locked
                        ? Loc.T("此监控面板已锁定（点击解锁移动与缩放）", "Monitor locked (click to unlock move & resize)")
                        : Loc.T("此监控面板未锁定（点击锁定位置）", "Monitor unlocked (click to lock position)");
                }
                else
                {
                    _noteLockBtn.ToolTip = locked
                        ? Loc.T("此便签已锁定（点击解锁移动与缩放）", "Note locked (click to unlock move & resize)")
                        : Loc.T("此便签未锁定（点击锁定位置）", "Note unlocked (click to lock position)");
                }
                _noteLockBtn.Opacity = locked ? 0.95 : 0.65;
            }
        }

        public void RefreshLanguage()
        {
            if (_portalBadge != null)
            {
                _portalBadge.ToolTip = Loc.T("点击打开映射文件夹", "Click to open mirrored folder");
                TextBlock lbl = _portalBadge.Child as TextBlock;
                if (lbl != null) lbl.Text = Loc.T("映射", "Portal");
            }
            if (_searchBtn != null) _searchBtn.ToolTip = Loc.T("在当前格子内搜索", "Search in this box");
            if (_collapseBtn != null) _collapseBtn.ToolTip = Loc.T("卷起折叠 / 展开（也可双击标题栏）", "Roll up / Expand (or double-click header)");
            if (_dropOverlay != null)
            {
                TextBlock dt = _dropOverlay.Child as TextBlock;
                if (dt != null) dt.Text = Loc.T("松开鼠标放入此格子", "Drop to add to this box");
            }
            if (_notePlaceholder != null)
            {
                _notePlaceholder.Text = Loc.T("点击此处输入便签内容...\n支持多行记事、自动保存", "Click here to take notes...\nMulti-line text, auto-saved");
            }
            if (_monitorView != null)
            {
                _monitorView.RefreshLanguage();
            }
            UpdateLockVisualState();
            UpdateEmptyHintVisibility();
        }

        /// <summary>
        /// Renders anti-aliased frosted glass via cached blurred wallpaper + luminous WPF glass tint.
        /// 100% smooth rounded corners (both expanded & collapsed) and 144fps zero-lag drag on Win10.
        /// </summary>
        private void ApplyGlassOnly(bool fastDragMode)
        {
            ThemePalette palette = ThemePalette.Get(_manager.Config.Theme);
            double opacity = Math.Max(0.08, Math.Min(0.95, _manager.Config.Opacity));
            byte tintAlpha = (byte)Math.Round(opacity * 255);

            // Real physical Apple Liquid Glass optical refraction backdrop
            if (palette.Name == "LiquidGlass")
            {
                if (!fastDragMode && _manager.Config.EnableAcrylicBlur)
                {
                    double screenW = SystemParameters.PrimaryScreenWidth;
                    double screenH = SystemParameters.PrimaryScreenHeight;
                    double curW = ActualWidth > 0 ? ActualWidth : Width;
                    double curH = ActualHeight > 0 ? ActualHeight : Height;
                    BitmapSource liquidCard = WallpaperBlurService.RenderLiquidGlassCard(
                        Left, Top, curW, curH, screenW, screenH, _manager.Config.CornerRadius, opacity);
                    if (liquidCard != null)
                    {
                        _liquidGlassBrush = new ImageBrush(liquidCard);
                        _liquidGlassBrush.Stretch = Stretch.Fill;
                        _blurBorder.Background = _liquidGlassBrush;
                        _rootBorder.Background = Brushes.Transparent;
                        return;
                    }
                }

                // Ultra-fast drag fallback: keep 144fps smooth during active window move
                if (_manager.Config.EnableAcrylicBlur)
                {
                    BitmapSource blurredWall = WallpaperBlurService.GetBlurredWallpaper();
                    if (blurredWall != null)
                    {
                        if (_wallpaperBlurBrush == null || _wallpaperBlurBrush.ImageSource != blurredWall)
                        {
                            _wallpaperBlurBrush = new ImageBrush(blurredWall);
                            _wallpaperBlurBrush.Stretch = Stretch.Fill;
                            _wallpaperBlurBrush.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
                        }
                        _wallpaperBlurBrush.Opacity = 0.65;
                        _blurBorder.Background = _wallpaperBlurBrush;
                        UpdateWallpaperBlurViewport();
                    }
                }
                else
                {
                    _blurBorder.Background = Brushes.Transparent;
                }
                _rootBorder.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Min(70, Math.Max(16, (int)(tintAlpha * 0.45))), 255, 255, 255));
                return;
            }

            // Backdrop: real frosted wallpaper blur inside anti-aliased rounded corners
            if (_manager.Config.EnableAcrylicBlur)
            {
                BitmapSource blurredWall = WallpaperBlurService.GetBlurredWallpaper();
                if (blurredWall != null)
                {
                    if (_wallpaperBlurBrush == null || _wallpaperBlurBrush.ImageSource != blurredWall)
                    {
                        _wallpaperBlurBrush = new ImageBrush(blurredWall);
                        _wallpaperBlurBrush.Stretch = Stretch.Fill;
                        _wallpaperBlurBrush.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
                    }
                    // Subtle creamy frost opacity so card looks genuinely frosted without turning muddy
                    _wallpaperBlurBrush.Opacity = (palette.Name == "Crystal") ? 0.52 : 0.45;
                    _blurBorder.Background = _wallpaperBlurBrush;
                    UpdateWallpaperBlurViewport();
                }
                else
                {
                    _blurBorder.Background = Brushes.Transparent;
                }
            }
            else
            {
                _blurBorder.Background = Brushes.Transparent;
            }

            // Glass tint & diagonal specular liquid-glass sheen
            if (palette.Name == "Crystal")
            {
                byte topA = (byte)Math.Min(185, Math.Max(18, (int)(tintAlpha * 1.05)));
                byte midA = (byte)Math.Min(150, Math.Max(10, (int)(tintAlpha * 0.55)));
                byte botA = (byte)Math.Min(165, Math.Max(14, (int)(tintAlpha * 0.80)));
                LinearGradientBrush crystal = new LinearGradientBrush();
                crystal.StartPoint = new Point(0, 0);
                crystal.EndPoint = new Point(1, 1);
                crystal.GradientStops.Add(new GradientStop(Color.FromArgb(topA, 255, 255, 255), 0.0));
                crystal.GradientStops.Add(new GradientStop(Color.FromArgb(midA, 235, 245, 255), 0.52));
                crystal.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 255, 255, 255), 1.0));
                _rootBorder.Background = crystal;
            }
            else
            {
                byte a1 = (byte)Math.Min(240, Math.Max(28, (int)(tintAlpha * 1.10)));
                byte a2 = (byte)Math.Min(230, Math.Max(20, (int)(tintAlpha * 0.90)));
                LinearGradientBrush tinted = new LinearGradientBrush();
                tinted.StartPoint = new Point(0, 0);
                tinted.EndPoint = new Point(0, 1);
                tinted.GradientStops.Add(new GradientStop(Color.FromArgb(a1, palette.GlassR, palette.GlassG, palette.GlassB), 0.0));
                tinted.GradientStops.Add(new GradientStop(Color.FromArgb(a2, palette.GlassR, palette.GlassG, palette.GlassB), 1.0));
                _rootBorder.Background = tinted;
            }
        }

        private static LinearGradientBrush CreateLiquidGlassOuterRimBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(242, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(148, 186, 230, 253), 0.24));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(58, 255, 255, 255), 0.50));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(124, 233, 213, 255), 0.76));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(218, 255, 255, 255), 1.0));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush CreateLiquidGlassInnerRimBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.15, 0);
            b.EndPoint = new Point(0.85, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(125, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(28, 224, 242, 254), 0.45));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(18, 255, 255, 255), 0.72));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(92, 186, 230, 253), 1.0));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush CreateLiquidGlassCrownBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.5, 0);
            b.EndPoint = new Point(0.5, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(62, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(22, 240, 249, 255), 0.48));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush CreateLiquidGlassCausticBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.5, 0);
            b.EndPoint = new Point(0.5, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(18, 224, 242, 254), 0.55));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(46, 216, 243, 255), 1.0));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush CreateLiquidTileHoverBgBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(72, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(30, 224, 242, 254), 0.55));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(52, 243, 232, 255), 1.0));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush CreateLiquidTileHoverBorderBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(175, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(70, 186, 230, 253), 0.5));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(135, 255, 255, 255), 1.0));
            b.Freeze();
            return b;
        }

        private void UpdateWallpaperBlurViewport()
        {
            if (_wallpaperBlurBrush == null || !_manager.Config.EnableAcrylicBlur) return;

            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            if (screenW <= 0 || screenH <= 0) return;

            double curW = ActualWidth > 0 ? ActualWidth : Width;
            double curH = ActualHeight > 0 ? ActualHeight : Height;
            if (curW <= 0 || curH <= 0) return;

            double vx = Left / screenW;
            double vy = Top / screenH;
            double vw = curW / screenW;
            double vh = curH / screenH;

            // Clamp safely inside [0, 1] so multi-monitor or off-screen drags stay smooth
            if (vx < 0) vx = 0;
            if (vy < 0) vy = 0;
            if (vx > 0.98) vx = 0.98;
            if (vy > 0.98) vy = 0.98;
            if (vx + vw > 1.0) vw = Math.Max(0.01, 1.0 - vx);
            if (vy + vh > 1.0) vh = Math.Max(0.01, 1.0 - vy);

            _wallpaperBlurBrush.Viewbox = new Rect(vx, vy, vw, vh);
        }

        private void OnWindowLocationOrSizeChanged(object sender, EventArgs e)
        {
            UpdateWallpaperBlurViewport();
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateWallpaperBlurViewport();
            if (!_isInNativeSizeMove)
            {
                UpdateGridColumns();
                if (string.Equals(_manager.Config.Theme, "LiquidGlass", StringComparison.OrdinalIgnoreCase))
                {
                    ApplyGlassOnly(false);
                }
            }
        }

        private void UpdateGridColumns()
        {
            if (_itemsPanel == null) return;
            int iconSize = _manager.Config.IconSize;
            string spacing = _manager.Config.IconSpacing ?? "Comfortable";

            double cellPitch;
            Thickness outerPad;
            if (string.Equals(spacing, "Compact", StringComparison.OrdinalIgnoreCase))
            {
                cellPitch = iconSize + 34;
                outerPad = new Thickness(10, 6, 10, 8);
            }
            else if (string.Equals(spacing, "Spacious", StringComparison.OrdinalIgnoreCase))
            {
                cellPitch = iconSize + 62;
                outerPad = new Thickness(20, 14, 20, 16);
            }
            else
            {
                // Comfortable: calibrated to ClearDesk golden 4-column proportion & airy margin
                cellPitch = iconSize + 44;
                outerPad = new Thickness(14, 10, 14, 12);
            }

            _scrollViewer.Padding = outerPad;
            double availW = Math.Max(100, (ActualWidth > 0 ? ActualWidth : Width) - outerPad.Left - outerPad.Right - 4);
            int cols = Math.Max(1, (int)Math.Floor(availW / cellPitch));
            if (_itemsPanel.Columns != cols)
            {
                _itemsPanel.Columns = cols;
            }
        }

        // --- Native Win32 Zero-Latency Header Dragging, Double-Click Title Rename & Blank Header Collapse ---
        private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_titleEditor.Visibility == Visibility.Visible)
            {
                Point ptEd = e.GetPosition(_titleEditor);
                bool insideEditor = ptEd.X >= 0 && ptEd.X <= _titleEditor.ActualWidth
                                 && ptEd.Y >= 0 && ptEd.Y <= _titleEditor.ActualHeight;
                if (insideEditor) return;
                CommitTitleEdit();
            }

            DateTime now = DateTime.UtcNow;
            if ((now - _lastHeaderClickUtc).TotalMilliseconds <= 340)
            {
                _lastHeaderClickUtc = DateTime.MinValue;
                _isHeaderPressed = false;

                Point ptTitle = e.GetPosition(_titleText);
                bool clickedTitle = (_titleText.Visibility == Visibility.Visible)
                                 && ptTitle.X >= -6 && ptTitle.X <= _titleText.ActualWidth + 10
                                 && ptTitle.Y >= -6 && ptTitle.Y <= _titleText.ActualHeight + 6;
                if (clickedTitle)
                {
                    BeginTitleEdit();
                }
                else
                {
                    ToggleCollapse();
                }
                e.Handled = true;
                return;
            }
            _lastHeaderClickUtc = now;

            if (IsEffectivelyLocked()) return;

            _isHeaderPressed = true;
            _headerPressPoint = e.GetPosition(this);
            e.Handled = true;
        }

        private void OnHeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isHeaderPressed || IsEffectivelyLocked()) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _isHeaderPressed = false;
                return;
            }

            Point cur = e.GetPosition(this);
            if (Math.Abs(cur.X - _headerPressPoint.X) > 3 || Math.Abs(cur.Y - _headerPressPoint.Y) > 3)
            {
                _isHeaderPressed = false;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(_hwnd, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
                }
            }
        }

        private void OnHeaderMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isHeaderPressed = false;
        }

        // --- Smooth Atomic 8-Way Corner & Edge Resizing (works cleanly with AllowsTransparency=True) ---
        private void OnResizeMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsEffectivelyLocked()) return;
            if (Model.IsCollapsed && !_isTemporarilyUnrolled) return;
            if (_hwnd == IntPtr.Zero) return;

            Border grip = sender as Border;
            if (grip == null) return;

            _isResizing = true;
            _manager.SetAnyWindowInteracting(true);
            _resizeEdge = grip.Tag as string ?? "";
            _resizeStartScreenPx = PointToScreen(e.GetPosition(this));
            _resizeStartBoundsDip = new Rect(Left, Top, Width, Height);
            grip.CaptureMouse();
            e.Handled = true;
        }

        private void OnResizeMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isResizing || _hwnd == IntPtr.Zero) return;

            Point curPx = PointToScreen(e.GetPosition(this));
            double dpi = GetCurrentDpiScale();
            double dx = (curPx.X - _resizeStartScreenPx.X) / dpi;
            double dy = (curPx.Y - _resizeStartScreenPx.Y) / dpi;

            double left = _resizeStartBoundsDip.Left;
            double top = _resizeStartBoundsDip.Top;
            double width = _resizeStartBoundsDip.Width;
            double height = _resizeStartBoundsDip.Height;

            const double minW = 220;
            const double minH = 140;

            if (_resizeEdge.Contains("R")) width = Math.Max(minW, _resizeStartBoundsDip.Width + dx);
            if (_resizeEdge.Contains("B")) height = Math.Max(minH, _resizeStartBoundsDip.Height + dy);
            if (_resizeEdge.Contains("L"))
            {
                double proposedW = _resizeStartBoundsDip.Width - dx;
                if (proposedW < minW) { width = minW; left = _resizeStartBoundsDip.Right - minW; }
                else { width = proposedW; left = _resizeStartBoundsDip.Left + dx; }
            }
            if (_resizeEdge.Contains("T"))
            {
                double proposedH = _resizeStartBoundsDip.Height - dy;
                if (proposedH < minH) { height = minH; top = _resizeStartBoundsDip.Bottom - minH; }
                else { height = proposedH; top = _resizeStartBoundsDip.Top + dy; }
            }

            // Magnetic alignment & 20px gap snap during resize + live guide lines
            SnapResult snap = _manager.ComputeResizeSnap(Model.Id, _resizeEdge, left, top, width, height);
            _lastMoveSnappedX = snap.SnappedX;
            _lastMoveSnappedY = snap.SnappedY;
            left = snap.Left;
            top = snap.Top;
            width = snap.Width;
            height = snap.Height;
            _manager.ShowAlignmentGuides(snap.Guides);

            // Single atomic Win32 SetWindowPos avoids double-move flicker while keeping 144fps smoothness
            int pxL = (int)Math.Round(left * dpi);
            int pxT = (int)Math.Round(top * dpi);
            int pxW = (int)Math.Round(width * dpi);
            int pxH = (int)Math.Round(height * dpi);

            NativeMethods.SetWindowPos(
                _hwnd,
                IntPtr.Zero,
                pxL, pxT, pxW, pxH,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }

        private void OnResizeMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isResizing) return;
            _isResizing = false;
            _manager.SetAnyWindowInteracting(false);
            _manager.ClearAlignmentGuides();
            Border grip = sender as Border;
            if (grip != null && grip.IsMouseCaptured) grip.ReleaseMouseCapture();

            if (_manager.Config.SnapToGrid)
            {
                if (!_lastMoveSnappedX)
                {
                    Left = Math.Round(Left / 8.0) * 8.0;
                    Width = Math.Max(220, Math.Round(Width / 8.0) * 8.0);
                }
                if (!_lastMoveSnappedY)
                {
                    Top = Math.Round(Top / 8.0) * 8.0;
                    Height = Math.Max(140, Math.Round(Height / 8.0) * 8.0);
                }
            }

            Model.Left = Left;
            Model.Top = Top;
            Model.Width = Width;
            if (!Model.IsCollapsed)
            {
                Model.Height = Height;
                Model.ExpandedHeight = Height;
            }

            UpdateWallpaperBlurViewport();
            UpdateGridColumns();
            SendToDesktopBottom();
            _manager.SaveConfigDebounced();
            e.Handled = true;
        }

        // --- Collapse / Roll-Up & Hover-to-Unroll ---
        public void ToggleCollapse()
        {
            _hoverOpenTimer.Stop();
            _hoverCloseTimer.Stop();
            _isTemporarilyUnrolled = false;

            if (!Model.IsCollapsed)
            {
                Model.ExpandedHeight = Math.Max(160, Height);
                Model.IsCollapsed = true;
                Model.Height = CollapsedHeaderHeight;
                UpdateVectorButtonPath(_collapseBtn, "M6,9 L12,15 L18,9");
                _searchBarContainer.Visibility = Visibility.Collapsed;
                AnimateToHeight(CollapsedHeaderHeight, false);
            }
            else
            {
                Model.IsCollapsed = false;
                double targetH = Math.Max(160, Model.ExpandedHeight);
                Model.Height = targetH;
                UpdateVectorButtonPath(_collapseBtn, "M6,15 L12,9 L18,15");
                AnimateToHeight(targetH, true);
            }

            _manager.SaveConfigDebounced();
        }

        private void SetNoteBodyVisibility(Visibility vis)
        {
            if (!Model.IsNote || _noteEditor == null) return;
            FrameworkElement parent = _noteEditor.Parent as FrameworkElement;
            if (parent != null) parent.Visibility = vis;
            if (_noteResizeDecor != null)
            {
                _noteResizeDecor.Visibility = (vis == Visibility.Visible && !IsEffectivelyLocked())
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            if (_headerBorder != null)
            {
                _headerBorder.Padding = (vis == Visibility.Visible)
                    ? new Thickness(20, 12, 14, 0)
                    : new Thickness(20, 0, 14, 0);
            }
        }

        private void SetMonitorBodyVisibility(Visibility vis)
        {
            if (!Model.IsMonitor) return;
            if (_monitorScroll != null) _monitorScroll.Visibility = vis;
            if (_monitorSummaryText != null)
            {
                _monitorSummaryText.Visibility = (vis == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void AnimateToHeight(double targetHeight, bool showBody)
        {
            if (showBody)
            {
                if (Model.IsNote) SetNoteBodyVisibility(Visibility.Visible);
                else if (Model.IsMonitor) SetMonitorBodyVisibility(Visibility.Visible);
                else
                {
                    _scrollViewer.Visibility = Visibility.Visible;
                    UpdateEmptyHintVisibility();
                }
            }

            int r = _manager.Config.CornerRadius;
            _headerBorder.CornerRadius = showBody
                ? new CornerRadius(r, r, 0, 0)
                : new CornerRadius(r);

            DoubleAnimation anim = new DoubleAnimation();
            anim.From = Height;
            anim.To = targetHeight;
            anim.Duration = TimeSpan.FromMilliseconds(165);
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            anim.FillBehavior = FillBehavior.Stop;
            anim.Completed += delegate
            {
                BeginAnimation(HeightProperty, null);
                Height = targetHeight;
                if (!showBody)
                {
                    if (Model.IsNote) SetNoteBodyVisibility(Visibility.Collapsed);
                    else if (Model.IsMonitor) SetMonitorBodyVisibility(Visibility.Collapsed);
                    else
                    {
                        _scrollViewer.Visibility = Visibility.Collapsed;
                        _emptyHint.Visibility = Visibility.Collapsed;
                    }
                }
                UpdateWallpaperBlurViewport();
            };

            BeginAnimation(HeightProperty, anim);
        }

        private void OnWindowMouseEnter(object sender, MouseEventArgs e)
        {
            _headerActions.Opacity = 1.0;
            _hoverCloseTimer.Stop();
            if (Model.IsCollapsed && _manager.Config.HoverToUnroll && !_isTemporarilyUnrolled)
            {
                _hoverOpenTimer.Start();
            }
        }

        private void OnWindowMouseLeave(object sender, MouseEventArgs e)
        {
            _headerActions.Opacity = 0.82;
            _hoverOpenTimer.Stop();
            if (Model.IsCollapsed && _isTemporarilyUnrolled)
            {
                _hoverCloseTimer.Start();
            }
        }

        // --- Polished HD Icon Rendering ---
        public void RefreshItems()
        {
            _titleText.Text = Model.Title;
            Title = Model.Title;
            if (Model.IsNote || Model.IsMonitor)
            {
                _portalBadge.Visibility = Visibility.Collapsed;
                _countBadge.Text = "";
                if (Model.IsMonitor && _monitorView != null)
                {
                    _monitorView.ApplyModuleVisibility();
                }
                return;
            }
            _portalBadge.Visibility = Model.IsFolderPortal ? Visibility.Visible : Visibility.Collapsed;

            List<FenceItemModel> allItems = GetDisplayItems();
            _countBadge.Text = allItems.Count > 0 ? allItems.Count.ToString() : "";

            List<FenceItemModel> filtered = allItems;
            if (!string.IsNullOrEmpty(_searchQuery))
            {
                string q = _searchQuery;
                filtered = allItems.Where(delegate(FenceItemModel x)
                {
                    string name = x.DisplayName ?? "";
                    return name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                }).ToList();
            }

            ThemePalette palette = ThemePalette.Get(_manager.Config.Theme);
            int iconSize = _manager.Config.IconSize;
            string iconStyle = _manager.Config.IconStyle ?? "HDOriginal";
            string spacing = _manager.Config.IconSpacing ?? "Comfortable";
            bool useGlassSquircle = string.Equals(iconStyle, "GlassSquircle", StringComparison.OrdinalIgnoreCase);
            bool normalizeHd = !string.Equals(iconStyle, "Classic", StringComparison.OrdinalIgnoreCase);
            bool useModernFolders = _manager.Config.UseModernFolderIcons;

            UpdateGridColumns();
            double tileWidth = string.Equals(spacing, "Compact", StringComparison.OrdinalIgnoreCase)
                ? Math.Max(74, iconSize + 30)
                : (string.Equals(spacing, "Spacious", StringComparison.OrdinalIgnoreCase)
                    ? Math.Max(102, iconSize + 54)
                    : Math.Max(86, iconSize + 40));

            _itemsPanel.Children.Clear();
            foreach (FenceItemModel item in filtered)
            {
                _itemsPanel.Children.Add(CreateItemTile(item, palette, iconSize, tileWidth, spacing, useGlassSquircle, normalizeHd, useModernFolders));
            }

            UpdateEmptyHintVisibility();
        }

        private void UpdateEmptyHintVisibility()
        {
            if (Model.IsNote || Model.IsMonitor || (Model.IsCollapsed && !_isTemporarilyUnrolled))
            {
                _emptyHint.Visibility = Visibility.Collapsed;
                return;
            }

            if (_itemsPanel.Children.Count == 0)
            {
                if (!string.IsNullOrEmpty(_searchQuery))
                {
                    _emptyHint.Text = Loc.F("未找到匹配「{0}」的项目", "No items matching \"{0}\"", _searchQuery);
                }
                else
                {
                    _emptyHint.Text = Model.IsFolderPortal
                        ? (Directory.Exists(Model.PortalPath)
                            ? Loc.T("映射文件夹为空\n拖入文件即可放入该目录", "Mirrored folder is empty\nDrop files here to add them")
                            : Loc.T("映射文件夹路径不存在\n请右键重新选择文件夹", "Mirrored folder path not found\nRight-click to choose a folder"))
                        : Loc.T("将桌面图标、文件或文件夹拖到这里\n双击标题栏可卷起折叠", "Drag desktop icons, files or folders here\nDouble-click header to roll up");
                }
                _emptyHint.Visibility = Visibility.Visible;
            }
            else
            {
                _emptyHint.Visibility = Visibility.Collapsed;
            }
        }

        private List<FenceItemModel> GetDisplayItems()
        {
            List<FenceItemModel> items = new List<FenceItemModel>();

            if (Model.IsFolderPortal)
            {
                if (!string.IsNullOrEmpty(Model.PortalPath) && Directory.Exists(Model.PortalPath))
                {
                    try
                    {
                        foreach (string dir in Directory.GetDirectories(Model.PortalPath))
                        {
                            DirectoryInfo di = new DirectoryInfo(dir);
                            if ((di.Attributes & FileAttributes.Hidden) != 0 || (di.Attributes & FileAttributes.System) != 0)
                                continue;
                            items.Add(new FenceItemModel(dir, IconService.GetFriendlyDisplayName(dir)));
                        }
                        foreach (string file in Directory.GetFiles(Model.PortalPath))
                        {
                            FileInfo fi = new FileInfo(file);
                            if ((fi.Attributes & FileAttributes.Hidden) != 0 || (fi.Attributes & FileAttributes.System) != 0)
                                continue;
                            if (string.Equals(fi.Name, "desktop.ini", StringComparison.OrdinalIgnoreCase))
                                continue;
                            items.Add(new FenceItemModel(file, IconService.GetFriendlyDisplayName(file)));
                        }
                    }
                    catch { }
                }
            }
            else if (Model.Items != null)
            {
                items.AddRange(Model.Items);
            }

            return SortItems(items);
        }

        private List<FenceItemModel> SortItems(List<FenceItemModel> items)
        {
            if (string.Equals(Model.SortMode, "NameAsc", StringComparison.OrdinalIgnoreCase))
            {
                return items.OrderBy(delegate(FenceItemModel x) { return x.DisplayName; }, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            if (string.Equals(Model.SortMode, "Type", StringComparison.OrdinalIgnoreCase))
            {
                return items
                    .OrderBy(delegate(FenceItemModel x) { return Directory.Exists(x.Path) ? "0" : "1"; })
                    .ThenBy(delegate(FenceItemModel x) { return System.IO.Path.GetExtension(x.Path) ?? ""; }, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(delegate(FenceItemModel x) { return x.DisplayName; }, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
            if (string.Equals(Model.SortMode, "ModifiedDesc", StringComparison.OrdinalIgnoreCase))
            {
                return items.OrderByDescending(delegate(FenceItemModel x)
                {
                    try
                    {
                        if (Directory.Exists(x.Path)) return Directory.GetLastWriteTimeUtc(x.Path);
                        if (File.Exists(x.Path)) return File.GetLastWriteTimeUtc(x.Path);
                    }
                    catch { }
                    return DateTime.MinValue;
                }).ToList();
            }
            return items;
        }

        private static void UpdateVectorButtonPath(Button btn, string pathData)
        {
            if (btn == null) return;
            System.Windows.Shapes.Path p = btn.Tag as System.Windows.Shapes.Path;
            if (p != null) p.Data = Geometry.Parse(pathData);
        }

        private double GetCurrentDpiScale()
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                return src.CompositionTarget.TransformToDevice.M11;
            }
            return 1.0;
        }

        private Border CreateItemTile(
            FenceItemModel item,
            ThemePalette palette,
            int iconSize,
            double tileWidth,
            string spacing,
            bool useGlassSquircle,
            bool normalizeHd,
            bool useModernFolders)
        {
            double vMargin = string.Equals(spacing, "Compact", StringComparison.OrdinalIgnoreCase)
                ? 2
                : (string.Equals(spacing, "Spacious", StringComparison.OrdinalIgnoreCase) ? 8 : 4);
            double hMargin = string.Equals(spacing, "Compact", StringComparison.OrdinalIgnoreCase)
                ? 1
                : (string.Equals(spacing, "Spacious", StringComparison.OrdinalIgnoreCase) ? 4 : 2);

            Border tile = new Border();
            tile.HorizontalAlignment = HorizontalAlignment.Stretch;
            tile.VerticalAlignment = VerticalAlignment.Top;
            tile.Margin = new Thickness(hMargin, vMargin, hMargin, vMargin);
            tile.Padding = new Thickness(4, 6, 4, 6);
            tile.CornerRadius = new CornerRadius(12);
            tile.Background = Brushes.Transparent;
            tile.BorderBrush = Brushes.Transparent;
            tile.BorderThickness = new Thickness(1.5);
            tile.Cursor = Cursors.Hand;
            tile.Tag = item;
            tile.ToolTip = item.DisplayName;

            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            stack.HorizontalAlignment = HorizontalAlignment.Center;

            // Icon visual host with smooth scale-on-hover transform
            ScaleTransform iconScale = new ScaleTransform(1.0, 1.0);
            Border iconHost = new Border();
            iconHost.HorizontalAlignment = HorizontalAlignment.Center;
            iconHost.RenderTransformOrigin = new Point(0.5, 0.5);
            iconHost.RenderTransform = iconScale;

            double dpiScale = GetCurrentDpiScale();
            int effectiveImgSize = useGlassSquircle ? Math.Max(24, iconSize - 8) : iconSize;

            Image img = new Image();
            img.Width = effectiveImgSize;
            img.Height = effectiveImgSize;
            img.Stretch = Stretch.Uniform;
            img.SnapsToDevicePixels = true;
            img.UseLayoutRounding = true;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.Fant);
            img.Source = IconService.GetIcon(item.Path, item.CustomIconPath, useModernFolders, normalizeHd, effectiveImgSize, dpiScale);
            img.HorizontalAlignment = HorizontalAlignment.Center;
            img.VerticalAlignment = VerticalAlignment.Center;

            if (useGlassSquircle)
            {
                double boxSize = iconSize + 10;
                iconHost.Width = boxSize;
                iconHost.Height = boxSize;
                iconHost.CornerRadius = new CornerRadius(Math.Round(boxSize * 0.26));
                iconHost.Background = BrushFromHex(palette.SquircleBgHex);
                iconHost.BorderBrush = BrushFromHex(palette.SquircleBorderHex);
                iconHost.BorderThickness = new Thickness(1);
                iconHost.Padding = new Thickness(6);
                iconHost.Child = img;
            }
            else
            {
                iconHost.Width = iconSize;
                iconHost.Height = iconSize;
                iconHost.Child = img;
            }

            stack.Children.Add(iconHost);

            TextBlock lbl = new TextBlock();
            lbl.Text = string.IsNullOrEmpty(item.DisplayName) ? IconService.GetFriendlyDisplayName(item.Path) : item.DisplayName;
            lbl.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            lbl.FontSize = 12;
            lbl.FontWeight = FontWeights.Normal;
            lbl.Foreground = BrushFromHex(palette.ItemTextHex);
            lbl.TextAlignment = TextAlignment.Center;
            lbl.TextWrapping = TextWrapping.NoWrap;
            lbl.TextTrimming = TextTrimming.CharacterEllipsis;
            lbl.MaxWidth = tileWidth - 4;
            lbl.Margin = new Thickness(0, 6, 0, 0);
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(lbl);

            tile.Child = stack;

            // Smooth hover lift & glass pill highlight
            bool isLiquidTile = string.Equals(palette.Name, "LiquidGlass", StringComparison.OrdinalIgnoreCase);
            Brush hoverBrush = isLiquidTile ? (Brush)CreateLiquidTileHoverBgBrush() : BrushFromHex(palette.HoverTileHex);
            Brush hoverBorderBrush = isLiquidTile ? (Brush)CreateLiquidTileHoverBorderBrush() : Brushes.Transparent;
            tile.MouseEnter += delegate
            {
                tile.Background = hoverBrush;
                if (isLiquidTile)
                {
                    tile.BorderThickness = new Thickness(1);
                    tile.BorderBrush = hoverBorderBrush;
                }
                AnimateIconScale(iconScale, 1.09);
            };
            tile.MouseLeave += delegate
            {
                tile.Background = Brushes.Transparent;
                if (isLiquidTile)
                {
                    tile.BorderBrush = Brushes.Transparent;
                    tile.BorderThickness = new Thickness(1.5);
                }
                AnimateIconScale(iconScale, 1.0);
            };

            tile.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                _itemDragStartPoint = ev.GetPosition(this);
                _dragCandidateItem = item;
                tile.CaptureMouse();
                AnimateIconScale(iconScale, 0.94);

                if (!_manager.Config.SingleClickToOpen && ev.ClickCount == 2)
                {
                    _dragCandidateItem = null;
                    if (tile.IsMouseCaptured) tile.ReleaseMouseCapture();
                    AnimateIconScale(iconScale, 1.0);
                    LaunchItem(item);
                }
                ev.Handled = true;
            };

            tile.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                if (tile.IsMouseCaptured) tile.ReleaseMouseCapture();
                AnimateIconScale(iconScale, tile.IsMouseOver ? 1.09 : 1.0);

                if (_dragCandidateItem == item)
                {
                    _dragCandidateItem = null;
                    if (_manager.Config.SingleClickToOpen)
                    {
                        LaunchItem(item);
                    }
                    ev.Handled = true;
                }
            };

            tile.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (ev.LeftButton == MouseButtonState.Pressed && _dragCandidateItem == item)
                {
                    Point pos = ev.GetPosition(this);
                    double dx = pos.X - _itemDragStartPoint.X;
                    double dy = pos.Y - _itemDragStartPoint.Y;
                    if (Math.Sqrt(dx * dx + dy * dy) > 10.0)
                    {
                        _dragCandidateItem = null;
                        if (tile.IsMouseCaptured) tile.ReleaseMouseCapture();
                        AnimateIconScale(iconScale, 1.0);
                        DataObject data = new DataObject();
                        data.SetData(DragItemFormat, new DragPayload { SourceFenceId = Model.Id, Item = item });
                        data.SetData(DataFormats.FileDrop, new string[] { item.Path });
                        DragDrop.DoDragDrop(tile, data, DragDropEffects.Move | DragDropEffects.Copy);
                        ClearDropHighlight();
                    }
                }
            };

            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ShowItemContextMenu(item, tile);
            };

            return tile;
        }

        private static void AnimateIconScale(ScaleTransform scale, double target)
        {
            DoubleAnimation animX = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130));
            animX.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation animY = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130));
            animY.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }

        private void LaunchItem(FenceItemModel item)
        {
            if (item == null || string.IsNullOrEmpty(item.Path)) return;
            try
            {
                if (IconService.IsShellVirtualPath(item.Path))
                {
                    SoundService.PlayLaunchSound(_manager.Config.LaunchSound);
                    string shellTarget = item.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                        ? item.Path
                        : "shell:" + item.Path;
                    Process.Start("explorer.exe", shellTarget);
                    return;
                }

                if (!File.Exists(item.Path) && !Directory.Exists(item.Path))
                {
                    MessageBox.Show(Loc.T("目标文件或文件夹已不存在：\n", "Target file or folder no longer exists:\n") + item.Path, "DeskBox", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                SoundService.PlayLaunchSound(_manager.Config.LaunchSound);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = item.Path;
                psi.UseShellExecute = true;
                string workDir = Directory.Exists(item.Path) ? item.Path : System.IO.Path.GetDirectoryName(item.Path);
                if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                {
                    psi.WorkingDirectory = workDir;
                }
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("无法打开：", "Unable to open: ") + ex.Message, "DeskBox", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // --- Unified Grid-Coordinate Drag & Drop (Precision Gap Insertion + Cross-Box Move + External Drop) ---
        private void GetDropInsertionInfo(DragEventArgs e, out int insertIndex, out int anchorTileIndex, out bool anchorOnRight)
        {
            int count = _itemsPanel.Children.Count;
            if (count <= 0)
            {
                insertIndex = 0;
                anchorTileIndex = -1;
                anchorOnRight = false;
                return;
            }

            int cols = Math.Max(1, _itemsPanel.Columns);
            int rows = Math.Max(1, (int)Math.Ceiling((double)count / cols));

            Point p = e.GetPosition(_itemsPanel);
            double panelW = _itemsPanel.ActualWidth;
            double panelH = _itemsPanel.ActualHeight;
            if (panelW <= 0 || panelH <= 0)
            {
                insertIndex = count;
                anchorTileIndex = count - 1;
                anchorOnRight = true;
                return;
            }

            // Blank space below all rows -> append cleanly after the last icon
            if (p.Y >= panelH)
            {
                insertIndex = count;
                anchorTileIndex = count - 1;
                anchorOnRight = true;
                return;
            }
            if (p.Y < 0)
            {
                insertIndex = 0;
                anchorTileIndex = 0;
                anchorOnRight = false;
                return;
            }

            double cellW = panelW / cols;
            double cellH = panelH / rows;

            int row = Math.Max(0, Math.Min(rows - 1, (int)Math.Floor(p.Y / cellH)));
            double colFloat = p.X / cellW;
            int col = Math.Max(0, Math.Min(cols - 1, (int)Math.Floor(colFloat)));
            double fracX = colFloat - col;
            if (colFloat < 0) fracX = 0.0;
            if (colFloat >= cols) fracX = 1.0;

            int slot = row * cols + col;
            if (slot >= count)
            {
                // Empty cell(s) to the right of the last icon on the final row -> append at end
                insertIndex = count;
                anchorTileIndex = count - 1;
                anchorOnRight = true;
                return;
            }

            if (fracX < 0.5)
            {
                insertIndex = slot;
                anchorTileIndex = slot;
                anchorOnRight = false;
            }
            else
            {
                insertIndex = slot + 1;
                anchorTileIndex = slot;
                anchorOnRight = true;
            }
        }

        private void ShowInsertionBar(int anchorTileIndex, bool anchorOnRight)
        {
            ClearDropHighlight();
            if (_insertBar == null || _bodyGrid == null || anchorTileIndex < 0 || anchorTileIndex >= _itemsPanel.Children.Count)
            {
                HideInsertionBar();
                return;
            }

            FrameworkElement tile = _itemsPanel.Children[anchorTileIndex] as FrameworkElement;
            if (tile == null || tile.ActualWidth <= 0 || tile.ActualHeight <= 0)
            {
                HideInsertionBar();
                return;
            }

            double localX = anchorOnRight ? (tile.ActualWidth + 0.5) : -3.5;
            Point pt = tile.TranslatePoint(new Point(localX, 8), _bodyGrid);
            double clampedX = Math.Max(4, Math.Min(_bodyGrid.ActualWidth - 8, pt.X));
            double clampedY = Math.Max(4, pt.Y);

            Canvas.SetLeft(_insertBar, clampedX);
            Canvas.SetTop(_insertBar, clampedY);
            _insertBar.Height = Math.Max(36, tile.ActualHeight - 16);
            _insertBar.Visibility = Visibility.Visible;
        }

        private void HideInsertionBar()
        {
            if (_insertBar != null)
            {
                _insertBar.Visibility = Visibility.Collapsed;
            }
        }

        private void ClearDropHighlight()
        {
            if (_highlightedDropTile != null)
            {
                _highlightedDropTile.BorderBrush = Brushes.Transparent;
                _highlightedDropTile.Background = Brushes.Transparent;
                _highlightedDropTile = null;
            }
        }

        private int GetExternalDropOverwriteSlot(DragEventArgs e)
        {
            int count = _itemsPanel.Children.Count;
            if (count <= 0 || Model.IsFolderPortal) return -1;

            // Only a single-item drag can ever resolve to an overwrite target.
            string droppedPath = null;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = null;
                try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; } catch { return -1; }
                if (files == null || files.Length != 1) return -1;
                droppedPath = files[0];
            }
            else
            {
                // Shell IDList Array drags (e.g. from the Start Menu without a FileDrop payload) are
                // always treated as "add a new item", never as an overwrite of an existing tile.
                return -1;
            }
            if (string.IsNullOrEmpty(droppedPath)) return -1;

            int cols = Math.Max(1, _itemsPanel.Columns);
            int rows = Math.Max(1, (int)Math.Ceiling((double)count / cols));
            double panelW = _itemsPanel.ActualWidth;
            double panelH = _itemsPanel.ActualHeight;
            if (panelW <= 0 || panelH <= 0) return -1;

            Point p = e.GetPosition(_itemsPanel);
            if (p.X < 0 || p.Y < 0 || p.X >= panelW || p.Y >= panelH) return -1;

            double cellW = panelW / cols;
            double cellH = panelH / rows;
            int col = Math.Max(0, Math.Min(cols - 1, (int)Math.Floor(p.X / cellW)));
            int row = Math.Max(0, Math.Min(rows - 1, (int)Math.Floor(p.Y / cellH)));
            int slot = row * cols + col;
            if (slot < 0 || slot >= count) return -1;

            double fracX = (p.X - col * cellW) / cellW;
            double fracY = (p.Y - row * cellH) / cellH;

            // Center 56% horizontally & 84% vertically of a tile = "Drop ONTO this icon to overwrite".
            // Only report a slot when the drop is a real overwrite (same icon, or an image file
            // replacing an app's display icon). A brand-new item dropped over an existing tile must
            // fall through to "add", so it never pops a spurious "overwrite?" dialog.
            if (fracX >= 0.22 && fracX <= 0.78 && fracY >= 0.08 && fracY <= 0.92)
            {
                if (ShouldPromptOverwriteForTile(droppedPath, GetDisplayedItemAtSlot(slot))) return slot;
            }
            return -1;
        }

        private FenceItemModel GetDisplayedItemAtSlot(int slot)
        {
            if (slot < 0 || slot >= _itemsPanel.Children.Count) return null;
            Border tile = _itemsPanel.Children[slot] as Border;
            return (tile != null) ? (tile.Tag as FenceItemModel) : null;
        }

        private void ShowOverwriteTileHighlight(int tileIndex)
        {
            HideInsertionBar();
            if (tileIndex < 0 || tileIndex >= _itemsPanel.Children.Count)
            {
                ClearDropHighlight();
                return;
            }
            Border tile = _itemsPanel.Children[tileIndex] as Border;
            if (tile == null)
            {
                ClearDropHighlight();
                return;
            }
            if (_highlightedDropTile != tile)
            {
                ClearDropHighlight();
                _highlightedDropTile = tile;
            }
            _highlightedDropTile.BorderBrush = BrushFromHex("#D838BDF8");
            _highlightedDropTile.Background = BrushFromHex("#3838BDF8");
        }

        private void OnWindowDragEnter(object sender, DragEventArgs e)
        {
            OnWindowDragOver(sender, e);
        }

        private void OnWindowDragOver(object sender, DragEventArgs e)
        {
            if (Model.IsNote || Model.IsMonitor)
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }
            if (_dropLogEnabled)
            {
                try
                {
                    string _sig = string.Join(",", e.Data.GetFormats());
                    if (_sig != _lastDragSig)
                    {
                        _lastDragSig = _sig;
                        DropLog("DRAGOVER fence=" + Model.Id + " formats=[" + _sig + "] file=" + e.Data.GetDataPresent(DataFormats.FileDrop) + " shell=" + e.Data.GetDataPresent("Shell IDList Array") + " allowed=" + e.AllowedEffects);
                    }
                }
                catch { }
            }
            if (e.Data.GetDataPresent(DragItemFormat))
            {
                DragPayload payload = e.Data.GetData(DragItemFormat) as DragPayload;
                bool sameFence = (payload != null && payload.SourceFenceId == Model.Id);
                bool ctrlCopy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
                e.Effects = (sameFence || (!Model.IsFolderPortal && !ctrlCopy)) ? DragDropEffects.Move : DragDropEffects.Copy;

                if (!Model.IsFolderPortal && _itemsPanel.Children.Count > 0 && (!Model.IsCollapsed || _isTemporarilyUnrolled))
                {
                    int insertIdx, anchorTile;
                    bool anchorRight;
                    GetDropInsertionInfo(e, out insertIdx, out anchorTile, out anchorRight);
                    ShowInsertionBar(anchorTile, anchorRight);
                    _dropOverlay.Visibility = Visibility.Collapsed;
                }
                else if (!sameFence && (!Model.IsCollapsed || _isTemporarilyUnrolled))
                {
                    HideInsertionBar();
                    ClearDropHighlight();
                    _dropOverlay.Visibility = Visibility.Visible;
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("Shell IDList Array"))
            {
                // 普通情况用 Copy（绝不主动要 Link，以免 Windows 在桌面生成 .lnk）；
                // 但部分商店/打包应用（如 Simplenote）的拖源只允许 Link，此时若强制 Copy 会被系统判为
                // “不接受”导致根本收不到 Drop —— 故兜底允许 Link，桌面副作用由 ScheduleDesktopGuard 事后清理。
                if ((e.AllowedEffects & DragDropEffects.Copy) != 0) e.Effects = DragDropEffects.Copy;
                else if ((e.AllowedEffects & DragDropEffects.Move) != 0) e.Effects = DragDropEffects.Move;
                else e.Effects = DragDropEffects.Link;

                if (!Model.IsFolderPortal && _itemsPanel.Children.Count > 0 && (!Model.IsCollapsed || _isTemporarilyUnrolled))
                {
                    int overwriteSlot = GetExternalDropOverwriteSlot(e);
                    if (overwriteSlot >= 0)
                    {
                        ShowOverwriteTileHighlight(overwriteSlot);
                    }
                    else
                    {
                        int insertIdx, anchorTile;
                        bool anchorRight;
                        GetDropInsertionInfo(e, out insertIdx, out anchorTile, out anchorRight);
                        ShowInsertionBar(anchorTile, anchorRight);
                    }
                    _dropOverlay.Visibility = Visibility.Collapsed;
                }
                else if (!Model.IsCollapsed || _isTemporarilyUnrolled)
                {
                    HideInsertionBar();
                    ClearDropHighlight();
                    _dropOverlay.Visibility = Visibility.Visible;
                }
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void OnWindowDragLeave(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            HideInsertionBar();
            ClearDropHighlight();
        }

        // 上一轮排查用的常驻日志：默认关闭（施工单要求）。需要再次取证时，
        // 设置环境变量 DSH_DESKBOX_DROPLOG=1 再启动 DeskBox 即可开启。
        private static readonly bool _dropLogEnabled =
            string.Equals(Environment.GetEnvironmentVariable("DSH_DESKBOX_DROPLOG"), "1", StringComparison.Ordinal);

        private static string _lastDragSig = null;

        private static void DropLog(string msg)
        {
            if (!_dropLogEnabled) return;
            try
            {
                string lp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DeskBox_drop.log");
                System.IO.File.AppendAllText(lp, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + msg + Environment.NewLine);
            }
            catch { }
        }

        private void OnWindowDrop(object sender, DragEventArgs e)
        {
            // 施工单点1：先置 Handled，杜绝同一拖拽被路由事件再次触发/冒泡二次进入
            e.Handled = true;
            DropLog("DROPENTER fence=" + Model.Id + " allowed=" + e.AllowedEffects + " formats=[" + string.Join(",", e.Data.GetFormats()) + "]");
            _dropOverlay.Visibility = Visibility.Collapsed;
            HideInsertionBar();
            ClearDropHighlight();

            int overwriteSlot = -1;
            FenceItemModel overwriteTarget = null;
            try
            {
                overwriteSlot = GetExternalDropOverwriteSlot(e);
                overwriteTarget = (overwriteSlot >= 0) ? GetDisplayedItemAtSlot(overwriteSlot) : null;
            }
            catch (Exception _oex)
            {
                DropLog("OVERWRITE-EX " + _oex.GetType().Name + ": " + _oex.Message);
                overwriteSlot = -1;
                overwriteTarget = null;
            }

            try
            {
                string[] _fs = null;
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    try { _fs = e.Data.GetData(DataFormats.FileDrop) as string[]; }
                    catch (Exception _fex) { DropLog("FILEDROP-PEEK-EX " + _fex.GetType().Name + ": " + _fex.Message); }
                }
                string _items = "";
                if (Model.Items != null)
                {
                    foreach (FenceItemModel _it in Model.Items) { _items = _items + _it.DisplayName + "{" + _it.Path + "};"; }
                }
                DropLog("DROP fence=" + Model.Id + " title=" + Model.Title
                    + " fileDrop=" + e.Data.GetDataPresent(DataFormats.FileDrop)
                    + " formats=" + string.Join(",", e.Data.GetFormats())
                    + " files=" + (_fs == null ? "<null>" : string.Join("|", _fs))
                    + " overwriteSlot=" + overwriteSlot
                    + " target=" + (overwriteTarget == null ? "<null>" : overwriteTarget.Path)
                    + " count=" + (Model.Items == null ? 0 : Model.Items.Count)
                    + " items=[" + _items + "]");
            }
            catch { }

            int insertIdx, anchorTile;
            bool anchorRight;
            GetDropInsertionInfo(e, out insertIdx, out anchorTile, out anchorRight);

            if (e.Data.GetDataPresent(DragItemFormat))
            {
                DragPayload payload = e.Data.GetData(DragItemFormat) as DragPayload;
                if (payload != null && payload.Item != null)
                {
                    if (payload.SourceFenceId == Model.Id)
                    {
                        e.Effects = DragDropEffects.Move;
                        if (!Model.IsFolderPortal)
                        {
                            string draggedPath = payload.Item.Path;
                            int targetInsert = insertIdx;
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                ReorderVirtualItemToInsertIndex(draggedPath, targetInsert);
                            }));
                        }
                    }
                    else if (Model.IsFolderPortal)
                    {
                        e.Effects = DragDropEffects.Copy;
                        HandleDropIntoPortal(new string[] { payload.Item.Path });
                    }
                    else
                    {
                        // Between virtual boxes: default MOVE to exact insertion slot (hold Ctrl to COPY)
                        bool ctrlCopy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
                        e.Effects = ctrlCopy ? DragDropEffects.Copy : DragDropEffects.Move;
                        FenceItemModel movedItem = payload.Item;
                        string srcFenceId = payload.SourceFenceId;
                        int targetInsert = insertIdx;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            InsertVirtualItemAtIndex(movedItem, targetInsert);
                            if (!ctrlCopy && !string.IsNullOrEmpty(srcFenceId))
                            {
                                _manager.RemoveItemFromFence(srcFenceId, movedItem.Path);
                            }
                        }));
                    }
                }
                e.Handled = true;
                return;
            }

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                // Always signal Copy so Desktop / Explorer keep the original shortcut in place
                e.Effects = DragDropEffects.Copy;
                string[] files = null;
                try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; }
                catch (Exception _fex) { DropLog("FILEDROP-EX " + _fex.GetType().Name + ": " + _fex.Message); }

                // 商店应用的“虚拟文件”拖拽会同时带 FileDrop 与 Shell IDList：若 FileDrop 为空、
                // 或给出的不是真实存在的路径，则不要在此 return，继续走下面的 Shell IDList 解析。
                bool anyRealFile = false;
                if (files != null)
                {
                    foreach (string _f in files) { if (File.Exists(_f) || Directory.Exists(_f)) { anyRealFile = true; break; } }
                }
                bool hasShell = e.Data.GetDataPresent("Shell IDList Array");
                if (files != null && files.Length > 0 && (anyRealFile || !hasShell))
                {
                    if (Model.IsFolderPortal)
                    {
                        HandleDropIntoPortal(files);
                    }
                    else if (files.Length == 1 && overwriteTarget != null)
                    {
                        string droppedFile = files[0];
                        FenceItemModel targetItem = overwriteTarget;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            PromptAndOverwriteTile(targetItem, droppedFile);
                        }));
                    }
                    else
                    {
                        int targetInsert = insertIdx;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            AddPathsToVirtualFenceAtIndex(files, targetInsert);
                        }));
                    }
                    e.Handled = true;
                    return;
                }
            }

            // Support system virtual icons dragged from Desktop (This PC, Recycle Bin, Control Panel, Network, User Files)
            if (e.Data.GetDataPresent("Shell IDList Array"))
            {
                // 同 DragOver：Copy/Move 优先，仅当都不被允许时兜底 Link（否则系统不收 Drop）；桌面副作用由守卫清理。
                if ((e.AllowedEffects & DragDropEffects.Copy) != 0) e.Effects = DragDropEffects.Copy;
                else if ((e.AllowedEffects & DragDropEffects.Move) != 0) e.Effects = DragDropEffects.Move;
                else e.Effects = DragDropEffects.Link;

                List<FenceItemModel> shellItems = ExtractShellIdListItems(e.Data);
                if (shellItems.Count > 0) ScheduleDesktopGuard(shellItems);
                if (shellItems.Count > 0 && !Model.IsFolderPortal)
                {
                    if (shellItems.Count == 1 && overwriteTarget != null)
                    {
                        FenceItemModel droppedShell = shellItems[0];
                        FenceItemModel targetItem = overwriteTarget;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            PromptAndOverwriteTile(targetItem, droppedShell.Path, droppedShell.DisplayName);
                        }));
                    }
                    else
                    {
                        int targetInsert = insertIdx;
                        List<string> shellPaths = new List<string>();
                        foreach (FenceItemModel si in shellItems) shellPaths.Add(si.Path);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            // 施工单：虚拟商店应用统一走 AddPathsToVirtualFenceAtIndex（含 Identity 去重 + 双管道手势合并），
                            // shell:AppsFolder\... 不会被物理文件存在性过滤掉。
                            AddPathsToVirtualFenceAtIndex(shellPaths, targetInsert);
                        }));
                    }
                }
                e.Handled = true;
            }
        }

        // 兜底防止“往格子里拖的同时被 Windows 在桌面生成 .lnk”（尤其开始菜单 UWP/快捷方式壳拖拽）。
        // 仅在投放后约 1 秒内、桌面上新出现且与所拖项目同名的 .lnk 才清理，绝不触碰既有快捷方式。
        private void ScheduleDesktopGuard(List<FenceItemModel> dropped)
        {
            if (dropped == null || dropped.Count == 0) return;
            List<string> names = new List<string>();
            foreach (FenceItemModel it in dropped) { if (it != null && !string.IsNullOrEmpty(it.DisplayName)) names.Add(it.DisplayName); }
            if (names.Count == 0) return;
            DateTime since = DateTime.Now.AddSeconds(-2);
            System.Windows.Threading.DispatcherTimer dt = new System.Windows.Threading.DispatcherTimer();
            dt.Interval = TimeSpan.FromMilliseconds(1000);
            dt.Tick += delegate
            {
                dt.Stop();
                try { RemoveFreshDesktopShortcuts(names, since); } catch { }
            };
            dt.Start();
        }

        private static void RemoveFreshDesktopShortcuts(List<string> names, DateTime since)
        {
            string[] desks = new string[] {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (string d in desks)
            {
                if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                string[] lnks;
                try { lnks = Directory.GetFiles(d, "*.lnk"); } catch { continue; }
                foreach (string f in lnks)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        if (fi.LastWriteTime < since) continue;
                        string baseName = System.IO.Path.GetFileNameWithoutExtension(f);
                        bool nameMatch = false;
                        foreach (string nm in names) { if (string.Equals(baseName, nm, StringComparison.OrdinalIgnoreCase)) { nameMatch = true; break; } }
                        if (!nameMatch) continue;
                        File.Delete(f);
                        DropLog("DESKTOP-GUARD removed " + f);
                    }
                    catch { }
                }
            }
        }

        private static List<FenceItemModel> ExtractShellIdListItems(IDataObject dataObj)
        {
            List<FenceItemModel> result = new List<FenceItemModel>();
            try
            {
                object raw = dataObj.GetData("Shell IDList Array");
                byte[] bytes = null;
                if (raw is MemoryStream)
                {
                    bytes = ((MemoryStream)raw).ToArray();
                }
                else if (raw is byte[])
                {
                    bytes = (byte[])raw;
                }
                else if (raw is Stream)
                {
                    Stream s = (Stream)raw;
                    MemoryStream m2 = new MemoryStream();
                    try { if (s.CanSeek) s.Position = 0; s.CopyTo(m2); } catch { }
                    bytes = m2.ToArray();
                }
                DropLog("SHELLID rawType=" + (raw == null ? "<null>" : raw.GetType().FullName) + " len=" + (bytes == null ? -1 : bytes.Length));
                if (bytes == null) return result;
                if (bytes.Length < 12) return result;

                int count = BitConverter.ToInt32(bytes, 0);
                int parentOffset = BitConverter.ToInt32(bytes, 4);
                if (count <= 0 || count > 256 || bytes.Length < 8 + count * 4) return result;

                GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    IntPtr basePtr = handle.AddrOfPinnedObject();
                    IntPtr parentPidl = (parentOffset == 0) ? IntPtr.Zero : new IntPtr(basePtr.ToInt64() + parentOffset);

                    for (int i = 0; i < count; i++)
                    {
                        int childOffset = BitConverter.ToInt32(bytes, 8 + i * 4);
                        IntPtr childPidl = new IntPtr(basePtr.ToInt64() + childOffset);
                        IntPtr fullPidl = NativeMethods.ILCombine(parentPidl, childPidl);
                        if (fullPidl == IntPtr.Zero) continue;

                        try
                        {
                            string parsingName = GetPidlString(fullPidl, NativeMethods.SIGDN_DESKTOPABSOLUTEPARSING);
                            string displayName = GetPidlString(fullPidl, NativeMethods.SIGDN_NORMALDISPLAY);
                            if (string.IsNullOrEmpty(parsingName))
                            {
                                // 部分打包应用(Store/MSIX)在“桌面绝对解析名”上可能取不到，退回父级相对解析名(通常就是 AUMID)
                                parsingName = GetPidlString(fullPidl, NativeMethods.SIGDN_PARENTRELATIVEPARSING);
                            }

                            if (!string.IsNullOrEmpty(parsingName))
                            {
                                string storedPath = BuildStoredShellPath(parsingName);
                                DropLog("SHELLITEM parsing='" + parsingName + "' stored='" + storedPath + "' display='" + displayName + "'");
                                if (string.IsNullOrEmpty(displayName))
                                {
                                    displayName = IconService.GetFriendlyDisplayName(storedPath);
                                }
                                result.Add(new FenceItemModel(storedPath, displayName));
                            }
                        }
                        finally
                        {
                            NativeMethods.ILFree(fullPidl);
                        }
                    }
                }
                finally
                {
                    handle.Free();
                }
            }
            catch
            {
            }
            return result;
        }

        private static string GetPidlString(IntPtr pidl, uint sigdn)
        {
            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (NativeMethods.SHGetNameFromIDList(pidl, sigdn, out ptr) == 0 && ptr != IntPtr.Zero)
                {
                    return Marshal.PtrToStringUni(ptr);
                }
            }
            catch { }
            finally
            {
                if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
            }
            return "";
        }

        // 把 Shell 解析名规范成可长期保存 / 启动 / 取图标的路径字符串：
        //  - “::{CLSID}...” 虚拟图标  -> 前缀 shell:
        //  - AppUserModelID（含 '!'、且不含路径分隔符/盘符，如 Store/MSIX 应用）-> shell:AppsFolder\AUMID
        //  - 其他（真实文件/文件夹路径）保持原样
        private static string BuildStoredShellPath(string parsingName)
        {
            if (string.IsNullOrEmpty(parsingName)) return parsingName;
            if (parsingName.StartsWith("::{", StringComparison.OrdinalIgnoreCase))
                return "shell:" + parsingName;
            bool looksLikeAumid = parsingName.IndexOf('!') >= 0
                && parsingName.IndexOf('\\') < 0
                && parsingName.IndexOf('/') < 0
                && parsingName.IndexOf(':') < 0;
            if (looksLikeAumid)
                return "shell:AppsFolder\\" + parsingName;
            return parsingName;
        }

        private void ReorderVirtualItemToInsertIndex(string draggedPath, int insertIdx)
        {
            if (Model.IsFolderPortal || Model.Items == null || Model.Items.Count < 2) return;

            if (!string.Equals(Model.SortMode, "Manual", StringComparison.OrdinalIgnoreCase))
            {
                Model.Items = SortItems(new List<FenceItemModel>(Model.Items));
                Model.SortMode = "Manual";
            }

            int srcIdx = Model.Items.FindIndex(delegate(FenceItemModel x)
            {
                return string.Equals(x.Path, draggedPath, StringComparison.OrdinalIgnoreCase);
            });
            if (srcIdx < 0) return;

            int dstIdx = (srcIdx < insertIdx) ? (insertIdx - 1) : insertIdx;
            dstIdx = Math.Max(0, Math.Min(Model.Items.Count - 1, dstIdx));
            if (srcIdx == dstIdx) return;

            FenceItemModel moved = Model.Items[srcIdx];
            Model.Items.RemoveAt(srcIdx);
            Model.Items.Insert(dstIdx, moved);

            RefreshItems();
            _manager.SaveConfigDebounced();
        }

        private void InsertVirtualItemAtIndex(FenceItemModel newItem, int targetIdx)
        {
            if (Model.IsFolderPortal || newItem == null || string.IsNullOrEmpty(newItem.Path)) return;
            if (!string.Equals(Model.SortMode, "Manual", StringComparison.OrdinalIgnoreCase))
            {
                Model.Items = SortItems(new List<FenceItemModel>(Model.Items));
                Model.SortMode = "Manual";
            }

            bool exists = Model.Items.Any(delegate(FenceItemModel x)
            {
                return string.Equals(x.Path, newItem.Path, StringComparison.OrdinalIgnoreCase);
            });
            if (exists) return;

            FenceItemModel clone = new FenceItemModel(newItem.Path, newItem.DisplayName);
            clone.CustomIconPath = newItem.CustomIconPath ?? "";

            int idx = Math.Max(0, Math.Min(Model.Items.Count, targetIdx));
            Model.Items.Insert(idx, clone);

            RefreshItems();
            _manager.SaveConfigDebounced();
        }

        // Decide whether "a single file dropped onto an existing tile" should actually ask to overwrite.
        // Only two cases are legitimate:
        //   1) an image/icon file (.ico/.png/.jpg ...) dropped onto a normal program/folder -> replace display icon;
        //   2) the dropped path is exactly the tile's own path -> refresh that icon.
        // Everything else (e.g. a Start-Menu .lnk that is not in this box yet) is a plain "add",
        // so it must never pop an "overwrite?" confirmation.
        private bool ShouldPromptOverwriteForTile(string droppedPath, FenceItemModel target)
        {
            if (target == null || string.IsNullOrEmpty(droppedPath)) return false;
            if (string.Equals(target.Path, droppedPath, StringComparison.OrdinalIgnoreCase)) return true;
            if (IconService.IsImageIconFile(droppedPath) && !IconService.IsImageIconFile(target.Path)) return true;
            return false;
        }

        // Resolve the program a .lnk shortcut points to and its Arguments (empty on failure).
        // 施工单点3：同时取 Arguments，供 Identity 区分“同一宿主 .exe 但参数不同”的快捷方式。
        private static bool ResolveShortcutInfo(string lnkPath, out string target, out string arguments)
        {
            target = "";
            arguments = "";
            object shell = null;
            object shortcut = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { lnkPath });
                if (shortcut == null) return false;
                object t = shortcut.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty,
                    null, shortcut, null);
                string ts = t as string;
                target = string.IsNullOrEmpty(ts) ? "" : ts.Trim();
                try
                {
                    object a = shortcut.GetType().InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty,
                        null, shortcut, null);
                    string asv = a as string;
                    arguments = string.IsNullOrEmpty(asv) ? "" : asv.Trim();
                }
                catch { arguments = ""; }
                return !string.IsNullOrEmpty(target);
            }
            catch
            {
                target = "";
                arguments = "";
                return false;
            }
            finally
            {
                try { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut); }
                catch { }
                try { if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
                catch { }
            }
        }

        // Resolve the program a .lnk shortcut points to (empty on failure).
        private static string ResolveShortcutTargetPath(string lnkPath)
        {
            string target;
            string args;
            ResolveShortcutInfo(lnkPath, out target, out args);
            return target;
        }

        // 施工单点3：把路径规范化（绝对路径），非法/shell 路径原样返回，绝不返回空串。
        private static string NormalizePathForIdentity(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string t = p.Trim();
            if (t.Length == 0) return "";
            if (t.StartsWith("::{", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                return t;
            }
            try { return System.IO.Path.GetFullPath(t); }
            catch { return t; }
        }

        private static string NormalizeArgsForIdentity(string args)
        {
            if (string.IsNullOrEmpty(args)) return "";
            return args.Trim();
        }

        // Generic script/launcher hosts: many unrelated shortcuts point to these SAME host exe.
        // They must NOT be used as an item's identity, otherwise different apps (e.g. two game
        // launchers) would be wrongly treated as "the same program" and trigger a false duplicate.
        private static readonly string[] SharedScriptHosts = new string[]
        {
            "wscript.exe", "cscript.exe", "cmd.exe", "powershell.exe", "pwsh.exe",
            "mshta.exe", "rundll32.exe", "conhost.exe"
        };

        private static bool IsSharedScriptHost(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            try
            {
                string name = System.IO.Path.GetFileName(exePath);
                if (string.IsNullOrEmpty(name)) return false;
                for (int i = 0; i < SharedScriptHosts.Length; i++)
                {
                    if (string.Equals(name, SharedScriptHosts[i], StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }

        // Identity used for "is this the same icon already in the box?" checks.
        // A shortcut (.lnk) is identified by the program it points to PLUS its normalized
        // Arguments (so shortcuts to the same host .exe but different args never collide).
        // 施工单点3：解析失败/为空时安全回退到规范化的原文件路径，绝不返回空串。
        private static string GetItemIdentity(string path)
        {
            if (path == null) return "";
            string trimmed = path.Trim();
            if (trimmed.Length == 0) return "";
            string selfIdentity = NormalizePathForIdentity(trimmed);
            if (selfIdentity.Length == 0) selfIdentity = trimmed;
            try
            {
                if (trimmed.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(trimmed))
                {
                    string target;
                    string args;
                    if (ResolveShortcutInfo(trimmed, out target, out args) && !string.IsNullOrEmpty(target))
                    {
                        string normTarget = NormalizePathForIdentity(target);
                        string normArgs = NormalizeArgsForIdentity(args);
                        if (normTarget.Length > 0)
                        {
                            // Real program exe: identity = exe (+ args if any). Shared script hosts
                            // WITH args are likewise distinguished by their args.
                            if (!IsSharedScriptHost(target) || normArgs.Length > 0)
                            {
                                return normArgs.Length == 0 ? normTarget : (normTarget + "||" + normArgs);
                            }
                            // Shared script host WITHOUT args: fall back to the shortcut's own path
                            // so two different no-arg launchers are not collapsed into one.
                        }
                    }
                }
            }
            catch { }
            bool shellLike = trimmed.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("::{", StringComparison.OrdinalIgnoreCase);
            // 施工单：虚拟商店应用（shell:AppsFolder\...）直接返回规范化小写串用于格内去重与双管道防重入。
            return shellLike ? selfIdentity.ToLowerInvariant() : selfIdentity;
        }

        private void PromptAndOverwriteTile(FenceItemModel target, string droppedPath)
        {
            PromptAndOverwriteTile(target, droppedPath, null);
        }

        private void PromptAndOverwriteTile(FenceItemModel target, string droppedPath, string explicitDisplayName)
        {
            if (Model.IsFolderPortal || target == null || string.IsNullOrEmpty(droppedPath)) return;
            if (!Model.Items.Contains(target)) return;

            DropLog("PROMPT target='" + target.Path + "' dropped='" + droppedPath + "' explicitName='" + explicitDisplayName + "' samePath=" + string.Equals(target.Path, droppedPath, StringComparison.OrdinalIgnoreCase));

            string droppedName = string.IsNullOrEmpty(explicitDisplayName)
                ? IconService.GetFriendlyDisplayName(droppedPath)
                : explicitDisplayName;
            string targetName = string.IsNullOrEmpty(target.DisplayName)
                ? IconService.GetFriendlyDisplayName(target.Path)
                : target.DisplayName;

            bool isSamePath = string.Equals(target.Path, droppedPath, StringComparison.OrdinalIgnoreCase);
            bool droppedIsImage = IconService.IsImageIconFile(droppedPath);
            bool targetIsImage = IconService.IsImageIconFile(target.Path);

            // Case 1: Dragging an image/icon (.ico/.png/.jpg...) directly onto an app/folder -> confirm replacing display icon only
            if (!isSamePath && droppedIsImage && !targetIsImage)
            {
                MessageBoxResult r = MessageBox.Show(
                    Loc.F("是否用「{0}」覆盖替换「{1}」的显示图标？\n\n选择「是」：仅替换显示图标（原软件路径不变）\n选择「否」：取消操作",
                          "Replace the display icon of \"{1}\" with \"{0}\"?\n\nYes: Update icon only (app path stays unchanged)\nNo: Cancel",
                          droppedName, targetName),
                    Loc.T("覆盖图标确认", "Confirm Icon Overwrite"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);

                if (r != MessageBoxResult.Yes) return;

                target.CustomIconPath = droppedPath;
                IconService.InvalidatePath(target.Path);
                IconService.InvalidatePath(droppedPath);
                RefreshItems();
                _manager.SaveConfigDebounced();
                return;
            }

            // Case 2: Same file/program dropped onto itself -> confirm overwrite & refresh to latest icon
            if (isSamePath)
            {
                MessageBoxResult r = MessageBox.Show(
                    Loc.F("格子中已存在「{0}」，是否覆盖并刷新为最新图标？",
                          "\"{0}\" already exists in this box. Overwrite it and refresh to the latest icon?",
                          targetName),
                    Loc.T("覆盖确认", "Confirm Overwrite"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);

                if (r != MessageBoxResult.Yes) return;

                target.CustomIconPath = "";
                IconService.InvalidatePath(target.Path);
                RefreshItems();
                _manager.SaveConfigDebounced();
                return;
            }

            // Case 3: Different file/program dropped directly onto an existing tile -> confirm replacing target item in place
            MessageBoxResult res = MessageBox.Show(
                Loc.F("是否用「{0}」覆盖替换格子中的「{1}」？",
                      "Overwrite \"{1}\" in this box with \"{0}\"?",
                      droppedName, targetName),
                Loc.T("覆盖确认", "Confirm Overwrite"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);

            if (res != MessageBoxResult.Yes) return;

            string oldPath = target.Path;
            // Remove any other duplicate entry with the same dropped path in this box
            Model.Items.RemoveAll(delegate(FenceItemModel x)
            {
                return x != target && string.Equals(x.Path, droppedPath, StringComparison.OrdinalIgnoreCase);
            });

            target.Path = droppedPath;
            target.DisplayName = droppedName;
            target.CustomIconPath = "";
            IconService.InvalidatePath(oldPath);
            IconService.InvalidatePath(droppedPath);
            RefreshItems();
            _manager.SaveConfigDebounced();
        }

        private string _lastBatchSig = "";
        private DateTime _lastBatchSigTime = DateTime.MinValue;
        private readonly object _batchSigLock = new object();

        // 施工单点1：同一次拖拽可能经两条管道（WPF OLE 与 WM_DROPFILES）各来一次 —— 用“手势指纹+时间窗”
        // 合并，只让第一次真正入格，第二次直接跳过，绝不再对“刚插入的项”弹“已存在”。
        private bool IsDuplicateDropGesture(List<string> uniquePaths)
        {
            string sig;
            try
            {
                List<string> ids = new List<string>();
                foreach (string p in uniquePaths)
                {
                    string id = GetItemIdentity(p);
                    ids.Add(string.IsNullOrEmpty(id) ? p.Trim() : id);
                }
                ids.Sort(StringComparer.OrdinalIgnoreCase);
                sig = Model.Id + "::" + string.Join("|", ids.ToArray());
            }
            catch { return false; }
            lock (_batchSigLock)
            {
                DateTime now = DateTime.Now;
                if (string.Equals(sig, _lastBatchSig, StringComparison.Ordinal) &&
                    (now - _lastBatchSigTime).TotalMilliseconds < 1500)
                {
                    DropLog("ADDPATHS-SKIP duplicate gesture sig=" + sig);
                    return true;
                }
                _lastBatchSig = sig;
                _lastBatchSigTime = now;
                return false;
            }
        }

        // 施工单点1：一次拖入提取的路径列表先按 Identity 去重，再逐条入格。
        private static List<string> DedupePathsByIdentity(IEnumerable<string> paths)
        {
            List<string> result = new List<string>();
            if (paths == null) return result;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                string id = GetItemIdentity(p);
                if (string.IsNullOrEmpty(id)) id = p.Trim();
                if (seen.Add(id)) result.Add(p);
            }
            return result;
        }

        public void AddPathsToVirtualFence(IEnumerable<string> paths)
        {
            AddPathsToVirtualFenceAtIndex(paths, Model.Items != null ? Model.Items.Count : 0);
        }

        public void AddPathsToVirtualFenceAtIndex(IEnumerable<string> paths, int insertIndex)
        {
            if (Model.IsFolderPortal) return;

            // 施工单点1：先把本次拖入的路径列表按 Identity 去重（同一次拖拽自撞自己的根因之一）。
            List<string> uniquePaths = DedupePathsByIdentity(paths);
            if (uniquePaths.Count == 0) return;
            // 施工单点1：合并重复的拖拽手势（OLE 与 WM_DROPFILES 双管道 / 路由二次触发）。
            if (IsDuplicateDropGesture(uniquePaths)) return;

            if (!string.Equals(Model.SortMode, "Manual", StringComparison.OrdinalIgnoreCase))
            {
                Model.Items = SortItems(new List<FenceItemModel>(Model.Items));
                Model.SortMode = "Manual";
            }

            int idx = Math.Max(0, Math.Min(Model.Items.Count, insertIndex));
            bool changed = false;
            foreach (string p in uniquePaths)
            {
                // Dedupe by "identity" (the program a .lnk points to), so the source .exe and any
                // shortcut to that same .exe are recognized as the same icon already in the box.
                string droppedIdentity = GetItemIdentity(p);
                FenceItemModel existing = Model.Items.FirstOrDefault(delegate(FenceItemModel x)
                {
                    return string.Equals(GetItemIdentity(x.Path), droppedIdentity, StringComparison.OrdinalIgnoreCase);
                });

                if (existing == null)
                {
                    DropLog("ADDPATHS-ADD path='" + p + "' id='" + droppedIdentity + "'");
                    Model.Items.Insert(idx, new FenceItemModel(p, IconService.GetFriendlyDisplayName(p)));
                    idx++;
                    changed = true;
                }
                else
                {
                    DropLog("ADDPATHS-EXISTS existing='" + existing.DisplayName + "' existingPath='" + existing.Path + "' existingId='" + GetItemIdentity(existing.Path) + "' dropped='" + p + "' droppedId='" + droppedIdentity + "'");
                    string name = string.IsNullOrEmpty(existing.DisplayName)
                        ? IconService.GetFriendlyDisplayName(p)
                        : existing.DisplayName;
                    MessageBoxResult r = MessageBox.Show(
                        Loc.F("格子中已存在「{0}」，是否覆盖并刷新为最新图标？",
                              "\"{0}\" already exists in this box. Overwrite it and refresh to the latest icon?",
                              name),
                        Loc.T("覆盖确认", "Confirm Overwrite"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question,
                        MessageBoxResult.No);

                    if (r == MessageBoxResult.Yes)
                    {
                        existing.CustomIconPath = "";
                        IconService.InvalidatePath(existing.Path);
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                RefreshItems();
                _manager.SaveConfigDebounced();
            }
        }

        private void HandleDropIntoPortal(string[] paths)
        {
            if (string.IsNullOrEmpty(Model.PortalPath) || !Directory.Exists(Model.PortalPath))
            {
                MessageBox.Show(Loc.T("当前映射文件夹不存在，请先重新设置映射路径。", "The mirrored folder does not exist. Please pick a new folder."), "DeskBox", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            MessageBoxResult choice = MessageBox.Show(
                Loc.F("将 {0} 个项目放入映射文件夹：\n{1}\n\n选「是」= 复制到该文件夹\n选「否」= 移动到该文件夹\n选「取消」= 放弃操作",
                      "Put {0} item(s) into mirrored folder:\n{1}\n\nYes = Copy into folder\nNo = Move into folder\nCancel = Cancel",
                      paths.Length, Model.PortalPath),
                Loc.T("放入映射文件夹", "Add to Folder Portal"),
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (choice == MessageBoxResult.Cancel) return;
            bool move = (choice == MessageBoxResult.No);

            foreach (string src in paths)
            {
                try
                {
                    string name = System.IO.Path.GetFileName(src.TrimEnd(System.IO.Path.DirectorySeparatorChar));
                    string dest = System.IO.Path.Combine(Model.PortalPath, name);
                    if (string.Equals(src, dest, StringComparison.OrdinalIgnoreCase)) continue;

                    if (File.Exists(src))
                    {
                        if (File.Exists(dest))
                        {
                            string baseName = System.IO.Path.GetFileNameWithoutExtension(name);
                            string ext = System.IO.Path.GetExtension(name);
                            dest = System.IO.Path.Combine(Model.PortalPath, string.Format("{0}_{1}{2}", baseName, DateTime.Now.ToString("HHmmss"), ext));
                        }
                        if (move) File.Move(src, dest);
                        else File.Copy(src, dest, false);
                    }
                    else if (Directory.Exists(src))
                    {
                        if (Directory.Exists(dest)) continue;
                        if (move) Directory.Move(src, dest);
                        else CopyDirectoryRecursive(src, dest);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Loc.T("操作失败：", "Operation failed: ") + ex.Message, "DeskBox", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            RefreshItems();
        }

        private static void CopyDirectoryRecursive(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, System.IO.Path.Combine(targetDir, System.IO.Path.GetFileName(file)), true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                CopyDirectoryRecursive(sub, System.IO.Path.Combine(targetDir, System.IO.Path.GetFileName(sub)));
            }
        }

        // --- Inline Title Editing ---
        public void BeginTitleEdit()
        {
            _titleText.Visibility = Visibility.Collapsed;
            _titleEditor.Text = Model.Title;
            _titleEditor.Visibility = Visibility.Visible;
            Activate();
            _titleEditor.Focus();
            _titleEditor.SelectAll();
        }

        private void OnTitleEditorKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitTitleEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _titleEditor.Visibility = Visibility.Collapsed;
                _titleText.Visibility = Visibility.Visible;
                SendToDesktopBottom();
                e.Handled = true;
            }
        }

        private void CommitTitleEdit()
        {
            if (_titleEditor.Visibility != Visibility.Visible) return;
            string newTitle = (_titleEditor.Text ?? "").Trim();
            if (!string.IsNullOrEmpty(newTitle))
            {
                Model.Title = newTitle;
                _titleText.Text = newTitle;
                Title = newTitle;
                _manager.SaveConfigDebounced();
            }
            _titleEditor.Visibility = Visibility.Collapsed;
            _titleText.Visibility = Visibility.Visible;
            SendToDesktopBottom();
        }

        // --- Context Menus ---
        private void OnHeaderMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (Model.IsNote) ShowNoteContextMenu();
            else if (Model.IsMonitor) ShowMonitorContextMenu();
            else ShowFenceContextMenu(_headerBorder, true);
        }

        private void ShowMonitorContextMenu()
        {
            ContextMenu menu = MenuTheme.CreateFluentMenu(_manager.Config.Theme);

            menu.Items.Add(CreateMonitorLockMenuItem());
            menu.Items.Add(new Separator());

            AddMenuItem(menu, Loc.T("打开任务管理器", "Open Task Manager"), delegate
            {
                try { Process.Start("taskmgr.exe"); } catch { }
            });

            string appDir = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "";
            string sensorExe = System.IO.Path.Combine(appDir, @"components\DeskBoxSensor.exe");
            if (!File.Exists(sensorExe))
            {
                sensorExe = System.IO.Path.Combine(appDir, "DeskBoxSensor.exe");
            }
            if (File.Exists(sensorExe))
            {
                bool sensorRunning = Process.GetProcessesByName("DeskBoxSensor").Length > 0;
                if (!sensorRunning)
                {
                    AddMenuItem(menu, Loc.T("开启 CPU 温度传感器（需授权一次）", "Enable CPU Temp Sensor (1-Time UAC)"), delegate
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(sensorExe, "--install");
                            psi.UseShellExecute = true;
                            psi.Verb = "runas";
                            Process.Start(psi);
                        }
                        catch { }
                    });
                }
                else
                {
                    AddMenuItem(menu, Loc.T("关闭 CPU 温度传感器", "Disable CPU Temp Sensor"), delegate
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(sensorExe, "--uninstall");
                            psi.UseShellExecute = true;
                            psi.Verb = "runas";
                            Process.Start(psi);
                        }
                        catch { }
                    });
                }
            }

            MenuItem modulesMenu = new MenuItem { Header = Loc.T("显示监控模块", "Visible Modules") };
            AddMonitorToggleOption(modulesMenu, Loc.T("显卡状态 (GPU / 温度 / 显存)", "GPU (Load / Temp / VRAM)"), Model.MonitorShowGpu, delegate(bool v) { Model.MonitorShowGpu = v; });
            AddMonitorToggleOption(modulesMenu, Loc.T("风扇控温联动 (FanControl)", "Fan Control (FanControl)"), Model.MonitorShowFan, delegate(bool v) { Model.MonitorShowFan = v; });
            AddMonitorToggleOption(modulesMenu, Loc.T("内存占用 (RAM)", "Memory (RAM)"), Model.MonitorShowRam, delegate(bool v) { Model.MonitorShowRam = v; });
            AddMonitorToggleOption(modulesMenu, Loc.T("实时网速 (上传 / 下载)", "Live Network Speed"), Model.MonitorShowNet, delegate(bool v) { Model.MonitorShowNet = v; });
            AddMonitorToggleOption(modulesMenu, Loc.T("磁盘空间与运行时间", "Storage & Uptime"), Model.MonitorShowDisk, delegate(bool v) { Model.MonitorShowDisk = v; });
            menu.Items.Add(modulesMenu);

            MenuItem rateMenu = new MenuItem { Header = Loc.T("刷新频率", "Refresh Rate") };
            AddMonitorRateOption(rateMenu, Loc.T("1 秒（流畅实时）", "1 sec (Smooth)"), 1000);
            AddMonitorRateOption(rateMenu, Loc.T("2 秒（轻量节能）", "2 sec (Power Saving)"), 2000);
            menu.Items.Add(rateMenu);

            menu.Items.Add(new Separator());
            AddMenuItem(menu, Loc.T("重命名面板标题", "Rename Monitor"), delegate { BeginTitleEdit(); });
            AddMenuItem(menu, Model.IsCollapsed ? Loc.T("展开监控面板", "Expand Monitor") : Loc.T("卷起折叠（仅留顶栏摘要）", "Roll Up to Summary Bar"), delegate { ToggleCollapse(); });

            menu.Items.Add(new Separator());
            MenuItem delItem = new MenuItem { Header = Loc.T("关闭性能监控", "Close Performance Monitor"), Tag = "Danger" };
            delItem.Click += delegate
            {
                _manager.SetPerformanceMonitorVisible(false);
            };
            menu.Items.Add(delItem);

            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        private MenuItem CreateMonitorLockMenuItem()
        {
            bool locked = Model.IsLocked;
            bool isLightMenu = string.Equals(_manager.Config.Theme, "Light", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(_manager.Config.Theme, "Crystal", StringComparison.OrdinalIgnoreCase);

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Viewbox iconBox = new Viewbox { Width = 16, Height = 16, Margin = new Thickness(-14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path lockPath = new System.Windows.Shapes.Path();
            lockPath.Data = Geometry.Parse(locked
                ? "M7,11 V7.5 A5,5 0 0,1 17,7.5 V11 M5,11 H19 V20 H5 Z"
                : "M7,11 V7.5 A5,5 0 0,1 16.5,5.5 M5,11 H19 V20 H5 Z");
            lockPath.Stroke = locked
                ? BrushFromHex(isLightMenu ? "#FFB45309" : "#FFFBBF24")
                : BrushFromHex(isLightMenu ? "#FF475569" : "#FF94A3B8");
            lockPath.StrokeThickness = 1.7;
            lockPath.StrokeStartLineCap = PenLineCap.Round;
            lockPath.StrokeEndLineCap = PenLineCap.Round;
            lockPath.StrokeLineJoin = PenLineJoin.Round;
            lockPath.Width = 24;
            lockPath.Height = 24;
            iconBox.Child = lockPath;
            row.Children.Add(iconBox);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = locked ? Loc.T("解锁此监控面板", "Unlock This Monitor") : Loc.T("锁定此监控面板", "Lock This Monitor"),
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex(isLightMenu ? "#FF111827" : "#FFF3F4F6")
            });
            texts.Children.Add(new TextBlock
            {
                Text = locked
                    ? Loc.T("当前：此监控面板已锁定（独立于格子）", "Locked (independent from boxes)")
                    : Loc.T("当前：可自由移动与缩放", "Unlocked (free to move & resize)"),
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0),
                Foreground = locked
                    ? BrushFromHex(isLightMenu ? "#FFB45309" : "#FFFBBF24")
                    : BrushFromHex(isLightMenu ? "#FF64748B" : "#FF94A3B8")
            });
            row.Children.Add(texts);

            MenuItem mi = new MenuItem { Header = row };
            mi.Click += delegate { ToggleSingleNoteLock(); };
            return mi;
        }

        private void AddMonitorToggleOption(MenuItem parent, string label, bool currentValue, Action<bool> setter)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = currentValue;
            mi.Click += delegate
            {
                setter(mi.IsChecked);
                if (_monitorView != null) _monitorView.ApplyModuleVisibility();
                _manager.SaveConfigDebounced();
            };
            parent.Items.Add(mi);
        }

        private void AddMonitorRateOption(MenuItem parent, string label, int ms)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = (Model.MonitorRefreshMs == ms);
            mi.Click += delegate
            {
                Model.MonitorRefreshMs = ms;
                if (_monitorTimer != null)
                {
                    _monitorTimer.Interval = TimeSpan.FromMilliseconds(ms);
                }
                _manager.SaveConfigDebounced();
            };
            parent.Items.Add(mi);
        }

        private void ShowNoteContextMenu()
        {
            ContextMenu menu = MenuTheme.CreateFluentMenu(_manager.Config.Theme);

            menu.Items.Add(CreateNoteLockMenuItem());
            menu.Items.Add(new Separator());

            if (_noteEditor != null)
            {
                bool hasSel = !string.IsNullOrEmpty(_noteEditor.SelectedText);
                if (hasSel)
                {
                    AddMenuItem(menu, Loc.T("复制选中文字", "Copy Selection"), delegate { _noteEditor.Copy(); });
                    AddMenuItem(menu, Loc.T("剪切选中文字", "Cut Selection"), delegate { _noteEditor.Cut(); });
                }
                AddMenuItem(menu, Loc.T("粘贴", "Paste"), delegate { _noteEditor.Paste(); });
                AddMenuItem(menu, Loc.T("复制全部便签内容", "Copy All Note Text"), delegate
                {
                    try { if (!string.IsNullOrEmpty(_noteEditor.Text)) Clipboard.SetText(_noteEditor.Text); } catch { }
                });
                menu.Items.Add(new Separator());
            }

            AddMenuItem(menu, Loc.T("重命名便签标题", "Rename Note"), delegate { BeginTitleEdit(); });
            AddMenuItem(menu, Model.IsCollapsed ? Loc.T("展开便签", "Expand Note") : Loc.T("卷起折叠便签", "Roll Up Note"), delegate { ToggleCollapse(); });

            MenuItem fontMenu = new MenuItem { Header = Loc.T("便签字体大小", "Note Font Size") };
            AddNoteFontOption(fontMenu, Loc.T("小巧 (12.5px)", "Small (12.5px)"), 12.5);
            AddNoteFontOption(fontMenu, Loc.T("标准清晰 (14.5px · 推荐)", "Standard (14.5px · Recommended)"), 14.5);
            AddNoteFontOption(fontMenu, Loc.T("舒适偏大 (16px)", "Large (16px)"), 16.0);
            AddNoteFontOption(fontMenu, Loc.T("大字号 (18px)", "Extra Large (18px)"), 18.0);
            menu.Items.Add(fontMenu);

            menu.Items.Add(new Separator());
            MenuItem delItem = new MenuItem { Header = Loc.T("删除此便签", "Delete This Note"), Tag = "Danger" };
            delItem.Click += delegate
            {
                MessageBoxResult r = MessageBox.Show(
                    Loc.F("确定删除便签「{0}」及其文字内容吗？", "Delete sticky note \"{0}\" and its content?", Model.Title),
                    Loc.T("删除便签", "Delete Sticky Note"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (r == MessageBoxResult.Yes)
                {
                    _manager.DeleteFence(Model.Id);
                }
            };
            menu.Items.Add(delItem);

            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        private MenuItem CreateNoteLockMenuItem()
        {
            bool locked = Model.IsLocked;
            bool isLightMenu = string.Equals(_manager.Config.Theme, "Light", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(_manager.Config.Theme, "Crystal", StringComparison.OrdinalIgnoreCase);

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Viewbox iconBox = new Viewbox { Width = 16, Height = 16, Margin = new Thickness(-14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path lockPath = new System.Windows.Shapes.Path();
            lockPath.Data = Geometry.Parse(locked
                ? "M7,11 V7.5 A5,5 0 0,1 17,7.5 V11 M5,11 H19 V20 H5 Z"
                : "M7,11 V7.5 A5,5 0 0,1 16.5,5.5 M5,11 H19 V20 H5 Z");
            lockPath.Stroke = locked
                ? BrushFromHex(isLightMenu ? "#FFB45309" : "#FFFBBF24")
                : BrushFromHex(isLightMenu ? "#FF475569" : "#FF94A3B8");
            lockPath.StrokeThickness = 1.7;
            lockPath.StrokeStartLineCap = PenLineCap.Round;
            lockPath.StrokeEndLineCap = PenLineCap.Round;
            lockPath.StrokeLineJoin = PenLineJoin.Round;
            lockPath.Width = 24;
            lockPath.Height = 24;
            iconBox.Child = lockPath;
            row.Children.Add(iconBox);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = locked ? Loc.T("解锁此便签", "Unlock This Note") : Loc.T("锁定此便签", "Lock This Note"),
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex(isLightMenu ? "#FF111827" : "#FFF3F4F6")
            });
            texts.Children.Add(new TextBlock
            {
                Text = locked
                    ? Loc.T("当前：此便签已锁定（独立于格子）", "Locked (independent from boxes)")
                    : Loc.T("当前：此便签可自由移动与缩放", "Unlocked — free to move & resize"),
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0),
                Foreground = locked
                    ? BrushFromHex(isLightMenu ? "#FFB45309" : "#FFFBBF24")
                    : BrushFromHex(isLightMenu ? "#FF64748B" : "#FF94A3B8")
            });
            row.Children.Add(texts);

            MenuItem mi = new MenuItem { Header = row };
            mi.Click += delegate { ToggleSingleNoteLock(); };
            return mi;
        }

        private void AddNoteFontOption(MenuItem parent, string label, double fontSize)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = Math.Abs(Model.NoteFontSize - fontSize) < 0.3;
            mi.Click += delegate
            {
                Model.NoteFontSize = fontSize;
                if (_noteEditor != null)
                {
                    _noteEditor.FontSize = fontSize;
                    TextBlock.SetLineHeight(_noteEditor, fontSize * 1.56);
                }
                if (_notePlaceholder != null)
                {
                    _notePlaceholder.FontSize = fontSize;
                    _notePlaceholder.LineHeight = fontSize * 1.56;
                }
                _manager.SaveConfigDebounced();
            };
            parent.Items.Add(mi);
        }

        private void OnBodyMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            // Icon tiles mark MouseRightButtonUp as Handled=true, so any event reaching here is blank area inside the fence!
            e.Handled = true;
            ShowFenceContextMenu(_scrollViewer, true);
        }

        private void ShowFenceContextMenu(UIElement target)
        {
            ShowFenceContextMenu(target, false);
        }

        private void ShowFenceContextMenu(UIElement target, bool atMousePoint)
        {
            ContextMenu menu = MenuTheme.CreateFluentMenu(_manager.Config.Theme);

            // Prominent global Lock / Unlock item with padlock icon & live status subtitle
            menu.Items.Add(CreateLockMenuItem());
            menu.Items.Add(new Separator());

            AddMenuItem(menu, Loc.T("重命名分组", "Rename Box"), delegate { BeginTitleEdit(); });
            AddMenuItem(menu, Model.IsCollapsed ? Loc.T("展开格子", "Expand Box") : Loc.T("卷起折叠格子", "Roll Up Box"), delegate { ToggleCollapse(); });
            menu.Items.Add(new Separator());

            if (!Model.IsFolderPortal)
            {
                AddMenuItem(menu, Loc.T("添加文件 / 快捷方式...", "Add Files / Shortcuts..."), delegate { BrowseAndAddFiles(); });

                MenuItem sysMenu = new MenuItem { Header = Loc.T("添加系统原生图标", "Add System Icons") };
                AddSystemIconOption(sysMenu, Loc.T("此电脑", "This PC"), "shell:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
                AddSystemIconOption(sysMenu, Loc.T("回收站", "Recycle Bin"), "shell:::{645FF040-5081-101B-9F08-00AA002F954E}");
                AddSystemIconOption(sysMenu, Loc.T("控制面板", "Control Panel"), "shell:::{26EE0668-A00A-44D7-9371-BEB064C98683}");
                AddSystemIconOption(sysMenu, Loc.T("网络", "Network"), "shell:::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}");
                AddSystemIconOption(sysMenu, Loc.T("用户文件夹", "User Folder"), "shell:::{59031A47-3F72-44A7-89C5-5595FE6B30EE}");
                menu.Items.Add(sysMenu);

                AddMenuItem(menu, Loc.T("改为映射本地文件夹...", "Switch to Folder Portal..."), delegate { SwitchToFolderPortal(); });
            }
            else
            {
                AddMenuItem(menu, Loc.T("在资源管理器中打开此文件夹", "Open Folder in Explorer"), delegate { OpenPortalFolderInExplorer(); });
                AddMenuItem(menu, Loc.T("更换映射文件夹...", "Change Mirrored Folder..."), delegate { SwitchToFolderPortal(); });
                AddMenuItem(menu, Loc.T("切换为自定义虚拟分组", "Convert to Virtual Group"), delegate
                {
                    Model.IsFolderPortal = false;
                    Model.PortalPath = "";
                    SetupPortalWatcher();
                    RefreshItems();
                    _manager.SaveConfigDebounced();
                });
            }

            MenuItem sortMenu = new MenuItem { Header = Loc.T("图标排序方式", "Sort Icons By") };
            AddSortOption(sortMenu, Loc.T("手动顺序", "Manual Order"), "Manual");
            AddSortOption(sortMenu, Loc.T("按名称 (A → Z)", "Name (A → Z)"), "NameAsc");
            AddSortOption(sortMenu, Loc.T("按类型分组", "File Type"), "Type");
            AddSortOption(sortMenu, Loc.T("按修改时间", "Date Modified"), "ModifiedDesc");
            menu.Items.Add(sortMenu);

            MenuItem styleMenu = new MenuItem { Header = Loc.T("切换图标视觉风格", "Icon Style") };
            AddIconStyleOption(styleMenu, Loc.T("超清原生态（去箭头）", "HD Original (Arrow-Free)"), "HDOriginal");
            AddIconStyleOption(styleMenu, Loc.T("统一圆角玻璃底座", "Unified Glass Tiles"), "GlassSquircle");
            AddIconStyleOption(styleMenu, Loc.T("系统原生风格", "Classic System"), "Classic");
            menu.Items.Add(styleMenu);

            menu.Items.Add(new Separator());
            AddMenuItem(menu, Loc.T("新建空白分组格子", "New Empty Box"), delegate { _manager.CreateNewVirtualFence(); });
            AddMenuItem(menu, Loc.T("外观与毛玻璃设置...", "Appearance & Settings..."), delegate { _manager.ShowSettingsWindow(); });
            menu.Items.Add(new Separator());

            MenuItem delItem = new MenuItem { Header = Loc.T("删除此格子", "Delete This Box"), Tag = "Danger" };
            delItem.Click += delegate
            {
                MessageBoxResult r = MessageBox.Show(
                    Loc.F("确定删除分组「{0}」吗？\n（仅删除收纳盒子，不会删除电脑里的任何原文件）",
                          "Delete box \"{0}\"?\n(Only removes the box; original files on your PC stay untouched.)", Model.Title),
                    Loc.T("删除分组", "Delete Box"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (r == MessageBoxResult.Yes)
                {
                    _manager.DeleteFence(Model.Id);
                }
            };
            menu.Items.Add(delItem);

            if (atMousePoint)
            {
                menu.Placement = PlacementMode.MousePoint;
            }
            else
            {
                menu.PlacementTarget = target;
            }
            menu.IsOpen = true;
        }

        private MenuItem CreateLockMenuItem()
        {
            bool locked = IsEffectivelyLocked();
            bool isLightMenu = string.Equals(_manager.Config.Theme, "Light", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(_manager.Config.Theme, "Crystal", StringComparison.OrdinalIgnoreCase);

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Viewbox iconBox = new Viewbox { Width = 16, Height = 16, Margin = new Thickness(-14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path lockPath = new System.Windows.Shapes.Path();
            lockPath.Data = Geometry.Parse(locked
                ? "M7,11 V7.5 A5,5 0 0,1 17,7.5 V11 M5,11 H19 V20 H5 Z"
                : "M7,11 V7.5 A5,5 0 0,1 16.5,5.5 M5,11 H19 V20 H5 Z");
            lockPath.Stroke = locked
                ? BrushFromHex(isLightMenu ? "#FFB45309" : "#FFFBBF24")
                : BrushFromHex(isLightMenu ? "#FF475569" : "#FF94A3B8");
            lockPath.StrokeThickness = 1.7;
            lockPath.StrokeStartLineCap = PenLineCap.Round;
            lockPath.StrokeEndLineCap = PenLineCap.Round;
            lockPath.StrokeLineJoin = PenLineJoin.Round;
            lockPath.Width = 24;
            lockPath.Height = 24;
            iconBox.Child = lockPath;
            row.Children.Add(iconBox);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = locked ? Loc.T("解锁格子（全部）", "Unlock All Boxes") : Loc.T("锁定格子（全部）", "Lock All Boxes"),
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = BrushFromHex(isLightMenu ? "#FF111827" : "#FFF3F4F6")
            });
            texts.Children.Add(new TextBlock
            {
                Text = locked
                    ? Loc.T("当前：所有格子位置已锁定", "All icon boxes are locked")
                    : Loc.T("当前：所有格子可自由移动与缩放", "All icon boxes are free to move & resize"),
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0),
                Foreground = locked
                    ? BrushFromHex(isLightMenu ? "#FFB45309" : "#FFFBBF24")
                    : BrushFromHex(isLightMenu ? "#FF64748B" : "#FF94A3B8")
            });
            row.Children.Add(texts);

            MenuItem mi = new MenuItem { Header = row };
            mi.Click += delegate { ToggleGlobalLock(); };
            return mi;
        }

        private void AddSortOption(MenuItem parent, string label, string mode)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = string.Equals(Model.SortMode, mode, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                Model.SortMode = mode;
                RefreshItems();
                _manager.SaveConfigDebounced();
            };
            parent.Items.Add(mi);
        }

        private void AddIconStyleOption(MenuItem parent, string label, string styleKey)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = string.Equals(_manager.Config.IconStyle, styleKey, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                _manager.Config.IconStyle = styleKey;
                _manager.ApplyAppearanceToAll();
                _manager.SaveConfigDebounced();
            };
            parent.Items.Add(mi);
        }

        private void AddSystemIconOption(MenuItem parent, string label, string shellPath)
        {
            MenuItem mi = new MenuItem { Header = label };
            mi.Click += delegate
            {
                InsertVirtualItemAtIndex(new FenceItemModel(shellPath, label), Model.Items.Count);
            };
            parent.Items.Add(mi);
        }

        private void ShowItemContextMenu(FenceItemModel item, UIElement target)
        {
            ContextMenu menu = MenuTheme.CreateFluentMenu(_manager.Config.Theme);
            AddMenuItem(menu, Loc.T("打开", "Open"), delegate { LaunchItem(item); });

            bool isRecycleBin = NativeMethods.IsRecycleBinPath(item.Path);
            if (isRecycleBin)
            {
                long binCount = NativeMethods.GetRecycleBinItemCount();
                MenuItem emptyBinItem = new MenuItem
                {
                    Header = (binCount > 0)
                        ? Loc.F("清空回收站（{0} 项）", "Empty Recycle Bin ({0} items)", binCount)
                        : Loc.T("清空回收站（已空）", "Empty Recycle Bin (Empty)"),
                    IsEnabled = (binCount > 0)
                };
                emptyBinItem.Click += delegate
                {
                    NativeMethods.SHEmptyRecycleBin(_hwnd, null, 0);
                    _manager.RefreshRecycleBinIcons();
                };
                menu.Items.Add(emptyBinItem);
            }
            else if (!IconService.IsShellVirtualPath(item.Path))
            {
                AddMenuItem(menu, Loc.T("打开所在文件夹", "Open File Location"), delegate
                {
                    try
                    {
                        Process.Start("explorer.exe", string.Format("/select,\"{0}\"", item.Path));
                    }
                    catch { }
                });
            }

            if (!Model.IsFolderPortal)
            {
                menu.Items.Add(new Separator());
                AddMenuItem(menu, Loc.T("重命名", "Rename"), delegate { PromptRenameItem(item); });
                AddMenuItem(menu, Loc.T("更换自定义图标 (PNG / ICO)...", "Change Custom Icon (PNG / ICO)..."), delegate { PickCustomIconForItem(item); });
                AddMenuItem(menu, Loc.T("刷新此图标", "Refresh Icon"), delegate
                {
                    IconService.InvalidatePath(item.Path);
                    if (!string.IsNullOrEmpty(item.CustomIconPath)) IconService.InvalidatePath(item.CustomIconPath);
                    RefreshItems();
                });
                if (!string.IsNullOrEmpty(item.CustomIconPath))
                {
                    AddMenuItem(menu, Loc.T("恢复默认图标", "Reset Default Icon"), delegate
                    {
                        string oldCustom = item.CustomIconPath;
                        item.CustomIconPath = "";
                        IconService.InvalidatePath(item.Path);
                        IconService.InvalidatePath(oldCustom);
                        RefreshItems();
                        _manager.SaveConfigDebounced();
                    });
                }
                menu.Items.Add(new Separator());
                MenuItem removeItem = new MenuItem { Header = Loc.T("从格子移除（不删原文件）", "Remove from Box (Keep Original File)"), Tag = "Danger" };
                removeItem.Click += delegate
                {
                    string shownName = !string.IsNullOrEmpty(item.DisplayName)
                        ? item.DisplayName
                        : IconService.GetFriendlyDisplayName(item.Path);
                    MessageBoxResult r = MessageBox.Show(
                        Loc.F("确定从格子中移除「{0}」吗？\n（仅从格子移除，不会删除电脑里的原文件）",
                              "Remove \"{0}\" from this box?\n(Only removes it from the box; the original file on your PC stays untouched.)", shownName),
                        Loc.T("移除图标", "Remove Icon"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (r != MessageBoxResult.Yes) return;
                    Model.Items.Remove(item);
                    RefreshItems();
                    _manager.SaveConfigDebounced();
                };
                menu.Items.Add(removeItem);
            }

            menu.PlacementTarget = target;
            menu.IsOpen = true;
        }

        private void PromptRenameItem(FenceItemModel item)
        {
            if (Model.IsFolderPortal || item == null) return;

            Window dlg = new Window();
            dlg.Title = Loc.T("重命名", "Rename");
            dlg.Width = 404;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.ShowInTaskbar = false;
            dlg.Topmost = true;
            dlg.UseLayoutRounding = true;
            dlg.SnapsToDevicePixels = true;
            dlg.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            TextOptions.SetTextFormattingMode(dlg, TextFormattingMode.Display);

            Grid outer = new Grid { Margin = new Thickness(14) };

            Border shadowPlate = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = Brushes.White,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 22,
                    ShadowDepth = 5,
                    Direction = 270,
                    Opacity = 0.22
                }
            };
            outer.Children.Add(shadowPlate);

            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = Brushes.White,
                BorderBrush = BrushFromHex("#FFD8E2F0"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(22, 18, 22, 18)
            };

            StackPanel root = new StackPanel();

            // Header (draggable)
            StackPanel header = new StackPanel { Background = Brushes.Transparent };
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.LeftButton == MouseButtonState.Pressed)
                {
                    try { dlg.DragMove(); } catch { }
                }
            };
            header.Children.Add(new TextBlock
            {
                Text = Loc.T("重命名快捷方式", "Rename Shortcut"),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#FF0F172A")
            });
            header.Children.Add(new TextBlock
            {
                Text = Loc.T("仅修改格子内的显示名称，不会改动电脑原文件名。", "Changes only the label in this box; original file stays untouched."),
                FontSize = 11.5,
                Foreground = BrushFromHex("#FF64748B"),
                Margin = new Thickness(0, 4, 0, 14)
            });
            root.Children.Add(header);

            // Input box inside crisp rounded border
            Border inputWrap = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = BrushFromHex("#FFF8FAFC"),
                BorderBrush = BrushFromHex("#FF93C5FD"),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(10, 7, 10, 7)
            };
            TextBox inputBox = new TextBox
            {
                Text = string.IsNullOrEmpty(item.DisplayName) ? IconService.GetFriendlyDisplayName(item.Path) : item.DisplayName,
                FontSize = 13.5,
                Foreground = BrushFromHex("#FF0F172A"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CaretBrush = BrushFromHex("#FF2563EB"),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            inputWrap.Child = inputBox;
            root.Children.Add(inputWrap);

            // Action row
            Grid btnRow = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button resetBtn = CreateDialogButton(Loc.T("恢复原名", "Reset"), false);
            resetBtn.HorizontalAlignment = HorizontalAlignment.Left;
            resetBtn.Click += delegate
            {
                inputBox.Text = IconService.GetFriendlyDisplayName(item.Path);
                inputBox.Focus();
                inputBox.SelectAll();
            };
            Grid.SetColumn(resetBtn, 0);
            btnRow.Children.Add(resetBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button cancelBtn = CreateDialogButton(Loc.T("取消", "Cancel"), false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate { dlg.DialogResult = false; dlg.Close(); };

            Action commitRename = delegate
            {
                string trimmed = (inputBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(trimmed)) return;
                item.DisplayName = trimmed;
                dlg.DialogResult = true;
                dlg.Close();
            };

            Button okBtn = CreateDialogButton(Loc.T("确定", "Save"), true);
            okBtn.MinWidth = 74;
            okBtn.Click += delegate { commitRename(); };

            rightBtns.Children.Add(cancelBtn);
            rightBtns.Children.Add(okBtn);
            Grid.SetColumn(rightBtns, 1);
            btnRow.Children.Add(rightBtns);
            root.Children.Add(btnRow);

            card.Child = root;
            outer.Children.Add(card);
            dlg.Content = outer;

            inputBox.KeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Enter)
                {
                    ev.Handled = true;
                    commitRename();
                }
                else if (ev.Key == Key.Escape)
                {
                    ev.Handled = true;
                    dlg.DialogResult = false;
                    dlg.Close();
                }
            };

            dlg.Loaded += delegate
            {
                dlg.Activate();
                inputBox.Focus();
                inputBox.SelectAll();
            };

            if (dlg.ShowDialog() == true)
            {
                RefreshItems();
                _manager.SaveConfigDebounced();
            }
        }

        private static Button CreateDialogButton(string text, bool isPrimary)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Cursor = Cursors.Hand;
            btn.Height = 32;
            btn.Padding = new Thickness(14, 0, 14, 0);
            btn.FontSize = 12.5;
            btn.FontWeight = isPrimary ? FontWeights.SemiBold : FontWeights.Normal;
            btn.Background = isPrimary ? BrushFromHex("#FF2563EB") : Brushes.White;
            btn.Foreground = isPrimary ? Brushes.White : BrushFromHex("#FF334155");
            btn.BorderBrush = isPrimary ? BrushFromHex("#FF2563EB") : BrushFromHex("#FFCBD5E1");
            btn.BorderThickness = new Thickness(1);

            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "  <Border x:Name='Bd' CornerRadius='8' Background='{TemplateBinding Background}' " +
                "          BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' " +
                "          Padding='{TemplateBinding Padding}'>" +
                "    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "  </Border>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='Bd' Property='Opacity' Value='0.88'/>" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            btn.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            return btn;
        }

        private void PickCustomIconForItem(FenceItemModel item)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = Loc.T("选择精美的自定义图标", "Choose Custom Icon");
            dlg.Filter = Loc.T("图标与图片 (*.png;*.ico;*.jpg;*.jpeg;*.webp)|*.png;*.ico;*.jpg;*.jpeg;*.webp|所有文件 (*.*)|*.*",
                               "Icons & Images (*.png;*.ico;*.jpg;*.jpeg;*.webp)|*.png;*.ico;*.jpg;*.jpeg;*.webp|All Files (*.*)|*.*");
            if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FileName))
            {
                item.CustomIconPath = dlg.FileName;
                IconService.InvalidatePath(item.Path);
                IconService.InvalidatePath(dlg.FileName);
                RefreshItems();
                _manager.SaveConfigDebounced();
            }
        }

        private static void AddMenuItem(ContextMenu menu, string header, Action onClick)
        {
            MenuItem mi = new MenuItem { Header = header };
            mi.Click += delegate { onClick(); };
            menu.Items.Add(mi);
        }

        private void BrowseAndAddFiles()
        {
            if (Model.IsFolderPortal)
            {
                OpenPortalFolderInExplorer();
                return;
            }

            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = Loc.T("选择要放入格子的文件或快捷方式", "Select Files or Shortcuts to Add");
            dlg.Multiselect = true;
            dlg.DereferenceLinks = false;
            if (dlg.ShowDialog() == true)
            {
                AddPathsToVirtualFence(dlg.FileNames);
            }
        }

        private void SwitchToFolderPortal()
        {
            using (WinForms.FolderBrowserDialog dlg = new WinForms.FolderBrowserDialog())
            {
                dlg.Description = Loc.T("选择要实时映射到此格子的本地文件夹", "Select a local folder to mirror in this box");
                if (!string.IsNullOrEmpty(Model.PortalPath) && Directory.Exists(Model.PortalPath))
                {
                    dlg.SelectedPath = Model.PortalPath;
                }
                if (dlg.ShowDialog() == WinForms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    Model.IsFolderPortal = true;
                    Model.PortalPath = dlg.SelectedPath;
                    if (Model.Title == "新建分组" || Model.Title == "未命名分组" || Model.Title == "New Box" || Model.Title == "Untitled Box")
                    {
                        Model.Title = IconService.GetFriendlyDisplayName(dlg.SelectedPath);
                    }
                    SetupPortalWatcher();
                    RefreshItems();
                    _manager.SaveConfigDebounced();
                }
            }
        }

        private void OpenPortalFolderInExplorer()
        {
            if (string.IsNullOrEmpty(Model.PortalPath) || !Directory.Exists(Model.PortalPath)) return;
            try
            {
                Process.Start("explorer.exe", string.Format("\"{0}\"", Model.PortalPath));
            }
            catch { }
        }

        private void SetupPortalWatcher()
        {
            DisposeWatcher();
            if (!Model.IsFolderPortal || string.IsNullOrEmpty(Model.PortalPath) || !Directory.Exists(Model.PortalPath))
                return;

            try
            {
                _watcher = new FileSystemWatcher(Model.PortalPath);
                _watcher.IncludeSubdirectories = false;
                _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                FileSystemEventHandler handler = delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _watcherDebounce.Stop();
                        _watcherDebounce.Start();
                    }));
                };
                _watcher.Created += handler;
                _watcher.Deleted += handler;
                _watcher.Changed += handler;
                _watcher.Renamed += delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _watcherDebounce.Stop();
                        _watcherDebounce.Start();
                    }));
                };
                _watcher.EnableRaisingEvents = true;
            }
            catch
            {
                DisposeWatcher();
            }
        }

        private void DisposeWatcher()
        {
            if (_watcher != null)
            {
                try
                {
                    _watcher.EnableRaisingEvents = false;
                    _watcher.Dispose();
                }
                catch { }
                _watcher = null;
            }
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _hoverOpenTimer.Stop();
            _hoverCloseTimer.Stop();
            _watcherDebounce.Stop();
            if (_monitorTimer != null)
            {
                _monitorTimer.Stop();
                _monitorTimer = null;
            }
            if (_monitorService != null)
            {
                _monitorService.Dispose();
                _monitorService = null;
            }
            DisposeWatcher();
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(c);
        }

        private class DragPayload
        {
            public string SourceFenceId;
            public FenceItemModel Item;
        }
    }
}
