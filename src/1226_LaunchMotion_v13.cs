using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Threading;

namespace Immersion {
    internal sealed partial class Launchpad {
        internal const int ExpandMs=360, CollapseMs=290, PageMs=380;
        readonly Canvas stage=new Canvas();
        readonly Viewbox panel=new Viewbox{Stretch=Stretch.Uniform};
        readonly ScaleTransform zoom=new ScaleTransform();
        readonly TranslateTransform travel=new TranslateTransform();
        Rect rest;
        bool shrinking,mayClose;
        int motionRun;
        bool Animated { get{return !test || dock.AnimateTest;} }

        // Include the space between the glass and the rocket in the transparent host.
        // During the motion only the view transform changes, never the window size.
        void PrepareMotion(Rect bounds){
            rest=bounds;
            panel.Width=rest.Width;panel.Height=rest.Height;panel.Child=Surface;
            var transform=new TransformGroup();
            transform.Children.Add(zoom);transform.Children.Add(travel);
            panel.RenderTransform=transform;
            stage.Children.Add(panel);Content=stage;
            IncludeDock();
            if(!Animated)return;
            panel.Opacity=0;
            Loaded+=delegate{
                if(closed || shrinking)return;
                Point source=RocketPoint();
                zoom.ScaleX=zoom.ScaleY=.001;
                travel.X=source.X;travel.Y=source.Y;
                AnimatePanel(true);
            };
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                if(!mayClose && dock.IsVisible && IsLoaded && !Dispatcher.HasShutdownStarted){
                    e.Cancel=true;
                    if(!shrinking)Dismiss();
                }
            };
        }
        void IncludeDock(){
            var host=rest;
            host.Union(new Rect(dock.Left,dock.Top,dock.ActualWidth,dock.ActualHeight));
            Left=host.Left;Top=host.Top;Width=host.Width;Height=host.Height;
            Canvas.SetLeft(panel,rest.Left-host.Left);Canvas.SetTop(panel,rest.Top-host.Top);
        }
        Point RocketPoint(){
            var button=dock.Finder;
            var visual=button.Content as Grid;
            var icon=visual!=null && visual.Children.Count>1?visual.Children[1] as FrameworkElement:button;
            if(icon!=null && icon.IsLoaded && icon.ActualWidth>0 && PresentationSource.FromVisual(icon)!=null){
                var screen=icon.PointToScreen(new Point(icon.ActualWidth*.5,icon.ActualHeight*.5));
                var pt=stage.PointFromScreen(screen);
                return new Point(pt.X-Canvas.GetLeft(panel),pt.Y-Canvas.GetTop(panel));
            }
            return new Point(dock.Left+49-rest.Left,dock.Top+54-rest.Top);
        }
        internal void Toggle(){
            if(shrinking && !closed){
                if(!test)Activate();
                AnimatePanel(true);
                if(!test){Query.Focus();Keyboard.Focus(Query);}
            }else Dismiss();
        }
        internal void Dismiss(){
            if(shrinking || closed)return;
            if(!Animated || !IsLoaded || !dock.IsVisible){mayClose=true;Close();return;}
            IncludeDock();
            UpdateLayout();
            AnimatePanel(false);
        }
        static DoubleAnimationUsingKeyFrames Curve(double start,double end,int ms,bool opening){
            var a=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.HoldEnd};
            a.KeyFrames.Add(new LinearDoubleKeyFrame(start,TimeSpan.Zero));
            var spline=opening?new KeySpline(.22,.08,.19,1):new KeySpline(.44,0,.59,.97);
            a.KeyFrames.Add(new SplineDoubleKeyFrame(end,TimeSpan.FromMilliseconds(ms),spline));
            return a;
        }
        void AnimatePanel(bool opening){
            int run=++motionRun;
            shrinking=!opening;
            var anchor=RocketPoint();
            double s=zoom.ScaleX;
            int ms=(int)Math.Round((opening?ExpandMs:CollapseMs)*Math.Sqrt(opening?Math.Max(0,1-s):s));
            ms=Math.Max(90,ms);
            panel.IsHitTestVisible=opening;
            panel.CacheMode=new BitmapCache(1);
            var scale=Curve(s,opening?1:.001,ms,opening);
            var x=Curve(travel.X,opening?0:anchor.X,ms,opening);
            var y=Curve(travel.Y,opening?0:anchor.Y,ms,opening);
            var alpha=new DoubleAnimationUsingKeyFrames();
            alpha.KeyFrames.Add(new LinearDoubleKeyFrame(panel.Opacity,TimeSpan.Zero));
            if(!opening)alpha.KeyFrames.Add(new LinearDoubleKeyFrame(panel.Opacity,TimeSpan.FromMilliseconds(ms*.68)));
            alpha.KeyFrames.Add(new SplineDoubleKeyFrame(opening?1:0,TimeSpan.FromMilliseconds(ms*(opening?.34:1)),new KeySpline(.25,0,.35,1)));
            x.Completed+=delegate{
                if(run!=motionRun || closed)return;
                if(!opening){mayClose=true;Close();return;}
                zoom.ScaleX=zoom.ScaleY=1;travel.X=travel.Y=0;panel.Opacity=1;
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                travel.BeginAnimation(TranslateTransform.XProperty,null);
                travel.BeginAnimation(TranslateTransform.YProperty,null);
                panel.BeginAnimation(OpacityProperty,null);
                panel.CacheMode=null;
            };
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty,scale);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty,scale);
            travel.BeginAnimation(TranslateTransform.XProperty,x);
            travel.BeginAnimation(TranslateTransform.YProperty,y);
            panel.BeginAnimation(OpacityProperty,alpha);
        }

        readonly Grid viewport=new Grid{Margin=new Thickness(37,84,37,57),ClipToBounds=true};
        readonly Grid track=new Grid();
        readonly TranslateTransform slide=new TranslateTransform();
        int pageRun,queued;
        bool turning;
        void PreparePages(){
            track.RenderTransform=slide;
            track.Children.Add(Entries);viewport.Children.Add(track);Surface.Children.Add(viewport);
        }
        void ResetPages(){
            pageRun++;queued=0;turning=false;
            slide.BeginAnimation(TranslateTransform.XProperty,null);slide.X=0;
            if(track.Children.Count>1){track.Children.Clear();track.Children.Add(Entries);}
            Entries.CacheMode=null;Entries.IsHitTestVisible=true;
        }
        void Turn(int direction){
            if(shrinking || closed || direction==0)return;
            if(turning){
                int requested=Math.Max(0,Math.Min(index.Pages-1,index.Page+queued+direction));
                queued=requested-index.Page;
                return;
            }
            if(!index.Move(direction))return;
            if(!Animated){RenderPage();return;}
            int current=++pageRun;
            turning=true;
            double width=viewport.ActualWidth>0?viewport.ActualWidth:826;
            var previous=Entries;
            previous.IsHitTestVisible=false;previous.CacheMode=new BitmapCache(1);
            previous.RenderTransform=new TranslateTransform(-direction*width,0);
            Entries=new UniformGrid{Columns=7,Rows=3,CacheMode=new BitmapCache(1)};
            track.Children.Add(Entries);
            RenderPage();
            var motion=PageCurve(direction,width);
            motion.Completed+=delegate{
                if(current!=pageRun || closed)return;
                slide.BeginAnimation(TranslateTransform.XProperty,null);slide.X=0;
                track.Children.Remove(previous);
                Entries.CacheMode=null;turning=false;
                if(queued!=0){
                    int next=Math.Sign(queued);queued-=next;Turn(next);
                }
            };
            slide.X=direction*width;
            // Arrange the next grid before consuming any of the animation's time.
            viewport.UpdateLayout();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                if(current==pageRun && !closed)slide.BeginAnimation(TranslateTransform.XProperty,motion);
            }));
        }
        // The outgoing and incoming grids share a single moving track. Only the grid rebounds.
        static DoubleAnimationUsingKeyFrames PageCurve(int dir,double width){
            var a=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.HoldEnd};
            a.KeyFrames.Add(new LinearDoubleKeyFrame(dir*width,TimeSpan.Zero));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(-12*dir,TimeSpan.FromMilliseconds(228),new KeySpline(.32,.12,.38,1)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(3*dir,TimeSpan.FromMilliseconds(312),new KeySpline(.32,0,.36,1)));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(0,TimeSpan.FromMilliseconds(PageMs),new KeySpline(.35,0,.34,1)));
            return a;
        }
    }
}
