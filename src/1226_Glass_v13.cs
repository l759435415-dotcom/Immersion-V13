using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Input;
using Shape=System.Windows.Shapes.Path;

namespace Immersion {
    internal partial class Main {
        const double Step=100;
        const int SlideMs=310;
        static readonly string[] TabTitles={"首页","我的壁纸","桌面美化"};
        readonly Grid navigation=new Grid{Width=TabTitles.Length*Step,Height=40};
        readonly TranslateTransform glide=new TranslateTransform();
        readonly ScaleTransform swell=new ScaleTransform(1,1);
        readonly Button[] tabs=new Button[TabTitles.Length];
        readonly Image mist=new Image{Stretch=Stretch.UniformToFill};
        int lastTab=-1,skyId=-1;

        readonly Grid sky=new Grid{IsHitTestVisible=false,ClipToBounds=true};
        readonly System.Collections.Generic.Dictionary<int,ImageSource> fogCache=new System.Collections.Generic.Dictionary<int,ImageSource>();

        static LinearGradientBrush Gradient(double deg,params string[] colors){
            var b=new LinearGradientBrush(Colors.Transparent,Colors.Transparent,deg);b.GradientStops.Clear();
            for(int i=0;i<colors.Length;i++)b.GradientStops.Add(new GradientStop(UI.B(colors[i]).Color,i/(colors.Length-1.0)));
            b.Freeze();return b;
        }
        static RadialGradientBrush Glow(string rgb,double cx,double cy,double rx,double ry){
            var b=new RadialGradientBrush(UI.B(rgb).Color,UI.B("#00000000").Color);
            b.Center=b.GradientOrigin=new Point(cx,cy);b.RadiusX=rx;b.RadiusY=ry;b.Freeze();return b;
        }
        static Border Pane(UIElement content,double radius,double padding=0,int kind=0){
            var b=UI.Box("#00000000",radius,content,padding);
            b.BorderThickness=new Thickness(1.05);
            b.BorderBrush=Gradient(118,"#A6FFFFFF","#42E3F1FF","#1FA8BDEE","#76D3E7FF");
            b.Background=kind==1 ? Gradient(116,"#65D7E7FF","#447382AA","#4B243052")
                : kind==2 ? Gradient(116,"#68D4E4FF","#2CABC2FF","#302C3656")
                : Gradient(133,"#3CDBE9FF","#2FA0B8F1","#4D253357","#42344568");
            return b;
        }
        static Shape Glyph(string data,double size,string color="#F3F7FF",double thickness=1.7){
            return new Shape{Data=Geometry.Parse(data),Width=size,Height=size,Stroke=UI.B(color),
                Stretch=Stretch.Uniform,StrokeThickness=thickness,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                IsHitTestVisible=false};
        }
        const string heart="M12 21 L3 12 C-2 5 6 -1 12 5 C18 -1 26 5 21 12 Z";
        const string leftArrow="M15 5 L8 12 L15 19";
        const string rightArrow="M9 5 L16 12 L9 19";
        const string pauseIcon="M7 4 V20 M17 4 V20";
        const string playIcon="M6 4 L20 12 L6 20 Z";
        const string lens="M11 3 A8 8 0 1 0 11.1 3 M17 17 L22 22";
        const string gear="M9 3 L10 1 H14 L15 3 L18 4 L20 4 L22 8 L20 10 L20 14 L22 16 L20 20 L17 20 L15 21 L14 23 L10 23 L9 21 L6 20 L4 20 L2 16 L4 14 L4 10 L2 8 L4 4 L6 4 Z M12 8 A4 4 0 1 0 12.1 8";
        static Button RoundButton(string path,string tip,double size,double iconSize,Action action) {
            var b=UI.Btn("",action,false,size);b.Height=size;b.Background=UI.B("#40243552");
            b.ToolTip=tip;b.Content=Glyph(path,iconSize);return b;
        }
        void BackgroundLayer(){
            root.Children.Insert(0,sky);
            sky.Background=UI.B("#121A32");
            mist.Opacity=.83;
            sky.Children.Add(mist);
            sky.Children.Add(new Border{Background=Gradient(75,"#93202C4B","#540D1E47","#97101E39","#AB0A142C")});
            sky.Children.Add(new Border{Background=Glow("#7494CDFF",.12,.22,.55,.72)});
            sky.Children.Add(new Border{Background=Glow("#857E6ADF",.93,.19,.37,.62)});
            sky.Children.Add(new Border{Background=Glow("#6338BBBB",.57,1.08,.48,.40)});
            sky.Children.Add(new Border{Background=Glow("#66FFBAEB",.99,.64,.37,.36)});
        }
        // Downsample once, blur in a small offscreen target and cache it. Text stays sharp.
        void Backdrop(){
            var chosen=page==0 && !detail?homeItems[index]:lib.Items[Math.Min(index,lib.Items.Count-1)];
            if(chosen.Id==0)chosen=lib.Items[0];
            if(skyId==chosen.Id)return;
            skyId=chosen.Id;
            ImageSource bitmap;
            if(!fogCache.TryGetValue(skyId,out bitmap)){
                var source=chosen.Load(360);
                var img=new Image{Source=source,Stretch=Stretch.UniformToFill,
                    Effect=new BlurEffect{Radius=32,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Quality}};
                img.Measure(new Size(360,204));img.Arrange(new Rect(-34,-34,360,204));
                var panel=new Canvas{Width=292,Height=136};
                img.Width=360;img.Height=204;Canvas.SetLeft(img,-34);Canvas.SetTop(img,-34);panel.Children.Add(img);
                panel.Measure(new Size(292,136));panel.Arrange(new Rect(0,0,292,136));panel.UpdateLayout();
                var target=new System.Windows.Media.Imaging.RenderTargetBitmap(292,136,96,96,PixelFormats.Pbgra32);
                target.Render(panel);target.Freeze();bitmap=target;fogCache[skyId]=bitmap;
                DiffuseImage(source);
            }
            mist.Source=bitmap;
            navWash.Background=DiffuseImage();
        }
        void Slide(){
            if(lastTab==page)return;
            bool first=lastTab<0;
            lastTab=page;
            double target=Step*page;
            double start=glide.X;
            if(first)glide.X=target;
            else{
                // Keep the last displayed position, including when a click reverses an unfinished slide.
                var ease=new KeySpline(.20,.64,.24,1);
                int ms=quickTurn?165:SlideMs;
                var animation=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(ms)};
                animation.KeyFrames.Add(new LinearDoubleKeyFrame(start,TimeSpan.Zero));
                animation.KeyFrames.Add(new SplineDoubleKeyFrame(target,TimeSpan.FromMilliseconds(ms),ease));
                glide.BeginAnimation(TranslateTransform.XProperty,animation);
                var pulse=new DoubleAnimationUsingKeyFrames();
                pulse.KeyFrames.Add(new LinearDoubleKeyFrame(swell.ScaleX,TimeSpan.Zero));
                pulse.KeyFrames.Add(new SplineDoubleKeyFrame(quickTurn?1.045:1.12,TimeSpan.FromMilliseconds(.36*ms),new KeySpline(.3,0,.3,1)));
                pulse.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(.97*ms),new KeySpline(.25,0,.2,1)));
                swell.BeginAnimation(ScaleTransform.ScaleXProperty,pulse);
            }
            TintLabels();
        }
        // Follow the moving highlight even if a second click reverses it.
        void TintLabels(){
            for(int i=0;i<tabs.Length;i++){
                var brush=(SolidColorBrush)tabs[i].Foreground;
                double shade=Math.Max(0,Math.Min(1,(.80-Math.Abs(glide.X/Step-i))/.58));
                var color=Color.FromRgb((byte)(243-219*shade),(byte)(247-210*shade),(byte)(255-193*shade));
                if(brush.Color!=color)brush.Color=color;
            }
        }
        void SelectTab(int n){
            if(n==page && search.Text.Length==0 && !detail && !paused &&
                (n!=0 || index==0) && (n!=1 || (filter=="全部" && workshopRating==WorkshopRating.Everyone))){
                if(ratingOpen)SetRatingMenu(false);
                if(n==1 && workshopViewport!=null)workshopViewport.ScrollToTop();
                Keyboard.ClearFocus();
                return;
            }
            long now=NowMs();
            quickTurn=now-lastPress<SlideMs;
            lastPress=now;
            try{if(!SwapHomeAndTools(n))Go(n);}
            finally{quickTurn=false;}
        }
        void Header() {
            var bar=new Grid{Height=92,Background=Brushes.Transparent};
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.OriginalSource!=bar)return;
                if(e.ClickCount==2)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();
            };
            var brand=UI.Row();brand.HorizontalAlignment=HorizontalAlignment.Left;UI.Space(brand,44);
            brand.Children.Add(Glyph("M1 17 L11 2 Q13 0 15 3 L24 17 Q25 20 22 20 L5 20 M3 14 Q9 10 13 14 Q19 18 23 14",28,"#E5F5FF",2.3));
            var title=UI.T("Immersion",22,"#FFFFFF",true);title.FontFamily=new FontFamily("Segoe UI Semibold");
            UI.Space(title,11,-2);brand.Children.Add(title);bar.Children.Add(brand);
            var slider=new Grid{Width=Step,Height=40,HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,RenderTransform=glide};
            // Blur only the moving surface. Text is drawn above it and stays crisp.
            var light=new Grid{RenderTransformOrigin=new Point(.5,.5),RenderTransform=swell};
            var halo=UI.Box("#BCD9EFFF",23,null);
            halo.Margin=new Thickness(-3,-1,-3,-1);
            halo.Effect=new BlurEffect{Radius=15,KernelType=KernelType.Gaussian};
            light.Children.Add(halo);
            var bulb=UI.Box("#F0FAFF",21,null);
            bulb.Background=Gradient(106,"#FFFFFF","#F1F9FF","#DAE9FF");
            bulb.Effect=new BlurEffect{Radius=5,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Quality};
            light.Children.Add(bulb);
            slider.Children.Add(light);navigation.Children.Add(slider);
            for(int i=0;i<TabTitles.Length;i++){
                int n=i;
                var button=UI.Btn(TabTitles[i],delegate{SelectTab(n);},false,Step);
                button.Height=40;button.FontSize=14;button.HorizontalAlignment=HorizontalAlignment.Left;UI.Space(button,i*Step);
                button.Foreground=new SolidColorBrush(Colors.White);
                button.Background=Brushes.Transparent;
                button.MouseEnter+=delegate{button.Background=UI.B("#14FFFFFF");};
                if(n==1)button.MouseEnter+=delegate{if(page!=1)WarmBuiltInCards();};
                button.MouseLeave+=delegate{button.Background=Brushes.Transparent;};
                tabs[i]=button;navigation.Children.Add(button);
            }
            glide.Changed+=delegate{TintLabels();};
            var wrap=FrostedControl(Pane(navigation,28,5,1),"C9E5FF",true);wrap.VerticalAlignment=VerticalAlignment.Center;
            Grid.SetColumn(wrap,1);bar.Children.Add(wrap);
            var right=UI.Row();right.HorizontalAlignment=HorizontalAlignment.Right;UI.Space(right,0,0,20);
            var finder=new Grid();
            var glass=Pane(finder,20,0,1);glass.Height=38;glass.Width=190;
            var symbol=Glyph(lens,15,"#DFECFF");symbol.HorizontalAlignment=HorizontalAlignment.Left;UI.Space(symbol,13);
            finder.Children.Add(symbol);
            placeholder.Text="搜索壁纸、组件";placeholder.Foreground=UI.B("#D6E1F7");UI.Space(placeholder,38);
            finder.Children.Add(placeholder);
            search.Background=Brushes.Transparent;search.Foreground=Brushes.White;search.BorderThickness=new Thickness(0);
            search.CaretBrush=Brushes.White;search.VerticalContentAlignment=VerticalAlignment.Center;
            search.FontSize=13;search.MaxLength=100;UI.Space(search,36,0,8);finder.Children.Add(search);
            search.TextChanged+=delegate{
                placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                if(!initialized)return;
                if(page==0 && search.Text!=""){
                    page=1;detail=false;filter="全部";
                    ResetWorkshopRating();workshopDue=DateTime.MinValue;
                }
                Draw();
            };
            right.Children.Add(glass);UI.Space(glass,0,0,10);
            string[] symbols={gear,"M2 10 H18","M3 3 H17 V17 H3 Z","M4 4 L16 16 M16 4 L4 16"};
            string[] tips={"偏好设置","最小化","最大化或还原","收起到系统托盘"};
            Action[] actions={Settings,delegate{WindowState=WindowState.Minimized;},Maximize,CloseOrHide};
            for(int i=0;i<4;i++){
                var b=RoundButton(symbols[i],tips[i],36,i==0?17:13,actions[i]);b.Background=Brushes.Transparent;
                right.Children.Add(b);
            }
            bar.SizeChanged+=delegate{
                glass.Width=Math.Max(38,Math.Min(200,(bar.ActualWidth-navigation.Width-12)/2-190));
                placeholder.Text=glass.Width<90?"":glass.Width<154?"搜索":"搜索壁纸、组件";
                UI.Space(brand,bar.ActualWidth<1040?24:44);
            };
            Grid.SetColumn(right,2);bar.Children.Add(right);top.Child=bar;top.VerticalAlignment=VerticalAlignment.Top;
        }
    }
}
