using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LiteRec
{
    public enum IconKind
    {
        Monitor,
        Region,
        AppWindow,
        Camera,
        Mic,
        MicOff,
        Speaker,
        Webcam,
        Cursor,
        Halo,
        Ripple,
        Keyboard,
        Pen,
        Highlighter,
        Arrow,
        Rect,
        Circle,
        Undo,
        Trash,
        Play,
        Pause,
        Stop,
        Record,
        Scissors,
        Gif,
        Copy,
        Folder,
        Explorer,
        Hide,
        Timer,
        Frame,
        Minimize,
        Maximize,
        Close,
        Check,
        Refresh
    }

    public static class Theme
    {
        public static readonly SolidColorBrush Bg = FreezeBrush("#0B0F17");
        public static readonly SolidColorBrush Surface = FreezeBrush("#131926");
        public static readonly SolidColorBrush Elevated = FreezeBrush("#1C2436");
        public static readonly SolidColorBrush Hover = FreezeBrush("#243049");
        public static readonly SolidColorBrush Border = FreezeBrush("#253047");
        public static readonly SolidColorBrush Primary = FreezeBrush("#EF4444");
        public static readonly SolidColorBrush PrimaryHover = FreezeBrush("#DC2626");
        public static readonly SolidColorBrush Accent = FreezeBrush("#3B82F6");
        public static readonly SolidColorBrush AccentSoft = FreezeBrush("#1E3A5F");
        public static readonly SolidColorBrush Success = FreezeBrush("#10B981");
        public static readonly SolidColorBrush Warning = FreezeBrush("#F59E0B");
        public static readonly SolidColorBrush TextPrimary = FreezeBrush("#F8FAFC");
        public static readonly SolidColorBrush TextMuted = FreezeBrush("#94A3B8");

        public static SolidColorBrush FreezeBrush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static void ApplyDarkTheme(Application app)
        {
            string xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

    <SolidColorBrush x:Key=""BgBrush"" Color=""#0B0F17""/>
    <SolidColorBrush x:Key=""SurfaceBrush"" Color=""#131926""/>
    <SolidColorBrush x:Key=""ElevatedBrush"" Color=""#1C2436""/>
    <SolidColorBrush x:Key=""HoverBrush"" Color=""#243049""/>
    <SolidColorBrush x:Key=""BorderBrushDark"" Color=""#253047""/>
    <SolidColorBrush x:Key=""PrimaryBrush"" Color=""#EF4444""/>
    <SolidColorBrush x:Key=""PrimaryHoverBrush"" Color=""#DC2626""/>
    <SolidColorBrush x:Key=""AccentBrush"" Color=""#3B82F6""/>
    <SolidColorBrush x:Key=""TextPrimaryBrush"" Color=""#F8FAFC""/>
    <SolidColorBrush x:Key=""TextMutedBrush"" Color=""#94A3B8""/>

    <Style TargetType=""ToolTip"">
        <Setter Property=""Background"" Value=""#1C2436""/>
        <Setter Property=""Foreground"" Value=""#F8FAFC""/>
        <Setter Property=""BorderBrush"" Value=""#334155""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""8,4""/>
        <Setter Property=""FontSize"" Value=""11.5""/>
    </Style>

    <Style TargetType=""Button"">
        <Setter Property=""Background"" Value=""#1C2436""/>
        <Setter Property=""Foreground"" Value=""#F8FAFC""/>
        <Setter Property=""BorderBrush"" Value=""#253047""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""10,5""/>
        <Setter Property=""FontFamily"" Value=""Segoe UI""/>
        <Setter Property=""FontSize"" Value=""12""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#243049""/>
                            <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#3B4C6E""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#182032""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""PrimaryRecordButton"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""#EF4444""/>
        <Setter Property=""Foreground"" Value=""#FFFFFF""/>
        <Setter Property=""BorderBrush"" Value=""#F87171""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""14,7""/>
        <Setter Property=""FontFamily"" Value=""Segoe UI""/>
        <Setter Property=""FontWeight"" Value=""SemiBold""/>
        <Setter Property=""FontSize"" Value=""12.5""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""7"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#DC2626""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#B91C1C""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.5""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""AccentButton"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""#2563EB""/>
        <Setter Property=""Foreground"" Value=""#FFFFFF""/>
        <Setter Property=""BorderBrush"" Value=""#3B82F6""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""12,6""/>
        <Setter Property=""FontFamily"" Value=""Segoe UI""/>
        <Setter Property=""FontWeight"" Value=""SemiBold""/>
        <Setter Property=""FontSize"" Value=""12""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#1D4ED8""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""IconFlatButton"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Foreground"" Value=""#CBD5E1""/>
        <Setter Property=""BorderThickness"" Value=""0""/>
        <Setter Property=""Padding"" Value=""6""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" CornerRadius=""5"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#243049""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#182032""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""ChipToggle"" TargetType=""ToggleButton"">
        <Setter Property=""Background"" Value=""#151C2B""/>
        <Setter Property=""Foreground"" Value=""#94A3B8""/>
        <Setter Property=""BorderBrush"" Value=""#253047""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""8,5""/>
        <Setter Property=""FontFamily"" Value=""Segoe UI""/>
        <Setter Property=""FontSize"" Value=""11.5""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ToggleButton"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#1F2A40""/>
                            <Setter Property=""Foreground"" Value=""#F8FAFC""/>
                        </Trigger>
                        <Trigger Property=""IsChecked"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#1B3054""/>
                            <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#3B82F6""/>
                            <Setter Property=""Foreground"" Value=""#F8FAFC""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ComboBoxItem"">
        <Setter Property=""Background"" Value=""#131926""/>
        <Setter Property=""Foreground"" Value=""#F8FAFC""/>
        <Setter Property=""Padding"" Value=""8,5""/>
        <Setter Property=""FontSize"" Value=""11.5""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ComboBoxItem"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsHighlighted"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#2563EB""/>
                        </Trigger>
                        <Trigger Property=""IsSelected"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""#1E3A5F""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ComboBox"">
        <Setter Property=""Background"" Value=""#1C2436""/>
        <Setter Property=""Foreground"" Value=""#F8FAFC""/>
        <Setter Property=""BorderBrush"" Value=""#253047""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""7,4""/>
        <Setter Property=""FontFamily"" Value=""Segoe UI""/>
        <Setter Property=""FontSize"" Value=""11.5""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ComboBox"">
                    <Grid>
                        <ToggleButton Name=""ToggleButton"" Focusable=""False"" ClickMode=""Press""
                                      IsChecked=""{Binding Path=IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"">
                            <ToggleButton.Template>
                                <ControlTemplate TargetType=""ToggleButton"">
                                    <Border x:Name=""bd"" Background=""#1C2436"" BorderBrush=""#253047"" BorderThickness=""1"" CornerRadius=""5"">
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width=""*""/>
                                                <ColumnDefinition Width=""20""/>
                                            </Grid.ColumnDefinitions>
                                            <Path Grid.Column=""1"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                                                  Fill=""#94A3B8"" Data=""M 0 0 L 4 4 L 8 0 Z""/>
                                        </Grid>
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property=""IsMouseOver"" Value=""True"">
                                            <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#3B82F6""/>
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter Name=""ContentSite"" IsHitTestVisible=""False""
                                          Content=""{TemplateBinding SelectionBoxItem}""
                                          ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}""
                                          Margin=""8,3,22,3"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
                        <Popup Name=""Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}""
                               AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Fade"">
                            <Border MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""240""
                                    Background=""#131926"" BorderBrush=""#334155"" BorderThickness=""1"" CornerRadius=""6"" Margin=""0,2,0,0"">
                                <ScrollViewer VerticalScrollBarVisibility=""Auto"">
                                    <StackPanel IsItemsHost=""True""/>
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""Slider"">
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""VerticalAlignment"" Value=""Center""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Slider"">
                    <Grid VerticalAlignment=""Center"" Height=""18"">
                        <Border Height=""4"" Background=""#253047"" CornerRadius=""2"" VerticalAlignment=""Center""/>
                        <Track x:Name=""PART_Track"">
                            <Track.DecreaseRepeatButton>
                                <RepeatButton Command=""Slider.DecreaseLarge"">
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType=""RepeatButton"">
                                            <Border Height=""4"" Background=""#3B82F6"" CornerRadius=""2""/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.DecreaseRepeatButton>
                            <Track.IncreaseRepeatButton>
                                <RepeatButton Command=""Slider.IncreaseLarge"">
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType=""RepeatButton"">
                                            <Border Height=""4"" Background=""Transparent""/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.IncreaseRepeatButton>
                            <Track.Thumb>
                                <Thumb Width=""12"" Height=""12"">
                                    <Thumb.Template>
                                        <ControlTemplate TargetType=""Thumb"">
                                            <Ellipse Fill=""#F8FAFC"" Stroke=""#3B82F6"" StrokeThickness=""2""/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ScrollBar"">
        <Setter Property=""Width"" Value=""8""/>
        <Setter Property=""MinWidth"" Value=""8""/>
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ScrollBar"">
                    <Grid Background=""Transparent"">
                        <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType=""Thumb"">
                                            <Border Background=""#334155"" CornerRadius=""4"" Margin=""1""/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";

            ResourceDictionary rd = (ResourceDictionary)XamlReader.Parse(xaml);
            app.Resources.MergedDictionaries.Add(rd);
        }

        public static UIElement CreateIcon(IconKind kind, double size, Brush brush)
        {
            string data = GetIconPathData(kind);
            bool filled = (kind == IconKind.Record || kind == IconKind.Stop || kind == IconKind.Play || kind == IconKind.Pause);

            Path path = new Path();
            path.Data = Geometry.Parse(data);
            path.Stretch = Stretch.Uniform;
            if (filled)
            {
                path.Fill = brush;
            }
            else
            {
                path.Stroke = brush;
                path.StrokeThickness = 1.9;
                path.StrokeLineJoin = PenLineJoin.Round;
                path.StrokeStartLineCap = PenLineCap.Round;
                path.StrokeEndLineCap = PenLineCap.Round;
            }

            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Child = new Canvas { Width = 24, Height = 24, Children = { path } };
            path.Width = 24;
            path.Height = 24;
            return vb;
        }

        private static string GetIconPathData(IconKind kind)
        {
            switch (kind)
            {
                case IconKind.Monitor: return "M2,4 H22 V16 H2 Z M8,20 H16 M12,16 V20";
                case IconKind.Region: return "M4,8 V4 H8 M16,4 H20 V8 M20,16 V20 H16 M8,20 H4 V16 M9,12 H15 M12,9 V15";
                case IconKind.AppWindow: return "M3,4 H21 V20 H3 Z M3,9 H21 M7,6.5 H7.1 M10,6.5 H10.1";
                case IconKind.Camera: return "M3,7 H7 L9,4 H15 L17,7 H21 V19 H3 Z M12,10 A3.2,3.2 0 1,0 12,16.4 A3.2,3.2 0 1,0 12,10";
                case IconKind.Mic: return "M12,3 A3,3 0 0,0 9,6 V12 A3,3 0 0,0 15,12 V6 A3,3 0 0,0 12,3 Z M6,11 A6,6 0 0,0 18,11 M12,17 V21 M9,21 H15";
                case IconKind.MicOff: return "M12,3 A3,3 0 0,0 9,6 V11 M15,11 V6 A3,3 0 0,0 12,3 M6,11 A6,6 0 0,0 16,15 M12,17 V21 M9,21 H15 M3,3 L21,21";
                case IconKind.Speaker: return "M3,9 H7 L12,5 V19 L7,15 H3 Z M16,8.5 A4.5,4.5 0 0,1 16,15.5 M18.5,6 A8,8 0 0,1 18.5,18";
                case IconKind.Webcam: return "M12,3 A6.5,6.5 0 1,0 12,16 A6.5,6.5 0 1,0 12,3 Z M12,7 A2.5,2.5 0 1,0 12,12 A2.5,2.5 0 1,0 12,7 M7,20 H17 M12,16 V20";
                case IconKind.Cursor: return "M5,3 L19,11 L12,13 L9,20 Z";
                case IconKind.Halo: return "M12,4 A8,8 0 1,0 12,20 A8,8 0 1,0 12,4 Z M12,9 A3,3 0 1,0 12,15 A3,3 0 1,0 12,9";
                case IconKind.Ripple: return "M12,8 A4,4 0 1,0 12,16 A4,4 0 1,0 12,8 M12,3 A9,9 0 1,0 12,21 A9,9 0 1,0 12,3";
                case IconKind.Keyboard: return "M2,6 H22 V18 H2 Z M6,10 H7 M10,10 H11 M14,10 H15 M18,10 H19 M7,14 H17";
                case IconKind.Pen: return "M16,3 L21,8 L8,21 H3 V16 Z";
                case IconKind.Highlighter: return "M14,4 L20,10 L10,20 H4 V14 Z M3,21 H21";
                case IconKind.Arrow: return "M5,19 L19,5 M11,5 H19 V13";
                case IconKind.Rect: return "M4,5 H20 V19 H4 Z";
                case IconKind.Circle: return "M12,4 A8,8 0 1,0 12,20 A8,8 0 1,0 12,4 Z";
                case IconKind.Undo: return "M9,7 L4,12 L9,17 M4,12 H15 A5,5 0 0,1 15,22";
                case IconKind.Trash: return "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7 M10,11 V17 M14,11 V17";
                case IconKind.Play: return "M6,4 L20,12 L6,20 Z";
                case IconKind.Pause: return "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z";
                case IconKind.Stop: return "M5,5 H19 V19 H5 Z";
                case IconKind.Record: return "M12,4 A8,8 0 1,0 12,20 A8,8 0 1,0 12,4 Z";
                case IconKind.Scissors: return "M6,6 A2.5,2.5 0 1,0 6,11 A2.5,2.5 0 1,0 6,6 M6,13 A2.5,2.5 0 1,0 6,18 A2.5,2.5 0 1,0 6,13 M8.2,9.8 L19,17 M8.2,14.2 L19,7";
                case IconKind.Gif: return "M3,5 H21 V19 H3 Z M7,10 H9.5 M7,10 V14 H9.5 V12 H8.5 M12,10 V14 M15,10 H18 M15,10 V14 M15,12 H17";
                case IconKind.Copy: return "M8,8 H20 V20 H8 Z M4,4 H16 V8 M4,4 V16 H8";
                case IconKind.Folder: return "M3,6 H10 L12,8 H21 V19 H3 Z";
                case IconKind.Explorer: return "M14,4 H20 V10 M10,14 L20,4 M19,14 V19 H5 V5 H10";
                case IconKind.Hide: return "M3,12 Q12,4 21,12 Q12,20 3,12 M4,4 L20,20";
                case IconKind.Timer: return "M12,6 A7.5,7.5 0 1,0 12,21 A7.5,7.5 0 1,0 12,6 Z M12,9 V13.5 L15,15 M9,3 H15";
                case IconKind.Frame: return "M3,3 H9 M15,3 H21 M3,21 H9 M15,21 H21 M3,3 V9 M3,15 V21 M21,3 V9 M21,15 V21";
                case IconKind.Minimize: return "M5,12 H19";
                case IconKind.Maximize: return "M5,5 H19 V19 H5 Z";
                case IconKind.Close: return "M6,6 L18,18 M18,6 L6,18";
                case IconKind.Check: return "M4,12 L10,18 L20,6";
                case IconKind.Refresh: return "M20,12 A8,8 0 1,1 17.5,6.2 M20,4 V10 H14";
                default: return "M4,4 H20 V20 H4 Z";
            }
        }
    }
}
