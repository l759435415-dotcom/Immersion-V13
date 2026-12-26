using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Immersion {
    internal partial class Main {
        internal async Task MotionTest(string folder){
            tools.OpenBar(true);
            var bar=tools.Dock;
            bar.TestLinks=Enumerable.Range(1,69).Select(n=>"项目 "+n+".lnk").ToList();
            bar.AnimateTest=true;
            Action rocket=delegate{bar.Finder.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
            rocket();
            var pad=bar.pad;
            await pad.CheckAnimation(folder);
            if(bar.pad!=null)throw new Exception("Animated close did not release launchpad");
            rocket();await Task.Delay(115);rocket();await Task.Delay(60);rocket();
            await Task.Delay(500);
            if(bar.pad==null || !bar.pad.AtRest)throw new Exception("Interrupted opening");
            rocket();await Task.Delay(460);
            if(bar.pad!=null)throw new Exception("Rocket toggle did not close");
            bar.Close();
        }
    }
    internal sealed partial class Launchpad {
        internal bool AtRest {get{return !closed && !shrinking && !turning && !zoom.HasAnimatedProperties &&
            Math.Abs(zoom.ScaleX-1)<.001 && Math.Abs(travel.X)+Math.Abs(travel.Y)+Math.Abs(slide.X)<.01;}}
        internal async Task CheckAnimation(string folder){
            var samples=new List<string>{"phase,ms,zoom,x,y,pageX"};
            var timer=Stopwatch.StartNew();
            var file=Path.Combine(folder,"1226_motion_v13.csv");
            bool opening=false,closing=false;
            try{
                UpdateLayout();
                for(int phase=0;phase<=5;phase++){
                    double min=0,max=0,prior=phase==0?0:1;
                    if(phase==1)Turn(1);
                    if(phase==2)Turn(-1);
                    if(phase==3){Turn(1);Turn(1);Turn(1);}
                    if(phase==4){Turn(-1);Query.Text="项目 1";Query.Clear();}
                    if(phase==5)Dismiss();
                    timer.Restart();
                    double until=phase==3?PageMs*3+300:phase==4?100:530;
                    while(timer.Elapsed.TotalMilliseconds<until && !closed){
                        double z=zoom.ScaleX,dx=slide.X;
                        samples.Add(String.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "{0},{1},{2:F4},{3:F2},{4:F2},{5:F2}",phase,timer.ElapsedMilliseconds,z,travel.X,travel.Y,dx));
                        if(phase==0 && z<prior-.002 || phase==5 && z>prior+.002)throw new Exception("Non-monotone zoom");
                        if(phase==0 || phase==5){
                            if(z>.02 && z<.98){
                                if(phase==0)opening=true;else closing=true;
                                Point a=RocketPoint();
                                if(Math.Abs(travel.X-(1-z)*a.X)>2 || Math.Abs(travel.Y-(1-z)*a.Y)>2)
                                    throw new Exception("Pivot drift");
                            }
                        }
                        if(timer.ElapsedMilliseconds>155){min=Math.Min(min,dx);max=Math.Max(max,dx);}
                        prior=z;
                        await Task.Delay(10);
                    }
                    if(phase!=5 && !AtRest)throw new Exception("Did not settle: "+phase);
                    if(phase==1 && !(min<-7 && max>1))throw new Exception("Forward overshoot");
                    if(phase==2 && !(max>7 && min<-1))throw new Exception("Reverse overshoot");
                    if(phase==3 && (index.Page!=3 || Entries.Children.Count!=6))throw new Exception("Queued page");
                    if(phase==4 && index.Page!=0)throw new Exception("Interrupted page");
                }
                if(!closed || !opening || !closing)throw new Exception("Missing animation");
            }finally{File.WriteAllLines(file,samples);}
        }
    }
}
