using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Collections.Generic;

namespace Immersion {
    internal partial class Main {
        static void DockImage(DockWindow bar,string folder,int state){
            bar.UpdateLayout();
            var frame=(FrameworkElement)bar.Content;
            var pic=new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth)+28,(int)Math.Ceiling(frame.ActualHeight)+36,96,96,PixelFormats.Pbgra32);
            pic.Render(frame);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(pic));
            using(var f=File.Create(Path.Combine(folder,"1226_Bar"+state+"_v13.png")))enc.Save(f);
        }
        static Window Probe(string title){
            var w=new Window{Title=title,Width=120,Height=80,WindowStartupLocation=WindowStartupLocation.Manual,
                Left=-5000,Top=-5000,ShowActivated=false};
            w.Show();return w;
        }
        void TestDock(string folder){
            DockMath.VerifyMotion();
            tools.OpenBar(true);
            var bar=tools.Dock;
            bar.UpdateLayout();
            var icons=bar.Icons;
            if(icons.Children.Count!=0 || bar.Row.Children.Count!=6 ||
               bar.Row.Children[4]!=bar.TrayButton || bar.Row.Children[5]!=bar.CenterButton)
                throw new Exception("Unexpected fixed icons");
            int startRequests=0;
            bar.TestStartMenu=delegate{startRequests++;};
            var start=(Button)bar.Row.Children[1];
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(startRequests!=1 || bar.pad!=null)throw new Exception("Windows button must request Start exactly once");
            DockImage(bar,folder,2);
            Window a=Probe("Immersion test A"),b=Probe("Immersion test B");
            var only=new HashSet<IntPtr>{new WindowInteropHelper(a).Handle,new WindowInteropHelper(b).Handle};
            Action poll=delegate{bar.SetApps(RunningApps.List(IntPtr.Zero,only));};
            try {
                poll();
                if(icons.Children.Count!=1)throw new Exception("Expected one application for two windows");
                a.Close();poll();
                if(icons.Children.Count!=1)throw new Exception("Still open");
                b.WindowState=WindowState.Minimized;poll();
                if(icons.Children.Count!=1)throw new Exception("Lost minimized application");
                b.Hide();poll();
                if(icons.Children.Count!=0)throw new Exception("Hidden app still pinned");
                b.Show();b.WindowState=WindowState.Normal;poll();
                if(icons.Children.Count!=1)throw new Exception("Reopened window missing");
                b.Close();poll();
                if(icons.Children.Count!=0)throw new Exception("Last window closed");
            } finally {
                if(a.IsVisible)a.Close();
                if(b.IsVisible)b.Close();
            }
            var demo=new[]{"音乐","相册","笔记","画板","日历","文件","浏览器","邮件","设置","阅读"};
            var apps=demo.Select((s,i)=>new LiveApp{Name=s,Key=s,Window=new IntPtr(i+1)}).ToList();
            bar.SetApps(apps);bar.UpdateLayout();
            if(bar.Row.Children.Count!=7 || bar.Row.Children[5]!=bar.TrayButton || bar.Row.Children[6]!=bar.CenterButton)
                throw new Exception("Missing system actions after rebuilding Dock");
            var first=(Button)icons.Children[0];
            bar.SetApps(apps.AsEnumerable().Reverse().ToList());
            if(icons.Children[0]!=first)throw new Exception("Focus reordered Dock");
            Func<int,double> center=i=>((Button)icons.Children[i]).TranslatePoint(new Point(25,0),bar.Row).X;
            var home=Enumerable.Range(0,icons.Children.Count).Select(center).ToArray();
            DockImage(bar,folder,0);
            for(int i=0;i<14;i++)bar.SetPose(home[3],1.0/60);
            DockImage(bar,folder,1);
            var moved=Enumerable.Range(0,icons.Children.Count).Select(i=>center(i)-home[i]).ToArray();
            if(Math.Abs(moved[3])>.01 || moved[2]>-9 || moved[4]<9 || Math.Abs(moved[2]+moved[4])>.05)
                throw new Exception("Dock side shift: "+string.Join(",",moved));
            for(int i=0;i<40;i++)bar.SetPose(i%2==0?home[1]:home[6],1.0/120);
            for(int i=0;i<18;i++)bar.SetPose(-1,1.0/60);
            bar.UpdateLayout();
            if(home.Where((value,i)=>Math.Abs(center(i)-value)>.01).Any())throw new Exception("Return to rest");
            var names=new[]{"设备管理","联系人","调色板","相机","影音播放","文档","邮件",
                "日历","图表","设置","浏览器","阅读器","显示器","窗口管理",
                "音乐","新建项目","地图","报告","电脑","主页","存档"};
            var user=Directory.CreateDirectory(Path.Combine(folder,"UserDesktop")).FullName;
            var shared=Directory.CreateDirectory(Path.Combine(folder,"SharedDesktop")).FullName;
            foreach(string name in names)File.WriteAllText(Path.Combine(user,name+".lnk"),"");
            for(int j=0;j<24;j++)File.WriteAllText(Path.Combine(shared,"工具 "+j+".url"),"");
            File.WriteAllText(Path.Combine(shared,"示例 Editor Lite.appref-ms"),"");
            File.WriteAllText(Path.Combine(shared,"文档.txt"),"");
            int failures;
            var list=DesktopShortcuts.Scan(new[]{user,shared,user},new string[0],out failures);
            if(failures!=0 || list.Count!=46)throw new Exception("desktop scan failed");
            bar.TestLinks=names.Select(name=>Path.Combine(user,name+".lnk")).Concat(list.Where(p=>p.StartsWith(shared))).ToList();
            Action rocket=delegate{bar.Finder.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
            rocket();
            var pad=bar.pad;
            pad.UpdateLayout();
            if(pad.Entries.Children.Count!=21 || pad.Prev.IsEnabled || !pad.Next.IsEnabled)throw new Exception("first page");
            var picture=new RenderTargetBitmap(900,540,96,96,PixelFormats.Pbgra32);
            picture.Render(pad.Surface);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(picture));
            using(var file=File.Create(Path.Combine(folder,"1226_Launchpad_v13.png")))encoder.Save(file);
            pad.Next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(pad.Entries.Children.Count!=21)throw new Exception("page two");
            pad.Next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(pad.Entries.Children.Count!=4 || pad.Next.IsEnabled)throw new Exception("page three");
            pad.Query.Text="missing";
            if(pad.Entries.Children.Count!=0)throw new Exception("empty search");
            pad.Query.Text="LiTe  示例";
            if(pad.Entries.Children.Count!=1 || pad.Prev.IsEnabled)throw new Exception("cross-page search");
            ((Button)pad.Entries.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(pad.TestOpened!=Path.Combine(shared,"示例 Editor Lite.appref-ms") || bar.pad!=null)throw new Exception("launch mapping");
            rocket();rocket();
            if(startRequests!=1)throw new Exception("Rocket triggered Windows Start");
            if(bar.pad!=null)throw new Exception("toggle");
            File.WriteAllText(Path.Combine(folder,"1226_LaunchpadTest_v13.txt"),"PASS: 46 items, pages 21/21/4, combined search, empty search, single-click path mapping, reopen and toggle");
            File.WriteAllText(Path.Combine(folder,"1226_DockTest_v13.txt"),"PASS: two windows, last close, minimized, hidden, reopen, stable order, search, 30/60/120 Hz, hover return\nOffsets: "+String.Join(", ",moved.Select(x=>x.ToString("F2"))));
        }
    }
}
