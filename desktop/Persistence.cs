using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DesignAtlas;

public partial class MainWindow
{
    private readonly WorkspaceStore? store;
    private readonly DispatcherTimer saveTimer=new(){ Interval=TimeSpan.FromMilliseconds(320) };
    private bool ready;
    private Draft? draft;
    private string? saveError;

    private void StartDesk(SavedDesk? saved)
    {
        View.Fit();
        OpenLibrary(restorePage:saved!=null);
        if(saved!=null) ApplyDesk(saved,saved.Materialize());
        saveTimer.Tick+=(_,_)=>FlushDesk(false);
        ready=true;
        FlushDesk(false);
    }

    internal SavedDesk CaptureDesk() => new(Board.Items.Select(SavedPiece.From).ToArray(),
        Board.Selected.ToArray(),View.Camera.Center.X,View.Camera.Center.Y,View.Camera.Scale,
        favorites.Order().ToArray(),section,library.Works.ElementAtOrDefault(current)?.Id,category,
        Animations,View.Light,draft);

    internal void ApplyDesk(SavedDesk state,List<Piece> pieces)
    {
        bool wasReady=ready;
        ready=false;
        saveTimer.Stop();
        if(View.Viewing) View.Back();
        EndTransition();
        View.SetTool(Tool.Select);
        Board.Reset(pieces,state.Selection);
        View.Camera.Center=new Point(state.CenterX,state.CenterY);
        View.Camera.Scale=state.Scale;
        View.Light=state.Light;
        favorites=state.Favorites.ToHashSet();
        Animations=state.Motion;
        category=state.Category>=3 && !library.Topics.ContainsKey(state.Category)?0:state.Category;
        current=Math.Max(0,library.Works.FindIndex(w=>w.Id==state.StudyId));
        origin="图谱";
        shelfOffset=0;
        var page=Navigation.Contains(state.Page) && (state.Page!="灵感" || library.Works.Count>0)
            ? state.Page : "工作台";
        GoToSection(page,false);
        if(state.Draft is {} pending && Board.Find(pending.Id) is Piece p && pending.Text!=p.Note)
        {
            if(MessageBox.Show(this,$"上次在「{p.Title}」有未完成的批注，要恢复这段文字吗？\n\n"+
                pending.Text[..Math.Min(200,pending.Text.Length)],"恢复批注草稿",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                Board.Replace(p with {Note=pending.Text});
        }
        draft=null;
        View.Refresh();
        ready=wasReady;
    }

    private void QueueSave()
    {
        if(!ready || store==null || View.Dragging) return;
        saveTimer.Stop();
        if(saveError==null) SaveStatus.Content="P2  ·  待保存  ▾";
        saveTimer.Start();
    }

    internal bool FlushDesk(bool notify)
    {
        if(!ready || store==null) return true;
        saveTimer.Stop();
        try
        {
            store.Save(CaptureDesk());
            saveError=null;
            int missing=Board.Items.Where(p=>p.Image.Missing).Select(p=>p.Image.File).Distinct().Count();
            SaveStatus.Content=missing==0?"P2  ·  已保存  ▾":$"已保存  ·  缺图 {missing}  ▾";
            SaveStatus.Foreground=missing==0?Brushes.WhiteSmoke:Brushes.LightSalmon;
            SaveStatus.ToolTip="保存在本机，点击备份或恢复工作区";
            return true;
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        {
            saveError=ex.Message;
            SaveStatus.Content="未保存  ·  重试  ▾";
            SaveStatus.Foreground=Brushes.LightSalmon;
            SaveStatus.ToolTip=ex.Message;
            if(notify) MessageBox.Show(this,ex.Message,"尚未保存，请重试");
            return false;
        }
    }

    private void StorageMenu()
    {
        if(store==null) return;
        var menu=new ContextMenu { PlacementTarget=SaveStatus,Placement=PlacementMode.Bottom };
        void Entry(string name,Action click)
        {
            var item=new MenuItem{Header=name};
            item.Click+=(_,_)=>{
                try { click(); }
                catch(Exception ex) when(WorkspaceStore.Recoverable(ex) || ex is System.ComponentModel.Win32Exception)
                { MessageBox.Show(this,ex.Message,"工作区操作未完成"); }
            };
            menu.Items.Add(item);
        }
        Entry("立即保存     Ctrl+S",()=>FlushDesk(true));
        Entry("创建本地备份（不含原图）",()=>
        {
            if(!FlushDesk(true)) return;
            var path=store.Backup();
            MessageBox.Show(this,"备份已核验，包含画布、收藏和原图位置。请另外保留原图。\n\n"+path,"本地备份");
        });
        Entry("恢复备份…",RestoreBackup);
        Entry("打开工作区目录",()=>Process.Start(new ProcessStartInfo(store.DirectoryPath){UseShellExecute=true}));
        var missing=Board.Items.Where(i=>i.Image.Missing).Select(i=>i.Image).Distinct().ToList();
        foreach(var picture in missing)
            Entry("重连 · "+Path.GetFileName(picture.File.Path),()=>Relink(picture));
        menu.IsOpen=true;
    }

    private void RestoreBackup()
    {
        if(store==null) return;
        var choose=new OpenFileDialog{Title="选择本机创建的工作区备份",Filter="Design Atlas 备份|*.sqlite3",
            InitialDirectory=Directory.Exists(store.BackupDirectory)?store.BackupDirectory:store.DirectoryPath};
        if(choose.ShowDialog(this)!=true) return;
        var other=WorkspaceStore.ReadBackup(choose.FileName);
        string question=$"备份包含 {other.Pieces.Length} 个画布对象和 {other.Favorites.Length} 件收藏。\n"+
            "恢复前会自动备份当前工作区，撤销历史将重新开始。是否继续？";
        if(MessageBox.Show(this,question,"恢复工作区",MessageBoxButton.YesNo,MessageBoxImage.Question,
            MessageBoxResult.No)!=MessageBoxResult.Yes || !FlushDesk(true)) return;
        var items=other.Materialize();
        store.Backup();
        store.Save(other);
        ApplyDesk(other,items);
        FlushDesk(true);
    }

    private void Relink(Picture missing)
    {
        var dialog=new OpenFileDialog { Title="选择原图 · "+Path.GetFileName(missing.File.Path),
            Filter="图片|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|所有文件|*.*" };
        if(dialog.ShowDialog(this)!=true) return;
        try
        {
            var match=Pictures.Read(dialog.FileName,missing.File.Hash);
            if(View.Viewing) View.Back();
            Board.Relink(missing,match);
            View.Refresh();
            FlushDesk(true);
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        { MessageBox.Show(this,ex.Message,"未重连，画布保持不变"); }
    }
}
