using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

[assembly: AssemblyTitle("Immersion")]
[assembly: AssemblyProduct("Immersion")]
[assembly: AssemblyVersion("13.0.4.0")]

namespace Immersion {
    internal partial class Main {
        public void SlideTest(string folder,Action done) {
            Go(0);
            var samples=new System.Collections.Generic.List<string>();
            int phase=0,mid=0;
            double previous=-1;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var tick=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
            tick.Tick+=delegate{
                long ms=clock.ElapsedMilliseconds;
                try {
                    if(phase==0) {
                        if(ms<SlideMs+200)return;
                        Go(1);phase=1;clock.Restart();return;
                    }
                    double x=glide.X;
                    if(phase<4)samples.Add(String.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2:F3}",phase,ms,x));
                    if(phase==1){
                        if(x>1 && x<99)mid++;
                        if(x<previous-.01)throw new Exception("backwards jump");
                        previous=x;
                        if(ms>=SlideMs+180){
                            if(Math.Abs(x-Step)>.01 || mid<3)throw new Exception("missing slide");
                            Go(ToolsPage);phase=2;clock.Restart();
                        }
                    }else if(phase==2 && ms>SlideMs*.34){
                        if(x<=Step || x>=Step*ToolsPage)throw new Exception("expected mid-flight");
                        Go(0);phase=3;clock.Restart();
                    }else if(phase==3 && ms>=SlideMs+200){
                        if(Math.Abs(x)>.01)throw new Exception("failed to settle");
                        File.WriteAllLines(Path.Combine(folder,"1226_slide_v13.csv"),samples);
                        tick.Stop();done();
                    }
                } catch(Exception e) {
                    tick.Stop();
                    File.WriteAllText(Path.Combine(folder,"1226_failure_v13.txt"),e.ToString()+"\n"+String.Join("\n",samples));
                    Application.Current.Shutdown(1);
                }
            };
            tick.Start();
        }
        public void VideoTest(string videoPath,string folder) {
            var item=lib.Import(videoPath);
            if(item==null || !item.Video)throw new Exception("expected test video");
            Go(0);index=lib.Items.IndexOf(item);detail=true;Draw();
            var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
            int tick=0;
            timer.Tick+=delegate{
                if(preview!=null && preview.Loops>=2) {
                    timer.Stop();
                    File.WriteAllText(Path.Combine(folder,"1226_video_v13.txt"),"PASS: two MediaEnded events");
                    Close();
                } else if(++tick>40) {
                    timer.Stop();
                    File.WriteAllText(Path.Combine(folder,"1226_video_v13.txt"),"No playback within 10 seconds");
                    Application.Current.Shutdown(2);
                }
            };
            timer.Start();
        }
        void Snapshot(string folder,string name) {
            UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(Path.Combine(folder,"1226_"+name+"_v13.png")))encoder.Save(file);
        }
        void TestLoginPreferences(string folder){
            var path=Path.Combine(folder,"login");
            var sample=new Library(path,true);
            if(loginEnabled || tray!=null || sample.Login.Dock || sample.Login.Wallpaper!=null)
                throw new Exception("Unexpected login defaults");
            sample.Login.Dock=sample.Login.Clock=sample.Login.Clear=sample.Login.Icons=true;
            sample.Login.Mode=BarMode.Auto;sample.Login.Wallpaper="@11";sample.Save();
            var state=new Library(path,true).Login;
            if(!state.Dock || !state.Clock || !state.Clear || !state.Icons || state.Island ||
                state.Mode!=BarMode.Auto || state.Wallpaper!="@11")throw new Exception("Login preferences");
            File.WriteAllText(Path.Combine(folder,"1226_LoginTest_v13.txt"),"PASS: defaults and selective restore data, no system registration");
        }
        void TestPreferences(string folder){
            bool before=lib.Effects;
            Action<System.Windows.Controls.Button> click=b=>b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Settings();Snapshot(folder,"Preferences");
            if(preferences==null || body.Effect==null || top.IsEnabled || AllowDrop)
                throw new Exception("Preferences background");
            click(effectsOption);click(loginOption);click(closePreferences);
            if(preferences!=null || lib.Effects!=before || loginEnabled || body.Effect!=null || !top.IsEnabled || !AllowDrop)
                throw new Exception("Preferences cancel");
            Settings();click(effectsOption);click(savePreferences);
            if(preferences!=null || lib.Effects==before || new Library(folder).Effects==before)
                throw new Exception("Preferences save");
            Settings();click(effectsOption);click(savePreferences);
            if(lib.Effects!=before || loginEnabled)throw new Exception("Preferences restore");
            File.WriteAllText(Path.Combine(folder,"1226_PreferencesTest_v13.txt"),"PASS: overlay, cancel both toggles, save effects, restore and reopen");
        }
        void TestBuiltIns(string folder){
            if(tabs.Length!=3 || navigation.Width!=3*Step || page!=1)
                throw new Exception("Navigation layout");
            var demo=new WorkshopItem{Id="123456",Title="Workshop",Type="图片",
                Rating=WorkshopRating.Everyone,ImagePath=lib.Items.Last().FileName};
            workshop.Add(demo);
            Func<System.Windows.Controls.Panel> panel=()=> (System.Windows.Controls.Panel)workshopViewport.Content;
            Func<Scene[]> scenes=()=>panel().Children.OfType<FrameworkElement>().Select(e=>e.Tag).OfType<Scene>().ToArray();
            var built=lib.Items.Where(t=>t.Id>0).ToArray();
            var local=lib.Items.Last();
            Draw();
            if(!scenes().SequenceEqual(new[]{local}.Concat(built)) ||
                ((FrameworkElement)panel().Children[2]).Tag!=demo || panel().Children.Count!=15)
                throw new Exception("All: imported, Workshop, then each built-in exactly once");
            filter=BuiltInTab;Draw();Snapshot(folder,"BuiltIn");
            if(!scenes().SequenceEqual(built) || panel().Children.Count!=12 || steamEntry!=null)
                throw new Exception("Built-in filter");
            search.Text=built[0].Title;
            if(scenes().Single()!=built[0] || panel().Children.Count!=1)throw new Exception("Built-in search");
            search.Text="__no_match__";
            if(scenes().Length!=0 || panel().Children.Count!=1)throw new Exception("Empty search");
            search.Clear();
            filter="收藏";Draw();
            if(scenes().Single()!=lib.Items[1])throw new Exception("Built-in favorite");
            filter="图片";Draw();
            if(scenes().Single()!=local)throw new Exception("Imported images");
            workshop.Remove(demo);Go(1);
        }
        public void Test(string folder) {
            TestLoginPreferences(folder);
            if(lib.Items.Count!=12)throw new Exception("expected twelve scenes");
            foreach(var s in lib.Items){
                var bmp=s.Load(384);
                if(s.Id<=8 ? bmp.PixelHeight!=216 : bmp.PixelHeight<240 || bmp.PixelWidth<384 || s.Credit==null)
                    throw new Exception("invalid image "+s.Id);
            }
            Snapshot(folder,"Home");
            TestPreferences(folder);
            for(int i=1;i<tabs.Length;i++){
                Go(i);Snapshot(folder,"Tab"+i);
            }
            Go(0);Move(-1);if(index!=lib.Items.Count-1)throw new Exception("previous");
            Move(1);if(index!=0)throw new Exception("next");
            search.Text="极光";
            if(page!=1 || !Matches(lib.Items[1].Title) || Matches(lib.Items[2].Title))throw new Exception("search");
            Go(1);
            var copy=Path.Combine(folder,"1226_Home_v13.png");
            Import(new[]{copy,copy});
            if(lib.Items.Count!=13 || lib.Import("missing.xyz")!=null)throw new Exception("import");
            lib.Items[1].Starred=true;lib.Effects=false;Save();
            var read=new Library(folder);
            if(read.Items.Count!=13 || !read.Items[1].Starred || read.Effects)throw new Exception("persistence");
            TestBuiltIns(folder);
            lib.Effects=true;
            TaskbarTest(folder);
            TestDock(folder);
            tools.ToggleClock();tools.ToggleMusic();
            if(!tools.Clock.IsVisible || !tools.Dock.IsVisible || !tools.Island.IsVisible)throw new Exception("widgets");
            WidgetTests(folder);tools.Close();if(tools.Dock!=null || desktop!=null)throw new Exception("close");
            File.WriteAllText(Path.Combine(folder,"1226_test_v13.txt"),"PASS: resources, pages, carousel, search, import, deduplication, favorites, settings, panels");
        }
    }
    internal static class Program {
        internal static Task<BitmapSource> WarmWallpaper(Scene scene){
            if(scene==null || scene.Video)return null;
            return Task.Run(delegate{
                try{return scene.Load(2560);}catch{return null;}
            });
        }
        [STAThread] public static int Main(string[] args) {
            ShellIdentity.Start();
            if(args.Length>0 && args[0]=="--install-release")return ReleaseUpdate.Install(args);
            if(args.Length==1 && args[0]=="--taskbar-session")return TaskbarSession.Run();
            uint parent;
            if(args.Length==2 && args[0]=="--taskbar-session" && uint.TryParse(args[1],out parent))
                return TaskbarSession.Run(parent);
            bool test=(args.Length==2 || args.Length==3) && args[0]=="--self-test";
            bool login=args.Length==1 && args[0]=="--login";
            string folder=test ? Path.GetFullPath(args[1]) : Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ImmersionData");
            try{
                if(test) {
                    if(Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())return 3;
                    Directory.CreateDirectory(folder);
                }
                using(var session=test?null:new SessionSignal()){
                    if(session!=null && !session.First){
                        if(!login)session.RequestOpen(args.Length==1 && args[0]=="--home");
                        return 0;
                    }
                    if(!test && SessionSignal.ForwardToLegacy(login,args.Length==1 && args[0]=="--home"))return 0;
                    var registration=test?null:Task.Run(new Func<bool>(LoginRegistration.Enabled));
                    var data=login?new Library(folder,true):null;
                    Task<BitmapSource> warm=null;
                    if(data!=null)warm=WarmWallpaper(data.Items.FirstOrDefault(s=>s.Key==data.Login.Wallpaper));
                    var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                    var window=new Main(folder,test,login,data);
                    ShellIdentity.Bind(window);
                    // Prepare the invisible Dock while Windows verifies the login entry.
                    // No window is shown until the current executable is authorized.
                    if(login && data.Login.Dock)window.PrepareLoginDock();
                    bool enabled=registration!=null && registration.GetAwaiter().GetResult();
                    if(login && !enabled)return 0;
                    app.MainWindow=window;
                    if(session!=null){
                        session.Listen(window);
                        if(!enabled)window.AddTray();
                        app.SessionEnding+=delegate{window.AllowSystemExit();};
                        if(!login)window.Dispatcher.BeginInvoke(new Action(window.EnsureDesktopEntry));
                    }
                    if(enabled)window.StartSession(warm,login);
                    if(!test)window.Dispatcher.BeginInvoke(new Action(()=>window.CheckRelease(false)));
                    if(test)ConfigureTest(window,app,folder,args);
                    try{return login?app.Run():app.Run(window);}
                    finally{window.FinishBackground();}
                }
            }catch(Exception e){
                if(test)File.WriteAllText(Path.Combine(folder,"1226_failure_v13.txt"),e.ToString());
                else if(!login)MessageBox.Show("启动失败，请检查文件权限与 .NET Framework 4.8。\n"+e.Message,"Immersion");
                return 1;
            }
        }
        static void ConfigureTest(Main window,Application app,string folder,string[] args) {
            window.Left=-5000;window.Top=-5000;window.WindowStartupLocation=WindowStartupLocation.Manual;
            window.ShowInTaskbar=false;window.ShowActivated=false;window.Width=1280;window.Height=720;
            window.ContentRendered+=delegate{
                try{
                    window.Test(folder);
                    window.SlideTest(folder,async delegate{
                        try{
                            await window.CheckIsland(folder);
                            await window.CarouselTest(folder);
                            await window.MotionTest(folder);
                            if(args.Length==3)window.VideoTest(args[2],folder);
                            else window.Close();
                        }catch(Exception e){
                            File.WriteAllText(Path.Combine(folder,"1226_failure_v13.txt"),e.ToString());app.Shutdown(1);
                        }
                    });
                }
                catch(Exception e){File.WriteAllText(Path.Combine(folder,"1226_failure_v13.txt"),e.ToString());app.Shutdown(1);}
            };
        }
    }
}
