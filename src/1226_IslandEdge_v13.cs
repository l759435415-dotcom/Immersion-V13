using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace Immersion {
    internal sealed partial class MusicPill {
        const double HostHeight=218, Lip=9;
        readonly TranslateTransform position=new TranslateTransform(0,Lip-HostHeight);
        readonly ScaleTransform narrow=new ScaleTransform(.31,1);
        readonly DispatcherTimer sensor=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
        readonly Stopwatch elapsed=Stopwatch.StartNew();

        bool raised,retreating;
        long holdUntil;
        double targetY=Lip-HostHeight;
        int frame;
        [StructLayout(LayoutKind.Sequential)] struct CursorPosition { public int X,Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPosition point);

        void SetupEdge(){

            if(test)return;
            AttachEdge();
            PlaceEdge();
            CursorPosition last=new CursorPosition();
            sensor.Tick+=delegate{
                if(++frame%20==0)PlaceEdge();
                CursorPosition screen;
                if(!IsVisible || !GetCursorPos(out screen))return;
                if(!raised && !retreating && frame%20!=0 && screen.X==last.X && screen.Y==last.Y
                    && !Surface.IsMouseOver && !Surface.ContextMenu.IsOpen)return;
                last=screen;
                var local=PointFromScreen(new Point(screen.X,screen.Y));
                Follow(local.X-ActualWidth/2,local.Y,elapsed.ElapsedMilliseconds,
                    Surface.ContextMenu.IsOpen || Surface.IsMouseOver);
            };
            Loaded+=delegate{PlaceEdge();sensor.Start();};
            Closed+=delegate{sensor.Stop();};
        }
        void AttachEdge(){
            Content=null;
            Height=HostHeight;
            Surface.Margin=new Thickness(0);
            Surface.VerticalAlignment=VerticalAlignment.Bottom;
            Surface.HorizontalAlignment=HorizontalAlignment.Center;
            Surface.RenderTransformOrigin=new Point(.5,0);
            var movement=new TransformGroup();
            movement.Children.Add(narrow);movement.Children.Add(position);
            Surface.RenderTransform=movement;
            // Leave the entire host transparent to pointer input except for the visible glass.
            var stage=new Grid{ClipToBounds=true};
            stage.Children.Add(Surface);Content=stage;
        }
        void PlaceEdge(){
            var work=SystemParameters.WorkArea;
            double x=Math.Round(work.Left+(work.Width-Width)*.5),y=work.Top;
            if(Math.Abs(Left-x)>.5)Left=x;
            if(Math.Abs(Top-y)>.5)Top=y;
        }
        void Announce(){
            holdUntil=elapsed.ElapsedMilliseconds+2400;
            MoveGlass(true);
        }
        void Follow(double dx,double fromTop,long now,bool inside){
            double distance=Math.Abs(dx);
            bool trigger=distance<=88 && fromTop>=0 && fromTop<=25;
            double bottom=HostHeight+position.Y;
            bool over=raised && distance<=Surface.ActualWidth*.5+10 &&
                fromTop>=bottom-Surface.ActualHeight-8 && fromTop<=bottom+10;
            if(inside || trigger || over)holdUntil=now+1000;
            MoveGlass(inside || trigger || over || now<holdUntil);
        }
        void MoveGlass(bool show){
            // The lower edge stays anchored to the top of the work area, even while the pill resizes.
            double y=(show?14+(expanded?78:44):Lip)-HostHeight;
            if(raised==show && Math.Abs(y-targetY)<.5)return;
            raised=show;targetY=y;
            retreating=!show;
            if(show && !test){RenderProgress();SyncMotion(true);}
            var ease=new CubicEase{EasingMode=show?EasingMode.EaseOut:EasingMode.EaseInOut};
            var length=TimeSpan.FromMilliseconds(show?315:365);
            var slide=new DoubleAnimation(position.Y,y,length){EasingFunction=ease};
            if(!show)slide.Completed+=delegate{
                if(raised || closed)return;
                retreating=false;SyncMotion(false);
            };
            position.BeginAnimation(TranslateTransform.YProperty,slide);
            narrow.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(narrow.ScaleX,show?1:(expanded?.31:.79),length){EasingFunction=ease});
        }
    }
}
