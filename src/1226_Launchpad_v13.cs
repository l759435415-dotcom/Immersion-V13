using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Immersion {
    internal sealed partial class Launchpad : Window {
        readonly DockWindow dock;
        readonly Library data;
        readonly Action save;
        readonly Action<string> notify;
        readonly LaunchIcons icons;
        readonly LaunchIndex index=new LaunchIndex();
        readonly List<string> files=new List<string>();
        readonly bool test;
        bool closed,picking,loading;
        int unavailable;
        internal readonly Grid Surface=new Grid{Width=900,Height=540};
        internal readonly TextBox Query=new TextBox();
        internal UniformGrid Entries=new UniformGrid{Columns=7,Rows=3};
        internal readonly Button Prev,Next;
        readonly TextBlock counter=UI.T("",13,"#E0E9FF",true);
        readonly TextBlock notice=UI.T("",15,"#F0F5FF");
        readonly TextBlock hint=UI.T("搜索桌面项目",14,"#DBE8FC");
        internal string TestOpened;

        internal Launchpad(DockWindow parent,Library library,Action saveLibrary,List<string> testFiles,Action<string> message){
            dock=parent;icons=parent.Shortcuts;data=library;save=saveLibrary;notify=message;
            test=testFiles!=null;Owner=parent;Title="Immersion · 启动台";
            WindowStartupLocation=WindowStartupLocation.Manual;
            Topmost=true;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
            FontFamily=new FontFamily("Microsoft YaHei UI");
            ShowActivated=!test;
            Rect work=SystemParameters.WorkArea;
            double scale=test?1:Math.Min(1,Math.Min((work.Width-28)/900,(work.Height-115)/540));
            double w=900*scale,h=540*scale;
            double x=test?dock.Left+(dock.ActualWidth-w)*.5:Math.Max(work.Left+8,Math.Min(work.Right-w-8,dock.Left+(dock.ActualWidth-w)*.5));
            double above=dock.Top+10-h;
            double below=dock.Top+dock.ActualHeight+1;
            double y=test || above>=work.Top+6?above:below+h<work.Bottom-6?below:work.Top+(work.Height-h)/2;
            PrepareMotion(new Rect(x,y,w,h));
            Surface.Children.Add(ClearGlass.Frame(32));
            var header=new Grid{Width=690,Height=40,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,24,0,0)};
            var search=new Grid();
            var lens=new System.Windows.Shapes.Path{Data=Geometry.Parse("M9 2 A7 7 0 1 0 9.01 2 M14 14 L20 20"),
                Stroke=Brushes.White,StrokeThickness=1.6,Width=22,Height=22,
                HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(14,0,0,0),IsHitTestVisible=false};
            search.Children.Add(lens);UI.Space(hint,43);hint.IsHitTestVisible=false;search.Children.Add(hint);
            Query.Background=Brushes.Transparent;Query.Foreground=Brushes.White;Query.CaretBrush=Brushes.White;
            Query.BorderThickness=new Thickness(0);Query.MaxLength=180;Query.FontSize=14;
            Query.VerticalContentAlignment=VerticalAlignment.Center;UI.Space(Query,41,0,40);search.Children.Add(Query);
            var clear=UI.Btn("×",delegate{Query.Clear();Query.Focus();},false,28);
            clear.Height=27;clear.FontSize=17;clear.ToolTip="清空搜索";clear.Visibility=Visibility.Collapsed;
            clear.HorizontalAlignment=HorizontalAlignment.Right;UI.Space(clear,0,0,7);search.Children.Add(clear);
            clear.Background=Brushes.Transparent;
            search.Effect=ClearGlass.TextContrast();
            var field=ClearGlass.Frame(20,search);field.Margin=new Thickness(0,0,53,0);
            header.Children.Add(field);
            field.MouseLeftButtonDown+=delegate{Query.Focus();};
            var add=UI.Btn("＋",Add,false,40);add.Height=40;add.FontSize=22;add.Background=Brushes.Transparent;
            var plus=UI.T("＋",22,"#FFFFFF",true);plus.Effect=ClearGlass.TextContrast();
            plus.HorizontalAlignment=HorizontalAlignment.Center;
            var addFrame=ClearGlass.Frame(20,plus);addFrame.Width=addFrame.Height=40;
            add.Content=addFrame;
            System.Windows.Automation.AutomationProperties.SetName(add,"添加本地应用或快捷方式");
            add.ToolTip="添加本地应用或快捷方式";add.HorizontalAlignment=HorizontalAlignment.Right;
            header.Children.Add(add);Surface.Children.Add(header);
            PreparePages();
            notice.Effect=ClearGlass.TextContrast();
            notice.HorizontalAlignment=HorizontalAlignment.Center;Surface.Children.Add(notice);
            var foot=UI.Row();foot.VerticalAlignment=VerticalAlignment.Bottom;foot.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Space(foot,0,0,0,16);
            Prev=UI.Btn("‹",delegate{Turn(-1);},false,34);
            Next=UI.Btn("›",delegate{Turn(1);},false,34);
            Prev.ToolTip="上一页";Next.ToolTip="下一页";
            Prev.FontSize=Next.FontSize=23;Prev.Height=Next.Height=32;
            Prev.Background=Next.Background=Brushes.Transparent;
            counter.TextAlignment=TextAlignment.Center;counter.Width=68;
            foot.Children.Add(Prev);foot.Children.Add(counter);foot.Children.Add(Next);
            foot.Effect=ClearGlass.TextContrast();Surface.Children.Add(foot);
            Query.TextChanged+=delegate{
                clear.Visibility=Query.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
                hint.Visibility=Query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                Filter();
            };
            Query.KeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.Enter && index.Visible.Count>0 && !shrinking){e.Handled=true;Open(index.Visible[0]);}
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.Escape){e.Handled=true;Dismiss();}
                else if(e.Key==Key.PageDown || e.Key==Key.PageUp){Turn(e.Key==Key.PageDown?1:-1);e.Handled=true;}
            };
            PreviewMouseWheel+=delegate(object s,MouseWheelEventArgs e){Turn(e.Delta<0?1:-1);e.Handled=true;};
            Closed+=delegate{closed=true;motionRun++;ResetPages();if(!test){icons.Changed-=SyncDesktop;icons.Show(null);}};
            Deactivated+=delegate{
                if(test || picking || closed)return;
                Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
                    if(!closed && !picking && !IsActive && !dock.Finder.IsMouseOver)Dismiss();
                }));
            };
            if(test){files.AddRange(testFiles);Filter();}
            else {
                icons.Changed+=SyncDesktop;
                SyncDesktop();
                Loaded+=delegate{Query.Focus();Keyboard.Focus(Query);if(!loading)icons.Refresh();};
            }
        }
        void SyncDesktop(){
            if(closed)return;
            loading=icons.Files==null;
            unavailable=icons.Unavailable;
            int page=index.Page;
            files.Clear();
            if(!loading)files.AddRange(icons.Files);
            ResetPages();
            index.Reset(files,Query.Text);
            index.Move(page);
            RenderPage();
        }
        void Filter(){
            ResetPages();
            index.Reset(files,Query.Text);
            RenderPage();
        }
        void RenderPage(){
            Entries.Children.Clear();
            var pending=new Dictionary<string,Action<BitmapSource>>(StringComparer.OrdinalIgnoreCase);
            var visible=index.Visible;
            for(int i=0;i<visible.Count;i++){
                string file=visible[i];string name=Path.GetFileNameWithoutExtension(file);
                var tile=UI.Btn("",delegate{Open(file);},false,110);tile.Height=111;
                tile.ToolTip=file;tile.Background=Brushes.Transparent;
                ToolTipService.SetInitialShowDelay(tile,450);
                var stack=new StackPanel{Width=106};
                var icon=new Grid{Width=52,Height=52};
                icon.Effect=new DropShadowEffect{ShadowDepth=3,BlurRadius=8,Opacity=.27};
                Action<BitmapSource> show=delegate(BitmapSource source){
                    var image=new Image{Source=source,Stretch=Stretch.Uniform};
                    RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                    icon.Children.Clear();icon.Children.Add(image);
                };
                var ready=test?null:icons.Get(file);
                if(ready!=null)show(ready);
                else{
                    icon.Children.Add(Badge(name,files.IndexOf(file)));
                    if(!test)pending[file]=show;
                }
                stack.Children.Add(icon);
                var caption=UI.T(name,12.5,"#FFFFFF");
                caption.TextAlignment=TextAlignment.Center;
                caption.Effect=ClearGlass.TextContrast();
                UI.Space(caption,1,10,1);stack.Children.Add(caption);tile.Content=stack;
                var scale=new ScaleTransform(1,1);icon.RenderTransformOrigin=new Point(.5,.5);icon.RenderTransform=scale;
                Action<double> grow=delegate(double v){
                    var a=new DoubleAnimation(v,TimeSpan.FromMilliseconds(120)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,a);scale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
                };
                tile.MouseEnter+=delegate{tile.Background=UI.B("#29FFFFFF");grow(1.09);};
                tile.MouseLeave+=delegate{tile.Background=Brushes.Transparent;grow(1);};
                if(data.Apps.Contains(file,StringComparer.OrdinalIgnoreCase)){
                    var menu=new ContextMenu();
                    var remove=new MenuItem{Header="从启动台移出，保留原文件"};
                    remove.Click+=delegate{
                        data.Apps.RemoveAll(p=>String.Equals(p,file,StringComparison.OrdinalIgnoreCase));
                        files.Remove(file);save();Filter();icons.Refresh();
                    };
                    menu.Items.Add(remove);tile.ContextMenu=menu;
                }
                Entries.Children.Add(tile);
            }
            if(!test)icons.Show(pending);
            notice.Text=loading?"正在读取桌面快捷方式…":Query.Text.Trim().Length>0?"没有找到匹配项":
                unavailable>0?"部分桌面目录无法读取":"桌面上还没有快捷方式";
            notice.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
            counter.Text=(index.Page+1)+"  /  "+index.Pages;
            counter.ToolTip=unavailable>0?"部分桌面目录无法读取":files.Count+" 个项目";
            Prev.IsEnabled=index.Page>0;Next.IsEnabled=index.Page+1<index.Pages;
            Prev.Opacity=Prev.IsEnabled?1:.34;Next.Opacity=Next.IsEnabled?1:.34;
        }
        FrameworkElement Badge(string name,int slot){
            string[] colors={"#438BF0","#995ADF","#34A878","#E68141","#3654AD","#E95480","#108FAF"};
            var label=UI.T(String.IsNullOrEmpty(name)?"↗":name.Substring(0,1),23,"#FFFFFF",true);
            if(test){
                string[] symbols={"\uE8B7","\uE77B","\uE790","\uE714","\uE768","\uE7C3","\uE715",
                    "\uE787","\uE9D2","\uE713","\uE774","\uE8A5","\uE7F4","\uE91B",
                    "\uE8D6","\uE710","\uE7AD","\uE9F9","\uE7F8","\uE80F","\uE74E"};
                label.Text=symbols[slot%symbols.Length];label.FontFamily=new FontFamily("Segoe MDL2 Assets");
            }
            label.HorizontalAlignment=HorizontalAlignment.Center;
            var badge=UI.Box("#00000000",13,label);
            badge.Background=new LinearGradientBrush(UI.B(colors[slot%7]).Color,UI.B(colors[(slot+4)%7]).Color,65);
            badge.BorderBrush=UI.B("#63E3F1FF");badge.BorderThickness=new Thickness(.8);
            return badge;
        }
        void Add(){
            if(test || closed)return;
            var pick=new OpenFileDialog{Title="添加应用或快捷方式",Filter="应用和快捷方式|*.exe;*.lnk;*.url;*.appref-ms",
                Multiselect=true,DereferenceLinks=false};
            picking=true;
            try{
                if(pick.ShowDialog(this)==true){
                    foreach(string path in pick.FileNames){
                        if(!Library.ValidApp(path) || files.Contains(path,StringComparer.OrdinalIgnoreCase))continue;
                        data.Apps.Add(path);files.Add(path);
                    }
                    save();Query.Clear();Filter();
                    if(index.Move(index.Pages))RenderPage();icons.Refresh();
                }
            }finally{picking=false;Activate();Query.Focus();}
        }
        void Open(string file){
            if(closed || shrinking)return;
            if(test){TestOpened=file;Dismiss();return;}
            try{
                Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
                if(!closed)Dismiss();
            }catch(Exception){
                notify("无法打开所选快捷方式，请检查原文件。");
                picking=true;
                try{MessageBox.Show(this,"无法打开所选快捷方式，请检查原文件。","Immersion");}
                finally{picking=false;}
            }
        }
    }
}
