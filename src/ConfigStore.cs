using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DeskBox
{
    public static class ConfigStore
    {
        private static readonly object SyncLock = new object();

        public static string ConfigDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "DeskBox");
            }
        }

        public static string ConfigFilePath
        {
            get { return Path.Combine(ConfigDirectory, "layout.json"); }
        }

        public static AppConfig Load()
        {
            lock (SyncLock)
            {
                try
                {
                    if (!File.Exists(ConfigFilePath))
                        return null;

                    string json = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json))
                        return null;

                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 16 * 1024 * 1024;
                    AppConfig cfg = serializer.Deserialize<AppConfig>(json);
                    if (cfg == null)
                        return null;

                    if (cfg.Fences == null)
                        cfg.Fences = new System.Collections.Generic.List<FenceModel>();

                    if (cfg.Opacity < 0.08 || cfg.Opacity > 0.98) cfg.Opacity = 0.24;
                    if (cfg.CornerRadius < 0 || cfg.CornerRadius > 28) cfg.CornerRadius = 18;
                    if (cfg.IconSize < 28 || cfg.IconSize > 68) cfg.IconSize = 48;
                    if (string.IsNullOrEmpty(cfg.Theme)) cfg.Theme = "Crystal";
                    if (string.IsNullOrEmpty(cfg.IconStyle))
                    {
                        cfg.IconStyle = "HDOriginal";
                        cfg.UseModernFolderIcons = true;
                    }
                    if (string.IsNullOrEmpty(cfg.IconSpacing))
                    {
                        cfg.IconSpacing = "Comfortable";
                    }
                    if (string.IsNullOrEmpty(cfg.Language))
                    {
                        cfg.Language = "Auto";
                    }
                    if (string.IsNullOrEmpty(cfg.LaunchSound))
                    {
                        cfg.LaunchSound = "WaterDrop";
                    }

                    foreach (FenceModel f in cfg.Fences)
                    {
                        if (string.IsNullOrEmpty(f.Id)) f.Id = Guid.NewGuid().ToString("N");
                        if (string.IsNullOrEmpty(f.Title)) f.Title = Loc.T("未命名分组", "Untitled Box");
                        if (f.Width < 200) f.Width = 400;
                        if (f.ExpandedHeight < 120) f.ExpandedHeight = Math.Max(260, f.Height);
                        if (f.Height < 44) f.Height = f.IsCollapsed ? 44 : f.ExpandedHeight;
                        if (string.IsNullOrEmpty(f.AccentColor)) f.AccentColor = "#60A5FA";
                        if (string.IsNullOrEmpty(f.SortMode)) f.SortMode = "Manual";
                        if (f.NoteContent == null) f.NoteContent = "";
                        if (f.NoteFontSize < 10 || f.NoteFontSize > 28) f.NoteFontSize = 14.5;
                        if (f.MonitorRefreshMs < 500 || f.MonitorRefreshMs > 5000) f.MonitorRefreshMs = 1000;
                        if (f.Items == null) f.Items = new System.Collections.Generic.List<FenceItemModel>();
                    }

                    return cfg;
                }
                catch
                {
                    return null;
                }
            }
        }

        public static void Save(AppConfig config)
        {
            if (config == null) return;
            lock (SyncLock)
            {
                try
                {
                    if (!Directory.Exists(ConfigDirectory))
                        Directory.CreateDirectory(ConfigDirectory);

                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 16 * 1024 * 1024;
                    string json = FormatJson(serializer.Serialize(config));

                    string tmp = ConfigFilePath + ".tmp";
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    if (File.Exists(ConfigFilePath))
                    {
                        File.Replace(tmp, ConfigFilePath, ConfigFilePath + ".bak", true);
                    }
                    else
                    {
                        File.Move(tmp, ConfigFilePath);
                    }
                }
                catch
                {
                }
            }
        }

        private static string FormatJson(string json)
        {
            StringBuilder sb = new StringBuilder();
            bool inQuotes = false;
            int indent = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == '"' && (i == 0 || json[i - 1] != '\\'))
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                    continue;
                }
                if (inQuotes)
                {
                    sb.Append(ch);
                    continue;
                }

                switch (ch)
                {
                    case '{':
                    case '[':
                        sb.Append(ch);
                        sb.Append(Environment.NewLine);
                        indent++;
                        sb.Append(' ', indent * 2);
                        break;
                    case '}':
                    case ']':
                        sb.Append(Environment.NewLine);
                        indent = Math.Max(0, indent - 1);
                        sb.Append(' ', indent * 2);
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.Append(Environment.NewLine);
                        sb.Append(' ', indent * 2);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch))
                            sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
