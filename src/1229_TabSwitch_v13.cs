using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Immersion {
    internal partial class Main {
        // Keep at most one inactive page during a quick Home / Tools reversal.
        // No live decoder, carousel or star clock should run on the detached page.
        Grid previousView;
        Player previousPlayer;
        Action<Scene> previousCarousel;
        object previousState;
        DispatcherTimer discardView;
        long lastPress=-1000;
        bool quickTurn;

        object TabState(){
            return new {
                ActualWidth,ActualHeight,applied,engineHome,HasWallpaper,lib.Effects,
                lib.DockLocked,lib.ClockLocked,lib.DockAlign,lib.DockX,tools.Dock,tools.Clock,tools.Island,
                Icons=icons.Enabled,Taskbar=TaskbarSummary(),Favorite=homeItems[0].Starred
            };
        }
        void ForgetView(){
            if(discardView!=null)discardView.Stop();
            if(previousPlayer!=null)previousPlayer.Dispose();
            previousView=null;previousPlayer=null;previousCarousel=null;previousState=null;
        }
        bool SwapHomeAndTools(int target){
            if(!IsVisible || page==1 || target==1 || page==target || detail || paused || index!=0 ||
               search.Text.Length!=0 || body.Children.Count!=1 || !(body.Children[0] is Grid) ||
               (page==0 && (preview==null || refreshHome==null)))return false;
            if(homeItems.Count==0 || homeItems[0]!=(applied??engineHome??lib.Items[0]))return false;
            var state=TabState();
            if(previousView!=null && !state.Equals(previousState))ForgetView();
            if(target==0 && previousView==null)return false;
            Keyboard.ClearFocus();
            var nextView=previousView;
            var nextPreview=previousPlayer;
            var nextCarousel=previousCarousel;
            cycle.Stop();cycle.Interval=TimeSpan.FromMilliseconds(PreviewMs);
            previousView=(Grid)body.Children[0];previousState=state;
            previousPlayer=preview;previousCarousel=refreshHome;
            if(previousPlayer!=null)previousPlayer.Park();
            preview=nextPreview;refreshHome=nextCarousel;
            body.Children.Clear();
            page=target;filter="全部";
            Slide();Backdrop();
            if(nextView!=null)body.Children.Add(nextView);
            else Catalog();
            if(page==0){
                preview.Play(WindowState!=WindowState.Minimized);
                cycle.Start();
            }
            FadeTab();
            if(discardView==null){
                discardView=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(950)};
                discardView.Tick+=delegate{ForgetView();};
            }
            discardView.Stop();discardView.Start();
            return true;
        }
        void FadeTab(){
            var fade=new DoubleAnimation(quickTurn?.94:.78,1,TimeSpan.FromMilliseconds(quickTurn?85:145)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            body.BeginAnimation(OpacityProperty,fade);
        }
    }
}
