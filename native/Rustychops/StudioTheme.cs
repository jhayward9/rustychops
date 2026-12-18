using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rustychops;

/// <summary>Shared dark studio palette, vector icon helpers, and WPF control templates matching the desktop practice lab design.</summary>
internal static class StudioTheme
{
    public static readonly Brush BgBase = Hex("#0B0D11");
    public static readonly Brush BgSidebar = Hex("#0E1117");
    public static readonly Brush BgPanel = Hex("#12161E");
    public static readonly Brush BgElevated = Hex("#181D27");
    public static readonly Brush BgHover = Hex("#1E2430");

    public static readonly Brush Accent = Hex("#C8E84E");
    public static readonly Brush AccentHover = Hex("#D6F269");
    public static readonly Brush AccentMuted = Hex("#24C8E84E");
    public static readonly Brush AccentBorder = Hex("#59C8E84E");

    public static readonly Brush BorderSubtle = Hex("#12FFFFFF");
    public static readonly Brush BorderStrong = Hex("#21FFFFFF");

    public static readonly Brush TextPrimary = Hex("#F3F5F8");
    public static readonly Brush TextSecondary = Hex("#CBD5E1");
    public static readonly Brush TextMuted = Hex("#94A3B8");
    public static readonly Brush TextDim = Hex("#64748B");

    public static readonly Brush Emerald = Hex("#34D399");
    public static readonly Brush EmeraldBg = Hex("#1A10B981");
    public static readonly Brush EmeraldBorder = Hex("#4010B981");

    public static readonly Brush Amber = Hex("#FBBF24");
    public static readonly Brush AmberBg = Hex("#1AF59E0B");
    public static readonly Brush AmberBorder = Hex("#73F59E0B");
    public static readonly Brush Rose = Hex("#FB7185");
    public static readonly Brush RoseBg = Hex("#1AFB7185");
    public static readonly Brush RoseBorder = Hex("#73FB7185");

    public static readonly Brush ScoreDarkBg = Hex("#131720");
    public static readonly Brush ScorePaperBg = Hex("#F6F3EB");

    public static readonly FontFamily SansFont = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas");

    public static SolidColorBrush Hex(string value)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;
        if (brush.CanFreeze) brush.Freeze();
        return brush;
    }

    public static ResourceDictionary CreateResources()
    {
        const string xaml = """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <SolidColorBrush x:Key="BgBaseBrush" Color="#0B0D11" />
                <SolidColorBrush x:Key="BgSidebarBrush" Color="#0E1117" />
                <SolidColorBrush x:Key="BgPanelBrush" Color="#12161E" />
                <SolidColorBrush x:Key="BgElevatedBrush" Color="#181D27" />
                <SolidColorBrush x:Key="BgHoverBrush" Color="#1E2430" />
                <SolidColorBrush x:Key="BgPressedBrush" Color="#262E3D" />
                <SolidColorBrush x:Key="AccentBrush" Color="#C8E84E" />
                <SolidColorBrush x:Key="AccentHoverBrush" Color="#D6F269" />
                <SolidColorBrush x:Key="AccentMutedBrush" Color="#24C8E84E" />
                <SolidColorBrush x:Key="AccentBorderBrush" Color="#59C8E84E" />
                <SolidColorBrush x:Key="BorderSubtleBrush" Color="#12FFFFFF" />
                <SolidColorBrush x:Key="BorderStrongBrush" Color="#21FFFFFF" />
                <SolidColorBrush x:Key="TextPrimaryBrush" Color="#F3F5F8" />
                <SolidColorBrush x:Key="TextSecondaryBrush" Color="#CBD5E1" />
                <SolidColorBrush x:Key="TextMutedBrush" Color="#94A3B8" />
                <SolidColorBrush x:Key="TextDimBrush" Color="#64748B" />

                <!-- Default rounded dark button (applies across all pages) -->
                <Style TargetType="Button">
                    <Setter Property="Background" Value="{StaticResource BgElevatedBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderStrongBrush}" />
                    <Setter Property="BorderThickness" Value="1" />
                    <Setter Property="Padding" Value="12,7" />
                    <Setter Property="Margin" Value="4,4" />
                    <Setter Property="FontSize" Value="12" />
                    <Setter Property="FontWeight" Value="Medium" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="HorizontalContentAlignment" Value="Center" />
                    <Setter Property="VerticalContentAlignment" Value="Center" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Button">
                                <Border x:Name="Bd"
                                        Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="{TemplateBinding BorderThickness}"
                                        CornerRadius="8"
                                        Padding="{TemplateBinding Padding}"
                                        SnapsToDevicePixels="True">
                                    <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                                      VerticalAlignment="{TemplateBinding VerticalContentAlignment}" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource BgHoverBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsPressed" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource BgPressedBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsEnabled" Value="False">
                                        <Setter Property="Opacity" Value="0.4" />
                                        <Setter Property="Cursor" Value="Arrow" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Accent primary CTA button -->
                <Style x:Key="AccentButton" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
                    <Setter Property="Background" Value="{StaticResource AccentBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource BgBaseBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource AccentBrush}" />
                    <Setter Property="FontWeight" Value="SemiBold" />
                    <Setter Property="Margin" Value="0" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Button">
                                <Border x:Name="Bd"
                                        Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="1"
                                        CornerRadius="8"
                                        Padding="{TemplateBinding Padding}"
                                        SnapsToDevicePixels="True">
                                    <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                                      VerticalAlignment="{TemplateBinding VerticalContentAlignment}" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentHoverBrush}" />
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentHoverBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsPressed" Value="True">
                                        <Setter TargetName="Bd" Property="Opacity" Value="0.9" />
                                    </Trigger>
                                    <Trigger Property="IsEnabled" Value="False">
                                        <Setter Property="Opacity" Value="0.42" />
                                        <Setter Property="Cursor" Value="Arrow" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Panel secondary button -->
                <Style x:Key="PanelButton" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
                    <Setter Property="Background" Value="{StaticResource BgPanelBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="Margin" Value="0" />
                    <Style.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter Property="Foreground" Value="White" />
                        </Trigger>
                    </Style.Triggers>
                </Style>

                <!-- Elevated compact button -->
                <Style x:Key="ElevatedButton" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
                    <Setter Property="Background" Value="{StaticResource BgElevatedBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="Margin" Value="0" />
                    <Style.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter Property="Foreground" Value="White" />
                        </Trigger>
                    </Style.Triggers>
                </Style>

                <!-- Ghost / borderless button -->
                <Style x:Key="GhostButton" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="BorderBrush" Value="Transparent" />
                    <Setter Property="Padding" Value="8,5" />
                    <Setter Property="Margin" Value="0" />
                    <Style.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter Property="Foreground" Value="White" />
                        </Trigger>
                    </Style.Triggers>
                </Style>

                <!-- Inline link button -->
                <Style x:Key="LinkButton" TargetType="Button">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="BorderThickness" Value="0" />
                    <Setter Property="Padding" Value="2,1" />
                    <Setter Property="Margin" Value="0" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Button">
                                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsEnabled" Value="False">
                                        <Setter Property="Opacity" Value="0.38" />
                                        <Setter Property="Cursor" Value="Arrow" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Sidebar nav item (inactive) -->
                <Style x:Key="NavButton" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}" />
                    <Setter Property="BorderBrush" Value="Transparent" />
                    <Setter Property="Padding" Value="11,8" />
                    <Setter Property="Margin" Value="0,1" />
                    <Setter Property="FontSize" Value="13" />
                    <Setter Property="HorizontalContentAlignment" Value="Stretch" />
                    <Style.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                            <Setter Property="Foreground" Value="White" />
                        </Trigger>
                    </Style.Triggers>
                </Style>

                <!-- Sidebar nav item (active) -->
                <Style x:Key="NavButtonActive" TargetType="Button" BasedOn="{StaticResource NavButton}">
                    <Setter Property="Background" Value="{StaticResource AccentMutedBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource AccentBorderBrush}" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Button">
                                <Border Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="1"
                                        CornerRadius="8"
                                        Padding="{TemplateBinding Padding}">
                                    <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                                      VerticalAlignment="Center" />
                                </Border>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Sidebar sub-nav item -->
                <Style x:Key="SubNavButton" TargetType="Button" BasedOn="{StaticResource NavButton}">
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="Padding" Value="10,6" />
                    <Setter Property="FontSize" Value="12" />
                </Style>

                <!-- Segmented control button -->
                <Style x:Key="SegmentButton" TargetType="Button" BasedOn="{StaticResource GhostButton}">
                    <Setter Property="Padding" Value="9,4" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                </Style>

                <Style x:Key="SegmentButtonActive" TargetType="Button" BasedOn="{StaticResource ElevatedButton}">
                    <Setter Property="Padding" Value="9,4" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="Foreground" Value="White" />
                    <Setter Property="BorderBrush" Value="Transparent" />
                </Style>

                <!-- Mode Toggle Chip (Loop / Metronome / Count-in) -->
                <Style x:Key="ModeChip" TargetType="ToggleButton">
                    <Setter Property="Background" Value="{StaticResource BgElevatedBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="BorderThickness" Value="1" />
                    <Setter Property="Padding" Value="11,6" />
                    <Setter Property="FontSize" Value="12" />
                    <Setter Property="FontWeight" Value="Medium" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="ToggleButton">
                                <Border x:Name="Bd"
                                        Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="1"
                                        CornerRadius="8"
                                        Padding="{TemplateBinding Padding}">
                                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter Property="Foreground" Value="White" />
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource BgHoverBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsChecked" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentMutedBrush}" />
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBorderBrush}" />
                                        <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Mixer Mute button -->
                <Style x:Key="MuteChip" TargetType="ToggleButton">
                    <Setter Property="Width" Value="28" />
                    <Setter Property="Height" Value="28" />
                    <Setter Property="Background" Value="{StaticResource BgBaseBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="FontWeight" Value="Bold" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="ToggleButton">
                                <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="6">
                                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter Property="Foreground" Value="White" />
                                    </Trigger>
                                    <Trigger Property="IsChecked" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="#33F59E0B" />
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="#99FBBF24" />
                                        <Setter Property="Foreground" Value="#FCD34D" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Mixer Solo button -->
                <Style x:Key="SoloChip" TargetType="ToggleButton">
                    <Setter Property="Width" Value="28" />
                    <Setter Property="Height" Value="28" />
                    <Setter Property="Background" Value="{StaticResource BgBaseBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="FontWeight" Value="Bold" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="ToggleButton">
                                <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="6">
                                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter Property="Foreground" Value="White" />
                                    </Trigger>
                                    <Trigger Property="IsChecked" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentMutedBrush}" />
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBorderBrush}" />
                                        <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Studio thin range slider -->
                <Style x:Key="StudioSlider" TargetType="Slider">
                    <Setter Property="Height" Value="18" />
                    <Setter Property="VerticalAlignment" Value="Center" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Slider">
                                <Grid VerticalAlignment="Center">
                                    <Border Height="4" CornerRadius="2" Background="#1FFFFFFF" VerticalAlignment="Center" />
                                    <Track x:Name="PART_Track">
                                        <Track.DecreaseRepeatButton>
                                            <RepeatButton Command="Slider.DecreaseLarge" Focusable="False">
                                                <RepeatButton.Template>
                                                    <ControlTemplate TargetType="RepeatButton">
                                                        <Border Height="4" CornerRadius="2,0,0,2" Background="#99C8E84E" VerticalAlignment="Center" />
                                                    </ControlTemplate>
                                                </RepeatButton.Template>
                                            </RepeatButton>
                                        </Track.DecreaseRepeatButton>
                                        <Track.IncreaseRepeatButton>
                                            <RepeatButton Command="Slider.IncreaseLarge" Focusable="False">
                                                <RepeatButton.Template>
                                                    <ControlTemplate TargetType="RepeatButton">
                                                        <Border Height="4" Background="Transparent" VerticalAlignment="Center" />
                                                    </ControlTemplate>
                                                </RepeatButton.Template>
                                            </RepeatButton>
                                        </Track.IncreaseRepeatButton>
                                        <Track.Thumb>
                                            <Thumb Width="14" Height="14">
                                                <Thumb.Template>
                                                    <ControlTemplate TargetType="Thumb">
                                                        <Ellipse x:Name="Knob" Width="14" Height="14" Fill="#F3F5F8" Stroke="#0B0D11" StrokeThickness="2" />
                                                        <ControlTemplate.Triggers>
                                                            <Trigger Property="IsMouseOver" Value="True">
                                                                <Setter TargetName="Knob" Property="Fill" Value="#C8E84E" />
                                                            </Trigger>
                                                            <Trigger Property="IsDragging" Value="True">
                                                                <Setter TargetName="Knob" Property="Fill" Value="#C8E84E" />
                                                            </Trigger>
                                                        </ControlTemplate.Triggers>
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

                <!-- Seamless sidebar Expander for Library -->
                <Style x:Key="SidebarExpander" TargetType="Expander">
                    <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}" />
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Margin" Value="0,1" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Expander">
                                <StackPanel>
                                    <Grid>
                                        <Grid.ColumnDefinitions>
                                            <ColumnDefinition Width="*" />
                                            <ColumnDefinition Width="Auto" />
                                        </Grid.ColumnDefinitions>
                                        <ContentPresenter ContentSource="Header" VerticalAlignment="Center" />
                                        <ToggleButton x:Name="ExpToggle" Grid.Column="1" Width="24" Height="28" Margin="-28,0,4,0"
                                                      IsChecked="{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"
                                                      Cursor="Hand" Background="Transparent" BorderThickness="0">
                                            <ToggleButton.Template>
                                                <ControlTemplate TargetType="ToggleButton">
                                                    <Border Background="Transparent" HorizontalAlignment="Center" VerticalAlignment="Center">
                                                        <Path x:Name="Chevron" Data="M 2 0 L 6 4 L 2 8" Stroke="#64748B" StrokeThickness="1.5"
                                                              StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" />
                                                    </Border>
                                                    <ControlTemplate.Triggers>
                                                        <Trigger Property="IsChecked" Value="True">
                                                            <Setter TargetName="Chevron" Property="Data" Value="M 0 2 L 4 6 L 8 2" />
                                                            <Setter TargetName="Chevron" Property="Stroke" Value="#CBD5E1" />
                                                        </Trigger>
                                                        <Trigger Property="IsMouseOver" Value="True">
                                                            <Setter TargetName="Chevron" Property="Stroke" Value="#FFFFFF" />
                                                        </Trigger>
                                                    </ControlTemplate.Triggers>
                                                </ControlTemplate>
                                            </ToggleButton.Template>
                                        </ToggleButton>
                                    </Grid>
                                    <ContentPresenter x:Name="ExpandSite" Visibility="Collapsed" Margin="0,2,0,2" />
                                </StackPanel>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsExpanded" Value="True">
                                        <Setter TargetName="ExpandSite" Property="Visibility" Value="Visible" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- ComboBox base style -->
                <Style TargetType="ComboBox">
                    <Setter Property="Foreground" Value="Black" />
                    <Setter Property="Padding" Value="8" />
                    <Setter Property="Margin" Value="4,6,4,12" />
                </Style>

                <!-- Dark studio TextBox -->
                <Style x:Key="DarkTextBox" TargetType="TextBox">
                    <Setter Property="Background" Value="{StaticResource BgBaseBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
                    <Setter Property="CaretBrush" Value="{StaticResource AccentBrush}" />
                    <Setter Property="SelectionBrush" Value="#55C8E84E" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderStrongBrush}" />
                    <Setter Property="BorderThickness" Value="1" />
                    <Setter Property="Padding" Value="8,5" />
                    <Setter Property="FontSize" Value="12" />
                    <Setter Property="VerticalContentAlignment" Value="Center" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="TextBox">
                                <Border x:Name="Bd"
                                        Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="{TemplateBinding BorderThickness}"
                                        CornerRadius="6"
                                        SnapsToDevicePixels="True">
                                    <ScrollViewer x:Name="PART_ContentHost" Margin="0" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsFocused" Value="True">
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBorderBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsEnabled" Value="False">
                                        <Setter Property="Opacity" Value="0.45" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Dark studio ComboBox -->
                <Style x:Key="DarkComboBox" TargetType="ComboBox">
                    <Setter Property="Background" Value="{StaticResource BgBaseBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderStrongBrush}" />
                    <Setter Property="BorderThickness" Value="1" />
                    <Setter Property="Padding" Value="8,5" />
                    <Setter Property="FontSize" Value="12" />
                    <Setter Property="Margin" Value="0" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="ItemContainerStyle">
                        <Setter.Value>
                            <Style TargetType="ComboBoxItem">
                                <Setter Property="Background" Value="{StaticResource BgElevatedBrush}" />
                                <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
                                <Setter Property="Padding" Value="8,5" />
                                <Setter Property="Cursor" Value="Hand" />
                                <Setter Property="Template">
                                    <Setter.Value>
                                        <ControlTemplate TargetType="ComboBoxItem">
                                            <Border x:Name="Bd" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}">
                                                <ContentPresenter />
                                            </Border>
                                            <ControlTemplate.Triggers>
                                                <Trigger Property="IsHighlighted" Value="True">
                                                    <Setter TargetName="Bd" Property="Background" Value="{StaticResource BgHoverBrush}" />
                                                    <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                                </Trigger>
                                                <Trigger Property="IsSelected" Value="True">
                                                    <Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentMutedBrush}" />
                                                    <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                                </Trigger>
                                            </ControlTemplate.Triggers>
                                        </ControlTemplate>
                                    </Setter.Value>
                                </Setter>
                            </Style>
                        </Setter.Value>
                    </Setter>
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="ComboBox">
                                <Grid>
                                    <ToggleButton x:Name="ToggleButton"
                                                  Focusable="False"
                                                  IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"
                                                  ClickMode="Press">
                                        <ToggleButton.Template>
                                            <ControlTemplate TargetType="ToggleButton">
                                                <Border x:Name="Bd"
                                                        Background="{StaticResource BgBaseBrush}"
                                                        BorderBrush="{StaticResource BorderStrongBrush}"
                                                        BorderThickness="1"
                                                        CornerRadius="6">
                                                    <Grid>
                                                        <Grid.ColumnDefinitions>
                                                            <ColumnDefinition Width="*" />
                                                            <ColumnDefinition Width="24" />
                                                        </Grid.ColumnDefinitions>
                                                        <Path Grid.Column="1" Data="M 0 0 L 4 4 L 8 0" Stroke="#94A3B8" StrokeThickness="1.6"
                                                              StrokeStartLineCap="Round" StrokeEndLineCap="Round"
                                                              HorizontalAlignment="Center" VerticalAlignment="Center" />
                                                    </Grid>
                                                </Border>
                                                <ControlTemplate.Triggers>
                                                    <Trigger Property="IsMouseOver" Value="True">
                                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBorderBrush}" />
                                                    </Trigger>
                                                </ControlTemplate.Triggers>
                                            </ControlTemplate>
                                        </ToggleButton.Template>
                                    </ToggleButton>
                                    <ContentPresenter x:Name="ContentSite"
                                                      IsHitTestVisible="False"
                                                      Content="{TemplateBinding SelectionBoxItem}"
                                                      ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                                                      Margin="8,4,24,4"
                                                      VerticalAlignment="Center"
                                                      HorizontalAlignment="Left" />
                                    <Popup x:Name="Popup"
                                           Placement="Bottom"
                                           IsOpen="{TemplateBinding IsDropDownOpen}"
                                           AllowsTransparency="True"
                                           Focusable="False"
                                           PopupAnimation="Fade">
                                        <Border Background="{StaticResource BgElevatedBrush}"
                                                BorderBrush="{StaticResource BorderStrongBrush}"
                                                BorderThickness="1"
                                                CornerRadius="6"
                                                MinWidth="{TemplateBinding ActualWidth}"
                                                MaxHeight="280"
                                                Margin="0,2,0,0">
                                            <ScrollViewer SnapsToDevicePixels="True" VerticalScrollBarVisibility="Auto">
                                                <StackPanel IsItemsHost="True" />
                                            </ScrollViewer>
                                        </Border>
                                    </Popup>
                                </Grid>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Dark studio Inspector TabControl -->
                <Style x:Key="DarkTabControl" TargetType="TabControl">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="BorderThickness" Value="0" />
                    <Setter Property="Padding" Value="0" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="TabControl">
                                <Grid>
                                    <Grid.RowDefinitions>
                                        <RowDefinition Height="Auto" />
                                        <RowDefinition Height="*" />
                                    </Grid.RowDefinitions>
                                    <Border BorderBrush="{StaticResource BorderSubtleBrush}" BorderThickness="0,0,0,1" Margin="0,0,0,6">
                                        <UniformGrid Rows="1" IsItemsHost="True" />
                                    </Border>
                                    <ContentPresenter x:Name="PART_SelectedContentHost" Grid.Row="1" ContentSource="SelectedContent" />
                                </Grid>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <Style x:Key="DarkTabItem" TargetType="TabItem">
                    <Setter Property="Foreground" Value="{StaticResource TextMutedBrush}" />
                    <Setter Property="FontSize" Value="12" />
                    <Setter Property="FontWeight" Value="SemiBold" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="TabItem">
                                <Border x:Name="Bd" Background="Transparent" BorderBrush="Transparent" BorderThickness="0,0,0,2" Padding="8,7,8,7">
                                    <ContentPresenter ContentSource="Header" HorizontalAlignment="Center" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter Property="Foreground" Value="{StaticResource TextPrimaryBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsSelected" Value="True">
                                        <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBrush}" />
                                        <Setter TargetName="Bd" Property="Background" Value="#14C8E84E" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Edition Palette Toggle Button -->
                <Style x:Key="PaletteToggle" TargetType="ToggleButton">
                    <Setter Property="Background" Value="{StaticResource BgElevatedBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="BorderThickness" Value="1" />
                    <Setter Property="Height" Value="28" />
                    <Setter Property="MinWidth" Value="30" />
                    <Setter Property="Padding" Value="4,2" />
                    <Setter Property="Margin" Value="2" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="FontWeight" Value="SemiBold" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Focusable" Value="False" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="ToggleButton">
                                <Border x:Name="Bd"
                                        Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="1"
                                        CornerRadius="5"
                                        Padding="{TemplateBinding Padding}">
                                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource BgHoverBrush}" />
                                        <Setter Property="Foreground" Value="White" />
                                    </Trigger>
                                    <Trigger Property="IsChecked" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentMutedBrush}" />
                                        <Setter TargetName="Bd" Property="BorderBrush" Value="{StaticResource AccentBorderBrush}" />
                                        <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsEnabled" Value="False">
                                        <Setter Property="Opacity" Value="0.35" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Edition Palette Action Button -->
                <Style x:Key="PaletteAction" TargetType="Button">
                    <Setter Property="Background" Value="{StaticResource BgElevatedBrush}" />
                    <Setter Property="Foreground" Value="{StaticResource TextSecondaryBrush}" />
                    <Setter Property="BorderBrush" Value="{StaticResource BorderSubtleBrush}" />
                    <Setter Property="BorderThickness" Value="1" />
                    <Setter Property="Height" Value="28" />
                    <Setter Property="MinWidth" Value="30" />
                    <Setter Property="Padding" Value="4,2" />
                    <Setter Property="Margin" Value="2" />
                    <Setter Property="FontSize" Value="11" />
                    <Setter Property="FontWeight" Value="SemiBold" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Focusable" Value="False" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="Button">
                                <Border x:Name="Bd"
                                        Background="{TemplateBinding Background}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="1"
                                        CornerRadius="5"
                                        Padding="{TemplateBinding Padding}">
                                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource BgHoverBrush}" />
                                        <Setter Property="Foreground" Value="White" />
                                    </Trigger>
                                    <Trigger Property="IsPressed" Value="True">
                                        <Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentMutedBrush}" />
                                        <Setter Property="Foreground" Value="{StaticResource AccentBrush}" />
                                    </Trigger>
                                    <Trigger Property="IsEnabled" Value="False">
                                        <Setter Property="Opacity" Value="0.35" />
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>

                <!-- Compact Toolbar Toggle -->
                <Style x:Key="ToolChip" TargetType="ToggleButton" BasedOn="{StaticResource PaletteToggle}">
                    <Setter Property="Height" Value="28" />
                    <Setter Property="Padding" Value="8,3" />
                    <Setter Property="Margin" Value="2,0" />
                </Style>

                <!-- Subtle dark scrollbar -->
                <Style TargetType="ScrollBar">
                    <Setter Property="Width" Value="7" />
                    <Setter Property="MinWidth" Value="7" />
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Template">
                        <Setter.Value>
                            <ControlTemplate TargetType="ScrollBar">
                                <Track x:Name="PART_Track" IsDirectionReversed="True">
                                    <Track.Thumb>
                                        <Thumb>
                                            <Thumb.Template>
                                                <ControlTemplate TargetType="Thumb">
                                                    <Border x:Name="ThumbBd" CornerRadius="4" Background="#1FFFFFFF" Margin="1,2" />
                                                    <ControlTemplate.Triggers>
                                                        <Trigger Property="IsMouseOver" Value="True">
                                                            <Setter TargetName="ThumbBd" Property="Background" Value="#38FFFFFF" />
                                                        </Trigger>
                                                    </ControlTemplate.Triggers>
                                                </ControlTemplate>
                                            </Thumb.Template>
                                        </Thumb>
                                    </Track.Thumb>
                                </Track>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                    <Style.Triggers>
                        <Trigger Property="Orientation" Value="Horizontal">
                            <Setter Property="Width" Value="Auto" />
                            <Setter Property="Height" Value="7" />
                            <Setter Property="MinHeight" Value="7" />
                            <Setter Property="Template">
                                <Setter.Value>
                                    <ControlTemplate TargetType="ScrollBar">
                                        <Track x:Name="PART_Track" IsDirectionReversed="False">
                                            <Track.Thumb>
                                                <Thumb>
                                                    <Thumb.Template>
                                                        <ControlTemplate TargetType="Thumb">
                                                            <Border x:Name="ThumbBd" CornerRadius="4" Background="#1FFFFFFF" Margin="2,1" />
                                                            <ControlTemplate.Triggers>
                                                                <Trigger Property="IsMouseOver" Value="True">
                                                                    <Setter TargetName="ThumbBd" Property="Background" Value="#38FFFFFF" />
                                                                </Trigger>
                                                            </ControlTemplate.Triggers>
                                                        </ControlTemplate>
                                                    </Thumb.Template>
                                                </Thumb>
                                            </Track.Thumb>
                                        </Track>
                                    </ControlTemplate>
                                </Setter.Value>
                            </Setter>
                        </Trigger>
                    </Style.Triggers>
                </Style>
            </ResourceDictionary>
            """;
        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    /// <summary>Creates a crisp Lucide-compatible vector icon (24x24 viewBox) scaled to the requested size.</summary>
    public static Viewbox Icon(string pathData, double size = 15, Brush? stroke = null, double thickness = 1.9, bool filled = false)
    {
        var geometry = Geometry.Parse(pathData);
        var path = new Path
        {
            Data = geometry,
            Stroke = filled ? null : (stroke ?? TextSecondary),
            Fill = filled ? (stroke ?? TextSecondary) : null,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = canvas,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Stretch = Stretch.Uniform
        };
    }

    /// <summary>Creates an icon bound to the parent control's Foreground brush so hover/active states recolor automatically.</summary>
    public static Viewbox InheritIcon(string pathData, double size = 15, double thickness = 1.9, bool filled = false)
    {
        var path = new Path
        {
            Data = Geometry.Parse(pathData),
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        var binding = new System.Windows.Data.Binding("Foreground")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Control), 1)
        };
        path.SetBinding(filled ? Shape.FillProperty : Shape.StrokeProperty, binding);
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = canvas,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Stretch = Stretch.Uniform
        };
    }

    // Crisp 24x24 Lucide vector paths
    public static class Icons
    {
        public const string BrandNote = "M9 18V5l12-2v13 M6 18m-3 0a3 3 0 1 0 6 0a3 3 0 1 0 -6 0 M18 16m-3 0a3 3 0 1 0 6 0a3 3 0 1 0 -6 0";
        public const string Music = "M9 18V5l12-2v13 M6 18m-3 0a3 3 0 1 0 6 0a3 3 0 1 0 -6 0 M18 16m-3 0a3 3 0 1 0 6 0a3 3 0 1 0 -6 0";
        public const string Library = "M16 6l4 14 M12 6v14 M8 8v12 M4 4v16";
        public const string GraduationCap = "M22 10v6 M2 10l10-5 10 5-10 5z M6 12v5c3 3 9 3 12 0v-5";
        public const string User = "M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2 M12 7m-4 0a4 4 0 1 0 8 0a4 4 0 1 0 -8 0";
        public const string Sliders = "M21 4h-7 M10 4H3 M21 12h-9 M8 12H3 M21 20h-5 M12 20H3 M14 2v4 M8 10v4 M16 18v4";
        public const string ShieldCheck = "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10 M9 12l2 2 4-4";
        public const string PanelClose = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M9 3v18 M16 15l-3-3 3-3";
        public const string PanelOpen = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M9 3v18 M14 9l3 3-3 3";
        public const string Keyboard = "M10 8h.01 M12 12h.01 M14 8h.01 M16 12h.01 M18 8h.01 M6 8h.01 M7 16h10 M8 12h.01 M2 6a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2z";
        public const string FolderOpen = "M6 14l1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2";
        public const string FileMusic = "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M11 18a2 2 0 1 0 0-4 2 2 0 0 0 0 4z M13 16V11l3-1";
        public const string BookmarkPlus = "M19 21l-7-4-7 4V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2z M12 7v6 M9 10h6";
        public const string Moon = "M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9z";
        public const string Sun = "M12 12m-4 0a4 4 0 1 0 8 0a4 4 0 1 0 -8 0 M12 2v2 M12 20v2 M4.93 4.93l1.41 1.41 M17.66 17.66l1.41 1.41 M2 12h2 M20 12h2 M6.34 17.66l-1.41 1.41 M19.07 4.93l-1.41 1.41";
        public const string Minus = "M5 12h14";
        public const string Plus = "M5 12h14 M12 5v14";
        public const string SkipBack = "M19 20L9 12l10-8v16z M5 19V5";
        public const string Square = "M5 5h14v14H5z";
        public const string Play = "M6 4l14 8-14 8z";
        public const string Pause = "M6 4h4v16H6z M14 4h4v16h-4z";
        public const string Repeat = "M17 2l4 4-4 4 M3 11V9a4 4 0 0 1 4-4h14 M7 22l-4-4 4-4 M21 13v2a4 4 0 0 1-4 4H3";
        public const string Timer = "M10 2h4 M12 14l3-3 M12 14m-8 0a8 8 0 1 0 16 0a8 8 0 1 0 -16 0";
        public const string Hash = "M4 9h16 M4 15h16 M10 3L8 21 M16 3l-2 18";
        public const string Waveform = "M2 10v4 M6 6v12 M10 3v18 M14 8v8 M18 5v14 M22 10v4";
        public const string Volume2 = "M11 5L6 9H2v6h4l5 4V5z M15.54 8.46a5 5 0 0 1 0 7.07 M19.07 4.93a10 10 0 0 1 0 14.14";
        public const string VolumeX = "M11 5L6 9H2v6h4l5 4V5z M22 9l-6 6 M16 9l6 6";
        public const string Trash = "M3 6h18 M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6 M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2";
        public const string Gauge = "M12 14l4-4 M3.34 19a10 10 0 1 1 17.32 0";
        public const string Close = "M18 6L6 18 M6 6l12 12";
        public const string Undo = "M3 7v6h6 M21 17a9 9 0 0 0-9-9 9 9 0 0 0-6 2.3L3 13";
        public const string Redo = "M21 7v6h-6 M3 17a9 9 0 0 1 9-9 9 9 0 0 1 6 2.3L21 13";
        public const string Save = "M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8";
        public const string Download = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3";
        public const string Search = "M11 11m-8 0a8 8 0 1 0 16 0a8 8 0 1 0 -16 0 M21 21l-4.3-4.3";
        public const string SidebarLeft = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M9 3v18";
        public const string SidebarRight = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M15 3v18";
        public const string BottomPanel = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M3 15h18";
        public const string Fretboard = "M2 7h20 M2 10.3h20 M2 13.7h20 M2 17h20 M6 6v12 M11 6v12 M16 6v12 M20 6v12";
        public const string Columns = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M12 3v18";
        public const string Copy = "M9 9h11a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H9a2 2 0 0 1-2-2V11a2 2 0 0 1 2-2z M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1";
        public const string Eye = "M2 12s3-7 10-7 10 7 10 7-3 7-10 7-10-7-10-7z M12 12m-3 0a3 3 0 1 0 6 0a3 3 0 1 0 -6 0";
        public const string Guitar = "M14.5 9.5L19 5l2-2 1 1-2 2-1 1-4.5 4.5c1.5 2 1 5-1 7s-5 2.5-7 1l-2-2c-1.5-2-1-5 1-7s5-2.5 7-1z M9.5 14.5m-1.7 0a1.7 1.7 0 1 0 3.4 0a1.7 1.7 0 1 0 -3.4 0 M6.8 16.2l1 1";
        public const string Pencil = "M17 3a2.85 2.83 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5Z M15 5l4 4";
        public const string Clock = "M12 6v6l4 2 M12 12m-10 0a10 10 0 1 0 20 0a10 10 0 1 0 -20 0";
        public const string RotateCcw = "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5";
        public const string Award = "M12 8m-6 0a6 6 0 1 0 12 0a6 6 0 1 0 -12 0 M15.48 12.89L17 22l-5-3-5 3 1.52-9.11";
        public const string Check = "M20 6L9 17l-5-5";
        public const string ChevronDown = "M6 9l6 6 6-6";
        public const string ChevronRight = "M9 18l6-6-6-6";
        public const string Zap = "M13 2L3 14h9l-1 8 10-12h-9l1-8z";
        public const string Activity = "M22 12h-4l-3 9L9 3l-3 9H2";
        public const string Compass = "M12 12m-10 0a10 10 0 1 0 20 0a10 10 0 1 0 -20 0 M16.24 7.76l-2.12 6.36-6.36 2.12 2.12-6.36 6.36-2.12z";
        public const string Layers = "M12 2L2 7l10 5 10-5-10-5z M2 17l10 5 10-5 M2 12l10 5 10-5";
        public const string Trophy = "M6 9H4.5a2.5 2.5 0 0 1 0-5H6 M18 9h1.5a2.5 2.5 0 0 0 0-5H18 M4 22h16 M10 14.66V17c0 .55-.47.98-.97 1.21C7.85 18.75 7 20.24 7 22 M14 14.66V17c0 .55.47.98.97 1.21C16.15 18.75 17 20.24 17 22 M18 2H6v7a6 6 0 0 0 12 0V2z";
        public const string BookOpen = "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z";
    }
}
