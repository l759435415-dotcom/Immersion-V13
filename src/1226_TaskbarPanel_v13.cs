using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Immersion {
    internal partial class Main {
        readonly TaskbarClient taskbar=new TaskbarClient();
        Grid taskSheet;
        Button clearSwitch;
        Button storeButton;
        TextBlock clearDetail;
        DispatcherTimer storeTimer;
        bool externalBackground,storeInstalled,storeBusy,backgroundTouched;
        Task<bool> pendingActivation;
        const string StoreProduct=TranslucentTB.Product;
        Version localVersion,onlineVersion;
        Button updateButton;
        System.Threading.CancellationTokenSource storeCheck;
        readonly System.Diagnostics.Stopwatch checkAge=new System.Diagnostics.Stopwatch();
        void ShowVersion(){
            bool update=storeInstalled && onlineVersion!=null && localVersion!=null && onlineVersion>localVersion;
            updateButton.Visibility=update?Visibility.Visible:Visibility.Collapsed;
            if(!storeInstalled || localVersion==null || storeBusy)return;
            string status=storeCheck!=null?"检查中":onlineVersion==null?"暂未查到版本":
                onlineVersion==localVersion?"已是最新":"本机版本";
            clearDetail.Text="TranslucentTB "+localVersion+(update?"":" · "+status);
            updateButton.ToolTip="前往微软商店更新至 "+onlineVersion;
        }
        async void CheckStoreVersion(){
            if(testing || storeCheck!=null || !storeInstalled)return;
            var source=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(12));
            var token=source.Token;
            storeCheck=source;
            checkAge.Restart();
            ShowVersion();
            Version result=null;
            try{
                result=await System.Threading.Tasks.Task.Run(()=>TranslucentTB.CheckStore(token));
            }catch(Exception){/* A failed catalog request must not affect the controls. */}
            finally{
                if(storeCheck==source){
                    storeCheck=null;
                    onlineVersion=result;
                    if(taskSheet!=null)ShowVersion();
                }
                source.Dispose();
            }
        }
        static bool OpenStorePage(Func<string,bool> open){
            return open("ms-windows-store://pdp/?ProductId="+StoreProduct) ||
                open("https://apps.microsoft.com/detail/"+StoreProduct);
        }
        static bool OpenLink(string link){
            try{
                using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link){
                    UseShellExecute=true,ErrorDialog=false
                }))return true;
            }catch(System.ComponentModel.Win32Exception){return false;}
            catch(InvalidOperationException){return false;}
        }
        void VisitStore(){
            if(testing)return;
            bool opened=OpenStorePage(OpenLink);
            if(clearDetail!=null && (!opened || !storeInstalled))
                clearDetail.Text=opened?"安装后自动识别":"请搜索 TranslucentTB";
        }
        void ShowBackgroundOwner(bool installed,bool running,bool animate=false){
            storeInstalled=installed;
            externalBackground=running;
            bool available=installed || running;
            storeButton.Visibility=available?Visibility.Collapsed:Visibility.Visible;
            clearSwitch.Visibility=available?Visibility.Visible:Visibility.Collapsed;
            clearSwitch.IsEnabled=!storeBusy;
            PaintSwitch(clearSwitch,running,animate);
            clearDetail.Text=running?"TranslucentTB · 关闭恢复 Windows 默认":installed?
                "TranslucentTB · 开启透明背景":"需要 TranslucentTB";
            ShowVersion();
        }
        void CheckBackground(){
            if(taskSheet==null || storeBusy || testing)return;
            bool running=TaskbarSession.ExternalBackground;
            var version=TranslucentTB.LocalVersion();
            bool changed=version!=localVersion;
            localVersion=version;
            if(running!=externalBackground || changed)
                ShowBackgroundOwner(localVersion!=null,running,true);
            if(changed || checkAge.Elapsed.TotalMinutes>=5)CheckStoreVersion();
        }
        Task<bool> StartBackground(){
            // A manual click during sign-in joins any activation already in flight.
            if(pendingActivation==null || pendingActivation.IsCompleted)
                pendingActivation=TranslucentTB.RequestAsync(true);
            return pendingActivation;
        }
        bool RememberTransparency(bool enable){
            bool previous=lib.Login.Translucent;
            if(previous==enable)return true;
            lib.Login.Translucent=enable;
            if(Save())return true;
            lib.Login.Translucent=previous;
            if(taskNote!=null)taskNote.Text="无法保存任务栏透明设置，请检查文件夹权限。";
            return false;
        }
        async void ToggleBackground(){
            if(storeBusy || (!storeInstalled && !externalBackground))return;
            bool target=!externalBackground;
            if(!testing && TaskbarSession.ExternalBackground!=externalBackground){CheckBackground();return;}
            backgroundTouched=true;
            // An explicit off cancels future logins even if TTB is slow to exit.
            if(!target && !RememberTransparency(false))return;
            if(testing){
                if(target)RememberTransparency(true);
                ShowBackgroundOwner(storeInstalled,target,true);return;
            }
            storeBusy=true;
            clearSwitch.IsEnabled=false;
            clearDetail.Text=target?"正在启动 TranslucentTB…":"正在恢复 Windows 默认背景…";
            try{
                if(target)await StartBackground();
                else await TranslucentTB.RequestAsync(false);
            }
            finally{
                storeBusy=false;
                bool running=TaskbarSession.ExternalBackground;
                if(target && running && !closing)RememberTransparency(true);
                if(taskSheet!=null){
                    ShowBackgroundOwner(storeInstalled,running,true);
                    if(running!=target && clearSwitch.Visibility==Visibility.Visible)
                        clearDetail.Text=target?"未启动，请从开始菜单打开 TranslucentTB":"未退出，请在 TranslucentTB 托盘菜单退出";
                }
            }
        }
        readonly Button[] choices=new Button[3];
        readonly string[] modeLabels={"始终显示","自动隐藏","全部隐藏"};
        readonly string[] modeTips={"任务栏保持显示","鼠标触底时显示，移开后自动收起","鼠标触底也不显示，可切回「始终显示」"};
        TextBlock modeDescription;
        TranslateTransform modeSlide;
        TextBlock taskNote;
        string TaskbarSummary(){
            if(!testing && TaskbarSession.ExternalBackground)return modeLabels[(int)taskbar.Mode]+"  ·  TranslucentTB";
            return taskbar.Mode!=BarMode.Normal?modeLabels[(int)taskbar.Mode]:"透明与隐藏设置";
        }
        static Button GlassSwitch(string label,Action action){
            var toggle=UI.Btn("",action,false,54);
            toggle.Height=34;
            toggle.Background=Brushes.Transparent;
            toggle.ToolTip=label;
            AutomationProperties.SetName(toggle,label);
            var knob=UI.Box("#FFFFFF",10,null);knob.Width=knob.Height=20;
            knob.HorizontalAlignment=HorizontalAlignment.Left;
            knob.Effect=new DropShadowEffect{Color=Colors.Black,ShadowDepth=1,BlurRadius=4,Opacity=.3};
            knob.RenderTransform=new TranslateTransform();
            var track=UI.Box("#8035415B",14,knob,3);track.Width=48;track.Height=28;
            track.BorderBrush=UI.B("#5ED3EAFF");track.BorderThickness=new Thickness(1);
            toggle.Content=track;
            return toggle;
        }
        static void PaintSwitch(Button toggle,bool on,bool animate){
            var track=(Border)toggle.Content;
            var shift=(TranslateTransform)track.Child.RenderTransform;
            double start=shift.X;
            shift.BeginAnimation(TranslateTransform.XProperty,null);
            shift.X=on?20:0;
            if(animate)shift.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(start,shift.X,TimeSpan.FromMilliseconds(170)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
            track.Background=on?Gradient(20,"#427DED","#55B6FC"):Gradient(15,"#AD273950","#98506984");
            AutomationProperties.SetHelpText(toggle,on?"已开启":"已关闭");
        }
        void RefreshTaskPanel(bool animate,bool failed){
            int selected=(int)taskbar.Mode;
            double before=modeSlide.X;
            modeSlide.BeginAnimation(TranslateTransform.XProperty,null);
            modeSlide.X=122*selected;
            if(animate && Math.Abs(before-modeSlide.X)>1)
                modeSlide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(before,modeSlide.X,TimeSpan.FromMilliseconds(245)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
            for(int i=0;i<3;i++){
                choices[i].Foreground=UI.B(selected==i?"#183354":"#EEF7FF");
                AutomationProperties.SetHelpText(choices[i],selected==i?"当前选项":modeTips[i]);
            }
            modeDescription.Text=modeTips[selected];
            taskNote.Text=failed?"设置未生效，请检查任务栏或其他美化软件。":
                "关闭透明开关可恢复 Windows 默认背景。";
            taskNote.Foreground=UI.B(failed?"#FFDEB3":"#DBEAFD");
        }
        void ChangeTaskbar(BarMode mode){
            bool success=taskbar.Set(false,mode,testing);
            tools.SetDockMode(taskbar.Mode);
            if(success)SaveLogin();
            RefreshTaskPanel(true,!success);
        }
        Border DisplayModes(){
            var lane=new Grid{Width=366,Height=34};
            modeSlide=new TranslateTransform();
            var active=UI.Box("#F5FAFF",17,null);
            active.HorizontalAlignment=HorizontalAlignment.Left;active.Width=122;
            active.Background=Gradient(115,"#FFFFFFFF","#DDEEFF");
            active.Effect=new DropShadowEffect{BlurRadius=10,ShadowDepth=0,Color=Colors.LightBlue,Opacity=.6};
            active.RenderTransform=modeSlide;lane.Children.Add(active);
            var row=UI.Row();
            for(int i=0;i<3;i++){
                var choice=(BarMode)i;
                var b=UI.Btn(modeLabels[i],delegate{ChangeTaskbar(choice);},false,122);
                b.Height=34;b.Background=Brushes.Transparent;
                b.MouseEnter+=delegate{b.Background=Brushes.Transparent;};
                b.ToolTip=modeTips[i];choices[i]=b;row.Children.Add(b);
            }
            lane.Children.Add(row);
            var baseTrack=UI.Box("#70122239",21,lane,4);
            baseTrack.HorizontalAlignment=HorizontalAlignment.Center;
            baseTrack.Margin=new Thickness(0,0,0,15);
            return baseTrack;
        }
        Grid TaskRow(string path,string title,string detail,Button toggle){
            var row=new Grid{Height=78};
            var icon=Pane(Glyph(path,19,"#F2F9FF",1.7),12);
            icon.Width=icon.Height=38;icon.Background=Gradient(130,"#805D99D1","#514B699D");
            icon.HorizontalAlignment=HorizontalAlignment.Left;
            row.Children.Add(icon);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(52,0,64,0)};
            words.Children.Add(UI.T(title,16,"#FFFFFF",true));
            var description=UI.T(detail,12,"#D3E2F6");UI.Space(description,0,5);
            words.Children.Add(description);row.Children.Add(words);
            if(toggle!=null){
                toggle.HorizontalAlignment=HorizontalAlignment.Right;row.Children.Add(toggle);
                if(toggle==clearSwitch){
                    clearDetail=description;
                    storeButton=UI.Btn("请到微软商店下载",VisitStore,true,144);
                    storeButton.HorizontalAlignment=HorizontalAlignment.Right;
                    AutomationProperties.SetName(storeButton,"请到微软商店下载 TranslucentTB");
                    row.Children.Add(storeButton);
                    updateButton=UI.Btn("去更新",VisitStore,true,72);
                    updateButton.Height=30;
                    updateButton.HorizontalAlignment=HorizontalAlignment.Right;
                    updateButton.Margin=new Thickness(0,0,63,0);
                    row.Children.Add(updateButton);
                    var download=storeButton;
                    var update=updateButton;
                    Action fit=delegate{
                        words.Margin=new Thickness(52,0,download.IsVisible?150:update.IsVisible?140:60,0);
                    };
                    storeButton.IsVisibleChanged+=delegate{fit();};
                    updateButton.IsVisibleChanged+=delegate{fit();};
                }
            }
            else{modeDescription=description;words.Margin=new Thickness(52,0,0,0);}
            return row;
        }
        void OpenTaskSheet(){
            if(taskSheet!=null)return;
            taskSheet=new Grid{Background=UI.B("#70071122")};
            taskSheet.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.OriginalSource==taskSheet){e.Handled=true;DismissTaskSheet();}
            };
            KeyboardNavigation.SetTabNavigation(taskSheet,KeyboardNavigationMode.Cycle);
            var card=WidgetGlass(460,364,28,false);
            card.Width=460;card.Height=364;
            card.Children.Add(new Border{CornerRadius=new CornerRadius(28),
                Background=Gradient(120,"#4B102849","#82203958","#6129375C")});
            var content=new StackPanel{Margin=new Thickness(28,22,28,18)};
            var head=new Grid{Height=41};
            head.Children.Add(UI.T("任务栏美化",21,"#FFFFFF",true));
            var close=RoundButton("M5 5 L19 19 M19 5 L5 19","关闭",31,12,DismissTaskSheet);
            close.HorizontalAlignment=HorizontalAlignment.Right;head.Children.Add(close);content.Children.Add(head);
            clearSwitch=GlassSwitch("任务栏透明 · TranslucentTB",ToggleBackground);

            var options=new StackPanel{Margin=new Thickness(16,1,14,1)};
            options.Children.Add(TaskRow("M3 3 H21 V21 H3 Z M3 16 H21 M8 3 L3 8 M15 3 L3 15 M21 4 L9 16",
                "任务栏透明","",clearSwitch));
            options.Children.Add(new Border{Height=1,Margin=new Thickness(51,0,5,0),Background=UI.B("#36DDEBFF")});
            options.Children.Add(TaskRow("M2 3 H22 V15 H2 Z M2 20 H8 M16 20 H22 M9 18 L12 21 L15 18",
                "显示方式","",null));
            options.Children.Add(DisplayModes());
            var block=Pane(options,18);block.Background=UI.B("#52142643");
            block.BorderBrush=UI.B("#47D9EDFF");UI.Space(block,0,14);
            content.Children.Add(block);
            localVersion=testing?null:TranslucentTB.LocalVersion();
            ShowBackgroundOwner(localVersion!=null,!testing && TaskbarSession.ExternalBackground);
            if(!testing){
                CheckStoreVersion();
                storeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
                storeTimer.Tick+=delegate{CheckBackground();};
                storeTimer.Start();
            }
            taskNote=UI.T("",12);taskNote.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Space(taskNote,0,18);content.Children.Add(taskNote);
            card.Children.Add(content);taskSheet.Children.Add(card);
            RefreshTaskPanel(false,false);
            body.Effect=new BlurEffect{Radius=7,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Performance};
            root.Children.Add(taskSheet);
            if(!testing)UI.Fade(taskSheet);
            if(storeButton.Visibility==Visibility.Visible)storeButton.Focus();else clearSwitch.Focus();
        }
        void DismissTaskSheet(){
            if(taskSheet==null)return;
            if(storeTimer!=null){storeTimer.Stop();storeTimer=null;}
            if(storeCheck!=null){storeCheck.Cancel();storeCheck=null;}
            checkAge.Reset();localVersion=onlineVersion=null;updateButton=null;
            storeButton=null;clearDetail=null;
            root.Children.Remove(taskSheet);taskSheet=null;body.Effect=null;
            clearSwitch=null;taskNote=null;modeDescription=null;modeSlide=null;Array.Clear(choices,0,choices.Length);
            Draw();
        }
        void TaskbarTest(string folder){
            if(!testing)throw new InvalidOperationException();
            for(int flags=0;flags<4;flags++){
                if(IconGrid.Desired(flags,true)!=(flags|1) || IconGrid.Desired(flags,false)!=(flags&~1))
                    throw new Exception("Taskbar state flags");
            }
            toastTimer.Stop();toast.Visibility=Visibility.Collapsed;
            Go(ToolsPage);OpenTaskSheet();Snapshot(folder,"Taskbar");
            int attempts=0;
            bool routed=OpenStorePage(delegate(string url){
                attempts++;
                if(attempts==1 && url=="ms-windows-store://pdp/?ProductId=9PF4KZ2VN4W9")return false;
                if(attempts==2 && url=="https://apps.microsoft.com/detail/9PF4KZ2VN4W9")return true;
                throw new Exception("Unexpected store URL");
            });
            if(!routed || attempts!=2 || storeButton.Visibility!=Visibility.Visible ||
                clearSwitch.Visibility!=Visibility.Collapsed)throw new Exception("Store fallback");
            ShowBackgroundOwner(true,false);
            if(storeButton.Visibility!=Visibility.Collapsed || clearSwitch.Visibility!=Visibility.Visible)
                throw new Exception("Installed but stopped");
            ShowBackgroundOwner(true,true);
            if(!externalBackground || !clearSwitch.IsEnabled)throw new Exception("External background");
            localVersion=new Version(2026,4,0,0);
            onlineVersion=new Version(2026,10,0,0);
            ShowVersion();
            if(updateButton.Visibility!=Visibility.Visible)throw new Exception("New Store version");
            onlineVersion=null;
            ShowVersion();
            if(updateButton.Visibility!=Visibility.Collapsed || clearDetail.Text.Contains("已是最新"))
                throw new Exception("Unknown Store version");
            ShowBackgroundOwner(true,false);
            if(taskbar.Clear || taskbar.Mode!=BarMode.Normal)throw new Exception("Expected original taskbar");
            tools.OpenBar(true);
            foreach(var mode in new[]{BarMode.Auto,BarMode.Hidden,BarMode.Normal,BarMode.Hidden,BarMode.Auto,BarMode.Normal}){
                bool old=externalBackground;
                choices[(int)mode].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(taskbar.Mode!=mode || externalBackground!=old || tools.Dock.Mode!=mode)throw new Exception("Taskbar mode");
                clearSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(externalBackground==old || taskbar.Clear || taskbar.Mode!=mode || tools.Dock.Mode!=mode)throw new Exception("Independent transparency");
            }
            tools.Dock.Close();
            ChangeTaskbar(BarMode.Auto);
            tools.OpenBar(true);
            if(tools.Dock.Mode!=BarMode.Auto)throw new Exception("Dock opened after mode changed");
            ChangeTaskbar(BarMode.Normal);
            tools.Dock.Close();
            foreach(double scale in new[]{1.0,1.25,1.5,2.0}){
                double full=1600/scale,work=full-48;
                double low=DockWindow.DockTop(BarMode.Auto,work,full,102,12);
                if(Math.Abs(low+90-full+2)>.01 || low!=DockWindow.DockTop(BarMode.Auto,full,full,102,12) ||
                   low!=DockWindow.DockTop(BarMode.Hidden,work,full,102,12) ||
                   DockWindow.DockTop(BarMode.Normal,work,full,102,12)!=work-104)throw new Exception("Dock alignment");
            }
            var edge=new TaskbarSession.Reveal();
            var screen=new TaskbarSession.Area{Right=2560,Bottom=1600};
            var bar=new TaskbarSession.Area{Top=1528,Right=2560,Bottom=1600};
            for(int y=1598;y>=1528;y--){
                var slide=new TaskbarSession.Area{Top=y,Right=2560,Bottom=y+72};
                var path=TaskbarSession.RevealPath(screen,slide);
                if(path.Top!=1528 || path.Bottom!=1600 || TaskbarSession.Retracted(screen,slide)!=(y==1598))
                    throw new Exception("Taskbar slide bounds");
            }
            var outside=new TaskbarSession.Cursor{X=1132,Y=1356};
            var tip=new TaskbarSession.Cursor{X=1132,Y=1599};
            var inside=new TaskbarSession.Cursor{X=1132,Y=1576};
            var leftMonitor=new TaskbarSession.Area{Left=-1920,Right=0,Bottom=1080};
            var side=new TaskbarSession.Area{Left=-1990,Right=-1918,Bottom=1080};
            if(TaskbarSession.Reveal.EdgeDistance(screen,bar,tip)!=0 ||
               TaskbarSession.Reveal.EdgeDistance(screen,bar,inside)<2 ||
               TaskbarSession.Reveal.EdgeDistance(screen,bar,new TaskbarSession.Cursor{X=2560,Y=1599})<2 ||
               TaskbarSession.Reveal.EdgeDistance(leftMonitor,side,new TaskbarSession.Cursor{X=-1919,Y=500})!=1 ||
               TaskbarSession.Reveal.EdgeDistance(leftMonitor,side,new TaskbarSession.Cursor{X=-1921,Y=500})<2)
                throw new Exception("Immediate taskbar edge");
            if(edge.Show(BarMode.Auto,screen,bar,inside,1) ||
               !edge.Show(BarMode.Auto,screen,bar,tip,4) ||
               !edge.Show(BarMode.Auto,screen,bar,inside,350) ||
               !edge.Show(BarMode.Auto,screen,bar,outside,600) ||
               !edge.Show(BarMode.Auto,screen,bar,outside,749) ||
               edge.Show(BarMode.Auto,screen,bar,outside,750) ||
               !edge.Show(BarMode.Auto,screen,bar,tip,760) ||
               !edge.Show(BarMode.Auto,screen,bar,outside,770) ||
               !edge.Show(BarMode.Auto,screen,bar,outside,930,true) ||
               !edge.Show(BarMode.Auto,screen,bar,inside,970) ||
               !edge.Show(BarMode.Auto,screen,bar,tip,1000) ||
               edge.Show(BarMode.Hidden,screen,bar,tip,1050) ||
               !edge.Show(BarMode.Normal,screen,bar,outside,1100))throw new Exception("taskbar reveal");
            DismissTaskSheet();Go(0);
            File.WriteAllText(Path.Combine(folder,"1226_TaskbarTest_v13.txt"),"PASS: Dock anchor at 100/125/150/200%, Dock opened before and after mode change, independent transparency, normal, auto, hidden, hover, edge and leave delay");
        }
    }
}
