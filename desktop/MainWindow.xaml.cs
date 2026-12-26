using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace DesignAtlas;

public partial class MainWindow : Window
{
    private Workspace Board => View.Board;
    private static readonly Brush Active = Surface.Solid("#AE412E");
    private string project = "工作台";
    private bool importing;
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application();
#if DEBUG
        if(args is ["--check-review",var box])return Checks.RunReview(app,box);
        if(args is ["--voice-device",var dest])return VoiceBench.Device(dest);
        if(args is ["--voice-bench",var dir,var threads])return VoiceBench.Run(dir,int.Parse(threads));
        if (args.Length == 2 && args[0]=="--check")
            return Checks.Run(app,new MainWindow{ TestInbox=Path.Combine(args[1],"bridge") },args[1]);
        if (args.Length == 2 && args[0]=="--crash-check")
            return Checks.Probe(app,args[1]);
#endif
        var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DesignAtlas");
        try
        {
            using var db=new WorkspaceStore(directory);
            var state=db.Load();
            var window=new MainWindow(db,state);
            if(args is ["--daily"]) window.Loaded+=(_,_)=>window.Command("daily");
            if(args is ["--atlas",var code] && int.TryParse(code,out int issue) && issue>=3)
                window.Loaded+=(_,_)=>{
                    if(!window.library.Topics.ContainsKey(issue))return;
                    window.category=issue;
                    window.GoToSection("图谱",false);
                };
            return app.Run(window);
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        {
            MessageBox.Show($"无法打开本地工作区。请确认没有其他 Design Atlas 窗口在使用它。\n{directory}\n\n{ex.Message}",
                "Design Atlas",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 1;
        }
    }

    internal MainWindow(WorkspaceStore? database=null,SavedDesk? saved=null)
    {
        store=database;
        InitializeComponent();
        PreviewKeyUp+=VoiceKeysUp;
        Deactivated+=(_,_)=>activeVoice?.Stop?.Invoke();
        PreviewMouseDown+=(_,e)=>{
            if(activeVoice is {} v && !v.Frame.IsMouseOver && Reader.IsMouseOver)
            {
                v.Box.BringIntoView();
                e.Handled=true;
            }
        };
        Closed+=(_,_)=>{
            CancelVoice();
            if(recognition is {} loaded)
                _=loaded.ContinueWith(async t=>{
                    await decodeLock.WaitAsync();
                    try{t.Result.Dispose();}finally{decodeLock.Release();}
                },TaskContinuationOptions.OnlyOnRanToCompletion);
        };
        var area = SystemParameters.WorkArea;
        Width = Math.Min(area.Width*.93,1500);
        Height = Math.Min(area.Height*.93,980);
        View.Changed += UpdateUi;
        View.Request += Command;
        StateChanged += (_,_)=> Shell.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
        Loaded += (_,_) => StartDesk(saved);
        View.Switching += StartTransition;
        if(saved==null) Sample();
        else project="工作台";
        UpdateUi();
    }

    private void Sample()
    {
        string folder = Path.Combine(AppContext.BaseDirectory,"sample");
        var paths = new[] {"source.jpg","draft.png","revision.png","second.png"}.Select(n=>Path.Combine(folder,n)).ToArray();
        if(!paths.All(File.Exists)) return;
        try
        {
            var photos = paths.Select(Pictures.Read).ToArray();
            var poster = new Piece("01    再版", photos[2],new Rect(325,0,420,560));
            var detail = poster.Detail(new Rect(0,663d/1920,570d/1440,285d/1920),new Rect(797,0,308,154))
                with {Title="01    镜头与「看」", Rings=[new Rect(216d/1440,799d/1920,132d/1440,132d/1920)],
                    Note="镜头压住了「看」的一笔。"};
            Board.Items.AddRange([new Piece("原片",photos[0],new Rect(0,0,276,184)),
                new Piece("01    初稿",photos[1],new Rect(31,248,225,300)),poster,detail,
                new Piece("02    竖排",photos[3],new Rect(835,248,225,300))]);
            Board.Select(poster.Id);
            project = "复盘    /    摄影海报";
        }
        catch(Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show("示例图无法打开，可自行添加图片。\n"+ex.Message,"Design Atlas"); }
    }
    private void UpdateUi()
    {
        static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
        var tool=View.Tool;
        MotionButton.Content=Animations?"动画  开":"动画  关";
        bool viewing = View.Viewing, compare = View.Preview.Count==2;
        Rail.Visibility = ZoomBar.Visibility = ToolBar.Visibility = Show(!viewing);
        DailyButton.Visibility=Show(!viewing);
        InspectBar.Visibility = Show(viewing);
        Decisions.Visibility = Show(compare);
        FullBtn.Visibility = Show(View.Preview.Any(p=>p.Source!=Piece.Whole));
        FullBtn.Content = View.Whole ? "看局部" : "看全幅";
        BgBtn.Content = View.Light ? "深色背景" : "浅色背景";
        Heading.Text = browsing ? sectionTitle : viewing ? compare ? "对照    /    两件作品" : "沉浸    /    "+View.Preview[0].Title : project;
        Ratio.Content = View.Camera.Scale.ToString("P0");
        SelectBtn.Background = tool==Tool.Select ? Active : Brushes.Transparent;
        PanBtn.Background = tool==Tool.Pan ? Active : Brushes.Transparent;
        CropBtn.Background = tool==Tool.Crop ? Active : Brushes.Transparent;
        RingBtn.Background = tool==Tool.Ring ? Active : Brushes.Transparent;
        CompareButton.Background = tool==Tool.Compare ? Active : Brushes.Transparent;
        UndoBtn.IsEnabled=Board.CanUndo;
        RedoBtn.IsEnabled=Board.CanRedo;
        FocusButton.IsEnabled = Board.Selected.Count is 1 or 2;
        NoteButton.IsEnabled = Board.Current!=null;
        Prompt.Visibility = Show(!viewing && tool is Tool.Crop or Tool.Ring or Tool.Compare);
        Hint.Text = tool switch {
            Tool.Compare => View.Pair.Count==2 ? "已选两张，按选择顺序并排查看" : $"依次点选两张图片    {View.Pair.Count} / 2",
            Tool.Crop => View.Region.HasValue ? "可拖动选框或四角微调，原图保留" : "在图片上拖出要研究的局部",
            Tool.Ring => "在图片上拖出一个圈，按 N 可补充说明",
            _ => "" };
        Accept.Visibility=Show(tool == Tool.Compare && View.Pair.Count==2 || tool==Tool.Crop && View.Region.HasValue);
        Accept.Content=tool==Tool.Compare ? "并排对照" : "放到画布";
        View.Cursor = viewing || tool==Tool.Pan ? Cursors.Hand :
            tool is Tool.Crop or Tool.Ring ? Cursors.Cross : Cursors.Arrow;
        QueueSave();
    }
    private void ActionClick(object sender,RoutedEventArgs e)
    {
        if(sender is Button {Tag:string command}) Command(command);
    }
    internal void Command(string command)
    {
        if(command=="close") { Close();return; }
        if(command=="min") { WindowState=WindowState.Minimized;return; }
        if(command=="max") { WindowState=WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;return; }
        if(View.Dragging || importing) return;
        if(command=="storage") { StorageMenu();return; }
        if(command=="daily")
        {
            if(View.Viewing) return;
            category=2;
            if(section=="图谱") RenderSection();
            else GoToSection("图谱");
            return;
        }
        if(command=="motion")
        {
            Animations=!Animations;
            EndTransition();
            UpdateUi();
            return;
        }
        if(GoToSection(command)) return;
        if(browsing && command=="help")
        {
            MessageBox.Show(this,"选稿时点击麦克风开始，再点停止。也可在意见框按住 F8 说话，松开转写。Esc 取消。\n\n在灵感里用左右键翻阅，点击图谱挑选作品。\n收藏自动保存在本机，点右上角可备份与恢复。\n\n选择「放到工作台」加入原作，点「灵感」回到刚才的作品。\n工作台内按 F1 可查看画布操作。","Design Atlas");
            return;
        }
        if(browsing) return;
        View.Focus();
        if(View.Viewing)
        {
            switch(command)
            {
                case "back": View.Back();break;
                case "bg": View.Light=!View.Light;break;
                case "full":Transition(0);View.Whole=!View.Whole;View.ResetPanes();break;
                case "swap":Transition(0);View.Preview.Reverse();View.ResetPanes();break;
                case "reset":View.ResetPanes();break;
                case "both":View.Decide(Decision.Keep);break;
                case "reject":View.Decide(Decision.Reject);break;
            }
            View.Refresh();
            return;
        }
        switch(command)
        {
            case "select":View.SetTool(Tool.Select);break;
            case "pan":View.SetTool(Tool.Pan);break;
            case "crop":View.SetTool(Tool.Crop);break;
            case "ring":View.SetTool(Tool.Ring);break;
            case "compare":View.SetTool(Tool.Compare);break;
            case "accept":View.Accept();break;
            case "cancel":View.Escape();break;
            case "fit":View.Fit();break;
            case "find":View.Fit(true);break;
            case "plus":View.Zoom(1.2,View.Pivot);break;
            case "minus":View.Zoom(1/1.2,View.Pivot);break;
            case "focus":
                if(Board.Current is Piece p) View.Inspect(p);
                else if(Board.Selected.Count==2) View.SetTool(Tool.Compare);
                break;
            case "delete":
                View.SetTool(Tool.Select);
                Board.Commit(Board.Items.Where(p=>!Board.Selected.Contains(p.Id)));
                break;
            case "top":case "bottom":
                Board.Commit(Board.Items.OrderBy(p=>Board.Selected.Contains(p.Id)==(command=="top")));
                break;
            case "undo":case "redo":
                View.SetTool(Tool.Select);
                Board.Travel(command=="redo");
                break;
            case "add":
                var picker = new OpenFileDialog { Multiselect=true,Filter="图片|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff" };
                if(picker.ShowDialog(this)==true) Import(picker.FileNames);
                break;
            case "note":
                if(Board.Current is Piece target) EditNote(target);
                break;
            case "relink":
                if(Board.Current is Piece lost) Relink(lost.Image);
                break;
            case "help":
                MessageBox.Show(this,
                    "单击选择，拖动四角等比缩放，Shift 加选。\n双击或 Enter 沉浸查看。滚轮缩放，空格拖动或中键平移。\n\nV 选择    H 平移    F 定位选中    0 显示全部\nC 取局部    R 圈注    N 批注    Esc 逐层返回\nCtrl+O 添加图片    Delete 从画布移除\nCtrl+Z 撤销    Ctrl+Y 重做    右键调整图层\n\n对照时依次选择两张图。每侧可独立平移和缩放。\n\nCtrl+S 立即保存。右上角可备份和恢复，缺图时右键重连。",
                    "Design Atlas   /   操作说明");
                break;
        }
        View.Refresh();
    }
    private void Keys(object sender,KeyEventArgs e)
    {
        if(VoiceKeysDown(e))return;
        if(section=="选稿" && e.OriginalSource is TextBox) return;
        if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control)
        {
            if(!View.Dragging) FlushDesk(true);
            e.Handled=true;
            return;
        }
        if(LibraryKeys(e)) return;
        if(e.Key==Key.Escape) { View.Escape();View.Focus();e.Handled=true;return; }
        if(View.Dragging || importing || e.Key==Key.ImeProcessed || e.Key==Key.System) return;
        if(e.Key==Key.F1) { Command("help");return; }
        if(!View.IsKeyboardFocused) return;
        if(e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        { View.Navigate(e.Key,Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));e.Handled=true;return; }
        string? action = Keyboard.Modifiers==ModifierKeys.Control ? e.Key switch {
            Key.Z=>"undo",Key.Y=>"redo",Key.O=>"add",_=>null } : e.Key switch {
            Key.V=>"select",Key.H=>"pan",Key.C=>"crop",Key.R=>"ring",Key.N=>"note",
            Key.Enter=> View.Tool is Tool.Compare or Tool.Crop ? "accept" : "focus",
            Key.Delete=>"delete",Key.D0 or Key.NumPad0=>"fit",Key.F=>"find",
            Key.Add or Key.OemPlus=>"plus",Key.Subtract or Key.OemMinus=>"minus",_=>null };
        if(action==null) return;
        Command(action);
        e.Handled=true;
    }
    private void EditNote(Piece piece)
    {
        var dlg = new Window{ Title="批注    /    "+piece.Title,Owner=this,Width=468,Height=260,
            ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Background,ShowInTaskbar=false };
        var panel = new DockPanel { Margin=new Thickness(16) };
        var buttons = new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        var cancel = new Button{ Content="取消",IsCancel=true,Padding=new Thickness(14,6,14,6) };
        var save = new Button{ Content="完成  Ctrl + Enter",Margin=new Thickness(8,0,0,0),Padding=new Thickness(14,6,14,6) };
        var box = new TextBox{Text=piece.Note,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontSize=16,Padding=new Thickness(10),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        buttons.Children.Add(cancel);buttons.Children.Add(save);
        DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);panel.Children.Add(box);
        dlg.Content=panel;
        box.TextChanged+=(_,_)=>{ draft=new Draft(piece.Id,box.Text);QueueSave(); };
        save.Click+=(_,_)=>dlg.DialogResult=true;
        box.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control) dlg.DialogResult=true;};
        dlg.Loaded+=(_,_)=>{box.Focus();box.CaretIndex=box.Text.Length;};
        bool accepted=dlg.ShowDialog()==true;
        draft=null;
        if(accepted) Board.Replace(piece with {Note=box.Text.Trim()});
        FlushDesk(false);
        View.Focus();
    }
    private void DropPictures(object sender,DragEventArgs e)
    {
        if(!View.Viewing && !View.Dragging && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            if(browsing) GoToSection("工作台");
            Import(paths);
        }
    }
    private async void Import(string[] paths)
    {
        if(importing) return;
        importing=true;
        Stage.IsEnabled=false;
        var added = new List<Piece>();
        var failed = new List<string>();
        double x = Board.Items.Count==0 ? 0 : Board.Items.Max(p=>p.Frame.Right)+70;
        try
        {
            foreach(var path in paths)
            {
                try
                {
                    var image=await Task.Run(()=>Pictures.Read(path));
                    var w = 400d * image.PixelWidth/Math.Max(image.PixelWidth,image.PixelHeight);
                    var h = w*image.PixelHeight/image.PixelWidth;
                    added.Add(new Piece(Path.GetFileNameWithoutExtension(path),image,new Rect(x,0,w,h)));
                    x+=w+55;
                }
                catch(Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException)
                { failed.Add(Path.GetFileName(path)); }
            }
            if(added.Count>0)
            {
                Board.Commit(Board.Items.Concat(added),added.Select(p=>p.Id).ToArray());
                View.SetTool(Tool.Select);
                View.Fit(true);
            }
            if(failed.Count>0) MessageBox.Show(this,"无法读取以下图片\n"+string.Join("\n",failed),"Design Atlas");
        }
        finally { Stage.IsEnabled=true;importing=false;View.Focus();View.Refresh(); }
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if(View.Dragging) View.Escape();
        if(importing) { e.Cancel=true;return; }
        if(!FlushDesk(false) && MessageBox.Show(this,$"最新改动尚未保存。\n{saveError}\n\n要放弃未保存的改动并退出吗？",
           "本地工作区",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) e.Cancel=true;
        if(!e.Cancel) { ready=false;saveTimer.Stop();inboxTimer.Stop(); }
        base.OnClosing(e);
    }
}
