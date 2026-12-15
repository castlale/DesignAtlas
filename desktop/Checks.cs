using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesignAtlas;

// Debug only. Runs the actual WPF window without taking keyboard focus.
internal static partial class Checks
{
    internal static int Run(Application app, MainWindow window, string output)
    {
        Directory.CreateDirectory(output);
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left=-2400;
        window.Width=1320;
        window.Height=866;
        window.ContentRendered += async (_,_) =>
        {
            var log = new List<string>();
            var v=window.View;
            var b=v.Board;
            int exit=0;
            void Require(bool ok,string message)
            {
                if(!ok) throw new Exception(message);
                log.Add("PASS " + message);
            }
            async Task Click(Button button)
            {
                var peer = new ButtonAutomationPeer(button);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
            void Snapshot(string name,double scale=1,bool titleOnly=false)
            {
                window.UpdateLayout();
                var panel=window.Shell;
                var target=new RenderTargetBitmap((int)((titleOnly?280:panel.ActualWidth)*scale),(int)Math.Ceiling((titleOnly?50:panel.ActualHeight)*scale),
                    96*scale,96*scale,PixelFormats.Pbgra32);
                target.Render(panel);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(target));
                using var file=File.Create(Path.Combine(output,name+".png"));
                encoder.Save(file);
            }
            try
            {
                log.Add("DPI "+VisualTreeHelper.GetDpi(v).DpiScaleX);
                log.Add("System animation "+window.Animations);
                Require(window.TitleMark.Source is DrawingImage { Drawing: DrawingGroup, Width: 32, Height: 32 },
                    "title uses vector artwork independent of the Windows icon");
                IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject
                {
                    if(root is T typed) yield return typed;
                    for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                        foreach(var item in Children<T>(VisualTreeHelper.GetChild(root,i))) yield return item;
                }
                Button ReadButton(string label)=>Children<Button>(window.Reader).First(btn=>btn.IsVisible && btn.Content?.ToString()?.StartsWith(label)==true);
                if(window.Heading.Text.Contains("选稿"))
                {
                    window.UpdateLayout();
                    Snapshot("review-inbox");
                    await Click(ReadButton("选这版"));
                    if(Children<TextBlock>(window.Reader).Any(t=>t.Text.StartsWith("设计依据　/")))
                    {
                        await Click(ReadButton("隐藏圆点"));
                        Require(ReadButton("恢复试排").IsEnabled,"first edition inline comparison");
                        await Click(ReadButton("恢复试排"));
                        var reference=Children<Button>(window.Reader).First(b=>b.ToolTip?.ToString()=="并排查看原作与本稿");
                        await Click(reference);
                        Snapshot("review-comparison");
                        await Click(ReadButton("隐藏圆点"));
                        Require(ReadButton("恢复试排").IsEnabled,"toggle comparison asset");
                        await Click(ReadButton("下一件参考"));
                        Require(Children<TextBlock>(window.Reader).Any(t=>t.Text.Contains("图谱 001/01")),"next reference");
                        await Click(ReadButton("返回选稿"));
                        Require(ReadButton("已选中").IsEnabled,"selection survives comparing sources");
                        window.Width=940;window.Height=640;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Snapshot("review-small");
                        await Click(ReadButton("→"));
                        Require(Children<TextBlock>(window.Reader).Any(t=>t.Text=="本稿未引用图谱作品"),"no invented reference");
                        await Click(ReadButton("←"));
                        window.Width=1320;window.Height=866;
                        await Click(ReadButton("并排看"));
                        await Click(ReadButton("看 02 说明"));
                        Require(Children<TextBlock>(window.Reader).Any(t=>t.Text=="本稿未引用图谱作品"),"explanation follows preview");
                        await Click(ReadButton("看 01 说明"));
                    }
                    window.RegionChosen(0,"keep",new Rect(.15,.36,.18,.12));
                    window.RegionChosen(1,"change",new Rect(.6,.25,.15,.32));
                    window.UpdateLayout();
                    Snapshot("review-marked");
                    var linked=Directory.GetFiles(Path.Combine(output,"bridge"),"origin.json",SearchOption.AllDirectories).Any();
                    if(linked) Require(!Directory.GetFiles(Path.Combine(output,"bridge"),"wake-*.json",SearchOption.AllDirectories).Any(),"draft does not wake Codex");
                    await Click(ReadButton(linked?"确认并继续":"确认选择"));
                    var reply=Directory.GetFiles(Path.Combine(output,"bridge"),"reply.json",SearchOption.AllDirectories).Single();
                    Require(File.ReadAllText(reply).Contains("change"),"confirmed selections and regions written");
                    if(linked)
                    {
                        Require(!ReadButton("已确认").IsEnabled,"confirmation cannot be repeated");
                        for(int i=0;i<40 && !Children<TextBlock>(window.Reader).Any(t=>t.Text.Contains("模拟回稿"));i++)
                            await Task.Delay(200);
                        Require(Children<TextBlock>(window.Reader).Any(t=>t.Text.Contains("模拟回稿")),"new edition appears in original review");
                        window.UpdateLayout();
                        Snapshot("returned");
                    }
                    window.GoToSection("灵感",false);
                    window.UpdateLayout();
                }
                Require(window.Heading.Text.Contains("灵感"),"inspiration available");
                Snapshot("inspiration");
                var slider=Children<Slider>(window.Reader).Single();
                slider.Value=0;
                Snapshot("straight");
                await Click(ReadButton("看原作"));
                await Task.Delay(300);
                Snapshot("original");
                window.Animations=true;
                window.GoToSection("图谱");
                Require(window.Overlay.Children.Count>0,"section animation starts");
                await Task.Delay(450);
                Require(window.Overlay.Children.Count==0,"transition removed");
                window.Animations=false;
                Snapshot("index");
                Require(Children<UniformGrid>(window.Reader).Single().Children.Count==12,"Swiss works");
                await Click(Children<UniformGrid>(window.Reader).Single().Children.OfType<Button>().First());
                Snapshot("swiss");
                await Click(ReadButton("看图谱"));
                Require(window.Heading.Text=="图谱","return from study to index");
                var topicDir=Path.Combine(output,"topics");
                if(Directory.Exists(topicDir))
                {
                    var incoming=Path.Combine(output,"incoming-003");
                    if(Directory.Exists(incoming))
                    {
                        Require(!Children<Button>(window.Reader).Any(btn=>btn.Content?.ToString()?.StartsWith("003  ")==true),"staged topic hidden");
                        Directory.Move(incoming,Path.Combine(topicDir,"003"));
                        window.GoToSection("图谱",false);
                        window.UpdateLayout();
                        await Click(ReadButton("003  "));
                        window.UpdateLayout();
                        Require(Children<UniformGrid>(window.Reader).Single().Children.Count==3,"text entries retained when two pictures missing");
                        Require(window.CaptureDesk().Category==3,"new numbered topic discovered without restart");
                        window.CaptureDesk().Validate();
                        await Click(ReadButton("瑞士国际主义"));
                    }
                    foreach(string code in new[]{"L01","L02","L03"}.Where(c=>Directory.Exists(Path.Combine(topicDir,c))))
                    {
                        await Click(ReadButton(code));
                        window.UpdateLayout();
                        var cards=Children<UniformGrid>(window.Reader).Single().Children;
                        Require(cards.Count>=3 && window.CaptureDesk().Category>=1000,code+" independent study shelf");
                        Snapshot(code+"-shelf");
                        await Click((Button)cards[0]);
                        window.UpdateLayout();
                        Require(window.CaptureDesk().StudyId!.StartsWith(code+"/"),code+" stable identifier");
                        Snapshot(code+"-study");
                        window.Width=960;window.Height=650;window.UpdateLayout();
                        Snapshot(code+"-compact");
                        window.Width=1320;window.Height=866;window.UpdateLayout();
                        await Click(ReadButton("试一试"));
                        var variable=Children<Slider>(window.Reader).Single();
                        double initial=variable.Value;
                        variable.Value=26;
                        Snapshot(code+"-experiment");
                        await Click(ReadButton("复原"));
                        Require(variable.Value==initial,code+" in-app experiment reset");
                        await Click(ReadButton("看原作"));
                        await Click(ReadButton("放大原图"));
                        await Click(ReadButton("实际像素"));
                        await Click(ReadButton("适应窗口"));
                        await Click(ReadButton("回到研读"));
                        await Click(ReadButton("下一件"));
                        Require(window.CaptureDesk().StudyId!=null,code+" second plate");
                        await Click(ReadButton("←  上一件"));
                        for(int i=1;i<cards.Count;i++)
                        {
                            await Click(ReadButton("下一件"));
                            window.UpdateLayout();
                            Require(Children<Canvas>(window.Reader).Any(c=>c.Width==1240) &&
                                Children<TextBlock>(window.Reader).Single(t=>Canvas.GetTop(t)==307).ActualHeight<173 &&
                                Children<TextBlock>(window.Reader).Single(t=>Canvas.GetTop(t)==202).ActualHeight<105,
                                code+" spread "+(i+1)+" fits");
                        }
                        Snapshot(code+"-detail");
                        var directory=Path.Combine(topicDir,code);
                        var edition=Topic.Read(directory,window.CaptureDesk().Category,File.ReadAllText(Path.Combine(directory,"current")));
                        var linkedFile=edition.Works.Last().Asset;
                        await Click(ReadButton("放到工作台"));
                        Require(b.Current?.Image.File.Hash==Path.GetFileNameWithoutExtension(linkedFile) &&
                            b.Current?.Source==Piece.Whole,code+" detail sends full source");
                        window.Command("undo");
                        window.GoToSection("灵感",false);
                        window.UpdateLayout();
                        for(int i=1;i<cards.Count;i++) await Click(ReadButton("←  上一件"));
                        await Click(ReadButton("收藏"));
                        var desk=window.CaptureDesk();
                        desk.Validate();
                        Require(desk.Favorites.Contains(desk.StudyId!),code+" saved favorite");
                        await Click(ReadButton("取消收藏"));
                        await Click(ReadButton("看图谱"));
                    }
                }
                await Click(ReadButton("孟菲斯"));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(Children<UniformGrid>(window.Reader).Single().Children.Count==12,"Memphis works");
                await Click(Children<UniformGrid>(window.Reader).Single().Children.OfType<Button>().First());
                await Click(ReadButton("看图谱"));
                await Click(ReadButton("每日研究"));
                var latest=Children<TextBlock>(window.Reader).First(t=>t.FontSize==34).Text;
                Require(Children<TextBlock>(window.Reader).Any(t=>t.Text=="正文已核验"),"verified daily available");
                await VerifyDaily(output,Require);
                await Task.Delay(600);
                window.UpdateLayout();Snapshot("daily");
                foreach(int percent in new[]{100,125,150,175,200})
                    Snapshot($"title-{percent}",percent/100d,titleOnly:true);
                if(Children<Button>(window.Reader).Any(btn=>btn.ToolTip?.ToString()=="下一张图例"))
                {
                    var plates=Children<Image>(window.Reader).Where(i=>i.Source!=null).ToList();
                    Require(plates.Count==3,"three daily works have local plates");
                    var first=plates[0].Source;
                    await Click(ReadButton("→"));
                    for(int i=0;i<40 && plates[0].Source==null;i++) await Task.Delay(60);
                    Require(plates[0].Source!=null && plates[0].Source!=first,"change plate without changing work");
                    await Click(ReadButton("放到工作台"));
                    Require(b.Current?.Image.Bitmap==plates[0].Source,"send active plate to workspace");
                    using(var artDb=new WorkspaceStore(Path.Combine(output,"daily-art-"+Guid.NewGuid().ToString("N"))))
                    {
                        artDb.Save(window.CaptureDesk());
                        Require(artDb.Load()!.Materialize().Any(p=>!p.Image.Missing && p.Id==b.Current!.Id),"saved daily reference restored");
                    }
                    window.Command("undo");
                    await Click(window.DailyButton);
                    await Task.Delay(550);
                    await Click(ReadButton("作品 02"));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Snapshot("market");
                    await Click(ReadButton("作品 03"));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Snapshot("book");
                }
                var dailyScroll=Children<ScrollViewer>(window.Reader).Last();
                await Click(ReadButton("深研"));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(dailyScroll.VerticalOffset>0,"daily section navigation");
                await Click(ReadButton("刷新记录"));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(Children<TextBlock>(window.Reader).Count(t=>t.FontSize==34 && t.Text==latest)==1,"refresh keeps a single issue");
                window.Width=960;window.Height=650;window.UpdateLayout();
                await Task.Delay(500);
                Snapshot("daily-compact");
                Require(window.Pages.Children.OfType<Button>().Last().TranslatePoint(new Point(0,window.Pages.Children.OfType<Button>().Last().ActualHeight),window.Rail).Y
                    <=window.MotionButton.TranslatePoint(new Point(),window.Rail).Y,"navigation remains accessible on compact displays");
                window.Width=1320;window.Height=866;window.UpdateLayout();
                await Click(ReadButton("←   设计图谱"));
                Require(window.Heading.Text=="图谱","daily returns to atlas");
                window.GoToSection("复盘");
                await Click(window.DailyButton);
                Require(window.Heading.Text.Contains("每日研究"),"daily shortcut from another page");
                window.GoToSection("复盘",false);
                Snapshot("review");
                window.GoToSection("审美");
                window.UpdateLayout();
                Require(Children<TextBlock>(window.Reader).Count(t=>t.Text.StartsWith("M0") || t.Text.StartsWith("R0"))==9,"project memory and examples");
                window.GoToSection("灵感");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Click(ReadButton("收藏"));
                window.GoToSection("收藏");
                window.UpdateLayout();
                Require(Children<UniformGrid>(window.Reader).Single().Children.Count==1,"saved study");
                window.GoToSection("灵感");
                window.UpdateLayout();
                await Click(ReadButton("取消收藏"));
                await Click(ReadButton("放到工作台"));
                Require(b.Current?.Title=="Carlton","pass to board");
                window.Command("undo");
                v.Fit();
                window.Animations=true;
                v.Inspect(b.Items[3]);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Require(window.Overlay.Children.Count==2,"focus animation contains image");
                await Task.Delay(95);
                Snapshot("enter");
                v.Back();
                await Task.Delay(500);
                Require(window.Overlay.Children.Count==0 && v.InFlight==null && !v.Viewing,"quick return leaves no stale overlay");
                window.Animations=false;
                Require(b.Items.Count==5,"sample opens");
                await VerifyStorage(Path.GetFullPath(output),Require);
                var poster=b.Items[2];
                var other=b.Items[4];
                var detail=b.Items[3];
                var rect=v.Screen(poster.Frame);
                Point At(double x,double y)=>new(rect.X+rect.Width*x,rect.Y+rect.Height*y);
                Snapshot("board");
                v.Begin(rect.BottomRight);
                v.Finish(rect.BottomRight-new Vector(36,48));
                Require(b.Current!.Frame.Width<poster.Frame.Width &&
                    Math.Abs(b.Current.Frame.Width/b.Current.Frame.Height-.75)<.0001,"resize retains aspect ratio");
                window.Command("undo");
                foreach(bool save in new[]{true,false})
                {
                    // The modal editor runs a nested dispatcher until this callback closes it.
                    var edit = window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                    {
                        var dialog = window.OwnedWindows.OfType<Window>().Single();
                        var panel = (DockPanel)dialog.Content;
                        var input=panel.Children.OfType<TextBox>().Single();
                        input.Text=save ? "看见光线" : "这段应当取消";
                        var buttons=panel.Children.OfType<StackPanel>().Single();
                        ((Button)buttons.Children[save?1:0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(dialog.IsVisible) dialog.Close();
                    });
                    window.Command("note");
                    await edit;
                    Require(b.Current!.Note=="看见光线",save ? "Chinese note commit" : "cancel preserves earlier note");
                }
                window.Command("undo");
                await Click(window.CropBtn);
                Require(v.Tool==Tool.Crop,"toolbar routed click");
                v.Begin(At(.02,.34));v.Finish(At(.42,.51));
                Require(v.Region.HasValue,"draw crop");
                Snapshot("crop");
                await Click(window.Accept);
                var cut=b.Current!;
                Require(b.Items.Count==6 && cut.Image==poster.Image && cut.Source!=Piece.Whole,"new crop with shared source");
                var area=v.Screen(cut.Frame);
                var a=area.TopLeft+new Vector(18,18);
                await Click(window.RingBtn);
                v.Begin(a);v.Finish(a+new Vector(29,28));
                Require(b.Current!.Rings.Length==1 && poster.Rings.Length==0,"isolated ring");
                var check=Piece.Project(b.Current.Rings[0],Piece.Uncrop(area,cut.Source));
                Require((check.TopLeft-a).Length<.01,"circle anchor");
                v.Begin(a);v.MoveTo(a+new Vector(40,30));v.Escape();
                window.Command("undo");
                Require(b.Current!.Frame==cut.Frame && b.Current.Rings.Length==0,"cancel move does not consume undo");
                window.Command("redo");
                var saved=v.Screen(cut.Frame);
                var order=b.Items.ToArray();
                for(int i=0;i<20;i++)
                {
                    v.Begin(a,twice:true);
                    window.UpdateLayout();
                    if(!v.Viewing) throw new Exception("double click");
                    v.Zoom(2.1,a);
                    window.Command("full");window.Command("back");
                    window.UpdateLayout();
                    if (saved!=v.Screen(cut.Frame)) throw new Exception("return position changed");
                }
                Require(saved==v.Screen(cut.Frame) && order.SequenceEqual(b.Items) && b.Current!.Id==cut.Id,"20 returns stable");
                b.Select(poster.Id);window.Command("delete");
                Require(b.Find(cut.Id)!=null && b.Find(detail.Id)!=null,"source removal keeps two crops");
                window.Command("undo");
                Require(b.Items.SequenceEqual(order),"undo removal restores order");
                v.Inspect(detail);Snapshot("focus");window.Command("full");Snapshot("full");v.Escape();v.Escape();
                Require(!v.Viewing,"Esc resets view then exits");
                await Click(window.CompareButton);
                v.Begin(v.Screen(poster.Frame).TopLeft+new Vector(10,10));
                v.Begin(v.Screen(other.Frame).TopLeft+new Vector(10,10));
                await Click(window.Accept);
                Require(v.Preview.Count==2,"pair selection");
                Snapshot("pair");
                window.Command("back");
                Require(b.Items.SequenceEqual(order),"defer decision");
                foreach(var decision in new[]{Decision.Keep,Decision.Reject})
                {
                    v.Inspect(poster,other);window.Command(decision==Decision.Keep?"both":"reject");
                    Require(b.Items.Count(p=>p.Status==decision)==2,decision.ToString());
                    window.Command("undo");
                    Require(b.Items.SequenceEqual(order),"undo decision");
                }
                while(b.CanUndo)b.Travel(false);
                v.Fit();
                var point=At(.3,.6);
                var world=v.Camera.ToWorld(point,v.Pivot);
                v.Zoom(2.2,point);
                Require((v.Camera.ToScreen(world,v.Pivot)-point).Length<.01,"zoom stays under pointer");
                window.Width=960;window.Height=650;window.UpdateLayout();
                v.Fit();Snapshot("compact",1.5);
                var batch = Enumerable.Range(0,200).Select(i=>poster with {
                    Id=Guid.NewGuid(),Frame=new Rect(i%20*300,i/20*415,270,360)}).ToList();
                b.Commit(batch);v.Fit();
                var timer=Stopwatch.StartNew();
                Snapshot("stress");
                log.Add("200 shared views, layout + raster + PNG ms "+timer.ElapsedMilliseconds);
                timer.Restart();
                var images = await Task.Run(()=>Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"sample"))
                    .Select(Pictures.Read).ToList());
                log.Add("sample decode ms "+timer.ElapsedMilliseconds);
                Require(images.Count==4 && images.All(image=>image.Bitmap?.IsFrozen==true),"four independent decodes on worker");
                b.Commit(images.Select((image,index)=>new Piece("Test",image,
                    new Rect(index*450,0,420,420d*image.PixelHeight/image.PixelWidth))));
                v.Fit();
                var times = new List<double>();
                var raster = new RenderTargetBitmap(960,650,96,96,PixelFormats.Pbgra32);
                for(int i=0;i<30;i++)
                {
                    timer.Restart();
                    v.Camera.Center+=new Vector(i<15 ? 15 : -15,0);
                    v.InvalidateVisual();
                    window.UpdateLayout();
                    raster.Render(window.Shell);
                    times.Add(timer.Elapsed.TotalMilliseconds);
                }
                log.Add($"30 software pan frames ms median {times.Order().ElementAt(15):F1} max {times.Max():F1}, peak working set MiB {Process.GetCurrentProcess().PeakWorkingSet64/1048576}");
            }
            catch(Exception ex) {log.Add(ex.ToString());exit=1;}
            finally
            {
                File.WriteAllLines(Path.Combine(output,"checks.log"),log);
                while(b.CanUndo) b.Travel(false);
                app.Shutdown(exit);
            }
        };
        return app.Run(window);
    }
}
