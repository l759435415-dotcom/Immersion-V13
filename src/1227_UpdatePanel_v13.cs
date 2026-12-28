using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Immersion {
    internal partial class Main {
        Button checkRelease;
        TextBlock releaseNote;
        bool checkingRelease;
        string releaseMessage="当前版本  "+ReleaseUpdate.Current.ToString(3);
        Window releaseDialog;
        Grid UpdateRow(){
            var row=new Grid{Height=78};
            var icon=Pane(Glyph("M12 2 V15 M6 9 L12 15 L18 9 M3 15 V21 H21 V15",18,"#F2F9FF"),12);
            icon.Width=icon.Height=38;icon.Background=Gradient(130,"#805D99D1","#514B699D");
            icon.HorizontalAlignment=HorizontalAlignment.Left;row.Children.Add(icon);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(52,0,104,0)};
            text.Children.Add(UI.T("软件更新",16,"#FFFFFF",true));
            releaseNote=UI.T(releaseMessage,12,"#D3E2F6");UI.Space(releaseNote,0,5);
            text.Children.Add(releaseNote);row.Children.Add(text);
            checkRelease=UI.Btn(checkingRelease?"检查中…":"检查更新",delegate{CheckRelease(true);},true,94);
            checkRelease.IsEnabled=!checkingRelease;
            checkRelease.Height=32;checkRelease.HorizontalAlignment=HorizontalAlignment.Right;
            row.Children.Add(checkRelease);return row;
        }
        internal async void CheckRelease(bool manual){
            if(testing || closing || checkingRelease || releaseDialog!=null)return;
            checkingRelease=true;
            if(checkRelease!=null){checkRelease.Content="检查中…";checkRelease.IsEnabled=false;}
            ReleaseUpdate release=null;
            try{
                release=await Task.Run(()=>ReleaseUpdate.Check());
                releaseMessage=release==null?"已是最新版本  "+ReleaseUpdate.Current.ToString(3):"发现新版  "+release.Tag;
            }catch(Exception){releaseMessage=manual?"检查失败，请稍后重试":"当前版本  "+ReleaseUpdate.Current.ToString(3);}
            finally{
                checkingRelease=false;
                if(checkRelease!=null){
                    releaseNote.Text=releaseMessage;checkRelease.Content="检查更新";checkRelease.IsEnabled=true;
                }
            }
            if(release==null || closing)return;
            try{
                releaseDialog=BuildReleaseDialog(release);
                releaseDialog.ShowDialog();
            }catch(Exception){if(manual)Notify("无法打开更新窗口，请稍后再试。");}
            finally{releaseDialog=null;}
        }
        Window BuildReleaseDialog(ReleaseUpdate release){
            bool foreground=IsVisible && WindowState!=WindowState.Minimized;
            var window=new Window{
                Width=456,Height=276,WindowStyle=WindowStyle.None,AllowsTransparency=true,
                Background=Brushes.Transparent,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,
                FontFamily=new FontFamily("Microsoft YaHei UI"),
                WindowStartupLocation=foreground?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen
            };
            if(foreground)window.Owner=this;
            var glass=WidgetGlass(420,240,26,false);
            glass.Margin=new Thickness(18);
            glass.Children.Add(new Border{CornerRadius=new CornerRadius(26),
                Background=Gradient(125,"#44193454","#8B203054","#70223450")});
            var panel=new StackPanel{Margin=new Thickness(27,24,27,0)};
            panel.Children.Add(UI.T("发现新版本",22,"#FFFFFF",true));
            var version=UI.T("Immersion   "+ReleaseUpdate.Current.ToString(3)+"   →   "+release.Version.ToString(3),15,"#DAE9FF",true);
            UI.Space(version,0,7);panel.Children.Add(version);
            var message=UI.T("从 GitHub 下载并校验，备份后重启沉浸。\n壁纸库、收藏和设置将保留。",13,"#EFF6FF");
            message.TextWrapping=TextWrapping.Wrap;message.Height=48;
            UI.Space(message,0,13);panel.Children.Add(message);
            var actions=UI.Row();actions.HorizontalAlignment=HorizontalAlignment.Right;UI.Space(actions,0,14);
            var later=UI.Btn("稍后",delegate{window.Close();},false,108);
            var accept=UI.Btn("确认更新",delegate{},true,138);UI.Space(accept,12);
            actions.Children.Add(later);actions.Children.Add(accept);panel.Children.Add(actions);
            glass.Children.Add(panel);window.Content=glass;
            var cancel=new CancellationTokenSource();
            bool committed=false;
            window.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape && !committed)window.Close();};
            window.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
                if(committed && !closing){e.Cancel=true;return;}
                cancel.Cancel();
            };
            accept.Click+=async delegate{
                if(testing || closing || !accept.IsEnabled)return;
                accept.IsEnabled=false;later.Content="取消";
                accept.Content="下载中…";message.Text="正在下载新版，完成后会校验文件。";
                try{
                    var progress=new Progress<int>(p=>{if(!committed && window.IsVisible)accept.Content="下载中  "+p+"%";});
                    var dir=await release.Stage(progress,cancel.Token);
                    if(closing || cancel.IsCancellationRequested)return;
                    committed=true;later.IsEnabled=false;accept.Content="正在重启…";
                    if(!await release.PrepareSwap(dir,!IsVisible && loginEnabled))throw new InvalidOperationException();
                    committed=false;window.Close();ExitApplication();
                }catch(Exception){
                    if(cancel.IsCancellationRequested || closing)return;
                    committed=false;message.Text="更新未完成，原版已保留。\n请检查网络、文件权限和发布包后重试。";
                    accept.Content="重试";accept.IsEnabled=later.IsEnabled=true;later.Content="稍后";
                }
            };
            return window;
        }
    }
}
