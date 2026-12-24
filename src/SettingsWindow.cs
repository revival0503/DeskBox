using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace DeskBox
{
    public class SettingsWindow : Window
    {
        private readonly FenceManager _manager;
        private readonly Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();
        private string _activePage = "General";

        private TextBlock _pageTitle;
        private TextBlock _pageSubtitle;
        private StackPanel _pageHost;
        private ScrollViewer _pageScroll;

        // Cached modern control styles
        private Style _toggleStyle;
        private Style _sliderStyle;
        private Style _scrollBarStyle;

        public SettingsWindow(FenceManager manager)
        {
            _manager = manager;
            Title = Loc.T("DeskBox 设置中心", "DeskBox Settings");
            Width = 840;
            Height = 610;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            InitStyles();
            BuildShell();
            SwitchPage("General");
        }

        public void RebuildForLanguage()
        {
            string currentPage = _activePage;
            Title = Loc.T("DeskBox 设置中心", "DeskBox Settings");
            _navButtons.Clear();
            BuildShell();
            SwitchPage(currentPage);
        }

        private void InitStyles()
        {
            // Modern iOS / Win11 Pill Toggle Switch Style (CheckBox template)
            string toggleXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>" +
                "  <Setter Property='Cursor' Value='Hand'/>" +
                "  <Setter Property='VerticalAlignment' Value='Center'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='CheckBox'>" +
                "        <Border x:Name='Track' Width='42' Height='24' CornerRadius='12' Background='#CBD5E1' SnapsToDevicePixels='True'>" +
                "          <Grid>" +
                "            <Border x:Name='Knob' Width='18' Height='18' CornerRadius='9' Background='#FFFFFF' " +
                "                    HorizontalAlignment='Left' VerticalAlignment='Center' Margin='3,0,0,0'>" +
                "              <Border.Effect>" +
                "                <DropShadowEffect Color='#000000' BlurRadius='4' ShadowDepth='1' Opacity='0.18'/>" +
                "              </Border.Effect>" +
                "            </Border>" +
                "          </Grid>" +
                "        </Border>" +
                "        <ControlTemplate.Triggers>" +
                "          <Trigger Property='IsChecked' Value='True'>" +
                "            <Setter TargetName='Track' Property='Background' Value='#2563EB'/>" +
                "            <Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/>" +
                "            <Setter TargetName='Knob' Property='Margin' Value='0,0,3,0'/>" +
                "          </Trigger>" +
                "          <Trigger Property='IsMouseOver' Value='True'>" +
                "            <Setter TargetName='Track' Property='Opacity' Value='0.92'/>" +
                "          </Trigger>" +
                "        </ControlTemplate.Triggers>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            _toggleStyle = (Style)XamlReader.Parse(toggleXaml);

            // Modern Fluent Blue Slider Style
            string sliderXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "  <Setter Property='Height' Value='24'/>" +
                "  <Setter Property='Cursor' Value='Hand'/>" +
                "  <Setter Property='VerticalAlignment' Value='Center'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='Slider'>" +
                "        <Grid VerticalAlignment='Center'>" +
                "          <Border Height='4' CornerRadius='2' Background='#E2E8F0' VerticalAlignment='Center'/>" +
                "          <Track x:Name='PART_Track'>" +
                "            <Track.DecreaseRepeatButton>" +
                "              <RepeatButton Command='Slider.DecreaseLarge'>" +
                "                <RepeatButton.Template>" +
                "                  <ControlTemplate TargetType='RepeatButton'>" +
                "                    <Border Height='4' CornerRadius='2' Background='#2563EB'/>" +
                "                  </ControlTemplate>" +
                "                </RepeatButton.Template>" +
                "              </RepeatButton>" +
                "            </Track.DecreaseRepeatButton>" +
                "            <Track.IncreaseRepeatButton>" +
                "              <RepeatButton Command='Slider.IncreaseLarge'>" +
                "                <RepeatButton.Template>" +
                "                  <ControlTemplate TargetType='RepeatButton'>" +
                "                    <Border Height='4' Background='Transparent'/>" +
                "                  </ControlTemplate>" +
                "                </RepeatButton.Template>" +
                "              </RepeatButton>" +
                "            </Track.IncreaseRepeatButton>" +
                "            <Track.Thumb>" +
                "              <Thumb Width='16' Height='16'>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Border Width='16' Height='16' CornerRadius='8' Background='#FFFFFF' BorderBrush='#2563EB' BorderThickness='2'/>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            _sliderStyle = (Style)XamlReader.Parse(sliderXaml);

            // Slim Soft Light ScrollBar
            string sbXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>" +
                "  <Setter Property='Width' Value='6'/>" +
                "  <Setter Property='MinWidth' Value='6'/>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollBar'>" +
                "        <Grid Background='Transparent'>" +
                "          <Track Name='PART_Track' IsDirectionReversed='True'>" +
                "            <Track.Thumb>" +
                "              <Thumb>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Border CornerRadius='3' Background='#CBD5E1'/>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            _scrollBarStyle = (Style)XamlReader.Parse(sbXaml);
        }

        private void BuildShell()
        {
            Grid outer = new Grid();
            outer.Margin = new Thickness(14);

            // Sibling drop-shadow layer (keeps all child text 100% razor-sharp DirectWrite!)
            Border shadowPlate = new Border();
            shadowPlate.CornerRadius = new CornerRadius(16);
            shadowPlate.Background = Brushes.White;
            shadowPlate.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 26,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.22
            };
            outer.Children.Add(shadowPlate);

            // Main crisp rounded shell
            Border mainShell = new Border();
            mainShell.CornerRadius = new CornerRadius(16);
            mainShell.Background = BrushHex("#F7F9FC");
            mainShell.BorderBrush = BrushHex("#D8E2F0");
            mainShell.BorderThickness = new Thickness(1);
            mainShell.ClipToBounds = true;

            Grid split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(204) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ================= LEFT SIDEBAR =================
            Border sidebar = new Border();
            sidebar.Background = BrushHex("#EFF4FC");
            sidebar.BorderBrush = BrushHex("#E3ECF7");
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            sidebar.CornerRadius = new CornerRadius(15, 0, 0, 15);
            sidebar.MouseLeftButtonDown += OnDragAreaMouseDown;

            DockPanel sideDock = new DockPanel();
            sideDock.Margin = new Thickness(14, 20, 14, 16);

            // Brand header
            StackPanel brandRow = new StackPanel();
            brandRow.Orientation = Orientation.Horizontal;
            brandRow.Margin = new Thickness(6, 0, 0, 22);
            DockPanel.SetDock(brandRow, Dock.Top);

            Border appLogo = BuildMiniAppLogo();
            brandRow.Children.Add(appLogo);

            StackPanel brandTxt = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brandTxt.Children.Add(new TextBlock
            {
                Text = "DeskBox",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = BrushHex("#0F172A")
            });
            brandTxt.Children.Add(new TextBlock
            {
                Text = Loc.T("桌面毛玻璃收纳", "Glass Desktop Boxes"),
                FontSize = 11.5,
                Foreground = BrushHex("#64748B"),
                Margin = new Thickness(0, 1, 0, 0)
            });
            brandRow.Children.Add(brandTxt);
            sideDock.Children.Add(brandRow);

            // Footer version badge
            TextBlock verTxt = new TextBlock();
            verTxt.Text = Loc.T("版本 1.1 · 纯本地零联网", "v1.1 · 100% Local & Offline");
            verTxt.FontSize = 11;
            verTxt.Foreground = BrushHex("#94A3B8");
            verTxt.Margin = new Thickness(8, 12, 0, 0);
            DockPanel.SetDock(verTxt, Dock.Bottom);
            sideDock.Children.Add(verTxt);

            // Nav items
            StackPanel navList = new StackPanel();
            AddNavItem(navList, "General", Loc.T("通用与启动", "General & Startup"), "M12,15 A3,3 0 1,0 12,9 A3,3 0 1,0 12,15 M19.4,15 A1.65,1.65 0 0,0 19.73,16.82 L19.79,16.88 A2,2 0 1,1 16.96,19.71 L16.9,19.65 A1.65,1.65 0 0,0 15.08,19.32 A1.65,1.65 0 0,0 14.08,20.83 L14.08,21 A2,2 0 1,1 10.08,21 L10.08,20.91 A1.65,1.65 0 0,0 9,19.4 A1.65,1.65 0 0,0 7.18,19.73 L7.12,19.79 A2,2 0 1,1 4.29,16.96 L4.35,16.9 A1.65,1.65 0 0,0 4.68,15.08 A1.65,1.65 0 0,0 3.17,14.08 L3,14.08 A2,2 0 1,1 3,10.08 L3.09,10.08 A1.65,1.65 0 0,0 4.6,9 A1.65,1.65 0 0,0 4.27,7.18 L4.21,7.12 A2,2 0 1,1 7.04,4.29 L7.1,4.35 A1.65,1.65 0 0,0 8.92,4.68 H9 A1.65,1.65 0 0,0 10,3.17 V3 A2,2 0 1,1 14,3 V3.09 A1.65,1.65 0 0,0 15,4.6 A1.65,1.65 0 0,0 16.82,4.27 L16.88,4.21 A2,2 0 1,1 19.71,7.04 L19.65,7.1 A1.65,1.65 0 0,0 19.32,8.92 V9 A1.65,1.65 0 0,0 20.83,10 H21 A2,2 0 1,1 21,14 H20.91 A1.65,1.65 0 0,0 19.4,15 Z");
            AddNavItem(navList, "Organize", Loc.T("桌面收纳", "Desktop Layout"), "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z");
            AddNavItem(navList, "Appearance", Loc.T("外观与材质", "Glass & Theme"), "M12,3 A9,9 0 1,0 21,12 C21,10.3 19.6,9 18,9 H16 A2,2 0 0,1 14,7 C14,4.8 13.5,3 12,3 Z");
            AddNavItem(navList, "Icons", Loc.T("图标美化", "Icon Styling"), "M12,2 L15,8.5 L22,9.3 L17,14.1 L18.3,21 L12,17.6 L5.7,21 L7,14.1 L2,9.3 L9,8.5 Z");
            AddNavItem(navList, "Fences", Loc.T("格子管理", "Manage Boxes"), "M4,6 H20 M4,12 H20 M4,18 H20");
            AddNavItem(navList, "About", Loc.T("关于与快捷键", "About & Hotkeys"), "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z M12,10 V16 M12,7 V7.5");
            sideDock.Children.Add(navList);

            sidebar.Child = sideDock;
            Grid.SetColumn(sidebar, 0);
            split.Children.Add(sidebar);

            // ================= RIGHT CONTENT AREA =================
            Grid rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) }); // Top window controls bar
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Scrollable page
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) }); // Bottom action bar
            Grid.SetColumn(rightCol, 1);

            // Top bar (draggable + Min / Close)
            Grid topBar = new Grid();
            topBar.Background = Brushes.Transparent;
            topBar.MouseLeftButtonDown += OnDragAreaMouseDown;

            StackPanel winBtns = new StackPanel();
            winBtns.Orientation = Orientation.Horizontal;
            winBtns.HorizontalAlignment = HorizontalAlignment.Right;
            winBtns.VerticalAlignment = VerticalAlignment.Center;
            winBtns.Margin = new Thickness(0, 6, 10, 0);

            Button minBtn = CreateWindowChromeButton("─", false);
            minBtn.Click += delegate { WindowState = WindowState.Minimized; };
            winBtns.Children.Add(minBtn);

            Button closeXBtn = CreateWindowChromeButton("✕", true);
            closeXBtn.Click += delegate { Close(); };
            winBtns.Children.Add(closeXBtn);

            topBar.Children.Add(winBtns);
            Grid.SetRow(topBar, 0);
            rightCol.Children.Add(topBar);

            // Scrollable main content
            _pageScroll = new ScrollViewer();
            _pageScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _pageScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _pageScroll.Padding = new Thickness(28, 0, 26, 18);
            _pageScroll.Focusable = false;
            _pageScroll.Resources.Add(typeof(ScrollBar), _scrollBarStyle);

            StackPanel contentWrap = new StackPanel();

            _pageTitle = new TextBlock
            {
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = BrushHex("#0F172A"),
                Margin = new Thickness(0, 0, 0, 4)
            };
            contentWrap.Children.Add(_pageTitle);

            _pageSubtitle = new TextBlock
            {
                FontSize = 12.5,
                Foreground = BrushHex("#64748B"),
                Margin = new Thickness(0, 0, 0, 18)
            };
            contentWrap.Children.Add(_pageSubtitle);

            _pageHost = new StackPanel();
            contentWrap.Children.Add(_pageHost);

            _pageScroll.Content = contentWrap;
            Grid.SetRow(_pageScroll, 1);
            rightCol.Children.Add(_pageScroll);

            // Bottom action bar
            Border bottomBar = new Border();
            bottomBar.Background = BrushHex("#FFFFFF");
            bottomBar.BorderBrush = BrushHex("#E6EDF6");
            bottomBar.BorderThickness = new Thickness(0, 1, 0, 0);
            bottomBar.CornerRadius = new CornerRadius(0, 0, 15, 0);
            bottomBar.Padding = new Thickness(24, 0, 22, 0);

            Grid botGrid = new Grid();
            TextBlock hint = new TextBlock
            {
                Text = Loc.T("所有外观与布局修改均实时生效并自动保存", "All appearance & layout changes apply live and auto-save"),
                FontSize = 12,
                Foreground = BrushHex("#94A3B8"),
                VerticalAlignment = VerticalAlignment.Center
            };
            botGrid.Children.Add(hint);

            StackPanel botBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            Button toggleDeskBtn = CreateCleanButton(Loc.T("切换系统原图标", "Toggle Desktop Icons"), false);
            toggleDeskBtn.Margin = new Thickness(0, 0, 10, 0);
            toggleDeskBtn.Click += delegate { _manager.ToggleSystemDesktopIcons(); };
            botBtns.Children.Add(toggleDeskBtn);

            Button doneBtn = CreateCleanButton(Loc.T("完成", "Done"), true);
            doneBtn.MinWidth = 86;
            doneBtn.Click += delegate { Close(); };
            botBtns.Children.Add(doneBtn);

            botGrid.Children.Add(botBtns);
            bottomBar.Child = botGrid;
            Grid.SetRow(bottomBar, 2);
            rightCol.Children.Add(bottomBar);

            split.Children.Add(rightCol);
            mainShell.Child = split;
            outer.Children.Add(mainShell);

            Content = outer;
        }

        private Border BuildMiniAppLogo()
        {
            Border b = new Border();
            b.Width = 38;
            b.Height = 38;
            b.CornerRadius = new CornerRadius(10);
            b.Background = Brushes.White;
            b.BorderBrush = BrushHex("#DCE6F4");
            b.BorderThickness = new Thickness(1);
            b.Padding = new Thickness(5);

            Viewbox vb = new Viewbox { Stretch = Stretch.Uniform };
            Canvas c = new Canvas { Width = 100, Height = 100 };

            AddBentoLogoTile(c, 8, 10, 54, 38, 12, "#2563EB", "#38BDF8");
            AddBentoLogoTile(c, 68, 10, 26, 54, 12, "#38BDF8", "#2DD4BF");
            AddBentoLogoTile(c, 8, 56, 24, 34, 11, "#4F46E5", "#A855F7");
            AddBentoLogoTile(c, 38, 56, 24, 34, 11, "#06B6D4", "#818CF8");
            AddBentoLogoTile(c, 68, 70, 26, 20, 10, "#8B5CF6", "#EC4899");

            vb.Child = c;
            b.Child = vb;
            return b;
        }

        private static void AddBentoLogoTile(Canvas c, double x, double y, double w, double h, double r, string hex1, string hex2)
        {
            Border tile = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(r),
                Background = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString(hex1),
                    (Color)ColorConverter.ConvertFromString(hex2),
                    45)
            };
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, y);
            c.Children.Add(tile);
        }

        private void AddNavItem(StackPanel parent, string key, string label, string iconPathData)
        {
            Button btn = new Button();
            btn.Tag = key;
            btn.Cursor = Cursors.Hand;
            btn.Height = 38;
            btn.Margin = new Thickness(0, 2, 0, 2);
            btn.BorderThickness = new Thickness(0);
            btn.Background = Brushes.Transparent;
            btn.HorizontalContentAlignment = HorizontalAlignment.Left;

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Viewbox vb = new Viewbox { Width = 15, Height = 15, Margin = new Thickness(0, 0, 10, 0) };
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse(iconPathData);
            p.Stroke = BrushHex("#475569");
            p.StrokeThickness = 1.8;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Width = 24;
            p.Height = 24;
            vb.Child = p;
            row.Children.Add(vb);

            TextBlock txt = new TextBlock
            {
                Text = label,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = BrushHex("#334155")
            };
            row.Children.Add(txt);

            btn.Content = row;
            btn.Template = BuildNavButtonTemplate();
            btn.Click += delegate { SwitchPage(key); };

            _navButtons[key] = btn;
            parent.Children.Add(btn);
        }

        private static ControlTemplate BuildNavButtonTemplate()
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "  <Border x:Name='Bg' CornerRadius='9' Padding='12,0,12,0' Background='{TemplateBinding Background}'>" +
                "    <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Left'/>" +
                "  </Border>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='Bg' Property='Opacity' Value='0.88'/>" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private void UpdateNavVisuals()
        {
            foreach (KeyValuePair<string, Button> kv in _navButtons)
            {
                bool active = kv.Key == _activePage;
                Button btn = kv.Value;
                btn.Background = active ? BrushHex("#2563EB") : Brushes.Transparent;

                StackPanel row = btn.Content as StackPanel;
                if (row != null && row.Children.Count >= 2)
                {
                    Viewbox vb = row.Children[0] as Viewbox;
                    if (vb != null && vb.Child is System.Windows.Shapes.Path)
                    {
                        ((System.Windows.Shapes.Path)vb.Child).Stroke = active ? Brushes.White : BrushHex("#475569");
                    }
                    TextBlock txt = row.Children[1] as TextBlock;
                    if (txt != null)
                    {
                        txt.Foreground = active ? Brushes.White : BrushHex("#334155");
                        txt.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                }
            }
        }

        private void SwitchPage(string pageKey)
        {
            _activePage = pageKey;
            UpdateNavVisuals();
            _pageHost.Children.Clear();
            _pageScroll.ScrollToTop();

            if (pageKey == "General") BuildGeneralPage();
            else if (pageKey == "Organize") BuildOrganizePage();
            else if (pageKey == "Appearance") BuildAppearancePage();
            else if (pageKey == "Icons") BuildIconsPage();
            else if (pageKey == "Fences") BuildFencesPage();
            else if (pageKey == "About") BuildAboutPage();
        }

        // ================= PAGE 1: 通用与启动 =================
        private void BuildGeneralPage()
        {
            _pageTitle.Text = Loc.T("通用与启动", "General & Startup");
            _pageSubtitle.Text = Loc.T("让桌面保持整洁，让常用软件触手可及。", "Keep your desktop tidy and your favorite apps within reach.");

            List<UIElement> startupRows = new List<UIElement>();
            startupRows.Add(CreateSegmentedRow(
                Loc.T("界面语言", "Interface Language"),
                Loc.T("默认跟随系统语言；非中文/英文系统自动使用英文，切换后即时生效。",
                      "Follows Windows language by default (non-Chinese systems default to English). Applies immediately."),
                new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("Auto", Loc.T("跟随系统", "System")),
                    new KeyValuePair<string, string>("zh", "简体中文"),
                    new KeyValuePair<string, string>("en", "English")
                },
                _manager.Config.Language ?? "Auto",
                delegate(string tag)
                {
                    _manager.ApplyLanguage(tag);
                }));

            startupRows.Add(CreateToggleRow(
                Loc.T("登录后自动启动", "Launch at Windows Startup"),
                Loc.T("随 Windows 开机静默运行，自动恢复上次保存的所有桌面格子布局。",
                      "Start quietly with Windows and automatically restore all your boxes and sticky notes."),
                _manager.IsStartupEnabled(),
                delegate(bool v) { _manager.SetStartupEnabled(v); }));

            startupRows.Add(CreateActionRow(
                Loc.T("显示 / 隐藏系统原桌面图标", "Show / Hide Native Desktop Icons"),
                Loc.T("隐藏 Windows 原生桌面图标，只留干净壁纸与毛玻璃格子（退出软件时自动恢复）。",
                      "Hide Windows desktop icons for a clean glass layout (automatically restored when you exit DeskBox)."),
                Loc.T("一键切换", "Toggle"),
                delegate { _manager.ToggleSystemDesktopIcons(); }));

            startupRows.Add(CreateToggleRow(
                Loc.T("锁定全部格子位置与大小", "Lock All Boxes Position & Size"),
                Loc.T("开启后禁止拖动和缩放图标格子（不影响桌面便签独立锁定）。",
                      "Prevent moving or resizing icon boxes (sticky notes keep their own independent lock)."),
                _manager.Config.LockLayout,
                delegate(bool v)
                {
                    _manager.SetGlobalLock(v);
                }));

            _pageHost.Children.Add(CreateCard(Loc.T("语言与启动", "Language & Startup"), startupRows));

            List<UIElement> dataRows = new List<UIElement>();
            dataRows.Add(CreateActionRow(
                Loc.T("本地配置与布局文件", "Local Config & Layout File"),
                ConfigStore.ConfigFilePath,
                Loc.T("打开目录", "Open Folder"),
                delegate
                {
                    try
                    {
                        if (!Directory.Exists(ConfigStore.ConfigDirectory))
                            Directory.CreateDirectory(ConfigStore.ConfigDirectory);
                        Process.Start("explorer.exe", string.Format("\"{0}\"", ConfigStore.ConfigDirectory));
                    }
                    catch { }
                }));

            _pageHost.Children.Add(CreateCard(Loc.T("数据与隐私", "Data & Privacy"), dataRows));
        }

        // ================= PAGE 2: 桌面收纳 =================
        private void BuildOrganizePage()
        {
            _pageTitle.Text = Loc.T("桌面收纳", "Desktop Layout");
            _pageSubtitle.Text = Loc.T("自定义图标启动手势、折叠动画与自动整理方式。", "Customize launch gestures, roll-up behavior, and quick organization.");

            List<UIElement> interactRows = new List<UIElement>();
            interactRows.Add(CreateToggleRow(
                Loc.T("单击直接打开图标", "Single-Click to Open Icons"),
                Loc.T("轻点一下即刻启动程序；关闭后恢复传统双击打开。",
                      "Launch apps or files with a single click; turn off for classic double-click."),
                _manager.Config.SingleClickToOpen,
                delegate(bool v)
                {
                    _manager.Config.SingleClickToOpen = v;
                    _manager.SaveConfigDebounced();
                }));

            interactRows.Add(CreateSoundDropdownRow(
                Loc.T("启动图标微音效", "Icon Launch Micro-Sound"),
                Loc.T("在收纳格中点击打开软件时播放一声极短的清脆触感音效（下拉选中自动试听）。",
                      "Play a subtle tactile micro-sound when launching an icon (auto-previews on selection)."),
                new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("MechanicalSwitch", Loc.T("机械茶轴 · 轻咔", "Mechanical Switch")),
                    new KeyValuePair<string, string>("ThockKey", Loc.T("麻将音键帽 · 闷脆", "Creamy Thock Key")),
                    new KeyValuePair<string, string>("SwitchSnap", Loc.T("Switch 咔哒 · 双响", "Switch Snap")),
                    new KeyValuePair<string, string>("WoodTok", Loc.T("红木轻叩 · 温润", "Woodblock Tap")),
                    new KeyValuePair<string, string>("CameraShutter", Loc.T("微距快门 · 利落", "Camera Micro-Click")),
                    new KeyValuePair<string, string>("MacPop", Loc.T("苹果轻波 · 弹感", "Tactile Pop")),
                    new KeyValuePair<string, string>("Crystal", Loc.T("晶透玻璃 · 轻碰", "Crystal Glass")),
                    new KeyValuePair<string, string>("WaterDrop", Loc.T("清泉水滴 · 脆响", "Water Droplet")),
                    new KeyValuePair<string, string>("CrispFlick", Loc.T("清脆拨片 · 极短", "Crisp Flick")),
                    new KeyValuePair<string, string>("ZenChime", Loc.T("极简风铃 · 轻叮", "Soft Chime")),
                    new KeyValuePair<string, string>("Off", Loc.T("关闭音效", "Off"))
                },
                _manager.Config.LaunchSound ?? "WaterDrop",
                delegate(string tag)
                {
                    _manager.Config.LaunchSound = tag;
                    SoundService.PlayLaunchSound(tag);
                    _manager.SaveConfigDebounced();
                },
                delegate(string tag)
                {
                    SoundService.PlayLaunchSound(tag);
                }));

            interactRows.Add(CreateToggleRow(
                Loc.T("折叠后悬停自动预览展开", "Hover to Unroll Collapsed Boxes"),
                Loc.T("双击标题栏卷起格子后，鼠标悬停片刻即可展开拿文件，移开自动卷回。",
                      "When a box is rolled up, hover over its header to peek inside automatically."),
                _manager.Config.HoverToUnroll,
                delegate(bool v)
                {
                    _manager.Config.HoverToUnroll = v;
                    _manager.SaveConfigDebounced();
                }));

            interactRows.Add(CreateToggleRow(
                Loc.T("拖动与缩放自动对齐 8px 网格", "Snap to 8px Grid on Drag & Resize"),
                Loc.T("松手时自动轻柔吸附到 8px 隐形网格，多盒子排列整齐不歪斜。",
                      "Gently align boxes to an invisible 8px grid for crisp symmetry."),
                _manager.Config.SnapToGrid,
                delegate(bool v)
                {
                    _manager.Config.SnapToGrid = v;
                    _manager.SaveConfigDebounced();
                }));

            _pageHost.Children.Add(CreateCard(Loc.T("交互习惯", "Interactions"), interactRows));

            List<UIElement> quickRows = new List<UIElement>();
            quickRows.Add(CreateActionRow(
                Loc.T("一键整齐排列全部格子", "Auto-Arrange All Boxes"),
                Loc.T("自动将所有格子统一宽度并按标准 16px 间距上下/左右整齐对齐。",
                      "Align all boxes into neat columns with uniform width and 16px gaps."),
                Loc.T("一键对齐", "Arrange"),
                delegate { _manager.AutoArrangeAllFences(); }));

            quickRows.Add(CreateActionRow(
                Loc.T("一键扫描并分类桌面图标", "Auto-Organize Desktop Icons"),
                Loc.T("自动把当前桌面文件按「常用软件 / 文档 / 文件夹 / 影音」归入格子，不移动原文件。",
                      "Scan desktop files into Apps, Documents, Folders & Media boxes without moving original files."),
                Loc.T("开始分类", "Organize"),
                delegate { _manager.RunAutoImportDesktop(true); }));

            quickRows.Add(CreateActionRow(
                Loc.T("新建桌面便签", "New Desktop Sticky Note"),
                Loc.T("创建一个同款毛玻璃风格桌面便签，自动保存文字并支持与格子磁吸对齐。",
                      "Create a matching frosted-glass sticky note with auto-save and magnetic snapping."),
                Loc.T("新建便签", "New Note"),
                delegate { _manager.CreateNewNoteFence(); }));

            quickRows.Add(CreateToggleRow(
                Loc.T("显示桌面性能监控卡片", "Show Performance Monitor Card"),
                Loc.T("实时显示 CPU、显卡温度/显存/风扇、内存、物理网卡网速与磁盘空间；关闭后自动暂停采集零占用。",
                      "Show live CPU, GPU temp/VRAM/fan, RAM, network speed & storage; pauses with 0% CPU when closed."),
                _manager.IsPerformanceMonitorVisible(),
                delegate(bool v) { _manager.SetPerformanceMonitorVisible(v); }));

            quickRows.Add(CreateActionRow(
                Loc.T("新建空白分组格子", "New Empty Group Box"),
                Loc.T("创建一个新的毛玻璃收纳盒，支持从桌面直接拖入快捷方式与「此电脑/回收站」。",
                      "Create a fresh glass box. Drag shortcuts, folders, This PC, or Recycle Bin right into it."),
                Loc.T("新建分组", "New Box"),
                delegate { _manager.CreateNewVirtualFence(); }));

            quickRows.Add(CreateActionRow(
                Loc.T("新建本地文件夹映射（Folder Portal）", "New Folder Portal"),
                Loc.T("把任意磁盘目录实时映射到桌面格子，目录内增删文件自动同步。",
                      "Mirror any local folder directly onto your desktop with live file sync."),
                Loc.T("选择文件夹", "Choose Folder"),
                delegate { _manager.CreateNewPortalFence(); }));

            _pageHost.Children.Add(CreateCard(Loc.T("快速整理与新建", "Quick Organize & Create"), quickRows));
        }

        // ================= PAGE 3: 外观与材质 =================
        private void BuildAppearancePage()
        {
            _pageTitle.Text = Loc.T("外观与材质", "Glass & Theme");
            _pageSubtitle.Text = Loc.T("微调毛玻璃通透感、圆角弧度与主题配色，所有更改实时可见。", "Fine-tune liquid glass translucency, corner radius, and theme colors in real time.");

            List<UIElement> themeRows = new List<UIElement>();
            themeRows.Add(CreateThemeSelectorRow());
            _pageHost.Children.Add(CreateCard(Loc.T("玻璃主题风格", "Glass Theme"), themeRows));

            List<UIElement> glassRows = new List<UIElement>();
            glassRows.Add(CreateToggleRow(
                Loc.T("启用壁纸毛玻璃模糊", "Enable Frosted Wallpaper Blur"),
                Loc.T("实时融合当前桌面壁纸高斯模糊背景，呈现柔和通透的液态玻璃质感。",
                      "Blend a softly blurred backdrop of your wallpaper for smooth liquid-glass depth."),
                _manager.Config.EnableAcrylicBlur,
                delegate(bool v)
                {
                    _manager.Config.EnableAcrylicBlur = v;
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                }));

            glassRows.Add(CreateSliderRow(
                Loc.T("玻璃着色浓度", "Glass Tint Opacity"),
                Loc.T("数值越低越通透清亮，数值越高越有磨砂遮罩质感。",
                      "Lower values look clearer and airier; higher values give a stronger frosted tint."),
                0.10, 0.90, 0.02,
                _manager.Config.Opacity,
                delegate(double v) { return string.Format("{0}%", (int)Math.Round(v * 100)); },
                delegate(double v)
                {
                    _manager.Config.Opacity = Math.Round(v, 2);
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                }));

            glassRows.Add(CreateSliderRow(
                Loc.T("卡片圆角弧度", "Card Corner Radius"),
                Loc.T("调整毛玻璃盒子四个角的圆润程度（推荐 16px ~ 20px）。",
                      "Adjust how rounded the glass card corners are (16px – 20px recommended)."),
                0, 24, 2,
                _manager.Config.CornerRadius,
                delegate(double v) { return string.Format("{0}px", (int)Math.Round(v)); },
                delegate(double v)
                {
                    _manager.Config.CornerRadius = (int)Math.Round(v);
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                }));

            _pageHost.Children.Add(CreateCard(Loc.T("材质与细节", "Material & Details"), glassRows));
        }

        // ================= PAGE 4: 图标美化 =================
        private void BuildIconsPage()
        {
            _pageTitle.Text = Loc.T("图标美化", "Icon Styling");
            _pageSubtitle.Text = Loc.T("高清去箭头图标、均衡呼吸间距与 Win11 现代文件夹外观。", "Crisp arrow-free HD icons, balanced spacing, and modern Fluent folders.");

            List<UIElement> rows = new List<UIElement>();

            rows.Add(CreateSegmentedRow(
                Loc.T("图标视觉模式", "Icon Style"),
                Loc.T("超清原生态还原锐利质感；圆角底座可让奇形怪状的老图标整齐划一。",
                      "HD Original strips shortcut arrows for a clean look; Glass Squircle unifies older icons."),
                new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("HDOriginal", Loc.T("超清原生态", "HD Original")),
                    new KeyValuePair<string, string>("GlassSquircle", Loc.T("圆角玻璃底座", "Glass Tile")),
                    new KeyValuePair<string, string>("Classic", Loc.T("系统原生", "Classic"))
                },
                _manager.Config.IconStyle ?? "HDOriginal",
                delegate(string tag)
                {
                    _manager.Config.IconStyle = tag;
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                }));

            rows.Add(CreateSegmentedRow(
                Loc.T("图标尺寸", "Icon Size"),
                Loc.T("按屏幕物理像素 1:1 精准渲染，无二次缩放模糊。",
                      "Rendered 1:1 at your monitor's native physical DPI with zero blur."),
                new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("36", "36px"),
                    new KeyValuePair<string, string>("44", Loc.T("44px 精致", "44px")),
                    new KeyValuePair<string, string>("48", Loc.T("48px 标准", "48px Std")),
                    new KeyValuePair<string, string>("56", "56px")
                },
                _manager.Config.IconSize.ToString(),
                delegate(string tag)
                {
                    int sz;
                    if (int.TryParse(tag, out sz))
                    {
                        _manager.Config.IconSize = sz;
                        _manager.ApplyAppearanceToAll();
                        _manager.SaveConfigDebounced();
                    }
                }));

            rows.Add(CreateSegmentedRow(
                Loc.T("图标排布间距", "Icon Spacing"),
                Loc.T("自动按格子宽度均衡平分列距，调整整体呼吸留白。",
                      "Evenly distributes columns across each box for balanced margins."),
                new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("Compact", Loc.T("紧凑", "Compact")),
                    new KeyValuePair<string, string>("Comfortable", Loc.T("舒适留白", "Comfortable")),
                    new KeyValuePair<string, string>("Spacious", Loc.T("超宽松", "Spacious"))
                },
                _manager.Config.IconSpacing ?? "Comfortable",
                delegate(string tag)
                {
                    _manager.Config.IconSpacing = tag;
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                }));

            rows.Add(CreateToggleRow(
                Loc.T("Win11 现代流畅文件夹图标", "Win11 Modern Fluent Folders"),
                Loc.T("将旧版生硬文件夹自动替换为现代暖金圆角文件夹（下载/音乐/图片带专属徽章）。",
                      "Replace legacy Win10 folders with modern golden Fluent folders and smart badges."),
                _manager.Config.UseModernFolderIcons,
                delegate(bool v)
                {
                    _manager.Config.UseModernFolderIcons = v;
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                }));

            _pageHost.Children.Add(CreateCard(Loc.T("图标与排版", "Icons & Grid"), rows));
        }

        // ================= PAGE 5: 格子管理 =================
        private void BuildFencesPage()
        {
            _pageTitle.Text = Loc.T("格子管理", "Manage Boxes");
            _pageSubtitle.Text = Loc.T("集中查看和管理当前桌面上的所有收纳格子与便签。", "View and manage all desktop boxes and sticky notes in one place.");

            List<UIElement> rows = new List<UIElement>();
            if (_manager.Config.Fences.Count == 0)
            {
                rows.Add(CreateActionRow(
                    Loc.T("当前桌面还没有任何格子", "No boxes on your desktop yet"),
                    Loc.T("点击右侧按钮创建一个新分组，或一键导入桌面快捷方式。", "Click to create a new box or auto-organize your desktop."),
                    Loc.T("新建分组", "New Box"),
                    delegate
                    {
                        _manager.CreateNewVirtualFence();
                        SwitchPage("Fences");
                    }));
            }
            else
            {
                foreach (FenceModel fence in _manager.Config.Fences.ToArray())
                {
                    FenceModel captured = fence;
                    string stateTxt = captured.IsCollapsed ? Loc.T("已折叠", "Rolled up") : Loc.T("已展开", "Expanded");
                    string desc = captured.IsNote
                        ? Loc.F("桌面便签 · {0} 字 · {1}", "Sticky Note · {0} chars · {1}", (captured.NoteContent ?? "").Length, stateTxt)
                        : (captured.IsMonitor
                            ? Loc.F("性能监控卡片 · CPU / GPU / 内存 / 网速 · {0}", "Performance Monitor · CPU / GPU / RAM / Net · {0}", stateTxt)
                            : (captured.IsFolderPortal
                                ? Loc.T("文件夹映射：", "Folder Portal: ") + captured.PortalPath
                                : Loc.F("自定义分组 · 共 {0} 个项目 · {1}", "Group Box · {0} items · {1}", captured.Items.Count, stateTxt)));

                    Grid row = new Grid { Margin = new Thickness(0, 11, 0, 11) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    left.Children.Add(new TextBlock
                    {
                        Text = captured.Title,
                        FontSize = 13.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = BrushHex("#1E293B")
                    });
                    left.Children.Add(new TextBlock
                    {
                        Text = desc,
                        FontSize = 11.5,
                        Foreground = BrushHex("#94A3B8"),
                        Margin = new Thickness(0, 3, 12, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    Grid.SetColumn(left, 0);
                    row.Children.Add(left);

                    Button delBtn = CreateCleanButton(Loc.T("删除", "Delete"), false);
                    delBtn.Foreground = BrushHex("#DC2626");
                    delBtn.BorderBrush = BrushHex("#FECACA");
                    delBtn.Click += delegate
                    {
                        MessageBoxResult r = MessageBox.Show(
                            captured.IsNote
                                ? Loc.F("确定删除便签「{0}」及其文字内容吗？", "Delete sticky note \"{0}\" and its content?", captured.Title)
                                : (captured.IsMonitor
                                    ? Loc.F("确定移除性能监控面板「{0}」吗？", "Remove performance monitor \"{0}\"?", captured.Title)
                                    : Loc.F("确定删除分组「{0}」吗？（不会删除电脑原文件）", "Delete box \"{0}\"? (Original files on your PC will not be deleted.)", captured.Title)),
                            captured.IsNote
                                ? Loc.T("删除便签", "Delete Sticky Note")
                                : (captured.IsMonitor ? Loc.T("删除监控面板", "Delete Monitor") : Loc.T("删除分组", "Delete Box")),
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);
                        if (r == MessageBoxResult.Yes)
                        {
                            _manager.DeleteFence(captured.Id);
                            SwitchPage("Fences");
                        }
                    };
                    Grid.SetColumn(delBtn, 1);
                    row.Children.Add(delBtn);
                    rows.Add(row);
                }
            }

            _pageHost.Children.Add(CreateCard(Loc.F("已创建的项目（{0}）", "Active Boxes & Notes ({0})", _manager.Config.Fences.Count), rows));
        }

        // ================= PAGE 6: 关于与快捷键 =================
        private void BuildAboutPage()
        {
            _pageTitle.Text = Loc.T("关于与快捷键", "About & Hotkeys");
            _pageSubtitle.Text = Loc.T("轻量、纯粹、可控的 Windows 10 / 11 原生桌面毛玻璃收纳工具。", "Lightweight, pure, native liquid-glass desktop organizer for Windows 10 & 11.");

            List<UIElement> keyRows = new List<UIElement>();
            keyRows.Add(CreateKeyBadgeRow(
                Loc.T("隐藏 / 显示全部桌面格子", "Hide / Show All Boxes"),
                Loc.T("随时清空桌面欣赏壁纸，再按一次立即恢复。", "Instantly clear your desktop to admire your wallpaper, press again to restore."),
                "Ctrl + Alt + H"));
            keyRows.Add(CreateKeyBadgeRow(
                Loc.T("全屏窗口下临时置顶透视", "Quick Peek Above Windows"),
                Loc.T("不用最小化当前软件，直接浮出所有格子拿文件。", "Bring boxes temporarily above open apps without minimizing anything."),
                "Ctrl + Alt + P"));
            keyRows.Add(CreateKeyBadgeRow(
                Loc.T("卷起折叠 / 展开单个格子", "Roll Up / Expand a Box"),
                Loc.T("配合悬停预览使用，让桌面极致清爽。", "Double-click blank header area to neatly collapse or expand a box."),
                Loc.T("双击标题栏右侧", "Double-Click Header")));
            keyRows.Add(CreateKeyBadgeRow(
                Loc.T("快速切换显示 / 隐藏系统原桌面图标", "Quick Toggle Native Desktop Icons"),
                Loc.T("仅在所有图标格子解锁时生效；格子上锁后双击桌面自动防误触。", "Works only when all icon boxes are unlocked; disabled while locked to prevent misclicks."),
                Loc.T("双击桌面空白处", "Double-Click Desktop")));
            keyRows.Add(CreateKeyBadgeRow(
                Loc.T("替换任意图标为自定义美图", "Custom Icon Replacement"),
                Loc.T("支持导入 PNG / ICO / JPG，让老软件也变好看。", "Import PNG / ICO / JPG artwork to beautify any shortcut."),
                Loc.T("右键图标", "Right-Click Icon")));
            _pageHost.Children.Add(CreateCard(Loc.T("常用快捷键与手势", "Hotkeys & Gestures"), keyRows));

            List<UIElement> infoRows = new List<UIElement>();
            infoRows.Add(CreateKeyBadgeRow(
                Loc.T("运行机制与隐私承诺", "Architecture & Privacy"),
                Loc.T("纯本地 .NET WPF 原生单文件运行，零广告、零后台联网、零遥测。", "Single native .NET WPF executable. Zero ads, zero network access, zero telemetry."),
                Loc.T("100% 本地", "100% Local")));
            _pageHost.Children.Add(CreateCard(Loc.T("关于 DeskBox", "About DeskBox"), infoRows));
        }

        // ================= REUSABLE FLUENT UI BUILDERS =================
        private Border CreateCard(string headerTitle, List<UIElement> rows)
        {
            Border card = new Border();
            card.Background = Brushes.White;
            card.BorderBrush = BrushHex("#E6EDF6");
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(18, 14, 18, 6);
            card.Margin = new Thickness(0, 0, 0, 14);

            StackPanel stack = new StackPanel();
            if (!string.IsNullOrEmpty(headerTitle))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = headerTitle,
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = BrushHex("#0F172A"),
                    Margin = new Thickness(0, 0, 0, 8)
                });
            }

            for (int i = 0; i < rows.Count; i++)
            {
                stack.Children.Add(rows[i]);
                if (i < rows.Count - 1)
                {
                    stack.Children.Add(new Border
                    {
                        Height = 1,
                        Background = BrushHex("#F1F5F9")
                    });
                }
            }

            card.Child = stack;
            return card;
        }

        private Grid CreateToggleRow(string title, string desc, bool initialValue, Action<bool> onChanged)
        {
            Grid g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = CreateRowText(title, desc);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            CheckBox toggle = new CheckBox { Style = _toggleStyle, IsChecked = initialValue };
            toggle.Checked += delegate { onChanged(true); };
            toggle.Unchecked += delegate { onChanged(false); };
            Grid.SetColumn(toggle, 1);
            g.Children.Add(toggle);
            return g;
        }

        private Grid CreateSoundDropdownRow(
            string title,
            string desc,
            KeyValuePair<string, string>[] options,
            string selectedTag,
            Action<string> onChanged,
            Action<string> onPreview)
        {
            Grid g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = CreateRowText(title, desc);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            StackPanel right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            ComboBox combo = new ComboBox
            {
                Width = 178,
                Height = 32,
                FontSize = 12.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(10, 0, 8, 0),
                Background = BrushHex("#F8FAFC"),
                BorderBrush = BrushHex("#CBD5E1"),
                BorderThickness = new Thickness(1),
                Foreground = BrushHex("#0F172A"),
                Cursor = Cursors.Hand
            };

            int initialIdx = 0;
            for (int i = 0; i < options.Length; i++)
            {
                ComboBoxItem item = new ComboBoxItem
                {
                    Content = options[i].Value,
                    Tag = options[i].Key,
                    FontSize = 12.5,
                    Padding = new Thickness(10, 6, 10, 6),
                    Foreground = BrushHex("#0F172A")
                };
                combo.Items.Add(item);
                if (string.Equals(options[i].Key, selectedTag, StringComparison.OrdinalIgnoreCase))
                {
                    initialIdx = i;
                }
            }
            combo.SelectedIndex = initialIdx;

            bool ready = true;
            combo.SelectionChanged += delegate
            {
                if (!ready) return;
                ComboBoxItem sel = combo.SelectedItem as ComboBoxItem;
                if (sel != null && sel.Tag is string)
                {
                    onChanged((string)sel.Tag);
                }
            };

            Button playBtn = CreateCleanButton(Loc.T("▶ 试听", "▶ Test"), false);
            playBtn.Margin = new Thickness(8, 0, 0, 0);
            playBtn.Padding = new Thickness(11, 5, 11, 5);
            playBtn.Height = 32;
            playBtn.Click += delegate
            {
                ComboBoxItem sel = combo.SelectedItem as ComboBoxItem;
                if (sel != null && sel.Tag is string)
                {
                    onPreview((string)sel.Tag);
                }
            };

            right.Children.Add(combo);
            right.Children.Add(playBtn);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            return g;
        }

        private Grid CreateActionRow(string title, string desc, string btnText, Action onClick)
        {
            Grid g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = CreateRowText(title, desc);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            Button btn = CreateCleanButton(btnText, false);
            btn.Click += delegate { onClick(); };
            Grid.SetColumn(btn, 1);
            g.Children.Add(btn);
            return g;
        }

        private Grid CreateSliderRow(string title, string desc, double min, double max, double step, double initialValue, Func<double, string> formatter, Action<double> onChanged)
        {
            Grid g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = CreateRowText(title, desc);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Slider slider = new Slider
            {
                Style = _sliderStyle,
                Width = 148,
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, initialValue)),
                TickFrequency = step,
                IsSnapToTickEnabled = step >= 1.0
            };

            Border valPill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = BrushHex("#EFF6FF"),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(12, 0, 0, 0),
                MinWidth = 54
            };
            TextBlock valTxt = new TextBlock
            {
                Text = formatter(slider.Value),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushHex("#2563EB"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            valPill.Child = valTxt;

            slider.ValueChanged += delegate
            {
                valTxt.Text = formatter(slider.Value);
                onChanged(slider.Value);
            };

            right.Children.Add(slider);
            right.Children.Add(valPill);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            return g;
        }

        private Grid CreateSegmentedRow(string title, string desc, KeyValuePair<string, string>[] options, string selectedKey, Action<string> onChanged)
        {
            Grid g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = CreateRowText(title, desc);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            Border segContainer = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = BrushHex("#F1F5F9"),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center
            };

            StackPanel segPanel = new StackPanel { Orientation = Orientation.Horizontal };
            List<Button> segBtns = new List<Button>();

            foreach (KeyValuePair<string, string> opt in options)
            {
                string optKey = opt.Key;
                Button b = new Button();
                b.Content = opt.Value;
                b.Tag = optKey;
                b.Cursor = Cursors.Hand;
                b.FontSize = 12;
                b.Padding = new Thickness(11, 5, 11, 5);
                b.BorderThickness = new Thickness(0);

                ControlTemplate tpl = new ControlTemplate(typeof(Button));
                FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
                bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
                bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
                bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
                FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
                cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                bd.AppendChild(cp);
                tpl.VisualTree = bd;
                b.Template = tpl;

                segBtns.Add(b);
                segPanel.Children.Add(b);
            }

            Action<string> updateSegStyle = delegate(string currentKey)
            {
                foreach (Button b in segBtns)
                {
                    bool act = string.Equals(b.Tag as string, currentKey, StringComparison.OrdinalIgnoreCase);
                    b.Background = act ? Brushes.White : Brushes.Transparent;
                    b.Foreground = act ? BrushHex("#2563EB") : BrushHex("#64748B");
                    b.FontWeight = act ? FontWeights.SemiBold : FontWeights.Normal;
                }
            };

            foreach (Button b in segBtns)
            {
                Button captured = b;
                captured.Click += delegate
                {
                    string k = captured.Tag as string;
                    updateSegStyle(k);
                    onChanged(k);
                };
            }
            updateSegStyle(selectedKey);

            segContainer.Child = segPanel;
            Grid.SetColumn(segContainer, 1);
            g.Children.Add(segContainer);
            return g;
        }

        private WrapPanel CreateThemeSelectorRow()
        {
            WrapPanel wrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 12) };
            string[][] themes = new string[][]
            {
                new string[] { "Crystal", Loc.T("澄澈高透玻璃", "Crystal Glass"), "#38BDF8", "#E0F2FE" },
                new string[] { "LiquidGlass", Loc.T("液态玻璃 (iOS)", "Liquid Glass"), "#BAE6FD", "#E9D5FF" },
                new string[] { "Light", Loc.T("浅色磨砂白", "Frosted Light"), "#F8FAFC", "#CBD5E1" },
                new string[] { "Dark", Loc.T("深色玻璃", "Dark Glass"), "#1E293B", "#334155" },
                new string[] { "MidnightBlue", Loc.T("午夜深蓝", "Midnight Blue"), "#0F172A", "#1D4ED8" },
                new string[] { "Obsidian", Loc.T("极夜纯黑", "Obsidian"), "#09090B", "#27272A" }
            };

            List<Border> cards = new List<Border>();
            foreach (string[] t in themes)
            {
                string key = t[0];
                string label = t[1];
                string c1 = t[2];
                string c2 = t[3];

                Border card = new Border
                {
                    Width = 104,
                    Margin = new Thickness(0, 0, 10, 8),
                    Padding = new Thickness(8),
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(2),
                    Background = BrushHex("#F8FAFC"),
                    Cursor = Cursors.Hand,
                    Tag = key
                };

                StackPanel sp = new StackPanel();
                Border swatch = new Border
                {
                    Height = 36,
                    CornerRadius = new CornerRadius(6),
                    Background = new LinearGradientBrush(
                        (Color)ColorConverter.ConvertFromString(c1),
                        (Color)ColorConverter.ConvertFromString(c2),
                        35),
                    BorderBrush = BrushHex("#1A000000"),
                    BorderThickness = new Thickness(1)
                };
                sp.Children.Add(swatch);
                sp.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 11.5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = BrushHex("#334155"),
                    Margin = new Thickness(0, 6, 0, 0)
                });
                card.Child = sp;
                cards.Add(card);
                wrap.Children.Add(card);
            }

            Action<string> refreshSelection = delegate(string activeTheme)
            {
                foreach (Border c in cards)
                {
                    bool act = string.Equals(c.Tag as string, activeTheme, StringComparison.OrdinalIgnoreCase);
                    c.BorderBrush = act ? BrushHex("#2563EB") : BrushHex("#E2E8F0");
                    c.Background = act ? BrushHex("#EFF6FF") : BrushHex("#F8FAFC");
                }
            };

            foreach (Border c in cards)
            {
                Border captured = c;
                captured.MouseLeftButtonUp += delegate
                {
                    string k = captured.Tag as string;
                    _manager.Config.Theme = k;
                    bool isClearTheme = (k == "Crystal" || k == "LiquidGlass");
                    if (isClearTheme && _manager.Config.Opacity > 0.45)
                        _manager.Config.Opacity = (k == "LiquidGlass") ? 0.22 : 0.24;
                    else if (!isClearTheme && _manager.Config.Opacity < 0.40)
                        _manager.Config.Opacity = 0.68;

                    refreshSelection(k);
                    _manager.ApplyAppearanceToAll();
                    _manager.SaveConfigDebounced();
                };
            }

            refreshSelection(_manager.Config.Theme ?? "Crystal");
            return wrap;
        }

        private Grid CreateKeyBadgeRow(string title, string desc, string keyText)
        {
            Grid g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = CreateRowText(title, desc);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            Border badge = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = BrushHex("#F1F5F9"),
                BorderBrush = BrushHex("#E2E8F0"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = keyText,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushHex("#334155")
            };
            Grid.SetColumn(badge, 1);
            g.Children.Add(badge);
            return g;
        }

        private static StackPanel CreateRowText(string title, string desc)
        {
            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushHex("#1E293B")
            });
            if (!string.IsNullOrEmpty(desc))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontSize = 11.5,
                    Foreground = BrushHex("#94A3B8"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }
            return sp;
        }

        private static Button CreateCleanButton(string text, bool isPrimary)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.Cursor = Cursors.Hand;
            btn.Height = 32;
            btn.Padding = new Thickness(14, 0, 14, 0);
            btn.FontSize = 12.5;
            btn.FontWeight = isPrimary ? FontWeights.SemiBold : FontWeights.Normal;
            btn.Background = isPrimary ? BrushHex("#2563EB") : Brushes.White;
            btn.Foreground = isPrimary ? Brushes.White : BrushHex("#334155");
            btn.BorderBrush = isPrimary ? BrushHex("#2563EB") : BrushHex("#CBD5E1");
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
            btn.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return btn;
        }

        private static Button CreateWindowChromeButton(string glyph, bool isClose)
        {
            Button btn = new Button();
            btn.Content = glyph;
            btn.Width = 32;
            btn.Height = 28;
            btn.FontSize = 12;
            btn.Foreground = BrushHex("#64748B");
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;

            string hoverBg = isClose ? "#FEE2E2" : "#E2E8F0";
            string hoverFg = isClose ? "#DC2626" : "#0F172A";
            string xaml = string.Format(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "  <Border x:Name='Bd' CornerRadius='7' Background='Transparent'>" +
                "    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "  </Border>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='Bd' Property='Background' Value='{0}'/>" +
                "      <Setter Property='Foreground' Value='{1}'/>" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>",
                hoverBg, hoverFg);
            btn.Template = (ControlTemplate)XamlReader.Parse(xaml);
            return btn;
        }

        private void OnDragAreaMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private static SolidColorBrush BrushHex(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
    }
}
