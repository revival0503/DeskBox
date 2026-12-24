using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace DeskBox
{
    /// <summary>
    /// Luminous Bento frosted-glass system performance monitor view embedded inside a FenceWindow (IsMonitor == true).
    /// Matches DeskBox's outer glass shell while rendering crisp circular gauges, live area sparklines,
    /// semantic temperature pills, physical-NIC network speed, and storage bars.
    /// </summary>
    public class MonitorPanelView : UserControl
    {
        private readonly FenceModel _model;
        private bool _isLightTheme = false;
        private bool _useTextShadow = true;

        private StackPanel _rootStack;

        // Top 2-column Hero Row (CPU + GPU)
        private Grid _heroGrid;
        private Border _cpuCard;
        private Border _gpuCard;

        // CPU elements
        private TextBlock _cpuTitleTxt;
        private Border _cpuBadge;
        private Ellipse _cpuBadgeDot;
        private TextBlock _cpuBadgeTxt;
        private Path _cpuRingTrack;
        private Path _cpuRingArc;
        private TextBlock _cpuPctNum;
        private TextBlock _cpuPctSym;
        private Canvas _cpuSparkCanvas;
        private Polygon _cpuSparkArea;
        private Polyline _cpuSparkLine;
        private Ellipse _cpuSparkDot;
        private TextBlock _cpuSubTxt;

        // GPU elements
        private TextBlock _gpuTitleTxt;
        private Border _gpuBadge;
        private Ellipse _gpuBadgeDot;
        private TextBlock _gpuBadgeTxt;
        private Path _gpuRingTrack;
        private Path _gpuRingArc;
        private TextBlock _gpuPctNum;
        private TextBlock _gpuPctSym;
        private Canvas _gpuSparkCanvas;
        private Polygon _gpuSparkArea;
        private Polyline _gpuSparkLine;
        private Ellipse _gpuSparkDot;
        private TextBlock _gpuSubTxt;

        // Animated 3-Fan live RPM card (auto silent thermal control)
        private Border _fanCard;
        private TextBlock _fanTitleTxt;
        private Border _fanAutoBadge;
        private Ellipse _fanStatusDot;
        private TextBlock _fanAutoBadgeTxt;
        private Border _fanOpenBtn;
        private Grid _fanTurbinesGrid;
        private UIElement _fanCpuSlot;
        private UIElement _fanCaseSlot;
        private UIElement _fanGpuSlot;
        private FanTurbineVisual _fanCpuVisual;
        private FanTurbineVisual _fanCaseVisual;
        private FanTurbineVisual _fanGpuVisual;
        private bool _fanControlInstalled = false;
        private bool _fanControlRunning = false;
        private bool _externalPause = false;

        private class FanTurbineVisual
        {
            public Border Housing;
            public Canvas Rotor;
            public RotateTransform Rotate;
            public AnimationClock SpinClock;
            public bool IsPaused;
            public int LastRpm = -1;
            public TextBlock TitleTxt;
            public TextBlock RpmTxt;
            public Color AccentColor;
            public List<Path> BladePaths = new List<Path>();
            public Ellipse HubDot;
        }

        // Memory card
        private Border _ramCard;
        private TextBlock _ramTitleTxt;
        private TextBlock _ramDetailTxt;
        private TextBlock _ramPctTxt;
        private Border _ramBarTrack;
        private Border _ramBarFill;
        private double _lastRamPct = 0;

        // Network card
        private Border _netCard;
        private TextBlock _netDownLabel;
        private TextBlock _netDownVal;
        private TextBlock _netUpLabel;
        private TextBlock _netUpVal;
        private TextBlock _netNicTxt;
        private Border _netDivider;
        private Canvas _netSparkCanvas;
        private Polygon _netDownArea;
        private Polyline _netDownLine;
        private Polyline _netUpLine;

        // Disk card
        private Border _diskCard;
        private TextBlock _diskHeaderTxt;
        private TextBlock _uptimeTxt;
        private Grid _diskBarsGrid;
        private readonly List<DiskRowVisual> _diskVisuals = new List<DiskRowVisual>();

        private readonly List<Border> _subCards = new List<Border>();
        private readonly List<Path> _iconPaths = new List<Path>();
        private SystemSnapshot _lastSnapshot;

        private class DiskRowVisual
        {
            public string Name;
            public TextBlock NameTxt;
            public TextBlock FreeTxt;
            public TextBlock PctTxt;
            public Border Track;
            public Border Fill;
            public double LastPct;
        }

        public MonitorPanelView(FenceModel model)
        {
            _model = model;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            BuildUi();
            IsVisibleChanged += delegate
            {
                if (!IsVisible)
                {
                    PauseAllFanTurbines();
                }
                else
                {
                    RefreshFanStatus();
                }
            };
        }

        private void BuildUi()
        {
            _rootStack = new StackPanel();
            _rootStack.Margin = new Thickness(14, 2, 14, 12);

            // ========== 1. HERO ROW: CPU & GPU ==========
            _heroGrid = new Grid();
            _heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(9) });
            _heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _heroGrid.Margin = new Thickness(0, 0, 0, 8);

            _cpuCard = BuildHeroGaugeCard(
                "CPU",
                "M9,3 V5 M15,3 V5 M9,19 V21 M15,19 V21 M3,9 H5 M3,15 H5 M19,9 H21 M19,15 H21 M6,6 H18 V18 H6 Z M9.5,9.5 H14.5 V14.5 H9.5 Z",
                "#FF7DD3FC",
                out _cpuTitleTxt, out _cpuBadge, out _cpuBadgeDot, out _cpuBadgeTxt,
                out _cpuRingTrack, out _cpuRingArc, out _cpuPctNum, out _cpuPctSym,
                out _cpuSparkCanvas, out _cpuSparkArea, out _cpuSparkLine, out _cpuSparkDot,
                out _cpuSubTxt);
            Grid.SetColumn(_cpuCard, 0);
            _heroGrid.Children.Add(_cpuCard);

            _gpuCard = BuildHeroGaugeCard(
                "GPU",
                "M3,7 H19 A2,2 0 0,1 21,9 V16 A2,2 0 0,1 19,18 H3 V7 Z M7,12.5 A2.5,2.5 0 1,0 12,12.5 A2.5,2.5 0 1,0 7,12.5 M15.5,11 H18 M15.5,14 H18",
                "#FFE879F9",
                out _gpuTitleTxt, out _gpuBadge, out _gpuBadgeDot, out _gpuBadgeTxt,
                out _gpuRingTrack, out _gpuRingArc, out _gpuPctNum, out _gpuPctSym,
                out _gpuSparkCanvas, out _gpuSparkArea, out _gpuSparkLine, out _gpuSparkDot,
                out _gpuSubTxt);
            Grid.SetColumn(_gpuCard, 2);
            _heroGrid.Children.Add(_gpuCard);

            _rootStack.Children.Add(_heroGrid);

            // ========== 1.5. ANIMATED 3-FAN LIVE RPM CARD ==========
            _fanCard = CreateBentoSubCard(new Thickness(12, 8, 11, 9));
            _fanCard.CacheMode = null; // Fan card contains live animated rotors; keep sibling cards cached instead
            _fanCard.Margin = new Thickness(0, 0, 0, 8);

            StackPanel fanCardStack = new StackPanel();

            // Compact top bar: [Fan Icon + Title + Auto Badge] ... [Open FanControl]
            Grid fanTop = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            fanTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fanTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel fanLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _fanTitleTxt = new TextBlock
            {
                Text = Loc.T("散热风扇", "Cooling Fans"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            fanLeft.Children.Add(_fanTitleTxt);

            _fanAutoBadge = new Border
            {
                CornerRadius = new CornerRadius(8.5),
                Padding = new Thickness(6.5, 1.5, 6.5, 1.5),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = Loc.T(
                    "全自动静音温控：温度不高时保持低转静音，高负载发热自动提速保硬件安全",
                    "Auto silent thermal curve: quiet at low temps, ramps automatically under heavy heat")
            };
            StackPanel badgeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _fanStatusDot = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = BrushHex("#FF34D399"),
                Margin = new Thickness(0, 0, 4.5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _fanAutoBadgeTxt = new TextBlock
            {
                Text = Loc.T("自动温控", "Auto Quiet"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            badgeRow.Children.Add(_fanStatusDot);
            badgeRow.Children.Add(_fanAutoBadgeTxt);
            _fanAutoBadge.Child = badgeRow;
            fanLeft.Children.Add(_fanAutoBadge);

            Grid.SetColumn(fanLeft, 0);
            fanTop.Children.Add(fanLeft);

            // Subtle open FanControl button
            _fanOpenBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6.5),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = Loc.T("打开 FanControl 查看温控曲线", "Open FanControl curve settings")
            };
            _fanOpenBtn.Child = BuildMiniIcon("M14,4 H20 V10 M10,14 L20,4 M18,13 V18 A2,2 0 0,1 16,20 H6 A2,2 0 0,1 4,18 V8 A2,2 0 0,1 6,6 H11", 11.5);
            _fanOpenBtn.MouseEnter += delegate { _fanOpenBtn.Background = _isLightTheme ? BrushHex("#180F172A") : BrushHex("#28FFFFFF"); };
            _fanOpenBtn.MouseLeave += delegate { _fanOpenBtn.Background = Brushes.Transparent; };
            _fanOpenBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                FanControlBridge.OpenMainWindow();
            };
            Grid.SetColumn(_fanOpenBtn, 1);
            fanTop.Children.Add(_fanOpenBtn);
            fanCardStack.Children.Add(fanTop);

            // 3 animated turbine fans side-by-side: CPU | Case | GPU (auto-collapses any missing fan channel)
            _fanTurbinesGrid = new Grid();
            _fanTurbinesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _fanTurbinesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            _fanTurbinesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _fanTurbinesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            _fanTurbinesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _fanCpuSlot = BuildFanTurbineModule(Loc.T("CPU 风扇", "CPU Fan"), Color.FromRgb(125, 211, 252), out _fanCpuVisual);
            _fanCaseSlot = BuildFanTurbineModule(Loc.T("机箱风扇", "Case Fan"), Color.FromRgb(94, 234, 212), out _fanCaseVisual);
            _fanGpuSlot = BuildFanTurbineModule(Loc.T("显卡风扇", "GPU Fan"), Color.FromRgb(232, 121, 249), out _fanGpuVisual);

            Grid.SetColumn(_fanCpuSlot, 0);
            Grid.SetColumn(_fanCaseSlot, 2);
            Grid.SetColumn(_fanGpuSlot, 4);
            _fanTurbinesGrid.Children.Add(_fanCpuSlot);
            _fanTurbinesGrid.Children.Add(_fanCaseSlot);
            _fanTurbinesGrid.Children.Add(_fanGpuSlot);

            fanCardStack.Children.Add(_fanTurbinesGrid);

            _fanCard.Child = fanCardStack;
            _rootStack.Children.Add(_fanCard);

            // ========== 2. MEMORY BAR CARD ==========
            _ramCard = CreateBentoSubCard(new Thickness(13, 9, 13, 10));
            _ramCard.Margin = new Thickness(0, 0, 0, 8);

            StackPanel ramStack = new StackPanel();
            Grid ramTop = new Grid();
            ramTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ramTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ramTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel ramLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ramLeft.Children.Add(BuildMiniIcon("M4,8 H20 V16 H4 Z M7,8 V6 M10.5,8 V6 M14,8 V6 M17.5,8 V6 M7,16 V18 M12,16 V18 M17,16 V18", 13));
            _ramTitleTxt = new TextBlock
            {
                Text = Loc.T("内存", "RAM"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(6, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            ramLeft.Children.Add(_ramTitleTxt);
            Grid.SetColumn(ramLeft, 0);
            ramTop.Children.Add(ramLeft);

            _ramDetailTxt = new TextBlock
            {
                Text = "-- / -- GB",
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Grid.SetColumn(_ramDetailTxt, 1);
            ramTop.Children.Add(_ramDetailTxt);

            _ramPctTxt = new TextBlock
            {
                Text = "0%",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_ramPctTxt, 2);
            ramTop.Children.Add(_ramPctTxt);

            ramStack.Children.Add(ramTop);

            _ramBarTrack = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 8, 0, 0),
                ClipToBounds = true
            };
            Grid ramBarHost = new Grid();
            _ramBarFill = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0
            };
            ramBarHost.Children.Add(_ramBarFill);
            _ramBarTrack.Child = ramBarHost;
            _ramBarTrack.SizeChanged += delegate { UpdateBarFillWidth(_ramBarTrack, _ramBarFill, _lastRamPct); };
            ramStack.Children.Add(_ramBarTrack);

            _ramCard.Child = ramStack;
            _rootStack.Children.Add(_ramCard);

            // ========== 3. NETWORK LIVE SPEED CARD ==========
            _netCard = CreateBentoSubCard(new Thickness(13, 9, 13, 9));
            _netCard.Margin = new Thickness(0, 0, 0, 8);

            Grid netOuter = new Grid();
            netOuter.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            netOuter.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });

            Grid netCols = new Grid();
            netCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            netCols.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            netCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Download side
            StackPanel downCol = new StackPanel();
            StackPanel downHdr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border downPill = new Border
            {
                Width = 17,
                Height = 17,
                CornerRadius = new CornerRadius(8.5),
                Background = BrushHex("#5214B8A6"),
                Margin = new Thickness(0, 0, 6, 0)
            };
            downPill.Child = new TextBlock
            {
                Text = "↓",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = BrushHex("#FF99F6E4"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            downHdr.Children.Add(downPill);
            _netDownLabel = new TextBlock
            {
                Text = Loc.T("下载", "Down"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            downHdr.Children.Add(_netDownLabel);

            _netNicTxt = new TextBlock
            {
                Text = "",
                FontSize = 10,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 84
            };
            downHdr.Children.Add(_netNicTxt);
            downCol.Children.Add(downHdr);

            _netDownVal = new TextBlock
            {
                Text = "0.0 KB/s",
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 3, 0, 0)
            };
            downCol.Children.Add(_netDownVal);
            Grid.SetColumn(downCol, 0);
            netCols.Children.Add(downCol);

            // Subtle vertical divider
            _netDivider = new Border
            {
                Width = 1,
                Margin = new Thickness(10, 4, 12, 2),
                VerticalAlignment = VerticalAlignment.Stretch
            };
            Grid.SetColumn(_netDivider, 1);
            netCols.Children.Add(_netDivider);

            // Upload side
            StackPanel upCol = new StackPanel();
            StackPanel upHdr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border upPill = new Border
            {
                Width = 17,
                Height = 17,
                CornerRadius = new CornerRadius(8.5),
                Background = BrushHex("#568B5CF6"),
                Margin = new Thickness(0, 0, 6, 0)
            };
            upPill.Child = new TextBlock
            {
                Text = "↑",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = BrushHex("#FFF3E8FF"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            upHdr.Children.Add(upPill);
            _netUpLabel = new TextBlock
            {
                Text = Loc.T("上传", "Up"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            upHdr.Children.Add(_netUpLabel);
            upCol.Children.Add(upHdr);

            _netUpVal = new TextBlock
            {
                Text = "0.0 KB/s",
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 3, 0, 0)
            };
            upCol.Children.Add(_netUpVal);
            Grid.SetColumn(upCol, 2);
            netCols.Children.Add(upCol);

            Grid.SetRow(netCols, 0);
            netOuter.Children.Add(netCols);

            // Dual live network waveform ribbon
            _netSparkCanvas = new Canvas { Margin = new Thickness(0, 5, 0, 0), ClipToBounds = true };
            _netDownArea = new Polygon();
            _netDownLine = new Polyline
            {
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Stroke = BrushHex("#F26EE7B7")
            };
            _netUpLine = new Polyline
            {
                StrokeThickness = 1.4,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Stroke = BrushHex("#E6E9D5FF")
            };
            _netSparkCanvas.Children.Add(_netDownArea);
            _netSparkCanvas.Children.Add(_netUpLine);
            _netSparkCanvas.Children.Add(_netDownLine);
            _netSparkCanvas.SizeChanged += delegate
            {
                if (_lastSnapshot != null) RenderNetSparkline(_lastSnapshot);
            };
            Grid.SetRow(_netSparkCanvas, 1);
            netOuter.Children.Add(_netSparkCanvas);

            _netCard.Child = netOuter;
            _rootStack.Children.Add(_netCard);

            // ========== 4. STORAGE & UPTIME CARD ==========
            _diskCard = CreateBentoSubCard(new Thickness(13, 8, 13, 9));

            StackPanel diskStack = new StackPanel();
            Grid diskTop = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            diskTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            diskTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel diskHdrLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            diskHdrLeft.Children.Add(BuildMiniIcon("M4,6 A2,2 0 0,1 6,4 H18 A2,2 0 0,1 20,6 V18 A2,2 0 0,1 18,20 H6 A2,2 0 0,1 4,18 Z M4,14 H20 M16,17 H17", 12.5));
            _diskHeaderTxt = new TextBlock
            {
                Text = Loc.T("磁盘空间", "Storage"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            diskHdrLeft.Children.Add(_diskHeaderTxt);
            Grid.SetColumn(diskHdrLeft, 0);
            diskTop.Children.Add(diskHdrLeft);

            _uptimeTxt = new TextBlock
            {
                Text = "",
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_uptimeTxt, 1);
            diskTop.Children.Add(_uptimeTxt);

            diskStack.Children.Add(diskTop);

            _diskBarsGrid = new Grid();
            diskStack.Children.Add(_diskBarsGrid);

            _diskCard.Child = diskStack;
            _rootStack.Children.Add(_diskCard);

            Content = _rootStack;
            RefreshFanStatus();
            ApplyModuleVisibility();
        }

        private Border BuildHeroGaugeCard(
            string title,
            string iconPathData,
            string accentHex,
            out TextBlock titleTxt,
            out Border badge,
            out Ellipse badgeDot,
            out TextBlock badgeTxt,
            out Path ringTrack,
            out Path ringArc,
            out TextBlock pctNum,
            out TextBlock pctSym,
            out Canvas sparkCanvas,
            out Polygon sparkArea,
            out Polyline sparkLine,
            out Ellipse sparkDot,
            out TextBlock subTxt)
        {
            Border card = CreateBentoSubCard(new Thickness(12, 10, 12, 10));

            StackPanel sp = new StackPanel();

            // Header line: [Icon + Label] ... [Metric Pill]
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftLbl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftLbl.Children.Add(BuildMiniIcon(iconPathData, 13));
            titleTxt = new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            leftLbl.Children.Add(titleTxt);
            Grid.SetColumn(leftLbl, 0);
            top.Children.Add(leftLbl);

            badge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel bRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            badgeDot = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = BrushHex(accentHex),
                Margin = new Thickness(0, 0, 4.5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            bRow.Children.Add(badgeDot);
            badgeTxt = new TextBlock
            {
                Text = "--",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            bRow.Children.Add(badgeTxt);
            badge.Child = bRow;
            Grid.SetColumn(badge, 1);
            top.Children.Add(badge);
            sp.Children.Add(top);

            // Middle visual: Crisp 58px Donut Ring + Live Area Sparkline
            Grid mid = new Grid { Height = 58 };
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid ringHost = new Grid { Width = 58, Height = 58, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            ringTrack = new Path
            {
                Data = BuildCircleGeometry(29, 29, 24),
                StrokeThickness = 5.5,
                SnapsToDevicePixels = false
            };
            ringHost.Children.Add(ringTrack);

            ringArc = new Path
            {
                StrokeThickness = 5.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                SnapsToDevicePixels = false
            };
            ringHost.Children.Add(ringArc);

            StackPanel pctStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            pctNum = new TextBlock
            {
                Text = "0",
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            pctSym = new TextBlock
            {
                Text = "%",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(1, 0, 0, 2),
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = 0.82
            };
            pctStack.Children.Add(pctNum);
            pctStack.Children.Add(pctSym);
            ringHost.Children.Add(pctStack);

            Grid.SetColumn(ringHost, 0);
            mid.Children.Add(ringHost);

            // Live sparkline on right
            Canvas sc = new Canvas { VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 4), ClipToBounds = true };
            Polygon sa = new Polygon();
            Polyline sl = new Polyline
            {
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            Ellipse sd = new Ellipse
            {
                Width = 5,
                Height = 5,
                Visibility = Visibility.Collapsed
            };
            sc.Children.Add(sa);
            sc.Children.Add(sl);
            sc.Children.Add(sd);

            sparkCanvas = sc;
            sparkArea = sa;
            sparkLine = sl;
            sparkDot = sd;
            sc.SizeChanged += delegate
            {
                if (_lastSnapshot != null) UpdateSnapshot(_lastSnapshot);
            };
            Grid.SetColumn(sc, 2);
            mid.Children.Add(sc);

            sp.Children.Add(mid);

            // Bottom subtle hardware caption
            subTxt = new TextBlock
            {
                Text = "--",
                FontSize = 10.5,
                Margin = new Thickness(0, 7, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sp.Children.Add(subTxt);

            card.Child = sp;
            return card;
        }

        private UIElement BuildFanTurbineModule(string title, Color accentColor, out FanTurbineVisual visual)
        {
            FanTurbineVisual v = new FanTurbineVisual { AccentColor = accentColor };

            Grid row = new Grid { VerticalAlignment = VerticalAlignment.Center };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Circular frosted fan housing (32x32)
            v.Housing = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1.2),
                BorderBrush = new SolidColorBrush(Color.FromArgb(145, accentColor.R, accentColor.G, accentColor.B)),
                Background = BrushHex("#44051226"),
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = false
            };

            // 5-blade curved aerodynamic turbine rotor (24x24 centered at 12,12)
            v.Rotor = new Canvas
            {
                Width = 24,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            v.Rotate = new RotateTransform(0);
            v.Rotor.RenderTransform = v.Rotate;

            Geometry bladeGeom = Geometry.Parse("M 12,11.6 C 11.1,8.2 12.6,3.8 15.8,3.1 C 17.7,2.7 18.4,4.7 17.0,6.8 C 15.6,8.8 13.7,10.2 12.7,11.6 Z");
            SolidColorBrush bladeBrush = new SolidColorBrush(Color.FromArgb(235, accentColor.R, accentColor.G, accentColor.B));

            for (int i = 0; i < 5; i++)
            {
                Path blade = new Path
                {
                    Data = bladeGeom,
                    Fill = bladeBrush,
                    RenderTransform = new RotateTransform(i * 72.0, 12, 12)
                };
                v.BladePaths.Add(blade);
                v.Rotor.Children.Add(blade);
            }

            // Center metallic hub dot
            v.HubDot = new Ellipse
            {
                Width = 5.4,
                Height = 5.4,
                Fill = BrushHex("#FFF8FAFC"),
                Stroke = new SolidColorBrush(Color.FromArgb(200, accentColor.R, accentColor.G, accentColor.B)),
                StrokeThickness = 1.0
            };
            Canvas.SetLeft(v.HubDot, 12 - 2.7);
            Canvas.SetTop(v.HubDot, 12 - 2.7);
            v.Rotor.Children.Add(v.HubDot);

            // GPU-composited continuous rotation clock (20fps keeps tiny 24px blades smooth while cutting Win32 layered-window blits 3x!)
            v.Rotor.CacheMode = new BitmapCache();
            DoubleAnimation anim = new DoubleAnimation(0.0, 360.0, new Duration(TimeSpan.FromSeconds(1.0)));
            anim.RepeatBehavior = RepeatBehavior.Forever;
            Timeline.SetDesiredFrameRate(anim, 20);
            v.SpinClock = anim.CreateClock();
            v.Rotate.ApplyAnimationClock(RotateTransform.AngleProperty, v.SpinClock);
            v.SpinClock.Controller.Pause();
            v.IsPaused = true;

            v.Housing.Child = v.Rotor;
            Grid.SetColumn(v.Housing, 0);
            row.Children.Add(v.Housing);

            StackPanel txtCol = new StackPanel
            {
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            v.TitleTxt = new TextBlock
            {
                Text = title,
                FontSize = 10.2,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            v.RpmTxt = new TextBlock
            {
                Text = "-- RPM",
                FontSize = 11.8,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            txtCol.Children.Add(v.TitleTxt);
            txtCol.Children.Add(v.RpmTxt);

            Grid.SetColumn(txtCol, 1);
            row.Children.Add(txtCol);

            visual = v;
            return row;
        }

        private void UpdateFanTurbine(FanTurbineVisual v, bool hasRpm, int rpm, bool isGpu)
        {
            if (v == null) return;

            if (!hasRpm)
            {
                v.RpmTxt.Text = "-- RPM";
                SetTurbineRpmMotion(v, 0);
                return;
            }

            if (rpm <= 0)
            {
                v.RpmTxt.Text = isGpu ? Loc.T("停转", "0 RPM") : "0 RPM";
                v.RpmTxt.Opacity = 0.72;
                v.Rotor.Opacity = 0.42;
                SetTurbineRpmMotion(v, 0);
            }
            else
            {
                v.RpmTxt.Text = string.Format("{0} RPM", rpm);
                v.RpmTxt.Opacity = 1.0;
                v.Rotor.Opacity = 1.0;
                SetTurbineRpmMotion(v, rpm);
            }
        }

        public void SetExternalPause(bool paused)
        {
            if (_externalPause == paused) return;
            _externalPause = paused;
            if (paused)
            {
                PauseAllFanTurbines();
            }
            else if (IsVisible)
            {
                RefreshFanStatus();
            }
        }

        private void SetTurbineRpmMotion(FanTurbineVisual v, int rpm)
        {
            if (v == null || v.SpinClock == null || v.SpinClock.Controller == null) return;

            if (_externalPause || !IsVisible || rpm <= 0)
            {
                if (!v.IsPaused)
                {
                    v.SpinClock.Controller.Pause();
                    v.IsPaused = true;
                }
                v.LastRpm = rpm;
                return;
            }

            // Nonlinear speed curve: 738 RPM = calm ~0.60 rev/s, 940 RPM = ~0.75 rev/s, 1500+ RPM = brisk/fast 1.3-3.5 rev/s
            if (v.IsPaused || Math.Abs(rpm - v.LastRpm) >= 20)
            {
                double ratio = 0.22 + Math.Pow(rpm / 1000.0, 1.50) * 0.56;
                if (ratio < 0.32) ratio = 0.32;
                if (ratio > 4.2) ratio = 4.2;
                v.SpinClock.Controller.SpeedRatio = ratio;
                if (v.IsPaused)
                {
                    v.SpinClock.Controller.Resume();
                    v.IsPaused = false;
                }
                v.LastRpm = rpm;
            }
        }

        private void PauseAllFanTurbines()
        {
            FanTurbineVisual[] list = new FanTurbineVisual[] { _fanCpuVisual, _fanCaseVisual, _fanGpuVisual };
            for (int i = 0; i < list.Length; i++)
            {
                FanTurbineVisual v = list[i];
                if (v != null && v.SpinClock != null && v.SpinClock.Controller != null && !v.IsPaused)
                {
                    v.SpinClock.Controller.Pause();
                    v.IsPaused = true;
                }
            }
        }

        private void RefreshFanStatus()
        {
            FanControlStatus st = FanControlBridge.GetStatus();
            _fanControlInstalled = st.IsInstalled;
            _fanControlRunning = st.IsRunning;

            if (_fanStatusDot != null)
            {
                _fanStatusDot.Fill = _fanControlRunning ? BrushHex("#FF34D399") : BrushHex("#FFFBBF24");
                _fanAutoBadgeTxt.Text = _fanControlRunning
                    ? Loc.T("自动温控", "Auto Quiet")
                    : Loc.T("待启动", "Idle");
            }
            if (_lastSnapshot != null)
            {
                FanSpeedReadout spd = FanControlBridge.EvaluateSpeeds(_lastSnapshot, st);
                UpdateFanTurbine(_fanCpuVisual, spd.HasCpuRpm, spd.CpuRpm, false);
                UpdateFanTurbine(_fanCaseVisual, spd.HasCaseRpm, spd.CaseRpm, false);
                UpdateFanTurbine(_fanGpuVisual, spd.HasGpuRpm, spd.GpuRpm, true);
                ApplyAdaptiveFanSlots(spd.HasCpuRpm, spd.HasCaseRpm, spd.HasGpuRpm);
            }
            ApplyModuleVisibility();
        }

        private void ApplyAdaptiveFanSlots(bool hasCpu, bool hasCase, bool hasGpu)
        {
            if (_fanTurbinesGrid == null) return;
            // If none detected yet, keep all 3 visible as placeholders
            if (!hasCpu && !hasCase && !hasGpu)
            {
                hasCpu = hasCase = hasGpu = true;
            }
            _fanCpuSlot.Visibility = hasCpu ? Visibility.Visible : Visibility.Collapsed;
            _fanCaseSlot.Visibility = hasCase ? Visibility.Visible : Visibility.Collapsed;
            _fanGpuSlot.Visibility = hasGpu ? Visibility.Visible : Visibility.Collapsed;

            _fanTurbinesGrid.ColumnDefinitions[0].Width = hasCpu ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _fanTurbinesGrid.ColumnDefinitions[2].Width = hasCase ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _fanTurbinesGrid.ColumnDefinitions[4].Width = hasGpu ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

            bool showGap1 = hasCpu && (hasCase || hasGpu);
            bool showGap2 = hasCase && hasGpu;
            _fanTurbinesGrid.ColumnDefinitions[1].Width = showGap1 ? new GridLength(6) : new GridLength(0);
            _fanTurbinesGrid.ColumnDefinitions[3].Width = showGap2 ? new GridLength(6) : new GridLength(0);
        }

        private Border CreateBentoSubCard(Thickness padding)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(13);
            b.BorderThickness = new Thickness(1);
            b.Padding = padding;
            b.SnapsToDevicePixels = true;
            // Cache each sub-card as a GPU bitmap so fan rotor frames never re-rasterize 17 DropShadowEffects!
            b.CacheMode = new BitmapCache { EnableClearType = true };
            _subCards.Add(b);
            return b;
        }

        private Viewbox BuildMiniIcon(string pathData, double size)
        {
            Viewbox vb = new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
            Path p = new Path();
            p.Data = Geometry.Parse(pathData);
            p.StrokeThickness = 1.8;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Width = 24;
            p.Height = 24;
            vb.Child = p;
            _iconPaths.Add(p);
            return vb;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (palette == null) return;
            _isLightTheme = string.Equals(palette.Name, "Light", StringComparison.OrdinalIgnoreCase);
            bool isCrystal = string.Equals(palette.Name, "Crystal", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(palette.Name, "LiquidGlass", StringComparison.OrdinalIgnoreCase);
            _useTextShadow = palette.UseTextShadow;

            Brush primaryFg = BrushHex(palette.TitleTextHex);
            Brush secondaryFg = _isLightTheme ? BrushHex(palette.SubTextHex) : BrushHex("#F2F8FAFC");
            // On Crystal theme, use a refined translucent deep-sapphire glass scrim inside the outer crystal shell
            // so text & gauges stay 100% razor-sharp even directly over bright cyan/white wallpaper light beams!
            Brush subBg = _isLightTheme
                ? BrushHex("#96FFFFFF")
                : (isCrystal ? BrushHex("#4A081A33") : BrushHex("#24FFFFFF"));
            Brush subBorder = _isLightTheme
                ? BrushHex("#1C0F172A")
                : (isCrystal ? BrushHex("#46FFFFFF") : BrushHex("#34FFFFFF"));
            Brush trackBg = _isLightTheme
                ? BrushHex("#1C0F172A")
                : (isCrystal ? BrushHex("#3CFFFFFF") : BrushHex("#30FFFFFF"));
            Brush pillBg = _isLightTheme
                ? BrushHex("#140F172A")
                : (isCrystal ? BrushHex("#5C051226") : BrushHex("#34FFFFFF"));

            foreach (Border c in _subCards)
            {
                c.Background = subBg;
                c.BorderBrush = subBorder;
            }
            foreach (Path p in _iconPaths)
            {
                p.Stroke = primaryFg;
            }

            _cpuTitleTxt.Foreground = primaryFg;
            _cpuBadge.Background = pillBg;
            _cpuBadgeTxt.Foreground = primaryFg;
            _cpuRingTrack.Stroke = trackBg;
            _cpuPctNum.Foreground = primaryFg;
            _cpuPctSym.Foreground = primaryFg;
            _cpuSubTxt.Foreground = secondaryFg;

            _gpuTitleTxt.Foreground = primaryFg;
            _gpuBadge.Background = pillBg;
            _gpuBadgeTxt.Foreground = primaryFg;
            _gpuRingTrack.Stroke = trackBg;
            _gpuPctNum.Foreground = primaryFg;
            _gpuPctSym.Foreground = primaryFg;
            _gpuSubTxt.Foreground = secondaryFg;

            _ramTitleTxt.Foreground = primaryFg;
            _ramDetailTxt.Foreground = secondaryFg;
            _ramPctTxt.Foreground = primaryFg;
            _ramBarTrack.Background = trackBg;

            _fanTitleTxt.Foreground = primaryFg;
            _fanAutoBadge.Background = pillBg;
            _fanAutoBadgeTxt.Foreground = primaryFg;
            FanTurbineVisual[] fanList = new FanTurbineVisual[] { _fanCpuVisual, _fanCaseVisual, _fanGpuVisual };
            for (int i = 0; i < fanList.Length; i++)
            {
                FanTurbineVisual fv = fanList[i];
                if (fv == null) continue;
                fv.Housing.Background = _isLightTheme ? BrushHex("#140F172A") : BrushHex("#48051226");
                fv.TitleTxt.Foreground = secondaryFg;
                fv.RpmTxt.Foreground = primaryFg;
            }

            _netDownLabel.Foreground = secondaryFg;
            _netDownVal.Foreground = primaryFg;
            _netUpLabel.Foreground = secondaryFg;
            _netUpVal.Foreground = primaryFg;
            _netNicTxt.Foreground = secondaryFg;
            _netDivider.Background = _isLightTheme ? BrushHex("#180F172A") : BrushHex("#38FFFFFF");

            _diskHeaderTxt.Foreground = primaryFg;
            _uptimeTxt.Foreground = secondaryFg;

            foreach (DiskRowVisual dv in _diskVisuals)
            {
                dv.NameTxt.Foreground = primaryFg;
                dv.FreeTxt.Foreground = secondaryFg;
                dv.PctTxt.Foreground = primaryFg;
                dv.Track.Background = trackBg;
            }

            // Soft contrast shadow on bright Crystal glass so every label & numeral stays razor-sharp
            Effect boldFx = _useTextShadow
                ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1, Direction = 270, Opacity = 0.48 }
                : null;
            Effect softFx = _useTextShadow
                ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 3.5, ShadowDepth = 0.8, Direction = 270, Opacity = 0.38 }
                : null;

            _cpuPctNum.Effect = boldFx;
            _gpuPctNum.Effect = boldFx;
            _netDownVal.Effect = boldFx;
            _netUpVal.Effect = boldFx;
            _ramPctTxt.Effect = boldFx;

            _cpuTitleTxt.Effect = softFx;
            _gpuTitleTxt.Effect = softFx;
            _cpuSubTxt.Effect = softFx;
            _gpuSubTxt.Effect = softFx;
            _ramTitleTxt.Effect = softFx;
            _fanTitleTxt.Effect = softFx;
            _fanCpuVisual.TitleTxt.Effect = softFx;
            _fanCaseVisual.TitleTxt.Effect = softFx;
            _fanGpuVisual.TitleTxt.Effect = softFx;
            _fanCpuVisual.RpmTxt.Effect = softFx;
            _fanCaseVisual.RpmTxt.Effect = softFx;
            _fanGpuVisual.RpmTxt.Effect = softFx;
            _ramDetailTxt.Effect = softFx;
            _netDownLabel.Effect = softFx;
            _netUpLabel.Effect = softFx;
            _netNicTxt.Effect = softFx;
            _diskHeaderTxt.Effect = softFx;
            _uptimeTxt.Effect = softFx;

            if (_lastSnapshot != null)
            {
                UpdateSnapshot(_lastSnapshot);
            }
        }

        public void RefreshLanguage()
        {
            _fanTitleTxt.Text = Loc.T("散热风扇", "Cooling Fans");
            _fanAutoBadgeTxt.Text = _fanControlRunning ? Loc.T("自动温控", "Auto Quiet") : Loc.T("待启动", "Idle");
            _fanCpuVisual.TitleTxt.Text = Loc.T("CPU 风扇", "CPU Fan");
            _fanCaseVisual.TitleTxt.Text = Loc.T("机箱风扇", "Case Fan");
            _fanGpuVisual.TitleTxt.Text = Loc.T("显卡风扇", "GPU Fan");
            _ramTitleTxt.Text = Loc.T("内存", "RAM");
            _netDownLabel.Text = Loc.T("下载", "Down");
            _netUpLabel.Text = Loc.T("上传", "Up");
            _diskHeaderTxt.Text = Loc.T("磁盘空间", "Storage");
            if (_lastSnapshot != null)
            {
                UpdateSnapshot(_lastSnapshot);
            }
        }

        public void ApplyModuleVisibility()
        {
            bool showGpu = _model.MonitorShowGpu && (_lastSnapshot == null || _lastSnapshot.HasGpu);
            if (showGpu)
            {
                _gpuCard.Visibility = Visibility.Visible;
                _heroGrid.ColumnDefinitions[1].Width = new GridLength(10);
                _heroGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
                Grid.SetColumnSpan(_cpuCard, 1);
            }
            else
            {
                _gpuCard.Visibility = Visibility.Collapsed;
                _heroGrid.ColumnDefinitions[1].Width = new GridLength(0);
                _heroGrid.ColumnDefinitions[2].Width = new GridLength(0);
                Grid.SetColumnSpan(_cpuCard, 3);
            }

            _fanCard.Visibility = (_model.MonitorShowFan && _fanControlInstalled) ? Visibility.Visible : Visibility.Collapsed;
            _ramCard.Visibility = _model.MonitorShowRam ? Visibility.Visible : Visibility.Collapsed;
            _netCard.Visibility = _model.MonitorShowNet ? Visibility.Visible : Visibility.Collapsed;
            _diskCard.Visibility = _model.MonitorShowDisk ? Visibility.Visible : Visibility.Collapsed;
        }

        public void UpdateSnapshot(SystemSnapshot s)
        {
            if (s == null) return;
            _lastSnapshot = s;
            RefreshFanStatus();
            ApplyModuleVisibility();

            // 1. CPU (luminous ice-white to aqua gradient so it pops vibrantly on BOTH bright blue & dark wallpapers!)
            int cpuInt = (int)Math.Round(s.CpuPercent);
            _cpuPctNum.Text = cpuInt.ToString();
            Color cpuC1, cpuC2;
            Color cpuDef1 = _isLightTheme ? Color.FromRgb(2, 132, 199) : Color.FromRgb(224, 242, 254);
            Color cpuDef2 = _isLightTheme ? Color.FromRgb(37, 99, 235) : Color.FromRgb(103, 232, 249);
            GetLoadColors(s.CpuPercent, cpuDef1, cpuDef2, out cpuC1, out cpuC2);
            SetRingArc(_cpuRingArc, s.CpuPercent, cpuC1, cpuC2);
            RenderSparkline(_cpuSparkCanvas, _cpuSparkArea, _cpuSparkLine, _cpuSparkDot, s.CpuHistory, 100.0, cpuC1, cpuC2);

            if (s.HasCpuTemp)
            {
                _cpuBadgeTxt.Text = string.Format("{0:0}°C", s.CpuTempC);
                _cpuBadgeDot.Fill = new SolidColorBrush(GetTempColor(s.CpuTempC));
                _cpuBadge.ToolTip = Loc.F("CPU 实时核心温度：{0:0.0}°C", "CPU Live Temperature: {0:0.0}°C", s.CpuTempC);
            }
            else
            {
                _cpuBadgeTxt.Text = "--°C";
                _cpuBadgeDot.Fill = BrushHex("#99CBD5E1");
                _cpuBadge.ToolTip = Loc.T(
                    "CPU 温度需通过传感器伴侣（PawnIO）或 HWiNFO64 共享内存提供",
                    "CPU temperature requires the DeskBox Sensor helper (PawnIO) or HWiNFO64 shared memory");
            }
            _cpuSubTxt.Text = s.CpuName;

            // 2. GPU (luminous aurora violet-rose gradient — instantly distinct from CPU & vivid over blue glass)
            if (s.HasGpu && _model.MonitorShowGpu)
            {
                int gpuInt = (int)Math.Round(s.GpuPercent);
                _gpuPctNum.Text = gpuInt.ToString();
                Color gpuC1, gpuC2;
                Color gpuDef1 = _isLightTheme ? Color.FromRgb(124, 58, 237) : Color.FromRgb(245, 208, 254);
                Color gpuDef2 = _isLightTheme ? Color.FromRgb(79, 70, 229) : Color.FromRgb(192, 132, 252);
                GetLoadColors(s.GpuPercent, gpuDef1, gpuDef2, out gpuC1, out gpuC2);
                SetRingArc(_gpuRingArc, s.GpuPercent, gpuC1, gpuC2);
                RenderSparkline(_gpuSparkCanvas, _gpuSparkArea, _gpuSparkLine, _gpuSparkDot, s.GpuHistory, 100.0, gpuC1, gpuC2);

                if (s.HasGpuTemp)
                {
                    _gpuBadgeTxt.Text = string.Format("{0:0}°C", s.GpuTempC);
                    _gpuBadgeDot.Fill = new SolidColorBrush(GetTempColor(s.GpuTempC));
                }
                else
                {
                    _gpuBadgeTxt.Text = s.GpuName;
                    _gpuBadgeDot.Fill = new SolidColorBrush(gpuC1);
                }

                List<string> gpuParts = new List<string>();
                if (s.GpuVramTotalGB > 0.1)
                {
                    gpuParts.Add(Loc.F("显存 {0:0.0}/{1:0.0}G", "VRAM {0:0.0}/{1:0.0}G", s.GpuVramUsedGB, s.GpuVramTotalGB));
                }
                if (s.HasGpuFan)
                {
                    gpuParts.Add(Loc.F("风扇 {0}%", "Fan {0}%", s.GpuFanPercent));
                }
                else if (s.HasGpuPower)
                {
                    gpuParts.Add(string.Format("{0:0}W", s.GpuPowerWatts));
                }
                _gpuSubTxt.Text = (gpuParts.Count > 0) ? string.Join(" · ", gpuParts.ToArray()) : s.GpuName;
            }

            // 3. RAM
            if (_model.MonitorShowRam)
            {
                _lastRamPct = s.RamPercent;
                _ramPctTxt.Text = string.Format("{0:0}%", s.RamPercent);
                _ramDetailTxt.Text = string.Format("{0:0.0} / {1:0.0} GB", s.RamUsedGB, s.RamTotalGB);

                Color r1, r2;
                GetLoadColors(s.RamPercent, Color.FromRgb(52, 211, 153), Color.FromRgb(34, 211, 238), out r1, out r2);
                _ramBarFill.Background = MakeHorizontalGradient(r1, r2);
                UpdateBarFillWidth(_ramBarTrack, _ramBarFill, s.RamPercent);
            }

            // 4. Network
            if (_model.MonitorShowNet)
            {
                _netDownVal.Text = SystemMonitorService.FormatSpeed(s.NetDownBytesPerSec);
                _netUpVal.Text = SystemMonitorService.FormatSpeed(s.NetUpBytesPerSec);
                _netNicTxt.Text = string.IsNullOrEmpty(s.ActiveNicName) ? "" : s.ActiveNicName;
                RenderNetSparkline(s);
            }

            // 5. Storage & Uptime
            if (_model.MonitorShowDisk)
            {
                if (s.Uptime.TotalDays >= 1.0)
                {
                    _uptimeTxt.Text = Loc.F("已运行 {0}天 {1}小时", "Up {0}d {1}h", (int)s.Uptime.TotalDays, s.Uptime.Hours);
                }
                else
                {
                    _uptimeTxt.Text = Loc.F("已运行 {0}小时 {1}分", "Up {0}h {1}m", s.Uptime.Hours, s.Uptime.Minutes);
                }
                UpdateDiskBars(s.Disks);
            }
        }

        public static string BuildCollapsedSummary(SystemSnapshot s)
        {
            if (s == null) return "";
            List<string> parts = new List<string>();
            parts.Add(string.Format("CPU {0:0}%", s.CpuPercent));
            if (s.HasGpu)
            {
                if (s.HasGpuTemp)
                    parts.Add(string.Format("GPU {0:0}°C", s.GpuTempC));
                else
                    parts.Add(string.Format("GPU {0:0}%", s.GpuPercent));
            }
            parts.Add("↓" + SystemMonitorService.FormatShortSpeed(s.NetDownBytesPerSec));
            return string.Join(" · ", parts.ToArray());
        }

        private void UpdateDiskBars(List<DiskMetric> disks)
        {
            if (disks == null || disks.Count == 0) return;

            int showCount = Math.Min(4, disks.Count);
            bool needRebuild = (_diskVisuals.Count != showCount);
            if (!needRebuild)
            {
                for (int i = 0; i < showCount; i++)
                {
                    if (_diskVisuals[i].Name != disks[i].Name)
                    {
                        needRebuild = true;
                        break;
                    }
                }
            }

            if (needRebuild)
            {
                _diskBarsGrid.Children.Clear();
                _diskBarsGrid.ColumnDefinitions.Clear();
                _diskBarsGrid.RowDefinitions.Clear();
                _diskVisuals.Clear();

                int cols = (showCount == 1) ? 1 : 2;
                int rows = (int)Math.Ceiling((double)showCount / cols);
                for (int c = 0; c < cols; c++)
                {
                    if (c > 0) _diskBarsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                    _diskBarsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }
                for (int r = 0; r < rows; r++)
                {
                    _diskBarsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                }

                Brush primaryFg = _isLightTheme ? BrushHex("#FF18181B") : BrushHex("#FFFFFFFF");
                Brush secondaryFg = _isLightTheme ? BrushHex("#FF52525B") : BrushHex("#F2F8FAFC");
                Brush trackBg = _isLightTheme ? BrushHex("#1C0F172A") : BrushHex("#3CFFFFFF");
                Effect diskFx = _useTextShadow
                    ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 3.5, ShadowDepth = 0.8, Direction = 270, Opacity = 0.38 }
                    : null;

                for (int i = 0; i < showCount; i++)
                {
                    DiskMetric d = disks[i];
                    DiskRowVisual dv = new DiskRowVisual { Name = d.Name };

                    StackPanel cell = new StackPanel { Margin = new Thickness(0, i >= 2 ? 8 : 0, 0, 0) };
                    Grid hdr = new Grid();
                    hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    dv.NameTxt = new TextBlock { Text = d.Name, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = primaryFg, Effect = diskFx };
                    Grid.SetColumn(dv.NameTxt, 0);
                    hdr.Children.Add(dv.NameTxt);

                    dv.FreeTxt = new TextBlock { FontSize = 10.5, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = secondaryFg, Effect = diskFx };
                    Grid.SetColumn(dv.FreeTxt, 1);
                    hdr.Children.Add(dv.FreeTxt);

                    dv.PctTxt = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = primaryFg, Effect = diskFx };
                    Grid.SetColumn(dv.PctTxt, 2);
                    hdr.Children.Add(dv.PctTxt);

                    cell.Children.Add(hdr);

                    dv.Track = new Border
                    {
                        Height = 4.5,
                        CornerRadius = new CornerRadius(2.25),
                        Background = trackBg,
                        Margin = new Thickness(0, 5, 0, 0),
                        ClipToBounds = true
                    };
                    Grid inner = new Grid();
                    dv.Fill = new Border
                    {
                        Height = 4.5,
                        CornerRadius = new CornerRadius(2.25),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Width = 0
                    };
                    inner.Children.Add(dv.Fill);
                    dv.Track.Child = inner;
                    DiskRowVisual captured = dv;
                    dv.Track.SizeChanged += delegate { UpdateBarFillWidth(captured.Track, captured.Fill, captured.LastPct); };
                    cell.Children.Add(dv.Track);

                    int colIdx = (i % cols) * 2;
                    int rowIdx = i / cols;
                    Grid.SetColumn(cell, colIdx);
                    Grid.SetRow(cell, rowIdx);
                    _diskBarsGrid.Children.Add(cell);
                    _diskVisuals.Add(dv);
                }
            }

            for (int i = 0; i < showCount; i++)
            {
                DiskMetric d = disks[i];
                DiskRowVisual dv = _diskVisuals[i];
                dv.LastPct = d.UsedPercent;
                dv.FreeTxt.Text = Loc.F("{0:0}G 可用", "{0:0}G free", d.FreeGB);
                dv.PctTxt.Text = string.Format("{0:0}%", d.UsedPercent);

                Color c1 = _isLightTheme ? Color.FromRgb(37, 99, 235) : Color.FromRgb(224, 242, 254);
                Color c2 = _isLightTheme ? Color.FromRgb(99, 102, 241) : Color.FromRgb(165, 243, 252);
                if (d.UsedPercent >= 92) { c1 = Color.FromRgb(251, 113, 133); c2 = Color.FromRgb(244, 63, 94); }
                else if (d.UsedPercent >= 82) { c1 = Color.FromRgb(251, 191, 36); c2 = Color.FromRgb(245, 158, 11); }
                dv.Fill.Background = MakeHorizontalGradient(c1, c2);
                UpdateBarFillWidth(dv.Track, dv.Fill, d.UsedPercent);
            }
        }

        private void RenderNetSparkline(SystemSnapshot s)
        {
            double w = _netSparkCanvas.ActualWidth;
            double h = _netSparkCanvas.ActualHeight;
            if (w <= 8 || h <= 6 || s.NetDownHistory == null || s.NetDownHistory.Length < 2) return;

            double maxVal = 64 * 1024; // 64 KB/s baseline scale so idle noise stays flat & calm
            for (int i = 0; i < s.NetDownHistory.Length; i++)
            {
                if (s.NetDownHistory[i] > maxVal) maxVal = s.NetDownHistory[i];
            }
            if (s.NetUpHistory != null)
            {
                for (int i = 0; i < s.NetUpHistory.Length; i++)
                {
                    if (s.NetUpHistory[i] > maxVal) maxVal = s.NetUpHistory[i];
                }
            }

            BuildSparkPoints(s.NetDownHistory, maxVal, w, h, _netDownLine, _netDownArea, null);
            _netDownArea.Fill = MakeAreaGradient(Color.FromRgb(45, 212, 191), _isLightTheme ? (byte)65 : (byte)80);

            if (s.NetUpHistory != null)
            {
                BuildSparkPoints(s.NetUpHistory, maxVal, w, h, _netUpLine, null, null);
            }
        }

        private void RenderSparkline(
            Canvas canvas,
            Polygon area,
            Polyline line,
            Ellipse tipDot,
            double[] history,
            double maxVal,
            Color c1,
            Color c2)
        {
            double w = canvas.ActualWidth;
            double h = canvas.ActualHeight;
            if (w <= 8 || h <= 6 || history == null || history.Length < 2) return;

            line.Stroke = MakeHorizontalGradient(c1, c2);
            area.Fill = MakeAreaGradient(c1, _isLightTheme ? (byte)68 : (byte)88);
            tipDot.Fill = new SolidColorBrush(c2);
            BuildSparkPoints(history, maxVal, w, h, line, area, tipDot);
        }

        private static void BuildSparkPoints(
            double[] history,
            double maxVal,
            double w,
            double h,
            Polyline line,
            Polygon area,
            Ellipse tipDot)
        {
            int n = history.Length;
            double padTop = 3.0;
            double padBot = 2.0;
            double usableH = Math.Max(4.0, h - padTop - padBot);
            double stepX = (w - 4.0) / Math.Max(1, n - 1);

            PointCollection linePts = new PointCollection(n);
            PointCollection areaPts = (area != null) ? new PointCollection(n + 2) : null;
            if (areaPts != null) areaPts.Add(new Point(0, h));

            double lastX = 0;
            double lastY = h - padBot;

            for (int i = 0; i < n; i++)
            {
                double norm = (maxVal > 0) ? Math.Max(0, Math.Min(1.0, history[i] / maxVal)) : 0;
                double x = i * stepX;
                double y = padTop + usableH * (1.0 - norm);
                Point pt = new Point(x, y);
                linePts.Add(pt);
                if (areaPts != null) areaPts.Add(pt);
                lastX = x;
                lastY = y;
            }

            if (areaPts != null)
            {
                areaPts.Add(new Point(lastX, h));
                area.Points = areaPts;
            }
            line.Points = linePts;

            if (tipDot != null)
            {
                Canvas.SetLeft(tipDot, lastX - tipDot.Width / 2.0);
                Canvas.SetTop(tipDot, lastY - tipDot.Height / 2.0);
                tipDot.Visibility = Visibility.Visible;
            }
        }

        private static void SetRingArc(Path arcPath, double percent, Color c1, Color c2)
        {
            double clamped = Math.Max(1.0, Math.Min(99.8, percent));
            double cx = 29.0;
            double cy = 29.0;
            double r = 24.0;
            double angleDeg = clamped * 3.6;
            double startRad = -Math.PI / 2.0;
            double endRad = startRad + angleDeg * Math.PI / 180.0;

            Point startPt = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            Point endPt = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

            PathFigure fig = new PathFigure { StartPoint = startPt, IsClosed = false };
            fig.Segments.Add(new ArcSegment
            {
                Point = endPt,
                Size = new Size(r, r),
                IsLargeArc = angleDeg > 180.0,
                SweepDirection = SweepDirection.Clockwise
            });

            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(fig);
            arcPath.Data = geom;

            LinearGradientBrush br = new LinearGradientBrush(c1, c2, 45);
            arcPath.Stroke = br;
        }

        private static Geometry BuildCircleGeometry(double cx, double cy, double r)
        {
            return new EllipseGeometry(new Point(cx, cy), r, r);
        }

        private static void UpdateBarFillWidth(Border track, Border fill, double percent)
        {
            double w = track.ActualWidth;
            if (w <= 0) return;
            double frac = Math.Max(0, Math.Min(1.0, percent / 100.0));
            fill.Width = Math.Max(frac > 0.01 ? 6 : 0, w * frac);
        }

        private static void GetLoadColors(double pct, Color normal1, Color normal2, out Color c1, out Color c2)
        {
            if (pct >= 86)
            {
                c1 = Color.FromRgb(251, 113, 133);
                c2 = Color.FromRgb(244, 63, 94);
            }
            else if (pct >= 68)
            {
                c1 = Color.FromRgb(251, 191, 36);
                c2 = Color.FromRgb(245, 158, 11);
            }
            else
            {
                c1 = normal1;
                c2 = normal2;
            }
        }

        private static Color GetTempColor(double tempC)
        {
            if (tempC >= 75) return Color.FromRgb(251, 113, 133);
            if (tempC >= 60) return Color.FromRgb(251, 191, 36);
            return Color.FromRgb(52, 211, 153);
        }

        private static LinearGradientBrush MakeHorizontalGradient(Color c1, Color c2)
        {
            LinearGradientBrush br = new LinearGradientBrush(c1, c2, 0);
            return br;
        }

        private static LinearGradientBrush MakeAreaGradient(Color c, byte topAlpha)
        {
            LinearGradientBrush br = new LinearGradientBrush();
            br.StartPoint = new Point(0, 0);
            br.EndPoint = new Point(0, 1);
            br.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, c.R, c.G, c.B), 0.0));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(4, c.R, c.G, c.B), 1.0));
            return br;
        }

        private static SolidColorBrush BrushHex(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
    }
}
