using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace Immersion {
    internal partial class Main {
        bool ContinuousGallery {get{return page==1 && (filter=="全部" || filter=="Wallpaper Engine" || filter=="收藏" || filter=="视频");}}

        // Keep the standard ScrollViewer and Track for wheel, page clicks and thumb dragging.
        // Shared by the app's vertical scrollbars, including controls in popup windows.
        static ControlTemplate galleryBar;
        static void InstallScrollStyle(){
            if(galleryBar==null)galleryBar=(ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type ScrollBar}'>
  <ControlTemplate.Resources>
    <ControlTemplate x:Key='PageArea' TargetType='{x:Type RepeatButton}'>
      <Border Background='Transparent'/>
    </ControlTemplate>
  </ControlTemplate.Resources>
  <Grid Background='Transparent' Margin='0,8,0,12'>
    <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
      <Track.DecreaseRepeatButton>
        <RepeatButton Command='ScrollBar.PageUpCommand' Template='{StaticResource PageArea}' Focusable='False'/>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb Cursor='Hand' Focusable='False'>
          <Thumb.Template>
            <ControlTemplate TargetType='{x:Type Thumb}'>
              <Grid Background='Transparent'>
                <Border x:Name='Pill' Width='8' CornerRadius='4' Background='#69E3EEFF'
                        BorderThickness='1' BorderBrush='#70FFFFFF'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'>
                  <Setter TargetName='Pill' Property='Background' Value='#A4EDF5FF'/>
                </Trigger>
                <Trigger Property='IsDragging' Value='True'>
                  <Setter TargetName='Pill' Property='Background' Value='#D3F3FAFF'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command='ScrollBar.PageDownCommand' Template='{StaticResource PageArea}' Focusable='False'/>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
</ControlTemplate>");
            var style=new Style(typeof(ScrollBar));
            var vertical=new Trigger{Property=ScrollBar.OrientationProperty,Value=Orientation.Vertical};
            vertical.Setters.Add(new Setter(ScrollBar.WidthProperty,16.0));
            vertical.Setters.Add(new Setter(ScrollBar.BackgroundProperty,System.Windows.Media.Brushes.Transparent));
            vertical.Setters.Add(new Setter(ScrollBar.TemplateProperty,galleryBar));
            style.Triggers.Add(vertical);
            Application.Current.Resources[typeof(ScrollBar)]=style;
        }
    }
}
