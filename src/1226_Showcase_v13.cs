using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Immersion {
    internal partial class Main {
        // Stationary grain on the glass only. Never sample or blur the foreground UI.
        // Do not rasterize home/launcher artwork on the login path.
        static Brush frostGrain,feather,tabFeather,cardFeather,padFeather;
        static Brush FrostGrain {get{return frostGrain??(frostGrain=Grain());}}
        static Brush Grain(){
            const int size=192;
            var pixels=new byte[size*size*4];
            var random=new Random(226);
            for(int i=0;i<pixels.Length;i+=4){
                double z=random.NextDouble()+random.NextDouble()+random.NextDouble()-1.5;
                byte value=z>0?(byte)255:(byte)0;
                pixels[i]=pixels[i+1]=pixels[i+2]=value;
                pixels[i+3]=(byte)(Math.Abs(z)*23);
            }
            var map=System.Windows.Media.Imaging.BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);
            map.Freeze();
            var tile=new ImageBrush(map){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
                Viewport=new Rect(0,0,size,size),Stretch=Stretch.Fill};
            tile.Freeze();return tile;
        }
        readonly System.Collections.Generic.Dictionary<int,Brush> diffusion=new System.Collections.Generic.Dictionary<int,Brush>();
        Brush DiffuseImage(){
            int sourceId=skyId>0?skyId:1; // Widgets may appear before the main window.
            Brush cached;
            if(diffusion.TryGetValue(sourceId,out cached))return cached;
            var picture=new Image{Width=360,Height=204,Source=lib.Items[sourceId-1].Load(360),
                Stretch=Stretch.UniformToFill,Effect=new BlurEffect{Radius=17,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Quality}};
            picture.Measure(new Size(360,204));picture.Arrange(new Rect(0,0,360,204));picture.UpdateLayout();
            var map=new System.Windows.Media.Imaging.RenderTargetBitmap(360,204,96,96,PixelFormats.Pbgra32);
            map.Render(picture);map.Freeze();
            var wash=new ImageBrush(map){Viewbox=new Rect(.055,.10,.89,.80),Stretch=Stretch.Fill,Opacity=.59};
            wash.Freeze();diffusion[sourceId]=wash;return wash;
        }
        // One continuous opacity ramp from the milky edge to the tinted center.
        static Brush Feather {get{return feather??(feather=EdgeMask(596,226,16,32));}}
        static Brush TabFeather {get{return tabFeather??(tabFeather=EdgeMask(412,52,26,16));}}
        static Brush CardFeather {get{return cardFeather??(cardFeather=EdgeMask(304,158,24,31));}}
        static Brush PadFeather {get{return padFeather??(padFeather=EdgeMask(450,270,16,36));}}
        internal void FrostLaunchpad(Grid host){
            var baseLayer=UI.Box("#E224354E",32,null);
            host.Children.Add(baseLayer);
            var shell=UI.Box("#00000000",32,null);
            MatteFinish(host,shell);
            var contrast=UI.Box("#00000000",32,null);
            contrast.IsHitTestVisible=false;
            contrast.Background=Gradient(115,"#4220395A","#65101C39","#4F14203B","#4D25293D");
            host.Children.Add(contrast);
            var edge=new Border{CornerRadius=new CornerRadius(32),OpacityMask=PadFeather,
                Background=Gradient(118,"#83EDF9FF","#56BEDFFF","#69F2F6FF","#40BDD6F7","#70D8EBFF"),
                IsHitTestVisible=false};
            host.Children.Add(edge);
            host.Children.Add(new Border{CornerRadius=new CornerRadius(32),OpacityMask=PadFeather,
                Background=FrostGrain,Opacity=.58,BorderThickness=new Thickness(1),
                BorderBrush=Gradient(110,"#ADF5FAFF","#55E4F5FF","#8CE9F9FF"),IsHitTestVisible=false});
        }
        static Brush EdgeMask(int w,int h,double radius,double reach){
            var pixels=new byte[w*h*4];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                double dx=Math.Abs(x+.5-w*.5)-(w*.5-radius);
                double dy=Math.Abs(y+.5-h*.5)-(h*.5-radius);
                double a=Math.Max(dx,0),b=Math.Max(dy,0);
                double inside=radius-Math.Sqrt(a*a+b*b)-Math.Min(0,Math.Max(dx,dy));
                double t=Math.Max(0,Math.Min(1,inside/reach));
                double alpha=1-t*t*(3-2*t);
                pixels[4*(y*w+x)+3]=(byte)Math.Round(255*alpha*alpha);
            }
            var map=System.Windows.Media.Imaging.BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
            map.Freeze();
            var mask=new ImageBrush(map){Stretch=Stretch.Fill};mask.Freeze();return mask;
        }
        Border navWash;
        Grid FrostedControl(Border content,string tone,bool isTab){
            var host=new Grid();
            double r=isTab?26:24;
            var mask=isTab?TabFeather:CardFeather;
            var wash=UI.Box("#00000000",r,null);wash.IsHitTestVisible=false;
            if(isTab)navWash=wash;
            else wash.Background=DiffuseImage();
            wash.Opacity=isTab?.54:.53;host.Children.Add(wash);
            var tint=UI.Box("#00000000",r,null);tint.IsHitTestVisible=false;
            tint.Background=Gradient(118,"#67"+tone,"#25"+tone,"#4B6384B0","#4D29365B");
            host.Children.Add(tint);
            host.Children.Add(new Border{CornerRadius=new CornerRadius(r),OpacityMask=mask,
                Background=Gradient(104,"#78F5FCFF","#51B9DEFF","#75E1ECFF","#57BCD3ED","#78D9ECFF"),
                IsHitTestVisible=false});
            host.Children.Add(new Border{CornerRadius=new CornerRadius(r),Background=FrostGrain,Opacity=.86,IsHitTestVisible=false});
            host.Children.Add(new Border{CornerRadius=new CornerRadius(r),OpacityMask=mask,Background=FrostGrain,Opacity=.24,IsHitTestVisible=false});
            content.Background=Gradient(115,"#190D1E35","#36203355","#4C0E1526","#46162036");
            content.BorderBrush=Gradient(120,"#87FAFDFF","#38D7EDFF","#4AE1EFFF","#29CEDDFE","#68F3F9FF");
            host.Children.Add(content);
            return host;
        }
        void MatteFinish(Grid host,Border shell){
            var baseLayer=UI.Box("#00000000",32,null);
            baseLayer.Background=DiffuseImage();baseLayer.IsHitTestVisible=false;
            host.Children.Add(baseLayer);
            var tint=UI.Box("#00000000",32,null);
            tint.Background=Gradient(110,"#50DCEBFF","#2AC8D8F6","#4C6F7B9D","#307289B3");
            tint.IsHitTestVisible=false;host.Children.Add(tint);
            var edge=new Border{CornerRadius=new CornerRadius(32),OpacityMask=Feather,
                Background=Gradient(104,"#80F5FCFF","#51B9DEFF","#75E1ECFF","#57BCD3ED","#78D9ECFF"),
                IsHitTestVisible=false};
            host.Children.Add(edge);
            var dust=UI.Box("#00000000",32,null);
            dust.Background=FrostGrain;dust.Opacity=.79;dust.IsHitTestVisible=false;
            host.Children.Add(dust);
            host.Children.Add(new Border{CornerRadius=new CornerRadius(32),OpacityMask=Feather,
                Background=FrostGrain,Opacity=.29,IsHitTestVisible=false});
            shell.Background=Gradient(115,"#07FFFFFF","#300F1F40","#560E1526","#58161C33");
            shell.BorderBrush=Gradient(120,"#71FAFDFF","#38D7EDFF","#4AE1EFFF","#29CEDDFE","#5EF3F9FF");
            host.Children.Add(shell);
        }
        readonly System.Collections.Generic.List<Scene> homeItems=new System.Collections.Generic.List<Scene>();
        Scene engineHome;
        void RememberEngineHome(WorkshopItem item){
            lib.EngineHomeId=item.Id;
            engineHome=new Scene{Origin=item,Title=item.Title,FileName=item.Preview,Category=item.Type,PhotoSize="本地封面"};
        }
        void ResetHome(){
            index=0;
            homeItems.Clear();
            var lead=applied??engineHome;
            if(lead!=null)homeItems.Add(lead);
            foreach(var scene in lib.Items)if(scene.Id>0 && scene!=lead)homeItems.Add(scene);
        }
        void AdvanceHome(){
            var old=homeItems[index];
            index=(index+1)%homeItems.Count;
            var next=homeItems[index];
            // A video and a still have different WPF elements. Replace the player at that boundary.
            if(old.Id==0 || next.Id==0 || preview==null){Draw();return;}
            Backdrop();refreshHome(next);
        }
        void WarmPreview(){
            var following=homeItems[(index+1)%homeItems.Count];
            // The visual keeps its own source during crossfade. Retain only the
            // current image and the next one instead of twelve decoded bitmaps.
            foreach(var item in homeItems)
                if(item!=following && item!=homeItems[index])item.ReleasePreview();
            if(following.Video || following.Id==0)return;
            System.Threading.Tasks.Task.Run(delegate{try{following.QuickView();}catch{}});
        }
        void Home(){
            Scene item=detail?lib.Items[index]:homeItems[index];
            var pageGrid=new Grid{Margin=new Thickness(44,104,44,31)};
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2.22,GridUnitType.Star)});
            layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=270,MaxWidth=430});
            var shell=Pane(layout,32,13);
            var shadow=UI.Box("#3306102A",32,null);
            shadow.Effect=new DropShadowEffect{BlurRadius=30,Direction=270,Opacity=.32,ShadowDepth=10,Color=Color.FromRgb(7,15,39)};
            pageGrid.Children.Add(shadow);
            MatteFinish(pageGrid,shell);
            var stage=new Grid{Background=UI.B("#1A2437")};UI.Round(stage,21);
            layout.Children.Add(stage);
            try{
                bool rapid=!detail && item.Id>0;
                if(item==engineHome && (item.FileName==null || !System.IO.File.Exists(item.FileName))){
                    var empty=UI.T("暂无本地预览",16);empty.HorizontalAlignment=HorizontalAlignment.Center;stage.Children.Add(empty);
                }else{
                preview=new Player(item,lib.Effects,Notify,rapid);stage.Children.Add(preview);
                if(paused)preview.Play(false);
                if(IsVisible && !rapid)UI.Fade(preview);
                }
            }catch{Notify("无法读取壁纸，请检查文件是否移动。");}
            var tag=UI.Row();
            var light=UI.Box("#8AFFD6",6,null);light.Height=light.Width=7;
            light.Effect=new DropShadowEffect{Color=UI.B("#71FFCF").Color,ShadowDepth=0,BlurRadius=8,Opacity=.86};
            tag.Children.Add(light);
            var state=UI.T("动态预览",12,"#F3F7FF",true);UI.Space(state,8);tag.Children.Add(state);
            var badge=Pane(tag,17);badge.Padding=new Thickness(13,7,13,7);badge.Background=UI.B("#7730405D");
            badge.HorizontalAlignment=HorizontalAlignment.Left;badge.VerticalAlignment=VerticalAlignment.Top;
            UI.Space(badge,18,18);stage.Children.Add(badge);
            bool rotating=!detail;
            bool dynamic=rotating || item.Video || (item.Id>0 && lib.Effects);
            if(dynamic){
                var pause=RoundButton(pauseIcon,"暂停或继续预览",38,15,delegate{});
                pause.HorizontalAlignment=HorizontalAlignment.Right;pause.VerticalAlignment=VerticalAlignment.Bottom;
                UI.Space(pause,0,0,18,18);pause.Background=UI.B("#8C283653");stage.Children.Add(pause);
                Action update=delegate{
                    pause.Content=Glyph(paused?playIcon:pauseIcon,15,"#FFFFFF",2.6);
                    state.Text=paused?"暂停预览":"动态预览";light.Background=UI.B(paused?"#FFE4AA":"#8AFFD6");
                };
                pause.Click+=delegate{paused=!paused;if(preview!=null)preview.Play(!paused);update();};
                update();
            }else{state.Text="静态预览";light.Background=UI.B("#AFDFFF");}
            if(detail){
                var back=UI.Btn("‹   返回列表",delegate{Go(returnPage);},false,110);
                back.Background=UI.B("#9627334D");back.HorizontalAlignment=HorizontalAlignment.Left;back.VerticalAlignment=VerticalAlignment.Bottom;
                UI.Space(back,18,0,0,18);stage.Children.Add(back);
            }
            var side=new Grid{Margin=new Thickness(28,18,16,18)};
            Grid.SetColumn(side,1);layout.Children.Add(side);
            var header=new Grid{VerticalAlignment=VerticalAlignment.Top};
            var meta=UI.Row();meta.HorizontalAlignment=HorizontalAlignment.Left;
            meta.Children.Add(Glyph("M12 1 Q13 11 23 12 Q13 13 12 23 Q11 13 1 12 Q11 11 12 1 Z",17,"#DDF5FF"));
            var category=UI.T(item.Origin!=null?"Wallpaper Engine":item.Id>0?"内置精选":"本地壁纸",13,"#E8F3FF",true);UI.Space(category,9);meta.Children.Add(category);
            header.Children.Add(meta);
            var fav=RoundButton(heart,"收藏或取消收藏",38,18,delegate{});
            fav.HorizontalAlignment=HorizontalAlignment.Right;
            Action paint=delegate{
                if(item.Origin!=null)item.Starred=lib.WorkshopStars.Contains(item.Origin.Id);
                var icon=Glyph(heart,18,item.Starred?"#FFACCC":"#FFFFFF");
                if(item.Starred)icon.Fill=UI.B("#FFACCC");
                fav.Content=icon;fav.ToolTip=item.Starred?"取消收藏":"加入我的壁纸";
            };
            fav.Click+=delegate{
                item.Starred=!item.Starred;
                if(item.Origin!=null){
                    if(item.Starred)lib.WorkshopStars.Add(item.Origin.Id);else lib.WorkshopStars.Remove(item.Origin.Id);
                }
                Save();paint();
            };paint();header.Children.Add(fav);
            side.Children.Add(header);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,0,58)};
            var name=UI.T(item.Title,33,"#FFFFFF",true);
            name.ToolTip=item.Title;info.Children.Add(name);
            var tags=UI.Row();UI.Space(tags,0,15);
            var resolution=UI.T(item.Resolution,12,"#EDF6FF");
            var kind=UI.T(item.Category,12,"#EDF6FF");
            foreach(var text in new[]{kind,resolution}){
                var chip=UI.Box("#20FFFFFF",10,text);chip.Padding=new Thickness(11,5,11,5);
                UI.Space(chip,0,0,7);tags.Children.Add(chip);
            }
            info.Children.Add(tags);
            var credit=UI.T(item.Credit??"",11,"#EDF6FF");UI.Space(credit,0,9);
            credit.Visibility=item.Credit==null?Visibility.Collapsed:Visibility.Visible;
            info.Children.Add(credit);side.Children.Add(info);
            var footer=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom};
            var step=new Grid();var controls=UI.Row();controls.HorizontalAlignment=HorizontalAlignment.Right;
            controls.Children.Add(RoundButton(leftArrow,"上一张",34,14,delegate{Move(-1);}));
            var next=RoundButton(rightArrow,"下一张",34,14,delegate{Move(1);});UI.Space(next,8);controls.Children.Add(next);
            var counter=UI.Row();counter.HorizontalAlignment=HorizontalAlignment.Left;
            var number=UI.T((index+1).ToString("00"),19,"#FFFFFF",true);counter.Children.Add(number);
            var total=UI.T("  /  "+(detail?lib.Items.Count:homeItems.Count).ToString("00"),13,"#BDCEE9");UI.Space(total,2,3);counter.Children.Add(total);
            step.Children.Add(counter);step.Children.Add(controls);footer.Children.Add(step);
            var wording=UI.T("",14,"#182B4A",true);
            Action updateApply=delegate{wording.Text=item==applied || (item==engineHome && EngineActive(item.Origin))?"停止壁纸":"设为桌面壁纸";};
            updateApply();
            var apply=UI.Btn("",async delegate{
                if(item==engineHome){
                    try{
                        if(EngineActive(item.Origin))StopWallpaper();
                        else if(!await SelectEngine(item.Origin,()=>false))Notify("请检查壁纸引擎和项目文件。");
                        else updateApply();
                    }catch(Exception){Notify("壁纸项目暂不可用。");}
                    return;
                }
                Apply(item);updateApply();
            },true);
            apply.Width=Double.NaN;apply.HorizontalAlignment=HorizontalAlignment.Stretch;apply.Height=46;
            apply.Background=Gradient(90,"#FFFFFF","#DDEBFF");UI.Space(apply,0,18);
            var caption=UI.Row();
            caption.Children.Add(Glyph("M2 3 H22 V17 H2 Z M12 17 V21 M7 21 H17",17,"#21365B"));
            UI.Space(wording,9);caption.Children.Add(wording);
            apply.Content=caption;footer.Children.Add(apply);side.Children.Add(footer);
            side.SizeChanged+=delegate{
                bool small=side.ActualHeight<296;
                name.FontSize=small?24:33;UI.Space(tags,0,small?7:15);
                UI.Space(info,0,0,0,small?44:58);
                apply.Height=small?36:46;UI.Space(apply,0,small?8:18);
            };
            body.Children.Add(pageGrid);
            if(rotating){
                var frost=(Border)pageGrid.Children[1];
                refreshHome=delegate(Scene nextItem){
                    item=nextItem;
                    preview.Crossfade(item);
                    frost.Background=DiffuseImage();
                    name.Text=item.Title;name.ToolTip=item.Title;
                    kind.Text=item.Category;resolution.Text=item.Resolution;
                    credit.Text=item.Credit??"";
                    credit.Visibility=item.Credit==null?Visibility.Collapsed:Visibility.Visible;
                    paint();
                    WarmPreview();
                    number.Text=(index+1).ToString("00");
                    updateApply();
                };
                cycle.Start();
                WarmPreview();
            }
        }
    }
}
