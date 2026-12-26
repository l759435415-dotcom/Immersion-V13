using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Immersion {
    internal partial class Main {
        readonly TaskbarClient taskbar=new TaskbarClient();
        Grid taskSheet;
        Button clearSwitch;
        readonly Button[] choices=new Button[3];
        readonly string[] modeLabels={"始终显示","自动隐藏","全部隐藏"};
        readonly string[] modeTips={"任务栏保持显示","鼠标触底时显示，移开后自动收起","鼠标触底也不显示，可切回「始终显示」"};
        TextBlock modeDescription;
        TranslateTransform modeSlide;
        TextBlock taskNote;
        string TaskbarSummary(){
            if(taskbar.Mode!=BarMode.Normal)return modeLabels[(int)taskbar.Mode]+(taskbar.Clear?"  ·  透明已开启":"");
            return taskbar.Clear?"任务栏透明已开启":"透明与隐藏设置";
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
            PaintSwitch(clearSwitch,taskbar.Clear,animate);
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
                "退出沉浸后，任务栏会恢复原状。";
            taskNote.Foreground=UI.B(failed?"#FFDEB3":"#DBEAFD");
        }
        void ChangeTaskbar(bool clear,BarMode mode){
            bool success=taskbar.Set(clear,mode,testing);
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
                var b=UI.Btn(modeLabels[i],delegate{ChangeTaskbar(taskbar.Clear,choice);},false,122);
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
            if(toggle!=null){toggle.HorizontalAlignment=HorizontalAlignment.Right;row.Children.Add(toggle);}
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
            clearSwitch=GlassSwitch("任务栏透明",delegate{ChangeTaskbar(!taskbar.Clear,taskbar.Mode);});

            var options=new StackPanel{Margin=new Thickness(16,1,14,1)};
            options.Children.Add(TaskRow("M3 3 H21 V21 H3 Z M3 16 H21 M8 3 L3 8 M15 3 L3 15 M21 4 L9 16",
                "任务栏透明","透出桌面壁纸，保留应用图标",clearSwitch));
            options.Children.Add(new Border{Height=1,Margin=new Thickness(51,0,5,0),Background=UI.B("#36DDEBFF")});
            options.Children.Add(TaskRow("M2 3 H22 V15 H2 Z M2 20 H8 M16 20 H22 M9 18 L12 21 L15 18",
                "显示方式","",null));
            options.Children.Add(DisplayModes());
            var block=Pane(options,18);block.Background=UI.B("#52142643");
            block.BorderBrush=UI.B("#47D9EDFF");UI.Space(block,0,14);
            content.Children.Add(block);
            taskNote=UI.T("",12);taskNote.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Space(taskNote,0,18);content.Children.Add(taskNote);
            card.Children.Add(content);taskSheet.Children.Add(card);
            RefreshTaskPanel(false,false);
            body.Effect=new BlurEffect{Radius=7,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Performance};
            root.Children.Add(taskSheet);
            if(!testing)UI.Fade(taskSheet);
            clearSwitch.Focus();
        }
        void DismissTaskSheet(){
            if(taskSheet==null)return;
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
            Go(3);OpenTaskSheet();Snapshot(folder,"Taskbar");
            if(taskbar.Clear || taskbar.Mode!=BarMode.Normal)throw new Exception("Expected original taskbar");
            tools.OpenBar(true);
            foreach(var mode in new[]{BarMode.Auto,BarMode.Hidden,BarMode.Normal,BarMode.Hidden,BarMode.Auto,BarMode.Normal}){
                bool old=taskbar.Clear;
                choices[(int)mode].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(taskbar.Mode!=mode || taskbar.Clear!=old || tools.Dock.Mode!=mode)throw new Exception("Taskbar mode");
                clearSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(taskbar.Clear==old || taskbar.Mode!=mode || tools.Dock.Mode!=mode)throw new Exception("Independent transparency");
            }
            tools.Dock.Close();
            ChangeTaskbar(false,BarMode.Auto);
            tools.OpenBar(true);
            if(tools.Dock.Mode!=BarMode.Auto)throw new Exception("Dock opened after mode changed");
            ChangeTaskbar(false,BarMode.Normal);
            tools.Dock.Close();
            foreach(double scale in new[]{1.0,1.25,1.5,2.0}){
                double full=1600/scale,work=full-48;
                double low=DockWindow.DockTop(BarMode.Auto,work,full,102,12);
                if(Math.Abs(low+90-full+2)>.01 || low!=DockWindow.DockTop(BarMode.Auto,full,full,102,12) ||
                   low!=DockWindow.DockTop(BarMode.Hidden,work,full,102,12) ||
                   DockWindow.DockTop(BarMode.Normal,work,full,102,12)!=work-104)throw new Exception("Dock alignment");
            }
            foreach(int background in new[]{0x171717,0xdadada}){
                int[] layer=new int[100*40];
                for(int k=0;k<layer.Length;k++)layer[k]=background+((k%4)*0x010101);
                for(int k=1500;k<1600;k++)layer[k]=0x1476ff;
                if(!TaskbarSession.Foreground(layer,100,40,new int[256]) ||
                   layer[500]!=0 || layer[1540]!=unchecked((int)0xff1476ff))throw new Exception("taskbar pixels");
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
               edge.Show(BarMode.Auto,screen,bar,outside,970) ||
               !edge.Show(BarMode.Auto,screen,bar,tip,1000) ||
               edge.Show(BarMode.Hidden,screen,bar,tip,1050) ||
               !edge.Show(BarMode.Normal,screen,bar,outside,1100))throw new Exception("taskbar reveal");
            DismissTaskSheet();Go(0);
            File.WriteAllText(Path.Combine(folder,"1226_TaskbarTest_v13.txt"),"PASS: Dock anchor at 100/125/150/200%, Dock opened before and after mode change, independent transparency, normal, auto, hidden, hover, edge and leave delay");
        }
    }
}
