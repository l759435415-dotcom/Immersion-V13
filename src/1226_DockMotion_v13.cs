using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Diagnostics;

namespace Immersion {
    internal static class DockMath {
        internal static void Sample(double pointerX,double centerX,out double scale,out double lift){
            scale=1;lift=0;
            double distance=Math.Abs(pointerX-centerX);
            if(pointerX<0 || distance>=90)return;
            double w=.5*(1+Math.Cos(Math.PI*distance/90));
            scale=1+.36*w;
            lift=9*w;
        }
        internal static double SideShift(double pointerX,double centerX){
            double delta=centerX-pointerX;
            double d=Math.Abs(delta);
            if(pointerX<0 || d>=155)return 0;
            double t=Math.Min(d/50,1);
            double u=Math.Max((d-50)/105,0);
            double rise=t*t*(3-2*t);
            double fall=(1-u)*(1-u)*(1+2*u);
            return Math.Sign(delta)*9.5*rise*Math.Pow(fall,1.2);
        }
        internal static double Smooth(double current,double target,double dtSeconds){
            return dtSeconds<=0?current:current+(target-current)*(1-Math.Exp(-dtSeconds/.03));
        }
        internal static void VerifyMotion(){
            if(SideShift(200,200)!=0 || SideShift(200,150)!=-9.5 || SideShift(200,250)!=9.5 ||
               SideShift(-1,50)!=0 || SideShift(200,355)!=0 || Math.Abs(SideShift(200,300)-4.5)>.2)
                throw new Exception("side displacement");
            for(int x=0;x<=400;x++){
                double last=Double.NegativeInfinity;
                for(int pos=0;pos<=400;pos+=50){
                    double z,y;Sample(x,pos,out z,out y);
                    double moved=pos+SideShift(x,pos);
                    if(moved-18*z<last)throw new Exception("icon overlap");
                    last=moved+18*z;
                }
            }
            double s,l,ns,nl,fs,fl;
            Sample(100,100,out s,out l);Sample(150,100,out ns,out nl);Sample(180,100,out fs,out fl);
            if(Math.Abs(s-1.36)>1e-9 || Math.Abs(l-9)>1e-9)throw new Exception("hover peak");
            if(!(s>ns && ns>fs && fs>1 && l>nl && nl>fl && fl>0))throw new Exception("hover falloff");
            foreach(double x in new[]{-1,190,230}){
                Sample(x,100,out s,out l);
                if(s!=1 || l!=0)throw new Exception("hover range");
            }
            double v=1;
            for(int i=0;i<240;i++){
                v=Smooth(v,i%2==0?1.36:1,1.0/120);
                if(v<1 || v>1.36 || double.IsNaN(v))throw new Exception("pointer reversal");
            }
            foreach(double fps in new[]{30.0,60.0,120.0}){
                double x=1,dt=1/fps;
                for(double time=0;time<.14;time+=dt){
                    double last=x;x=Smooth(x,1.36,dt);
                    if(x<last || x>1.36)throw new Exception("hover overshoot");
                }
                if(1.36-x>.01*.36)throw new Exception("hover convergence");
            }
        }
    }

    internal partial class DockWindow {
        class Motion {
            public Button Slot;
            public ScaleTransform Zoom=new ScaleTransform(1,1);
            public TranslateTransform Rise=new TranslateTransform();
            public TranslateTransform Side=new TranslateTransform();
            public double Center;
            public Motion(Button btn,FrameworkElement glyph){
                Slot=btn;
                // Move the click area, reflection and glyph as one unit.
                Slot.RenderTransform=Side;
                var group=new TransformGroup();
                group.Children.Add(Zoom);group.Children.Add(Rise);
                glyph.RenderTransformOrigin=new Point(.5,.5);glyph.RenderTransform=group;
            }
        }
        readonly List<Motion> motion=new List<Motion>();
        readonly Stopwatch frameClock=new Stopwatch();
        double pointer=-1;
        void Track(double x){
            pointer=x;
            if(frameClock.IsRunning)return;
            frameClock.Restart();
            CompositionTarget.Rendering+=Animate;
        }
        void StopTracking(){
            frameClock.Reset();CompositionTarget.Rendering-=Animate;
        }
        void Animate(object sender,EventArgs args){
            double dt=frameClock.Elapsed.TotalSeconds;frameClock.Restart();
            if(SetPose(pointer,dt))StopTracking();
        }
        internal bool SetPose(double x,double dt){
            bool settled=true;
            double blend=DockMath.Smooth(0,1,dt);
            foreach(var entry in motion){
                if((x<0 || Math.Abs(x-entry.Center)>=155) && entry.Side.X==0 &&
                    entry.Zoom.ScaleX==1 && entry.Rise.Y==0)continue;
                double scale,lift;
                DockMath.Sample(x,entry.Center,out scale,out lift);
                double target=DockMath.SideShift(x,entry.Center);
                double side=entry.Side.X,zoom=entry.Zoom.ScaleX;
                double shift=side+(target-side)*blend;
                if(Math.Abs(shift-target)<.012)shift=target;
                else settled=false;
                if(side!=shift)entry.Side.X=shift;
                if(zoom==scale && entry.Rise.Y==-lift)continue;
                double current=zoom+(scale-zoom)*blend;
                if(Math.Abs(current-scale)<.0005){
                    entry.Zoom.ScaleX=entry.Zoom.ScaleY=scale;entry.Rise.Y=-lift;
                }else{
                    entry.Zoom.ScaleX=entry.Zoom.ScaleY=current;
                    double y=entry.Rise.Y;
                    entry.Rise.Y=y+(-lift-y)*blend;
                    settled=false;
                }
            }
            return settled;
        }
        void Locate(){
            // Measure layout anchors, never the previous frame's displaced position.
            foreach(var entry in motion){
                var parent=(FrameworkElement)VisualTreeHelper.GetParent(entry.Slot);
                var origin=VisualTreeHelper.GetOffset(entry.Slot);
                entry.Center=parent.TranslatePoint(new Point(origin.X+entry.Slot.ActualWidth/2,0),Row).X;
            }
        }
    }
}
