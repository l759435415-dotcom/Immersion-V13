using System.Windows.Media.Effects;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Immersion {
    static class UI {
        static readonly Dictionary<string,SolidColorBrush> palette=new Dictionary<string,SolidColorBrush>();
        public static SolidColorBrush B(string value) {
            lock(palette){
                SolidColorBrush b;
                if(palette.TryGetValue(value,out b))return b;
                b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));b.Freeze();
                if(palette.Count<384)palette[value]=b;
                return b;
            }
        }
        public static TextBlock T(string s,double size=14,string color="#F5F7FF",bool bold=false){
            return new TextBlock{Text=s,Foreground=B(color),FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        public static Border Box(string color,double radius,UIElement child,double pad=0){
            return new Border{Background=B(color),CornerRadius=new CornerRadius(radius),Child=child,Padding=new Thickness(pad)};
        }
        public static Button Btn(string title,Action click,bool active=false,double width=100){
            var btn=new Button{Content=title,Cursor=Cursors.Hand,Height=36,Width=width,FontSize=13,
                FontWeight=FontWeights.SemiBold,Foreground=B(active?"#13213C":"#F5F8FF"),
                Background=B(active?"#F1F5FF":"#6427334A"),BorderThickness=new Thickness(0)};
            var template=new ControlTemplate(typeof(Button));
            var bd=new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(18));
            bd.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
            bd.AppendChild(cp);template.VisualTree=bd;btn.Template=template;
            var original=btn.Background;
            btn.MouseEnter+=delegate{original=btn.Background;btn.Background=B(active?"#C4E5FF":"#B4526993");};
            btn.MouseLeave+=delegate{btn.Background=original;};
            btn.Click+=delegate{click();};
            return btn;
        }
        public static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
        public static void Space(FrameworkElement e,double l,double t=0,double r=0,double b=0){e.Margin=new Thickness(l,t,r,b);}
        public static void Fade(UIElement item){
            item.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(260)));
        }
        public static void Round(FrameworkElement item,double radius){
            item.SizeChanged+=delegate{item.Clip=new RectangleGeometry(new Rect(0,0,item.ActualWidth,item.ActualHeight),radius,radius);};
        }
        public static LinearGradientBrush Shade(){
            return new LinearGradientBrush(new GradientStopCollection{
                new GradientStop(B("#50061021").Color,0),new GradientStop(Colors.Transparent,.37),
                new GradientStop(B("#10050813").Color,.51),new GradientStop(B("#DE040715").Color,1)},90);
        }
    }

    internal partial class Main : Window {
        Grid root,body;
        readonly Library lib;
        readonly Tools tools;
        TextBox searchField;
        TextBox search {get{return searchField??(searchField=new TextBox());}}
        TextBlock placeholder;
        Border toast;
        readonly DispatcherTimer toastTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
        const int PreviewMs=5000;
        readonly DispatcherTimer cycle=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(PreviewMs)};
        Action<Scene> refreshHome;
        readonly bool testing;
        Border top;
        int page,index;
        string filter="全部";
        bool paused,closing,detail,initialized;
        Player preview;
        System.Threading.CancellationTokenSource thumbnails;
        int viewGeneration;
        Wallpaper desktop;
        Scene applied;
        const int ToolsPage=2;
        const string BuiltInTab="内置";
        public Main(string folder,bool test,bool background=false,Library data=null) {
            testing=test;Title="Immersion  ·  沉浸  V13";
            lib=data??new Library(folder,background);
            if(!test)backdrop=new LoginBackdrop(folder);
            tools=new Tools(lib,delegate{if(!closing && !restoring){Save();if(page==ToolsPage && IsVisible)Draw();}},Notify,test);
            taskbar.Stopped+=delegate{
                if(closing)return;
                tools.SetDockMode(BarMode.Normal);
                if(taskSheet!=null)RefreshTaskPanel(false,true);
                else{
                    if(page==ToolsPage && IsVisible)Draw();
                    Notify("任务栏显示已恢复，请重新打开任务栏美化。");
                }
            };
            Closing+=OnMainClosing;
            Closed+=delegate{closing=true;ReleaseThumbnails();RemoveTray();icons.Dispose();taskbar.Dispose();cycle.Stop();toastTimer.Stop();tools.Close();StopWallpaper();if(initialized)Clear();};
            ResetHome();
            if(!background){BuildInterface();Draw();}
            if(!testing)Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>StartMotionDownloads()));
        }
        // The login host needs a dispatcher and a lifetime, not a rendered home page.
        void BuildInterface(){
            if(root!=null)return;
            InstallScrollStyle();
            Width=Math.Min(1280,SystemParameters.WorkArea.Width*.9);
            Height=Math.Min(720,SystemParameters.WorkArea.Height*.87);
            MinWidth=900;MinHeight=545;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{
                CaptionHeight=0,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false
            });
            Background=UI.B("#0D1018");
            FontFamily=new FontFamily("Microsoft YaHei UI");
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            root=new Grid{Background=Background};body=new Grid();Content=root;
            placeholder=UI.T("搜索壁纸、桌面组件",12,"#ABB8D0");
            toast=UI.Box("#F02D4369",17,null,12);
            top=UI.Box("#00000000",0,null);
            BackgroundLayer();
            root.Children.Add(body);
            Header();
            root.Children.Add(top);
            toast.HorizontalAlignment=HorizontalAlignment.Center;toast.VerticalAlignment=VerticalAlignment.Bottom;
            UI.Space(toast,0,0,0,24);toast.Visibility=Visibility.Collapsed;root.Children.Add(toast);
            toastTimer.Tick+=delegate{toast.Visibility=Visibility.Collapsed;toastTimer.Stop();};
            var beat=new System.Diagnostics.Stopwatch();
            cycle.Tick+=delegate{
                beat.Restart();
                if(preferences==null && page==0 && !detail && !paused && refreshHome!=null && WindowState!=WindowState.Minimized &&
                   (testing || (IsActive && Mouse.LeftButton!=MouseButtonState.Pressed && !search.IsKeyboardFocused))) {
                    AdvanceHome();
                    cycle.Interval=TimeSpan.FromMilliseconds(Math.Max(100,PreviewMs-beat.ElapsedMilliseconds));
                }else{
                    cycle.Interval=TimeSpan.FromMilliseconds(PreviewMs);
                }
            };
            PreviewMouseDown+=delegate{
                if(ratingOpen && !workshopTab.IsMouseOver && !ratingMenu.IsMouseOver)SetRatingMenu(false);
            };
            Deactivated+=delegate{if(ratingOpen)SetRatingMenu(false);};
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(ratingOpen && e.Key==Key.Escape){SetRatingMenu(false);workshopTab.Focus();e.Handled=true;return;}
                if(workshopOverlay!=null){
                    if(e.Key==Key.Escape){DismissWorkshop();e.Handled=true;}
                    return;
                }
                if(preferences!=null){
                    if(e.Key==Key.Escape){DismissPreferences();e.Handled=true;}
                    return;
                }
                if(taskSheet!=null){
                    if(e.Key==Key.Escape){DismissTaskSheet();e.Handled=true;}
                    return;
                }
                if(e.Key==Key.Escape){
                    if(search.Text!="")search.Clear();
                    else if(detail)Go(1);
                    else if(page!=0)Go(0);
                }else if(!search.IsKeyboardFocused && page==0) {
                    if(e.Key==Key.Right)Move(1);
                    if(e.Key==Key.Left)Move(-1);
                }
            };
            StateChanged+=delegate{
                if(preview!=null)preview.Play(preferences==null && !paused && WindowState!=WindowState.Minimized);
                if(motionClock!=null){nextVisibility=0;UpdateMotion();}
                if(WindowState!=WindowState.Minimized && workshopDirty)QueueWorkshopRefresh();
                if(WindowState!=WindowState.Minimized && motionRedraw)RefreshMotionList();
            };
            AllowDrop=true;
            DragOver+=delegate(object sender,DragEventArgs e){
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Link:DragDropEffects.None;e.Handled=true;
            };
            Drop+=delegate(object sender,DragEventArgs e){
                string[] files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files!=null)Import(files);
            };
            SizeChanged+=delegate{if(initialized && page!=0 && workshopOverlay==null)Draw();};
            initialized=true;
            if(!testing && lib.EngineHomeId!=null && applied==null)PreloadWorkshop();
            if(lib.Warning!=null)Notify(lib.Warning);
        }

        void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
        void Notify(string msg){
            if(toast==null)return;
            var text=UI.T(msg,13);text.MaxWidth=760;toast.Child=text;
            toast.Visibility=Visibility.Visible;toastTimer.Stop();toastTimer.Start();
        }
        bool Save(){
            try{
                if(loginEnabled && !closing && !restoring)CaptureLogin();
                lib.Save();return true;
            }catch{Notify("无法保存设置，请把程序放到可写的文件夹。");return false;}
        }
        void Go(int p){
            if(p==0)ResetHome();
            if(p==1){ResetWorkshopRating();workshopDue=DateTime.MinValue;}
            initialized=false;search.Clear();initialized=true;Keyboard.ClearFocus();
            detail=false;paused=false;page=p;filter="全部";Draw();
        }
        void Move(int offset){
            int count=detail?lib.Items.Count:homeItems.Count;
            index=(index+offset+count)%count;paused=false;Draw();
        }
        void Clear(){
            ForgetView();
            viewGeneration++;
            refreshHome=null;
            workshopTab=null;ratingMenu=null;ratingArrow=null;
            ClearWorkshopMedia();
            steamEntry=null;
            if(page!=1 || !IsVisible || filter==MotionBgsName || filter==BuiltInTab)CancelWorkshop();
            cycle.Stop();cycle.Interval=TimeSpan.FromMilliseconds(PreviewMs);
            if(preview!=null){preview.Dispose();preview=null;}
            body.Children.Clear();
        }
        void Draw(){
            bool changed=lastTab!=page;
            Slide();Clear();Backdrop();
            if(page==0)Home();else Catalog();
            if(changed && IsVisible)FadeTab();
        }
        void AddBuiltIns(Panel cards,double width){
            foreach(var item in lib.Items){
                if(item.Id>0 && Matches(item.Title+" "+item.Category+" "+item.Info+" "+BuiltInTab))
                    cards.Children.Add(Card(item,width));
            }
        }
        void Catalog(){
            var section=new Grid{Margin=new Thickness(36,105,36,20)};
            section.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            section.RowDefinitions.Add(new RowDefinition());
            var filters=UI.Row();
            Panel cards=page==ToolsPage?(Panel)new System.Windows.Controls.Primitives.UniformGrid{Columns=3}:new WrapPanel();
            var scroller=new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            Grid.SetRow(scroller,1);section.Children.Add(scroller);section.Children.Add(filters);
            if(page==1)workshopViewport=scroller;
            body.Children.Add(section);
            double w=ActualWidth>0?ActualWidth:Width;
            int columns=page==ToolsPage || w<1040?3:4;
            double cell=Math.Floor((w-92)/columns)-18;
            if(page==ToolsPage){
                section.MaxWidth=972;
                section.VerticalAlignment=VerticalAlignment.Center;
                section.Margin=new Thickness(36,91,36,26);
                cell=Math.Floor((Math.Min(972,w-72)-(ActualHeight<720?24:10))/3)-18;
                var heading=UI.T("桌面美化",24,"#FFFFFF",true);UI.Space(heading,10,6,0,18);filters.Children.Add(heading);
                var status=UI.T(desktop==null?"解锁后可拖动时钟或 Dock 分隔线":"正在使用  ·  "+applied.Title,13,"#DBE9FF");
                UI.Space(status,20,11,0,18);filters.Children.Add(status);
                AddTool(cards,cell,"01","Dock 启动栏","显示正在运行的窗口应用",tools.Dock!=null,tools.ToggleDock);
                AddTool(cards,cell,"02","灵动岛","靠近顶部展开，跟随系统媒体",tools.Island!=null,tools.ToggleMusic);
                AddTool(cards,cell,"03","桌面时钟","时分秒、日期和星期",tools.Clock!=null,tools.ToggleClock);
                AddTool(cards,cell,"04","星光特效","内置壁纸的流星与微光",lib.Effects,ToggleEffects);
                AddTool(cards,cell,"05","任务栏美化",TaskbarSummary(),(!testing && TaskbarSession.ExternalBackground) || taskbar.Mode!=BarMode.Normal,OpenTaskSheet);
                AddTool(cards,cell,"06","桌面壁纸",HasWallpaper?"点击停止，恢复原桌面":"预览并选择一张壁纸",HasWallpaper,delegate{if(!HasWallpaper)Go(0);else{StopWallpaper();Draw();}});
                AddTool(cards,cell,"07","图标隐藏","双击桌面空白处，隐藏或显示图标",icons.Enabled,ToggleIcons);
            }else{
                bool compact=w<960;
                foreach(string s in new[]{"全部","收藏","图片","视频",BuiltInTab}){
                    if(s=="收藏" || s=="视频"){AddRatingTab(filters,s,compact?76:84);continue;}
                    var f=UI.Btn(s,delegate{ResetWorkshopRating();filter=s;Draw();},filter==s,compact?60:75);f.Height=30;
                    UI.Space(f,8,0,0,12);filters.Children.Add(f);
                }
                AddRatingTab(filters,"Wallpaper Engine",178);
                AddMotionBgsTab(filters);
                if(filter==MotionBgsName){
                    MotionCards(cards,cell);
                    MotionBgsPage(section,cards.Children.Count==0);
                    return;
                }
                if(filter==BuiltInTab){
                    AddBuiltIns(cards,cell);
                }else{
                    WorkshopToolbar(section);
                    if(filter=="收藏"){
                        if(VisibleRating==WorkshopRating.Everyone)
                            foreach(var entry in lib.Items.Where(i=>i.Starred && Matches(i.Title+" "+i.Category+" "+i.Info)))
                                cards.Children.Add(Card(entry,cell));
                        WorkshopCards(cards,cell);return;
                    }
                    if(filter=="Wallpaper Engine"){
                        WorkshopCards(cards,cell);
                        return;
                    }
                    var add=UI.Btn("＋   导入图片或视频",PickFiles,false,cell);
                    add.Height=cell*.5625;add.FontSize=16;UI.Space(add,9,8,9,12);cards.Children.Add(add);
                    var registeredMotion=MotionPage?MotionCards(cards,cell):null;
                    foreach(var item in lib.Items){
                        if(VisibleRating!=WorkshopRating.Everyone || item.Id!=0)continue;
                        WorkshopItem clip;
                        if(registeredMotion!=null && registeredMotion.TryGetValue(item,out clip)){
                            AddMotionCard(cards,cell,clip,true);
                            continue;
                        }
                        if(filter!="全部" && filter!=item.Category)continue;
                        if(!Matches(item.Title+" "+item.Category+" "+item.Info))continue;
                        cards.Children.Add(Card(item,cell));
                    }
                    WorkshopCards(cards,cell);
                    // Keep personal and Workshop entries first, regardless of favorite state.
                    if(filter=="全部")AddBuiltIns(cards,cell);
                }
            }
            if(cards.Children.Count==0 || (page==1 && filter!=BuiltInTab && cards.Children.Count==1 && !workshopBusy)){
                var tip=UI.T("没有匹配项，试试其他关键词或分类。",14,"#DFECFF");
                UI.Space(tip,18,48);cards.Children.Add(tip);
            }
        }
        bool Matches(string s){return s.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0;}
        async void WarmBuiltInCards(){
            if(thumbnails==null)thumbnails=new System.Threading.CancellationTokenSource();
            var token=thumbnails.Token;
            foreach(var item in lib.Items.Where(s=>s.Id>0 && s.Thumbnail==null).ToArray()){
                if(token.IsCancellationRequested || page==1 || !IsVisible || closing)return;
                try{await item.LoadThumbnail(token);}
                catch(OperationCanceledException){return;}
                catch(Exception){/* Show a per-card error only if the list is actually opened. */}
            }
        }
        void ReleaseThumbnails(){
            if(thumbnails!=null){thumbnails.Cancel();thumbnails.Dispose();thumbnails=null;}
            foreach(var item in lib.Items)item.ReleasePreview();
        }
        async void FillThumbnail(Scene item,Image picture,Grid card){
            int generation=viewGeneration;
            if(thumbnails==null)thumbnails=new System.Threading.CancellationTokenSource();
            try{
                var source=await item.LoadThumbnail(thumbnails.Token);
                if(!closing && generation==viewGeneration)picture.Source=source;
            }catch(OperationCanceledException){}
            catch(Exception){
                if(!closing && generation==viewGeneration)card.Children.Insert(0,UI.T("文件不可用",12));
            }
        }
        Grid Card(Scene item,double w){
            var card=new Grid{Width=w,Height=w*.5625,Background=UI.B("#1A2233"),Cursor=Cursors.Hand,Tag=item};
            UI.Round(card,14);UI.Space(card,9,8,9,12);
            try{
                if(!item.Video){
                    var picture=new Image{Source=item.Thumbnail,HorizontalAlignment=HorizontalAlignment.Center,
                        VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.UniformToFill};
                    card.Children.Add(picture);
                    if(picture.Source==null)FillThumbnail(item,picture,card);
                }
                else {
                    var icon=UI.T("▶",28,"#D1E6FF");icon.HorizontalAlignment=HorizontalAlignment.Center;card.Children.Add(icon);
                    if(page==1 && (filter=="全部" || filter=="视频" || filter=="收藏"))
                        AttachLive(LocalItem(item),card,false);
                }
            }catch{card.Children.Add(UI.T("文件不可用",12));}
            card.Children.Add(new Border{Background=UI.Shade()});
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(15,0,12,13)};
            info.Children.Add(UI.T(item.Title,15,"#FFFFFF",true));info.Children.Add(UI.T(item.Info,11,"#CBD4E6"));
            card.Children.Add(info);
            if(item.Starred){
                var heart=UI.T("♥",20,"#FFC0D5");heart.HorizontalAlignment=HorizontalAlignment.Right;heart.VerticalAlignment=VerticalAlignment.Top;
                UI.Space(heart,0,8,12);card.Children.Add(heart);
            }
            Hover(card);
            card.MouseLeftButtonUp+=delegate{LocalPreview(item);};
            if(item.Id==0)card.ContextMenu=LocalMenu(item);
            return card;
        }
        ContextMenu LocalMenu(Scene item){
            return LibraryMenu(delegate{
                if(applied==item)StopWallpaper();
                lib.Items.Remove(item);index=0;Save();Draw();
            });
        }
        ContextMenu LibraryMenu(Action onRemove){
            var menu=new ContextMenu{Background=Brushes.Transparent,BorderThickness=new Thickness(0),
                HasDropShadow=false,Padding=new Thickness(0),FontFamily=FontFamily};
            menu.Template=new ControlTemplate(typeof(ContextMenu)){
                VisualTree=new FrameworkElementFactory(typeof(ItemsPresenter))};
            var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty,"Header");
            var remove=new MenuItem{Template=new ControlTemplate(typeof(MenuItem)){VisualTree=presenter}};
            System.Windows.Automation.AutomationProperties.SetName(remove,"从壁纸库移出，保留原文件");
            var wrap=new Grid{Width=234,Height=94};
            remove.Header=wrap;
            remove.Loaded+=delegate{
                if(wrap.Children.Count!=0)return;
                var glass=WidgetGlass(210,70,19,false);
                glass.Margin=new Thickness(12);
                glass.Children.Add(new Border{CornerRadius=new CornerRadius(19),
                    Background=Gradient(120,"#51203D5B","#89203857","#73202748")});
                var hover=UI.Box("#32E0F4FF",15,null);
                hover.Margin=new Thickness(5);hover.Opacity=0;
                glass.Children.Add(hover);
                var row=UI.Row();UI.Space(row,17);
                var glyph=Pane(Glyph("M4 3 H20 Q22 3 22 5 V19 Q22 21 20 21 H4 Q2 21 2 19 V5 Q2 3 4 3 Z M7 12 H17",17,"#FFE2DE",2),11);
                glyph.Width=glyph.Height=35;glyph.Background=Gradient(135,"#75EF969D","#3DB67488");
                row.Children.Add(glyph);
                var words=new StackPanel();UI.Space(words,12);
                words.Children.Add(UI.T("从壁纸库移出",15,"#FFFFFF",true));
                var sub=UI.T("保留原文件",12,"#D7E7FB");UI.Space(sub,0,3);
                words.Children.Add(sub);row.Children.Add(words);glass.Children.Add(row);
                wrap.Children.Add(glass);
                Action highlight=delegate{
                    hover.BeginAnimation(OpacityProperty,new DoubleAnimation(
                        remove.IsMouseOver || remove.IsKeyboardFocused?1:0,TimeSpan.FromMilliseconds(115)));
                };
                remove.MouseEnter+=delegate{highlight();};remove.MouseLeave+=delegate{highlight();};
                remove.IsKeyboardFocusedChanged+=delegate{highlight();};highlight();
            };
            remove.Click+=delegate{onRemove();};
            menu.Items.Add(remove);
            return menu;
        }
        void Hover(FrameworkElement box){
            var scale=new ScaleTransform(1,1);box.RenderTransformOrigin=new Point(.5,.5);box.RenderTransform=scale;
            Action<double> change=delegate(double value){
                var move=new DoubleAnimation(value,TimeSpan.FromMilliseconds(140));
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,move);scale.BeginAnimation(ScaleTransform.ScaleYProperty,move);
            };
            box.MouseEnter+=delegate{change(1.035);};box.MouseLeave+=delegate{change(1);};
        }
        void AlignDock(int alignment){
            int previous=lib.DockAlign;
            bool locked=lib.DockLocked;
            var x=lib.DockX;var y=lib.DockY;
            lib.DockAlign=alignment;lib.DockLocked=true;
            lib.DockX=lib.DockY=null;
            if(!Save()){
                lib.DockAlign=previous;lib.DockLocked=locked;
                lib.DockX=x;lib.DockY=y;
                return;
            }
            if(tools.Dock!=null)tools.Dock.ApplyAlignment();
            Draw();
        }
        void TogglePositionLock(bool dock){
            if(dock)lib.DockLocked=!lib.DockLocked;else lib.ClockLocked=!lib.ClockLocked;
            if(!Save()){
                if(dock)lib.DockLocked=!lib.DockLocked;else lib.ClockLocked=!lib.ClockLocked;
                return;
            }
            if(dock && tools.Dock!=null)tools.Dock.RefreshPositionLock();
            Draw();
        }
        static Border ToolSwitch(bool on,bool small){
            var knob=UI.Box("#FFFFFF",10,null);knob.Width=knob.Height=small?13:15;
            knob.HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
            knob.Effect=new DropShadowEffect{BlurRadius=4,ShadowDepth=1,Opacity=.28};
            var track=UI.Box(on?"#519DFF":"#66314766",13,knob,small?2:3);
            track.BorderBrush=UI.B("#54E7F2FF");track.BorderThickness=new Thickness(1);
            track.Width=small?33:39;track.Height=small?19:23;
            return track;
        }
        Button PositionLock(bool dock){
            bool locked=dock?lib.DockLocked:lib.ClockLocked;
            var button=UI.Btn("",()=>TogglePositionLock(dock),false,94);
            button.Height=25;button.Background=Brushes.Transparent;
            button.HorizontalAlignment=HorizontalAlignment.Right;
            var row=UI.Row();
            var label=UI.T("锁定位置",12,"#F4F9FF");
            UI.Space(label,0,0,6);row.Children.Add(label);row.Children.Add(ToolSwitch(locked,true));
            button.Content=row;
            button.ToolTip=locked?"关闭后可拖动":dock?"固定当前位置，选择对齐方式也会自动锁定":"固定时钟当前位置";
            System.Windows.Automation.AutomationProperties.SetName(button,(dock?"Dock":"桌面时钟")+" 锁定位置");
            System.Windows.Automation.AutomationProperties.SetHelpText(button,locked?"已锁定":"可拖动");
            button.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;};
            return button;
        }
        void AddTool(Panel cards,double w,string no,string title,string desc,bool on,Action act){
            if(!Matches(title+desc+(no=="01"?" 居左 居中 居右 锁定位置":no=="03"?" 锁定位置":"")+(no=="05"?"任务栏透明 始终显示 自动隐藏 全部隐藏":"")))return;
            int n=int.Parse(no)-1;
            string[] paths={
                "M3 4 H21 Q23 4 23 6 V18 Q23 20 21 20 H3 Q1 20 1 18 V6 Q1 4 3 4 Z M6 15 H8 M11 15 H13 M16 15 H18",
                "M9 18 V5 L21 2 V15 M9 18 A3.5 3 0 1 0 9 18.1 M21 15 A3.5 3 0 1 0 21 15.1 M9 9 L21 6",
                "M12 2 A10 10 0 1 0 12.1 2 M12 6 V12 L16 15",
                "M9 4 Q10 12 17 13 Q10 14 9 22 Q8 14 1 13 Q8 12 9 4 Z M19 1 V7 M16 4 H22 M19 17 V21 M17 19 H21",
                "M3 3 H21 Q23 3 23 5 V19 Q23 21 21 21 H3 Q1 21 1 19 V5 Q1 3 3 3 Z M1 14 H23 M5 17.5 H6 M10 17.5 H11 M17 17.5 H19",
                "M3 3 H21 Q23 3 23 5 V19 Q23 21 21 21 H3 Q1 21 1 19 V5 Q1 3 3 3 Z M1 17 L7 11 L13 16 L18 9 L23 15 M8 7 A1.4 1.4 0 1 0 8.1 7",
                "M2 2 L22 22 M9 5 Q17 3 23 12 Q21 15 19 16 M15 19 Q7 21 1 12 Q3 9 5 8 M9 10 A3.6 3.6 0 0 0 14 15"
            };
            string[] tones={"96D7FF","F1AAFF","8EF0DF","FFD6A6","ACB6FF","A9D9FE","91E2D6"};
            bool compact=ActualHeight<635;
            var grid=new Grid{Margin=new Thickness(18,compact?11:16,18,compact?11:16)};
            var glyph=Glyph(paths[n],19,"#F6FAFF",1.9);
            var tile=Pane(glyph,12);
            tile.Background=Gradient(130,"#A0"+tones[n],"#45"+tones[n]);
            tile.Width=tile.Height=compact?32:37;tile.VerticalAlignment=VerticalAlignment.Top;tile.HorizontalAlignment=HorizontalAlignment.Left;
            grid.Children.Add(tile);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom};
            var heading=UI.T(title,compact?16:17,"#FFFFFF",true);
            if(n==0 || n==2){
                var titleRow=new Grid();
                heading.HorizontalAlignment=HorizontalAlignment.Left;
                titleRow.Children.Add(heading);titleRow.Children.Add(PositionLock(n==0));
                words.Children.Add(titleRow);
            }else words.Children.Add(heading);
            if(n==0){
                var positions=UI.Row();
                string[] labels={"居左","居中","居右"};
                for(int i=0;i<labels.Length;i++){
                    int alignment=i-1;
                    bool selected=!lib.DockX.HasValue && alignment==lib.DockAlign;
                    var option=UI.Btn(labels[i],()=>AlignDock(alignment),selected,56);
                    option.Height=compact?23:25;option.FontSize=12;
                    if(!selected)option.Background=Brushes.Transparent;
                    option.ToolTip=labels[i]+"并锁定位置";
                    System.Windows.Automation.AutomationProperties.SetName(option,"Dock "+labels[i]);
                    positions.Children.Add(option);
                }
                var alignBar=Pane(positions,16,2,1);
                alignBar.HorizontalAlignment=HorizontalAlignment.Left;
                alignBar.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;};
                UI.Space(alignBar,0,compact?3:6);words.Children.Add(alignBar);
            }else{
                var sub=UI.T(desc,12,"#E4EEFF");
                if(n==2){sub.Height=compact?29:31;UI.Space(sub,0,compact?3:6);}
                else UI.Space(sub,0,5);
                words.Children.Add(sub);
            }
            grid.Children.Add(words);
            if(n==4){
                var more=Pane(Glyph(rightArrow,12,"#FFFFFF",2.1),14);
                more.Width=more.Height=27;more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Top;
                more.Background=UI.B(on?"#BA509FFF":"#48233352");UI.Space(more,0,3);
                grid.Children.Add(more);
            }else{
                var track=ToolSwitch(on,false);
                track.VerticalAlignment=VerticalAlignment.Top;track.HorizontalAlignment=HorizontalAlignment.Right;
                UI.Space(track,0,5);grid.Children.Add(track);
            }
            var panel=FrostedControl(Pane(grid,24,0,2),tones[n],false);panel.Width=w;
            panel.Height=Math.Max(125,Math.Min(158,(ActualHeight-226)/2));
            panel.Cursor=Cursors.Hand;UI.Space(panel,9,8,9,12);
            panel.MouseLeftButtonUp+=delegate{act();};Hover(panel);cards.Children.Add(panel);
        }
        void PickFiles(){
            var dlg=new OpenFileDialog{Multiselect=true,Filter="图片与视频|*.png;*.jpg;*.jpeg;*.bmp;*.mp4;*.wmv;*.m4v"};
            if(dlg.ShowDialog(this)==true)Import(dlg.FileNames);
        }
        void Import(string[] paths){
            int count=0;
            foreach(var path in paths)try{if(lib.Import(path)!=null)count++;}catch{}
            if(count>0){Save();Go(1);}
            Notify("已识别 "+count+" 项，跳过 "+(paths.Length-count)+" 项。原文件保留在原处。");
        }
        void ToggleEffects(){
            lib.Effects=!lib.Effects;
            if(desktop!=null)desktop.SetEffects(lib.Effects);
            Save();Draw();
        }
        void DetachWallpaper(){
            if(desktop!=null)desktop.Close();
            desktop=null;applied=null;pendingVideo=null;
        }
        void StopWallpaper(){
            DetachWallpaper();
            // Shutting down releases the renderer but keeps the next sign-in selection.
            if(closing)return;
            ++wallpaperChoice;
            ReleaseEngine();
            engineHome=null;lib.EngineHomeId=null;lib.Login.Wallpaper=null;
            Save();SyncBackground(null);
            if(page==0 && !detail){ResetHome();Draw();}
        }
        void Apply(Scene item,bool fromLogin=false){
            if(applied==item){StopWallpaper();return;}
            Wallpaper next=null;
            try{
                if(desktop==null){
                    next=new Wallpaper(item,lib.Effects,delegate(string msg){
                        if(desktop==next){DetachWallpaper();if(IsVisible && page!=1)Go(1);Notify(msg);}
                    });
                    if(!next.Attach(fromLogin))throw new InvalidOperationException();
                    desktop=next;
                }else desktop.Replace(item,lib.Effects);
                applied=item;
                if(item.Video && item.Origin==null && !lib.Items.Contains(item))lib.Items.Add(item);
                SyncWorkshopSound();
                pendingVideo=item.Video?item:null;
                CommitNative(item,desktop.VideoReady,++wallpaperChoice,fromLogin);
                if(page==0 && !detail && !restoring){ResetHome();Draw();}
            }catch{if(next!=null)next.Close();if(!restoring)Notify("无法挂载桌面图层，请检查系统版本或其他壁纸软件。");}
        }
        Grid preferences;
        Button effectsOption,loginOption,savePreferences,closePreferences;
        void DismissPreferences(){
            if(preferences==null)return;
            if(desktop!=null)desktop.SetEffects(lib.Effects);
            root.Children.Remove(preferences);
            preferences=null;checkRelease=null;releaseNote=null;
            effectsOption=loginOption=savePreferences=closePreferences=null;
            body.Effect=top.Effect=null;
            body.IsEnabled=top.IsEnabled=true;
            AllowDrop=true;
            if(preview!=null)preview.Play(!paused && WindowState!=WindowState.Minimized);
        }
        void Settings(){
            if(preferences!=null || taskSheet!=null)return;
            bool effects=lib.Effects,login=loginEnabled;
            var layer=new Grid{Background=UI.B("#66061126")};
            preferences=layer;
            KeyboardNavigation.SetTabNavigation(layer,KeyboardNavigationMode.Cycle);
            layer.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.OriginalSource==layer){e.Handled=true;DismissPreferences();}
            };
            var card=WidgetGlass(472,407,28,false);
            card.Width=472;card.Height=407;
            card.Children.Add(new Border{CornerRadius=new CornerRadius(28),
                Background=Gradient(119,"#28193454","#7523385C","#621C284F","#352C5067")});
            var panel=new StackPanel{Margin=new Thickness(28,22,28,0)};
            var head=new Grid{Height=40};
            head.Children.Add(UI.T("偏好设置",22,"#FFFFFF",true));
            closePreferences=RoundButton("M5 5 L19 19 M19 5 L5 19","关闭",32,12,DismissPreferences);
            closePreferences.HorizontalAlignment=HorizontalAlignment.Right;
            System.Windows.Automation.AutomationProperties.SetName(closePreferences,"关闭偏好设置");
            head.Children.Add(closePreferences);panel.Children.Add(head);

            effectsOption=GlassSwitch("星光特效",delegate{
                effects=!effects;PaintSwitch(effectsOption,effects,!testing);
                if(desktop!=null)desktop.SetEffects(effects);
            });
            loginOption=GlassSwitch("登录时启动",delegate{
                login=!login;PaintSwitch(loginOption,login,!testing);
            });
            PaintSwitch(effectsOption,effects,false);
            PaintSwitch(loginOption,login,false);
            var rows=new StackPanel{Margin=new Thickness(17,2,14,2)};
            rows.Children.Add(TaskRow("M10 3 Q11 11 19 12 Q11 13 10 21 Q9 13 1 12 Q9 11 10 3 Z M19 1 V7 M16 4 H22 M19 17 V21 M17 19 H21",
                "星光特效","在内置壁纸上显示星光与流星",effectsOption));
            rows.Children.Add(new Border{Height=1,Margin=new Thickness(52,0,5,0),
                Background=Gradient(0,"#49E4F1FF","#1BD3E8FF")});
            rows.Children.Add(TaskRow("M12 2 V12 M6 5 A9 9 0 1 0 18 5",
                "登录时启动","后台恢复壁纸和组件，主界面收在托盘",loginOption));
            rows.Children.Add(new Border{Height=1,Margin=new Thickness(52,0,5,0),
                Background=Gradient(0,"#49E4F1FF","#1BD3E8FF")});
            rows.Children.Add(UpdateRow());
            var group=Pane(rows,19);
            group.Background=Gradient(117,"#4C192F52","#66102242","#501C3151");
            group.BorderBrush=Gradient(118,"#63E5F3FF","#20E5F4FF","#43D1EBFF");
            UI.Space(group,0,14);panel.Children.Add(group);

            var error=UI.T("",12,"#FFE0BC");
            error.ToolTip=null;error.Visibility=Visibility.Collapsed;
            error.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Space(error,0,9);panel.Children.Add(error);
            savePreferences=UI.Btn("保存",delegate{
                try{if(login!=loginEnabled)ChangeLogin(login);}
                catch(OperationCanceledException){
                    login=loginEnabled;PaintSwitch(loginOption,login,false);error.Visibility=Visibility.Collapsed;return;
                }
                catch(Exception ex){
                    error.Text=ex.Message;error.ToolTip=ex.Message;error.Visibility=Visibility.Visible;
                    card.Height=435;return;
                }
                lib.Effects=effects;Save();DismissPreferences();Draw();
            },true);
            savePreferences.HorizontalAlignment=HorizontalAlignment.Stretch;
            savePreferences.Width=Double.NaN;savePreferences.Height=42;savePreferences.FontSize=15;
            savePreferences.Background=Gradient(110,"#FAFFFFFF","#E0F1FF","#F0EDFF");
            UI.Space(savePreferences,0,19);panel.Children.Add(savePreferences);
            card.Children.Add(panel);layer.Children.Add(card);
            var blur=new BlurEffect{Radius=10,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Performance};
            blur.Freeze();body.Effect=top.Effect=blur;
            body.IsEnabled=top.IsEnabled=false;AllowDrop=false;
            if(preview!=null)preview.Play(false);
            root.Children.Add(layer);
            if(!testing)UI.Fade(layer);
            effectsOption.Focus();
        }
    }
}


