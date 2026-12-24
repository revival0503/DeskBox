using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace DeskBox
{
    /// <summary>
    /// Modern Win11 Fluent-inspired rounded context menu skin (Dark & Light)
    /// applied consistently to Fence menus, Icon menus, and System Tray menu.
    /// </summary>
    public static class MenuTheme
    {
        public static ContextMenu CreateFluentMenu(string themeName)
        {
            // Crystal & Light themes use the crisp pure-white rounded floating menu palette;
            // explicit dark themes (Dark / MidnightBlue / Obsidian) keep matching dark menus.
            bool isLight = string.Equals(themeName, "Light", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(themeName, "Crystal", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(themeName, "LiquidGlass", StringComparison.OrdinalIgnoreCase);

            string bg = isLight ? "#FFFFFFFF" : "#F420242E";
            string border = isLight ? "#1E0F172A" : "#34FFFFFF";
            string fg = isLight ? "#FF111827" : "#FFF3F4F6";
            string hoverBg = isLight ? "#FFF1F5F9" : "#22FFFFFF";
            string sepColor = isLight ? "#FFE5EDF7" : "#1FFFFFFF";
            string accent = isLight ? "#FF2563EB" : "#FF60A5FA";
            string subArrow = isLight ? "#FF94A3B8" : "#FF9CA3AF";
            string dangerFg = isLight ? "#FFDC2626" : "#FFF87171";
            string dangerHover = isLight ? "#FFFEF2F2" : "#2AEF4444";
            string shadowOpacity = isLight ? "0.18" : "0.34";

            string cmXaml = string.Format(
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ContextMenu'>" +
                "  <Setter Property='SnapsToDevicePixels' Value='True'/>" +
                "  <Setter Property='UseLayoutRounding' Value='True'/>" +
                "  <Setter Property='TextOptions.TextFormattingMode' Value='Display'/>" +
                "  <Setter Property='FontFamily' Value='Microsoft YaHei UI, Segoe UI'/>" +
                "  <Setter Property='FontSize' Value='13'/>" +
                "  <Setter Property='Foreground' Value='{2}'/>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='BorderThickness' Value='0'/>" +
                "  <Setter Property='HasDropShadow' Value='False'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ContextMenu'>" +
                "        <Grid>" +
                "          <Border Margin='8' CornerRadius='12' Background='{0}' BorderBrush='{1}' BorderThickness='1'>" +
                "            <Border.Effect>" +
                "              <DropShadowEffect Color='#000000' BlurRadius='18' ShadowDepth='4' Direction='270' Opacity='{3}'/>" +
                "            </Border.Effect>" +
                "          </Border>" +
                "          <Border Margin='8' Padding='6' CornerRadius='12' Background='Transparent'>" +
                "            <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                "          </Border>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>",
                bg, border, fg, shadowOpacity);

            string miXaml = string.Format(
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>" +
                "  <Setter Property='Foreground' Value='{2}'/>" +
                "  <Setter Property='FontFamily' Value='Microsoft YaHei UI, Segoe UI'/>" +
                "  <Setter Property='FontSize' Value='13'/>" +
                "  <Setter Property='Cursor' Value='Hand'/>" +
                "  <Setter Property='MinWidth' Value='192'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='MenuItem'>" +
                "        <Grid>" +
                "          <Border x:Name='ItemBg' Margin='1,1.5,1,1.5' Padding='10,8,14,8' CornerRadius='8' Background='Transparent'>" +
                "            <Grid>" +
                "              <Grid.ColumnDefinitions>" +
                "                <ColumnDefinition Width='18'/>" +
                "                <ColumnDefinition Width='*'/>" +
                "                <ColumnDefinition Width='Auto'/>" +
                "              </Grid.ColumnDefinitions>" +
                "              <TextBlock x:Name='CheckMark' Grid.Column='0' Text='✓' FontSize='12' FontWeight='Bold' " +
                "                         Foreground='{4}' VerticalAlignment='Center' HorizontalAlignment='Left' Visibility='Collapsed'/>" +
                "              <ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' " +
                "                                VerticalAlignment='Center' Margin='2,0,14,0'/>" +
                "              <TextBlock x:Name='SubArrow' Grid.Column='2' Text='›' FontSize='15' Foreground='{5}' " +
                "                         VerticalAlignment='Center' Margin='4,-1,0,0' Visibility='Collapsed'/>" +
                "            </Grid>" +
                "          </Border>" +
                "          <Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Right' HorizontalOffset='-4' VerticalOffset='-6' " +
                "                 IsOpen='{{Binding IsSubmenuOpen, RelativeSource={{RelativeSource TemplatedParent}}}}' " +
                "                 Focusable='False' PopupAnimation='Fade'>" +
                "            <Grid>" +
                "              <Border Margin='8' CornerRadius='12' Background='{0}' BorderBrush='{1}' BorderThickness='1'>" +
                "                <Border.Effect>" +
                "                  <DropShadowEffect Color='#000000' BlurRadius='18' ShadowDepth='4' Direction='270' Opacity='{8}'/>" +
                "                </Border.Effect>" +
                "              </Border>" +
                "              <Border Margin='8' Padding='6' CornerRadius='12' Background='Transparent'>" +
                "                <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                "              </Border>" +
                "            </Grid>" +
                "          </Popup>" +
                "        </Grid>" +
                "        <ControlTemplate.Triggers>" +
                "          <Trigger Property='IsChecked' Value='True'>" +
                "            <Setter TargetName='CheckMark' Property='Visibility' Value='Visible'/>" +
                "          </Trigger>" +
                "          <Trigger Property='Role' Value='SubmenuHeader'>" +
                "            <Setter TargetName='SubArrow' Property='Visibility' Value='Visible'/>" +
                "          </Trigger>" +
                "          <Trigger Property='IsHighlighted' Value='True'>" +
                "            <Setter TargetName='ItemBg' Property='Background' Value='{3}'/>" +
                "          </Trigger>" +
                "          <Trigger Property='Tag' Value='Danger'>" +
                "            <Setter Property='Foreground' Value='{6}'/>" +
                "          </Trigger>" +
                "          <MultiTrigger>" +
                "            <MultiTrigger.Conditions>" +
                "              <Condition Property='Tag' Value='Danger'/>" +
                "              <Condition Property='IsHighlighted' Value='True'/>" +
                "            </MultiTrigger.Conditions>" +
                "            <Setter TargetName='ItemBg' Property='Background' Value='{7}'/>" +
                "          </MultiTrigger>" +
                "        </ControlTemplate.Triggers>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>",
                bg, border, fg, hoverBg, accent, subArrow, dangerFg, dangerHover, shadowOpacity);

            string sepXaml = string.Format(
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'>" +
                "  <Setter Property='Height' Value='1'/>" +
                "  <Setter Property='Margin' Value='6,5,6,5'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='Separator'>" +
                "        <Border Height='1' Background='{0}'/>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>",
                sepColor);

            ContextMenu menu = new ContextMenu();
            menu.Style = (Style)XamlReader.Parse(cmXaml);
            menu.Resources.Add(typeof(MenuItem), (Style)XamlReader.Parse(miXaml));
            menu.Resources.Add(typeof(Separator), (Style)XamlReader.Parse(sepXaml));
            return menu;
        }
    }
}
