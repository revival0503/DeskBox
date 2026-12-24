using System;
using System.Collections.Generic;

namespace DeskBox
{
    public class AppConfig
    {
        public string Theme { get; set; }
        public bool EnableAcrylicBlur { get; set; }
        public double Opacity { get; set; }
        public int CornerRadius { get; set; }
        public int IconSize { get; set; }
        public string IconStyle { get; set; }
        public string IconSpacing { get; set; }
        public bool UseModernFolderIcons { get; set; }
        public bool SingleClickToOpen { get; set; }
        public string LaunchSound { get; set; }
        public bool HoverToUnroll { get; set; }
        public bool SnapToGrid { get; set; }
        public bool AllHidden { get; set; }
        public bool LockLayout { get; set; }
        public bool HideNativeDesktopIcons { get; set; }
        public string Language { get; set; }
        public List<FenceModel> Fences { get; set; }

        public AppConfig()
        {
            Theme = "Crystal";
            EnableAcrylicBlur = true;
            Opacity = 0.24;
            CornerRadius = 18;
            IconSize = 48;
            IconStyle = "HDOriginal";
            IconSpacing = "Comfortable";
            UseModernFolderIcons = true;
            SingleClickToOpen = true;
            LaunchSound = "WaterDrop";
            HoverToUnroll = false;
            SnapToGrid = true;
            AllHidden = false;
            LockLayout = false;
            HideNativeDesktopIcons = true;
            Language = "Auto";
            Fences = new List<FenceModel>();
        }
    }

    public class FenceModel
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double ExpandedHeight { get; set; }
        public bool IsCollapsed { get; set; }
        public bool IsLocked { get; set; }
        public bool IsNote { get; set; }
        public string NoteContent { get; set; }
        public double NoteFontSize { get; set; }
        public bool IsMonitor { get; set; }
        public bool IsHidden { get; set; }
        public int MonitorRefreshMs { get; set; }
        public bool MonitorShowGpu { get; set; }
        public bool MonitorShowFan { get; set; }
        public bool MonitorShowRam { get; set; }
        public bool MonitorShowNet { get; set; }
        public bool MonitorShowDisk { get; set; }
        public bool IsFolderPortal { get; set; }
        public string PortalPath { get; set; }
        public string AccentColor { get; set; }
        public string SortMode { get; set; }
        public List<FenceItemModel> Items { get; set; }

        public FenceModel()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = Loc.T("新建分组", "New Box");
            Left = 60;
            Top = 60;
            Width = 480;
            Height = 360;
            ExpandedHeight = 360;
            IsCollapsed = false;
            IsLocked = false;
            IsNote = false;
            NoteContent = "";
            NoteFontSize = 14.5;
            IsMonitor = false;
            IsHidden = false;
            MonitorRefreshMs = 1000;
            MonitorShowGpu = true;
            MonitorShowFan = true;
            MonitorShowRam = true;
            MonitorShowNet = true;
            MonitorShowDisk = true;
            IsFolderPortal = false;
            PortalPath = "";
            AccentColor = "#60A5FA";
            SortMode = "Manual";
            Items = new List<FenceItemModel>();
        }
    }

    public class FenceItemModel
    {
        public string Path { get; set; }
        public string DisplayName { get; set; }
        public string CustomIconPath { get; set; }

        public FenceItemModel()
        {
            Path = "";
            DisplayName = "";
            CustomIconPath = "";
        }

        public FenceItemModel(string path, string displayName)
        {
            Path = path ?? "";
            DisplayName = displayName ?? "";
            CustomIconPath = "";
        }
    }

    public class ThemePalette
    {
        public string Name;
        public byte GlassR;
        public byte GlassG;
        public byte GlassB;
        public string HeaderBgHex;
        public string BorderHex;
        public string TitleTextHex;
        public string ItemTextHex;
        public string SubTextHex;
        public string HoverTileHex;
        public string SquircleBgHex;
        public string SquircleBorderHex;
        public bool UseTextShadow;

        public static ThemePalette Get(string themeName)
        {
            if (string.Equals(themeName, "LiquidGlass", StringComparison.OrdinalIgnoreCase))
            {
                return new ThemePalette
                {
                    Name = "LiquidGlass",
                    GlassR = 255,
                    GlassG = 255,
                    GlassB = 255,
                    HeaderBgHex = "#00FFFFFF",
                    BorderHex = "#CCFFFFFF",
                    TitleTextHex = "#FFFFFFFF",
                    ItemTextHex = "#FFF8FAFC",
                    SubTextHex = "#DCE6F5FF",
                    HoverTileHex = "#34FFFFFF",
                    SquircleBgHex = "#38FFFFFF",
                    SquircleBorderHex = "#78FFFFFF",
                    UseTextShadow = true
                };
            }
            if (string.Equals(themeName, "Crystal", StringComparison.OrdinalIgnoreCase))
            {
                return new ThemePalette
                {
                    Name = "Crystal",
                    GlassR = 255,
                    GlassG = 255,
                    GlassB = 255,
                    HeaderBgHex = "#00FFFFFF",
                    BorderHex = "#62FFFFFF",
                    TitleTextHex = "#FFFFFFFF",
                    ItemTextHex = "#FFF8FAFC",
                    SubTextHex = "#CCDCE6F5",
                    HoverTileHex = "#28FFFFFF",
                    SquircleBgHex = "#34FFFFFF",
                    SquircleBorderHex = "#52FFFFFF",
                    UseTextShadow = true
                };
            }
            if (string.Equals(themeName, "Light", StringComparison.OrdinalIgnoreCase))
            {
                return new ThemePalette
                {
                    Name = "Light",
                    GlassR = 245,
                    GlassG = 247,
                    GlassB = 250,
                    HeaderBgHex = "#18FFFFFF",
                    BorderHex = "#78FFFFFF",
                    TitleTextHex = "#FF18181B",
                    ItemTextHex = "#FF1F2937",
                    SubTextHex = "#FF52525B",
                    HoverTileHex = "#24000000",
                    SquircleBgHex = "#90FFFFFF",
                    SquircleBorderHex = "#CCFFFFFF",
                    UseTextShadow = false
                };
            }
            if (string.Equals(themeName, "MidnightBlue", StringComparison.OrdinalIgnoreCase))
            {
                return new ThemePalette
                {
                    Name = "MidnightBlue",
                    GlassR = 14,
                    GlassG = 26,
                    GlassB = 48,
                    HeaderBgHex = "#12FFFFFF",
                    BorderHex = "#5293C5FD",
                    TitleTextHex = "#FFF8FAFC",
                    ItemTextHex = "#FFF1F5F9",
                    SubTextHex = "#FFCBD5E1",
                    HoverTileHex = "#2CFFFFFF",
                    SquircleBgHex = "#2AFFFFFF",
                    SquircleBorderHex = "#4893C5FD",
                    UseTextShadow = true
                };
            }
            if (string.Equals(themeName, "Obsidian", StringComparison.OrdinalIgnoreCase))
            {
                return new ThemePalette
                {
                    Name = "Obsidian",
                    GlassR = 14,
                    GlassG = 14,
                    GlassB = 18,
                    HeaderBgHex = "#0EFFFFFF",
                    BorderHex = "#40FFFFFF",
                    TitleTextHex = "#FFFAFAFA",
                    ItemTextHex = "#FFF4F4F5",
                    SubTextHex = "#FFA1A1AA",
                    HoverTileHex = "#28FFFFFF",
                    SquircleBgHex = "#26FFFFFF",
                    SquircleBorderHex = "#40FFFFFF",
                    UseTextShadow = true
                };
            }
            // Dark Frosted Glass
            return new ThemePalette
            {
                Name = "Dark",
                GlassR = 24,
                GlassG = 27,
                GlassB = 34,
                HeaderBgHex = "#10FFFFFF",
                BorderHex = "#4CFFFFFF",
                TitleTextHex = "#FFF9FAFB",
                ItemTextHex = "#FFF3F4F6",
                SubTextHex = "#FFB4BCC8",
                HoverTileHex = "#2AFFFFFF",
                SquircleBgHex = "#2AFFFFFF",
                SquircleBorderHex = "#44FFFFFF",
                UseTextShadow = true
            };
        }
    }
}
