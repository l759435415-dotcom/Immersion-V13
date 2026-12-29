using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SliderTrack=System.Windows.Controls.Primitives.Track;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Threading.Tasks;
using System.Windows.Shapes;

namespace Immersion {
    internal sealed class ControlCenter : Window {
        readonly DockWindow dock;
        readonly bool testing;
        internal readonly Grid Face=new Grid{Width=374,Height=382};
        readonly DispatcherTimer refresh=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
        readonly Stopwatch life=Stopwatch.StartNew();
        internal readonly Button[] Tiles=new Button[4];
        readonly Border[] cards=new Border[4];
        readonly TextBlock[] states=new TextBlock[4];
        readonly TextBlock wifiName=UI.T("",11.5,"#FFFFFF");
        readonly bool?[] last=new bool?[4];
        readonly bool[] busy=new bool[4];
        static readonly string[] labels={"Wi-Fi","蓝牙","移动热点","飞行模式"};
        static readonly string[] links={"network-wifi","bluetooth","network-mobilehotspot","network-airplanemode"};
        internal readonly Slider[] Sliders=new Slider[2];
        readonly TextBlock[] percent=new TextBlock[2];
        readonly Button[] devices=new Button[2],levelIcons=new Button[2];
        readonly TextBlock[] deviceNames=new TextBlock[2];
        readonly TextBlock battery=UI.T("",12,"#F8FAFF");
        readonly TextBlock speaker=Symbol("\uE767",17);
        readonly TextBlock warning=UI.T("",11,"#FFE1AC");
        bool completed,reading,painting,muted,changingMute;
        readonly bool[] readingLevels=new bool[2];
        long nextWireless;
        const int AudioGraceMs=1200;
        long audioMissingSince=-1;
        readonly int[] revision=new int[2];
        readonly int?[] queued=new int?[2];
        readonly bool[] writing=new bool[2];
        static TextBlock Symbol(string icon,double size){
            var t=UI.T(icon,size,"#FFFFFF");
            t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            t.HorizontalAlignment=HorizontalAlignment.Center;
            t.TextTrimming=TextTrimming.None;return t;
        }
        static void Place(Panel p,FrameworkElement e,double x,double y,double w,double h){
            e.Width=w;e.Height=h;e.VerticalAlignment=VerticalAlignment.Top;e.HorizontalAlignment=HorizontalAlignment.Left;
            e.Margin=new Thickness(x,y,0,0);p.Children.Add(e);
        }
        static Button Hit(string name,UIElement content,Action action){
            var b=new Button{Content=content,BorderThickness=new Thickness(0),Background=Brushes.Transparent,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                Cursor=Cursors.Hand,ToolTip=name,Padding=new Thickness(0)};
            var root=new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
            root.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));root.AppendChild(cp);
            b.Template=new ControlTemplate(typeof(Button)){VisualTree=root};
            b.MouseEnter+=delegate{b.Background=UI.B("#1EFFFFFF");};
            b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
            b.Click+=delegate{action();};
            AutomationProperties.SetName(b,name);return b;
        }
        static UIElement TileIcon(int n){
            if(n!=2)return Symbol(n==0?"\uE701":n==1?"\uE702":"\uE709",17);
            var c=new Canvas{Width=22,Height=22,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            c.Children.Add(new Path{Data=Geometry.Parse("M5 4 A10 10 0 0 0 5 18 M17 4 A10 10 0 0 1 17 18 M7.6 7 A5.5 5.5 0 0 0 7.6 15 M14.4 7 A5.5 5.5 0 0 1 14.4 15"),
                Stroke=Brushes.White,StrokeThickness=1.45,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            var dot=new Ellipse{Width=4,Height=4,Fill=Brushes.White};Canvas.SetTop(dot,9);Canvas.SetLeft(dot,9);c.Children.Add(dot);
            return c;
        }
        void BuildTile(int i){
            var cell=new Grid();var group=new Grid();
            cards[i]=UI.Box("#8D121B25",18,cell);
            Place(Face,cards[i],16+(i%2)*176,60+(i/2)*82,166,72);
            var badge=UI.Box("#1EFFFFFF",17,TileIcon(i));Place(group,badge,11,19,34,34);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(56,0,1,0)};
            var title=UI.T(labels[i],13.5,"#FFFFFF",true);words.Children.Add(title);
            if(i==0){
                wifiName.Visibility=Visibility.Collapsed;
                wifiName.TextWrapping=TextWrapping.NoWrap;
                wifiName.TextTrimming=TextTrimming.CharacterEllipsis;
                UI.Space(wifiName,0,1);
                words.Children.Add(wifiName);
            }
            var sub=states[i]=UI.T("读取中",11.5,"#E4EDFA");UI.Space(sub,0,4);words.Children.Add(sub);
            group.Children.Add(words);
            var tile=Tiles[i]=Hit(labels[i],group,()=>Toggle(i));tile.IsEnabled=false;
            Place(cell,tile,0,0,i<2?128:166,72);
            if(i<2){
                Place(cell,UI.Box("#34FFFFFF",0,null),128,0,1,72);
                var more=Hit(i==0?"选择 Wi-Fi 网络":"管理蓝牙设备",Symbol("\uE76C",13),()=>Go(links[i]));
                Place(cell,more,129,0,37,72);
            }
        }
        static RepeatButton Rail(string color,RoutedCommand command){
            var b=new RepeatButton{Command=command,Focusable=false};
            var host=new FrameworkElementFactory(typeof(Grid));host.SetValue(Grid.BackgroundProperty,Brushes.Transparent);
            var line=new FrameworkElementFactory(typeof(Border));
            line.SetValue(Border.CornerRadiusProperty,new CornerRadius(3));
            line.SetValue(Border.HeightProperty,6.0);line.SetValue(Border.VerticalAlignmentProperty,VerticalAlignment.Center);
            line.SetValue(Border.MarginProperty,new Thickness(-2,0,-2,0));
            line.SetValue(Border.BackgroundProperty,UI.B(color));host.AppendChild(line);
            b.Template=new ControlTemplate(typeof(RepeatButton)){VisualTree=host};return b;
        }
        static Slider LevelSlider(string name){
            var s=new Slider{Minimum=0,Maximum=100,SmallChange=1,LargeChange=5,TickFrequency=1,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Cursor=Cursors.Hand,IsEnabled=false};
            var host=new FrameworkElementFactory(typeof(Grid));host.SetValue(Grid.BackgroundProperty,Brushes.Transparent);
            var track=new FrameworkElementFactory(typeof(SliderTrack),"PART_Track");host.AppendChild(track);
            s.Template=new ControlTemplate(typeof(Slider)){VisualTree=host};
            s.ApplyTemplate();
            var t=(SliderTrack)s.Template.FindName("PART_Track",s);
            t.DecreaseRepeatButton=Rail("#FF0078D4",Slider.DecreaseLarge);
            t.IncreaseRepeatButton=Rail("#52FFFFFF",Slider.IncreaseLarge);
            var circle=new FrameworkElementFactory(typeof(Ellipse));circle.SetValue(Ellipse.FillProperty,Brushes.White);
            t.Thumb=new Thumb{Width=18,Height=18,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,
                Template=new ControlTemplate(typeof(Thumb)){VisualTree=circle}};
            AutomationProperties.SetName(s,name);return s;
        }
        void BuildLevel(int i){
            var row=new Grid();Place(Face,UI.Box("#7C111A25",12,row),16,226+50*i,342,40);
            string name=i==0?"音量":"亮度";
            var icon=levelIcons[i]=Hit(i==0?"静音或取消静音":"显示设置",i==0?speaker:Symbol("\uE706",18),
                delegate{if(i==0)Mute();else Go("display");});
            Place(row,icon,2,1,39,38);
            if(i==0)icon.IsEnabled=false;
            var slider=Sliders[i]=LevelSlider(name);
            Place(row,slider,45,2,241,36);
            var text=percent[i]=UI.T("—",11.5,"#FFFFFF");text.TextAlignment=TextAlignment.Right;
            var box=new Grid();box.Children.Add(text);Place(row,box,288,0,42,40);
            slider.ValueChanged+=delegate{
                if(painting || !slider.IsEnabled || completed)return;
                int amount=(int)Math.Round(slider.Value);
                text.Text=amount+"%";
                if(testing)return;
                revision[i]++;queued[i]=amount;
                if(!writing[i])Write(i);
            };
            var device=deviceNames[i]=UI.T(i==0?"":"显示设置",11.5,"#FFFFFF");
            device.HorizontalAlignment=HorizontalAlignment.Center;UI.Space(device,6,0,6,0);
            var entry=devices[i]=Hit(i==0?"选择音频输出设备":"选择显示器",device,()=>Go(i==0?"sound":"display"));
            Place(Face,UI.Box("#7D111A25",11,entry),16+i*176,328,166,36);
        }
        internal ControlCenter(DockWindow owner,bool test){
            dock=owner;testing=test;Owner=owner;
            Title="Immersion · 控制中心";ShowInTaskbar=false;ShowActivated=!test;
            Topmost=true;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.Manual;AllowsTransparency=true;Background=Brushes.Transparent;
            FontFamily=new FontFamily("Microsoft YaHei UI");
            var frame=ClearGlass.Frame(22);
            frame.Background=new LinearGradientBrush(UI.B("#B92A343F").Color,UI.B("#8C0B1018").Color,81);
            Face.Children.Add(frame);
            var title=UI.T("控制中心",16,"#FFFFFF",true);title.Margin=new Thickness(16,16,0,0);
            title.HorizontalAlignment=HorizontalAlignment.Left;title.VerticalAlignment=VerticalAlignment.Top;Face.Children.Add(title);
            warning.VerticalAlignment=VerticalAlignment.Top;warning.HorizontalAlignment=HorizontalAlignment.Left;
            warning.MaxWidth=118;warning.Margin=new Thickness(97,21,0,0);Face.Children.Add(warning);
            battery.HorizontalAlignment=HorizontalAlignment.Right;battery.VerticalAlignment=VerticalAlignment.Top;
            battery.Margin=new Thickness(0,19,61,0);Face.Children.Add(battery);
            Place(Face,Hit("Windows 设置",Symbol("\uE713",19),()=>Go("")),323,9,36,36);
            for(int i=0;i<4;i++)BuildTile(i);
            for(int i=0;i<2;i++)BuildLevel(i);
            var layout=new Viewbox{Child=Face,Stretch=Stretch.Uniform};
            Content=layout;
            var area=SystemParameters.WorkArea;
            var scale=Math.Min(1,Math.Min((area.Width-20)/374,(area.Height-110)/382));
            Width=374*scale;Height=382*scale;
            Reposition();
            dock.LocationChanged+=DockMoved;dock.SizeChanged+=DockResized;
            Deactivated+=delegate{
                if(!testing && !completed)Dispatcher.BeginInvoke(new Action(delegate{
                    if(!completed && !IsActive && !dock.CenterButton.IsMouseOver)Close();
                }));
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
            refresh.Tick+=delegate{Sync();};
            Loaded+=delegate{
                if(testing || completed)return;
                Reposition();Sync();refresh.Start();
                var offset=new TranslateTransform(0,9);
                layout.RenderTransform=offset;
                offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(9,0,TimeSpan.FromMilliseconds(155)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
                layout.BeginAnimation(OpacityProperty,new DoubleAnimation(.12,1,TimeSpan.FromMilliseconds(125)));
            };
            Closed+=delegate{
                completed=true;refresh.Stop();dock.LocationChanged-=DockMoved;dock.SizeChanged-=DockResized;
            };
        }
        void DockMoved(object o,EventArgs e){Reposition();}
        void DockResized(object o,SizeChangedEventArgs e){Reposition();}
        internal static Point Anchor(Rect area,Rect bar,double width,double height){
            double x=bar.Right-14-width*.55;
            double y=bar.Top+12-height;
            if(y<area.Top+6 && bar.Bottom+height+8<area.Bottom)y=bar.Bottom+2;
            return new Point(Math.Max(area.Left+6,Math.Min(x,area.Right-width-6)),
                Math.Max(area.Top+6,Math.Min(y,area.Bottom-height-6)));
        }
        void Reposition(){
            if(testing){Left=Top=-5000;return;}
            var anchor=Anchor(SystemParameters.WorkArea,new Rect(dock.Left,dock.Top,dock.ActualWidth,dock.ActualHeight),Width,Height);
            Left=anchor.X;Top=anchor.Y;
        }
        internal static void OpenSettings(string page){
            try{Process.Start(new ProcessStartInfo("ms-settings:"+page){UseShellExecute=true});}
            catch(Exception){MessageBox.Show("未能打开 Windows 设置，请按 Win + I。","沉浸");}
        }
        void Go(string page){
            if(completed || testing)return;
            Close();OpenSettings(page);
        }
        void Sync(){
            if(completed || testing)return;
            for(int i=0;i<2;i++){
                if(!readingLevels[i] && !writing[i] && !(i==0 && changingMute) && !Sliders[i].IsMouseCaptureWithin)
                    ReadLevel(i);
            }
            if(!reading && life.ElapsedMilliseconds>=nextWireless)ReadWireless();
        }
        // Brightness goes through WMI. Never hold an audio update behind a slow display driver.
        async void ReadLevel(int index){
            readingLevels[index]=true;
            var before=revision[index];
            try{
                var s=await Task.Run(()=>ControlDevices.Levels(index));
                if(!completed && before==revision[index])ApplyLevels(s,index);
            }catch(Exception){if(!completed)warning.Text="设备读取失败";}
            finally{readingLevels[index]=false;}
        }
        internal void ApplyLevels(PanelState s,int index=-1){
            painting=true;
            try{
                for(int i=0;i<2;i++){
                    if(index>=0 && i!=index)continue;
                    if(writing[i] || Sliders[i].IsMouseCaptureWithin || (i==0 && changingMute))continue;
                    int value=i==0?s.Volume:s.Brightness;
                    if(i==0){
                        // Leave the whole audio row alone during brief endpoint resets.
                        // The next refresh retries while brightness still updates.
                        if(value>=0)audioMissingSince=-1;
                        else{
                            long now=life.ElapsedMilliseconds;
                            if(audioMissingSince<0)audioMissingSince=now;
                            if(now-audioMissingSince<AudioGraceMs)continue;
                        }
                    }
                    bool available=value>=0;
                    if(available && Sliders[i].Value!=value)Sliders[i].Value=value;
                    if(Sliders[i].IsEnabled!=available)Sliders[i].IsEnabled=available;
                    double opacity=available?1:.4;
                    if(Sliders[i].Opacity!=opacity)Sliders[i].Opacity=opacity;
                    string text=available?value+"%":"不可用";
                    if(percent[i].Text!=text)percent[i].Text=text;
                    if(i==0){
                        muted=available && (s.Muted??muted);
                        if(levelIcons[0].IsEnabled!=available)levelIcons[0].IsEnabled=available;
                        var glyph=value<0?"\uE767":muted || value==0?"\uE74F":value<34?"\uE993":value<67?"\uE994":"\uE995";
                        if(speaker.Text!=glyph)speaker.Text=glyph;
                    }
                    var name=i==0?(value<0?"声音设置":s.Speaker):s.Monitor;
                    // A failed property lookup must not replace a known speaker name.
                    if(i==0 && String.IsNullOrWhiteSpace(name)){
                        if(deviceNames[0].Text.Length!=0 || life.ElapsedMilliseconds<AudioGraceMs)continue;
                        name="音频输出";
                    }
                    if(deviceNames[i].Text!=name){
                        deviceNames[i].Text=name;
                        var action=i==0?"声音设置":"显示设置";
                        devices[i].ToolTip=name==action?action:name+" · "+action;
                    }
                }
            }finally{painting=false;}
        }
        async void ReadWireless(){
            reading=true;
            try{
                var state=await Task.Run(()=>ControlDevices.Read());
                if(!completed)ApplyWireless(state);
            }catch(Exception){if(!completed)warning.Text="状态读取失败";}
            finally{reading=false;nextWireless=life.ElapsedMilliseconds+400;}
        }
        internal void ApplyWireless(PanelState s){
            battery.Text=s.Battery>=0?s.Battery+"%":"";
            for(int i=0;i<4;i++){
                if(busy[i])continue;
                last[i]=s.Enabled[i];Tiles[i].IsEnabled=true;
                bool on=last[i]==true;
                var info=last[i].HasValue?(on?"已开启":"已关闭"):"打开设置";
                string network="";
                if(i==0 && last[0]!=false){
                    if(s.WifiConnected==true)network=String.IsNullOrWhiteSpace(s.WifiName)?"已连接":s.WifiName;
                    else if(on && s.WifiConnected==false)network="未连接";
                }
                if(states[i].Text==info && (i!=0 || wifiName.Text==network))continue;
                if(i==0){
                    wifiName.Text=network;
                    wifiName.Visibility=network.Length==0?Visibility.Collapsed:Visibility.Visible;
                    UI.Space(states[0],0,network.Length==0?4:1);
                }
                states[i].Text=info;
                cards[i].Background=UI.B(on?"#FA006DC1":"#89111924");
                var hint=network.Length==0?"":network+" · ";
                Tiles[i].ToolTip=labels[i]+" · "+hint+(i==3 || !last[i].HasValue?"打开系统设置":on?"点击关闭":"点击开启");
                AutomationProperties.SetHelpText(Tiles[i],hint+info);
            }
        }
        async void Toggle(int i){
            if(completed || busy[i] || testing)return;
            if(!last[i].HasValue || i==3){Go(links[i]);return;}
            bool target=last[i]!=true,ok=false;
            busy[i]=true;Tiles[i].IsEnabled=false;states[i].Text="切换中…";
            if(i==0){
                wifiName.Visibility=Visibility.Collapsed;
                wifiName.Text="";
                Tiles[0].ToolTip=labels[0];
                AutomationProperties.SetHelpText(Tiles[0],states[0].Text);
            }
            try{
                ok=i<2?await ControlDevices.ChangeRadio(i,target,()=>!completed):
                    await Task.Run(()=>ControlDevices.ChangeHotspot(target));
            }catch(Exception){}
            finally{
                busy[i]=false;Tiles[i].IsEnabled=true;
                if(!completed){
                    if(!ok)Go(links[i]);
                    else{nextWireless=0;Sync();}
                }
            }
        }
        async void Mute(){
            if(changingMute || completed || testing || writing[0])return;
            changingMute=true;revision[0]++;
            bool target=!muted;
            try{await Task.Run(()=>ControlDevices.Audio(null,null,target));warning.Text="";}
            catch(Exception){warning.Text="静音切换失败";}
            finally{changingMute=false;revision[0]++;if(!completed && !readingLevels[0])ReadLevel(0);}
        }
        async void Write(int index){
            // At most one write per device in flight. Keep the last thumb position even on close.
            writing[index]=true;
            try{
                while(queued[index].HasValue){
                    int value=queued[index].Value;queued[index]=null;
                    await Task.Run(delegate{
                        if(index==0)ControlDevices.Audio(null,value,value>0?(bool?)false:null);
                        else ControlDevices.Light(null,value);
                    });
                    warning.Text="";
                    if(queued[index].HasValue)await Task.Delay(index==0?12:35);
                }
            }catch(Exception){
                queued[index]=null;warning.Text=index==0?"音量调整失败":"亮度调整失败";
            }finally{
                writing[index]=false;revision[index]++;
                if(!completed && !readingLevels[index] && !Sliders[index].IsMouseCaptureWithin)ReadLevel(index);
            }
        }
    }
}
